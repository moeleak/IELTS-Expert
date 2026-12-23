using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.System;

namespace IELTSExpert.Exam.Computer;

/// <summary>Two panes with a square handle that can be dragged.</summary>
internal sealed partial class ExamSplit : Grid
{
    private const double Smallest = 0.28, Largest = 0.72, HandleSize = 36;

    private readonly ColumnDefinition left = new(), right = new();

    public ExamSplit(ExamTheme theme, UIElement leading, UIElement trailing, double fraction)
    {
        ColumnDefinitions.Add(left);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
        ColumnDefinitions.Add(right);
        var line = new Border { Background = theme[color => color.Control] };
        var handle = new Handle(theme) { Width = HandleSize, Height = HandleSize, Margin = new Thickness(-HandleSize / 2) };
        SetColumn(line, 1);
        SetColumn(handle, 1);
        SetColumn((FrameworkElement)trailing, 2);
        Children.Add(leading);
        Children.Add(trailing);
        Children.Add(line);
        Children.Add(handle);
        handle.Dragged += position => Fraction = position.X / Math.Max(1, ActualWidth);
        handle.Stepped += step => Fraction += step;
        Fraction = fraction;
    }

    /// <summary>The share of the left pane.</summary>
    public double Fraction
    {
        get => left.Width.Value;
        set
        {
            var share = Math.Clamp(value, Smallest, Largest);
            left.Width = new GridLength(share, GridUnitType.Star);
            right.Width = new GridLength(1 - share, GridUnitType.Star);
        }
    }

    private sealed partial class Handle : UserControl
    {
        private bool isDragging;

        public Handle(ExamTheme theme)
        {
            IsTabStop = true;
            UseSystemFocusVisuals = true;
            AllowFocusOnInteraction = false;
            ManipulationMode = ManipulationModes.None;
            ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
            AutomationProperties.SetName(this, "Resize");
            AutomationProperties.SetAutomationId(this, "split-handle");
            var arrows = new Polyline { Points = { new Point(5, 0), new Point(0, 5), new Point(5, 10), new Point(0, 5), new Point(18, 5), new Point(13, 0), new Point(18, 5), new Point(13, 10) }, Stroke = theme[color => color.Control], StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
            Content = new Border
            {
                Child = new Canvas { Width = 18, Height = 10, Children = { arrows } },
                Background = theme[color => color.Background],
                BorderBrush = theme[color => color.Control],
                BorderThickness = new Thickness(2),
            };
        }

        /// <summary>The position in the panes.</summary>
        public event Action<Point>? Dragged;

        /// <summary>The arrow keys.</summary>
        public event Action<double>? Stepped;

        protected override void OnPointerPressed(PointerRoutedEventArgs args)
        {
            args.Handled = true;
            isDragging = CapturePointer(args.Pointer);
        }

        protected override void OnPointerMoved(PointerRoutedEventArgs args)
        {
            if (!isDragging) return;
            args.Handled = true;
            Dragged?.Invoke(args.GetCurrentPoint((UIElement)Parent).Position);
        }

        protected override void OnPointerReleased(PointerRoutedEventArgs args)
        {
            isDragging = false;
            ReleasePointerCapture(args.Pointer);
        }

        protected override void OnPointerCaptureLost(PointerRoutedEventArgs args) => isDragging = false;

        protected override void OnKeyDown(KeyRoutedEventArgs args)
        {
            base.OnKeyDown(args);
            if (args.Key is not (VirtualKey.Left or VirtualKey.Right)) return;
            args.Handled = true;
            Stepped?.Invoke(args.Key == VirtualKey.Left ? -0.02 : 0.02);
        }
    }
}
