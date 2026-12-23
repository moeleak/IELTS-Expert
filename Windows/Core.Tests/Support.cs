using System.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Library;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Storage;
using IELTSExpert.Core.Tests.Format;

namespace IELTSExpert.Core.Tests;

/// <summary>A clock that only moves when a test says so. Timers run during <see cref="Advance"/>, on the thread of the test.</summary>
internal sealed class ManualTime : TimeProvider
{
    private static readonly DateTimeOffset Start = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);

    private readonly List<ManualTimer> timers = [];
    private TimeSpan elapsed;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => elapsed.Ticks;
    public override DateTimeOffset GetUtcNow() => Start + elapsed;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, () => callback(state));
        timer.Change(dueTime, period);
        return timer;
    }

    public void Advance(double seconds)
    {
        var target = elapsed + TimeSpan.FromSeconds(seconds);
        while (timers.Where(timer => timer.Due <= target).MinBy(timer => timer.Due) is { } next)
        {
            elapsed = next.Due!.Value;
            next.Run();
        }
        elapsed = target;
    }

    /// <summary>The computer was busy or half asleep: time passes, but every timer runs only once.</summary>
    public void Jump(double seconds)
    {
        elapsed += TimeSpan.FromSeconds(seconds);
        foreach (var timer in timers.Where(timer => timer.Due <= elapsed).ToList()) timer.Run();
    }

    private sealed class ManualTimer : ITimer
    {
        private readonly ManualTime time;
        private readonly Action action;
        private TimeSpan period;

        public ManualTimer(ManualTime time, Action action)
        {
            this.time = time;
            this.action = action;
            time.timers.Add(this);
        }

        public TimeSpan? Due { get; private set; }

        public void Run()
        {
            Due = period > TimeSpan.Zero ? time.elapsed + period : null;
            action();
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            this.period = period;
            Due = dueTime < TimeSpan.Zero ? null : time.elapsed + dueTime;
            return true;
        }

        public void Dispose()
        {
            Due = null;
            time.timers.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Builds small question packs.</summary>
internal static class Make
{
    /// <summary>MP3 data with a constant rate, which plays for this many seconds.</summary>
    public static byte[] Sound(double seconds) => [0xFF, 0xFB, 0x90, 0x00, .. new byte[(int)(seconds * 16_000) - 4]];

    public static Question Question(int number, params string[] answers) => new() { Id = $"q{number}", Number = number, Prompt = [], Options = [], Answers = answers.Length > 0 ? answers : ["a"], Explanations = [] };

    public static QuestionGroup Group(string id, QuestionBody body, params Question[] questions) => new() { Id = id, Range = "", Instructions = [], Body = body, Questions = questions };

    public static IReadOnlyList<Option> Options(params string[] labels) => [.. labels.Select(label => new Option { Label = label, Text = label })];

    public static QuestionBody Completion => new QuestionBody.Completion { Content = [] };

    public static QuestionBody Matching(bool isReusable = false, bool isHeadings = false) =>
        new QuestionBody.Matching { Content = new MatchingContent { Content = [], Options = Options("A", "B", "C"), Reusable = isReusable, Headings = isHeadings } };

    public static QuestionBody MultiChoice => new QuestionBody.MultiChoice { Stem = [], Options = Options("A", "B", "C", "D") };

    public static ExamUnit Unit(string id, params QuestionGroup[] groups) => new() { Id = id, Subject = Subject.Reading, Title = $"Unit {id}", Part = 1, Instructions = [], Groups = groups };

    public static Transcript Transcript(params (int Index, int Start, int End)[] sentences) => new()
    {
        Segments =
        [
            new TranscriptSegment
            {
                Speaker = 0,
                Sentences = [.. sentences.Select(item => new TranscriptSentence
                {
                    Index = item.Index, Text = $"Sentence {item.Index}.", Start = item.Start, End = item.End,
                    Words = [new TranscriptWord("Sentence", item.Start, item.Start + 400), new TranscriptWord($"{item.Index}.", item.Start + 500, item.End)],
                })],
            },
        ],
    };

    public static SpellingItem Word(string word, string? audio = null) => new() { Id = word, Number = 1, Prefix = "", Suffix = "", Answers = [word], WordAudio = audio };
}

/// <summary>
/// An open question pack with two reading units (r1: questions 1–2, r2: 3–4), two listening units of 10 and 20 seconds (l1: 1–2, l2: 3–4),
/// both writing tasks, a spelling set and the opening and ending of a mock exam (4 and 6 seconds).
/// </summary>
internal sealed class PracticeFixture : IDisposable
{
    private readonly TemporaryDirectory directory;
    private readonly RecordDatabase database = new(":memory:");

    private PracticeFixture(LibraryContent content, TemporaryDirectory directory)
    {
        this.directory = directory;
        Content = content;
        Store = new RecordStore(database, content.PackID, Time);
        Context = new PracticeContext(content, Store, (_, format) =>
        {
            var output = new SilentAudioOutput(format.Duration, Time);
            Outputs.Add(output);
            return output;
        }, Time);
    }

    public ManualTime Time { get; } = new();
    public LibraryContent Content { get; }
    public RecordStore Store { get; }
    public PracticeContext Context { get; }

    /// <summary>From now on saving fails, as on a full disk.</summary>
    public void BlockWrites()
    {
        foreach (var table in new[] { "attempts", "essays" })
        {
            foreach (var change in new[] { "INSERT", "UPDATE" }) database.Execute($"CREATE TRIGGER block_{table}_{change} BEFORE {change} ON {table} BEGIN SELECT RAISE(ABORT, 'full'); END");
        }
    }

    public void AllowWrites()
    {
        foreach (var trigger in database.Query("SELECT name FROM sqlite_master WHERE type = 'trigger'", row => row.GetString(0))) database.Execute($"DROP TRIGGER {trigger}");
    }

    /// <summary>Every sound that was created, the latest last.</summary>
    public List<SilentAudioOutput> Outputs { get; } = [];

    public static async Task<PracticeFixture> CreateAsync()
    {
        var directory = new TemporaryDirectory();
        WritePack(directory["pack.ieltspack"], "test.pack");
        return new PracticeFixture(await LibraryContent.OpenAsync(await PackReader.OpenAsync(directory["pack.ieltspack"])), directory);
    }

    public static void WritePack(string file, string packID, string version = "1")
    {
        static ExamUnit Unit(string id, Subject subject, int part, params Question[] questions) => Make.Unit(id, Make.Group($"{id}g", Make.Completion, questions)) with
        {
            Subject = subject, Part = part, Audio = subject == Subject.Listening ? $"media/{id}.mp3" : null,
        };
        ExamUnit[] units =
        [
            Unit("r1", Subject.Reading, 1, Make.Question(1, "tea"), Make.Question(2, "milk")),
            Unit("r2", Subject.Reading, 2, Make.Question(3, "road"), Make.Question(4, "town")),
            Unit("l1", Subject.Listening, 1, Make.Question(1, "tea") with { Evidence = [1, 2] }, Make.Question(2, "milk")),
            Unit("l2", Subject.Listening, 2, Make.Question(3, "road") with { Evidence = [5] }, Make.Question(4, "town")),
        ];
        WritingTask[] tasks =
        [
            new() { Id = "w1", Title = "A chart", Task = 1, Category = WritingCategory.DataChart, Prompt = ["Summarise the chart."] },
            new() { Id = "w2", Title = "An essay", Task = 2, Category = WritingCategory.Opinion, Prompt = ["Do you agree?"] },
        ];
        var spelling = new SpellingSet { Id = "s1", Title = "Words", Items = [Make.Word("France", "media/word.mp3"), Make.Word("director")] };
        var catalog = new Catalog
        {
            Albums = [new Album { Id = "a1", Title = "Album", Subject = Subject.Reading, UnitIDs = ["r2"] }],
            Exams = [.. units.Select(unit => new ExamSummary { Id = unit.Id, Subject = unit.Subject, Title = unit.Title, Part = unit.Part, QuestionCount = 2, Kinds = [QuestionKind.Completion], Media = unit.Audio is null ? [] : [unit.Audio] })],
            Writing = [.. tasks.Select(task => new WritingSummary { Id = task.Id, Title = task.Title, Task = task.Task, Category = task.Category })],
            Spelling = [new DrillSummary { Id = "s1", Subject = Subject.Listening, Title = "Words", ItemCount = 2 }],
            Recall = [new DrillSummary { Id = "c1", Subject = Subject.Reading, Title = "Recall", ItemCount = 3 }],
            IntroAudio = "media/intro.mp3",
            OutroAudio = "media/outro.mp3",
        };
        using var writer = new PackWriter(file);
        foreach (var (name, seconds) in new[] { ("intro", 4), ("l1", 10), ("l2", 20), ("outro", 6), ("word", 1) }) writer.Add(Make.Sound(seconds), $"media/{name}.mp3", PackEntryKind.Audio);
        foreach (var unit in units) writer.Add(CoreJson.Write(unit), PackPath.Exam(unit.Id), PackEntryKind.Json);
        writer.Add(CoreJson.Write(Make.Transcript((0, 500, 2000), (1, 3000, 4000), (2, 5000, 6000))), PackPath.Transcript("l1"), PackEntryKind.Json);
        writer.Add(CoreJson.Write(Make.Transcript((4, 1000, 2000), (5, 12_000, 14_000))), PackPath.Transcript("l2"), PackEntryKind.Json);
        foreach (var task in tasks) writer.Add(CoreJson.Write(task), PackPath.Writing(task.Id), PackEntryKind.Json);
        writer.Add(CoreJson.Write(spelling), PackPath.Spelling("s1"), PackEntryKind.Json);
        writer.BeginTail();
        writer.Add(CoreJson.Write(catalog), PackPath.Catalog, PackEntryKind.Json);
        var counts = new PackCounts { Listening = 2, Reading = 2, Writing = 2, Spelling = 1, Recall = 0, Questions = 8, Media = 5 };
        writer.Add(CoreJson.Write(new PackManifest { PackID = packID, ContentVersion = version, SchemaVersion = 1, Title = "Test", CreatedAt = "", Counts = counts }), PackPath.Manifest, PackEntryKind.Json);
        writer.Finish();
    }

    public void Dispose()
    {
        Content.Dispose();
        database.Dispose();
        directory.Dispose();
    }
}

/// <summary>Holds a file as another program does, so that nobody else can open it.</summary>
internal sealed class HeldFile : IDisposable
{
    private readonly string path;
    private readonly FileStream? stream;
    private readonly UnixFileMode mode;

    public HeldFile(string path)
    {
        this.path = path;
        if (OperatingSystem.IsWindows())
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return;
        }
        mode = File.GetUnixFileMode(path);
        File.SetUnixFileMode(path, UnixFileMode.None);
    }

    /// <summary>On Linux an administrator can open every file.</summary>
    public static bool IsPossible => OperatingSystem.IsWindows() || !Environment.IsPrivilegedProcess;

    public void Dispose()
    {
        if (OperatingSystem.IsWindows()) stream?.Dispose();
        else File.SetUnixFileMode(path, mode);
    }
}

/// <summary>Records which properties were reported as changed.</summary>
internal sealed class ChangeLog
{
    private readonly List<string> names = [];

    public ChangeLog(INotifyPropertyChanged source) => source.PropertyChanged += (_, args) => names.Add(args.PropertyName ?? "");

    /// <summary>The changes since the last call.</summary>
    public string Take()
    {
        var result = string.Join(' ', names);
        names.Clear();
        return result;
    }
}
