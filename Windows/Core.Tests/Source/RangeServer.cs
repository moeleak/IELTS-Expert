using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using IELTSExpert.Core.Source;

namespace IELTSExpert.Core.Tests.Source;

/// <summary>Starts Pack/Tests/Support/range_server.py and tests over real HTTP connections.</summary>
internal sealed class RangeServer : IDisposable
{
    private readonly Process process;
    private readonly HttpFetcher fetcher = new();

    public RangeServer(string directory)
    {
        var script = Path.Combine(TestPaths.Repository, "Pack", "Tests", "Support", "range_server.py");
        process = Process.Start(new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3", [script, directory]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        // The server complains about every connection that a test closes early.
        process.BeginErrorReadLine();
        var line = process.StandardOutput.ReadLine() ?? throw new InvalidOperationException("The test server didn't start");
        Base = new Uri($"http://127.0.0.1:{line.Split(' ')[^1]}/");
    }

    public Uri Base { get; }

    public void Dispose()
    {
        process.Kill();
        process.WaitForExit();
        process.Dispose();
        fetcher.Dispose();
    }

    public Task FailAsync(string mode, int count = 1_000_000) => fetcher.FetchAsync(new Uri(Base, string.Create(CultureInfo.InvariantCulture, $"__fault?mode={mode}&count={count}")), 100, CancellationToken.None);

    /// <summary>The number of file requests received since the last call.</summary>
    public async Task<int> RequestsAsync() => (await RangesAsync()).Count;

    /// <summary>The ranges of the file requests received since the last call, such as "bytes=0-63".</summary>
    public async Task<IReadOnlyList<string?>> RangesAsync()
    {
        using var log = JsonDocument.Parse(await fetcher.FetchAsync(new Uri(Base, "__log"), 1 << 20, CancellationToken.None));
        return [.. log.RootElement.EnumerateArray().Select(request => request[1].GetString())];
    }
}
