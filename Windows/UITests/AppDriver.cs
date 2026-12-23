using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Input;
using FlaUI.UIA3;

namespace IELTSExpert.UITests;

/// <summary>Starts the app and uses it with the mouse and keyboard.</summary>
/// <remarks>Set APP_PATH to IELTSExpert.exe of a preview build. Screenshots go to SCREENSHOTS.</remarks>
public sealed class AppDriver : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly string Screenshots = Environment.GetEnvironmentVariable("SCREENSHOTS") ?? Path.Combine(AppContext.BaseDirectory, "Screenshots");

    private readonly UIA3Automation automation = new();
    private readonly Application app;
    private readonly TestContext context;

    public AppDriver(TestContext context, params string[] options)
    {
        this.context = context;
        var path = Environment.GetEnvironmentVariable("APP_PATH") ?? throw new InvalidOperationException("Set APP_PATH to IELTSExpert.exe of a preview build");
        app = Application.Launch(new ProcessStartInfo(path, options) { UseShellExecute = false });
        Window = app.GetMainWindow(automation, Patience) ?? throw new TimeoutException("The window didn't open");
        Window.Focus();
    }

    public Window Window { get; }

    public void Dispose()
    {
        if (context.CurrentTestOutcome is not UnitTestOutcome.Passed)
        {
            Screenshot("failure");
            File.WriteAllText(Path.Combine(Screenshots, $"{context.TestName}-elements.txt"), Describe(Window));
        }
        if (!app.HasExited) app.Kill();
        app.Dispose();
        automation.Dispose();
    }

    // MARK: Elements

    /// <summary>Waits for an element. Popups are windows of their own on the desktop, but UI Automation lists them below the main window.</summary>
    public AutomationElement Find(string id) => Wait(() => Window.FindFirstDescendant(id), $"{id} didn't appear");

    public bool Has(string id) => Window.FindFirstDescendant(id) is not null;

    public void WaitUntilGone(string id) => Wait(() => Has(id) ? null : id, $"{id} didn't disappear");

    public void WaitForText(string id, Func<string, bool> matches, [CallerArgumentExpression(nameof(matches))] string expected = "")
    {
        var text = "";
        Wait(() => matches(text = Find(id).Name) ? id : null, () => $"{id} shows “{text}” instead of {expected}");
    }

    public void WaitForText(string id, string text) => WaitForText(id, current => current == text, $"“{text}”");

    private T Wait<T>(Func<T?> find, string message) where T : class => Wait(find, () => message);

    private T Wait<T>(Func<T?> find, Func<string> message) where T : class
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            if (app.HasExited) throw new InvalidOperationException($"The app ended with code {app.ExitCode:X8}");
            if (find() is { } result) return result;
            if (watch.Elapsed > Patience) throw new TimeoutException(message());
            Thread.Sleep(50);
        }
    }

    // MARK: Mouse and keyboard

    public void Click(string id) => Click(Find(id).BoundingRectangle.Center());

    public void Click(Point point)
    {
        Mouse.MoveTo(point);
        Mouse.Click(point);
    }

    public void DoubleClick(Point point)
    {
        Mouse.MoveTo(point);
        Mouse.DoubleClick(point);
    }

    /// <summary>Moves like a hand, because the app has to see the way between both points.</summary>
    public void Drag(Point from, Point to)
    {
        const int steps = 12;
        Mouse.MoveTo(from);
        Mouse.Down();
        Thread.Sleep(100);
        for (var step = 1; step <= steps; step++)
        {
            Mouse.Position = new Point(from.X + (to.X - from.X) * step / steps, from.Y + (to.Y - from.Y) * step / steps);
            Thread.Sleep(20);
        }
        Thread.Sleep(100);
        Mouse.Up();
    }

    /// <summary>The place of some words in a text.</summary>
    public Rectangle Words(string id, string words)
    {
        var range = Find(id).Patterns.Text.Pattern.DocumentRange.FindText(words, backward: false, ignoreCase: false) ?? throw new InvalidOperationException($"{id} doesn't contain “{words}”");
        return range.GetBoundingRectangles() is [var first, ..] ? first : throw new InvalidOperationException($"“{words}” isn't visible");
    }

    // MARK: Screenshots

    public void Screenshot(string name)
    {
        Directory.CreateDirectory(Screenshots);
        using var image = Capture.Screen();
        image.ToFile(Path.Combine(Screenshots, $"{context.TestName}-{name}.png"));
    }

    private static string Describe(AutomationElement root)
    {
        var text = new StringBuilder();
        void Add(AutomationElement element, int depth)
        {
            var properties = element.Properties;
            text.Append(' ', depth * 2).AppendLine(CultureInfo.InvariantCulture, $"{properties.ControlType.ValueOrDefault} id={properties.AutomationId.ValueOrDefault} name={properties.Name.ValueOrDefault} {properties.BoundingRectangle.ValueOrDefault}");
            if (depth < 30 && text.Length < 200_000) foreach (var child in element.FindAllChildren()) Add(child, depth + 1);
        }
        try { Add(root, 0); }
        catch (System.Runtime.InteropServices.COMException error) { text.AppendLine(error.Message); }
        return text.ToString();
    }
}

public static class RectangleExtensions
{
    public static Point Center(this Rectangle rectangle) => new(rectangle.X + rectangle.Width / 2, rectangle.Y + rectangle.Height / 2);

    /// <summary>Just inside the first letter.</summary>
    public static Point Start(this Rectangle rectangle) => new(rectangle.Left + 1, rectangle.Y + rectangle.Height / 2);

    /// <summary>Just inside the last letter.</summary>
    public static Point End(this Rectangle rectangle) => new(rectangle.Right - 1, rectangle.Y + rectangle.Height / 2);
}
