using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace IELTSExpert.Core.Tests;

/// <summary>Runs the whole test on one thread, as the thread of the interface does. Models rely on it.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class OneThreadTestAttribute([CallerFilePath] string file = "", [CallerLineNumber] int line = -1) : TestMethodAttribute(file, line)
{
    public override Task<TestResult[]> ExecuteAsync(ITestMethod testMethod)
    {
        using var context = new Context();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            var test = testMethod.InvokeAsync(null);
            _ = test.ContinueWith(_ => context.Complete(), TaskScheduler.Default);
            context.Run();
            return Task.FromResult<TestResult[]>([test.GetAwaiter().GetResult()]);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private sealed class Context : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> queue = [];

        public override void Post(SendOrPostCallback d, object? state)
        {
            try { queue.Add((d, state)); }
            // Something that the test left behind reports after its end.
            catch (InvalidOperationException) { }
        }

        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

        public void Run()
        {
            foreach (var (callback, state) in queue.GetConsumingEnumerable()) callback(state);
        }

        public void Complete() => queue.CompleteAdding();

        public void Dispose() => queue.Dispose();
    }
}
