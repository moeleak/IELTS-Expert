using CommunityToolkit.Mvvm.ComponentModel;

namespace IELTSExpert.Core;

/// <summary>An object of the library as the views see it. It forwards calls, and reports each part of the state that is different afterwards once.</summary>
/// <remarks>The properties have the names of the parts of the state. They all come from the same copy, so nobody sees half of a change.</remarks>
public abstract class CoreMirror<TCore, TState> : ObservableObject, IMirror where TCore : class, IDisposable where TState : class
{
    private readonly SyncGroup group;
    private readonly Func<TCore, ulong> revision;
    private readonly Func<TCore, TState> read;
    private readonly List<string> changes = [];
    private ulong seen;
    private bool isClosed;

    private protected CoreMirror(SyncGroup group, TCore core, Func<TCore, ulong> revision, Func<TCore, TState> read)
    {
        this.group = group;
        Core = core;
        this.revision = revision;
        this.read = read;
        seen = revision(core);
        State = read(core);
        group.Add(this);
    }

    internal TCore Core { get; }

    private protected TState State { get; private set; }

    void IMirror.Read()
    {
        if (isClosed) return;
        // The other way round, a change on another thread between the two calls would be missed.
        var latest = revision(Core);
        if (latest != seen)
        {
            var before = State;
            (seen, State) = (latest, read(Core));
            foreach (var part in StateComparison.Changes(before, State)) Report(PropertyOf(part));
        }
        OnRead(Core);
    }

    void IMirror.Announce()
    {
        // While a view reacts to the first change, it may cause others and hear about all of them.
        while (changes is [var name, ..])
        {
            changes.RemoveAt(0);
            OnPropertyChanged(name);
        }
    }

    /// <summary>Calls the library. Views that are going away may still try it after the end, which does nothing.</summary>
    private protected void Call(Action<TCore> call)
    {
        if (isClosed) return;
        group.Thread.Verify();
        call(Core);
        group.Sync();
    }

    /// <summary>Asks for something that changes nothing.</summary>
    /// <param name="otherwise">The answer after the end.</param>
    private protected T Ask<T>(Func<TCore, T> ask, T otherwise) => isClosed ? otherwise : ask(Core);

    /// <summary>The property that shows a part of the state.</summary>
    private protected virtual string PropertyOf(string part) => part;

    /// <summary>Called after every comparison, for what isn't part of the state.</summary>
    private protected virtual void OnRead(TCore core) { }

    private protected void Report(string property)
    {
        if (!changes.Contains(property)) changes.Add(property);
    }

    /// <summary>Ends it and frees what the library holds. The properties keep their last values.</summary>
    /// <param name="close">What the library has to do first.</param>
    private protected void Close(Action<TCore>? close = null)
    {
        if (isClosed) return;
        group.Thread.Verify();
        close?.Invoke(Core);
        isClosed = true;
        changes.Clear();
        group.Remove(this);
        Core.Dispose();
    }
}
