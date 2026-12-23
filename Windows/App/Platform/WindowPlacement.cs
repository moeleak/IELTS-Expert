using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace IELTSExpert.Platform;

/// <summary>Remembers where the main window was. Windows itself moves it back if that screen is gone.</summary>
internal static partial class WindowPlacement
{
    private const int Hide = 0, Minimized = 2, Maximized = 3, RestoreToMaximized = 2;

    public static string? Read(Window window)
    {
        var placement = new Native { Length = Marshal.SizeOf<Native>() };
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        if (!GetWindowPlacement(handle, ref placement)) return null;
        var isMaximized = placement.ShowCommand == Maximized || (placement.ShowCommand == Minimized && (placement.Flags & RestoreToMaximized) != 0);
        return string.Create(CultureInfo.InvariantCulture, $"{placement.Left},{placement.Top},{placement.Right},{placement.Bottom},{(isMaximized ? 1 : 0)},{GetDpiForWindow(handle)}");
    }

    /// <summary>Call it before the window appears.</summary>
    /// <param name="width">The standard size of the contents, without the zoom of Windows.</param>
    public static void Restore(Window window, string? saved, int width, int height)
    {
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        DisplayArea Display() => DisplayArea.GetFromWindowId(window.AppWindow.Id, DisplayAreaFallback.Nearest);
        if (Parse(saved) is [var left, var top, var right, var bottom, var isMaximized, .. var rest] && right > left && bottom > top)
        {
            var placement = new Native { Length = Marshal.SizeOf<Native>(), ShowCommand = Hide, Left = left, Top = top, Right = right, Bottom = bottom };
            var before = GetDpiForWindow(handle);
            if (SetWindowPlacement(handle, placement))
            {
                // Windows changes the size when the window comes to a screen with another zoom. The size also has to fit when the zoom was changed in the meantime.
                var now = GetDpiForWindow(handle);
                var change = rest is [> 0 and var then] ? (double)now / then : 1;
                if (now != before || change != 1)
                {
                    // A bigger window also has to move, or its buttons would be outside the screen. The place counts from the taskbar if that is on the left or at the top.
                    var (screen, free) = (Display().OuterBounds, Display().WorkArea);
                    var newWidth = Math.Min((int)Math.Round((right - left) * change), free.Width);
                    var newHeight = Math.Min((int)Math.Round((bottom - top) * change), free.Height);
                    placement.Left = Math.Clamp(left, screen.X, screen.X + free.Width - newWidth);
                    placement.Top = Math.Clamp(top, screen.Y, screen.Y + free.Height - newHeight);
                    placement.Right = placement.Left + newWidth;
                    placement.Bottom = placement.Top + newHeight;
                    SetWindowPlacement(handle, placement);
                }
                if (isMaximized == 1 && window.AppWindow.Presenter is OverlappedPresenter presenter) presenter.Maximize();
                return;
            }
        }
        var zoom = GetDpiForWindow(handle) / 96.0;
        var area = Display().WorkArea;
        var size = new SizeInt32(Math.Min((int)(width * zoom), area.Width), Math.Min((int)(height * zoom), area.Height));
        window.AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2, size.Width, size.Height));
    }

    private static int[] Parse(string? saved)
    {
        var parts = (saved ?? "").Split(',');
        var numbers = new int[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            if (!int.TryParse(parts[index], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out numbers[index])) return [];
        }
        return numbers;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Native
    {
        public int Length, Flags, ShowCommand, MinimizedX, MinimizedY, MaximizedX, MaximizedY, Left, Top, Right, Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowPlacement(nint window, ref Native placement);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPlacement(nint window, in Native placement);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);
}
