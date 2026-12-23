using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;

namespace IELTSExpert.Shared;

internal static class Copying
{
    private const int Attempts = 5;

    /// <summary>Puts a text on the clipboard, where it stays after the app has ended.</summary>
    public static async void Copy(string text)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            try
            {
                var package = new DataPackage();
                package.SetText(text);
                Clipboard.SetContent(package);
                Clipboard.Flush();
                return;
            }
            // Another app, for example a remote desktop, is using the clipboard at the moment.
            catch (COMException) { await Task.Delay(50); }
        }
    }
}
