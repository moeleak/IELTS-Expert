using System.Text;
using System.Text.Json;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Update;

namespace IELTSExpert.Core.Tests.Update;

[TestClass]
public class UpdateTests
{
    [TestMethod]
    [DataRow("https://bucket.example.com/ielts")]
    [DataRow("https://bucket.example.com/ielts/")]
    public void PackReleaseOnlyResolvesInsideTheBucket(string folder)
    {
        static PackRelease Release(string file) => new() { PackID = "p", Version = "2", File = file, Size = 1, MinimumAppVersion = "1.2" };
        var bucket = new Uri(folder);
        Assert.AreEqual("https://bucket.example.com/ielts/IELTS-Expert-2.ieltspack", Release("IELTS-Expert-2.ieltspack").AddressIn(bucket).AbsoluteUri);
        foreach (var bad in new[] { "../x.ieltspack", "https://evil.com/x.ieltspack", "x.dmg", ".ieltspack", "a b.ieltspack", "" }) Assert.ThrowsExactly<PackException>(() => Release(bad).AddressIn(bucket));
        Assert.IsTrue(Release("x").IsNewer("1.9") && !Release("x").IsNewer("2.0"));
        Assert.IsTrue(Release("x").Supports("1.10") && !Release("x").Supports("1.1.9"));
    }

    private static AppRelease Release(string tag = "v1.10.0", bool draft = false, bool prerelease = false, string address = "https://github.com/me/ielts/releases/download/v1.10.0/IELTS-Expert-1.10.0-Setup.exe")
    {
        var json = $$"""
            {"tag_name":"{{tag}}","body":"Notes","draft":{{(draft ? "true" : "false")}},"prerelease":{{(prerelease ? "true" : "false")}},"extra":1,
             "assets":[{"name":"IELTS-Expert-1.10.0.dmg","browser_download_url":"https://github.com/me/ielts/releases/download/v1.10.0/IELTS-Expert-1.10.0.dmg","size":5},
                       {"name":"IELTS-Expert-1.10.0-Setup.exe","browser_download_url":"{{address}}","size":5}]}
            """;
        return CoreJson.Read<AppRelease>(Encoding.UTF8.GetBytes(json)) ?? throw new JsonException("not a release");
    }

    [TestMethod]
    public void InstallerOnlyComesFromTheRepository()
    {
        Assert.IsTrue(Release().IsNewer("1.9.0") && !Release().IsNewer("1.10"));
        Assert.IsFalse(Release(draft: true).IsNewer("1.0") || Release(prerelease: true).IsNewer("1.0") || Release(tag: "nightly").IsNewer("1.0"));
        Assert.IsNotNull(Release().Installer("Me/ielts"));
        Assert.IsNull(Release().Installer("other/ielts"));
        Assert.IsNull(Release(tag: "v1.11.0").Installer("me/ielts"));
        Assert.IsNull(Release(address: "http://github.com/me/ielts/releases/download/a.exe").Installer("me/ielts"));
        Assert.IsNull(Release(address: "https://evil.com/me/ielts/releases/download/a.exe").Installer("me/ielts"));
        Assert.IsNull(Release(address: "https://github.com/me/ielts/releases/download/../../../../evil/x/releases/a.exe").Installer("me/ielts"));
    }

    [TestMethod]
    [DataRow("- **New:** dictation\n- See [the guide](https://example.org/a_b) and `make sample`", "• New: dictation\n• See the guide and make sample")]
    [DataRow("### Fixed\n  * a\n\n1. 2 ** 3 is 8, snake_case__name", "Fixed\n  • a\n\n1. 2 ** 3 is 8, snake_case__name")]
    [DataRow("- 听力、阅读做题与复盘，支持**定位原文**", "• 听力、阅读做题与复盘，支持定位原文")]
    [DataRow("", "")]
    public void NotesAreShownWithoutMarkdown(string markdown, string expected) => Assert.AreEqual(expected, ReleaseNotes.Plain(markdown));
}
