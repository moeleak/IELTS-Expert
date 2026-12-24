namespace IELTSExpert.Core;

/// <summary>A spelling drill with its audio and records.</summary>
public sealed class SpellingRun : CoreMirror<CoreSpellingRun, SpellingRunState>, IDisposable
{
    private readonly HalfTexts<string> halves = new();
    private readonly SyncGroup group;

    internal SpellingRun(CoreSpellingRun core, SyncGroup group) : base(group, core, core => core.Revision(), core => core.State())
    {
        this.group = group;
        Title = core.Title();
        AudioPaths = core.AudioPaths();
    }

    public string Title { get; }

    /// <summary>The online pack fetches the audio of the whole set first, so that moving on doesn't have to wait.</summary>
    public IReadOnlyList<string> AudioPaths { get; }

    /// <summary>The word and how the drill goes. It is reported once after an answer and after a step, whatever is different then.</summary>
    public SpellingRunState Drill => State;

    /// <summary>What was typed.</summary>
    public string Input
    {
        get => halves.Typed(nameof(Input), State.Input);
        set
        {
            halves.Remember(nameof(Input), value);
            Call(core => core.SetInput(value));
        }
    }

    /// <summary>Why a sound can't be heard.</summary>
    public string? AudioError => State.AudioError;

    /// <summary>Return checks first, then moves on.</summary>
    public void Confirm() => Call(core => core.Confirm());

    /// <summary>Shows the answer, which counts as a mistake.</summary>
    public void Reveal() => Call(core => core.Reveal());

    /// <summary>Plays a sound of the pack and stops the one before. This returns as soon as it plays, or can't be played, or another one was chosen in the meantime.</summary>
    public async Task PlayAsync(string path)
    {
        await Ask(core => core.Play(path), Task.CompletedTask);
        group.Sync();
    }

    /// <summary>Stops the sound, also one that isn't loaded yet.</summary>
    public void Stop() => Call(core => core.Stop());

    /// <summary>Stops everything. Call it when the screen or the app closes.</summary>
    public void Dispose() => Close(core => core.Close());

    private protected override string PropertyOf(string part) => part is nameof(Input) or nameof(AudioError) ? part : nameof(Drill);
}
