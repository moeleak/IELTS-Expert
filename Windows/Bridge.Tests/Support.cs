using System.ComponentModel;

namespace IELTSExpert.Core.Tests;

public sealed class TemporaryDirectory : IDisposable
{
    /// <summary>Everything also has to work in the folder of a user whose name is not an English one.</summary>
    public string Path { get; } = Directory.CreateTempSubdirectory("ieltspack 题库-").FullName;

    public string this[string name] => System.IO.Path.Combine(Path, name);

    public IEnumerable<string> Files => Directory.EnumerateFiles(Path).Select(file => System.IO.Path.GetFileName(file)).Order(StringComparer.Ordinal);

    public void Dispose() => Directory.Delete(Path, recursive: true);
}

/// <summary>Holds a file as another program does, so that nobody else can open it.</summary>
internal sealed class HeldFile : IDisposable
{
    private readonly string path;
    private readonly FileStream? stream;
    private readonly UnixFileMode mode;

    public HeldFile(string path)
    {
        this.path = path;
        if (OperatingSystem.IsWindows())
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return;
        }
        mode = File.GetUnixFileMode(path);
        File.SetUnixFileMode(path, UnixFileMode.None);
    }

    /// <summary>On Linux an administrator can open every file.</summary>
    public static bool IsPossible => OperatingSystem.IsWindows() || !Environment.IsPrivilegedProcess;

    public void Dispose()
    {
        if (OperatingSystem.IsWindows()) stream?.Dispose();
        else File.SetUnixFileMode(path, mode);
    }
}

/// <summary>Records which properties were reported as changed.</summary>
internal sealed class ChangeLog
{
    private readonly List<string> names = [];

    public ChangeLog(INotifyPropertyChanged source) => source.PropertyChanged += (_, args) => names.Add(args.PropertyName ?? "");

    /// <summary>The changes since the last call.</summary>
    public string Take()
    {
        var result = string.Join(' ', names);
        names.Clear();
        return result;
    }
}
