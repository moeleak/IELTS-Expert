using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;

namespace IELTSExpert.Questions;

/// <summary>An option that is being moved. <paramref name="Source"/> is the gap it comes from, or null for the list of options.</summary>
public sealed record OptionPayload(string GroupId, string Label, int? Source = null);

/// <summary>
/// Dragging of options into gaps, between gaps and back to the list.
/// </summary>
/// <remarks>
/// It follows the pointer itself. The drag and drop of Windows does nothing when the app runs as administrator (microsoft-ui-xaml #7690).
/// </remarks>
public sealed class OptionDrag
{
    private const double DragDistance = 4;
    /// <summary>Scrolling starts this close to the edge.</summary>
    private const double EdgeDistance = 36;

    private readonly Dictionary<UIElement, Target> targets = [];
    private Drag? current;

    private sealed record Target(Func<OptionPayload, bool> Accepts, Action<OptionPayload> Drop, Action<bool> Highlight);

    private sealed class Drag(FrameworkElement source, Pointer pointer, Point start, OptionPayload payload, Func<UIElement> createPreview)
    {
        public FrameworkElement Source => source;
        public Pointer Pointer => pointer;
        public Point Start => start;
        public OptionPayload Payload => payload;
        public Func<UIElement> CreatePreview => createPreview;
        public Popup? Preview { get; set; }
        public Target? Target { get; set; }
        public Point Position { get; set; }
    }

    /// <summary>Makes a control draggable. A press without movement is a tap.</summary>
    /// <param name="payload">The option in the control; null when it is empty.</param>
    /// <param name="preview">What follows the pointer.</param>
    public void AddSource(FrameworkElement element, Func<OptionPayload?> payload, Func<UIElement> preview, Action tap)
    {
        // Touch would scroll the page otherwise.
        element.ManipulationMode = ManipulationModes.None;
        element.PointerPressed += (_, args) =>
        {
            var point = args.GetCurrentPoint(null);
            if (current is not null || point.PointerDeviceType == PointerDeviceType.Mouse && !point.Properties.IsLeftButtonPressed) return;
            // The text around a gap must not start a selection.
            args.Handled = true;
            if (!element.CapturePointer(args.Pointer)) return;
            current = new Drag(element, args.Pointer, point.Position, payload() ?? new OptionPayload("", ""), preview);
        };
        element.PointerMoved += (_, args) =>
        {
            if (current is not { } drag || drag.Source != element) return;
            args.Handled = true;
            Move(drag, args.GetCurrentPoint(null).Position);
        };
        element.PointerReleased += (_, args) =>
        {
            if (current is not { } drag || drag.Source != element) return;
            args.Handled = true;
            var isTap = drag.Preview is null;
            var target = drag.Target;
            End();
            if (isTap) tap();
            else target?.Drop(drag.Payload);
        };
        element.PointerCaptureLost += (_, _) => { if (current?.Source == element) End(); };
        element.Unloaded += (_, _) => { if (current?.Source == element) End(); };
    }

    public void AddTarget(UIElement element, Func<OptionPayload, bool> accepts, Action<OptionPayload> drop, Action<bool> highlight) =>
        targets[element] = new Target(accepts, drop, highlight);

    private void Move(Drag drag, Point position)
    {
        drag.Position = position;
        if (drag.Preview is null)
        {
            var hasMoved = Math.Abs(position.X - drag.Start.X) >= DragDistance || Math.Abs(position.Y - drag.Start.Y) >= DragDistance;
            if (!hasMoved || drag.Payload.Label.Length == 0) return;
            var child = drag.CreatePreview();
            child.IsHitTestVisible = false;
            child.Opacity = 0.85;
            drag.Preview = new Popup { Child = child, XamlRoot = drag.Source.XamlRoot, IsHitTestVisible = false, IsOpen = true };
            drag.Source.XamlRoot.Content.PreviewKeyDown += CancelOnEscape;
            CompositionTarget.Rendering += ScrollAtEdges;
        }
        drag.Preview.HorizontalOffset = position.X + 6;
        drag.Preview.VerticalOffset = position.Y + 6;
        FindTarget(drag);
    }

    private void FindTarget(Drag drag)
    {
        var root = drag.Source.XamlRoot.Content;
        var target = VisualTreeHelper.FindElementsInHostCoordinates(drag.Position, root)
            .Select(targets.GetValueOrDefault).FirstOrDefault(target => target?.Accepts(drag.Payload) == true);
        if (target == drag.Target) return;
        drag.Target?.Highlight(false);
        drag.Target = target;
        target?.Highlight(true);
    }

    private void ScrollAtEdges(object? sender, object args)
    {
        if (current is not { Preview: not null } drag) return;
        var root = drag.Source.XamlRoot.Content;
        var viewer = VisualTreeHelper.FindElementsInHostCoordinates(drag.Position, root).OfType<ScrollViewer>().FirstOrDefault(viewer => viewer.ScrollableHeight > 0);
        if (viewer is null) return;
        var y = root.TransformToVisual(viewer).TransformPoint(drag.Position).Y;
        // Faster towards the edge, up to 12 pixels per frame.
        var speed = y < EdgeDistance ? y - EdgeDistance : Math.Max(0, y - viewer.ActualHeight + EdgeDistance);
        if (speed == 0) return;
        viewer.ChangeView(null, viewer.VerticalOffset + speed / 3, null, disableAnimation: true);
        FindTarget(drag);
    }

    private void CancelOnEscape(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key != VirtualKey.Escape) return;
        args.Handled = true;
        End();
    }

    private void End()
    {
        if (current is not { } drag) return;
        // Releasing the capture raises an event that ends up here again.
        current = null;
        drag.Target?.Highlight(false);
        if (drag.Preview is { } preview)
        {
            preview.IsOpen = false;
            CompositionTarget.Rendering -= ScrollAtEdges;
            if (drag.Source.XamlRoot?.Content is { } root) root.PreviewKeyDown -= CancelOnEscape;
        }
        drag.Source.ReleasePointerCapture(drag.Pointer);
    }
}
