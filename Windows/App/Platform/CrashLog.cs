using System.Globalization;
using IELTSExpert.Core;

namespace IELTSExpert.Platform;

/// <summary>Writes unexpected errors to a file next to the records, which the user can send with a report. It never leaves the computer by itself.</summary>
internal static class CrashLog
{
    private const string FileName = "Errors.txt";
    private const long MaximumLength = 1 << 20;

    public static void Start(string folder)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Write(folder, args.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, args) => Write(folder, args.Exception);
    }

    public static void Write(string folder, object error)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, FileName);
            if (new FileInfo(file) is { Exists: true, Length: > MaximumLength }) File.Delete(file);
            File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture, $"{DateTimeOffset.Now:u} version {BuildInfo.Version}, {Environment.OSVersion}\n{error}\n\n"));
        }
        // There is nobody left to tell.
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
    }
}
