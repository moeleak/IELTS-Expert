using System.Runtime.CompilerServices;

namespace IELTSExpert.Core.Tests;

/// <summary>The memory belongs to the whole process, so other tests must not run at the same time.</summary>
[TestClass]
[DoNotParallelize]
public class MemoryTests
{
    [OneThreadTest]
    public async Task HundredsOfExercisesLeaveNothingBehind()
    {
        using var sample = await Sample.OpenAsync();
        // The first ones load code and fill caches.
        for (var round = 0; round < 40; round++) await UseAsync(sample);
        var before = Memory();
        List<WeakReference> objects = [];
        for (var round = 0; round < 100; round++) objects.AddRange(await UseAsync(sample));
        // Until the thread does something else, it holds on to the last round.
        await Task.Delay(50);
        var after = Memory();
        Assert.IsEmpty(objects.Where(reference => reference.IsAlive));
        // Every round loads several recordings of 128 KB, so one that stays would show.
        Assert.IsLessThan(12L << 20, after - before, $"{before >> 20} MB before, {after >> 20} MB after");
    }

    /// <summary>Opens one exercise of every kind.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<List<WeakReference>> UseAsync(Sample sample)
    {
        using var listening = await sample.Context.PracticeAsync("sample-l1");
        listening.Start();
        listening.Audio!.Play();
        sample.Time.Advance(1);
        listening.Session.Respond(1, "Friday");
        listening.Submit();
        using var review = await sample.Context.ResumeAsync(sample.Store.Attempts()[0].Id);
        using var reading = await sample.Context.PracticeAsync("sample-r1");
        reading.Session.Respond(1, "TRUE");
        reading.Discard();
        using var intensive = await sample.Context.IntensiveAsync("sample-l1");
        intensive.Toggle();
        using var spelling = await sample.Context.SpellingAsync("sample-s1");
        await spelling.PlayAsync(spelling.AudioPaths[0]);
        using var writing = await sample.Context.WritingAsync(["sample-w1"], isMock: false);
        using var list = sample.Library.List(SidebarSection.Listening, sample.Context);
        sample.Store.DeleteAttempt(sample.Store.Attempts()[0].Id);
        List<WeakReference> result = [new(listening), new(listening.Session), new(listening.Audio), new(review), new(reading), new(intensive), new(spelling), new(writing), new(list), new(sample.Outputs[^1])];
        sample.Outputs.Clear();
        return result;
    }

    private static long Memory()
    {
        for (var pass = 0; pass < 3; pass++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }
        return Environment.WorkingSet;
    }
}
