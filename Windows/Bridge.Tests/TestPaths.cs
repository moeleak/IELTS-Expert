using System.Runtime.CompilerServices;

namespace IELTSExpert.Core.Tests;

public static class TestPaths
{
    public static string Repository { get; } = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", ".."));

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
