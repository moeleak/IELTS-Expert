using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace IELTSExpert.Text;

/// <summary>A field that becomes wider with a long answer.</summary>
public interface IGrowingField
{
    /// <summary>What the field needs to show all of its text.</summary>
    double NeededWidth { get; }

    event Action? NeededWidthChanged;
}

/// <summary>
/// Keeps the room for a field between the words, while the field itself is above the text. RichTextBlock takes the controls between its words out
/// and puts them in again when one of them changes its width, and a field would lose the cursor then.
/// </summary>
internal sealed partial class FieldRoom : Panel
{
    private readonly FrameworkElement field;
    private readonly Canvas canvas;

    /// <param name="field">An <see cref="IGrowingField"/> that <see cref="TextLook.PutInLine"/> has been called for.</param>
    /// <param name="canvas">Covers the text.</param>
    public FieldRoom(FrameworkElement field, Canvas canvas)
    {
        this.field = field;
        this.canvas = canvas;
        (Height, Margin, field.Margin) = (field.Height, field.Margin, default);
        canvas.Children.Add(field);
        ((IGrowingField)field).NeededWidthChanged += InvalidateMeasure;
        LayoutUpdated += (_, _) => PlaceField();
    }

    /// <summary>It becomes smaller when a table cell has less room, instead of being cut off.</summary>
    protected override Size MeasureOverride(Size availableSize) => new(Math.Min(((IGrowingField)field).NeededWidth, availableSize.Width), 0);

    private void PlaceField()
    {
        if (!IsLoaded || !canvas.IsLoaded || ActualWidth == 0) return;
        var place = TransformToVisual(canvas).TransformPoint(default);
        // Each change leads to another layout.
        if (IsOther(Canvas.GetLeft(field), place.X)) Canvas.SetLeft(field, place.X);
        if (IsOther(Canvas.GetTop(field), place.Y)) Canvas.SetTop(field, place.Y);
        if (IsOther(field.Width, ActualWidth)) field.Width = ActualWidth;
    }

    private static bool IsOther(double value, double other) => double.IsNaN(value) || Math.Abs(value - other) > 0.01;
}
