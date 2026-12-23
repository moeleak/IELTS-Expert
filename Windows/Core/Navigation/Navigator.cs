using CommunityToolkit.Mvvm.ComponentModel;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Navigation;

public enum SidebarSection
{
    Listening,
    Reading,
    Writing,
    Intensive,
    Spelling,
    Recall,
    Mock,
    History,
    Mistakes,
}

public static class SidebarSections
{
    extension(SidebarSection section)
    {
        public string Label => section switch
        {
            SidebarSection.Listening => L.T("Listening"),
            SidebarSection.Reading => L.T("Reading"),
            SidebarSection.Writing => L.T("Writing"),
            SidebarSection.Intensive => L.T("Intensive Listening"),
            SidebarSection.Spelling => L.T("Spelling"),
            SidebarSection.Recall => L.T("Recall"),
            SidebarSection.Mock => L.T("Mock Exam"),
            SidebarSection.History => L.T("History"),
            _ => L.T("Mistakes"),
        };

        /// <summary>For tests, such as sidebar-reading.</summary>
        public string Identifier => $"sidebar-{section.ToString().ToLowerInvariant()}";

        public Subject Subject => section switch
        {
            SidebarSection.Reading => Subject.Reading,
            SidebarSection.Writing => Subject.Writing,
            _ => Subject.Listening,
        };

        /// <summary>English in every language.</summary>
        public string PartTitle => section.Subject.PartName;

        /// <summary>Lists the units of the pack, which have question types and are downloaded one by one.</summary>
        public bool UsesExams => section is SidebarSection.Listening or SidebarSection.Reading or SidebarSection.Intensive;
    }
}

/// <summary>A task that fills the window. The sidebar and update notices are hidden while it runs.</summary>
public abstract record Activity
{
    private Activity() { }

    /// <summary>Continues an unfinished attempt. Without one, reviews the last submitted attempt, or starts the first one.</summary>
    public sealed record Exercise(string UnitID) : Activity;

    /// <summary>Continues an unfinished attempt, or starts a new one.</summary>
    public sealed record Practice(string UnitID) : Activity;

    /// <summary>Continues or reviews a particular attempt.</summary>
    public sealed record Resume(Guid AttemptID) : Activity;
    public sealed record Mock(Subject Subject, IReadOnlyList<string> UnitIDs) : Activity;
    public sealed record Mistake(string UnitID, int Number, string Response) : Activity;
    public sealed record Writing(string UnitID) : Activity;
    public sealed record WritingMock(IReadOnlyList<string> UnitIDs) : Activity;
    public sealed record Intensive(string UnitID) : Activity;
    public sealed record Spelling(string UnitID) : Activity;
    public sealed record SpellingMistakes : Activity;
    public sealed record Recall(string UnitID) : Activity;

    /// <summary>The activity that a unit opens in a section of the sidebar.</summary>
    public static Activity ForUnit(string unitID, SidebarSection section) => section switch
    {
        SidebarSection.Writing => new Writing(unitID),
        SidebarSection.Intensive => new Intensive(unitID),
        SidebarSection.Spelling => new Spelling(unitID),
        SidebarSection.Recall => new Recall(unitID),
        _ => new Exercise(unitID),
    };
}

public sealed partial class Navigator : ObservableObject
{
    [ObservableProperty]
    public partial SidebarSection Section { get; set; }

    /// <summary>Null while the library is shown.</summary>
    [ObservableProperty]
    public partial Activity? Activity { get; private set; }

    public void Open(Activity activity) => Activity = activity;

    public void Close() => Activity = null;
}
