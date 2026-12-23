using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace IELTSExpert.Core.Settings;

/// <summary>Keeps two copies of the app from using the same files. A second copy passes its question pack to the first one and ends.</summary>
public sealed class SingleInstance : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private readonly string name;
    private readonly Mutex mutex;
    private readonly CancellationTokenSource closing = new();

    private SingleInstance(string name, Mutex mutex)
    {
        this.name = name;
        this.mutex = mutex;
    }

    /// <param name="folder">The folder with the settings and records.</param>
    /// <returns>Null when another copy is using the folder.</returns>
    public static SingleInstance? Claim(string folder)
    {
        var name = Name(folder);
        // Only its existence counts, and it ends with the process, however that happens.
        var mutex = new Mutex(false, $@"Local\{name}", out var isNew);
        if (isNew) return new SingleInstance(name, mutex);
        mutex.Dispose();
        return null;
    }

    /// <summary>Asks the running copy to come to the front, and to open a file if there is one. Returns false if it doesn't answer.</summary>
    public static bool HandOver(string folder, string? file)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Name(folder), PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(Patience);
            pipe.Write(Encoding.UTF8.GetBytes(file is null ? "" : Path.GetFullPath(file)));
            return true;
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>Waits for other copies until disposed.</summary>
    /// <param name="called">Called on any thread, with the file to open if there is one.</param>
    public async Task ListenAsync(Action<string?> called)
    {
        var cancellation = closing.Token;
        try
        {
            while (true)
            {
                try
                {
                    var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await using var _ = pipe.ConfigureAwait(false);
                    // The same pipe serves every copy. One that calls between two pipes would be cut off.
                    while (true)
                    {
                        await pipe.WaitForConnectionAsync(cancellation).ConfigureAwait(false);
                        string file;
                        using (var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true)) file = await reader.ReadToEndAsync(cancellation).ConfigureAwait(false);
                        pipe.Disconnect();
                        called(file.Length > 0 ? file : null);
                    }
                }
                // The other copy ended in the middle, or something else holds the name.
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { await Task.Delay(200, cancellation).ConfigureAwait(false); }
            }
        }
        catch (OperationCanceledException) { }
    }

    public void Dispose()
    {
        closing.Cancel();
        mutex.Dispose();
    }

    private static string Name(string folder) =>
        "IELTSExpert-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).ToUpperInvariant())))[..16];
}
