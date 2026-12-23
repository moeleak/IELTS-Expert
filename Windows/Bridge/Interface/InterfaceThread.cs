namespace IELTSExpert.Core;

/// <summary>The thread of the interface. Only there may views hear about changes, but the library also works on threads of its own.</summary>
public sealed class InterfaceThread
{
    private readonly SynchronizationContext context;
    private readonly int id = Environment.CurrentManagedThreadId;

    private InterfaceThread(SynchronizationContext context) => this.context = context;

    /// <summary>The thread that asks for it.</summary>
    /// <exception cref="InvalidOperationException">Nothing can be posted to this thread, so it isn't the one of the interface.</exception>
    public static InterfaceThread Current => new(SynchronizationContext.Current ?? throw new InvalidOperationException("This thread has no synchronization context"));

    /// <summary>Does something on this thread, after what it is doing now.</summary>
    public void Post(Action action) => context.Post(_ => action(), null);

    /// <exception cref="InvalidOperationException">Another thread is calling.</exception>
    public void Verify()
    {
        if (Environment.CurrentManagedThreadId != id) throw new InvalidOperationException("This belongs to the thread of the interface");
    }
}
