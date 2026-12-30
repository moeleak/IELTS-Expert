"""Complete an existing draft when the pack is unchanged. Never publish or sign an update."""

import hashlib
import json
import os
import plistlib
import re
import subprocess
from pathlib import Path

REPO = os.environ["GITHUB_REPOSITORY"]
OUT = Path("build/offline-release")


def run(*args):
    subprocess.run(args, check=True)


def read(*args):
    return subprocess.check_output(args, text=True).strip()


def api(path):
    return json.loads(read("gh", "api", f"repos/{REPO}/{path}"))


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda: f.read(1024 * 1024), b""):
            h.update(block)
    return "sha256:" + h.hexdigest()


def assets(release):
    return {asset["name"]: asset for asset in release["assets"] if asset["state"] == "uploaded"}


def download(asset, path):
    with path.open("wb") as f:
        subprocess.run(["gh", "api", "-H", "Accept: application/octet-stream",
                        f"repos/{REPO}/releases/assets/{asset['id']}"], stdout=f, check=True)
    require(digest(path) == asset["digest"], f"Bad download: {path.name}")


def verify_pack(previous, draft, setup):
    # The Windows checksum file, prepared on the publishing Mac, binds the draft to the expected pack.
    checksum = OUT / "SHA256SUMS-Windows.txt"
    download(draft[checksum.name], checksum)
    expected = {name: "sha256:" + value for value, name in
                (line.split() for line in checksum.read_text().splitlines())}
    require(expected.pop(setup) == draft[setup]["digest"], "Wrong Windows installer")
    names = sorted(expected)
    require(len(names) == 2 and re.fullmatch(r"IELTS-Expert-[0-9.]+\.ieltspack\.001", names[0])
            and names[1] == names[0][:-1] + "2", "Unexpected question pack names")
    for name in names:
        require(previous[name]["digest"] == expected[name], "The pack changed. Upload the new pack locally.")
        download(previous[name], OUT / name)
    pack = OUT / names[0][:-4]
    with pack.open("wb") as f:
        subprocess.run(["cat", *(OUT / name for name in names)], stdout=f, check=True)
    return pack, names


def make_image(build, pack, version):
    run("gh", "run", "download", str(build["id"]), "--name", "IELTS-Expert-app", "--dir", "build/app")
    run("ditto", "-x", "-k", "build/app/IELTS-Expert.zip", "build/app")
    app = Path("build/app/IELTS Expert.app")
    with (app / "Contents/Info.plist").open("rb") as f:
        info = plistlib.load(f)
    require(info["CFBundleIdentifier"] == "com.ieltsexpert.IELTSExpert"
            and info["CFBundleShortVersionString"] == version and info["GitHubRepository"] == REPO,
            "Wrong app, version or repository")
    archs = read("lipo", "-archs", app / "Contents/MacOS/IELTS Expert").split()
    require({"arm64", "x86_64"}.issubset(archs), "Expected a universal Mac app")
    run("make", "offline", f"APP={app}", f"PACK={pack}")
    base = f"IELTS-Expert-Offline-{version}"
    run("hdiutil", "segment", "-quiet", "-segmentSize", "1900m", "-o", OUT / base, f"build/{base}.dmg")
    image = OUT / f"{base}.dmg"
    run("hdiutil", "verify", "-quiet", image)
    mount = Path("build/check-dmg").resolve()
    mount.mkdir()
    run("hdiutil", "attach", "-nobrowse", "-readonly", "-quiet", "-mountpoint", mount, image)
    try:
        installed = mount / app.name
        run("codesign", "--verify", "--deep", "--strict", installed)
        run("cmp", installed / "Contents/Resources/IELTS-Expert.ieltspack", pack)
        run("cmp", installed / "Contents/Info.plist", app / "Contents/Info.plist")
    finally:
        run("hdiutil", "detach", "-quiet", mount)
    return [image.name, f"{base}.002.dmgpart"]


def main():
    run_id = os.environ["BUILD_RUN"]
    require(run_id.isdecimal(), "Expected a numeric Actions run ID")
    build = api(f"actions/runs/{run_id}")
    require(build["path"] == ".github/workflows/build.yml" and build["head_branch"] == "main"
            and build["event"] == "push" and build["conclusion"] == "success", "Expected a successful main build")
    commit = build["head_sha"]
    run("git", "merge-base", "--is-ancestor", commit, "HEAD")
    run("git", "diff", "--exit-code", commit, "HEAD", "--", "Makefile", "macOS/DMG", "Shared/Config.xcconfig")
    version = read("make", "-s", "version")
    require(re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version), "Invalid version")
    tag = f"v{version}"
    drafts = [r for r in api("releases") if r["draft"] and r["tag_name"] == tag and r["target_commitish"] == commit]
    require(len(drafts) == 1, "No matching draft for this build")
    release_id = drafts[0]["id"]

    def current():
        release = api(f"releases/{release_id}")
        require(release["draft"] and release["tag_name"] == tag and release["target_commitish"] == commit,
                "The draft changed. Stopping.")
        return release

    OUT.mkdir(parents=True)
    draft = assets(current())
    signed = [f"IELTS-Expert-{version}.dmg", f"IELTS-Expert-Offline-Update-{version}.zip",
              "appcast.xml", "appcast-offline.xml"]
    if "windows-update.json" in draft:
        signed.append("windows-update.json")
        manifest = OUT / "windows-update.json"
        download(draft[manifest.name], manifest)
        info = json.loads(manifest.read_bytes())
        setup = f"IELTS-Expert-{version}-Setup.exe"
        require(info["file"] == setup and "sha256:" + info["sha256"] == draft[setup]["digest"],
                "Windows installer does not match the signed manifest")
    expected = {name: draft[name]["digest"] for name in signed}
    pack, parts = verify_pack(assets(api("releases/latest")), draft, f"IELTS-Expert-{version}-Setup.exe")
    images = make_image(build, pack, version)
    expected.update({name: digest(OUT / name) for name in images})
    sums = OUT / "SHA256SUMS.txt"
    sums.write_text("".join(f"{value[7:]}  {name}\n" for name, value in sorted(expected.items())))

    # Only the offline files and the Mac checksum list may be replaced. Upload the checksum list last.
    for name in parts + images + [sums.name]:
        path = OUT / name
        wanted = digest(path)
        release = current()
        old = next((asset for asset in release["assets"] if asset["name"] == name), None)
        if old and old["state"] == "uploaded" and old["digest"] == wanted:
            continue
        if old:
            run("gh", "api", "--method", "DELETE", f"repos/{REPO}/releases/assets/{old['id']}")
        run("gh", "release", "upload", tag, path)
        require(assets(current())[name]["digest"] == wanted, f"Upload verification failed: {name}")
    result = assets(current())
    for name, value in expected.items():
        require(result[name]["digest"] == value, f"Unexpected asset: {name}")
    print(f"Verified offline files for {tag} at {commit}. The release is still a draft.")


if __name__ == "__main__":
    main()
