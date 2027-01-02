namespace CsiProMax.Assistant;

/// <summary>
/// Gives back to Windows what this program no longer uses, once the window has been quiet for a moment. .NET clears away what is no longer used only when
/// it needs the room, and on a PC with much memory it hardly ever does: an empty window kept 210 MB of which 3 were in use, and a model of 51,000
/// frames 570 of 100 (2027-01-02; Ahmed the same day: "we need to reduce very low memory so modelling becomes much smoother").
/// </summary>
public static class SpareMemory
{
    /// <summary>How long nothing has been asked before it clears, and how much must have been made since the last time for it to be worth while.</summary>
    internal static TimeSpan Quiet { get; set; } = TimeSpan.FromSeconds(4);
    internal const long Worth = 48L << 20;
    /// <summary>With more than this in use the whole program would stand still for too long: it is then cleared beside the work, without being put together.</summary>
    internal const long Most = 700L << 20;

    private static readonly Timer Later = new(_ => Now());
    private static long _made, _seen;
    private static int _busy, _waits;
    private static bool _again;

    /// <summary>The page has been answered: clears a moment after the last such answer, if enough was made for them.</summary>
    public static void Soon()
    {
        var all = GC.GetTotalAllocatedBytes();
        // The page asks every second whether the model changed: such an answer makes next to nothing, and doesn't put the clearing off.
        if (all - Interlocked.Exchange(ref _seen, all) < 1 << 20 && Volatile.Read(ref _waits) == 1) return;
        if (all - Interlocked.Read(ref _made) < Worth) return;
        Volatile.Write(ref _waits, 1);
        Later.Change(Quiet, Timeout.InfiniteTimeSpan);
    }

    internal static void Now()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        Interlocked.Exchange(ref _made, GC.GetTotalAllocatedBytes()); // before the next one may be asked for, or one asked while this clears would clear again for nothing
        Volatile.Write(ref _waits, 0);
        var again = _again; _again = false;
        try
        {
            // While a Run is being read, everything is in use and more comes: the Run gives its own back at its end.
            if (Tools.EngineRun.IsRunning || GC.GetGCMemoryInfo().HeapSizeBytes > Most)
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false);
                // Much of it may have been the results just handed over, and is gone by then: the rest is put together and given back at the second time.
                if (!again && !Tools.EngineRun.IsRunning) Later.Change(Quiet, Timeout.InfiniteTimeSpan);
                _again = !again;
            }
            else OutOfMemory.Free();
        }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }
}
