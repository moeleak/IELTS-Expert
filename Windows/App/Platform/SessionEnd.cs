using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;

namespace IELTSExpert.Platform;

/// <summary>At the end of a session, and when Setup replaces a running app, Windows ends the app without closing its windows. WinUI doesn't tell the app about it.</summary>
internal static partial class SessionEnd
{
    private const uint EndSession = 0x16;

    /// <summary>Windows calls them as long as their windows exist, so they have to stay in memory.</summary>
    private static readonly List<Procedure> Procedures = [];

    private delegate nint Procedure(nint window, uint message, nuint first, nint second, nuint id, nuint data);

    /// <param name="end">There is no time for anything after it.</param>
    public static void WhenSessionEnds(this Window window, Action end)
    {
        Procedure procedure = (handle, message, isEnding, reason, _, _) =>
        {
            // Another app may still have kept the session from ending.
            if (message != EndSession || isEnding == 0) return DefSubclassProc(handle, message, isEnding, reason);
            end();
            return 0;
        };
        Procedures.Add(procedure);
        SetWindowSubclass(WinRT.Interop.WindowNative.GetWindowHandle(window), procedure, 0, 0);
    }

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowSubclass(nint window, Procedure procedure, nuint id, nuint data);

    [LibraryImport("comctl32.dll")]
    private static partial nint DefSubclassProc(nint window, uint message, nuint first, nint second);
}
