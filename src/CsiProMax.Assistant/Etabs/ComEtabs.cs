using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// The running ETABS, through ETABS's own API (the same one ETABS plug-ins and spreadsheets use). ETABS must be open
/// and licensed: this attaches to it and never starts, unlocks or stands in for it. Calls are made by name at run
/// time through <see cref="EtabsApi"/>, so nothing of ETABS is needed to build. Every call runs on one thread of its
/// own, one at a time.
/// </summary>
public sealed class ComEtabs : ICsiLink, IDisposable
{
    /// <summary>
    /// The COM apartment of the thread that talks to the program. --mta on the command line makes it multi-threaded,
    /// as CSI's own console examples are: a way to try, on a real program, whether a call that never comes back
    /// (SAP2000's RunAnalysis in the first full field test) is the apartment's doing.
    /// </summary>
    public static ApartmentState Apartment { get; set; } = ApartmentState.STA;

    private BlockingCollection<Action> _work = new();
    private Thread _thread;
    /// <summary>The lock of the read session (its own object: <see cref="_work"/> is replaced by <see cref="Renew"/>).</summary>
    private readonly object _gate = new();
    private dynamic? _model;

    private readonly int? _pid;

    public CsiProgram Program { get; }

    /// <param name="pid">The ETABS window to work on, by its process id. Left out: the one ETABS marks as active for the API.</param>
    /// <param name="program">Which CSI program this link drives. Left out: ETABS.</param>
    public ComEtabs(int? pid = null, CsiProgram? program = null)
    {
        _pid = pid;
        Program = program ?? CsiProgram.Etabs;
        _thread = Worker(_work);
    }

    private Thread Worker(BlockingCollection<Action> work)
    {
        var thread = new Thread(() => { foreach (var job in work.GetConsumingEnumerable()) job(); }) { IsBackground = true, Name = Program.ProcessName };
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(Apartment);
        thread.Start();
        return thread;
    }

    private readonly Func<dynamic>? _start;
    private bool _started;

    /// <summary>
    /// A link to a window of the program that this link starts for itself (the field test's scratch window): the
    /// model comes from <paramref name="start"/>, called once on this link's own thread. It never attaches to a
    /// window the engineer has open, and when its window is gone it says so instead of looking for another.
    /// </summary>
    internal ComEtabs(CsiProgram program, Func<dynamic> start) : this(null, program)
    {
        _start = start;
        // The scratch model is small: its analysis takes seconds, so a long wait means a window is waiting.
        AnalysisLimit = TimeSpan.FromMinutes(10);
    }

    public void Dispose()
    {
        _work.CompleteAdding();
        try { _pipe?.Dispose(); } catch (Exception) { /* the program has gone already */ }
    }

    /// <summary>
    /// How long an ordinary call (a read, a table, a definition, a change) may take before the link stops waiting
    /// for it. Reading a large table takes seconds to a minute; a call still out after this is waiting on something.
    /// </summary>
    public TimeSpan CallLimit { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How much longer than <see cref="CallLimit"/> a call may take while the program's own process is at work on it: none, but for an Engine
    /// run. ETABS needed 466 s for one table of the large building; given up after 180, its answer was thrown away and every table asked for
    /// in the 286 s it went on came back empty (fault F105, 2027-01-02). A message waiting in its window uses no processor time, so
    /// that is still given up on after the usual limit.
    /// </summary>
    public TimeSpan BusyLimit { get; set; } = TimeSpan.Zero;

    /// <summary>The processor time the program has used so far; null when it can't be told. A test gives its own.</summary>
    internal Func<TimeSpan?>? Used { get; set; }

    private TimeSpan? ProcessorTime()
    {
        if (Used is { } test) return test();
        try { if (ProcessId is not int pid) return null; using var p = System.Diagnostics.Process.GetProcessById(pid); return p.TotalProcessorTime; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or COMException) { return null; }
    }

    /// <summary>How often a busy program is looked at.</summary>
    internal TimeSpan Look { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Waits on while the program works: a third of one processor at least since the last look. True when the call came back.</summary>
    private bool AtWork(WaitHandle done)
    {
        if (BusyLimit <= TimeSpan.Zero) return false;
        var since = System.Diagnostics.Stopwatch.StartNew();
        var used = ProcessorTime();
        while (used is { } before && since.Elapsed < BusyLimit)
        {
            if (done.WaitOne(Look)) return true;
            used = ProcessorTime();
            if (used is not { } now || (now - before).TotalSeconds < Look.TotalSeconds / 3) return false;
        }
        return false;
    }

    /// <summary>
    /// How long an analysis, a design, or opening or saving a model may take (the calls whose purpose starts with
    /// "run ", "start ", "open ", "save " or "import "). A large
    /// model's analysis can take hours, so the engineer's own window gets hours; a scratch window's model is small.
    /// </summary>
    public TimeSpan AnalysisLimit { get; set; } = TimeSpan.FromHours(4);

    /// <summary>The call the program has not come back from, while it is still out ("" when none).</summary>
    private volatile string _stuck = "";

    /// <summary>What the program's windows showed when the call was given up on ("" when not read).</summary>
    private volatile string _stuckSeen = "";

    /// <summary>Which worker thread the calls are on: a call of an earlier one that comes back late changes nothing.</summary>
    private int _generation;

    /// <summary>Whether this stuck call was already given a fresh thread and a fresh attach (once per stuck call).</summary>
    private bool _renewed;

    /// <summary>
    /// The engineer's SAFE 22.7 never came back from one "read the model" while the field test ran, and every tool after
    /// it failed at once for the rest of the run (tester's SAFE-only test, 0.4.66). When the program's window still
    /// answers Windows, the link leaves the thread waiting on that call, starts a fresh one and attaches again, once
    /// per stuck call; a scratch window the test started is not attached again (it has no other way in).
    /// </summary>
    private bool Renew()
    {
        if (_renewed || _start is not null || _work.IsAddingCompleted) return false;
        if (!OperatingSystem.IsWindows() || ProcessId is not int pid || !Packs.PackWatcher.Responding(pid)) return false;
        _renewed = true;
        var old = _work;
        Interlocked.Increment(ref _generation);
        _work = new BlockingCollection<Action>();
        _thread = Worker(_work);
        old.CompleteAdding();
        _model = null;
        // The pipe of a program on the .NET Framework is opened again too; the old one is let go of on the side.
        if (_pipe is { } pipe) { _pipe = null; _ = Task.Run(() => { try { pipe.Dispose(); } catch (Exception) { } }); }
        _stuck = "";
        Interlocked.Exchange(ref _refreshing, 0);
        return true;
    }

    /// <summary>The titles of the program's windows, for a message about a call that did not come back.</summary>
    private string Seen()
    {
        try
        {
            if (!OperatingSystem.IsWindows() || ProcessId is not int pid) return "";
            var titles = ScratchDialogs.Of(pid).Select(w => "'" + w.Title + "'").Where(t => t.Length > 2).Take(8).ToList();
            return titles.Count == 0 ? "" : $" {Program.Name}'s windows then: {string.Join(", ", titles)}.";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return ""; }
    }

    // The field test's own "start" of a scratch window is long too: SAP2000 24's ApplicationStart came back after
    // 192 s on Ehab's PC, so the 3-minute call limit gave up on it before ScratchProgram.StartTimeout did and every
    // SAP2000 step failed at "start" (field test 2026-12-15).
    internal static bool IsLong(string what) =>
        what.Equals("start", StringComparison.OrdinalIgnoreCase) ||
        new[] { "run ", "start ", "open ", "save ", "import " }.Any(w => what.StartsWith(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>When the units were last set over themselves (<see cref="Environment.TickCount64"/>); 0 for not since a model was opened.</summary>
    private long _unitsSet;

    /// <summary>
    /// Every number the API gives or takes goes by the present units, and a model opened after another can leave them wrong
    /// inside the program (<see cref="EditableTables.SetUnitsAgain"/>), one opened by hand in its window too. So they are set
    /// over themselves after an opening and before the first call of a tool: once a second at most, as some tools make
    /// thousands of calls.
    /// </summary>
    private void UnitsAgain(object m)
    {
        var now = Environment.TickCount64;
        if (_unitsSet != 0 && now - _unitsSet < 1000) return;
        EditableTables.SetUnitsAgain((dynamic)m);
        _unitsSet = Environment.TickCount64; // from its end: on the large building it takes ETABS 2.3 s
    }

    /// <summary>
    /// Whether a call's numbers go by the present units. A table's do not: ETABS gives it in units of its own, right also while the present
    /// ones are wrong inside (<see cref="EditableTables.SetUnitsAgain"/>). On the analysed large building setting them takes 2.3 s, and as
    /// each table took longer than a second they were set before every one: 30 of the 49 s its 13 design tables took (Run of 2027-01-01).
    /// The reads of <see cref="Tools.NumericResults"/> set them themselves, each time.
    /// Nor do names: the load cases and combinations asked for before the first design table cost another 2.3 s.
    /// </summary>
    internal static bool ByUnits(string what) =>
        what is not ("read a table" or "list the tables" or "read the fields of a table" or "count the objects" or "list the load cases" or "list the load combinations") && !Tools.NumericResults.SetsUnits(what);

    /// <summary>
    /// Runs one piece of work on the program's thread and waits for it, for at most <see cref="CallLimit"/>
    /// (<see cref="AnalysisLimit"/> for an analysis or design). A call the program does not come back from (a message
    /// waiting in its window, such as "Analysis Complete") is given up on with a message that says so, and every
    /// later call says the same at once instead of waiting behind it, until the program answers that call.
    /// </summary>
    private T On<T>(string what, Func<dynamic, T> body)
    {
        var app = Program.Name;
        if (_stuck is { Length: > 0 } stuck && !Renew())
            throw new EtabsException($"{app} has still not come back from the last call ({stuck}). A message may be waiting in {app}'s window " +
                "(such as \"Analysis Complete\" or a licence notice): answer or close it there, then try again." + _stuckSeen) { NoAnswer = true };
        // A call made from inside another call (a tool's Raw work that asks the link for the load cases) is already on
        // the program's thread: it runs at once. Queued, it would wait for the call it is part of, which never ends.
        if (Thread.CurrentThread == _thread) return body(Model());
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var generation = Volatile.Read(ref _generation);
        try { _work.Add(Job); }
        catch (InvalidOperationException) { throw new EtabsException($"The link to {app} was closed."); }
        void Job()
        {
            try { var m = Model(); if (ByUnits(what)) UnitsAgain(m); done.SetResult(body(m)); }
            catch (EtabsException ex) { done.SetException(ex); }
            // Out of memory stays itself: a table read then reads a load case at a time (ReadTable).
            catch (OutOfMemoryException ex) { done.SetException(ex); }
            catch (COMException ex)
            {
                // ETABS was closed, or is closing: attach again on the next call.
                _model = null;
                done.SetException(new EtabsException($"{app} did not answer ({what}). Is {app} still open? {ex.Message}"));
            }
            catch (Exception ex) { done.SetException(new EtabsException($"{app} could not {what}: {ex.Message}")); }
            finally { if (IsLong(what) || what.Contains("new", StringComparison.OrdinalIgnoreCase) || what.Contains("model", StringComparison.OrdinalIgnoreCase)) _unitsSet = 0; if (generation == Volatile.Read(ref _generation)) _stuck = ""; }
        }
        var limit = IsLong(what) ? AnalysisLimit : CallLimit;
        // Waits without throwing: a call that failed must come out as its own EtabsException below, never wrapped
        // in an AggregateException that no "catch (EtabsException)" would take.
        if (!((IAsyncResult)done.Task).AsyncWaitHandle.WaitOne(limit) && !AtWork(((IAsyncResult)done.Task).AsyncWaitHandle))
        {
            _stuck = Volatile.Read(ref _refreshing) == 1 ? "refresh the view" : what;
            _stuckSeen = Seen();
            // The call may still come back later; the next call works again from then on.
            throw new EtabsException($"{app} did not come back from \"{what}\" within {Span(limit)}. A message may be waiting in {app}'s window " +
                "(such as \"Analysis Complete\" or a licence notice): answer or close it there, then try again." + _stuckSeen) { NoAnswer = true };
        }
        _renewed = false;
        try { return done.Task.GetAwaiter().GetResult(); }
        catch (EtabsException) { throw; }
    }

    /// <summary>The last table a link read (or is reading), with its size: what an out-of-memory failure names.</summary>
    public static string LastRead { get; private set; } = "none";

    private static string Span(TimeSpan t) => t.TotalHours >= 1 ? $"{t.TotalHours:0.#} hours" : t.TotalMinutes >= 1 ? $"{t.TotalMinutes:0} minutes" : $"{t.TotalSeconds:0} seconds";

    /// <summary>The same for work that gives nothing back. Its own name, so a call can never be mistaken for one that does.</summary>
    public object? Raw(string what, Func<dynamic, object?> work) => On<object?>(what, m => work(m));

    private void Do(string what, Action<dynamic> body)
    {
        Forget();
        On<bool>(what, m => { body(m); return true; });
    }

    private dynamic Model()
    {
        if (_model is not null) return _model;
        var app = Program.Name;
        if (_start is not null)
        {
            if (_started) throw new EtabsException($"The scratch {app} window is no longer there.");
            _started = true;
            _model = _start();
            return _model!;
        }
        if (!OperatingSystem.IsWindows()) throw new EtabsException($"{app} runs on Windows only.");
        var apiFile = EtabsApi.FindApiFile(Program, _pid);
        if (!File.Exists(apiFile))
            throw new EtabsException($"{app} is not installed on this PC, or its API is not registered. Open {app} once as administrator to register it.");
        // A program on the .NET Framework (ETABS 21, SAP2000 25, SAFE 21 and older): its API file reaches it through
        // .NET Remoting, which this .NET 8 window does not have. Its Helper answered nothing on SAFE 20, ETABS 20 and
        // SAP2000 24 (tester's field test, 2026-11-26), so every read said the window was closed. The calls go through
        // the plug-in's pipe instead.
        if (EtabsApi.RunsOnFramework(apiFile)) return _model = ThroughPipe(apiFile);
        // Plain COM late binding fails on ETABS 23 ("Specified cast is not valid" for SapModel), so the calls go
        // through the API's own interfaces in ETABSv1.dll, still by name.
        dynamic? etabs = EtabsApi.Attach(apiFile, Program, _pid);
        // The plug-in's pipe as well, when the API did not find the window the plug-in was started from.
        if (etabs is null && _pid is int pid && Running(pid) && ApiPipe.ToPlugin(pid, app) is { } plugin) return _model = Keep(plugin);
        if (etabs is null)
            throw new EtabsException(_pid is int gone && !Running(gone) ? $"The {app} window this was started from is closed. Start CSI ProMax again from {app}'s Tools menu."
                : _pid is null ? $"{app} is not open. Open {app} and a model, then try again."
                : $"{app} is open, but its API did not answer CSI ProMax. Close this window and start CSI ProMax again from {app}'s Tools menu.");
        _model = etabs.SapModel;
        return _model!;
    }

    /// <summary>The pipe to a .NET Framework program this link calls through (null: the program's API is called here).</summary>
    private ApiPipe? _pipe;

    /// <summary>How this link reaches the program, for the report: "the program's API", or the pipe's host.</summary>
    public string Via => _pipe?.Via ?? "the program's API";

    private dynamic Keep(ApiPipe pipe)
    {
        _pipe?.Dispose();
        _pipe = pipe;
        dynamic root = pipe.Root();
        return pipe.RootType.Name == "cOAPI" ? root.SapModel : root;
    }

    /// <summary>
    /// The model of a .NET Framework program: through the plug-in in the window this was started from, else through
    /// Windows PowerShell (the program's running window).
    /// </summary>
    private dynamic ThroughPipe(string apiFile)
    {
        var app = Program.Name;
        if (_pid is int pid)
        {
            if (!Running(pid)) throw new EtabsException($"The {app} window this was started from is closed. Start CSI ProMax again from {app}'s Tools menu.");
            if (ApiPipe.ToPlugin(pid, app) is { } plugin) return Keep(plugin);
        }
        else if (Process.GetProcessesByName(Program.ProcessName).Length == 0)
            throw new EtabsException($"{app} is not open. Open {app} and a model, then try again.");
        try { return Keep(ApiPipe.ToPowerShell(Program, apiFile, "attach", _pid)); }
        catch (Exception ex) when (ex is EtabsException or System.Reflection.TargetInvocationException or COMException)
        {
            var why = ex is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner.Message : ex.Message;
            throw new EtabsException($"{app} on this PC runs on the .NET Framework, and CSI ProMax reaches it through its plug-in. Close this window and start CSI ProMax " +
                $"from {app}'s Tools menu (if CSI ProMax is not in that menu, close {app} and run the install line again). ({why})");
        }
    }

    /// <summary>The process of the window this link started for itself (the scratch window), once it is known.</summary>
    internal int? Known { get; set; }

    /// <summary>The program's process: the window this link was started from, else the only one open (null: none or several).</summary>
    public int? ProcessId
    {
        get
        {
            if ((_pid ?? Known) is int pid) return Running(pid) ? pid : null;
            var all = Process.GetProcessesByName(Program.ProcessName);
            try { return all.Length == 1 ? all[0].Id : null; }
            finally { foreach (var p in all) p.Dispose(); }
        }
    }

    /// <summary>A form open in the engineer's window. A window this link started for itself has nobody at it, and its pop-ups are
    /// answered by the ones that watch it (ScratchDialogs), so none is looked for there.</summary>
    public string? OpenForm() => _start is null && ProcessId is int pid ? OpenForms.Of(pid, Program.Name) : null;

    private static bool Running(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>The API answers 0 when a call worked. The refusal names the program this link drives, never another.</summary>
    private void Ok(object result, string what)
    {
        if (Convert.ToInt32(result) != 0) throw new EtabsException($"{Program.Name} refused to {what}.");
    }

    private static string[] None => [];
    private static double[] NoNumbers => [];

    public ModelInfo Info() => On("read the model", m =>
    {
        string version = ""; double number = 0;
        try { m.GetVersion(ref version, ref number); } catch (Exception ex) when (ex is not COMException) { }
        int force = 0, length = 0, temperature = 0;
        try { m.GetPresentUnits_2(ref force, ref length, ref temperature); } catch (Exception ex) when (ex is not COMException) { }
        string file = Convert.ToString(m.GetModelFilename(true)) ?? "";
        bool locked = Convert.ToBoolean(m.GetModelIsLocked());
        var (f, l, t) = (Name(Forces, force), Name(Lengths, length), Name(Temperatures, temperature));
        // SAP2000 26 answered GetPresentUnits_2 with nothing on Ahmed's PC: every program also has the older
        // GetPresentUnits, one value naming all three (kN_m_C).
        if (f.Length == 0 || l.Length == 0)
            try { object present = m.GetPresentUnits(); (f, l, t) = Units(present); } catch (Exception ex) when (ex is not COMException) { }
        return new ModelInfo(file, version, f, l, t, locked);
    });

    /// <summary>The CSI eUnits value, by its name (kN_m_C) or its number (6), as force, length and temperature.</summary>
    internal static (string Force, string Length, string Temperature) Units(object? units)
    {
        var text = Convert.ToString(units, System.Globalization.CultureInfo.InvariantCulture) ?? "";
        if (int.TryParse(text, out var number)) text = number >= 1 && number <= UnitNames.Length ? UnitNames[number - 1] : "";
        var parts = text.Split('_');
        if (parts.Length != 3) return ("", "", "");
        var force = parts[0].Equals("Ton", StringComparison.OrdinalIgnoreCase) ? "tonf" : parts[0];
        return (force, parts[1], parts[2]);
    }

    internal static readonly string[] UnitNames =
    [
        "lb_in_F", "lb_ft_F", "kip_in_F", "kip_ft_F", "kN_mm_C", "kN_m_C", "kgf_mm_C", "kgf_m_C",
        "N_mm_C", "N_m_C", "Ton_mm_C", "Ton_m_C", "kN_cm_C", "kgf_cm_C", "N_cm_C", "Ton_cm_C",
    ];

    private static readonly string[] Forces = ["", "lb", "kip", "N", "kN", "kgf", "tonf"];
    private static readonly string[] Lengths = ["", "in", "ft", "micron", "mm", "cm", "m"];
    private static readonly string[] Temperatures = ["", "F", "C"];
    private static string Name(string[] names, int value) => value > 0 && value < names.Length ? names[value] : "";

    public IReadOnlyList<StoryRow> Stories() => On("read the stories", m =>
    {
        double baseElevation = 0; int n = 0;
        string[] names = None, similar = None; double[] elevations = NoNumbers, heights = NoNumbers, spliceHeight = NoNumbers;
        bool[] master = [], splice = []; int[] color = [];
        Ok(m.Story.GetStories_2(ref baseElevation, ref n, ref names, ref elevations, ref heights, ref master, ref similar, ref splice, ref spliceHeight, ref color), "list the stories");
        var rows = new List<StoryRow> { new("Base", baseElevation, 0) };
        for (var i = 0; i < n; i++) rows.Add(new StoryRow(names[i], elevations[i], heights[i]));
        return (IReadOnlyList<StoryRow>)rows.OrderBy(r => r.Elevation).ToList();
    });

    public IReadOnlyList<FrameRow> Frames() => On("read the frames", m =>
        // A null line (section "None", which the API answers as "") is no frame: ETABS 23 listed the Modeler's slab
        // line release line CPM-LR as frame 72 with no section (0.4.59 full field test).
        (IReadOnlyList<FrameRow>)((IReadOnlyList<FrameRow>)AllFrames(m)).Where(r => !IsNullLine(r.Section)).ToList());

    /// <summary>Every line object the program has, null lines too (their section ""): FrameObj.GetAllFrames.</summary>
    internal static IReadOnlyList<FrameRow> AllFrames(dynamic m)
    {
        int n = 0; string[] names = None, sections = None, stories = None, p1 = None, p2 = None;
        double[] x1 = NoNumbers, y1 = NoNumbers, z1 = NoNumbers, x2 = NoNumbers, y2 = NoNumbers, z2 = NoNumbers, angle = NoNumbers;
        double[] o1x = NoNumbers, o2x = NoNumbers, o1y = NoNumbers, o2y = NoNumbers, o1z = NoNumbers, o2z = NoNumbers; int[] cardinal = [];
        int answer = Convert.ToInt32(m.FrameObj.GetAllFrames(ref n, ref names, ref sections, ref stories, ref p1, ref p2, ref x1, ref y1, ref z1, ref x2, ref y2, ref z2,
            ref angle, ref o1x, ref o2x, ref o1y, ref o2y, ref o1z, ref o2z, ref cardinal, "Global"));
        if (answer != 0) throw new EtabsException("The program refused to list the frames.");
        var rows = new List<FrameRow>(n);
        for (var i = 0; i < n; i++)
            rows.Add(new FrameRow(names[i], sections[i] ?? "", stories[i] ?? "", EtabsWords.FrameKind(x1[i], y1[i], z1[i], x2[i], y2[i], z2[i]), x1[i], y1[i], z1[i], x2[i], y2[i], z2[i]));
        return rows;
    }

    public IReadOnlyList<AreaRow> Areas() => On("read the areas", m =>
    {
        int n = 0; string[] names = None;
        Ok(m.AreaObj.GetNameList(ref n, ref names), "list the areas");
        var points = new Dictionary<string, (double, double, double)>(StringComparer.Ordinal);
        {
            int count = 0; string[] pn = None; double[] x = NoNumbers, y = NoNumbers, z = NoNumbers;
            Ok(m.PointObj.GetAllPoints(ref count, ref pn, ref x, ref y, ref z, "Global"), "list the points");
            for (var i = 0; i < count; i++) points[pn[i]] = (x[i], y[i], z[i]);
        }
        var rows = new List<AreaRow>(n);
        for (var i = 0; i < n; i++)
        {
            int count = 0; string[] corners = None; string section = "";
            // An opening is an area object to the API (section "None"), not a floor or a wall: the Modeler keeps its
            // openings apart, and ETABS 23 listed the Modeler's CPM-OPEN as a 15th area (0.4.57 field test).
            if (IsOpening(m, names[i])) continue;
            Ok(m.AreaObj.GetPoints(names[i], ref count, ref corners), "read an area's corners");
            m.AreaObj.GetProperty(names[i], ref section);
            var at = corners.Take(count).Select(c => points.TryGetValue(c, out var p) ? p : (0, 0, 0)).ToList();
            var level = at.Count > 0 && at.All(p => Math.Abs(p.Item3 - at[0].Item3) < 1e-6);
            rows.Add(new AreaRow(names[i], section, level ? "floor" : "wall", at));
        }
        return (IReadOnlyList<AreaRow>)rows;
    });

    /// <summary>A line object with no section: ETABS's null line ("None", answered as "" by GetAllFrames).</summary>
    internal static bool IsNullLine(string? section) => string.IsNullOrWhiteSpace(section) || section.Trim().Equals("None", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the program marks the area an opening (AreaObj.GetOpening); a program without the call has none.</summary>
    private static bool IsOpening(dynamic m, string name)
    {
        try { bool open = false; return Convert.ToInt32(m.AreaObj.GetOpening(name, ref open)) == 0 && open; }
        catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException or ArgumentException) { return false; }
    }

    public IReadOnlyList<PointRow> Points() => On("read the points", m =>
    {
        int n = 0; string[] names = None; double[] x = NoNumbers, y = NoNumbers, z = NoNumbers;
        Ok(m.PointObj.GetAllPoints(ref n, ref names, ref x, ref y, ref z, "Global"), "list the points");
        return (IReadOnlyList<PointRow>)Enumerable.Range(0, n).Select(i => new PointRow(names[i], x[i], y[i], z[i])).ToList();
    });

    public bool[] Restraint(string point) => On("read a support", m =>
    {
        bool[] value = new bool[6];
        Ok(m.PointObj.GetRestraint(point, ref value), $"read the support of point {point}");
        return value;
    });

    public IReadOnlyList<(string Kind, string Name)> Selected() => On("read the selection", m =>
    {
        int n = 0; int[] types = []; string[] names = None;
        Ok(m.SelectObj.GetSelected(ref n, ref types, ref names), "read the selection");
        return (IReadOnlyList<(string, string)>)Enumerable.Range(0, n)
            .Select(i => (types[i] switch { 1 => "point", 2 => "frame", 5 => "area", 7 => "link", _ => "other" }, names[i])).ToList();
    });

    public void ClearSelection() => Do("clear the selection", m => { Ok(m.SelectObj.ClearSelection(), "clear the selection"); });

    public void Select(string kind, string name) => Do("select", m =>
    {
        Ok(kind switch
        {
            "frame" => m.FrameObj.SetSelected(name, true, 0),
            "area" => m.AreaObj.SetSelected(name, true, 0),
            "point" => m.PointObj.SetSelected(name, true, 0),
            "tendon" => m.TendonObj.SetSelected(name, true, 0), // its pieces are frame elements in the results (Others in NumericResults)
            _ => throw new EtabsException($"'{kind}' can't be selected: use frame, area or point."),
        }, $"select {kind} {name}");
    });

    private IReadOnlyList<string> Names(string what, Func<dynamic, object> list) => On($"list the {what}", m =>
    {
        var names = (string[])list(m);
        return (IReadOnlyList<string>)names.ToList();
    });

    public IReadOnlyList<string> FrameSections() => Names("frame sections", m => { int n = 0; string[] a = None; Ok(m.PropFrame.GetNameList(ref n, ref a), "list the frame sections"); return (a ?? None).Take(n).ToArray(); });
    public IReadOnlyList<string> AreaSections() => Names("slab and wall sections", m => { int n = 0; string[] a = None; Ok(m.PropArea.GetNameList(ref n, ref a), "list the slab and wall sections"); return (a ?? None).Take(n).ToArray(); });
    public IReadOnlyList<string> Materials() => Names("materials", m => { int n = 0; string[] a = None; Ok(m.PropMaterial.GetNameList(ref n, ref a), "list the materials"); return (a ?? None).Take(n).ToArray(); });
    public IReadOnlyList<string> LoadCases() => Names("load cases", m => { int n = 0; string[] a = None; Ok(m.LoadCases.GetNameList(ref n, ref a), "list the load cases"); return (a ?? None).Take(n).ToArray(); });
    public IReadOnlyList<string> Combos() => Names("load combinations", m => { int n = 0; string[] a = None; Ok(m.RespCombo.GetNameList(ref n, ref a), "list the load combinations"); return (a ?? None).Take(n).ToArray(); });

    public IReadOnlyList<LoadPatternRow> LoadPatterns() => On("read the load patterns", m =>
    {
        int n = 0; string[] names = None;
        Ok(m.LoadPatterns.GetNameList(ref n, ref names), "list the load patterns");
        var rows = new List<LoadPatternRow>(n);
        for (var i = 0; i < n; i++)
        {
            int type = 0; double self = 0;
            try { m.LoadPatterns.GetLoadType(names[i], ref type); m.LoadPatterns.GetSelfWTMultiplier(names[i], ref self); }
            catch (Exception ex) when (ex is not COMException) { }
            var name = EtabsWords.PatternTypes.FirstOrDefault(t => t.Value == type).Name ?? "Other";
            rows.Add(new LoadPatternRow(names[i], name, self));
        }
        return (IReadOnlyList<LoadPatternRow>)rows;
    });

    public string AddFrame(double x1, double y1, double z1, double x2, double y2, double z2, string section) => On("add a frame", m =>
    {
        string name = "";
        Ok(m.FrameObj.AddByCoord(x1, y1, z1, x2, y2, z2, ref name, section, "", "Global"), $"add a frame with section {section}");
        return name;
    });

    public string AddArea(IReadOnlyList<(double X, double Y, double Z)> corners, string section) => On("add an area", m =>
    {
        double[] x = corners.Select(c => c.X).ToArray(), y = corners.Select(c => c.Y).ToArray(), z = corners.Select(c => c.Z).ToArray();
        string name = "";
        Ok(m.AreaObj.AddByCoord(corners.Count, ref x, ref y, ref z, ref name, section, "", "Global"), $"add an area with section {section}");
        return name;
    });

    // ETABS 23 answers SetSection for a frame that is not there with 0 (done), as if it had worked (0.4.9 field test,
    // Ahmed's PC): the section is read back, so a missing object or a change the program did not make is reported.
    public void SetFrameSection(string name, string section) => Do("change a section", m =>
    {
        Ok(m.FrameObj.SetSection(name, section, 0, 0.0, 0.0), $"give frame {name} the section {section}");
        string now = "", auto = "";
        try { m.FrameObj.GetSection(name, ref now, ref auto); } catch (Exception ex) when (ex is not COMException) { now = section; }
        Given("frame", name, section, now);
    });
    public void SetAreaSection(string name, string section) => Do("change a section", m =>
    {
        Ok(m.AreaObj.SetProperty(name, section, 0), $"give area {name} the section {section}");
        string now = "";
        try { m.AreaObj.GetProperty(name, ref now); } catch (Exception ex) when (ex is not COMException) { now = section; }
        Given("area", name, section, now);
    });

    /// <summary>Throws when the section read back is not the one given: the object is not there, or the program kept its old section.</summary>
    internal void Given(string kind, string name, string section, string? now)
    {
        if (string.Equals(now ?? "", section, StringComparison.OrdinalIgnoreCase)) return;
        throw new EtabsException(string.IsNullOrEmpty(now)
            ? $"{Program.Name} has no {kind} named {name}, so it was not given {section}."
            : $"{Program.Name} kept {kind} {name} on {now}, not {section}.");
    }

    public void Delete(string kind, string name) => Do("delete", m =>
    {
        Ok(kind switch
        {
            "frame" => m.FrameObj.Delete(name, 0),
            "area" => m.AreaObj.Delete(name, 0),
            // A joint nothing is drawn to: the program keeps it as a "special point" and lets only such a one go.
            // (delete_joints left its test joints in the model on ETABS 23, 2026-11-25: this kind was not known here.)
            "point" => m.PointObj.DeleteSpecialPoint(name, 0),
            _ => throw new EtabsException($"'{kind}' can't be deleted here: use frame, area or point."),
        }, kind == "point" ? $"delete joint {name} (a joint that frames or areas use cannot be deleted)" : $"delete {kind} {name}");
    });

    public void SetRestraint(string point, bool[] restraint) => Do("set a support", m =>
    {
        bool[] value = restraint.ToArray();
        Ok(m.PointObj.SetRestraint(point, ref value, 0), $"set the support of point {point}");
    });

    public void AddLoadPattern(string name, string type, double selfWeight) => Do("add a load pattern", m =>
    {
        var value = EtabsWords.PatternTypes.FirstOrDefault(t => string.Equals(t.Name, type, StringComparison.OrdinalIgnoreCase)).Value;
        if (value == 0) throw new EtabsException($"'{type}' is not a load pattern type. Use one of: {string.Join(", ", EtabsWords.PatternTypes.Select(t => t.Name))}.");
        Ok(m.LoadPatterns.Add(name, value, selfWeight, true), $"add the load pattern {name}");
    });

    // Direction 10 is gravity; type 1 is a force per length.
    public void SetFrameLoad(string frame, string pattern, double value, bool replace) => Do("load a frame", m => { Ok(m.FrameObj.SetLoadDistributed(frame, pattern, 1, 10, 0.0, 1.0, value, value, "Global", true, replace, 0), $"put the load on frame {frame}"); });

    public void SetAreaLoad(string area, string pattern, double value, bool replace) => Do("load an area", m => { Ok(m.AreaObj.SetLoadUniform(area, pattern, value, 10, replace, "Global", 0), $"put the load on area {area}"); });

    public void AddCombo(string name, IReadOnlyList<(string Case, double Factor)> cases) => Do("add a combination", m =>
    {
        Ok(m.RespCombo.Add(name, 0), $"add the combination {name}");
        foreach (var (item, factor) in cases)
        {
            int kind = 0; // a load case
            Ok(m.RespCombo.SetCaseList(name, ref kind, item, factor), $"add {item} to the combination {name}");
        }
    });

    public IReadOnlyList<TableName> Tables()
    {
        if (_session is { Tables: { } kept }) return kept;
        var list = On("list the tables", m =>
        {
            var given = WithStories((IReadOnlyList<TableName>)ListTables(m.DatabaseTables, Program.Name), Program);
            if (NoResultsListed(given) && Locked(m))
            {
                ShowAll(m);
                _shown = null;
                given = WithStories((IReadOnlyList<TableName>)ListTables(m.DatabaseTables, Program.Name), Program);
                if (NoResultsListed(given)) given = given.Select(t => t.Empty && t.Import == 0 && !DesignOnly(t.Name) ? t with { Empty = false } : t).ToList();
            }
            return Program.Key == CsiProgram.Sap2000.Key ? WithDesigns(given, (IReadOnlyCollection<string>)DesignsDone(m)) : given;
        });
        if (_session is { } s) s.Tables = list;
        return list;
    }

    /// <summary>
    /// Whether the two tables every analysed model has rows in are listed, both as empty. SAP2000 26.3 lists its result
    /// tables so when the load cases selected for its tables are those of the model that was open before (model RM run a
    /// second time in the same window, 2026-12-30): every load case and combination is selected then, and the list asked
    /// for again. If they are still empty the word is not taken, and each result table says itself whether it has rows.
    /// </summary>
    internal static bool NoResultsListed(IReadOnlyList<TableName> list)
    {
        var two = list.Where(t => t.Name is "Base Reactions" or "Joint Displacements").ToList();
        return two.Count > 0 && two.TrueForAll(t => t.Empty);
    }

    private static bool Locked(dynamic m)
    {
        try { return Convert.ToBoolean(m.GetModelIsLocked()); }
        catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException or COMException or InvalidCastException) { return false; }
    }

    /// <summary>Selects every load case and combination for the program's tables (best effort).</summary>
    private static void ShowAll(dynamic m)
    {
        try
        {
            int n = 0; string[] cases = None, combos = None;
            if (Convert.ToInt32(m.LoadCases.GetNameList(ref n, ref cases)) == 0 && cases is { Length: > 0 }) m.DatabaseTables.SetLoadCasesSelectedForDisplay(ref cases);
            n = 0;
            if (Convert.ToInt32(m.RespCombo.GetNameList(ref n, ref combos)) == 0 && combos is { Length: > 0 }) m.DatabaseTables.SetLoadCombinationsSelectedForDisplay(ref combos);
        }
        catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException or COMException or InvalidCastException or ArgumentException) { }
    }

    /// <summary>
    /// What a read session (<see cref="PackSession"/>) has read already: the table list and each table, by its key,
    /// cases and combinations. Writing a pack lists the tables once (GetAllTables checks every one of ETABS's ~1,000
    /// tables for data, seconds each time) where it listed them again for every table the program then refused, and
    /// reads a table the checks read already only once.
    /// </summary>
    internal sealed class ReadCache
    {
        public IReadOnlyList<TableName>? Tables;
        /// <summary>The cases and combinations the display selection was set for in this session.</summary>
        public string? ShownFor;
        public readonly Dictionary<string, TableData> Reads = new(StringComparer.Ordinal);
        /// <summary>The objects of the model, which a session does not change: read once for all of its packs.</summary>
        public readonly Dictionary<string, object> Kept = new(StringComparer.Ordinal);
        public int Depth = 1;
    }

    private volatile ReadCache? _session;

    /// <summary>Starts a read session (nested ones share the outer one). Every change through this link ends what it kept.</summary>
    internal IDisposable StartSession()
    {
        lock (_gate)
        {
            if (_session is { } s) s.Depth++;
            else _session = new ReadCache();
        }
        return new Ending(this);
    }

    /// <summary>
    /// What <paramref name="read"/> gives, read once in a read session (and every time outside one). A Run makes three packs
    /// of one model, and SAP2000 gives its joints, frames and areas one by one: 20 to 26 s for each pack of a real model
    /// (P01, 7,292 joints and 8,003 frames and areas, the timed run of 2026-12-24).
    /// </summary>
    internal T Keep<T>(string what, Func<T> read) where T : class
    {
        if (_session is not { } session) return read();
        lock (_gate) if (session.Kept.TryGetValue(what, out var kept)) return (T)kept;
        var got = read();
        lock (_gate) if (_session == session) session.Kept[what] = got;
        return got;
    }

    /// <summary>Forgets what the session read (the program's output options changed), keeping the session.</summary>
    internal void Forget()
    {
        if (_session is { } s) lock (_gate) { s.Tables = null; s.ShownFor = null; s.Reads.Clear(); }
    }

    private sealed class Ending(ComEtabs link) : IDisposable
    {
        private bool _done;
        public void Dispose()
        {
            if (_done) return;
            _done = true;
            lock (link._gate)
                if (link._session is { } s && --s.Depth <= 0) link._session = null;
        }
    }

    /// <summary>ETABS's list with "Story Definitions" in it: ETABS 23.2 left it out on the scratch model before the
    /// analysis (0.4.59 to 0.4.61 full tests), and ReadTable gives it from the Story API then.</summary>
    internal static IReadOnlyList<TableName> WithStories(IReadOnlyList<TableName> list, CsiProgram program) =>
        program.Key != CsiProgram.Etabs.Key || list.Count == 0 || list.Any(t => string.Equals(t.Key, StoryTable, StringComparison.OrdinalIgnoreCase))
            ? list : [.. list, new TableName(StoryTable, StoryTable, false, -1)];

    /// <summary>
    /// SAP2000's list with the design result tables of the designs that ran counted as having data. SAP2000 26.3 calls every
    /// design result table empty, also when it gives 60 rows for it (PC capture of a model with all four designs,
    /// 2026-12-24), so the Engine's Run took none of them. Only the tables of the code the model uses are taken: the code
    /// is the one whose preferences have data. The same tables named "Steel Details 1..." came back blank in that
    /// capture (all 23), so they keep SAP2000's word.
    /// </summary>
    internal static IReadOnlyList<TableName> WithDesigns(IReadOnlyList<TableName> list, IReadOnlyCollection<string> done)
    {
        if (done.Count == 0) return list;
        const string preferences = "Preferences - ";
        var inUse = new List<(string Kind, string Code)>();
        foreach (var t in list.Where(t => !t.Empty && t.Name.StartsWith(preferences, StringComparison.OrdinalIgnoreCase)))
        {
            var rest = t.Name[preferences.Length..];
            var at = rest.IndexOf(" - ", StringComparison.Ordinal);
            if (at > 0 && done.Contains(rest[..at], StringComparer.OrdinalIgnoreCase)) inUse.Add((rest[..at] + " ", rest[at..]));
        }
        bool Has(string name) => inUse.Exists(u => name.Length > u.Kind.Length && name.StartsWith(u.Kind, StringComparison.OrdinalIgnoreCase)
            && char.IsAsciiDigit(name[u.Kind.Length]) && name.EndsWith(u.Code, StringComparison.OrdinalIgnoreCase));
        return list.Select(t => t.Empty && Has(t.Name) ? t with { Empty = false } : t).ToList();
    }

    /// <summary>The designs SAP2000 says it has results of now, by the words its tables start with. Its API has no such call
    /// for the concrete shell design, so that one is counted once the model is analysed, and its tables say themselves whether they have rows.</summary>
    internal static IReadOnlyCollection<string> DesignsDone(dynamic m)
    {
        var done = new List<string>();
        void Ask(string name, Func<bool> has)
        {
            try { if (has()) done.Add(name); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* a version without the call */ }
        }
        Ask("Steel Design", () => Convert.ToBoolean(m.DesignSteel.GetResultsAvailable()));
        Ask("Concrete Design", () => Convert.ToBoolean(m.DesignConcrete.GetResultsAvailable()));
        Ask("Aluminum Design", () => Convert.ToBoolean(m.DesignAluminum.GetResultsAvailable()));
        Ask("Cold Formed Design", () => Convert.ToBoolean(m.DesignColdFormed.GetResultsAvailable()));
        Ask("Concrete Shell Design", () => Convert.ToBoolean(m.GetModelIsLocked()));
        return done;
    }

    /// <summary>
    /// The program's tables: GetAllTables, else GetAvailableTables (the tables with data). SAFE 23.1 refused
    /// GetAllTables on a new model not saved yet (tester's PC, 0.4.56, 2026-11-26) and listed all 286 once saved;
    /// the second call is the way round it, and both answers are named when neither works.
    /// </summary>
    internal static IReadOnlyList<TableName> ListTables(dynamic tables, string program)
    {
        int n = 0; string[] keys = None, names = None; int[] import = []; bool[] empty = [];
        int all = Convert.ToInt32(tables.GetAllTables(ref n, ref keys, ref names, ref import, ref empty));
        if (all != 0)
        {
            n = 0; keys = None; names = None; import = []; empty = [];
            int available;
            try { available = Convert.ToInt32(tables.GetAvailableTables(ref n, ref keys, ref names, ref import)); }
            catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException) { available = -1; }
            if (available != 0) throw new EtabsException($"{program} refused to list the tables (GetAllTables answered {all}, GetAvailableTables {available}). A new model not saved yet lists none (SAFE 22.7 and 23.1 did, and listed all once saved): save the model and run it again.");
        }
        keys ??= None; names ??= None; empty ??= []; import ??= [];
        // The arrays are what the program filled; a count below them is not trusted (ETABS 23 listed no table from
        // "Story Definitions" on in the 0.4.59 full test, although it reads it).
        n = keys.Length == names.Length ? keys.Length : Math.Min(n, Math.Min(keys.Length, names.Length));
        var list = Enumerable.Range(0, n).Select(i => new TableName(keys[i], names[i], i < empty.Length && empty[i], i < import.Length ? import[i] : -1)).ToList();
        // SAP2000 24 called every table but the design preferences empty after rows went in through its tables, the load cases and patterns
        // of the model it had just analysed among them, and the run brought no result back (Ehab's field test, issue #802, 2026-12-21: four
        // Verification models). No analysed model is without a load case and a pattern: then the word "empty" is not taken for any table but
        // a design one's (one for each code there is), and each table asked for says itself whether it has rows.
        static bool Is(TableName t, string name) => name.Equals(t.Name, StringComparison.OrdinalIgnoreCase) || name.Equals(t.Key, StringComparison.OrdinalIgnoreCase);
        if (list.Exists(t => t.Empty && Is(t, "Load Case Definitions")) && list.Exists(t => t.Empty && Is(t, "Load Pattern Definitions")))
            list = list.Select(t => t.Empty && !DesignOnly(t.Name) ? t with { Empty = false } : t).ToList();
        // ETABS 23's GetAllTables left out every "Story ..." table (Story Definitions, Story Drifts) that it reads and
        // GetAvailableTables lists (0.4.59 and 0.4.60 full tests): the tables with data are added from there.
        if (all == 0)
            try
            {
                int an = 0; string[] ak = None, aname = None; int[] ai = [];
                if (Convert.ToInt32(tables.GetAvailableTables(ref an, ref ak, ref aname, ref ai)) == 0 && ak is not null && aname is not null)
                {
                    var have = list.Select(t => t.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    for (var i = 0; i < Math.Min(ak.Length, aname.Length); i++)
                        if (have.Add(ak[i])) list.Add(new TableName(ak[i], aname[i], false, ai is not null && i < ai.Length ? ai[i] : -1));
                }
            }
            catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException or COMException or InvalidCastException) { /* GetAllTables' list stands */ }
        return list;
    }

    private static bool DesignOnly(string name) => name.StartsWith("Preferences", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Overwrites", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Design", StringComparison.OrdinalIgnoreCase);

    /// <summary>ETABS's story table, by its key.</summary>
    internal const string StoryTable = "Story Definitions";

    /// <summary>ETABS's "Story Definitions" table (ETABS 23.2's fields), made from Story.GetStories_2: top story first, the base left out.</summary>
    internal static TableData StoryDefinitions(dynamic m)
    {
        double baseElevation = 0; int n = 0;
        string[] names = None, similar = None; double[] elevations = NoNumbers, heights = NoNumbers, spliceHeight = NoNumbers;
        bool[] master = [], splice = []; int[] color = [];
        if (Convert.ToInt32(m.Story.GetStories_2(ref baseElevation, ref n, ref names, ref elevations, ref heights, ref master, ref similar, ref splice, ref spliceHeight, ref color)) != 0)
            throw new EtabsException("ETABS refused to read the table 'Story Definitions' and to list the stories."); // ETABS itself
        names ??= None; n = Math.Min(n, names.Length);
        static string At<T>(T[]? list, int i, Func<T, string> text) => list is not null && i < list.Length ? text(list[i]) : "";
        var rows = new List<(double Z, string[] Row)>();
        for (var i = 0; i < n; i++)
        {
            var guid = "";
            try { string g = ""; if (Convert.ToInt32(m.Story.GetGUID(names[i], ref g)) == 0) guid = g ?? ""; }
            catch (Exception ex) when (ex is not COMException) { }
            var z = elevations is not null && i < elevations.Length ? elevations[i] : i;
            rows.Add((z, new[]
            {
                "T1", names[i], At(heights, i, N), At(master, i, b => b ? "Yes" : "No"), At(similar, i, s => s ?? ""), At(splice, i, b => b ? "Yes" : "No"),
                At(spliceHeight, i, N), At(color, i, c => c.ToString(System.Globalization.CultureInfo.InvariantCulture)), guid,
            }));
        }
        return new TableData(["Tower", "Story", "Height", "IsMaster", "SimilarTo", "IsSpliced", "SpliceHt", "Color", "GUID"],
            rows.OrderByDescending(r => r.Z).Select(r => r.Row).ToList());
        static string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string ModelFileOf(dynamic m)
    {
        try { return Convert.ToString(m.GetModelFilename(true)) ?? ""; }
        catch (Exception ex) when (ex is not COMException) { return ""; }
    }

    /// <summary>The cases, combinations, patterns and model the display selection was last set for (ReadTable).</summary>
    private string? _shown;

    public TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
    {
        if (Unfinished(key) is { Count: > 0 } off)
        {
            var all = cases is null && combos is null;
            bool Done(string combo, int deep = 0) => deep < 20 && Tools.CsiTools.Try(this, "read a combination's cases", "RespCombo.GetCaseList", Tools.CsiTools.D(("Name", combo))) is { } list
                && Tools.CsiTools.Names(list, "CName") is var parts && Tools.ApiCall.Value(list, "CNameType") is System.Text.Json.Nodes.JsonArray kinds
                && parts.Select((c, i) => i < kinds.Count && kinds[i]?.ToString() is "1" or "Combo" or "LoadCombo" ? Done(c, deep + 1) : !off.Contains(c)).All(x => x);
            cases = [.. (all ? LoadCases() : cases ?? []).Where(c => !off.Contains(c))];
            combos = [.. (all ? Combos() : combos ?? []).Where(c => Done(c))];
            if (cases.Count + combos.Count == 0) return new TableData([], []);
        }
        try
        {
            // Read before in this session, in one piece or several: a large SAP2000 model's shell design was read twice by one Run, 54 s and 58 s (S1, 2027-01-01).
            var id = ReadId(key, cases, combos);
            if (_session is { } session) lock (_gate) if (session.Reads.TryGetValue(id, out var before)) return before;
            // A results table of a large model is read in pieces from the start, so it never has to fit in one array.
            if (Paged(key, cases, combos) is { } paged)
            {
                // Kept for the next read only where it is small enough to hold, as the tables read at once are.
                if (paged.Rows.Count <= PagedKeptRows && _session is { } now) lock (_gate) if (_session == now) now.Reads[id] = paged;
                return paged;
            }
            return ReadTableKept(key, cases, combos);
        }
        catch (OutOfMemoryException) { return ReadInPages(key, cases, combos); }
    }

    /// <summary>
    /// The load cases without whole results, for the tables SAP2000 cannot give while one is asked for: it shows a message box for each ("Error in reading
    /// Group Energy results.", "Error in reading Plane results."), and the Run stood still until somebody answered them (RS27 and RS31, 0.5.4's test,
    /// 2027-01-02, fault F131). They and the combinations that hold one are not asked for; the Run names the cases that did not finish.
    /// </summary>
    private HashSet<string>? Unfinished(string key) =>
        Program.Key == CsiProgram.Sap2000.Key && (key.Contains("Energy", StringComparison.OrdinalIgnoreCase) || key.Contains("Plane", StringComparison.OrdinalIgnoreCase) || key.Contains("Asolid", StringComparison.OrdinalIgnoreCase))
            ? Tools.EtabsTools.CasesWithoutResults(this) : null;

    /// <summary>Rows above which a table is read one load case or combination at a time (the API gives a table as one array).</summary>
    public static long PageAboveCells { get; set; } = 5_000_000;

    /// <summary>Objects (points, frames, areas) from which a model counts as large, so its results tables are measured first.</summary>
    public static int LargeModelObjects { get; set; } = 5_000;

    private (string File, bool Large)? _large;
    private readonly Dictionary<string, bool> _caseTables = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the model has <see cref="LargeModelObjects"/> objects or more (once per model file).</summary>
    private bool LargeModel()
    {
        try
        {
            var file = Info().File;
            if (_large is { } known && known.File == file) return known.Large;
            var count = Convert.ToInt64(On("count the objects", m =>
            {
                long n = 0;
                foreach (var kind in new[] { "PointObj", "FrameObj", "AreaObj" })
                    try { n += Convert.ToInt64(Tools.ApiCall.Invoke((object)m, kind + ".Count")["return"]?.GetValue<int>() ?? 0); }
                    catch (Exception ex) when (ex is EtabsException or Tools.ToolInputException or MissingMethodException or InvalidOperationException) { }
                return (object)n;
            }));
            _large = (file, count >= LargeModelObjects);
            return _large.Value.Large;
        }
        catch (EtabsException) { return false; }
    }

    /// <summary>Whether a table has a row per load case or combination (a field named for the case), once per table.</summary>
    private bool CaseTable(string key)
    {
        lock (_caseTables) if (_caseTables.TryGetValue(key, out var known)) return known;
        var fields = (string[])(On("read the fields of a table", m =>
        {
            int version = 0, n = 0; string[] keys = None, names = None, about = None, units = None; bool[] importable = [];
            try { m.DatabaseTables.GetAllFieldsInTable(key, ref version, ref n, ref keys, ref names, ref about, ref units, ref importable); }
            catch (Exception ex) when (ex is not COMException and not OutOfMemoryException) { keys = None; }
            return (object)(keys ?? None);
        }) ?? None);
        var byCase = IsCaseTable(fields);
        lock (_caseTables) _caseTables[key] = byCase;
        return byCase;
    }

    /// <summary>A table's fields name the load case or combination of each row.</summary>
    internal static bool IsCaseTable(IReadOnlyList<string> fields) =>
        fields.Any(f => f is not null && f.Replace(" ", "", StringComparison.Ordinal) is var x
            && (x.Equals("OutputCase", StringComparison.OrdinalIgnoreCase) || x.Equals("LoadCase", StringComparison.OrdinalIgnoreCase)
                || x.Equals("Combo", StringComparison.OrdinalIgnoreCase) || x.Equals("LoadCombo", StringComparison.OrdinalIgnoreCase) || x.Equals("Case", StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// The pieces a table is read in when it would be too large for one array: a results table (one row per load case
    /// or combination) of a large model, read for the first case, whose rows times the number of cases and
    /// combinations pass <see cref="PageAboveCells"/>. The whole table, put together from those pieces; null when one
    /// read is fine. A tester's SAFE field test ran out of memory on one results table of a large analysed model.
    /// </summary>
    private TableData? Paged(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
    {
        // the modal tables have a row or two a mode, never too many for one read: looked at first and then read, "Modal
        // Direction Factors" was asked for twice and took 268 s for its 30 rows (timed run of 2026-12-23)
        if (key.StartsWith("Modal", StringComparison.OrdinalIgnoreCase) || !CaseTable(key) || !LargeModel()) return null;
        var parts = Parts(cases, combos);
        if (parts.Count <= 1) return null;
        var first = ReadTableNow(key, parts[0].IsCase ? [parts[0].Name] : [], parts[0].IsCase ? [] : [parts[0].Name]);
        if (!PagesNeeded(first.Rows.Count, Math.Max(first.Fields.Count, 1), parts.Count)) return null;
        return ReadParts(key, parts, first, first.Rows.Count * Math.Max(first.Fields.Count, 1) * (long)CasesAtOnce <= PageAboveCells ? CasesAtOnce : 1);
    }

    /// <summary>
    /// The load cases of a large model's table asked for in one read. One at a time, "Diaphragm Forces" took 11 s a case
    /// however few its rows, and 18 of 109 load cases were read in the time one table may take (timed run of 2026-12-23);
    /// five together are well within the 3 minutes the program is waited for even at that rate. Combinations stay one at a time.
    /// </summary>
    private const int CasesAtOnce = 5;

    /// <summary>Whether a table whose first case has <paramref name="rows"/> rows is to be read a case at a time.</summary>
    internal static bool PagesNeeded(long rows, int fields, int parts) => rows * fields * parts > PageAboveCells;

    private List<(string Name, bool IsCase)> Parts(IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
    {
        var allCases = cases is { Count: > 0 } ? cases : cases is null && combos is null ? LoadCases() : [];
        var allCombos = combos is { Count: > 0 } ? combos : cases is null && combos is null ? Combos() : [];
        return allCases.Select(c => (c, true)).Concat(allCombos.Select(c => (c, false))).ToList();
    }

    /// <summary>
    /// How long one table read a load case at a time may go on. Past it the table keeps the load cases and combinations
    /// read so far, the rest are left out, and <see cref="TakeCuts"/> names them for the pack's notes. Ahmed's real model
    /// (129,816 joints, 111 load cases): "Diaphragm Forces" read a case at a time for 35 minutes and then came back
    /// empty, and every table after it failed (0.4.89); on 0.4.92 it was still reading after 19 minutes (Ahmed 2026-11-29,
    /// "we are repeating the same thing exactly").
    /// </summary>
    public static TimeSpan PagedTableBudget { get; set; } = TimeSpan.FromMinutes(3);

    private static readonly System.Collections.Concurrent.ConcurrentQueue<string> _cuts = new();

    /// <summary>The tables cut short by <see cref="PagedTableBudget"/> since the last call, each said in a sentence.</summary>
    public static List<string> TakeCuts()
    {
        var said = new List<string>();
        while (_cuts.TryDequeue(out var one)) said.Add(one);
        return said;
    }

    private const string NoReinforcement = "Reinforcement is not found";

    /// <summary>
    /// Whether every row of a concrete shell design says that the joint was not designed because its section has no rebar. That
    /// comes from the section, not from the load: a large SAP2000 model said it in all 216,504 rows of the 8 combinations read,
    /// each without any reinforcement, and took 3 minutes for 9 of its 225 (2026-12-31).
    /// </summary>
    internal static bool NothingDesigned(TableData page)
    {
        var at = page.Fields.ToList().FindIndex(f => Tools.ResultTools.Norm(f) == "errmsg");
        return at >= 0 && page.Rows.Count > 0 && page.Rows.All(r => at < r.Length && r[at].StartsWith(NoReinforcement, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether the pieces left of a table are read within <see cref="PagedTableBudget"/>, at the pace of those read.</summary>
    internal static bool InTime(TimeSpan taken, int read, int left) => taken + taken / Math.Max(read, 1) * left <= PagedTableBudget;

    private TableData ReadParts(string key, List<(string Name, bool IsCase)> parts, TableData? first = null, int atOnce = 1)
    {
        var all = new TablePieces();
        if (first is not null) all.Add(first);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var read = first is null ? 0 : 1;
        var empty = first is { Rows.Count: > 0 } && NothingDesigned(first) ? 1 : 0;
        while (read < parts.Count)
        {
            var isCase = parts[read].IsCase;
            var some = parts.Skip(read).Take(isCase ? atOnce : 1).TakeWhile(p => p.IsCase == isCase).Select(p => p.Name).ToList();
            // The pack's whole results budget (Pack.ResultsBudget) ends a table read a case at a time too.
            if (watch.Elapsed > PagedTableBudget || Tools.Pack.PastBudget())
            {
                var left = parts.Skip(read).Select(p => p.Name).ToList();
                _cuts.Enqueue($"'{key}' was read for {read} of {parts.Count} load cases and combinations in {watch.Elapsed.TotalMinutes:0.0} minutes, the most one table may take; " +
                              $"left out: {string.Join(", ", left.Take(12))}{(left.Count > 12 ? $" and {left.Count - 12} more" : "")}. Open it in {Program.Name} for those.");
                break;
            }
            TableData page;
            try { page = ReadTableNow(key, isCase ? some : [], isCase ? [] : some); }
            catch (EtabsException ex) when (all.Rows > 0)
            {
                // The rows read so far are kept: one case that fails never empties the whole table.
                _cuts.Enqueue($"'{key}' stopped at {some[0]} ({read} of {parts.Count} load cases and combinations read): {ex.Message}");
                break;
            }
            all.Add(page);
            read += some.Count;
            // Only when the rest would not be read in time. The rows also hold the forces of each combination: of SAP2000's 7 combinations
            // in model P01 only 2 came back, and the Run did not say so (since 0.5.0, found 2027-01-01).
            if (page.Rows.Count > 0 && NothingDesigned(page) && ++empty > 1 && read < parts.Count && !InTime(watch.Elapsed, read - 1, parts.Count - read))
            {
                var left = parts.Skip(read).Select(p => p.Name).ToList();
                _cuts.Enqueue($"'{key}': {Program.Name} designed no shell joint, because it found no reinforcement (\"{NoReinforcement}\"), so there is no design result in it for any load case or combination. " +
                              $"It was read for {read} of {parts.Count}, which all say so, as the others would take longer than one table may; left out: {string.Join(", ", left.Take(12))}{(left.Count > 12 ? $" and {left.Count - 12} more" : "")}. Give the shells' sections their rebar in the model, then run again.");
                break;
            }
        }
        LastRead = $"{Program.Name}'s '{key}' in {read} of {parts.Count} pieces (load cases and combinations), {all.Rows:N0} rows";
        return all.Whole();
    }

    /// <summary>
    /// A table too large to come over in one array (the API gives a whole table as one, which a large analysed model's
    /// results can make larger than memory: a tester's SAFE field test ended on OutOfMemoryException) is read one load
    /// case or combination at a time, as the pack reads its results, and the rows are put together.
    /// </summary>
    private TableData ReadInPages(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
    {
        OutOfMemory.Free();
        var parts = Parts(cases, combos);
        if (parts.Count <= 1)
            throw new EtabsException($"{Program.Name}'s table '{key}' is too large to read in this CSI ProMax window's memory, even for one load case ({LastRead}).");
        return ReadParts(key, parts);
    }

    private const int PagedKeptRows = 500_000;

    private static string ReadId(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos) =>
        key + "\u0002" + string.Join("\u0001", cases ?? []) + "\u0002" + string.Join("\u0001", combos ?? []);

    private TableData ReadTableKept(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
    {
        if (_session is not { } session) return ReadTableNow(key, cases, combos);
        var id = ReadId(key, cases, combos);
        lock (_gate) if (session.Reads.TryGetValue(id, out var kept)) return kept;
        var data = ReadTableNow(key, cases, combos);
        lock (_gate) if (_session == session) session.Reads[id] = data;
        return data;
    }

    /// <summary>Sets a display selection; an empty one the program will not take is left as it is (best effort).</summary>
    private static void Unselectable(Func<object> set, int count)
    {
        if (count > 0) { set(); return; }
        try { set(); }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
    }

    /// <summary>The group the frames of <see cref="ReadTableOf"/> are in while their rows are read: a name no model has of its own.</summary>
    private const string CheckGroup = "CSI ProMax check";

    /// <summary>
    /// The rows of some frames of a large SAP2000 model: it took 16 s to list the stresses of all 2,837 of S1 for one load case, where a fair
    /// part of them is enough to check by (2027-01-02). In the Engine's own run copy only, which stays locked; the group is taken away after it.
    /// </summary>
    public TableData? ReadTableOf(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos, IReadOnlyCollection<string> frames)
    {
        if (Program.Key != CsiProgram.Sap2000.Key || frames.Count == 0) return null;
        var made = false;
        try
        {
            var all = Convert.ToBoolean(On("put some frames in a group", m =>
            {
                int n = 0; string[] names = [];
                if (Convert.ToInt32(m.GroupDef.GetNameList(ref n, ref names)) != 0 || names?.Contains(CheckGroup, StringComparer.OrdinalIgnoreCase) == true) return false;
                made = Convert.ToInt32(m.GroupDef.SetGroup(CheckGroup)) == 0;
                if (!made) return false;
                foreach (var f in frames) if (Convert.ToInt32(m.FrameObj.SetGroupAssign(f, CheckGroup, false, 0)) != 0) return false;
                return true;
            }));
            return all ? ReadTableNow(key, cases, combos, CheckGroup) : null;
        }
        catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException or ArgumentException or InvalidCastException) { return null; }
        finally { if (made) On("take the group away", m => m.GroupDef.Delete(CheckGroup)); }
    }

    private TableData ReadTableNow(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos, string group = "")
    {
        try
        {
            var read = ReadTableOnce(key, cases, combos, group);
            // The same table that did not fail leaves SAP2000 with its own choice of load cases too (RM: the next one had no combination, 2027-01-02).
            if (key.Contains("Energy", StringComparison.OrdinalIgnoreCase)) { _shown = null; if (_session is { } after) after.ShownFor = null; }
            return read;
        }
        catch
        {
            // A table that failed may have left the program with another selection: SAP2000 26 did not come back from "Element Nonlinear Energy By
            // Group" and then gave every table for the nonlinear and history cases only, its linear cases and modes missing with nothing said
            // (0.5.3's test, RS27 and RS31, 2027-01-02, fault F69). The next table sets it again.
            _shown = null;
            if (_session is { } session) session.ShownFor = null;
            throw;
        }
    }

    /// <summary>
    /// The units a soil pressure is read in while the program shows N, mm (or kN, mm, lb, in, kip, in): the same with the longer length, and what a
    /// pressure is multiplied by after it. ETABS rounds a pressure to four decimals, so in N/mm2 4.208 kN/m2 was 0.0042, and a combination
    /// up to 1% off (0.5.3's test, 2027-01-02, fault F68). CSI's eUnits: 9 to 10, 5 to 6, 1 to 2, 3 to 4.
    /// </summary>
    internal static (int Units, double Pressure)? FinerPressure(int present) => present switch
    {
        9 => (10, 1e-6), 5 => (6, 1e-6), 1 => (2, 1.0 / 144), 3 => (4, 1.0 / 144), _ => null,
    };

    private TableData ReadTableOnce(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos, string group) => On("read a table", m =>
    {
        // The display selection is set only when it changes: set before every one of a pack's 230 tables, ETABS 23 took
        // 2.3 s a table and up to 11 minutes for one (0.4.60 full test, pack trace), and the ETABS part ran out of time.
        // In a read session the model does not change: once the selection is set for these cases and combinations, the
        // patterns and the model file are not asked for again before every table (GetModelFilename was never timed, and
        // 0.4.61's packs still had a 2.4 s floor a table where ETABS itself gives a small table in 0.2-0.5 s, 2026-11-27).
        var asked = string.Join("\u0001", cases ?? []) + "\u0002" + string.Join("\u0001", combos ?? []);
        if (_session is { } inSession && inSession.ShownFor == asked && _shown is not null) goto read;
        int patternCount = 0; string[] patterns = None;
        try { if (Convert.ToInt32(m.LoadPatterns.GetNameList(ref patternCount, ref patterns)) != 0) patterns = None; }
        catch (Exception ex) when (ex is not COMException) { patterns = None; }
        var shown = string.Join("\u0001", cases ?? []) + "\u0002" + string.Join("\u0001", combos ?? []) + "\u0002" + string.Join("\u0001", patterns ?? None) + "\u0002" + ModelFileOf(m);
        if (!string.Equals(shown, _shown, StringComparison.Ordinal))
        {
            // Cases or combinations asked: those, and none of the other kind (a table read a case at a time must not bring
            // every combination the last read selected with each case). Neither asked: the program's own selection.
            var some = cases is { Count: > 0 } || combos is { Count: > 0 };
            if (some) { string[] list = (cases ?? []).ToArray(); Unselectable(() => m.DatabaseTables.SetLoadCasesSelectedForDisplay(ref list), list.Length); }
            if (some) { string[] list = (combos ?? []).ToArray(); Unselectable(() => m.DatabaseTables.SetLoadCombinationsSelectedForDisplay(ref list), list.Length); }
            // Load assignment and pattern tables list only the patterns selected for display: SAP2000 26 gave a pack none of
            // its frame, area or joint loads (0.4.51 field test, Display > Load Assigns greyed out). Every pattern, then.
            EditableTables.ShowEveryPattern(m);
            _shown = shown;
        }
        if (_session is { } setIn) setIn.ShownFor = asked;
        read:
        // Section cut forces are given only for the cuts selected for display; none is selected at first (ETABS 23
        // answered no rows for a cut that was defined and analysed), so every cut is selected. Best effort.
        if (key.Contains("Section Cut Forces", StringComparison.OrdinalIgnoreCase))
            try
            {
                int cutCount = 0; string[] cuts = None;
                if (Convert.ToInt32(m.SectCut.GetNameList(ref cutCount, ref cuts)) == 0 && cuts is { Length: > 0 }) m.DatabaseTables.SetSectionCutsSelectedForDisplay(ref cuts);
            }
            catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException or System.Runtime.InteropServices.COMException or InvalidCastException or ArgumentException) { }
        string[] ask = None, fields = None, data = None; int version = 0, records = 0;
        LastRead = $"{Program.Name}'s '{key}' (being read)";
        int ret = Convert.ToInt32(m.DatabaseTables.GetTableForDisplayArray(key, ref ask, group, ref version, ref fields, ref records, ref data));
        // The answer is named when it is not 0: a table the program lists and then refuses is given as an empty one below,
        // and the field test says so when its field names came back blank (Ehab's SAP2000 24, issue #802, 2026-12-15).
        LastRead = $"{Program.Name}'s '{key}', {records:N0} rows of {fields?.Length ?? 0} fields" + (ret != 0 ? $" (GetTableForDisplayArray answered {ret})" : "");
        fields ??= None; data ??= None;
        // ETABS 23 can give an empty table's field list with empty entries: a null field name broke a check (0.4.57).
        fields = fields.Select(f => f ?? "").ToArray();
        if (EditableTables.PatternsNotShown is { Length: > 0 } notShown) LastRead += "; " + notShown;
        if (ret == 0 && fields.Length > 0 && fields.All(string.IsNullOrWhiteSpace))
        {
            // Every field key blank: the rows are not this table's. SAP2000 24 answered 0 for tables with no rows to show
            // and gave 13 blank keys with one row of Program Control's values (SAP2000, 24.0.0, Ultimate, the licence...):
            // 22 form checks of Ehab's field test (issue #802, 2026-12-15) took that row as the table's and failed on it.
            // The table is given empty, with the program's own field keys for it, and the read says what came back.
            LastRead += $"; its {fields.Length} field keys came back blank with {records:N0} rows, which are not this table's (read as an empty table)";
            return new TableData((string[])OwnFields(m, key), new List<string[]>());
        }
        if (ret != 0 && Program.Key == CsiProgram.Etabs.Key && string.Equals(key, StoryTable, StringComparison.OrdinalIgnoreCase))
            // ETABS 23.2 refused "Story Definitions" and left it out of its table list on the scratch model before the
            // analysis (0.4.59 to 0.4.61 full tests), while it read it after: the same table from the Story API.
            return StoryDefinitions(m);
        if (ret != 0)
        {
            // ETABS 23 lists tables it then refuses to read because there is nothing in them: Story Stiffness with no
            // seismic case, Steel Column Envelope with no steel columns, even with their "empty" flag off (0.4.11
            // field test). A table the program lists is then an empty table, not an error; a name it does not list
            // is still refused.
            if (Tables().Any(t => t.Key == key || t.Name == key)) return new TableData(fields, []);
            throw new EtabsException($"{Program.Name} refused to read the table '{key}' (check its name with the table list).");
        }
        var width = fields.Length;
        records = width > 0 ? Math.Min(records, data.Length / width) : 0;
        if ((long)records * width >= TableRows.Least)
        {
            var large = new TableRows(width);
            for (var r = 0; r < records; r++) { large.Add(data, r * width); Array.Clear(data, r * width, width); } // the program's own texts go as they are copied
            return new TableData(fields, large.Done());
        }
        var rows = new List<string[]>(records);
        // A value repeated down a column (the case, its type, the story, the step) is kept once: results tables repeat
        // them in every row, and they were most of a large table's memory.
        var same = new Repeats(width);
        for (var r = 0; r < records && width > 0; r++)
        {
            var row = new string[width];
            for (var c = 0; c < width; c++) row[c] = same.Kept(c, data[r * width + c] ?? "");
            data[r * width] = null!; // let go of the array's first cell of the row as it is copied (the rest goes with the array)
            rows.Add(row);
        }
        if (CsiProMax.Assistant.Tools.ResultTools.Norm(key).Contains("soilpressure", StringComparison.Ordinal)) FinerPressures(m, key, group, fields, rows);
        return new TableData(fields, rows);
    });

    /// <summary>
    /// Puts the finer pressures in the rows read: the same table read again in the longer unit, used only where every value is the one given within its
    /// rounding, so a program whose tables do not follow its present units keeps its own. The units are put back whatever happens.
    /// </summary>
    private static void FinerPressures(dynamic m, string key, string group, string[] fields, List<string[]> rows)
    {
        var at = Array.FindIndex(fields, f => f is "SoilPressure" or "Pressure");
        object? before = at < 0 || rows.Count is 0 or > 100_000 ? null : EditableTables.PresentUnits(m);
        if (before is null || FinerPressure(Convert.ToInt32(before)) is not { } finer) return;
        // The number as the program's own kind of it, where its API has one.
        dynamic longer = before.GetType().IsEnum ? Enum.ToObject(before.GetType(), finer.Units) : finer.Units, kept = before;
        try
        {
            if (Convert.ToInt32(m.SetPresentUnits(longer)) != 0) return;
            string[] ask = None, again = None, data = None; int version = 0, records = 0;
            if (Convert.ToInt32(m.DatabaseTables.GetTableForDisplayArray(key, ref ask, group, ref version, ref again, ref records, ref data)) != 0) return;
            if (records != rows.Count || again is null || data is null || !again.SequenceEqual(fields) || data.Length < records * fields.Length) return;
            var values = new string[records];
            for (var r = 0; r < records; r++)
            {
                if (string.IsNullOrWhiteSpace(rows[r][at])) { values[r] = rows[r][at]; continue; }
                if (!double.TryParse(data[r * fields.Length + at], NumberStyles.Float, CultureInfo.InvariantCulture, out var fine)
                    || !double.TryParse(rows[r][at], NumberStyles.Float, CultureInfo.InvariantCulture, out var given)) return;
                fine *= finer.Pressure;
                var point = rows[r][at].IndexOf('.');
                var rounding = rows[r][at].Contains('E', StringComparison.OrdinalIgnoreCase) ? Math.Abs(given) * 0.01 : Math.Pow(10, point < 0 ? 0 : -(rows[r][at].Length - point - 1));
                if (Math.Abs(fine - given) > rounding) return;
                values[r] = fine.ToString("G7", CultureInfo.InvariantCulture);
            }
            for (var r = 0; r < records; r++) rows[r][at] = values[r];
        }
        catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException or COMException or InvalidCastException or ArgumentException) { /* the rows stay as first given */ }
        finally
        {
            try { m.SetPresentUnits(kept); }
            catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException) { /* a program without the call never changed them */ }
        }
    }

    /// <summary>The program's own field keys of a table (GetAllFieldsInTable), or none when it cannot say.</summary>
    private static string[] OwnFields(dynamic m, string key)
    {
        try
        {
            int version = 0, count = 0; string[] keys = None, names = None, about = None, units = None; bool[] importable = [];
            if (Convert.ToInt32(m.DatabaseTables.GetAllFieldsInTable(key, ref version, ref count, ref keys, ref names, ref about, ref units, ref importable)) != 0) return None;
            return (keys ?? None).Where(k => !string.IsNullOrWhiteSpace(k)).ToArray();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return None; }
    }

    public void RunAnalysis() => Do("run the analysis", m =>
    {
        int answer = Convert.ToInt32(m.Analyze.RunAnalysis());
        if (answer != 0) throw new EtabsException($"{Program.Name} answered {answer} to running the analysis (0 is a run that went well; a model never saved is refused).") { AnalysisAnswer = answer };
    });
    public void Save() => Do("save the model", m => { Ok(m.File.Save(""), "save the model"); });
    /// <summary>How long a tool waits for the program to redraw. The redraw only shows the change; the change is made already.</summary>
    public TimeSpan RefreshLimit { get; set; } = TimeSpan.FromSeconds(10);
    private int _refreshing;
    private volatile bool _refreshOff;

    /// <summary>
    /// Asks the program to redraw, best effort: it never fails a tool and never marks the link stuck. ETABS 23 did not
    /// come back from RefreshView after a selection (0.4.9 field test on Ahmed's PC), and the 3-minute wait then failed
    /// every later call. Now a tool waits for the redraw at most <see cref="RefreshLimit"/>; one redraw is out at a time,
    /// and after one that did not come back in time no more are asked for on this link.
    /// </summary>
    public void Refresh()
    {
        if (_refreshOff || _stuck.Length > 0 || _work.IsAddingCompleted) return;
        if (Thread.CurrentThread == _thread) { Redraw(); return; }
        if (Interlocked.Exchange(ref _refreshing, 1) == 1) return;
        using var done = new ManualResetEventSlim();
        try { _work.Add(() => { try { Redraw(); } finally { Interlocked.Exchange(ref _refreshing, 0); try { done.Set(); } catch (ObjectDisposedException) { } } }); }
        catch (InvalidOperationException) { Interlocked.Exchange(ref _refreshing, 0); return; }
        if (!done.Wait(RefreshLimit)) _refreshOff = true;
    }

    private void Redraw()
    {
        try { Model().View.RefreshView(0, false); }
        catch (COMException) { _model = null; }
        catch (Exception) { } // a redraw that fails changes nothing in the model
    }
}

/// <summary>One copy of each value repeated down a column, up to a few thousand distinct values a column.</summary>
internal sealed class Repeats(int columns)
{
    private const int MostDistinct = 4096;
    private readonly Dictionary<string, string>?[] _seen = new Dictionary<string, string>?[columns];
    private readonly bool[] _off = new bool[columns];

    public string Kept(int column, string value)
    {
        if (_off[column] || value.Length > 64) return value;
        var seen = _seen[column] ??= new Dictionary<string, string>(StringComparer.Ordinal);
        if (seen.TryGetValue(value, out var kept)) return kept;
        if (seen.Count >= MostDistinct) { _off[column] = true; _seen[column] = null; return value; }
        seen[value] = value;
        return value;
    }
}
