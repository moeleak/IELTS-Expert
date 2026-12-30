#!/usr/bin/env python3
"""Build the small offline update and sign both Sparkle feeds on the publishing Mac."""

import argparse
import base64
import hashlib
import json
import plistlib
import subprocess
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path

BUNDLE_ID = "com.ieltsexpert.IELTSExpert"
SPARKLE = "http://www.andymatuschak.org/xml-namespaces/sparkle"
ET.register_namespace("sparkle", SPARKLE)


def run(*args):
    return subprocess.check_output(args, text=True).strip()


def tools():
    # A Mac packaging a prebuilt app may not have an Xcode checkout of Sparkle.
    path = Path("build/DerivedData/SourcePackages/artifacts/sparkle/Sparkle/bin")
    if (path / "sign_update").is_file():
        return path
    path = Path("build/sparkle-tools")
    path.mkdir(exist_ok=True)
    archive = path / "Sparkle.zip"
    run("curl", "--fail", "--location", "--proto", "=https", "--output", archive,
        "https://github.com/sparkle-project/Sparkle/releases/download/2.11.1/Sparkle-for-Swift-Package-Manager.zip")
    if hashlib.sha256(archive.read_bytes()).hexdigest() != "a2117a9371eae8058cee212525e16c0613b553ab068e66e70642e3b0a3ef9628":
        raise SystemExit("The Sparkle download does not match the pinned checksum.")
    run("ditto", "-x", "-k", archive, path)
    return next(path.rglob("bin/sign_update")).parent


def offline_archive(app, archive):
    # The running offline edition preserves its pack before Sparkle replaces the app.
    # The marker lets the new app distinguish that copy from a previous installation.
    with tempfile.TemporaryDirectory(dir="build") as tmp:
        target = Path(tmp) / app.name
        run("ditto", app, target)
        run("plutil", "-insert", "IELTSOfflineUpdate", "-bool", "YES", target / "Contents/Info.plist")
        run("codesign", "--force", "--sign", "-", target)
        run("codesign", "--verify", "--deep", "--strict", target)
        run("ditto", "-c", "-k", "--keepParent", target, archive)


def sign_feed(archive, feed, info, notes, signer):
    signature = run(signer, "--account", BUNDLE_ID, "-p", archive)
    if len(base64.b64decode(signature, validate=True)) != 64:
        raise SystemExit("Sparkle did not return a signature.")
    run(signer, "--account", BUNDLE_ID, "--verify", archive, signature)
    version = info["CFBundleShortVersionString"]
    url = f"https://github.com/{info['GitHubRepository']}/releases/download/v{version}/{archive.name}"
    rss = ET.Element("rss", version="2.0")
    channel = ET.SubElement(rss, "channel")
    ET.SubElement(channel, "title").text = "IELTS Expert"
    ET.SubElement(channel, f"{{{SPARKLE}}}bundleIdentifier").text = BUNDLE_ID
    item = ET.SubElement(channel, "item")
    ET.SubElement(item, "title").text = f"IELTS Expert {version}"
    ET.SubElement(item, f"{{{SPARKLE}}}version").text = info["CFBundleVersion"]
    ET.SubElement(item, f"{{{SPARKLE}}}shortVersionString").text = version
    ET.SubElement(item, f"{{{SPARKLE}}}minimumSystemVersion").text = info["LSMinimumSystemVersion"]
    ET.SubElement(item, "description", {f"{{{SPARKLE}}}format": "plain-text"}).text = notes
    ET.SubElement(item, "enclosure", {
        "url": url, "length": str(archive.stat().st_size), "type": "application/octet-stream",
        f"{{{SPARKLE}}}edSignature": signature,
    })
    ET.ElementTree(rss).write(feed, encoding="utf-8", xml_declaration=True)
    run(signer, "--account", BUNDLE_ID, feed)
    run(signer, "--account", BUNDLE_ID, "--verify", feed)
    print(f"Signed {archive.name} and {feed.name}")


def sign_windows(setup, release, public_key, signer):
    # The exact file name binds this signature to the product, platform and version.
    pinned = Path("Shared/WindowsUpdateSigner.sha256").read_text().strip()
    if hashlib.sha256(base64.b64decode(public_key, validate=True)).hexdigest() != pinned:
        raise SystemExit("The Windows update signer does not match the pinned fingerprint.")
    size = setup.stat().st_size
    if not 0 < size <= 512 * 1024 * 1024:
        raise SystemExit("Unexpected installer size.")
    digest = hashlib.sha256()
    with setup.open("rb") as file:
        for block in iter(lambda: file.read(1024 * 1024), b""):
            digest.update(block)
    sha256 = digest.hexdigest()
    with tempfile.TemporaryDirectory(dir="build") as tmp:
        message = Path(tmp) / "windows-update.bin"
        message.write_bytes(f"IELTS Expert Windows update\n{setup.name}\n{size}\n{sha256}\n".encode())
        signature = run(signer, "--account", BUNDLE_ID, "-p", message)
        run(signer, "--account", BUNDLE_ID, "--verify", message, signature)
    manifest = dict(file=setup.name, size=size, sha256=sha256, signer=public_key, signature=signature)
    (release / "windows-update.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"Signed the Windows update manifest for {setup.name}")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("app", type=Path)
    parser.add_argument("version")
    parser.add_argument("build")
    parser.add_argument("repository")
    parser.add_argument("--windows-setup", type=Path)
    args = parser.parse_args()
    with (args.app / "Contents/Info.plist").open("rb") as f:
        info = plistlib.load(f)
    if (info["CFBundleIdentifier"] != BUNDLE_ID or info["CFBundleVersion"] != args.build
            or info["CFBundleShortVersionString"] != args.version or info["GitHubRepository"] != args.repository
            or info["SUFeedURL"] != f"https://github.com/{args.repository}/releases/latest/download/appcast.xml"
            or info.get("IELTSOfflineUpdate") or (args.app / "Contents/Resources/IELTS-Expert.ieltspack").exists()):
        raise SystemExit("Expected the standard app built for this release.")
    bin_dir = tools()
    if run(bin_dir / "generate_keys", "--account", BUNDLE_ID, "-p") != info["SUPublicEDKey"]:
        raise SystemExit("This Mac's Sparkle signing identity does not match the app.")
    release = Path("build/release")
    notes = Path("build/release-notes.md").read_text(encoding="utf-8").split("\n## ", 1)[0].partition("\n")[2].strip()
    signer = bin_dir / "sign_update"
    if args.windows_setup:
        if args.windows_setup.name != f"IELTS-Expert-{args.version}-Setup.exe":
            raise SystemExit("Windows installer version does not match the app.")
        sign_windows(args.windows_setup, release, info["SUPublicEDKey"], signer)
    standard = release / f"IELTS-Expert-{args.version}.dmg"
    if standard.exists():
        sign_feed(standard, release / "appcast.xml", info, notes, signer)
    offline = release / f"IELTS-Expert-Offline-Update-{args.version}.zip"
    offline_archive(args.app, offline)
    sign_feed(offline, release / "appcast-offline.xml", info, notes, signer)


if __name__ == "__main__":
    main()
