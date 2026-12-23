using CommunityToolkit.Mvvm.ComponentModel;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Storage;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Core.Practice;

/// <summary>A single writing practice, or a mock exam with Tasks 1 and 2.</summary>
public sealed partial class WritingRun : ObservableObject, IDisposable
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1);

    private readonly PracticeContext context;
    private readonly Essay?[] essays;
    private readonly string[] texts;
    private readonly PersistentWrite submission;
    private PracticeClock? clock;
    private ITimer? saveTimer;
    private bool isDiscarded;
    private bool isDisposed;

    public WritingRun(IReadOnlyList<WritingTask> tasks, bool isMock, PracticeContext context)
    {
        this.context = context;
        submission = new PersistentWrite(context.Time);
        submission.Changed += () => OnPropertyChanged(nameof(IsSaved));
        Tasks = tasks;
        IsMock = isMock;
        Limit = (isMock ? MockPaper.Minutes : tasks[0].Minutes) * 60;
        essays = [.. tasks.Select(task => isMock ? null : context.Store.Draft(task.Id))];
        texts = [.. essays.Select(essay => essay?.Text ?? "")];
        Elapsed = essays.Max(essay => essay?.Elapsed) ?? 0;
        StartClock();
    }

    public IReadOnlyList<WritingTask> Tasks { get; }
    public bool IsMock { get; }

    /// <summary>In seconds.</summary>
    public double Limit { get; }

    /// <summary>The task on the screen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Task))]
    public partial int Index { get; set; }

    /// <summary>In seconds.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Remaining))]
    public partial double Elapsed { get; private set; }

    [ObservableProperty]
    public partial bool IsSubmitted { get; private set; }

    /// <summary>False while a finished version waits for a disk with free space.</summary>
    public bool IsSaved => submission.IsDone;

    public IReadOnlyList<string> Texts => texts;
    public WritingTask Task => Tasks[Index];
    public string PackID => context.Content.PackID;
    public RecordStore Store => context.Store;

    /// <summary>In seconds. A practice may go over time; the value is negative then.</summary>
    public double Remaining => Limit - Elapsed;

    public bool CanSubmit => texts.Any(text => text.Length > 0);

    /// <summary>The average completion of the word counts, up to 1.</summary>
    public double Progress => Tasks.Index().Average(item => Math.Min(1, WordCount(item.Index) / (double)Math.Max(1, item.Item.MinimumWords)));

    public int WordCount(int index) => WordCounter.Count(texts[index]);

    /// <summary>Changes the text of a task. It is saved once nothing was typed for a second.</summary>
    public void Write(string text, int index)
    {
        if (IsSubmitted || texts[index] == text) return;
        texts[index] = text;
        saveTimer?.Dispose();
        saveTimer = context.Time.CreateTimer(_ => Save(), null, SaveDelay, Timeout.InfiniteTimeSpan);
        ReportTexts();
    }

    /// <summary>A task without any text leaves no record.</summary>
    public void Save()
    {
        saveTimer?.Dispose();
        saveTimer = null;
        if (IsSubmitted || isDiscarded || isDisposed) return;
        Store.Save(Update());
    }

    public void Submit()
    {
        if (IsSubmitted) return;
        saveTimer?.Dispose();
        saveTimer = null;
        clock?.Dispose();
        Update();
        for (var index = 0; index < essays.Length; index++) essays[index] = essays[index] is { } essay ? essay with { SubmittedAt = context.Time.GetUtcNow() } : null;
        Essay[] submitted = [.. essays.OfType<Essay>()];
        submission.Run(() => Store.Save(submitted));
        IsSubmitted = true;
    }

    /// <summary>Starts a new draft from a finished version; the old version stays in the history.</summary>
    public void StartNewDraft(bool keepsText)
    {
        Array.Clear(essays);
        if (!keepsText) Array.Fill(texts, "");
        Elapsed = 0;
        IsSubmitted = false;
        StartClock();
        ReportTexts();
    }

    /// <summary>Leaves without keeping anything.</summary>
    public void Discard()
    {
        clock?.Dispose();
        Store.DeleteEssays([.. essays.OfType<Essay>().Select(essay => essay.Id)]);
        isDiscarded = true;
    }

    /// <summary>Saves and stops everything. Call it when the screen or the app closes.</summary>
    public void Dispose()
    {
        if (isDisposed) return;
        Save();
        submission.Dispose();
        isDisposed = true;
        clock?.Dispose();
    }

    private void ReportTexts()
    {
        OnPropertyChanged(nameof(Texts));
        OnPropertyChanged(nameof(CanSubmit));
        OnPropertyChanged(nameof(Progress));
    }

    private void StartClock()
    {
        clock?.Dispose();
        clock = new PracticeClock(context.Time, seconds =>
        {
            Elapsed += seconds;
            if (IsMock && Elapsed >= Limit) Submit();
        });
        clock.Start();
    }

    /// <summary>Brings the essays up to date and returns the ones that changed.</summary>
    private List<Essay> Update()
    {
        var now = context.Time.GetUtcNow();
        var changed = new List<Essay>();
        for (var index = 0; index < essays.Length; index++)
        {
            var isNew = essays[index] is null;
            if (isNew && texts[index].Length == 0) continue;
            var essay = essays[index] ?? new Essay { PackID = PackID, UnitID = Tasks[index].Id, StartedAt = now, UpdatedAt = now, IsMock = IsMock };
            if (!isNew && essay.Text == texts[index] && essay.Elapsed == Elapsed) continue;
            essay = essay with { Text = texts[index], Elapsed = Elapsed, UpdatedAt = now };
            essays[index] = essay;
            changed.Add(essay);
        }
        return changed;
    }
}
