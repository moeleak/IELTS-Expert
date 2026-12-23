using IELTSExpert.Exam.Computer;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace IELTSExpert.Text;

/// <summary>The styling of a piece of text.</summary>
/// <param name="Theme">Colours and font of the exam style; null in the native appearance.</param>
/// <param name="Size">Size of the text, without the scaling of Windows.</param>
/// <param name="IsArticle">Passages have wider lines in the native appearance. The exam style always has them.</param>
public sealed record TextLook(ExamTheme? Theme, double Size, bool IsBold = false, bool IsCentered = false, bool IsSecondary = false, bool IsArticle = false)
{
    private static readonly UISettings System = new();
    private static readonly Dictionary<(string Font, double Size, double Scale), (double Height, double Baseline)> Measured = [];

    public FontFamily Font => Theme is null ? FontFamily.XamlAutoFontFamily : ExamTheme.Font;

    /// <summary>Room between two lines.</summary>
    public double LineSpacing => Math.Round(Size * (Theme is not null || IsArticle ? 0.35 : 0.18));

    /// <summary>The height of a line without extra room, and the part of it above the baseline.</summary>
    public (double Height, double Baseline) Line
    {
        get
        {
            var key = (Font.Source, Size, System.TextScaleFactor);
            if (Measured.TryGetValue(key, out var known)) return known;
            var probe = new TextBlock { Text = "Ag", FontFamily = Font, FontSize = Size };
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return Measured[key] = (probe.DesiredSize.Height, probe.BaselineOffset);
        }
    }

    /// <summary>The height of a field of Windows between the words. It also grows with the text size of Windows.</summary>
    public double FieldHeight => Math.Max(32, Math.Ceiling(Line.Height + 13));

    /// <summary>
    /// Gives a control between the words a fixed height and puts its text, which has to be centred, on the baseline of the text around it.
    /// Without the margin its bottom edge would be on the baseline.
    /// </summary>
    public void PutInLine(FrameworkElement control, double height)
    {
        var (line, baseline) = Line;
        control.Height = height;
        control.Margin = new Thickness(0, 0, 0, -((height - line) / 2 + line - baseline));
    }
}
