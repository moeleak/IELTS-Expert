using System.ComponentModel;
using System.Runtime.InteropServices;

namespace IELTSExpert.UITests;

/// <summary>Turns on a contrast theme of Windows until it is disposed.</summary>
internal sealed class HighContrast : IDisposable
{
    private const uint Get = 0x42, Set = 0x43, SendChange = 2;
    private const int On = 1;

    private readonly Settings before = Read();

    public HighContrast()
    {
        Write(before with { Flags = before.Flags | On });
        if ((Read().Flags & On) == 0) throw new InvalidOperationException("The contrast theme isn't on");
    }

    public void Dispose() => Write(before);

    private static Settings Read()
    {
        var settings = new Settings { Size = Marshal.SizeOf<Settings>() };
        return SystemParametersInfo(Get, settings.Size, ref settings, 0) ? settings : throw new Win32Exception();
    }

    private static void Write(Settings settings)
    {
        if (!SystemParametersInfo(Set, settings.Size, ref settings, SendChange)) throw new Win32Exception();
        // Windows applies the theme in the background.
        Thread.Sleep(4000);
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, int size, ref Settings settings, uint options);

    private record struct Settings
    {
        public int Size;
        public int Flags;
        public nint Scheme;
    }
}
