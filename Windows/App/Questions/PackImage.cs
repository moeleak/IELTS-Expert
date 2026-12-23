using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Localization;
using IELTSExpert.Shared;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace IELTSExpert.Questions;

/// <summary>An image from the question pack.</summary>
internal sealed partial class PackImage : UserControl
{
    /// <summary>Pictures that are still in use, so that a page in another text size has them at once and doesn't move.</summary>
    private static readonly ConditionalWeakTable<PackReader, Dictionary<string, WeakReference<BitmapImage>>> Known = [];

    private readonly PackReader reader;
    private readonly string path;
    /// <summary>It is stretched to whatever size it gets, so it needs both.</summary>
    private readonly ProgressRing ring = new() { Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly double corner;
    private readonly bool isZoomable;

    /// <param name="corner">The radius of the corners.</param>
    /// <param name="isZoomable">Whether a click enlarges it.</param>
    public PackImage(PackReader reader, string path, double corner, bool isZoomable = true)
    {
        this.isZoomable = isZoomable;
        this.reader = reader;
        this.path = path;
        this.corner = corner;
        IsTabStop = false;
        if (Known.GetOrCreateValue(reader).TryGetValue(path, out var known) && known.TryGetTarget(out var image))
        {
            Show(image);
            return;
        }
        AutomationProperties.SetAutomationId(ring, "image-loading");
        AutomationProperties.SetName(ring, L.T("Question image"));
        // Keeps some room for the picture.
        Content = new Grid { Height = 160, Children = { ring } };
        Loaded += LoadAsync;
    }

    private void Show(BitmapImage image)
    {
        // A picture is never larger than it is by itself, so that it stays sharp.
        var view = new Image { Source = image, Stretch = Stretch.Uniform };
        var picture = new Border { Child = view, Background = new SolidColorBrush(Colors.White), CornerRadius = new CornerRadius(corner), MaxWidth = image.PixelWidth, MaxHeight = image.PixelHeight, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var content = isZoomable ? (FrameworkElement)ZoomButton(picture, image) : picture;
        var named = isZoomable ? content : view;
        AutomationProperties.SetName(named, L.T("Question image"));
        AutomationProperties.SetAutomationId(named, "question-image");
        HorizontalAlignment = HorizontalAlignment.Left;
        Content = content;
    }

    /// <summary>The ring would only flicker when the picture comes from this computer.</summary>
    private async void ShowRingAsync()
    {
        await Task.Delay(300);
        ring.Visibility = Visibility.Visible;
    }

    private async void LoadAsync(object sender, RoutedEventArgs args)
    {
        Loaded -= LoadAsync;
        ShowRingAsync();
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync((await reader.DataAsync(path)).AsBuffer());
            stream.Seek(0);
            var image = new BitmapImage();
            await image.SetSourceAsync(stream);
            Known.GetOrCreateValue(reader)[path] = new WeakReference<BitmapImage>(image);
            Show(image);
        }
        catch (OperationCanceledException) { }
        catch (PackException error) { ShowFailure(error.Message); }
        // Whatever WinUI can't decode ends up here.
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or ArgumentException) { ShowFailure(L.T("The image format isn’t recognised")); }
    }

    private void ShowFailure(string message) => Content = new MessageView("\uE783", L.T("Can’t Show Image"), message);

    private Button ZoomButton(Border picture, BitmapImage image)
    {
        var button = new Button
        {
            Style = Styles.Find("PlainButtonStyle"),
            Content = picture,
            CornerRadius = new CornerRadius(corner),
            // Lines up with the text.
            Padding = default,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            AllowFocusOnInteraction = false,
        };
        ToolTipService.SetToolTip(button, L.T("Click to enlarge"));
        button.Click += async (_, _) => await EnlargeAsync(image);
        return button;
    }

    private async Task EnlargeAsync(BitmapImage image)
    {
        var picture = new Image { Source = image, Stretch = Stretch.Uniform, Width = image.PixelWidth, Height = image.PixelHeight };
        var scale = new Slider { Header = L.T("Zoom"), Minimum = 0.5, Maximum = 3, StepFrequency = 0.1, SmallChange = 0.1, LargeChange = 0.5, Value = 1, Width = 220, IsThumbToolTipEnabled = false, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetAutomationId(scale, "zoom");
        scale.ValueChanged += (_, args) => (picture.Width, picture.Height) = (image.PixelWidth * args.NewValue, image.PixelHeight * args.NewValue);
        var viewer = new ScrollViewer
        {
            Content = new Border { Child = picture, Background = new SolidColorBrush(Colors.White), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            HorizontalScrollMode = ScrollMode.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Width = Math.Min(960, XamlRoot.Size.Width - 120),
            Height = Math.Min(700, XamlRoot.Size.Height - 260),
        };
        Grid.SetRow(viewer, 1);
        var dialog = new ContentDialog
        {
            Content = new Grid { RowSpacing = 12, RowDefinitions = { new() { Height = GridLength.Auto }, new() }, Children = { scale, viewer } },
            CloseButtonText = L.T("Done"),
            DefaultButton = ContentDialogButton.Close,
            Resources = { ["ContentDialogMaxWidth"] = 1100.0, ["ContentDialogMaxHeight"] = 1000.0 },
        };
        await dialog.ShowAsync(this);
    }
}
