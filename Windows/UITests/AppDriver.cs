using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

namespace IELTSExpert.UITests;

/// <summary>Starts the app and uses it with the mouse and keyboard.</summary>
/// <remarks>Set APP_PATH to IELTSExpert.exe of a preview build. Screenshots go to SCREENSHOTS.</remarks>
public sealed class AppDriver : IDisposable
{
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly string Screenshots = Environment.GetEnvironmentVariable("SCREENSHOTS") ?? Path.Combine(AppContext.BaseDirectory, "Screenshots");

    private readonly UIA3Automation automation = new();
    private readonly Application app;
    private readonly TestContext context;
    private readonly Process process;

    public AppDriver(TestContext context, params string[] options)
        : this(context, Application.Launch(Start(options)))
    {
    }

    private AppDriver(TestContext context, Application app)
    {
        this.context = context;
        this.app = app;
        Window = app.GetMainWindow(automation, Patience) ?? throw new TimeoutException("The window didn't open");
        Window.Focus();
        // The object that started the app doesn't report how it ended.
        process = Process.GetProcessById(app.ProcessId);
        // Windows only reports the code to those who asked for access before the end.
        _ = process.SafeHandle;
    }

    public Window Window { get; }

    private static ProcessStartInfo Start(IEnumerable<string> options) =>
        new(Environment.GetEnvironmentVariable("APP_PATH") ?? throw new InvalidOperationException("Set APP_PATH to IELTSExpert.exe of a preview build"), options) { UseShellExecute = false };

    /// <summary>Starts the app and returns how it ended, for a copy that finds another one running.</summary>
    public static int Run(params string[] options)
    {
        using var process = Process.Start(Start(options))!;
        if (process.WaitForExit(Patience)) return process.ExitCode;
        process.Kill();
        throw new TimeoutException("The second copy didn't end");
    }

    /// <summary>Closes the window as a user does, so that the app saves everything.</summary>
    public void Close()
    {
        Window.Close();
        Wait(() => app.HasExited ? "ended" : null, () => "The app didn't end", mayEnd: true);
        Assert.AreEqual(0, process.ExitCode);
    }

    /// <summary>Does what Windows does when the user signs out: it tells the window, and doesn't wait for the app any longer than that.</summary>
    public void EndSession()
    {
        const uint query = 0x11, end = 0x16;
        var window = Window.Properties.NativeWindowHandle.Value;
        Assert.AreEqual(1, SendMessage(window, query, 0, 0), "Nothing may keep Windows from ending the session");
        SendMessage(window, end, 1, 0);
        if (!app.HasExited) app.Kill();
        Wait(() => app.HasExited ? "ended" : null, () => "The app didn't end", mayEnd: true);
    }

    /// <summary>Waits until the app has started itself again.</summary>
    public AppDriver Relaunched()
    {
        var old = app.ProcessId;
        var next = Wait(() => Process.GetProcessesByName("IELTSExpert").FirstOrDefault(process => process.Id != old && process.MainWindowHandle != 0), () => "The app didn't start again", mayEnd: true);
        return new AppDriver(context, Application.Attach(next));
    }

    public void Dispose()
    {
        if (context.CurrentTestOutcome is not UnitTestOutcome.Passed)
        {
            Screenshot("failure");
            if (!app.HasExited) File.WriteAllText(Path.Combine(Screenshots, $"{context.TestName}-elements.txt"), $"In front: {Foreground()}\nFocus: {FocusedElement()}\n{Describe(Window)}");
        }
        if (!app.HasExited) app.Kill();
        app.Dispose();
        process.Dispose();
        automation.Dispose();
    }

    // MARK: Elements

    /// <summary>Waits for an element. Popups are windows of their own on the desktop, but UI Automation lists them below the main window.</summary>
    public AutomationElement Find(string id) => Wait(() => Locate(factory => factory.ByAutomationId(id)), $"{id} didn't appear");

    public bool Has(string id) => Locate(factory => factory.ByAutomationId(id)) is not null;

    public bool HasText(string text) => Locate(factory => factory.ByName(text)) is not null;

    /// <summary>Clicks a button of a dialog.</summary>
    public void ClickButton(string text) => ClickNamed(text, factory => factory.ByControlType(ControlType.Button));

    /// <summary>Clicks an item of an open menu.</summary>
    public void ClickMenu(string text) => ClickNamed(text, factory => factory.ByControlType(ControlType.MenuItem).Or(factory.ByControlType(ControlType.RadioButton)));

    private void ClickNamed(string text, Func<ConditionFactory, ConditionBase> type)
    {
        // Menus and dialogs move while they appear.
        Thread.Sleep(400);
        Click(Wait(() => Locate(factory => factory.ByName(text).And(type(factory))), $"“{text}” didn't appear").BoundingRectangle.Center());
    }

    /// <summary>Looks in all windows of the app, the latest first.</summary>
    private AutomationElement? Locate(Func<ConditionFactory, ConditionBase> condition)
    {
        if (app.HasExited) return null;
        foreach (var window in app.GetAllTopLevelWindows(automation).OrderBy(window => window.Equals(Window)))
        {
            if (window.FindFirstDescendant(condition) is { } element) return element;
        }
        return Window.FindFirstDescendant(condition);
    }

    /// <summary>The identifier of the element that has the keyboard.</summary>
    public string Focused
    {
        get
        {
            try { return automation.FocusedElement() is { } element ? element.Properties.AutomationId.ValueOrDefault ?? element.Properties.Name.ValueOrDefault ?? "" : ""; }
            catch (COMException) { return ""; }
        }
    }

    /// <summary>Also tells which element without an identifier it is.</summary>
    private string FocusedElement()
    {
        try { return automation.FocusedElement() is { } element ? $"{element.Properties.ControlType.ValueOrDefault} {element.Properties.ClassName.ValueOrDefault} id={element.Properties.AutomationId.ValueOrDefault} name={element.Properties.Name.ValueOrDefault}" : "nothing"; }
        catch (System.Runtime.InteropServices.COMException error) { return error.Message; }
    }

    public void WaitForFocus(string id) => Wait(() => Focused == id ? id : null, () => $"“{Focused}” has the keyboard instead of {id}");

    /// <summary>All elements with an identifier, from top to bottom.</summary>
    public IReadOnlyList<AutomationElement> FindAll(string id) => [.. Window.FindAllDescendants(factory => factory.ByAutomationId(id)).OrderBy(element => element.BoundingRectangle.Y)];

    /// <summary>What a field contains.</summary>
    public string Value(string id) => Find(id).Patterns.Value.Pattern.Value.Value;

    /// <summary>What a field with several lines contains. Windows has its own line breaks.</summary>
    public string Lines(string id) => Value(id).ReplaceLineEndings("\n");

    public bool IsSelected(string id) => Find(id).Patterns.SelectionItem.Pattern.IsSelected.Value;

    /// <summary>For example whether a question is answered.</summary>
    public string Status(string id) => Find(id).Properties.ItemStatus.ValueOrDefault ?? "";

    public void WaitForStatus(string id, string status)
    {
        var current = "";
        Wait(() => (current = Status(id)) == status ? id : null, () => $"{id} is “{current}” instead of “{status}”");
    }

    public void WaitUntilGone(string id) => Wait(() => Has(id) ? null : id, $"{id} didn't disappear");

    public void WaitForText(string id, Func<string, bool> matches, [CallerArgumentExpression(nameof(matches))] string expected = "")
    {
        var text = "";
        Wait(() => matches(text = Text(id)) ? id : null, () => $"{id} shows “{text}” instead of {expected}");
    }

    /// <summary>The name of an element. A text that is still empty has none.</summary>
    public string Text(string id) => Find(id).Properties.Name.ValueOrDefault ?? "";

    /// <summary>Doesn't wait for the element. Null when it isn't there.</summary>
    public string? TextNow(string id) => Locate(factory => factory.ByAutomationId(id))?.Properties.Name.ValueOrDefault;

    public void WaitForText(string id, string text) => WaitForText(id, current => current == text, $"“{text}”");

    private T Wait<T>(Func<T?> find, string message) where T : class => Wait(find, () => message);

    private T Wait<T>(Func<T?> find, Func<string> message, bool mayEnd = false) where T : class
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            if (!mayEnd && app.HasExited) throw new InvalidOperationException($"The app ended with code {process.ExitCode:X8}");
            if (find() is { } result) return result;
            if (watch.Elapsed > Patience) throw new TimeoutException(message());
            Thread.Sleep(50);
        }
    }

    /// <summary>Waits until something is true.</summary>
    public void WaitUntil(Func<bool> isTrue, [CallerArgumentExpression(nameof(isTrue))] string message = "") => Wait(() => isTrue() ? "" : null, $"never true: {message}");

    /// <summary>Waits until nothing of an element is cut off by the sides of the window, for example after a pane has opened.</summary>
    public void AssertInside(string id)
    {
        var (window, element) = (Window.BoundingRectangle, Rectangle.Empty);
        Wait(() => !(element = Find(id).BoundingRectangle).IsEmpty && element.Left >= window.Left && element.Right <= window.Right ? id : null, () => $"{id} {element} isn't inside the window {window}");
    }

    /// <summary>Checks that there is as much room to the left of the first element as to the right of the last one, which can be the same.</summary>
    public void AssertInMiddle(string first, string last)
    {
        var (window, left, right) = (Window.BoundingRectangle, Place(first), Place(last));
        Assert.AreEqual(left.Left - window.Left, window.Right - right.Right, 16, $"{first} {left} and {last} {right} in the window {window}");
    }

    /// <summary>Checks that some buttons show all of their words. Those of a button without its last letter are too narrow in comparison with the others.</summary>
    public void AssertNotCut(params string[] ids)
    {
        using var image = new Bitmap(1, 1);
        using var graphics = Graphics.FromImage(image);
        // Only the proportions matter, so it needn't be the same font.
        using var font = new Font("Segoe UI", 100, GraphicsUnit.Pixel);
        var widths = ids.Select(id => (Id: id, Share: Ink(id).Width / graphics.MeasureString(Find(id).Name, font, PointF.Empty, StringFormat.GenericTypographic).Width)).ToList();
        Assert.IsLessThan(1.05, widths.Max(width => width.Share) / widths.Min(width => width.Share), string.Join(", ", widths));
    }

    /// <summary>The place of everything that is drawn on a button or in a field, inside of its border.</summary>
    public Rectangle Ink(string id)
    {
        const int Border = 4;
        var area = Rectangle.Inflate(Place(id), -Border, -Border);
        using var image = new Bitmap(area.Width, area.Height);
        using (var graphics = Graphics.FromImage(image)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
        var background = image.GetPixel(0, area.Height / 2);
        var ink = Rectangle.Empty;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var color = image.GetPixel(x, y);
                if (Math.Abs(color.R - background.R) + Math.Abs(color.G - background.G) + Math.Abs(color.B - background.B) < 120) continue;
                var point = new Rectangle(area.X + x, area.Y + y, 1, 1);
                ink = ink.IsEmpty ? point : Rectangle.Union(ink, point);
            }
        }
        return ink;
    }

    // MARK: Mouse and keyboard

    public void Click(string id) => Click(Place(id).Center());

    /// <summary>Puts the cursor into a field.</summary>
    public void ClickInto(string id)
    {
        Click(id);
        WaitForFocus(id);
        // The field ignores keys until it knows that the button isn't pressed any more. A hand needs at least this long to get to the keyboard.
        Thread.Sleep(150);
    }

    /// <summary>Where an element is as soon as it doesn't move any more. Pages slide in.</summary>
    public Rectangle Place(string id)
    {
        var place = Rectangle.Empty;
        Wait(() =>
        {
            var last = place;
            place = Find(id).BoundingRectangle;
            return !place.IsEmpty && place == last ? id : null;
        }, () => $"{id} doesn't stay in one place: {place}");
        return place;
    }

    public void Click(Point point)
    {
        Move(point);
        Press();
    }

    public void DoubleClick(Point point)
    {
        Move(point);
        Press();
        Press();
    }

    /// <summary>Clicks where the pointer is.</summary>
    private static void Press()
    {
        // WinUI sometimes misses a click in the same moment as the pointer arrives, or one that ends when it begins. No hand is that fast.
        Thread.Sleep(50);
        Mouse.Down();
        Thread.Sleep(50);
        Mouse.Up();
    }

    /// <summary>Moves like a hand, because the app has to see the way between both points.</summary>
    public void Drag(Point from, Point to)
    {
        const int steps = 12;
        Move(from);
        Thread.Sleep(50);
        Mouse.Down();
        Thread.Sleep(100);
        for (var step = 1; step <= steps; step++)
        {
            Move(new Point(from.X + (to.X - from.X) * step / steps, from.Y + (to.Y - from.Y) * step / steps));
            Thread.Sleep(20);
        }
        Thread.Sleep(100);
        Mouse.Up();
    }

    /// <summary>Moves the pointer like a real mouse. An app in the middle of a click doesn't notice when only the position of the cursor is set.</summary>
    public static void Move(Point point)
    {
        var screen = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        var move = new MOUSEINPUT
        {
            dx = (point.X * 65536 + 32768) / screen.Width,
            dy = (point.Y * 65536 + 32768) / screen.Height,
            dwFlags = MouseEventFlags.MOUSEEVENTF_MOVE | MouseEventFlags.MOUSEEVENTF_ABSOLUTE,
        };
        if (User32.SendInput(1, [new INPUT { type = InputType.INPUT_MOUSE, u = new INPUTUNION { mi = move } }], INPUT.Size) == 0) throw new InvalidOperationException("The mouse can't be moved");
    }

    /// <summary>The place of some words in a text.</summary>
    public Rectangle Words(string id, string words)
    {
        // WinUI can't search in a text. Its ranges count the controls between the words in their own way, so look around the expected place.
        var document = Find(id).Patterns.Text.Pattern.DocumentRange;
        var text = document.GetText(-1);
        var index = text.IndexOf(words, StringComparison.Ordinal);
        if (index < 0) throw new InvalidOperationException($"{id} contains “{text}”, but not “{words}”");
        foreach (var offset in Enumerable.Range(0, 20).SelectMany(distance => new[] { index + distance, index - distance }).Where(offset => offset >= 0))
        {
            var range = document.Clone();
            range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, offset);
            range.MoveEndpointByRange(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.Start);
            range.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, words.Length);
            if (range.GetText(-1) == words) return range.GetBoundingRectangles() is [var first, ..] ? first : throw new InvalidOperationException($"“{words}” isn't visible");
        }
        throw new InvalidOperationException($"“{words}” wasn't found in “{text}”");
    }

    // MARK: Screenshots

    public void Screenshot(string name)
    {
        Directory.CreateDirectory(Screenshots);
        using var image = Capture.Screen();
        image.ToFile(Path.Combine(Screenshots, $"{context.TestName}-{name}.png"));
    }

    /// <summary>The window that receives the keyboard. Another one than the app's explains why a test failed.</summary>
    private string Foreground()
    {
        var handle = GetForegroundWindow();
        if (handle == 0) return "nothing";
        var window = automation.FromHandle(handle).Properties;
        return $"“{window.Name.ValueOrDefault}” {window.ClassName.ValueOrDefault} of process {window.ProcessId.ValueOrDefault}, the app is {app.ProcessId}";
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SendMessage(nint window, uint message, nuint wParam, nint lParam);

    private static readonly (string Name, int Id)[] StandardCursors =
        [("Arrow", 32512), ("IBeam", 32513), ("Wait", 32514), ("Cross", 32515), ("SizeNWSE", 32642), ("SizeNESW", 32643), ("SizeWE", 32644), ("SizeNS", 32645), ("SizeAll", 32646), ("No", 32648), ("Hand", 32649), ("AppStarting", 32650)];

    /// <summary>What the pointer looks like at a place: Arrow, IBeam, Hand, or the number of another cursor.</summary>
    public string CursorAt(Point point)
    {
        Move(point);
        // The app has to see the pointer and draw it.
        Thread.Sleep(150);
        return CurrentCursor();
    }

    private static string CurrentCursor()
    {
        var info = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        if (!GetCursorInfo(ref info)) throw new System.ComponentModel.Win32Exception();
        var name = StandardCursors.FirstOrDefault(cursor => LoadCursor(0, cursor.Id) == info.Cursor).Name ?? $"{info.Cursor}";
        // Windows itself adds a ring to the arrow for a few seconds whenever some program starts.
        return name == "AppStarting" ? "Arrow" : name;
    }

    /// <summary>The names and numbers of the pointers of Windows, to understand what a test has seen.</summary>
    public static string DescribeCursors() => string.Join(", ", StandardCursors.Select(cursor => $"{cursor.Name} {LoadCursor(0, cursor.Id)}"));

    /// <summary>Moves the pointer over an area like a hand that reads line by line, and records every change of the pointer.</summary>
    public string Sweep(Rectangle area, int step, int row)
    {
        var text = new StringBuilder();
        for (var y = area.Top; y < area.Bottom; y += row)
        {
            Move(new Point(area.Left, y));
            Thread.Sleep(60);
            text.Append(CultureInfo.InvariantCulture, $"y={y}:");
            var last = "";
            for (var x = area.Left; x < area.Right; x += step)
            {
                Move(new Point(x, y));
                Thread.Sleep(12);
                var cursor = CurrentCursor();
                if (cursor != last) text.Append(CultureInfo.InvariantCulture, $" {x} {cursor}");
                last = cursor;
            }
            text.AppendLine();
        }
        return text.ToString();
    }

    /// <summary>Every pointer that the app shows during some time, with the time at which it appeared.</summary>
    public static IReadOnlyList<(DateTime Time, string Name)> Cursors(TimeSpan duration)
    {
        var (watch, seen) = (Stopwatch.StartNew(), new List<(DateTime Time, string Name)>());
        while (watch.Elapsed < duration)
        {
            var cursor = CurrentCursor();
            if (seen.Count == 0 || seen[^1].Name != cursor) seen.Add((DateTime.UtcNow, cursor));
            Thread.Sleep(2);
        }
        return seen;
    }

    public void Record(string name, string text)
    {
        Directory.CreateDirectory(Screenshots);
        File.WriteAllText(Path.Combine(Screenshots, $"{context.TestName}-{name}.txt"), text);
    }

    /// <summary>How many coloured points an area has at different times, in milliseconds. Gray, black and white don't count.</summary>
    public static IReadOnlyList<(long Time, int Points)> Colors(Rectangle area, TimeSpan duration)
    {
        var (watch, images) = (Stopwatch.StartNew(), new List<(long Time, Bitmap Image)>());
        while (watch.Elapsed < duration)
        {
            var image = new Bitmap(area.Width, area.Height);
            using (var graphics = Graphics.FromImage(image)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
            images.Add((watch.ElapsedMilliseconds, image));
        }
        return [.. images.Select(entry =>
        {
            using var image = entry.Image;
            var points = 0;
            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    var color = image.GetPixel(x, y);
                    if (Math.Max(color.R, Math.Max(color.G, color.B)) - Math.Min(color.R, Math.Min(color.G, color.B)) > 40) points++;
                }
            }
            return (entry.Time, points);
        })];
    }

    /// <summary>Servers show no animations by default, but the computers of most people do.</summary>
    public static bool Animations
    {
        get
        {
            var isOn = 0;
            if (!SystemParametersInfo(0x1042, 0, ref isOn, 0)) throw new System.ComponentModel.Win32Exception();
            return isOn != 0;
        }
        set
        {
            if (!SystemParametersInfo(0x1043, 0, value ? 1 : 0, 2)) throw new System.ComponentModel.Win32Exception();
        }
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, ref int value, uint options);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, nint value, uint options);

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorInfo
    {
        public int Size;
        public int Flags;
        public nint Cursor;
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorInfo(ref CursorInfo info);

    [DllImport("user32.dll", EntryPoint = "LoadCursorW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint LoadCursor(nint module, nint name);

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
        catch (COMException error) { text.AppendLine(error.Message); }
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
