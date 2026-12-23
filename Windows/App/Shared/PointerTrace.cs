using System.Globalization;

namespace IELTSExpert.Shared;

/// <summary>Temporary: finds out why the pointer changes at rest.</summary>
internal static class PointerTrace
{
    private static readonly string? Path = Environment.GetEnvironmentVariable("POINTER_TRACE");

    public static void Add(string text)
    {
        if (Path is not null) File.AppendAllText(Path, string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:HH:mm:ss.fff} {text}{Environment.NewLine}"));
    }
}
