using IELTSExpert.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Exam.Computer;

/// <summary>The time in the header. It flashes when 10 and 5 minutes remain.</summary>
internal sealed partial class ExamTimeLabel : UserControl
{
    private readonly TextBlock label;
    /// <summary>The time to the second. It stays the same object, because another one would close while someone reads it.</summary>
    private readonly ToolTip exact = new();

    public ExamTimeLabel(ExamTheme theme)
    {
        IsTabStop = false;
        Content = label = theme.FixedLabel("", 13);
        AutomationProperties.SetAutomationId(label, "exam-time");
        ToolTipService.SetToolTip(label, exact);
    }

    public void Show(double? remaining, double elapsed)
    {
        var isAlerting = CoreMethods.IsExamClockAlerting(remaining);
        var text = CoreMethods.ExamClockText(remaining, elapsed);
        if (label.Text != text) label.Text = text;
        label.FontWeight = isAlerting ? FontWeights.Bold : FontWeights.Normal;
        label.Opacity = isAlerting && (int)elapsed % 2 == 0 ? 0.25 : 1;
        exact.Content = CoreMethods.ClockText(remaining ?? elapsed);
    }
}
