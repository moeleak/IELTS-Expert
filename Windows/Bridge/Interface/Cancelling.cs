namespace IELTSExpert.Core;

/// <summary>Stops calls to the library in the way of .NET.</summary>
internal static class Cancelling
{
    /// <exception cref="OperationCanceledException">It was stopped, or the library has closed the question pack in the meantime.</exception>
    public static async Task<T> RunAsync<T>(Func<Cancellation, Task<T>> call, CancellationToken token)
    {
        using var cancellation = new Cancellation();
        using var registration = token.Register(cancellation.Cancel);
        try { return await call(cancellation); }
        catch (PackException.Cancelled) { throw new OperationCanceledException(token); }
    }
}
