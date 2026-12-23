using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace IELTSExpert.Exam.Computer;

/// <summary>The radio button or checkbox of the exam style. It only draws; the button around it reacts.</summary>
internal sealed partial class ExamMark : UserControl
{
    private readonly ExamTheme theme;
    private readonly Shape frame;
    private readonly Shape inside;
    private readonly bool isMultiple;

    public ExamMark(ExamTheme theme, bool isMultiple)
    {
        this.theme = theme;
        this.isMultiple = isMultiple;
        var size = Math.Round(theme.Points * 0.95);
        Width = Height = size;
        IsTabStop = false;
        IsHitTestVisible = false;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        if (isMultiple)
        {
            frame = new Rectangle { RadiusX = 2.5, RadiusY = 2.5 };
            inside = new Polyline
            {
                Points = { new Point(size * 0.24, size * 0.52), new Point(size * 0.43, size * 0.71), new Point(size * 0.77, size * 0.3) },
                Stroke = theme[color => color.Background],
                StrokeThickness = size / 8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
            };
        }
        else
        {
            frame = new Ellipse();
            inside = new Ellipse { Fill = theme[color => color.Mark], Margin = new Thickness(size * 0.24) };
        }
        frame.StrokeThickness = 1.5;
        Content = new Grid { Children = { frame, inside } };
        Show(false);
    }

    public void Show(bool isChosen)
    {
        inside.Visibility = isChosen ? Visibility.Visible : Visibility.Collapsed;
        frame.Stroke = theme[color => isChosen ? color.Mark : color.Faint];
        frame.Fill = isChosen && isMultiple ? theme[color => color.Mark] : null;
    }
}
