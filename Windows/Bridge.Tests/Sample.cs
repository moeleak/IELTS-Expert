using System.Diagnostics;

namespace IELTSExpert.Core.Tests;

/// <summary>
/// The question pack with made-up content, opened as in the app. It has the units sample-r1 to sample-r3 and sample-l1 to sample-l4,
/// the writing tasks sample-w1 and sample-w2, the spelling set sample-s1 and the recall document sample-m1.
/// </summary>
internal sealed class Sample : IDisposable
{
    public static readonly string File = Path.Combine(AppContext.BaseDirectory, "sample.ieltspack");

    private readonly RecordDatabase database;
    private readonly HttpFetcher fetcher = LibraryModel.CreateFetcher();

    private Sample()
    {
        Settings = new AppSettings(Directory["Settings.json"]);
        Configuration = new AppConfiguration(BuildInfo.Version, Directory.Path, TestPackAddress: "http://127.0.0.1:1/");
        Library = new LibraryModel(Configuration, Settings, fetcher);
        database = new RecordDatabase(Configuration.Records());
        database.Failed += Failures.Add;
    }

    public TemporaryDirectory Directory { get; } = new();
    public ManualTime Time { get; } = new();
    public AppSettings Settings { get; }
    public AppConfiguration Configuration { get; }
    public LibraryModel Library { get; }
    public RecordStore Store { get; private set; } = null!;
    public PracticeContext Context { get; private set; } = null!;

    /// <summary>What the database has reported.</summary>
    public List<string> Failures { get; } = [];

    /// <summary>Every sound that was created, the latest last.</summary>
    public List<SilentAudioOutput> Outputs { get; } = [];

    /// <summary>While this is set, no sound can be created for this reason.</summary>
    public string? AudioDefect { get; set; }

    /// <summary>Called on a thread of the library before a sound is created.</summary>
    public Action? CreatingOutput { get; set; }

    public static async Task<Sample> OpenAsync()
    {
        var sample = new Sample();
        // Tests delete or move the file.
        var file = sample.Directory["pack.ieltspack"];
        System.IO.File.Copy(File, file);
        Assert.IsNull(await sample.Library.OpenCustomPackAsync(file));
        var content = sample.Library.Content!;
        sample.Store = sample.CreateStore();
        sample.Context = new PracticeContext(content, sample.Store, sample.CreateOutput, sample.Time);
        return sample;
    }

    /// <summary>The same records once more.</summary>
    public RecordStore CreateStore() => new(database, Library.Content!.PackId());

    public void DamageRecords() => Script("for t in ('attempts', 'mistakes'): db.execute(f'DROP TABLE {t}')");

    /// <summary>From now on saving fails, as on a full disk.</summary>
    public void BlockWrites() => Script("for t in ('attempts', 'essays'):\n for c in ('INSERT', 'UPDATE'): db.execute(f\"CREATE TRIGGER block_{t}_{c} BEFORE {c} ON {t} BEGIN SELECT RAISE(ABORT, 'full'); END\")");

    public void AllowWrites() => Script("for t in ('attempts', 'essays'):\n for c in ('INSERT', 'UPDATE'): db.execute(f'DROP TRIGGER block_{t}_{c}')");

    public void Dispose()
    {
        Library.Dispose();
        database.Dispose();
        fetcher.Dispose();
        Directory.Dispose();
    }

    private SilentAudioOutput CreateOutput(byte[] data, AudioFormat format)
    {
        CreatingOutput?.Invoke();
        if (AudioDefect is { } reason) throw new InvalidOperationException(reason);
        var output = new SilentAudioOutput(format.Duration, Time);
        lock (Outputs) Outputs.Add(output);
        return output;
    }

    private void Script(string code)
    {
        using var process = Process.Start(OperatingSystem.IsWindows() ? "python" : "python3", ["-c", $"import sqlite3, sys\ndb = sqlite3.connect(sys.argv[1], isolation_level=None)\n{code}", Configuration.Records()]);
        process.WaitForExit();
        Assert.AreEqual(0, process.ExitCode);
    }
}
