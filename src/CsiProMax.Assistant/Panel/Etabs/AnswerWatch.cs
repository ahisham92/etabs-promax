namespace CsiProMax.ETABS;

/// <summary>
/// Watches from a thread of its own that a window's thread still answers (Ahmed 2026-12-31: "crash backup"). Every
/// second it asks the thread to answer; when none comes for <see cref="After"/> the window is frozen, and what was given
/// for that runs on the watch's thread (the Engine keeps a copy of its model, CrashNotes writes it down). When the
/// window answers again, that is said too. It never ends, closes or interrupts anything. Time the PC slept does not
/// count: each look counts a few seconds at most, however long ago the last one was.
/// </summary>
internal sealed class AnswerWatch : IDisposable
{
    internal static readonly TimeSpan After = TimeSpan.FromSeconds(5), Every = TimeSpan.FromSeconds(1);

    private readonly Action<Action> _ask;
    private readonly Action _frozen;
    private readonly Action<TimeSpan> _back;
    private readonly Action? _beat;
    private readonly TimeSpan _after, _every;
    private readonly ManualResetEventSlim _stop = new();
    private volatile bool _answered = true;

    /// <param name="ask">Runs what it is given on the watched thread, without waiting (Dispatcher.BeginInvoke).</param>
    /// <param name="frozen">Once per freeze, on the watch's thread, while the window still does not answer.</param>
    /// <param name="back">Once the window answers again: about how long it did not.</param>
    /// <param name="beat">About once a minute while the watch runs.</param>
    internal AnswerWatch(Action<Action> ask, Action frozen, Action<TimeSpan> back, Action? beat = null, TimeSpan? after = null, TimeSpan? every = null)
    {
        (_ask, _frozen, _back, _beat, _after, _every) = (ask, frozen, back, beat, after ?? After, every ?? Every);
        new Thread(Run) { IsBackground = true, Name = "CSI ProMax answer watch", Priority = ThreadPriority.AboveNormal }.Start();
    }

    private void Run()
    {
        var silent = TimeSpan.Zero;
        var sinceBeat = TimeSpan.Zero;
        var told = false;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!_stop.Wait(_every))
        {
            var step = clock.Elapsed; clock.Restart();
            if (step > _every * 3) step = _every * 3; // the PC slept, or was too busy to look
            try
            {
                if (_answered)
                {
                    if (told) _back(silent);
                    told = false; silent = TimeSpan.Zero;
                    _answered = false;
                    _ask(() => _answered = true);
                }
                else
                {
                    silent += step;
                    if (!told && silent >= _after) { told = true; _frozen(); clock.Restart(); }
                }
                if ((sinceBeat += step) >= TimeSpan.FromMinutes(1)) { sinceBeat = TimeSpan.Zero; _beat?.Invoke(); }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* the watch never brings the window down */ }
        }
    }

    public void Dispose() => _stop.Set();
}

/// <summary>
/// What to do when WebView2 says that a page's drawing process failed. One that ended is loaded again at once. One that
/// only does not answer may be busy with a large model, so it gets half a minute first (WebView2 says so again every few
/// seconds while it lasts); it was loaded again at the first word before, which made a slow page slower. After three
/// loads within ten minutes the page is left, and the user is told.
/// </summary>
internal sealed class PageFailures
{
    internal enum Act { Wait, Reload, Leave }

    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(30), Within = TimeSpan.FromMinutes(10);
    internal const int Most = 3;

    private readonly List<DateTime> _loads = [];
    private DateTime _since, _last;

    internal Act Decide(bool unresponsive, DateTime now)
    {
        if (unresponsive)
        {
            // A word long after the last one is a new wait.
            if (_last == default || now - _last > Patience) _since = now;
            _last = now;
            if (now - _since < Patience) return Act.Wait;
        }
        _last = _since = default;
        _loads.RemoveAll(t => now - t > Within);
        if (_loads.Count >= Most) return Act.Leave;
        _loads.Add(now);
        return Act.Reload;
    }
}
