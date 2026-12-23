using IELTSExpert.Core.Model;
using IELTSExpert.Core.Text;
using IELTSExpert.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Exam.Computer;

/// <summary>The grey box with the instructions of a part.</summary>
internal sealed partial class ExamBanner : UserControl
{
    public ExamBanner(ExamTheme theme, int part, IReadOnlyList<Inline> instructions)
    {
        IsTabStop = false;
        Content = new Border
        {
            Child = new StackPanel { Spacing = 6, Children = { theme.Label($"Part {part}", isBold: true), new AnnotatedText(new TextContent(instructions), new TextLook(theme, theme.Points)) } },
            Padding = new Thickness(16, 12, 16, 12),
            CornerRadius = new CornerRadius(4),
            Background = theme[color => color.Banner],
            BorderBrush = theme[color => color.BannerBorder],
            BorderThickness = new Thickness(1),
        };
    }
}
