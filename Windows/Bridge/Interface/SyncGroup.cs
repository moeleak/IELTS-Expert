namespace IELTSExpert.Core;

/// <summary>Keeps a copy of something in the library.</summary>
internal interface IMirror
{
    /// <summary>Brings the copy up to date without telling anybody.</summary>
    void Read();

    /// <summary>Tells the views what has changed.</summary>
    void Announce();
}

/// <summary>
/// Objects of the library that change each other, such as a run, its session, its player and the records.
/// After a call to one of them, all of them are compared here.
/// </summary>
internal sealed class SyncGroup(InterfaceThread thread)
{
    private IMirror[] members = [];

    public InterfaceThread Thread => thread;

    public void Add(IMirror member) => members = [.. members, member];

    public void Remove(IMirror member) => members = [.. members.Where(other => other != member)];

    public void Sync()
    {
        thread.Verify();
        // All copies are complete before the first view hears about it. A view may call the library again, which leads back to this place.
        foreach (var member in members) member.Read();
        foreach (var member in members) member.Announce();
    }
}
