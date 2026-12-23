using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Shared;
using IELTSExpert.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace IELTSExpert.Questions;

/// <summary>The gaps of matching questions.</summary>
internal static class Slots
{
    /// <param name="look">The text around the gap. Null when it has a line of its own, above a paragraph of the passage.</param>
    public static FrameworkElement Create(QuestionContext context, QuestionGroup group, MatchingContent matching, int number, TextLook? look)
    {
        var slot = context.Session.IsReview ? Blanks.Badge(context, number, look)
            : context.Theme is null ? new NativeSlot(context, group, matching, number, look)
            : new ExamSlot(context, group, matching, number, look);
        context.Places[number] = slot;
        return slot;
    }

    public static Option? Chosen(this MatchingContent matching, string label) => label.Length == 0 ? null : matching.Options.FirstOrDefault(option => option.Label == label);

    /// <summary>Lets options be dropped here.</summary>
    public static void AcceptOptions(this FrameworkElement slot, QuestionContext context, QuestionGroup group, MatchingContent matching, int number, Action<bool> highlight) =>
        context.Drag.AddTarget(slot, payload => payload.GroupID == group.Id, payload => context.Session.Place(payload, number, group, matching.Reusable), highlight);
}

/// <summary>The gap of the native appearance: a menu with all options.</summary>
internal sealed partial class NativeSlot : UserControl
{
    private const double LongestText = 230;

    public NativeSlot(QuestionContext context, QuestionGroup group, MatchingContent matching, int number, TextLook? look)
    {
        var session = context.Session;
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Left;
        var label = new TextBlock { FontSize = context.Size, MaxWidth = LongestText, TextTrimming = TextTrimming.CharacterEllipsis };
        var button = new DropDownButton { Content = label, VerticalAlignment = VerticalAlignment.Stretch, Padding = new Thickness(10, 0, 10, 0), MinWidth = 64 };
        var outline = new Border { Style = Styles.Find("OutlineStyle") };
        Content = new Grid { Children = { button, outline } };
        look?.PutInLine(this, Math.Max(32, Math.Round(look.Size * 1.4 + 12)));
        AutomationProperties.SetAutomationId(button, $"slot-{number}");
        AutomationProperties.SetName(button, L.T("Question %lld", number));

        var menu = new MenuFlyout();
        menu.Opening += (_, _) =>
        {
            session.Current = number;
            menu.Items.Clear();
            foreach (var option in matching.Options)
            {
                var item = new RadioMenuFlyoutItem { Text = option.FullTitle(), GroupName = context.GroupName($"slot-{number}"), IsChecked = option.Label == session.Response(number) };
                item.Click += (_, _) => session.Place(option.Label, number, group, matching.Reusable);
                menu.Items.Add(item);
            }
            if (!session.IsAnswered(number)) return;
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Controls.MenuItem(L.T("Clear"), () => session.Respond(number, null), "slot-clear"));
        };
        button.Flyout = menu;

        var isTargeted = false;
        void ShowOutline() => outline.Visibility = Controls.Visible(isTargeted || session.Current == number);
        this.AcceptOptions(context, group, matching, number, value =>
        {
            isTargeted = value;
            ShowOutline();
        });
        context.Follow(name =>
        {
            if (name is null or nameof(ExamSession.Current)) ShowOutline();
            if (name is not (null or nameof(ExamSession.Responses))) return;
            var title = matching.Chosen(session.Response(number))?.FullTitle();
            label.Text = title ?? $"{number}";
            label.Style = title is null ? Styles.Find("SecondaryTextStyle") : null;
            ToolTipService.SetToolTip(button, title);
            AutomationProperties.SetHelpText(button, title ?? L.T("Not answered"));
        });
    }
}

/// <summary>The dashed gap of the exam style. Drag an option in, or click an option and then the gap.</summary>
internal sealed partial class ExamSlot : TapTarget, IInlineControl
{
    private readonly QuestionContext context;
    private readonly QuestionGroup group;
    private readonly MatchingContent matching;
    private readonly int number;
    private readonly TextLook? look;
    private readonly ExamTheme theme;
    private readonly Rectangle frame = new() { RadiusX = 5, RadiusY = 5 };
    private readonly Grid grid;
    private Option? shown;
    private bool isTargeted;

    public ExamSlot(QuestionContext context, QuestionGroup group, MatchingContent matching, int number, TextLook? look)
    {
        this.context = context;
        this.group = group;
        this.matching = matching;
        this.number = number;
        this.look = look;
        theme = context.Theme!;
        frame.Fill = theme[color => color.Background];
        Content = grid = new Grid { Children = { frame } };
        HorizontalAlignment = look is null ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        AutomationProperties.SetAutomationId(this, $"slot-{number}");
        AutomationProperties.SetName(this, L.T("Question %lld", number));

        Activated = () => context.Session.TapGap(number, group, matching.Reusable);
        context.Drag.AddSource(this, () => Chosen is { } option ? new OptionPayload(group.Id, option.Label, number) : null, () => OptionBanks.ExamChip(theme, group, matching, Chosen!, isPicked: true), Activated);
        this.AcceptOptions(context, group, matching, number, value =>
        {
            isTargeted = value;
            ShowFrame();
        });
        var menu = new MenuFlyout();
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            if (Chosen is not null) menu.Items.Add(Controls.MenuItem("Remove", () => context.Session.Respond(number, null), "slot-remove"));
            else menu.Hide();
        };
        ContextFlyout = menu;
        context.Follow(name =>
        {
            if (name is null or nameof(ExamSession.Responses)) ShowOption();
            if (name is null or nameof(ExamSession.Current)) ShowFrame();
        });
    }

    public event Action? HeightChanged;

    private Option? Chosen => matching.Chosen(context.Session.Response(number));

    private void ShowOption()
    {
        var option = Chosen;
        if (Value is not null && option == shown) return;
        shown = option;
        var label = theme.Label(option?.ExamTitle(group.ShowsOptionLetters()) ?? $"{number}", isBold: option is null || matching.Headings);
        label.TextWrapping = TextWrapping.Wrap;
        label.Margin = new Thickness(8, 3, 8, 3);
        label.HorizontalAlignment = option is null ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        // Moving the option must not select the text around the gap.
        label.IsHitTestVisible = false;
        MinWidth = 130 * theme.Scale;
        if (look is not null)
        {
            // Inside a line, a control has to know its size.
            label.MaxWidth = 344 * theme.Scale;
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            look.PutInLine(this, Math.Max(Math.Round(26 * theme.Scale), Math.Ceiling(label.DesiredSize.Height)));
        }
        else
        {
            MinHeight = (option is null ? 40 : 26) * theme.Scale;
        }
        if (grid.Children.Count > 1) grid.Children.RemoveAt(1);
        grid.Children.Add(label);
        Value = option?.FullTitle() ?? L.T("Not answered");
        ShowFrame();
        HeightChanged?.Invoke();
    }

    private void ShowFrame()
    {
        var isEmpty = Chosen is null;
        var isCurrent = isTargeted || context.Session.Current == number;
        frame.Stroke = theme[color => isCurrent ? color.Accent : isEmpty ? color.Navigation : color.Chip];
        frame.StrokeThickness = isCurrent ? 2 : 1;
        // The lengths count in widths of the line.
        frame.StrokeDashArray = isEmpty ? isCurrent ? [2, 1.25] : [4, 2.5] : null;
    }
}
