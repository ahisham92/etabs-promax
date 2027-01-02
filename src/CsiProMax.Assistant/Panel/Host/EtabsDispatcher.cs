using System.Collections.Concurrent;
using System.Windows.Threading;

namespace CsiProMax.ETABS;

/// <summary>
/// Runs work for the panel and its tools one item at a time on the window's own thread, with the attached ETABS. It has
/// the shape of Sketch ProMax's dispatcher (which queues work for Revit's main thread), so the code that uses it is
/// unchanged. ETABS itself is reached through its API from here; ETABS's own window stays free meanwhile.
/// </summary>
public sealed class EtabsDispatcher
{
    private readonly ConcurrentQueue<Action> _later = new();
    private Dispatcher? _ui;
    private EtabsApp? _app;
    private DispatcherTimer? _idle;
    private volatile bool _running, _stopped;
    private int _waiting;

    // Work that waits for a save going on beside the window's thread (InvokeAsideAsync). Used on the window's thread only.
    private readonly Queue<Action> _behind = new();
    private volatile bool _aside;

    /// <summary>True while a model is being saved beside the window's thread.</summary>
    public bool IsAside => _aside;

    /// <summary>The link the window works on (null before it starts): the chat's tool list follows its model's program.</summary>
    public CsiProMax.Assistant.Etabs.ICsiLink? Link => _app?.Link;

    /// <summary>True while queued work (a tool call) is running.</summary>
    public bool IsRunning => _running;

    /// <summary>True while anything is queued or running.</summary>
    public bool HasWork => _running || Volatile.Read(ref _waiting) > 0;

    /// <summary>Call on the window's thread, once.</summary>
    public void Initialize(EtabsApp application)
    {
        _app = application;
        _ui = Dispatcher.CurrentDispatcher;
        _idle = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.ApplicationIdle, (_, _) => OnIdle(), _ui);
        _idle.Start();
    }

    public void Shutdown(EtabsApp application)
    {
        _stopped = true;
        _idle?.Stop();
        while (_later.TryDequeue(out _)) { }
    }

    /// <summary>Short UI work at the next idle moment, one item at a time.</summary>
    public void Later(Action work)
    {
        if (_stopped) return;
        _later.Enqueue(work);
    }

    public Task<T> InvokeAsync<T>(Func<EtabsApp, T> work) => InvokeAsync(work, CancellationToken.None);

    public Task<T> InvokeAsync<T>(Func<EtabsApp, T> work, CancellationToken ct)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_stopped || _ui is null || _app is null)
        {
            done.SetException(new InvalidOperationException("CSI ProMax is closing."));
            return done.Task;
        }
        Interlocked.Increment(ref _waiting);
        void Turn()
        {
            if (_aside) { _behind.Enqueue(Turn); return; } // one item at a time: after the save
            Interlocked.Decrement(ref _waiting);
            if (ct.IsCancellationRequested) { done.TrySetCanceled(ct); return; }
            _running = true;
            try { done.TrySetResult(work(_app)); }
            catch (Exception ex) { done.TrySetException(ex); }
            finally { _running = false; }
        }
        _ui.BeginInvoke(DispatcherPriority.Normal, Turn);
        return done.Task;
    }

    /// <summary>
    /// The same for work that takes long and touches no window: saving a large model held the whole window for 20 to 30 seconds (F126 of the full test of
    /// 0.5.3, 2027-01-02). It keeps its place in the queue and nothing else is started until it is done, but the window goes on answering.
    /// </summary>
    public Task<T> InvokeAsideAsync<T>(Func<EtabsApp, T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_stopped || _ui is null || _app is null)
        {
            done.SetException(new InvalidOperationException("CSI ProMax is closing."));
            return done.Task;
        }
        var (ui, app) = (_ui, _app);
        Interlocked.Increment(ref _waiting);
        void Turn()
        {
            if (_aside) { _behind.Enqueue(Turn); return; }
            Interlocked.Decrement(ref _waiting);
            _running = _aside = true;
            Task.Run(() =>
            {
                T? made = default; Exception? failed = null;
                try { made = work(app); } catch (Exception ex) { failed = ex; }
                ui.BeginInvoke(DispatcherPriority.Normal, () =>
                {
                    _running = _aside = false;
                    if (failed is null) done.TrySetResult(made!); else done.TrySetException(failed);
                    for (var n = _behind.Count; n > 0; n--) ui.BeginInvoke(DispatcherPriority.Normal, _behind.Dequeue());
                });
            });
        }
        ui.BeginInvoke(DispatcherPriority.Normal, Turn);
        return done.Task;
    }

    /// <summary>The same as <see cref="InvokeAsync{T}(Func{EtabsApp, T}, CancellationToken)"/>: ETABS has no event-only calls.</summary>
    public Task<T> InvokeFromEventAsync<T>(Func<EtabsApp, T> work, CancellationToken ct = default) => InvokeAsync(work, ct);

    /// <summary>Raised on the window's thread when nothing is running, about four times a second.</summary>
    internal static event Action<EtabsApp>? Idle;

    private void OnIdle()
    {
        if (_stopped || _running || _app is null) return;
        try { Idle?.Invoke(_app); } catch (Exception) { }
        if (_later.TryDequeue(out var work))
        {
            try { work(); } catch (Exception) { }
        }
    }

    /// <summary>How many idle moments were seen: proof the window's thread is turning over.</summary>
    internal int Heard => Volatile.Read(ref _heard);
    private int _heard;

    /// <summary>What holds ETABS's own window (a dialog, a long operation), seen from outside it.</summary>
    internal ETABSBlock.State Blocker() => ETABSBlock.Read(CsiProMax.App.MainWindow);

    internal Task<ETABSBlock.State> BlockerAsync() => Task.FromResult(Blocker());

    /// <summary>The window's thread always picks work up, so there is never a dialog of ETABS's in the way here.</summary>
    internal Task<string?> WaitForPickupAsync(Task pickedUp, string what, int maxMs, int dialogMs, CancellationToken ct) =>
        Task.FromResult<string?>(null);
}
