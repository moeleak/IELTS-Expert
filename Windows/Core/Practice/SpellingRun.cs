using CommunityToolkit.Mvvm.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Localization;

namespace IELTSExpert.Core.Practice;

/// <summary>A spelling drill with its audio and records.</summary>
public sealed partial class SpellingRun(string title, IEnumerable<SpellingEntry> entries, PracticeContext context) : ObservableObject, IDisposable
{
    private AudioPlayer? player;
    private CancellationTokenSource? loading;
    private bool isDisposed;

    public string Title => title;

    /// <summary>Reported as changed after every answer and step.</summary>
    public SpellingDrill Drill { get; } = new(entries);

    [ObservableProperty]
    public partial string Input { get; set; } = "";

    [ObservableProperty]
    public partial string? AudioError { get; private set; }

    /// <summary>The online pack fetches the audio of the whole set first, so that moving on doesn't have to wait.</summary>
    public IReadOnlyList<string> AudioPaths => [.. Drill.Queue.SelectMany(entry => new[] { entry.Item.SentenceAudio, entry.Item.WordAudio }).OfType<string>()];

    public static async Task<SpellingRun> OpenAsync(string unitID, PracticeContext context, CancellationToken cancellation = default)
    {
        var set = await context.Content.Reader.SpellingAsync(unitID, cancellation);
        return new SpellingRun(set.Title, set.Items.Select(item => new SpellingEntry(unitID, item)), context);
    }

    /// <summary>Every word that was misspelled and not yet spelled correctly.</summary>
    public static async Task<SpellingRun> MistakesAsync(PracticeContext context, CancellationToken cancellation = default)
    {
        var entries = new List<SpellingEntry>();
        foreach (var (unitID, items) in context.Store.SpellingMistakes().OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            // The set may be missing from a newer version of the pack.
            if (context.Content.Catalog.Spelling.All(set => set.Id != unitID)) continue;
            var set = await context.Content.Reader.SpellingAsync(unitID, cancellation);
            entries.AddRange(set.Items.Where(item => items.Contains(item.Id)).Select(item => new SpellingEntry(unitID, item)));
        }
        return new SpellingRun(L.T("Practise Misspelled Words"), entries, context);
    }

    /// <summary>Return checks first, then moves on.</summary>
    public void Confirm()
    {
        if (Drill.Current is not { } entry) return;
        if (Drill.Feedback is not null)
        {
            Drill.Advance();
            Input = "";
        }
        else if (string.IsNullOrWhiteSpace(Input) || Drill.Check(Input) is not { } isCorrect)
        {
            return;
        }
        else
        {
            context.Store.RecordSpelling(entry.UnitID, entry.Id, isCorrect);
        }
        OnPropertyChanged(nameof(Drill));
    }

    /// <summary>Shows the answer, which counts as a mistake.</summary>
    public void Reveal()
    {
        if (Drill.Current is not { } entry || Drill.Feedback is not null) return;
        Drill.Check("");
        context.Store.RecordSpelling(entry.UnitID, entry.Id, isCorrect: false);
        OnPropertyChanged(nameof(Drill));
    }

    /// <summary>Plays a sound of the pack and stops the one before. Null only stops.</summary>
    public async Task PlayAsync(string? path)
    {
        Stop();
        if (path is null || isDisposed) return;
        var cancellation = loading = new CancellationTokenSource();
        try
        {
            var track = await context.Content.TrackAsync(path, cancellation: cancellation.Token);
            if (cancellation.IsCancellationRequested) return;
            player = new AudioPlayer([track], context.Audio, context.Time);
            player.PropertyChanged += (sender, args) => { if (args.PropertyName == nameof(AudioPlayer.Error) && sender == player && player?.Error is { } reason) Report(reason); };
            AudioError = null;
            player.Play();
        }
        catch (OperationCanceledException) { }
        catch (PackException error) when (!cancellation.IsCancellationRequested) { Report(error.Kind == PackErrorKind.Audio ? error.Detail : error.Message); }
        catch (PackException) { }
    }

    public void Stop()
    {
        loading?.Cancel();
        loading = null;
        player?.Dispose();
        player = null;
    }

    public void Dispose()
    {
        isDisposed = true;
        Stop();
    }

    private void Report(string reason) => AudioError = L.T("Can’t play the audio: %@", reason);
}
