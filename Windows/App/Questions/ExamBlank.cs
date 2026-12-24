using IELTSExpert.Core;
using IELTSExpert.Exam.Computer;
using IELTSExpert.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace IELTSExpert.Questions;

/// <summary>A blank in the exam style. It shows the bold question number in the centre while it is empty and doesn't have the cursor.</summary>
public sealed partial class ExamBlank : UserControl, IGrowingField
{
    /// <summary>The padding, the border and some room for the cursor.</summary>
    private const double Frame = 24;

    private readonly TextBlock number;
    private readonly ExamTheme theme;

    public ExamBlank(int number, TextLook look)
    {
        theme = look.Theme ?? throw new ArgumentException("The exam style needs its colours", nameof(look));
        Input = new AnswerBox
        {
            Style = (Style)Application.Current.Resources["ExamTextBoxStyle"],
            FontFamily = look.Font,
            FontSize = look.Size,
            Foreground = theme[color => color.Text],
            Background = theme[color => color.Background],
            BorderBrush = theme[color => color.Control],
            RequestedTheme = theme.ElementTheme,
        };
        this.number = new TextBlock
        {
            Text = $"{number}",
            FontFamily = look.Font,
            FontSize = look.Size,
            FontWeight = FontWeights.Bold,
            Foreground = theme[color => color.Text],
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        AutomationProperties.SetAccessibilityView(this.number, AccessibilityView.Raw);
        AutomationProperties.SetAutomationId(Input, $"blank-{number}");
        AutomationProperties.SetName(Input, L.T("Question %lld", number));
        IsTabStop = false;
        // The height also grows with the text size of Windows.
        look.PutInLine(this, Math.Max(Math.Round(24 * theme.Scale), Math.Ceiling(look.Line.Height + 4)));
        Content = new Grid { Children = { Input, this.number } };
        Input.TextChanged += (_, _) =>
        {
            ShowNumber();
            NeededWidthChanged?.Invoke();
        };
        // WinUI doesn't report the text that a field already has when it appears.
        Input.Loaded += (_, _) => ShowNumber();
        Input.GotFocus += (_, _) => ShowNumber();
        Input.LostFocus += (_, _) => ShowNumber();
    }

    public event Action? NeededWidthChanged;

    public AnswerBox Input { get; }

    /// <summary>It grows with a long answer, as in the computer-delivered exam.</summary>
    public double NeededWidth => Math.Max(140 * theme.Scale, Input.TextWidth + Frame);

    public bool IsCurrent
    {
        set
        {
            Input.BorderBrush = theme[color => value ? color.Accent : color.Control];
            Input.BorderThickness = new Thickness(value ? 2 : 1);
        }
    }

    /// <summary>It becomes smaller when a table cell has less room, instead of being cut off.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        var width = Math.Min(NeededWidth, availableSize.Width);
        return new Size(width, base.MeasureOverride(new Size(width, availableSize.Height)).Height);
    }

    private void ShowNumber() => number.Visibility = Input.Text.Length == 0 && !Input.HasCursor ? Visibility.Visible : Visibility.Collapsed;
}
