namespace IELTSExpert.Core;

/// <summary>The rows of one section of the library, as they were when somebody asked for them. Only what is shown of them depends on the filters.</summary>
public sealed class LibraryList : IDisposable
{
    private readonly LibraryRows core;

    internal LibraryList(LibraryRows core)
    {
        this.core = core;
        Rows = core.Rows();
    }

    /// <summary>All of them, also those that the filters hide.</summary>
    public IReadOnlyList<LibraryRow> Rows { get; }

    /// <summary>What the menu of the filters offers.</summary>
    public FilterChoices Choices => core.Choices();

    /// <summary>Whether there are words to practise again, in the section of the spelling sets.</summary>
    public bool HasMisspelledWords => core.HasMisspelledWords();

    /// <summary>The rows to show, in their order.</summary>
    public IReadOnlyList<LibraryRow> Arranged(LibraryFilter filter, LibraryOrder order) => [.. core.Arranged(filter, order).Select(index => Rows[index])];

    public void Dispose() => core.Dispose();
}
