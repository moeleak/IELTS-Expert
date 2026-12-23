using System.ComponentModel;
using System.Runtime.InteropServices;

namespace IELTSExpert.UITests;

/// <summary>The size of everything on the screen, which Windows sets to more than 100% on most laptops.</summary>
/// <remarks>Set DISPLAY_SCALE to run the tests at another scale, such as 150. Windows has no documented way to change it, so this does what its settings do.</remarks>
[TestClass]
public static class DisplayScale
{
    private const int Get = -3, Set = -4;
    private static readonly int[] Steps = [100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500];

    [AssemblyInitialize]
    public static void Prepare(TestContext context)
    {
        // Otherwise Windows pretends that the scale is always 100%, and clicks land in the wrong place.
        _ = SetProcessDpiAwarenessContext(-4);
        if (!int.TryParse(Environment.GetEnvironmentVariable("DISPLAY_SCALE"), out var percent) || percent == Current()) return;
        var (adapter, source) = Display();
        var known = new Scales { Header = new Header { Type = Get, Size = Marshal.SizeOf<Scales>(), Adapter = adapter, Source = source } };
        Check(DisplayConfigGetDeviceInfo(ref known));
        // The steps are counted from the one that Windows recommends.
        var change = new Change { Header = new Header { Type = Set, Size = Marshal.SizeOf<Change>(), Adapter = adapter, Source = source }, Step = Array.IndexOf(Steps, percent) + known.Smallest };
        Check(DisplayConfigSetDeviceInfo(ref change));
        for (var attempt = 0; attempt < 50 && Current() != percent; attempt++) Thread.Sleep(100);
        if (Current() != percent) throw new InvalidOperationException($"The display is at {Current()}% instead of {percent}%, with steps from {known.Smallest} to {known.Largest}");
        // The desktop needs a moment, too.
        Thread.Sleep(2000);
    }

    /// <summary>In percent.</summary>
    public static int Current()
    {
        Check(GetDpiForMonitor(MonitorFromPoint(0, 1), 0, out var dpi, out _));
        return (int)Math.Round(dpi / 0.96);
    }

    private static (long Adapter, uint Source) Display()
    {
        const uint Active = 2;
        const int PathSize = 72, ModeSize = 64;
        Check(GetDisplayConfigBufferSizes(Active, out var paths, out var modes));
        var (path, mode) = (new byte[paths * PathSize], new byte[modes * ModeSize]);
        Check(QueryDisplayConfig(Active, ref paths, path, ref modes, mode, 0));
        // Every path starts with its source: the adapter, then the number.
        return (BitConverter.ToInt64(path, 0), BitConverter.ToUInt32(path, sizeof(long)));
    }

    private static void Check(int result)
    {
        if (result != 0) throw new Win32Exception(result);
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessDpiAwarenessContext(nint context);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint MonitorFromPoint(long point, uint options);

    [DllImport("shcore.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetDisplayConfigBufferSizes(uint options, out int paths, out int modes);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int QueryDisplayConfig(uint options, ref int paths, byte[] path, ref int modes, byte[] mode, nint topology);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DisplayConfigGetDeviceInfo(ref Scales scales);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DisplayConfigSetDeviceInfo(ref Change change);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Header
    {
        public int Type, Size;
        public long Adapter;
        public uint Source;
    }

    /// <summary>The steps that this display offers, as distances from the recommended one.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Scales
    {
        public Header Header;
        public int Smallest, Now, Largest;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Change
    {
        public Header Header;
        public int Step;
    }
}
