using IELTSExpert.Core.Settings;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.Windows.Storage.Pickers;

namespace IELTSExpert.Platform;

internal static class WindowExtensions
{
    /// <summary>Follows the light or dark mode of Windows, or the one that a test asks for.</summary>
    public static void FollowTheme(this Window window, FrameworkElement root)
    {
        var theme = App.Current.Theme;
        root.RequestedTheme = theme;
        window.AppWindow.TitleBar.PreferredTheme = theme switch
        {
            ElementTheme.Dark => TitleBarTheme.Dark,
            ElementTheme.Light => TitleBarTheme.Light,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    /// <summary>Lets the user choose a question pack in front of a window.</summary>
    public static async Task<string?> ChoosePackAsync(this AppModel model, WindowId window)
    {
        var picker = new FileOpenPicker(window) { FileTypeFilter = { ".ieltspack" } };
        return await picker.PickSingleFileAsync() is { } file ? await model.OpenPackAsync(file.Path) : null;
    }
}
