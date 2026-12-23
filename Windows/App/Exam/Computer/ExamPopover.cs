using IELTSExpert.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace IELTSExpert.Exam.Computer;

/// <summary>
/// The box with Note and Highlight in the exam style: flat, with a thin frame, small corners and a little arrow, as in the computer-delivered exam.
/// </summary>
/// <remarks>
/// A flyout can't look like this, and it would swallow the click that closes it. This popup never takes the focus, so the selection stays visible.
/// </remarks>
internal sealed class ExamPopover : IClosable
{
    /// <summary>Between the line of text and the box; the arrow is inside this space.</summary>
    private const double Gap = 8;
    private const double Arrow = 5.5;
    /// <summary>The popup has a window of its own, which cuts off everything outside of its content. With the shadow, this window begins right below the text.</summary>
    private const double ArrowRoom = 6;

    private readonly Popup popup;
    private readonly Grid box;
    private readonly Path outline;
    private readonly FrameworkElement text;
    private readonly UIElement root;
    private readonly Rect line;
    private readonly PointerEventHandler closeOnPress;
    private readonly KeyEventHandler closeOnEscape;
    private readonly bool isFullScreen;
    private Size windowSize;
    private Point? shown;

    /// <param name="line">In the coordinates of <paramref name="text"/>. The box goes below it.</param>
    public ExamPopover(IReadOnlyList<AnnotationAction> actions, ExamTheme theme, FrameworkElement text, Rect line)
    {
        this.text = text;
        this.line = line;
        root = text.XamlRoot.Content;
        windowSize = text.XamlRoot.Size;
        isFullScreen = AppWindow.GetFromWindowId(text.XamlRoot.ContentIslandEnvironment.AppWindowId).Presenter.Kind == AppWindowPresenterKind.FullScreen;

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(1) };
        foreach (var action in actions) row.Children.Add(Button(action, theme));
        outline = new Path { Fill = theme[color => color.Background], Stroke = theme[color => color.PopoverFrame], StrokeThickness = 1 };
        // The canvas keeps the arrow out of the layout. Otherwise the box would grow by it with every frame.
        box = new Grid { Children = { new Canvas { Children = { outline } }, row }, Padding = new Thickness(0, ArrowRoom, 0, 0), RequestedTheme = theme.ElementTheme };
        AutomationProperties.SetAutomationId(box, "annotation-popover");
        AutomationProperties.SetName(box, "Annotations");
        popup = new Popup { Child = box, XamlRoot = text.XamlRoot, IsLightDismissEnabled = false, ShouldConstrainToRootBounds = false };

        closeOnPress = (_, _) => Close();
        closeOnEscape = (_, args) =>
        {
            if (args.Key != VirtualKey.Escape) return;
            args.Handled = true;
            Close();
        };
        // The click that closes the box still reaches whatever is under the pointer.
        root.AddHandler(UIElement.PointerPressedEvent, closeOnPress, true);
        root.PreviewKeyDown += closeOnEscape;
        CompositionTarget.Rendering += Follow;
        box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Place();
        popup.IsOpen = true;
    }

    public void Close()
    {
        if (!popup.IsOpen) return;
        CompositionTarget.Rendering -= Follow;
        root.RemoveHandler(UIElement.PointerPressedEvent, closeOnPress);
        root.PreviewKeyDown -= closeOnEscape;
        popup.IsOpen = false;
    }

    /// <summary>Scrolling moves the box along with the text. Resizing the window closes it, and so does scrolling the text out of sight.</summary>
    private void Follow(object? sender, object args)
    {
        if (!text.IsLoaded || text.XamlRoot.Size != windowSize || !IsLineVisible()) Close();
        else Place();
    }

    private bool IsLineVisible()
    {
        for (DependencyObject? parent = VisualTreeHelper.GetParent(text); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is not ScrollViewer viewer) continue;
            var visible = text.TransformToVisual(viewer).TransformBounds(line);
            if (visible.Bottom < 0 || visible.Top > viewer.ActualHeight) return false;
        }
        return true;
    }

    private void Place()
    {
        var target = text.TransformToVisual(null).TransformBounds(line);
        var size = new Size(box.DesiredSize.Width, box.DesiredSize.Height - ArrowRoom);
        var middle = target.X + target.Width / 2;
        var x = Math.Round(Math.Max(4, Math.Min(middle - size.Width / 2, windowSize.Width - 4 - size.Width)));
        // At the bottom of the window it reaches out of it, but not out of the screen.
        var y = target.Bottom + Gap;
        var place = new Point(x, Math.Round(y - Math.Max(0, y + size.Height - ScreenBottom(target))));
        if (place == shown) return;
        shown = place;
        popup.HorizontalOffset = place.X;
        popup.VerticalOffset = place.Y - ArrowRoom;
        outline.Data = Outline(size, Math.Clamp(middle - x, Arrow + 4, size.Width - Arrow - 4));
    }

    /// <summary>Where the screen ends, in the coordinates of the window. Only a window in full screen covers the taskbar.</summary>
    private double ScreenBottom(Rect target)
    {
        var corner = text.XamlRoot.CoordinateConverter.ConvertLocalToScreen(new Point(target.X, target.Bottom));
        var display = DisplayArea.GetFromPoint(corner, DisplayAreaFallback.Nearest);
        var area = isFullScreen ? display.OuterBounds : display.WorkArea;
        return target.Bottom + (area.Y + area.Height - corner.Y) / text.XamlRoot.RasterizationScale;
    }

    /// <summary>A rounded frame with an arrow at the top.</summary>
    private static PathGeometry Outline(Size size, double arrow)
    {
        // Half a pixel inside, so that the frame covers whole pixels.
        const double corner = 3.5, inset = 0.5;
        double right = size.Width - inset, bottom = size.Height - inset;
        var figure = new PathFigure { StartPoint = new Point(inset, inset + corner), IsClosed = true };
        void Line(double x, double y) => figure.Segments.Add(new LineSegment { Point = new Point(x, y) });
        void Corner(double x, double y) => figure.Segments.Add(new ArcSegment { Point = new Point(x, y), Size = new Size(corner, corner), SweepDirection = SweepDirection.Clockwise });
        Corner(inset + corner, inset);
        Line(arrow - Arrow, inset);
        Line(arrow, inset - Arrow);
        Line(arrow + Arrow, inset);
        Line(right - corner, inset);
        Corner(right, inset + corner);
        Line(right, bottom - corner);
        Corner(right - corner, bottom);
        Line(inset + corner, bottom);
        Corner(inset, bottom - corner);
        return new PathGeometry { Figures = { figure } };
    }

    /// <summary>An icon above a label. Only their colour changes under the pointer.</summary>
    private static Button Button(AnnotationAction action, ExamTheme theme)
    {
        var icon = Icon(action.Kind);
        var label = new TextBlock { Text = action.Title, FontFamily = ExamTheme.Font, FontSize = 12, LineHeight = 12, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextAlignment = TextAlignment.Center };
        void Paint(bool isHovering)
        {
            var brush = theme[color => isHovering ? color.PopoverHover : color.PopoverText];
            label.Foreground = brush;
            foreach (var path in icon.Children.OfType<Path>())
            {
                if (path.StrokeThickness > 1) path.Stroke = brush;
                else path.Fill = brush;
            }
        }
        Paint(false);
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["ExamPlainButtonStyle"],
            Padding = new Thickness(10, 10, 10, 9),
            Content = new StackPanel { Spacing = 6, Children = { icon, label } },
            AllowFocusOnInteraction = false,
            IsTabStop = false,
        };
        button.PointerEntered += (_, _) => Paint(true);
        button.PointerExited += (_, _) => Paint(false);
        button.Click += (_, _) => action.Perform();
        AutomationProperties.SetAutomationId(button, action.Id);
        AutomationProperties.SetName(button, action.Title.Replace('\n', ' '));
        return button;
    }

    private static Canvas Icon(AnnotationActionKind kind)
    {
        // Paths change the size of a stack panel, so give the icon a fixed one.
        var icon = new Canvas { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Center };
        icon.Children.Add(new Path { Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), Data(kind)), StrokeThickness = kind == AnnotationActionKind.Delete ? 2 : 1, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        return icon;
    }

    private static string Data(AnnotationActionKind kind) => kind switch
    {
        // A speech bubble with a tail at the bottom right and two quotation marks cut out.
        AnnotationActionKind.Note => "F0 M1,0 H15 A1,1 0 0 1 16,1 V12 A1,1 0 0 1 15,13 H1 A1,1 0 0 1 0,12 V1 A1,1 0 0 1 1,0 Z"
            + " M7,3 C5,3.4 4,5 4,7.5 A1.5,1.5 0 1 0 5.5,6 C5.6,5 6,4.3 7,4 Z M12,3 C10,3.4 9,5 9,7.5 A1.5,1.5 0 1 0 10.5,6 C10.6,5 11,4.3 12,4 Z M11.5,13 L16,16 V13 Z",
        // A marker standing on a line.
        AnnotationActionKind.Highlight => "M10,0.5 H12 A1,1 0 0 1 13,1.5 V7.5 A1,1 0 0 1 12,8.5 H10 A1,1 0 0 1 9,7.5 V1.5 A1,1 0 0 1 10,0.5 Z"
            + " M9.5,9 H12.5 V11.4 L9.5,13.2 Z M1,14 H12 A1,1 0 0 1 12,16 H1 A1,1 0 0 1 1,14 Z",
        // A bin with its lid.
        _ => "M2,4 H14 L12,15 H4 Z M1,1 H15",
    };
}
