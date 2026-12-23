using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Practice;
using IELTSExpert.Shared;
using IELTSExpert.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Mock;

/// <summary>Puts papers together like in the real exam: drawn at random, and every part can be changed.</summary>
internal sealed partial class MockPage : UserControl, IMainPage
{
    private readonly Navigator navigator;
    private readonly PracticeContext context;
    private readonly Dictionary<Subject, PaperCard> cards = [];

    public MockPage(Navigator navigator, PracticeContext context)
    {
        this.navigator = navigator;
        this.context = context;
        IsTabStop = false;
        var title = new TextBlock { Text = SidebarSection.Mock.Label, Style = Styles.Find("TitleTextBlockStyle") };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        var column = new StackPanel { Spacing = 16, MaxWidth = 860, Padding = new Thickness(24, 20, 24, 24), Children = { title } };
        foreach (var (subject, summary) in new[]
        {
            (Subject.Listening, L.T("4 parts, 40 questions. The recording is played once only, followed by 2 minutes to check your answers.")),
            (Subject.Reading, L.T("3 passages, 40 questions, 60 minutes.")),
            (Subject.Writing, L.T("Task 1 and Task 2, 60 minutes. Not graded automatically.")),
        })
        {
            var card = new PaperCard(subject, summary, context.Content.Catalog, () => Draw(subject), () => Start(subject));
            cards[subject] = card;
            column.Children.Add(card);
            Draw(subject);
        }
        Content = Scrolling.Page(column, "mock-papers", SidebarSection.Mock.Label);
    }

    public void Refresh() { }

    public void TakeFocus()
    {
        // A paper is used once. The next one is drawn now, when the last one counts as done.
        foreach (var (subject, card) in cards)
        {
            if (card.Paper is not null) continue;
            Draw(subject);
            card.TakeFocus();
        }
    }

    private void Draw(Subject subject)
    {
        var attempted = subject == Subject.Writing ? context.Store.Essays().Select(essay => essay.UnitID) : context.Store.Attempts().SelectMany(attempt => attempt.UnitIDs);
        cards[subject].Paper = MockPaper.Draw(subject, context.Content.Catalog, attempted.ToHashSet(StringComparer.Ordinal), Random.Shared);
    }

    private void Start(Subject subject)
    {
        if (cards[subject].Paper is not { } paper) return;
        cards[subject].Paper = null;
        navigator.Open(subject == Subject.Writing ? new Activity.WritingMock(paper) : new Activity.Mock(subject, paper));
    }
}
