using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using CsiProMax.Model;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Checks.Stability;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// CSI ProMax Engine's Analyze > Run (Ahmed 2026-11-26): the model is written for its program, the program is started
/// in a window of its own (never the one the engineer has open), hidden, given the model, analysed and designed as the
/// Run form asks; every result and design table comes back as a review pack beside the model. The program's own notices
/// (analysis complete, the maintenance reminder, "really close?") are answered as the field test answers them; a
/// licence message is never answered, and the run says plainly that it is waiting on one.
///
/// Each job closes the program as soon as it is done (Ahmed 2026-11-26 18:59): the licence is used only while it
/// runs. The Run form asks for the analysis, the design of the kinds ticked, or both. The analysed model the program
/// saved is kept in the run folder: a design asked on a model that has not changed since is run on that saved model,
/// opened as it is with its results, so the analysis is not run again; a changed model is analysed first.
/// </summary>
public static class EngineRun
{
    /// <summary>The design kinds each program can run from the Run form, in its own words.</summary>
    public static readonly IReadOnlyDictionary<string, (string Kind, string Name)[]> Kinds = new Dictionary<string, (string Kind, string Name)[]>
    {
        ["etabs"] = [("steel", "Steel frames"), ("concrete", "Concrete frames"), ("composite", "Composite beams"), ("composite_column", "Composite columns"), ("joist", "Steel joists"), ("shear_wall", "Shear walls (piers and spandrels)"), ("slab", "Concrete slabs"), ("shell", "Concrete shells"), ("connection", "Steel connections")],
        ["sap2000"] = [("steel", "Steel frames"), ("concrete", "Concrete frames"), ("aluminum", "Aluminum frames"), ("cold_formed", "Cold formed steel frames")],
        ["safe"] = [("slab", "Slabs, beams, strips and punching")],
    };

    private static readonly object Gate = new();
    private static readonly List<string> Lines = [];
    /// <summary>The results this run could not bring back or prove, in words: the Run Report names them, and never says "no warnings" then.</summary>
    private static readonly List<string> _short = [];
    private static string _phase = "", _program = "", _error = "", _packFile = "", _packOf = "";
    private static bool _running, _done;

    /// <summary>
    /// True while an Analyze > Run is going: the updater waits for it before this window switches to a newer version,
    /// so an update never cuts a run short (Ahmed 2026-11-28, update button in the Engine during his real-model run).
    /// </summary>
    public static bool IsRunning { get { lock (Gate) return _running || _waiting is not null; } }

    // ---- One Run at a time for each program, over all Engine windows (RunTurns, Ahmed 2027-01-02) ----
    /// <summary>The Run of this window that waits for its turn: how it was asked, and the model it is of.</summary>
    private sealed record Waiting(OfflineEtabs Model, int Opens, CsiProgram Program, Func<JsonObject> Go) { public Timer? Look { get; set; } public bool Starting { get; set; } }
    private static Waiting? _waiting;
    /// <summary>This window's place in the line, from the moment Run is pressed until the program has closed.</summary>
    private static RunTurns? _turn;
    /// <summary>Runs something on the window's thread, where the model is read (App sets it; without a window it runs at once).</summary>
    internal static Action<Action> OnWindow { get; set; } = work => work();
    private static int _startRevision;
    /// <summary>The stamp of the model as the run started (ModelFile.Stamp), kept in its pack: the model opened again as it was shows the results again.</summary>
    private static string? _startStamp;
    private static JsonObject? _pack;
    /// <summary>A large model's first results (Pack.Build quick), handed to the page while the rest are read.</summary>
    private static JsonObject? _first;
    /// <summary>Where the results shown before the program answers are (<see cref="EarlyResults"/>), with the stamp of their model; null once the Run's own are shown.</summary>
    private static (string Folder, string Stamp)? _early;
    /// <summary>The tables made from the result files, carried from one shown pack to the next until the program's own come (<see cref="MadeTables"/>).</summary>
    private static MadeTables _made = new();
    /// <summary>Made tables the pack already on the model lacks: the page puts them with it.</summary>
    private static JsonObject? _more;
    // What the last run's results lost against the program (only when CheckLoss); null when not checked.
    private static List<string>? _lost;

    /// <summary>The field test sets this: after each run, what the results lost is checked against the program before it closes.</summary>
    public static bool CheckLoss { get; set; }

    /// <summary>
    /// A large model's joint and member result tables are read when they are shown (Pack.Later), not with the run, so the
    /// program is closed soon after its analysis (Ahmed 2026-11-28 23:36: "we need to fix the pulling of results this is
    /// extremely important to allow us releasing the license").
    /// Off (Ahmed 2026-11-29: "we need to export all the results not borrow license for each result"): every result is
    /// read with the run, kept with the model, and the program is not opened again to read more.
    /// </summary>
    public static bool LaterOnLarge { get; set; }

    /// <summary>The field test's measuring while the program still holds the run's results (after the results step); its answer is in Status's "probe".</summary>
    public static Func<ICsiLink, JsonObject>? WhileOpen { get; set; }
    private static JsonObject? _probe;
    private static OfflineEtabs? _model;

    // The last analysis: the model it was of, its revision, and the program's own file holding its results.
    private static OfflineEtabs? _analysedModel;
    private static int _analysedRevision = -1;
    private static string _analysedFile = "", _analysedProgram = "", _analysedOf = "";
    private static int _analysedOpens = -1;

    // What the run tells the engineer once, without stopping (a model run in an older version than its own).
    private static JsonObject? _notice;
    private static int _starts;
    /// <summary>Whether the last job's program was seen to end (its process gone), so its licence is free.</summary>
    private static bool _closed, _keptOpen;
    /// <summary>The program left open after the last run (Settings &gt; Runs, keep it open), closed before the next one.</summary>
    private static IScratchWindow? _kept;
    private static string _keptName = "";

    // The Run Monitor of the job going on (or the last one), its program window, and whether Cancel was pressed.
    private static RunMonitor? _mon;
    private static IScratchWindow? _window;
    private static bool _cancel;

    /// <summary>Settings &gt; Runs: whether a Run leaves the program open with the analysed model (Ahmed 2026-11-27, for now).</summary>
    /// <summary>
    /// Whether a run takes the joint results from the program's own result files (.Y) after checking one load case
    /// against the API: Settings &gt; Runs, on by default (Ahmed 2026-12-06: the program's path is the default and fast).
    /// </summary>
    public static Func<bool> YFromFiles { get; set; } = () => { try { return CsiProMax.Settings.AgentSettings.Load().ResultsFromProgramFiles; } catch (Exception ex) when (ex is not OutOfMemoryException) { return true; } };

    public static Func<bool> KeepOpenSetting { get; set; } = () => { try { return CsiProMax.Settings.AgentSettings.Load().KeepProgramOpenAfterRun; } catch (Exception ex) when (ex is not OutOfMemoryException) { return false; } };

    // The pack written by the last run: of which model, at which revision (removed when the model moves on).
    private static OfflineEtabs? _packModel;
    // Which opening of the window's model the results held are of (OfflineEtabs.Opens), a number that goes up whenever other results are held or these are let go,
    // and the opening the last ones were let go for. A file opened meanwhile never loses its results to a look at the one before (the PC's test, 2027-01-02).
    private static int _packOpens, _packTurn, _letGo = -1;
    private static int _startOpens;
    private static string _startFile = "";
    private static (string Pack, string Page) _startPack;
    private static int _packRevision = -1;
    private static string _packPage = "";
    /// <summary>The stamp of the model the pack is the results of: a save (which counts as a change of revision) leaves them.</summary>
    private static string? _packStamp;
    /// <summary>The model as it ran, and the one the results that are shown are of (the undo steps' kept copy, which stays as it was).</summary>
    private static StructuralModel? _startInput, _packInput;

    private static readonly BlockingCollection<Action> Queue = new();
    private static readonly Thread Worker = MakeWorker();

    private static Thread MakeWorker()
    {
        var t = new Thread(() => { foreach (var job in Queue.GetConsumingEnumerable()) { try { job(); } catch (OutOfMemoryException) { CsiProMax.Assistant.OutOfMemory.Free(); } catch (Exception) { } } }) { IsBackground = true, Name = "CSI ProMax Engine run" };
        try { t.SetApartmentState(ApartmentState.STA); } catch (PlatformNotSupportedException) { }
        t.Start();
        return t;
    }

    private static void Post(Action job) { _ = Worker; Queue.Add(job); }

    /// <summary>A run of the analysis (when <paramref name="design"/>, the design of every kind the program has too).</summary>
    public static JsonObject Start(OfflineEtabs model, bool design, Func<CsiProgram, string>? apiFile = null)
    {
        var program = ProgramOf(model);
        return Start(model, analyse: true, design ? Kinds[program.Key].Select(k => k.Kind).ToList() : [], apiFile);
    }

    /// <summary>
    /// Starts a run on the Modeler's model. Called on the window's thread (it reads the model); the run goes on in the
    /// background. <paramref name="analyse"/>: run the analysis (skipped when the program holds this model unchanged
    /// and analysed). <paramref name="kinds"/>: the designs to run after it. <paramref name="stopOnErrors"/>: the Run
    /// form's "stop before the run when the check finds errors": the instability check runs first either way, and with
    /// this a model it finds errors in is not given to the program at all (no licence used); the Run Report lists them,
    /// and Run anyway runs it.
    /// </summary>
    /// <paramref name="install"/>: the folder of the program version to run in (the Run form's choice when more than one
    /// version is installed, Ahmed 2026-12-04); null takes the last one picked, else the newest.
    public static JsonObject Start(OfflineEtabs model, bool analyse, IReadOnlyList<string> kinds, Func<CsiProgram, string>? apiFile = null, IReadOnlyList<string>? selected = null, bool? keepOpen = null, bool stopOnErrors = false, string? install = null)
    {
        var program = ProgramOf(model);
        var unknown = kinds.Where(k => !Kinds[program.Key].Any(x => x.Kind == k)).ToList();
        if (unknown.Count > 0) return new JsonObject { ["ok"] = false, ["error"] = $"{program.Name} has no {string.Join(", ", unknown)} design." };
        if (!analyse && kinds.Count == 0) return new JsonObject { ["ok"] = false, ["error"] = "Nothing was asked: tick the analysis or a design." };
        if (!InstalledHere(program, apiFile)) return NotInstalled(program);
        lock (Gate)
        {
            if (_running) return new JsonObject { ["ok"] = false, ["error"] = $"A run in {_program} is still going ({_phase})." };
            if (_waiting is not null) return new JsonObject { ["ok"] = false, ["error"] = $"A Run of this model is waiting for its turn already ({_phase})." };
            _turn?.Dispose();
            _turn = RunTurns.Take(program.Key, model.FilePath);
            var before = _turn.Before();
            if (before.Count > 0)
            {
                Cleared();
                _mon = new RunMonitor(program) { SourceFile = model.FilePath };
                _program = program.Name; _model = null; // what is shown now stays of the model as it is, until the Run really starts
                var wait = new Waiting(model, model.Opens, program, () => StartNow(model, program, analyse, kinds, apiFile, selected, keepOpen, stopOnErrors, install));
                _waiting = wait;
                SayWaiting(program, before);
                wait.Look = new Timer(_ => LookForTurn(wait), null, 1000, 1000);
                return new JsonObject { ["ok"] = true, ["program"] = program.Name, ["file"] = "", ["waiting"] = _phase, ["analyses"] = analyse, ["keep_open"] = keepOpen ?? KeepOpenSetting() };
            }
        }
        var started = StartNow(model, program, analyse, kinds, apiFile, selected, keepOpen, stopOnErrors, install);
        if (started["ok"]?.GetValue<bool>() != true) GiveTurn();
        return started;
    }

    private static bool InstalledHere(CsiProgram program, Func<CsiProgram, string>? apiFile) =>
        apiFile is null && InstallsOf(program).Count > 0 || File.Exists((apiFile ?? (p => EtabsApi.FindApiFile(p)))(program));

    private static JsonObject NotInstalled(CsiProgram program) => new() { ["ok"] = false, ["error"] = $"{program.Name} is not installed on this PC, so the model cannot be run here. Save it (File > Save) and open the {(program.Key == "etabs" ? ".e2k" : program.Key == "sap2000" ? ".s2k" : ".f2k")} on a PC with {program.Name}, or run it there and open its review pack with File > Import > Results." };

    /// <summary>The next Run in the line may start, in this window or another.</summary>
    private static void GiveTurn() { lock (Gate) { _turn?.Dispose(); _turn = null; } }

    private static void Cleared()
    {
        Lines.Clear(); _short.Clear(); _notice = null; _error = ""; _pack = null; _first = null; _more = null; _made = new(); _early = null; _lost = null; _probe = null; _done = false; _closed = false; _keptOpen = false; _cancel = false; _window = null; _seenNotices = 0;
    }

    private static void SayWaiting(CsiProgram program, IReadOnlyList<RunTurns.Ticket> before)
    {
        var said = RunTurns.Says(program.Name, before);
        if (said == _phase) return;
        _phase = said; Lines.Add(said); _mon?.Wait(said);
    }

    /// <summary>Every second while a Run waits: when nobody is before it any more, it starts, with the model as it is then.</summary>
    private static void LookForTurn(Waiting wait)
    {
        lock (Gate)
        {
            if (!ReferenceEquals(_waiting, wait) || wait.Starting || _turn is not { } turn) return;
            if (wait.Model.Opens != wait.Opens) { StopWaiting(wait, "Another file was opened in this window while the Run waited, so it was taken out of the line."); return; }
            var before = turn.Before();
            if (before.Count > 0) { SayWaiting(wait.Program, before); return; }
            wait.Starting = true;
        }
        try
        {
            OnWindow(() =>
            {
                lock (Gate)
                {
                    if (!ReferenceEquals(_waiting, wait)) return; // cancelled just now
                    if (wait.Model.Opens != wait.Opens) { StopWaiting(wait, "Another file was opened in this window while the Run waited, so it was taken out of the line."); return; }
                }
                JsonObject answer;
                try { answer = wait.Go(); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { answer = new JsonObject { ["ok"] = false, ["error"] = "The Run could not start: " + ex.Message }; }
                lock (Gate)
                {
                    if (!ReferenceEquals(_waiting, wait)) return;
                    if (answer["ok"]?.GetValue<bool>() == true) { wait.Look?.Dispose(); _waiting = null; }
                    else StopWaiting(wait, answer["error"]?.ToString() ?? "The Run could not start.");
                }
            });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { lock (Gate) if (ReferenceEquals(_waiting, wait)) StopWaiting(wait, "The Run could not start: " + ex.Message); }
    }

    /// <summary>A waiting Run leaves the line without starting. Called inside the gate.</summary>
    private static void StopWaiting(Waiting wait, string why, bool cancelled = false)
    {
        wait.Look?.Dispose(); _waiting = null;
        _turn?.Dispose(); _turn = null;
        _error = why; Lines.Add(why); _closed = true; _done = true; _phase = cancelled ? "Cancelled" : "Stopped"; _cancel = cancelled;
        _mon?.Stop(why, cancelled); _mon?.Finish();
    }

    private static JsonObject StartNow(OfflineEtabs model, CsiProgram program, bool analyse, IReadOnlyList<string> kinds, Func<CsiProgram, string>? apiFile, IReadOnlyList<string>? selected, bool? keepOpen, bool stopOnErrors, string? install)
    {
        // Taken here, on the window's thread and before the lock (a large model takes a moment).
        string? startStamp;
        try { startStamp = ModelFile.Stamp(model.Model); } catch (Exception ex) when (ex is not OutOfMemoryException) { startStamp = null; }
        lock (Gate)
        {
            if (_running) return new JsonObject { ["ok"] = false, ["error"] = $"A run in {_program} is still going ({_phase})." };
            // More than one version installed: the one asked for, else the last one picked, else the newest; its own API
            // file and program file are used for every window of this run. One version (or none found by folder): the
            // program as its API finds it, as before.
            var installs = apiFile is null ? InstallsOf(program) : [];
            if (install is { Length: > 0 } && installs.Count > 0 && CsiInstalls.Pick(installs, install, null) is { } p0 && !string.Equals(p0.Folder.TrimEnd('\\', '/'), install.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                return new JsonObject { ["ok"] = false, ["error"] = $"{program.Name} is not installed in {install}. Installed: {string.Join(", ", installs.Select(i => i.Label))}." };
            var chosen = installs.Count > 1 ? CsiInstalls.Pick(installs, install, LastInstall(program)) : null;
            CsiInstalls.Choose(program, chosen);
            var api = chosen?.ApiFile ?? (apiFile ?? (p => EtabsApi.FindApiFile(p)))(program);
            if (!File.Exists(api)) return NotInstalled(program);
            var keep = keepOpen ?? KeepOpenSetting();
            var current = AnalysedNow(model, program);
            string file = "";
            // A design of a model saved under another name since its analysis works on the analysed file where it is (F125, 2027-01-02).
            var folder = current && Path.GetDirectoryName(_analysedFile) is { Length: > 0 } there ? there : RunFolder(model);
            if (!current) try { File.Delete(FollowMark(model)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (!current)
                try { file = model.WriteForRun(Path.Combine(folder, RunName(model) + ".e2k")); }
                catch (EtabsException ex) { return new JsonObject { ["ok"] = false, ["error"] = ex.Message }; }
            Cleared(); _running = true;
            _mon = new RunMonitor(program) { CaseCount = CasesOf(model), SourceFile = model.FilePath };
            // The model as the instability check reads it, taken here on the window's thread; checked in the background.
            AnalysisModel? check = null;
            try { check = FromStructural.Read(model.Model, program.Key); } catch (Exception ex) when (ex is not OutOfMemoryException) { _mon.Skip("check", "the model could not be read for the check: " + ex.Message); }
            _program = program.Name; _model = model; _startRevision = model.Revision;
            _startOpens = model.Opens; _startFile = model.FilePath; _startPack = PackFiles(model);
            _startStamp = startStamp; _startInput = model.History.AsItStands();
            _phase = $"Starting {program.Name} in the background";
            if (file.Length > 0) Lines.Add($"The model was written for {program.Name}: {file}");
            if (chosen is not null)
            {
                Lines.Add($"Runs in {chosen.Label} ({installs.Count} versions of {program.Name} are installed: {string.Join(", ", installs.Select(i => i.Label))}).");
                if (Differs(chosen, model.Model.ProgramVersion) is { } said) Lines.Add(said);
                if (install is { Length: > 0 }) RememberInstall(program, chosen.Folder);
            }
            // A design on its own still needs the analysis behind it: a model not analysed as it is now is analysed first.
            var mustAnalyse = !current;
            var analysed = _analysedFile;
            var only = kinds.Count > 0 && selected is { Count: > 0 } ? Places(model, selected) : null;
            if (only is not null) Lines.Add($"The design is for the {selected!.Count} selected objects only.");
            if (file.Length > 0) _mon.ModelFile = file;
            var turn = _turn;
            Post(() => { try { Work(program, folder, mustAnalyse ? file : analysed, mustAnalyse, analyse, kinds, only, keep, check, stopOnErrors); } finally { turn?.Dispose(); GiveBack(folder); } }); // the next in the line may start, however this one ended
            return new JsonObject { ["ok"] = true, ["program"] = program.Name, ["file"] = file, ["analyses"] = mustAnalyse, ["keep_open"] = keep };
        }
    }

    /// <summary>Whether the program's saved analysis is of this model as it is now (same model, same revision, file still there).</summary>
    private static int CasesOf(OfflineEtabs model) { try { return model.Model.LoadCases.Count; } catch (Exception ex) when (ex is not OutOfMemoryException) { return 0; } }

    private static bool AnalysedNow(OfflineEtabs model, CsiProgram program) =>
        ReferenceEquals(_analysedModel, model) && _analysedRevision == model.Revision && _analysedProgram == ProgramKey(program) && File.Exists(_analysedFile);

    private static CsiProgram ProgramOf(OfflineEtabs model) => model.Model.Target switch { "sap2000" => CsiProgram.Sap2000, "safe" => CsiProgram.Safe, _ => CsiProgram.Etabs };

    /// <summary>
    /// Where a run's files go: a folder beside the model's own file, named after it (Ahmed 2026-11-25: packs in the model's folder). A model opened
    /// from a program's own file (.EDB, .SDB, .FDB) is named after that file, not after its title: until 0.5.2 all such files with one title
    /// ("Untitled", the copies of one building) shared a folder in Documents, and each Run wrote over the last one's (the PC's test, 2027-01-01).
    /// </summary>
    internal static string RunFolder(OfflineEtabs model)
    {
        if (model.Path.Length == 0 && OpenedFile(model) is { } own)
        {
            var (at, stem) = (Path.GetDirectoryName(own)!, Path.GetFileNameWithoutExtension(own));
            // A folder nothing can be written in (the program's own examples): in Documents, apart from another file of that name.
            return Writable.GetOrAdd(at, CanWrite) ? Path.Combine(at, stem + " run")
                : Path.Combine(OfflineEtabs.DefaultFolder, $"{stem} run {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(own.ToUpperInvariant())))[..6]}");
        }
        var name = model.Path.Length > 0 ? Safe(model.Model.Title) : RunTurns.NameFor(Safe(model.Model.Title));
        var root = model.Path.Length > 0 ? Path.GetDirectoryName(model.Path)! : OfflineEtabs.DefaultFolder;
        return Path.Combine(root, name + " run");
    }

    /// <summary>
    /// The name the run's file is written under: the model file's own name, and the model's title only for a model never
    /// saved. A Verification example (HK CP-2013 Ex002.EDB) carries the title of another ("Eurocode 2-2004 CO-FR-002"),
    /// so its run was written under that name (0.4.70 full test, 2026-11-27).
    /// </summary>
    internal static string RunName(OfflineEtabs model) =>
        model.FilePath.Length > 0 && Path.GetFileNameWithoutExtension(model.FilePath.Replace('\\', '/')) is { Length: > 0 } own ? Safe(own) : RunTurns.NameFor(Safe(model.Model.Title));

    /// <summary>The program's own file (.EDB, .SDB, .FDB) the model was opened from or saved to; null when it has none, or an .e2k of its own.</summary>
    private static string? OpenedFile(OfflineEtabs model) =>
        model.Path.Length == 0 && model.FilePath is { Length: > 0 } file && Path.GetDirectoryName(file) is { Length: > 0 } && File.Exists(file) ? file : null;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Writable = new(StringComparer.OrdinalIgnoreCase);

    private static bool CanWrite(string folder)
    {
        try { using var _ = new FileStream(Path.Combine(folder, $"cpm-{Guid.NewGuid():N}.tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException) { return false; }
    }

    /// <summary>
    /// The mark of the program's file the kept results belong to (its SHA-256), beside them: a model read again from its .EDB is the same one even
    /// where a number comes back with another last digit than the model in memory had at the Run.
    /// </summary>
    private static string FileMark(OfflineEtabs model) => Path.Combine(RunFolder(model), RunName(model) + ".cpm-file");

    /// <summary>
    /// After Save As the analysis stays where it was made, in the first file's run folder: a building's is many gigabytes, so it is not copied. This small file
    /// in the new name's own run folder says where it is and which analysis it was. Another Run of the first file since gives another mark, and then these
    /// results are not read from it (F125 of the full test of 0.5.3: the results were gone after Save As, 2027-01-02).
    /// </summary>
    private static string FollowMark(OfflineEtabs model) => Path.Combine(RunFolder(model), RunName(model) + ".cpm-run");

    /// <summary>Where the analysed copy of this model is and its name without the file type: its own run folder, or the one it was analysed in before Save As.</summary>
    internal static (string Folder, string Copy) RunPlace(OfflineEtabs model)
    {
        try
        {
            if (File.Exists(FollowMark(model)) && File.ReadAllLines(FollowMark(model)) is [var folder, var copy, var stamp, ..] && stamp.Length > 0 && AnalysedStampOf(folder, copy) == stamp) return (folder, copy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        return (RunFolder(model), ScratchProgram.RunCopyName(RunName(model)));
    }

    /// <summary>
    /// The model was saved under another name and is still the one that ran: its results go with it, as the programs keep them. The first file keeps its
    /// own pack and analysis; the new one has a pack of its own beside it and the mark of where the analysis is.
    /// </summary>
    private static void Follow(OfflineEtabs model)
    {
        lock (FollowGate) // the window and the page each ask after a save
        try
        {
            string from, page; int turn;
            var (pack, packPage) = PackFiles(model);
            lock (Gate)
            {
                if (_running || !ReferenceEquals(_packModel, model) || _packOpens != model.Opens || _packRevision != model.Revision || _packFile.Length == 0 || model.FilePath.Length == 0) return;
                (from, page, turn) = (_packFile, _packPage, _packTurn);
            }
            if (string.Equals(Path.GetFullPath(from), Path.GetFullPath(pack), StringComparison.OrdinalIgnoreCase)) return;
            var (folder, copy) = _heldAt is { } held && held.Turn == turn ? (held.Folder, held.Copy) : (Path.GetDirectoryName(from) ?? "", ScratchProgram.RunCopyName(Path.GetFileNameWithoutExtension(from)));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(pack))!);
            Packs.PackLife.Replace(pack, temp => File.Copy(from, temp, true));
            if (page.Length > 0 && File.Exists(page)) Packs.PackLife.Replace(packPage, temp => File.Copy(page, temp, true)); else packPage = "";
            if (AnalysedStampOf(folder, copy) is { } stamp) { Directory.CreateDirectory(RunFolder(model)); File.WriteAllLines(FollowMark(model), [folder, copy, stamp]); }
            else File.Delete(FollowMark(model));
            lock (Gate)
            {
                if (_packTurn != turn || !ReferenceEquals(_packModel, model)) return;
                _packFile = pack; _packPage = packPage; _packOf = model.FilePath;
            }
            MarkFile(model);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            lock (Gate) Lines.Add($"The results could not be kept with {Path.GetFileName(model.FilePath)}: {ex.Message} They stay with the file the model was run from.");
        }
    }

    private static readonly object FollowGate = new();

    /// <summary>Where the analysed copy of the results held is, and which results they are.</summary>
    private static (string Folder, string Copy, int Turn)? _heldAt;

    private static string? HashOf(string file)
    {
        try { using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The results are of the model as its program file holds it now: that file is marked, so they come back when it is opened again.</summary>
    private static void MarkFile(OfflineEtabs model)
    {
        try { if (!model.Unsaved && OpenedFile(model) is { } own && Directory.Exists(RunFolder(model)) && HashOf(own) is { } hash) File.WriteAllText(FileMark(model), hash); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static string Safe(string title)
    {
        var clean = new string(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray()).Trim();
        return clean.Length > 0 ? clean : "Untitled";
    }

    private static void Say(string phase) { lock (Gate) { _phase = phase; Lines.Add(phase + "..."); } }

    /// <summary>The arguments of run_design for the kinds asked, in each program's own tool.</summary>
    internal static string DesignArgs(CsiProgram program, IReadOnlyList<string> kinds) => program.Key == "sap2000"
        ? JsonSerializer.Serialize(new { steel = kinds.Contains("steel"), concrete = kinds.Contains("concrete"), aluminum = kinds.Contains("aluminum"), cold_formed = kinds.Contains("cold_formed") })
        : JsonSerializer.Serialize(new { kinds });

    /// <summary>
    /// The kinds of design that are started from ETABS's own menu and that the model has nothing for: not picked, as each pick brings ETABS to the front for
    /// some seconds only to find its Start grey (a flat slab without a wall, joist or steel stood behind it for about 20 s; the test of 0.5.3, F11, 2027-01-02).
    /// Only what is sure: a wall or a label of a pier or spandrel, a joist, a steel or a design request in the model, used or not, and it is picked as before.
    /// </summary>
    internal static List<string> NothingFor(CsiProgram program, StructuralModel m, IReadOnlyList<string> kinds)
    {
        if (program.Key != CsiProgram.Etabs.Key) return [];
        bool Labelled(Assign a) => a.Extra.Any(x => x.Any(w => w is "PIER" or "SPANDREL"));
        return kinds.Where(k => k switch
        {
            "shear_wall" => !m.Areas.Exists(a => a.Kind is AreaKind.Wall or AreaKind.Null) && !m.LineAssigns.Exists(Labelled) && !m.AreaAssigns.Exists(Labelled),
            "joist" => !m.FrameSections.Exists(f => f.Shape.Length == 0 || f.Shape.Contains("Joist", StringComparison.OrdinalIgnoreCase)),
            // A steel in the list of materials is in every new model: a connection is between steel frames (ETABS came to the front for it, the PC on 0.5.4, 2027-01-02).
            "connection" => !SteelFrames(m),
            "shell" => DesignChoices.Requests(DesignChoices.Held(m, "shell", DesignChoices.RequestsItem)).Count == 0,
            _ => false,
        }).ToList();
    }

    /// <summary>Whether a frame is, or may be, of steel: by its section's material, a list of sections to choose from, or a section not known here.</summary>
    private static bool SteelFrames(StructuralModel m)
    {
        var materials = m.Materials.ToDictionary(x => x.Name, x => x.Type, StringComparer.OrdinalIgnoreCase);
        var sections = m.FrameSections.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
        return m.LineAssigns.Select(a => a.Section).Distinct(StringComparer.OrdinalIgnoreCase).Any(s => s is { Length: > 0 } && !s.Equals("None", StringComparison.OrdinalIgnoreCase)
            && !(sections.TryGetValue(s, out var f) && materials.TryGetValue(f.Material, out var type) && type.Length > 0 && !type.Equals("Steel", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Where the selected objects are (frames by their ends, areas by their centre), to find them in the program, whose names may differ.</summary>
    internal static Shapes Places(OfflineEtabs model, IReadOnlyList<string> names)
    {
        var wanted = names.ToHashSet(StringComparer.Ordinal);
        var frames = model.Frames().Where(f => wanted.Contains(f.Name)).Select(f => (f.X1, f.Y1, f.Z1, f.X2, f.Y2, f.Z2)).ToList();
        var areas = model.Areas().Where(a => wanted.Contains(a.Name) && a.Corners.Count > 0).Select(a => Centre(a.Corners)).ToList();
        return new Shapes(frames, areas);
    }

    internal sealed record Shapes(List<(double X1, double Y1, double Z1, double X2, double Y2, double Z2)> Frames, List<(double X, double Y, double Z)> Areas);

    private static (double X, double Y, double Z) Centre(IReadOnlyList<(double X, double Y, double Z)> c) => (c.Average(p => p.X), c.Average(p => p.Y), c.Average(p => p.Z));

    /// <summary>The program's names of the frames and areas at the places given (to 1 mm in metres, or the same share of the model's units).</summary>
    internal static (List<string> Frames, List<string> Areas) Find(ICsiLink link, Shapes at, double tolerance = 0.002)
    {
        bool Near(double a, double b) => Math.Abs(a - b) <= tolerance;
        bool Same((double, double, double) p, (double, double, double) q) => Near(p.Item1, q.Item1) && Near(p.Item2, q.Item2) && Near(p.Item3, q.Item3);
        var frames = link.Frames().Where(f => at.Frames.Any(w =>
            (Same((f.X1, f.Y1, f.Z1), (w.X1, w.Y1, w.Z1)) && Same((f.X2, f.Y2, f.Z2), (w.X2, w.Y2, w.Z2))) ||
            (Same((f.X1, f.Y1, f.Z1), (w.X2, w.Y2, w.Z2)) && Same((f.X2, f.Y2, f.Z2), (w.X1, w.Y1, w.Z1))))).Select(f => f.Name).ToList();
        var areas = link.Areas().Where(a => a.Corners.Count > 0 && at.Areas.Any(w => Same(Centre(a.Corners), w))).Select(a => a.Name).ToList();
        return (frames, areas);
    }

    private static void Work(CsiProgram program, string folder, string file, bool mustAnalyse, bool analyseAsked, IReadOnlyList<string> kinds, Shapes? only, bool keepOpen, AnalysisModel? check, bool stopOnErrors)
    {
        IScratchWindow? window = null;
        Packs.PackHelpers? helpers = null;
        EarlyResults? early = null;
        string? ours = null; // the run copy, once it is known to hold nobody else's work
        var mon = _mon!;
        var ctx = new FieldContext(program, folder, _model!);
        ctx.Offer(ProgramTools.Chat(program));
        // The monitor's eyes while the job runs: the program's analysis log as it is written, the boxes the run
        // answered, and a box nobody answered when the program goes quiet. Every second, on a thread of its own, so a
        // program busy in a long call is still watched.
        var tail = new LogTail();
        using var watch = new Timer(_ => Watch(mon, tail), null, 1000, 1000);
        // What is held while the results come, every half minute once it is over 1.5 GB: the large building's 17 GB came after its last table was read,
        // with nothing in the trace to say from what (2027-01-02).
        Pack.Doing = "";
        using var memoryLines = new Timer(_ => { if (GC.GetTotalMemory(false) > 3L << 29) Trace(folder, $"{DateTime.Now:HH:mm:ss} memory: {Memory()}. {_phase} {Pack.Doing}"); }, null, 30000, 30000);
        // The PC and its screen stay awake while the run works (a run of Ahmed's real model takes over half an hour).
        using var awake = CsiProMax.Assistant.Field.FullSpeed.Awake();
        try
        {
            // The program the last run left open is closed first: it holds a licence and has the run's files open.
            CloseKept();
            CloseLater();
            if (!Check(mon, program, check, stopOnErrors)) return;
            if (Cancelled()) return;
            // The analysed file can be gone by the time the job starts (0.4.57 full test: SAP2000 was given
            // cpm-field-test-3795ee.sdb, which no longer existed, and waited on its "Open Model File" box). The model is
            // then written again and analysed first, never handed to the program as a missing file.
            // A run copy someone saved since the last run is theirs now, and stays under a name of its own (Ahmed has worked in one himself, 2027-01-02).
            var runCopy = mustAnalyse ? Path.Combine(folder, ScratchProgram.RunCopyName(RunName(_model!)) + ScratchProgram.ModelExtension(program)) : file;
            if (!KeepTheirs(runCopy, out var theirs)) { Fail(theirs); return; }
            if (theirs.Length > 0) { lock (Gate) Lines.Add(theirs); mon.Notice(theirs); }
            ours = runCopy;
            StartNote(runCopy);
            if (!mustAnalyse && !File.Exists(file))
            {
                try { file = _model!.WriteForRun(Path.Combine(folder, RunName(_model) + ".e2k")); }
                catch (EtabsException ex) { Fail($"The analysed {program.Name} model file is gone and the model could not be written again: {ex.Message}"); return; }
                mustAnalyse = true;
                ours = Path.Combine(folder, ScratchProgram.RunCopyName(RunName(_model)) + ScratchProgram.ModelExtension(program));
                Say($"The analysed model file is gone, so {program.Name} analyses the model again first");
            }
            mon.ModelFile = file;
            mon.Begin("start", Path.GetFileName(file));
            Say(mustAnalyse
                ? $"Starting {program.Name} in a window of its own, in the background (yours, if open, is not touched)"
                : $"Starting {program.Name} on the model it analysed ({Path.GetFileName(file)}), in the background");
            // The program's copy is named after the engineer's own file (Ahmed 2026-11-28: "why is it not the same file
            // name"), with ScratchProgram.RunMark so its windows are still told apart from any of the engineer's.
            var copyName = mustAnalyse ? ScratchProgram.RunCopyName(RunName(_model!)) : null;
            // ETABS builds its analysis mesh from scratch for a model that came in from a text file and saves it in the
            // .EDB ("Saving Mesh information"); an .EDB that holds it goes straight to the analysis. Ahmed's real model on
            // his PC, 2026-11-28, plain ETABS: "Creating Analysis Model" took 12.5 minutes after importing the Engine's .e2k,
            // and about 10 seconds when the same .EDB was run again. So the copy an earlier run of this same model left
            // with its mesh saved is opened again instead of importing the text file once more.
            var stamp = copyName is null ? null : MeshStamp(file, _model!);
            // A copy stamped the old way (before 2026-11-29) is taken as the same model when the old stamp matches, and
            // stamped again the new way (Ahmed 2026-11-29 14:19, "fix that mesh thing": the model opened again from its
            // .cpme gave another stamp than the same model in memory, so ETABS imported and meshed it again, 8 minutes).
            if (copyName is not null && stamp is not null) foreach (var line in AdoptOldStamps(folder, copyName, stamp, OldMeshStamp(file, _model!))) lock (Gate) Lines.Add(line);
            // A copy saved by another version than the one this run starts in is not opened again: the model goes in as its
            // text file (Ahmed 2026-12-04: export and import for upgrading and downgrading alike).
            var other = copyName is null ? null : SavedByOther(folder, copyName, CsiInstalls.Chosen(program));
            if (other is not null) lock (Gate) Lines.Add($"The copy an earlier run left was saved by {other}, another version than this run starts in, so the model goes in as its text file and the mesh is built again.");
            // Nor is one of a steel code SAP2000 opens as none (row 28, 2026-12-31).
            var noSteelCode = program == CsiProgram.Sap2000 && Sap2000.SapDesignAtRun.OpensWithNoSteelCode(_model!.Model);
            var meshed = copyName is null || stamp is null || other is not null || noSteelCode ? null : MeshedCopy(folder, copyName, stamp, ScratchProgram.ModelExtension(program));
            if (copyName is not null && meshed is null && WhyNotReused(folder, copyName, ScratchProgram.ModelExtension(program)) is { } notReused) lock (Gate) Lines.Add(notReused);
            // An edited model: the copy an earlier run left with its mesh is kept aside as the base the edits go into
            // (MeshedDelta, Ahmed 2026-11-28 "Build it, with a check"), before the copy's own files are cleared.
            var meshBase = copyName is null ? null : MeshedDelta.BaseFile(folder, copyName, ScratchProgram.ModelExtension(program));
            if (meshBase is not null) MeshedDelta.Remove(meshBase);
            // SAP2000 takes the whole model again each time: putting the changed tables in lost every result (MeshedDelta.For).
            if (!MeshedDelta.For(program)) meshBase = null;
            if (meshBase is not null && meshed is null) KeepAsBase(Path.Combine(folder, copyName! + ScratchProgram.ModelExtension(program)), MeshStampFile(folder, copyName!), meshBase);
            // The kept copy was analysed as this same model and nobody unlocked it since: its results are read as they are,
            // with no analysis again (Ahmed 2026-11-28: the results of a finished analysis were lost when the Engine was
            // restarted while it read them; running the unchanged model again only reads them back). Its files are kept.
            var analysedCopy = meshed is not null && stamp is not null && AnalysedStampOf(folder, copyName!) == stamp;
            if (copyName is not null && !analysedCopy) foreach (var line in ClearCopy(folder, copyName, meshed is null ? null : [meshed, MeshStampFile(folder, copyName)])) lock (Gate) Lines.Add(line);
            // The version this run starts in, also when it is the only one installed, and whether the model's own file is of no use to it.
            var runsIn = RunsIn(program);
            var asText = AsText(CsiInstalls.Chosen(program), runsIn, _model!.Model.ProgramVersion);
            // The text file lacks some of the model it was opened from: a newer version opens a copy of the file itself, whole, with the edits in it.
            if (asText && _model.NotInText.Count > 0 && !AsText(null, runsIn, _model.Model.ProgramVersion) && (SourceToRunFrom(_model.Model, program) ?? EditedSource(_model.Model, program)) is not null)
            {
                asText = false;
                lock (Gate) Lines.Add($"{runsIn!.Label} is newer than the model, and the text file does not hold all of it, so it opens a copy of the model's own file.");
            }
            if (meshed is not null) Say($"Opening the copy an earlier run of this same model left in {program.Name}, with its mesh already built ({Path.GetFileName(meshed)})");
            // A model opened from the engineer's own .EDB and not changed since: the run starts from a copy of that file,
            // with the mesh ETABS saved in it (Ahmed 2026-11-28: "if the mesh is created why it is not saved").
            if (meshed is null && copyName is not null && !asText && SourceToRunFrom(_model!.Model, program) is { } source
                && SeedCopy(source, Path.Combine(folder, copyName + ScratchProgram.ModelExtension(program))) is { } seeded)
            {
                meshed = seeded;
                Say($"The model is as it was opened from {Path.GetFileName(source)}, so {program.Name} starts from a copy of that file, with the mesh it saved");
            }
            string? tablesFrom = null;
            // Opened from the engineer's .EDB and edited since, run in the version that file is of: the Engine writes the
            // edits into a copy of it itself, with no import (Ahmed 2026-12-05 "proceed accordingly": the Engine works on
            // the .EDB directly; another version keeps the text file). Anything the writer does not make is named and the
            // text file goes in, as before.
            if (meshed is null && copyName is not null && !asText
                && EditedSource(_model!.Model, program) is { } toEdit)
            {
                var (written, said) = EditIntoCopy(program, toEdit, _model!.Model, Path.Combine(folder, copyName + ScratchProgram.ModelExtension(program)));
                lock (Gate) Lines.AddRange(said);
                // A SAP2000 .SDB in its own version has no text-file route (Ahmed 2026-12-05 11:21 Cairo: same-version work
                // goes into the program's file directly, with nothing missing): what the writer does not make stops the run.
                if (written is null && program == CsiProgram.Sap2000 && Differs(runsIn, _model!.Model.ProgramVersion) is null) { Fail(said.Count > 0 ? said[0].Replace(", so the model goes in as its text file.", ", so the run is not started.") : $"The changes could not be written into a copy of {Path.GetFileName(toEdit)}, so the run is not started."); return; }
                if (written is not null)
                {
                    meshed = written;
                    Say($"The edits went straight into a copy of {Path.GetFileName(toEdit)}, so {program.Name} opens it with no import");
                }
                // What the file writer does not make yet goes into a copy of the engineer's file through the program's
                // own tables once it has opened it (Ahmed 2026-12-05: no text file import for the same version).
                // Another version than the file's takes the text file instead, with its import messages in the notice (Ahmed 2026-12-30).
                else if (Differs(runsIn, _model!.Model.ProgramVersion) is null && SeedCopy(toEdit, Path.Combine(folder, copyName + ScratchProgram.ModelExtension(program))) is { } seededForTables)
                {
                    meshed = seededForTables;
                    tablesFrom = toEdit;
                    Say($"{program.Name} opens a copy of {Path.GetFileName(toEdit)}, and the edits go into it through its own tables, with no import");
                }
            }
            // Opened from the engineer's .EDB and edited since: that file, with its mesh, is the base the edits go into.
            if (meshed is null && meshBase is not null && !File.Exists(meshBase) && EditedSource(_model!.Model, program) is { } edited) SeedCopy(edited, meshBase);
            if (meshed is not null && meshBase is not null) MeshedDelta.Remove(meshBase);
            if (noSteelCode && meshed is not null)
                try { Sap2000.SapDesignAtRun.UnderACodeItOpens(meshed); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException)
                {
                    lock (Gate) Lines.Add($"{program.Name} opens this model with no steel code and may then give no result tables; its copy could not be given another code first: {ex.Message}");
                }
            // Never in silence: a model with a file of its own that goes in as text says why before the program starts, and in
            // the Run Report, also of a run given up (an unchanged .EDB took 9 minutes that way, Ahmed's PC 2027-01-01).
            if (meshed is null && copyName is not null && !asText && WhyAsText(_model!.Model, program, Said()) is { } whyText)
            {
                lock (Gate) Lines.Add(whyText);
                mon.Notice(whyText);
            }
            window = meshed is not null ? ScratchProgram.Start(program, ctx, meshed, asIs: true, name: copyName) : ScratchProgram.Start(program, ctx, file, asIs: !mustAnalyse, name: copyName);
            // A copy with its finished analysis is tried once more in a new window before it is given up: ETABS ended while a large
            // one was opening, and its analysis of 35 minutes was removed with it (large timed run, 2026-12-31).
            if (window is null && meshed is not null && copyName is not null && !Cancelled() && Analysed(meshed))
            {
                Say($"{program.Name} did not open {Path.GetFileName(meshed)}, which holds a finished analysis, so it is tried once more");
                window = ScratchProgram.Start(program, ctx, meshed, asIs: true, name: copyName);
            }
            if (window is null && meshed is not null && copyName is not null && !Cancelled())
            {
                // The kept or seeded file would not open (an .EDB of a newer ETABS, say): the text file goes in, as before.
                lock (Gate) Lines.Add($"{program.Name} could not open {Path.GetFileName(meshed)}, so the model goes in from its text file and the mesh is built again.");
                meshed = null;
                foreach (var line in ClearCopy(folder, copyName)) lock (Gate) Lines.Add(line);
                window = ScratchProgram.Start(program, ctx, file, asIs: false, name: copyName);
            }
            if (window is null)
            {
                // A file the program rejected is the headline, in its own words (Ahmed's real model, 2026-11-27: the report
                // led with "the model must be saved first" while ETABS had said "May not be a valid ETABS 23.2.0 text file").
                var open = ctx.Steps.FirstOrDefault(s => !s.Ok && !s.Skipped && s.Name.StartsWith("open ", StringComparison.Ordinal));
                Fail(open is not null ? $"{program.Name} could not open the model: {open.Detail}" : $"{program.Name} could not be started with the model. {Failed(ctx)}");
                return;
            }
            if (tablesFrom is not null && !Cancelled())
            {
                try
                {
                    Say($"Putting the edits into {program.Name}'s tables");
                    var said = LiveBridge.PutModel(window.Link, CsiProMax.ProgramFiles.EdbSave.Open(tablesFrom), _model!.Model);
                    lock (Gate) Lines.Add($"The edits went into a copy of {Path.GetFileName(tablesFrom)} through {program.Name}'s own tables: {said}.");
                }
                catch (Exception ex) when (ex is EtabsException or IOException or InvalidDataException or InvalidOperationException or ArgumentException)
                {
                    // Never a run with part of the edits: the text file goes in, whole, and the report says why.
                    lock (Gate) Lines.Add($"NOT DIRECT: the edits could not go into {Path.GetFileName(tablesFrom)} through {program.Name}'s tables ({ex.Message}), so the model went in as its text file. Please report this.");
                    try { window.Close(); } catch (Exception closeEx) when (closeEx is not OutOfMemoryException) { }
                    meshed = null;
                    foreach (var line in ClearCopy(folder, copyName!)) lock (Gate) Lines.Add(line);
                    window = ScratchProgram.Start(program, ctx, file, asIs: false, name: copyName);
                    if (window is null) { Fail($"{program.Name} could not be started with the model. {Failed(ctx)}"); return; }
                }
            }
            lock (Gate) { _starts++; _window = window; }
            // What the program did not take of the model (floors refused, the file's other tables, strips or carried rows)
            // is named in the run's lines and its notice, never left to the steps no one reads: Ehab's SAFE 20.1 field test
            // (0.4.109, 2026-12-05) built the model short of its floors, and a run on it would have said nothing (Ehab 2026-12-07).
            if (ShortOf(ctx) is { Count: > 0 } shortOf)
            {
                var said = $"NOT WHOLE: {program.Name} did not take all of the model, so the results are of the model it holds: " + string.Join(" | ", shortOf);
                lock (Gate) Lines.Add(said);
                mon.Notice(said);
            }
            // The same for what the text file itself could not say, when it is what went in (a response spectrum case of SAFE's, 2026-12-30).
            if (meshed is null && _model!.NotInText is { Count: > 0 } unsaid)
            {
                var said = $"NOT IN THE TEXT FILE {program.Name} got: " + string.Join(" | ", unsaid.Take(8)) + (unsaid.Count > 8 ? $" | and {unsaid.Count - 8} more" : "");
                lock (Gate) Lines.Add(said);
                mon.Notice(said);
            }
            // The version this copy is saved by, so a later run in another version does not open it again (SavedByOther).
            if (copyName is not null) KeepVersion(folder, copyName, CsiInstalls.Chosen(program));
            // The engineer's real model may take hours; Cancel Run stops it (the scratch link's 10 minutes gave Ahmed's run up).
            if (window is ScratchProgram longRun) longRun.LongRuns(TimeSpan.FromHours(12));
            if (window.ModelPath.Length > 0) mon.ModelFile = window.ModelPath;
            tail.File = RunLog.FileOf(mon.ModelFile); mon.LogFile = tail.File;
            // Minimised on the taskbar, not hidden through the API: Ahmed's own visible ETABS starts the analysis of his
            // real model in about 3 minutes, the hidden copy took over 20 (0.4.77 and 0.4.79, 2026-11-28).
            // ETABS and SAFE stand behind the other windows instead, up until the Run is over: minimised they can't draw their views when the analysis ends
            // and stop there (2027-01-01).
            using var behind = window is ScratchProgram up && ScratchProgram.DrawsAfterAnalysis(program) ? up.KeepBehind() : null;
            if (behind is not null) Say($"{program.Name} is running behind your other windows; please don't close it");
            else if (window is ScratchProgram sp) Say(sp.Minimise() ? $"{program.Name} is running minimised on the taskbar" : $"{program.Name} is running (it could not be minimised)");
            // Minimised, Windows 11 would slow it to about half speed (efficiency mode); it and its solver are told not to.
            if (window is ScratchProgram fast) FullSpeedLines(fast.ProcessId);
            mon.End("start", "done", $"{program.Name} opened {Path.GetFileName(mon.ModelFile)}");
            if (Cancelled()) return;
            ctx.Link = window.Link;
            // Another version than the model's, newer or older: the model went in as its text file (the Engine's export,
            // that version's import), and the run goes on with a notice saying so and what the program said on the import
            // (Ahmed 2026-12-04: "with giving the user a notification about that").
            if (mustAnalyse && meshed is null && runsIn is { } other2 && Differs(other2, _model!.Model.ProgramVersion) is { } differs)
            {
                Notices(mon, window);
                var messages = ImportMessages(window);
                var said = differs + (messages.Count == 0 ? $" {other2.Label} showed no import errors." : $" {other2.Label}'s import messages are listed below.");
                lock (Gate)
                {
                    Lines.Add(said);
                    foreach (var m in messages) Lines.Add("  import message: " + m);
                    _notice = new JsonObject
                    {
                        ["title"] = $"Run in {other2.Label}", ["text"] = said, ["count"] = messages.Count,
                        ["items"] = new JsonArray(messages.Select(i => (JsonNode)i).ToArray()),
                    };
                }
                mon.Notice(said);
            }
            if (!mustAnalyse && !Locked(window.Link))
            {
                // The saved analysis did not come back with the file: it is run again rather than designing without one.
                lock (Gate) Lines.Add($"{program.Name} opened the analysed model without its results, so the analysis runs again.");
                mustAnalyse = true;
            }
            if (analysedCopy && mustAnalyse && Locked(window.Link))
            {
                mustAnalyse = false;
                var saved = window is ScratchProgram had ? had.ModelPath : "";
                string before;
                lock (Gate)
                {
                    Lines.Add($"{program.Name} already analysed this same model in the kept copy, and it is still locked with those results, so they are read again with no new analysis. Analyze > Unlock Model, then Run, analyses it afresh.");
                    before = Replaced(); _analysedModel = _model; _analysedOpens = _startOpens; _analysedOf = _startFile; _analysedRevision = _startRevision; _analysedFile = saved; _analysedProgram = ProgramKey(program);
                }
                Forget(before, saved);
            }
            else if (analysedCopy && mustAnalyse) lock (Gate) Lines.Add($"The kept copy came back without its results in {program.Name}, so it is analysed again.");
            if (mustAnalyse && meshed is not null && Locked(window.Link))
            {
                // The kept copy was analysed before: it is unlocked (its old results go, its mesh stays) and runs again.
                Say($"Unlocking the kept copy so {program.Name} analyses it again");
                if (ctx.Tool("unlock_model") is null) lock (Gate) Lines.Add($"{program.Name} would not unlock the kept copy. {Failed(ctx)}");
            }
            // The kept copy already holds the slab tables and the cases set not to run: the program saved them with its mesh.
            if (mustAnalyse && meshed is null && SlabTables.Any(_model!.Model))
            {
                // What the .e2k cannot carry (slab line releases, slab rebar) goes in through the program's tables first.
                Say($"Putting the slab line releases and slab rebar into {program.Name} through its tables");
                foreach (var line in SlabTables.PutInto(window.Link, _model!.Model)) lock (Gate) Lines.Add(line);
            }
            IReadOnlyCollection<string>? casesNotRun = null;
            if (mustAnalyse && meshed is null && RunCases.NotRun(_model!.Model) is { Count: > 0 } notRun)
            {
                casesNotRun = notRun;
                // Analyze > Set Load Cases to Run: the cases set not to run are left out of this run.
                Say($"Setting {notRun.Count} load case{(notRun.Count == 1 ? "" : "s")} not to run");
                var set = ctx.Tool("set_run_cases", JsonSerializer.Serialize(new { all = true, not_run = notRun.ToArray() }));
                lock (Gate) Lines.Add(set is null
                    ? $"{program.Name} would not take the cases set not to run, so every case runs. {Failed(ctx)}"
                    : $"Not run, as Set Load Cases to Run says: {string.Join(", ", notRun)}.");
            }
            if (mustAnalyse && meshed is null && meshBase is not null && File.Exists(meshBase) && window is ScratchProgram target && target.ModelPath.Length > 0 && !Cancelled())
            {
                // The edits go into the meshed file of the earlier state, checked table by table and line by line; any
                // difference leaves the full import in place, so nothing is lost either way.
                var delta = MeshedDelta.Apply(window.Link, meshBase, target.ModelPath, Path.Combine(Path.GetTempPath(), "CSI ProMax mesh check", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)), Say);
                lock (Gate) Lines.Add(delta.Applied
                    ? $"Only the edits went into the copy that already had its mesh: {delta.Said}. {program.Name} re-meshes only what changed."
                    : $"The edits went in as a full import, and the mesh is built again, because {delta.Said}.");
                if (delta.Applied && casesNotRun is { Count: > 0 })
                    if (ctx.Tool("set_run_cases", JsonSerializer.Serialize(new { all = true, not_run = casesNotRun.ToArray() })) is null)
                        lock (Gate) Lines.Add($"{program.Name} would not take the cases set not to run, so every case runs. {Failed(ctx)}");
                MeshedDelta.Remove(meshBase);
            }
            // SAP2000's design settings its file has no known place for, and a code it opened as another one, before the analysis locks
            // the model; before the design when nothing is analysed (Ahmed 2026-12-24).
            // SAFE's slab design preferences of that kind go in the same way.
            // So do the few design values ETABS's own file loses or has no known place for (DesignKept). // ETABS itself
            if (mustAnalyse || kinds.Count > 0)
            {
                List<string> put;
                try { put = program != CsiProgram.Etabs ? [] : EtabsDesignAtRun.PutInto(window.Link, _model!.ForSave, Say, fromText: meshed is null && Path.GetExtension(file).Equals(".e2k", StringComparison.OrdinalIgnoreCase)); }
                // The window is still at it and answers nothing more, so the Run ends here and says which table it was (PC check, 2026-12-30).
                catch (EtabsException ex) when (ex.NoAnswer) { Fail(ex.Message); return; }
                foreach (var line in program == CsiProgram.Etabs ? put : program == CsiProgram.Sap2000 ? Sap2000.SapDesignAtRun.PutInto(window.Link, _model!.Model) : Sap2000.SapDesignAtRun.PutIntoSafe(window.Link, _model!.Model))
                    lock (Gate) { Lines.Add(line); if (line.Contains(" did not ", StringComparison.Ordinal)) _short.Add(line); }
            }
            if (mustAnalyse)
            {
                mon.Begin("analysis", mon.CaseCount > 0 ? $"{mon.CaseCount} load cases" : "");
                // A new run writes a new log: what an earlier run left is not this run's.
                tail.Restart();
                Say("Running the analysis");
                var runStarted = DateTime.UtcNow;
                _answered = false;
                if (_model!.Model.LoadCases.Exists(c => AnalysisDefs.CaseType(c).Contains("Nonlinear", StringComparison.OrdinalIgnoreCase))) _made.NonlinearRows = SolvedResults.RowsAsked(window.Link);
                early = Early(mon, runStarted, program, folder, copyName, stamp, kinds.Count > 0);
                var ran = ctx.Tool("run_analysis");
                if (copyName is not null && stamp is not null && window is ScratchProgram kept) KeepMeshStamp(folder, copyName, stamp, kept.ModelPath, runStarted);
                if (ran is null)
                {
                    early?.Dispose();
                    lock (Gate) _early = null;
                    if (copyName is not null) ForgetAnalysed(folder, copyName);
                    tail.Read(mon);
                    Fail($"The analysis did not run. {Failed(ctx)}");
                    return;
                }
                tail.Read(mon);
                if (ran["answered"] is { } answered)
                {
                    lock (Gate) Lines.Add(answered.GetValue<string>());
                    if (!_cancel && ResultsHeld(window.Link, _model!.Model.LoadCases.Select(c => c.Name).Where(n => casesNotRun?.Contains(n) != true).ToList(), window.ModelPath, Say) is { } lost)
                    {
                        early?.Dispose();
                        if (copyName is not null) ForgetAnalysed(folder, copyName);
                        Fail(lost);
                        return;
                    }
                }
                _answered = true;
                if (copyName is not null && stamp is not null && !_cancel) { KeepAnalysedStamp(folder, copyName, stamp); if (ours is not null) NoteLeft(ours); } // also for an Engine closed while it reads
                var trouble = RunLog.Trouble(mon.LogLines);
                mon.End("analysis", trouble.Any(t => t?["level"]?.GetValue<string>() is "error" or "warning") ? "warning" : "done",
                    trouble.Count > 0 ? string.Join("; ", trouble.Select(t => t?["meaning"]?.GetValue<string>())) : RunLog.Complete(mon.LogLines) ? "analysis complete" : "");
                var saved = window is ScratchProgram s2 ? s2.ModelPath : "";
                string before;
                lock (Gate) { before = Replaced(); _analysedModel = _model; _analysedOpens = _startOpens; _analysedOf = _startFile; _analysedRevision = _startRevision; _analysedFile = saved; _analysedProgram = ProgramKey(program); }
                Forget(before, saved);
            }
            else
            {
                var why = analyseAsked ? $"The model has not changed since its analysis in {program.Name}, so it is not analysed again." : $"The analysis in {program.Name} is kept; only the design runs.";
                lock (Gate) Lines.Add(why);
                mon.Skip("analysis", why);
                // The kept analysis has its result files whole, so its results are on the model while the program designs, as after an analysis, and the design's
                // tables go beside them as they are read. Nothing was there to put them with before: on the large building they were read after 3 to 19 s and
                // shown after 74 (Ahmed 2027-01-01: no added time is to be felt after the program's design).
                var at = window.ModelPath.Length > 0 ? window.ModelPath : file;
                if (!_cancel && kinds.Count > 0 && Path.GetFullPath(Path.GetDirectoryName(at) ?? "").Equals(Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase))
                    early = Early(mon, DateTime.MinValue, program, folder, Path.GetFileNameWithoutExtension(at), stamp ?? AnalysedStampOf(folder, Path.GetFileNameWithoutExtension(at)) ?? "kept", designing: true, kept: true);
            }
            if (Cancelled()) return;
            // The helper windows for reading the results start now, in the background, while a design runs.
            // As many as the model's size needs: none for a small model (Ahmed 2026-11-27).
            var need = 0;
            try { need = Math.Min(Packs.PackHelpers.Wanted, Packs.PackHelpers.ForSize(_model!.Frames().Count, _model.Areas().Count, _model.Model.LoadCases.Count + _model.Model.Combos.Count)); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { need = 0; }
            // A large model's joint and member results are read when they are opened (ReadLater), so the program closes and
            // frees its licence soon after the analysis; no helper windows are needed then. The field test's completeness
            // check, and a probe while the program is open, still read everything.
            var readLater = need > 0 && LaterOnLarge && !CheckLoss && WhileOpen is null;
            if (need > 0 && !readLater && window.ModelPath.Length > 0 && File.Exists(window.ModelPath))
            {
                helpers = Packs.PackHelpers.Open(program, window.ModelPath, need);
                lock (Gate) Lines.Add($"The model is large: {helpers.Asked} more hidden {program.Name} window{(helpers.Asked == 1 ? "" : "s")} on copies of it will read results beside this one.");
            }
            var (connections, surfaces, columnsToo, lists) = (false, false, false, false);
            var savedCopy = ""; // the run copy as it was saved for the connections, with every result in it
            if (kinds.Count > 0)
            {
                mon.Begin("design", string.Join(", ", kinds.Select(k => Kinds[program.Key].First(x => x.Kind == k).Name)));
                if (only is not null)
                {
                    // The selected objects are selected in the program, as an engineer would before Start Design/Check.
                    var (frames, areas) = Find(window.Link, only);
                    ctx.Tool("select_objects", JsonSerializer.Serialize(new { frames, areas }));
                    lock (Gate) Lines.Add($"Selected in {program.Name} for the design: {frames.Count} of {only.Frames.Count} frames, {areas.Count} of {only.Areas.Count} areas.");
                }
                // SAP2000's .s2k has no place for the design codes chosen in the Modeler (Design > ... > View/Revise
                // Preferences): they are set in the program before the design. ETABS and SAFE read them from their file.
                if (program.Key == CsiProgram.Sap2000.Key)
                {
                    var codes = kinds.Select(k => (k, c: ProgramForms.Code(_model!.Model, k))).Where(x => x.c.Length > 0).ToDictionary(x => x.k, x => x.c);
                    if (codes.Count > 0 && ctx.Tool("design_codes", JsonSerializer.Serialize(new { set = codes })) is not null)
                        lock (Gate) Lines.Add("Design codes set: " + string.Join(", ", codes.Select(c => $"{c.Key} {c.Value}")) + ".");
                }
                Say("Running the design: " + string.Join(", ", kinds.Select(k => Kinds[program.Key].First(x => x.Kind == k).Name)) + (only is not null ? " (selected objects)" : ""));
                using var boxes = ScratchDialogs.DuringDesign(ctx.Link is { } live ? DesignResults.ProcessOf(live) : null, program,
                    _model?.Model is { } asked && DesignChoices.Held(asked, "slab", DesignChoices.StoriesItem).Length > 0);
                var none = _model?.Model is { } drawn ? NothingFor(program, drawn, kinds) : [];
                if ((none.Count == kinds.Count ? new JsonObject() : ctx.Tool("run_design", DesignArgs(program, kinds.Except(none).ToList()))) is not { } designed)
                {
                    var why = Failed(ctx);
                    // Also in the Run Report's headline: a run whose wall design stopped said "no warnings" (design check, 2026-12-24).
                    lock (Gate) { Lines.Add("The design did not run: " + why); _short.Add("The design did not run: " + why); }
                    mon.End("design", "failed", why);
                }
                else
                {
                    // A kind that did not run is said, here and in the Run Report: an empty design table alone does not tell why.
                    connections = Designed(designed, "connection");
                    surfaces = columnsToo = program.Key != CsiProgram.Safe.Key && Designed(designed, "concrete");
                    lists = program.Key == CsiProgram.Etabs.Key && (Designed(designed, "steel") || Designed(designed, "composite"));
                    var (nothing, undone) = DesignResults.Outcome(designed, k => Kinds[program.Key].FirstOrDefault(x => x.Kind == k).Name ?? k);
                    nothing.AddRange(none.Select(k => Kinds[program.Key].First(x => x.Kind == k).Name));
                    lock (Gate)
                    {
                        // SAP2000 names a kind the model has no frames of in "notes".
                        if (designed["notes"] is JsonArray { Count: > 0 } told) Lines.Add("Designs that did not run: " + string.Join("; ", told.Select(x => x?.ToString())) + ".");
                        if (nothing.Count > 0) Lines.Add($"{program.Name} found nothing to design for: {string.Join(", ", nothing)}.");
                        foreach (var n in undone) { Lines.Add("NOT DESIGNED: " + n + "."); _short.Add("NOT DESIGNED: " + n); }
                        foreach (var t in designed["menu_times"] as JsonArray ?? []) { Lines.Add("Picked in the program's menu. " + t); Trace(folder, Lines[^1]); }
                    }
                    mon.End("design", undone.Count > 0 ? "warning" : "done", undone.Count > 0 ? "not designed: " + string.Join("; ", undone.Select(n => n.Split(':')[0])) : nothing.Count > 0 ? "nothing to design for: " + string.Join(", ", nothing) : "");
                }
            }
            else mon.Skip("design", "no design was asked");
            if (Cancelled()) return;
            // the program answers again: what its files give goes on the model first, in a few seconds, and the program's own after it
            mon.Begin("results");
            early?.Shown(TimeSpan.FromSeconds(30), () => _cancel);
            // A design makes its own combinations again, some under the same name with other factors (SAP2000 26.3, model K1 of
            // the check of 2026-12-30: DSTL1 went from 1.4 to 1.0 with the code), so they are taken as the program has them now.
            IReadOnlyDictionary<string, Combos.Def> ranCombos = Combos.Of(_model!.Model.Combos);
            try { if (!CheckLoss) ranCombos = Combos.AsRan(window.Link, ranCombos, window.Link.Combos(), designed: kinds.Count > 0 || !mustAnalyse); }
            catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { lock (Gate) Lines.Add("The combinations could not be read again after the design: " + ex.Message); }
            try { ranCombos = Combos.Mark(ranCombos, _model!.Model, CheckLoss ? null : window.Link); }
            catch (InvalidOperationException) { ranCombos = Combos.Mark(ranCombos, _model!.Model); }
            if (copyName is not null && stamp is not null) Combos.Keep(folder, copyName, stamp, ranCombos);
            var sinceResults = System.Diagnostics.Stopwatch.StartNew();
            Say("Reading every result and design table");
            // The pack beside the model (the same file every run, as the pack written after a run in the program), with
            // the comments a reviewer made on the last one carried in.
            // another file opened during the run has results of its own: these go beside the model that ran
            var (packFile, pageFile) = _model!.Opens == _startOpens ? PackFiles(_model) : _startPack;
            var comments = Packs.PackLife.Comments(packFile);
            // One read session for the pack and, in the field test, the check after it of what the pack lost.
            using var session = PackSession.Start(window.Link);
            // The run window says which table is being read, so a long read is never a silent one.
            Pack.Reading = what => mon.Progress("results", what);
            // Every table's read time and rows go to "results read trace.txt" in the run folder, to find what is slow on a
            // real model (Ahmed 2026-11-28: the results read must be fixed so the licence is freed soon after the analysis).
            var traceWas = Pack.TraceFile;
            if (traceWas is null) Pack.TraceFile = Path.Combine(folder, "results read trace.txt");
            // A large model (one that needs helper windows) first gives its story, modal and design tables, shown on the
            // model at once, and then every other table (Ahmed 2026-11-28: his real model's analysis was done at 23:06 and
            // its tables were still being read 10 minutes later; the results are to be back about 3 minutes after the
            // analysis). The tables read first are read once: the full pack takes them from the same read session.
            // One read session for the first results and the full pack: the tables read first are not asked of the program
            // again (Ahmed's run 2026-11-29: the 16 first tables were read twice).
            // Multi-step static cases (his wind cases, 12 steps) are read as envelopes, with no step by step tables (Ahmed
            // 2026-11-29: "let it be envelopes only for now until we find a way for the per step"; step by step, Diaphragm
            // Forces alone was 818,441 rows for the load cases and took the read past 30 minutes).
            var stepNotes = new List<string>();
            var envelopes = PackTables.MultistepEnvelopes(window.Link, stepNotes);
            lock (Gate) Lines.AddRange(stepNotes);
            var oneRead = need > 0 ? CsiProMax.Assistant.Etabs.PackSession.Start(window.Link) : null;
            if (need > 0 && kinds.Count > 0 && !CheckLoss) DesignFirst(window.Link, program);
            // The joint and member results are ready the moment the analysis is done (Ahmed 2026-12-23: "you click run then it
            // returns the results in no time"): worked out from the program's own displacements when they are shown
            // (SolvedResults), so the model is shown with them first, and the story, modal and design tables follow.
            NumericResults.Writer? numeric = null;
            List<string> wantedCalls = [];
            var shown = false;
            // What was shown first, the joint and member results and then the story, modal and design tables: what the model keeps
            // when the program stops answering after them (large-6 of 2026-12-31 lost the joint and member ones it had shown).
            Pack.Built? back = null;
            if (need > 0 && !CheckLoss && copyName is not null && stamp is not null)
            {
                var caseNames = NumericResults.Shown(window.Link.LoadCases(), _model!.Model.LoadCases.Select(c => c.Name));
                if (EtabsTools.CasesWithoutResults(window.Link) is { Count: > 0 } off && caseNames.Where(c => !off.Contains(c)).ToList() is { Count: > 0 } ran && ran.Count < caseNames.Count)
                {
                    lock (Gate) Lines.Add($"Not analysed in {program.Name}, so without results: {string.Join(", ", caseNames.Where(off.Contains))}.");
                    caseNames = ran;
                }
                // The combinations that add nonlinear load cases step by step: kept beside the load cases, added up here where the steps are, else the program's own (Ahmed 2027-01-01).
                var whole = Combos.Whole(ranCombos).Where(c => !caseNames.Contains(c)).ToList();
                if (whole.Count > 0) lock (Gate) Lines.Add($"Added up step by step, as they add two or more nonlinear load cases; the first is checked against {program.Name}'s own, and those that can't be added up are read from it: {string.Join(", ", whole.Take(8))}{(whole.Count > 8 ? $" and {whole.Count - 8} more" : "")}.");
                wantedCalls = window.Link.Tables().Where(t => !t.Empty && Pack.Later(t)).Select(t => NumericResults.CallFor(t.Name)).OfType<string>().Distinct().ToList();
                if (wantedCalls.Count > 0)
                {
                    numeric = Numbers(mon, program, folder, copyName, stamp, [.. caseNames, .. whole]);
                    (numeric.Combinations, numeric.Defs) = (whole.ToHashSet(StringComparer.Ordinal), ranCombos);
                    // The joint results from the program's own result files when they are the program's (Ahmed 2026-12-06,
                    // our own reader, RunResults): checked against one load case read through the API first (YJointResults).
                    // SAP2000 26.3 writes the same files (a small model of our own, every result the same, 2026-12-23).
                    // SAFE is made on the same engine and has not been proven: every load case of it is checked (SolvedResults).
                    try
                    {
                        var served = numeric.Fast(window.Link, wantedCalls);
                        if (served.Count > 0)
                        {
                            // Only the tables read later are named in it. The model it shows is the Engine's own, which the Run wrote: read from the program
                            // again it took about 40 s on the large building, with nothing else done meanwhile (timed 2027-01-01, 52p).
                            var opened = EarlyResults.Names.ContainsKey(program.Key)
                                ? EarlyResults.Build(_model!, program, window.Link.Tables().Where(t => !t.Empty && Pack.Later(t) && NumericResults.CallFor(t.Name) is { } c && served.Contains(c)).Select(t => t.Name).Distinct(), comments, _startStamp ?? "", ranCombos.Keys)
                                : Pack.Build(window.Link, [], [], [], null, comments, by: "CSI ProMax Engine", modelStamp: _startStamp, quick: true, zip: false,
                                    onlyLater: true,
                                    later: t => Pack.Later(t) && NumericResults.CallFor(t.Name) is { } c && served.Contains(c));
                            lock (Gate)
                            {
                                _first = _made.Into(opened.Content); _more = null; shown = true; _early = null; back = opened;
                                Lines.Add($"The joint and member results are shown on the model {sinceResults.Elapsed.TotalSeconds:0} s after the results step began; they say so until they are proven against {program.Name}. The story, modal and design results follow.");
                            }
                            Say($"The joint and member results are shown; proving them against {program.Name}");
                            Cuts(numeric.YModel, program, kinds.Count > 0, folder);
                            if (early is { Copies: true } copies) _made.Afterwards(() => { copies.Dispose(); copies.Remove(); });
                            numeric.Prove(window.Link, first: true);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { lock (Gate) Lines.Add($"The results folder could not be written ({ex.Message}), so the joint and member tables are read as tables."); numeric = null; }
                    catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { lock (Gate) Lines.Add("The joint and member results could not be shown first, so they come with the rest: " + ex.Message); }
                }
            }
            if (need > 0)
            {
                Say("Reading the story, modal and design results first");
                try
                {
                    var watchFirst = System.Diagnostics.Stopwatch.StartNew();
                    // The joint and member tables read by numbers are named in it, so the Engine shows each load case as it
                    // comes into the results folder, while the rest are read (Ahmed 2026-12-02: "see things fast").
                    var first = Pack.Build(window.Link, [], [], [], null, comments, by: "CSI ProMax Engine", modelStamp: _startStamp,
                        later: !CheckLoss && copyName is not null && stamp is not null ? t => Pack.Later(t) && NumericResults.CallFor(t.Name) is not null : null,
                        buildCombos: CheckLoss ? null : ranCombos, quick: true);
                    try { Packs.PackLife.Write(packFile, pageFile, first.Zip, first.Content); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { lock (Gate) Lines.Add($"The first results could not be saved to {packFile}: {ex.Message}"); }
                    back = first;
                    lock (Gate)
                    {
                        _first = _made.Into(first.Content); _more = null; _early = null;
                        Lines.Add($"The first results are shown on the model ({first.Tables.Count} tables in {watchFirst.Elapsed.TotalSeconds:0} s: stories, modes, base reactions{(first.Tables.Any(DesignResults.IsDesignTable) ? ", design" : "")}).{(shown ? "" : " The joint and member tables follow.")}");
                    }
                }
                catch (Exception ex) when (ex is EtabsException or InvalidOperationException or IOException) { lock (Gate) Lines.Add("The first results could not be read on their own, so they come with the rest: " + ex.Message); }
                Say(readLater ? "Reading the other results; the joint and member results are read when you open them" : "Reading every other result table");
            }
            Pack.Built built;
            // A large model's joint and member results (Ahmed 2026-11-29 14:19: "ignore the combos as we're going to build
            // them and work for 2 screen get the results"): read for the load cases only, with the program's numeric results
            // calls, a load case at a time, by this window and a helper window, into a results folder beside the run copy.
            // Measured on his model: joints for all 111 load cases 55 s, shell forces 5 to 10 s a case, where the display
            // tables took minutes and refused the shells of 10 cases at once. The Engine shows them from that folder.
            HashSet<string> numericCalls = new(StringComparer.Ordinal);
            if (numeric is not null)
            {
                Say("Reading the joint and member results that are not worked out from the displacements");
                try
                {
                    numeric.Prove(window.Link, first: false);
                    foreach (var said in numeric.SolvedNotes) lock (Gate) { Lines.Add(said); if (said.Contains(" not proven", StringComparison.Ordinal)) _short.Add(said); }
                    numericCalls = numeric.Probe(window.Link, wantedCalls);
                    if (numeric.YNote is { } yNote) { lock (Gate) Lines.Add(yNote); Say(yNote); }
                    // Said now, not after the tables: a call that did not work is read as a table, which takes far longer.
                    foreach (var f in numeric.Failures) lock (Gate) Lines.Add("Not read by numbers (read as a table instead): " + f);
                    // The disk the results need against what is free, said before the long read (gap list 2026-12-02).
                    if (numeric.Space() is { } space) { lock (Gate) Lines.Add(space); Say(space); }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { lock (Gate) Lines.Add($"The results folder could not be written ({ex.Message}), so the joint and member tables are read as tables."); numeric = null; }
                numeric?.Helpers(helpers);
            }
            // The frame stresses are made from the frame forces once those are in (FrameStresses), or read after them when they can't be.
            bool ByNumbers(TableName t) => Pack.Later(t) && NumericResults.CallFor(t.Name) is { } c && numericCalls.Contains(c) || need > 0 && !CheckLoss && numericCalls.Contains("FrameForce") && FrameStresses.Is(t.Name);
            lock (Gate) Lines.Add(numericCalls.Count > 0
                ? "Joint and member results are read for the load cases only (the combinations are built from them later); the story, base, modal, pier and design results for every load case and combination."
                : "Joint and member results are read for the load cases only; the story, base, modal, pier and design results for every load case and combination.");
            // The helper window reads numeric results only; the tables are read by this window.
            // A large model's result tables are read for at most Pack.LargeMostTime; the rest are named in the pack (Ahmed
            // 2026-12-01, "it is 94 and still same thing").
            var budgetWas = Pack.ResultsBudget;
            if (need > 0 && !CheckLoss) Pack.ResultsBudget = Pack.LargeMostTime;
            var ownTables = need > 0 && !CheckLoss && numeric is not null && copyName is not null && DiaphragmTable.Can(window.Link, SolvedResults.Of(NumericResults.Folder(folder, copyName)));
            if (ownTables) Pack.Made = DiaphragmTable.Is;
            try { built = Pack.Build(window.Link, [], [], [], null, comments, by: "CSI ProMax Engine", instabilities: true, helpers: numeric is null ? helpers : null, zip: false, modelStamp: _startStamp, later: numericCalls.Count > 0 ? ByNumbers : readLater ? Pack.Later : null, envelopes: true, objectCasesOnly: need > 0 && !CheckLoss, buildCombos: need > 0 && !CheckLoss ? ranCombos : null, ran: need > 0 && !CheckLoss && _model!.Revision == _startRevision ? _model.Model : null); }
            // The large timed run of 2026-12-23: ETABS stopped answering near the end, and an hour's results were thrown away.
            catch (Exception ex) when (back is not null && !_cancel && ex is (EtabsException or InvalidOperationException))
            {
                built = back!.Zip.Length > 0 ? back : back with { Zip = Pack.ZipOf(back.Content) };
                lock (Gate) { Lines.Add($"The other result tables could not all be read, so the model keeps the results shown so far: {ex.Message}"); _short.Add("Only the first results were read: " + ex.Message); }
            }
            finally { oneRead?.Dispose(); Pack.Reading = null; Pack.Made = null; Pack.ResultsBudget = budgetWas; if (traceWas is null) Pack.TraceFile = null; }
            try { if (numeric is not null) { var said = new List<string>(); numericCalls = numeric.Finish(window.Link, said); lock (Gate) Lines.AddRange(said); } }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EtabsException or InvalidOperationException) { lock (Gate) Lines.Add($"The results folder could not be finished: {ex.Message}"); }
            finally { if (helpers is not null) { Say($"Closing the {helpers.Asked} helper window{(helpers.Asked == 1 ? "" : "s")}"); helpers.Dispose(); helpers = null; } }
            // Nothing dropped (Ahmed 2026-12-02, "without missing anything"): a result table the time limit ended is read
            // again for the load cases only, which the program gives fast; its combinations are built from them. The tables a
            // large model's program may not come back from wait until everything else is read and checked (2026-12-24: ETABS
            // did not come back from "Joint Displacements (Including Internal Mesh Joints)", and the checks after it were lost).
            void CutTables(bool slow)
            {
                try
                {
                    var again = ResultsCheck.ReadCutForCases(window.Link, built.Content, Say, slow, need > 0 && !CheckLoss ? ranCombos : null);
                    if (again.Count == 0) return;
                    built = built with { Tables = [.. built.Tables, .. again] };
                    lock (Gate) Lines.Add($"{again.Count} result tables the time limit ended were read for the load cases: {string.Join(", ", again.Take(8))}{(again.Count > 8 ? ", ..." : "")}.");
                }
                catch (Exception ex) when (!_cancel && ex is (EtabsException or InvalidOperationException)) { lock (Gate) Lines.Add("The result tables the time limit ended could not be read again: " + ex.Message); }
            }
            var comboLines = new List<string>();
            IReadOnlyList<TableName>? known = null;
            try
            {
                // Asked of the program afresh: the read session keeps the list of before the first results, when a design's tables may not be in it yet.
                (window.Link as ComEtabs)?.Forget();
                known = window.Link.Tables();
                var late = ResultsCheck.ReadLateDesigns(window.Link, built.Content, known, Say);
                if (late.Count > 0)
                {
                    built = built with { Tables = [.. built.Tables, .. late] };
                    lock (Gate) Lines.Add($"Read once more, because {program.Name} listed them only after the first results: {string.Join(", ", late)}.");
                }
                // Diaphragm Forces from the element forces, when a load case of each kind is the program's own (Ahmed 2026-12-31).
                if (ownTables)
                    try
                    {
                        var said = DiaphragmTable.Make(window.Link, built.Content, NumericResults.Folder(folder, copyName!), ranCombos, Say);
                        lock (Gate) { Lines.AddRange(said); _short.AddRange(said.Where(s => s.StartsWith("Not read: ", StringComparison.Ordinal))); }
                        if (built.Content["tables"]?[DiaphragmTable.Name] is not null) built = built with { Tables = [.. built.Tables, DiaphragmTable.Name] };
                    }
                    catch (Exception ex) when (!_cancel && ex is not OutOfMemoryException) { lock (Gate) Lines.Add($"{DiaphragmTable.Name} could not be made from the element forces, so it is read from {program.Name}: " + ex.Message); }
                CutTables(slow: false);
                if (need > 0 && !CheckLoss && ResultsCheck.ReadLeftCases(window.Link, built.Content, ranCombos, Say) is { Count: > 0 } more)
                    lock (Gate) Lines.Add($"Read on for the load cases there was no time for at first: {string.Join(", ", more)}.");
            }
            catch (Exception ex) when (known is null && !_cancel && ex is (EtabsException or InvalidOperationException)) { lock (Gate) Lines.Add("The list of result tables could not be read: " + ex.Message); }
            finally { envelopes.Dispose(); }
            // What came back against what the program holds, while it is still open: "results check.txt" beside the run copy.
            try
            {
                // The combinations the Engine builds from the load cases, checked against the program's own (Ahmed 2026-11-29: "100% the same").
                if (numeric is not null && copyName is not null && numericCalls.Count > 0)
                    try
                    {
                        Say("Checking the combinations built from the load cases against " + program.Name);
                        comboLines = Combos.Check(window.Link, NumericResults.Folder(folder, copyName), ranCombos, numericCalls, window.Link.Areas().FirstOrDefault(a => a.Kind is "floor" or "wall")?.Name ?? window.Link.Areas().FirstOrDefault()?.Name);
                        comboLines.AddRange(Combos.CheckTables(window.Link, built.Content, ranCombos, known));
                    }
                    catch (Exception ex) when (!_cancel && ex is not OutOfMemoryException) { lock (Gate) { Lines.Add("The combinations could not be checked: " + ex.Message); _short.Add("The combinations could not be checked: " + ex.Message); } }
                // The members' modes after them: ETABS did not come back from them on the large model, and the check above was lost (2026-12-23).
                if (numeric is not null && !_cancel)
                    try { var said = numeric.ProveModes(window.Link); lock (Gate) { Lines.AddRange(said); _short.AddRange(said.Where(s => s.Contains(" not proven", StringComparison.Ordinal))); } }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { lock (Gate) Lines.Add("The modes of the frames and shells could not be checked: " + ex.Message); }
                // The frame stresses of every load case from the frame forces, when a load case of the program's own is the same (2026-12-31).
                if (numeric is not null && copyName is not null && !_cancel)
                {
                    using var steps = PackTables.MultistepEnvelopes(window.Link, null);
                    var said = FrameStresses.Make(window.Link, built.Content, NumericResults.Folder(folder, copyName), numericCalls, Say, ranCombos);
                    foreach (var line in said) Trace(folder, line); // why a large model's are read in full after all (S1, 2027-01-01)
                    lock (Gate) { Lines.AddRange(said); _short.AddRange(said.Where(s => s.StartsWith("Not read: ", StringComparison.Ordinal))); }
                }
                // Joint Drifts and Joint Design Reactions from the joint results, when one load case of ETABS's own is the same (2026-12-24).
                if (numeric is not null && copyName is not null && !_cancel)
                    try
                    {
                        using var steps = PackTables.MultistepEnvelopes(window.Link, null);
                        var said = JointTables.Make(window.Link, built.Content, NumericResults.Folder(folder, copyName), numericCalls, Say, ranCombos);
                        lock (Gate) { Lines.AddRange(said); _short.AddRange(said.Where(s => s.StartsWith("Not read: ", StringComparison.Ordinal))); }
                    }
                    catch (Exception ex) when (!_cancel && ex is not OutOfMemoryException) { lock (Gate) Lines.Add("The joint tables could not be made from the joint results: " + ex.Message); }
                // The combinations of the two where the program gave them for its load cases only, as it does on a small model (2027-01-02).
                var without = new List<string>();
                if (copyName is not null && ranCombos is { Count: > 0 } && !_cancel)
                    try
                    {
                        using var steps = PackTables.MultistepEnvelopes(window.Link, null);
                        var said = JointTables.Combine(window.Link, built.Content, NumericResults.Folder(folder, copyName), ranCombos, Say);
                        without.AddRange(said.Where(s => s.StartsWith("Not read: ", StringComparison.Ordinal)).Select(s => s["Not read: ".Length..]));
                        lock (Gate) Lines.AddRange(said.Where(s => !s.StartsWith("Not read: ", StringComparison.Ordinal)));
                    }
                    catch (Exception ex) when (!_cancel && ex is not OutOfMemoryException) { without.Add("the combinations of the joint tables: " + ex.Message); }
                // The forces the beams, columns and braces are designed for, from the frame forces: the program itself takes many minutes for them (Ahmed 2027-01-01).
                if (numeric is not null && copyName is not null && !_cancel)
                    try
                    {
                        var said = DesignForces.Make(window.Link, built.Content, NumericResults.Folder(folder, copyName), numericCalls, _model!.Model, ranCombos);
                        lock (Gate) { Lines.AddRange(said); _short.AddRange(said.Where(s => s.StartsWith("Not read: ", StringComparison.Ordinal))); }
                    }
                    catch (Exception ex) when (!_cancel && ex is not OutOfMemoryException) { lock (Gate) Lines.Add("The forces of the designs could not be made from the frame forces: " + ex.Message); }
                if (!_cancel) using (PackTables.MultistepEnvelopes(window.Link, null)) CutTables(slow: true);
                var whole = ResultsCheck.Run(window.Link, built.Content, [.. numeric?.Missing ?? [], .. without], numeric?.Failures ?? [], numericCalls, known);
                whole.Lines.AddRange(comboLines);
                if (comboLines.Count(l => l.Contains(" differs from ", StringComparison.Ordinal)) is var differ && differ > 0) whole = whole with { Whole = false, Gaps = whole.Gaps + differ };
                lock (Gate) Lines.AddRange(comboLines);
                if (whole.Whole) lock (Gate) _short.AddRange(comboLines.Where(l => l.Contains(" not proven", StringComparison.Ordinal)));
                File.WriteAllText(Path.Combine(folder, ResultsCheck.FileName), string.Join(Environment.NewLine, whole.Lines) + Environment.NewLine);
                if (!whole.Whole) lock (Gate) _short.AddRange(whole.Lines.Skip(1).Where(l => !l.Contains(" is the same as ", StringComparison.Ordinal)));
                lock (Gate) Lines.Add(whole.Whole ? "Results check: every result the program holds came back." : $"Results check: {whole.Gaps} gaps, named in \"{ResultsCheck.FileName}\" beside the run copy: {string.Join("; ", whole.Lines.Skip(1).Take(4))}{(whole.Gaps > 4 ? "; ..." : "")}");
            }
            // The results are read by now: whatever goes wrong in checking them is said, and never throws them away (2026-12-23).
            catch (Exception ex) when (ex is not OutOfMemoryException) { lock (Gate) { Lines.AddRange(comboLines); Lines.Add("The results check could not be made: " + ex.Message); _short.AddRange((numeric?.Missing ?? []).Select(m => "Not read: " + m)); _short.Add("The results check could not be made: " + ex.Message); } }
            // A small model's tables hold the largest and smallest of a pushover or a history, as a large model's do, but only a large model's steps were kept
            // to be shown: after a Run of RS2U the forms offered no step of PUSHX or LMH (fault 29, 2027-01-02). Each is worked out when it is picked.
            var stepper = numeric is null && !CheckLoss && !_cancel && copyName is not null && stamp is not null ? Steps(mon, window.Link, program, folder, copyName, stamp, built.Content) : numeric;
            // Every step of a wind or seismic load of several, worked out from the result files (Ahmed 2026-12-31): after the check, as the program was asked for the largest and smallest only.
            if (stepper is not null && copyName is not null && !_cancel)
                try
                {
                    if (SolvedResults.Of(NumericResults.Folder(folder, copyName)) is { } worked && built.Content["tables"] is JsonObject read)
                    {
                        var said = StepRows.Add(_model!, program, worked, read, () => _cancel);
                        lock (Gate) { Lines.AddRange(said); _short.AddRange(said.Where(s => s.Contains(" are not shown in ", StringComparison.Ordinal))); }
                        var put = read.Select(t => t.Key).Where(n => n.EndsWith(PackTables.StepSuffix, StringComparison.Ordinal) && !built.Tables.Contains(n)).ToList();
                        if (put.Count > 0) built = built with { Tables = [.. built.Tables, .. put] };
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { lock (Gate) Lines.Add("The steps of the load cases of several could not be worked out: " + ex.Message); }
            // The steel connections are in the model the program saves and nowhere else: saved once all else is read, so nothing read above depends on it.
            // ETABS said it has nothing to design them for: there is none to wait for (the Run of W78r at the PC, 2027-01-02, waited 3 minutes and then warned).
            if (connections && window is ScratchProgram asked2 && asked2.Answered().Any(NoConnectionCombos))
            {
                connections = false;
                lock (Gate) Lines.Add($"{program.Name} has no design load combinations selected for the steel connection design, so there is no connection to show.");
            }
            if (connections && !_cancel)
                try
                {
                    Say("Saving the run copy to read the steel connection design");
                    // ETABS may name its working .$et here (SAP2000 its .$2k), which is no saved model: it was waited for 3 minutes and then given up (W78r and W78s at the PC, 2027-01-02).
                    var copy = CsiTools.ModelFileOf(window.Link.Info().File, program);
                    var before = File.GetLastWriteTimeUtc(copy);
                    StartNote(copy);
                    window.Link.Save();
                    // The program answers before the file is whole: waited for, or the run said "no connection" of a file that had them all (2026-12-31).
                    var held = ProgramFiles.ConnectionResults.ReadSaved(copy, before, TimeSpan.FromSeconds(10), ConnectionWait(copy), () => _cancel).Count;
                    if (held > 0) savedCopy = copy;
                    if (_cancel) { }
                    else if (held > 0 && Pack.AddConnectionsAfterRun(program, copy, built.Content) is { Count: > 0 } names) built = built with { Tables = [.. built.Tables, .. names] };
                    else lock (Gate) { Lines.Add(held > 0 ? $"The saved model holds {held} steel connections, but they could not be put with the results." : $"{program.Name} ran the steel connection design and its saved model holds no connection, so there is none to show."); if (held > 0) _short.Add("Not read: Steel Connection Design"); }
                }
                catch (Exception ex) when (ex is EtabsException or InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException) { lock (Gate) { Lines.Add("The steel connection design could not be read: " + ex.Message); Trace(folder, Lines[^1]); _short.Add("Not read: Steel Connection Design"); } }
            // The interaction surfaces of the concrete columns are in the model SAP2000 and ETABS save and nowhere else, as the connections are (ETABS's: F104, 2027-01-02).
            if (surfaces && !_cancel && (program.Key == CsiProgram.Sap2000.Key || built.Tables.Any(t => t.StartsWith("Concrete Column", StringComparison.OrdinalIgnoreCase))))
                try
                {
                    Say("Saving the run copy to read the columns' interaction surfaces");
                    var copy = CsiTools.ModelFileOf(window.Link.Info().File, program);
                    // Saved a moment ago for the connections, and whole: not saved again.
                    var before = savedCopy == copy ? DateTime.MinValue : File.GetLastWriteTimeUtc(copy);
                    if (savedCopy != copy) { StartNote(copy); window.Link.Save(); }
                    // An ETABS file is unpacked whole to be read, about ten times its size: a very large one is left (low memory, Ahmed 2027-01-02). // ETABS itself
                    if (program.Key == CsiProgram.Etabs.Key && new FileInfo(copy).Length > 40_000_000)
                        lock (Gate) Lines.Add($"The columns' interaction surfaces were not read: the saved model is {new FileInfo(copy).Length / 1e6:0} MB, too large to unpack beside the results.");
                    else Pack.AddSurfaces(ProgramFiles.SapInteraction.ReadSaved(copy, before, TimeSpan.FromMinutes(3), () => _cancel), built.Content);
                }
                catch (Exception ex) when (ex is EtabsException or InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException) { lock (Gate) { Lines.Add("The columns' interaction surfaces could not be read: " + ex.Message); Trace(folder, Lines[^1]); } }
            // Every element of a large model's shells, of which a few were checked so far: after all else is read, saved and made, as
            // ETABS did not come back from it for over 10 minutes once, and the tables asked of it next were lost (2027-01-01).
            back = null; // the first results, kept in case the rest could not be read: no longer needed (error 48)
            if (GC.GetGCMemoryInfo().TotalCommittedBytes >= 2L << 30)
            {
                Trace(folder, $"memory once the results are read: {Memory()}");
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false); // beside the work, so the window goes on answering
            }
            if (numeric is not null && !_cancel)
                try { var said = numeric.ProveWhole(window.Link); lock (Gate) { Lines.AddRange(said); _short.AddRange(said.Where(s => s.Contains(" is not ", StringComparison.Ordinal))); } }
                catch (Exception ex) when (ex is not OutOfMemoryException) { lock (Gate) Lines.Add("The shells could not be checked for every element: " + ex.Message); }
            var shownMeanwhile = false;
            void ShowMeanwhile()
            {
                shownMeanwhile = true;
                if (built.Content["tables"] is not JsonObject all || all.Sum(t => (long)((t.Value?["rows"] as JsonArray)?.Count ?? 0)) >= 200_000) return;
                var now = (JsonObject)built.Content.DeepClone();
                lock (Gate) { _first = now; _more = null; }
            }
            // Every combination of the concrete columns' design information, as SAP2000's form lists them (error 39, Ahmed 2027-01-02) and ETABS's (F92): designed one at a time in the run copy, so
            // after all else is read and saved. The results are shown meanwhile; a large model's were shown before.
            if (columnsToo && !_cancel && !CheckLoss && window.Link.Tables().FirstOrDefault(t => !t.Empty && (t.Name.StartsWith("Concrete Design", StringComparison.OrdinalIgnoreCase) && t.Name.Contains("Column Summary Data", StringComparison.OrdinalIgnoreCase)
                || t.Name.StartsWith("Concrete Column Design Summary", StringComparison.OrdinalIgnoreCase))) is { } columns)
                try
                {
                    ShowMeanwhile();
                    Say("Reading the concrete columns' design for each combination; the results are shown");
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var said = new List<string>();
                    if (Sap2000.SapColumnCombos.Read(window.Link, columns, TimeSpan.FromSeconds(program.Key == CsiProgram.Sap2000.Key ? 60 : 30), keepOpen, () => _cancel, said) is { } details) built.Content["details"] = details;
                    lock (Gate) Lines.AddRange(said);
                    Trace(folder, $"the concrete columns' design for each combination: {clock.Elapsed.TotalSeconds:0.0} s. {string.Join(" ", said)}");
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { lock (Gate) Lines.Add("The concrete columns' design for each combination could not be read, so their design information lists the governing ones: " + ex.Message); Trace(folder, Lines[^1]); }
            // The other sections of the steel members' auto select lists, designed by ETABS one after another: last, as it changes the run copy's design sections.
            if (lists && !_cancel && !keepOpen && !CheckLoss)
                try
                {
                    if (!shownMeanwhile) ShowMeanwhile();
                    Say("Reading the designs of the auto select lists' sections; the results are shown");
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var said = new List<string>();
                    if (Etabs.AutoListDesigns.Read(window.Link, TimeSpan.FromSeconds(30), () => _cancel, said) is { } more)
                    {
                        if (built.Content["details"] is not JsonObject with) built.Content["details"] = with = new JsonObject();
                        foreach (var (key, table) in more.ToList()) { more.Remove(key); with[key] = table; }
                    }
                    lock (Gate) Lines.AddRange(said);
                    Trace(folder, $"the designs of the auto select lists' sections: {clock.Elapsed.TotalSeconds:0.0} s. {string.Join(" ", said)}");
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { lock (Gate) Lines.Add("The designs of the auto select lists' sections could not be read, so Acceptable Designs lists the chosen one: " + ex.Message); Trace(folder, Lines[^1]); }
            // Packed once, when everything is in it: packed before the checks too, S1's was made twice, about 12 s each (2027-01-02).
            built = built with { Zip = Pack.ZipOf(built.Content) };
            try { Packs.PackLife.Write(packFile, pageFile, built.Zip, built.Content); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { lock (Gate) Lines.Add($"The review pack could not be saved to {packFile}: {ex.Message}"); packFile = ""; }
            lock (Gate)
            {
                _pack = built.Content; _packFile = packFile; _packPage = packFile.Length > 0 ? pageFile : ""; _packModel = _model; _packRevision = _startRevision; _packStamp = _startStamp; _packInput = _startInput; _packOpens = _startOpens; _packTurn++; _packOf = _model!.Opens == _startOpens ? _model.FilePath : _startFile;
                _heldAt = (Path.GetDirectoryName(ours) ?? folder, Path.GetFileNameWithoutExtension(ours) ?? "", _packTurn);
                Lines.Add($"{built.Tables.Count} tables read ({built.Frames} frames, {built.Areas} areas)" + (packFile.Length > 0 ? $"; review pack: {packFile}" + (comments.Count > 0 ? $" ({comments.Count} comments kept)" : "") : ""));
            }
            if (_model!.Opens == _startOpens) MarkFile(_model);
            // The results stay with the model's file only once the file holds the model that ran (EngineRun.Saved).
            if (packFile.Length > 0 && _model!.Unsaved)
                lock (Gate) Lines.Add("Save the model (File > Save) to keep these results with its file: opened again, it then shows them, locked.");
            if (built.Content["manifest"]?["deferred"] is JsonArray { Count: > 0 } later)
                lock (Gate) Lines.Add(numericCalls.Count > 0
                    ? $"{later.Count} joint and member result tables ({string.Join(", ", later.Take(4).Select(n => n?.ToString()))}{(later.Count > 4 ? ", ..." : "")}) are shown a load case at a time from the results kept beside the run copy, with no program open: {program.Name} is closed now and its licence freed."
                    : $"{later.Count} joint and member result tables ({string.Join(", ", later.Take(4).Select(n => n?.ToString()))}{(later.Count > 4 ? ", ..." : "")}) are read when you show them, a load case at a time, from the analysed copy: {program.Name} is closed now and its licence freed.");
            // Every value made from the files against the program's own, now that both are here.
            // This comparison is our own check: trouble in it is said and never ends the Run, whose results are all here (the PC's check, 2027-01-01).
            if (built.Content["tables"] is JsonObject owned)
                try { foreach (var line in _made.Against(owned, program)) { lock (Gate) Lines.Add(line + "."); Trace(folder, line); } }
                catch (Exception ex) { var line = $"The tables made from the files were not compared with {program.Name}'s own ({ex.Message})"; lock (Gate) Lines.Add(line + "."); Trace(folder, line); }
            var design = RunLog.DesignTrouble(built.Content["tables"] as JsonObject);
            mon.End("results", design.Count > 0 ? "warning" : "done", $"{built.Tables.Count} tables" + (design.Count > 0 ? "; the design has members to look at" : ""));
            // Ahmed 2026-11-27: the results come back complete. The field test checks it against the program, still open,
            // after the results step's time is taken (the check reads every table the program lists, empty ones too).
            if (CheckLoss)
            {
                List<string> lost;
                try { lost = Pack.Missing(window.Link, built.Content, [], []); }
                catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { lost = ["the check could not be made: " + ex.Message]; }
                lock (Gate) _lost = lost;
            }
            if (WhileOpen is { } probe)
            {
                JsonObject found;
                try { found = probe(window.Link); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { found = new JsonObject { ["error"] = ex.Message }; }
                lock (Gate) _probe = found;
            }
        }
        catch (OutOfMemoryException)
        {
            // 0.4.68 full test: a large model's results ran CSI ProMax out of memory on this thread, and the whole program
            // went down with it. The results are let go, the run is a failure that says so, and the program is closed below.
            lock (Gate) _pack = null;
            CsiProMax.Assistant.OutOfMemory.Free();
            Fail($"The results were too large for the memory CSI ProMax has: the run stopped while reading them ({Etabs.ComEtabs.LastRead}). {program.Name} is closed and its licence freed.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            tail.Read(mon);
            Fail(_cancel ? "Cancelled." : $"The run stopped: {ex.Message} {Failed(ctx)}");
        }
        finally
        {
            early?.Dispose();
            _made.Stop();
            lock (Gate) { _early = null; _more = null; }
            early?.Remove();
            // Helper windows a stopped run left are closed first.
            if (helpers is not null) try { helpers.Dispose(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
            // Closed at once, whatever happened: the licence is used only while the job runs. Unless Settings > Runs
            // says to keep it open (Ahmed 2026-11-27, for now): it is then shown with the analysed model, the engineer's
            // to look at, and closed before the next run. A cancelled or stopped run is always closed.
            if (window is ScratchProgram kept && keepOpen && !_cancel && kept.Reveal())
            {
                try { kept.PutBackPlugIns(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
                if (ours is not null) NoteLeft(ours);
                lock (Gate)
                {
                    _kept = kept; _keptName = program.Name; _keptOpen = true; _closed = false;
                    Lines.Add($"{program.Name} was left open with the analysed model (Settings > Runs: keep the program open after a run). It holds a licence until you close it; the next run closes it first.");
                }
                mon.Skip("close", $"{program.Name} was left open with the analysed model (Settings > Runs)");
            }
            else if (window is not null)
            {
                mon.Begin("close");
                Say($"Closing {program.Name}");
                var said = "";
                try { said = window.Close(); } catch (Exception ex) when (ex is not OutOfMemoryException) { said = ex.Message; }
                try { window.Dispose(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
                // Closing is a must (Ahmed 2026-11-27): the licence is free only once the program's process has ended,
                // so that is checked, never assumed from the window saying yes.
                var ended = Ended(window);
                if (ours is not null) NoteLeft(ours);
                lock (Gate)
                {
                    _closed = ended;
                    var why = said.Length > 0 ? " " + char.ToUpperInvariant(said[0]) + said[1..] + "." : "";
                    Lines.Add(ended ? $"{program.Name} was closed; its licence is free." + why : $"{program.Name} did not end after the job, so its licence may still be held." + why);
                    if (!ended && _error.Length == 0) _error = $"{program.Name} did not end after the job.{why}";
                }
                mon.End("close", ended ? "done" : "failed", ended ? "the licence is free" : said);
            }
            else { if (ours is not null) NoteLeft(ours); lock (Gate) _closed = true; mon.Skip("close", "the program was not started"); }
            watch.Dispose();
            tail.Read(mon);
            Notices(mon, window);
            lock (Gate) { _window = null; }
            mon.Report = Report(mon, program);
            mon.Finish();
            lock (Gate) { _running = false; _done = true; _phase = _error.Length > 0 ? (_cancel ? "Cancelled" : "Stopped") : "Done"; }
        }
    }

    /// <summary>
    /// The memory a large Run read its tables in, given back to Windows once it is over: the Engine still had 11.3 GB after a Run of S1
    /// (7,292 joints, a shell design of 144,648 rows; the PC's test, 2027-01-01). The trace says what was held before and what is really in use.
    /// </summary>
    /// <remarks>
    /// Called once <see cref="Work"/> has returned, never from inside it: .NET holds every table a method still running has read, so from its end nothing
    /// went back (23 GB after the large Run, error 48, 2027-01-02). The tables made from the files are let go here too, and the results are waited for
    /// until the window has taken them, as they are the largest part.
    /// </remarks>
    private static void GiveBack(string folder)
    {
        lock (Gate) if (!_running) _made = new();
        new Thread(() =>
        {
            try
            {
                for (var i = 0; i < 60; i++) { lock (Gate) if (_running || (_pack is null && _first is null)) break; Thread.Sleep(500); }
                if (GC.GetGCMemoryInfo().TotalCommittedBytes < 300L << 20) return;
                lock (Gate) if (_running) return; // another run has begun: its own end does this
                var before = Memory();
                CsiProMax.Assistant.OutOfMemory.Free();
                Trace(folder, $"memory after the Run: {before}; given back: {Memory()}");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
        }) { IsBackground = true, Name = "CSI ProMax memory after the run" }.Start();
    }

    /// <summary>What this program holds of the PC's memory, for the trace: its tables and the like after the last clearing, what .NET keeps for them, and all of it.</summary>
    private static string Memory()
    {
        var gc = GC.GetGCMemoryInfo();
        using var own = System.Diagnostics.Process.GetCurrentProcess();
        return $"{gc.HeapSizeBytes / 1048576.0:N0} MB in use, {gc.TotalCommittedBytes / 1048576.0:N0} MB held, {own.PrivateMemorySize64 / 1048576.0:N0} MB in all";
    }

    /// <summary>
    /// The instability check before the program is started (the pre-run checker, Analyze > Check Model for
    /// Instabilities): what it finds is in the monitor and the Run Report. False when the run must stop here (errors
    /// found and the Run form asked to stop on them): the program is then never started, so no licence is used.
    /// </summary>
    private static bool Check(RunMonitor mon, CsiProgram program, AnalysisModel? check, bool stopOnErrors)
    {
        if (check is null) return true;
        mon.Begin("check");
        Say("Checking the model for instabilities");
        try
        {
            var report = StabilityCheck.Run(check, new StabilityCheck.Options(MostFindings: 200));
            mon.Instabilities = StabilityTools.Json(report, program, modeler: true);
            var summary = mon.Instabilities["summary"]?.GetValue<string>() ?? "";
            lock (Gate) Lines.Add(summary);
            if (report.Errors > 0 && stopOnErrors)
            {
                mon.End("check", "failed", $"{report.Errors} error(s), {report.Warnings} warning(s)");
                Fail($"The instability check found {report.Errors} error(s) that would stop the analysis or make it unstable, so {program.Name} was not started (no licence was used). Fix them (Show on model), or press Run anyway.");
                return false;
            }
            mon.End("check", report.Errors + report.Warnings > 0 ? "warning" : "done", report.Errors + report.Warnings > 0 ? $"{report.Errors} error(s), {report.Warnings} warning(s)" : "no problems found");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { mon.End("check", "warning", "the check could not be made: " + ex.Message); }
        return true;
    }

    /// <summary>True when Cancel was pressed: the job stops here (the program, if started, is ended in the finally).</summary>
    private static bool Cancelled()
    {
        if (!_cancel) return false;
        Fail("Cancelled.");
        return true;
    }

    /// <summary>
    /// A large model's joint and member results made ready once the program has answered its analysis, while it designs
    /// (<see cref="EarlyResults"/>); null when they come the usual way: a small model.
    /// <paramref name="kept"/>: the analysis is an earlier Run's, so its files are whole already.
    /// </summary>
    private static EarlyResults? Early(RunMonitor mon, DateTime started, CsiProgram program, string folder, string? copyName, string? stamp, bool designing, bool kept = false)
    {
        if (copyName is null || stamp is null || CheckLoss || !EarlyResults.Names.ContainsKey(program.Key) || !YFromFiles()) return null;
        var model = _model!;
        try { if (Packs.PackHelpers.Wanted < 1 || Packs.PackHelpers.ForSize(model.Frames().Count, model.Areas().Count, model.Model.LoadCases.Count + model.Model.Combos.Count) < 1) return null; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
        var comments = Packs.PackLife.Comments(PackFiles(model).Item1);
        return new EarlyResults(() => kept || _answered && RunLog.Complete(mon.LogLines), started, model, program, folder, copyName, stamp, _startStamp ?? "", comments, pack =>
        {
            lock (Gate)
            {
                _early = (EarlyResults.Folder(folder, copyName), stamp);
                _made.Keep(pack);
                _first = pack; _more = null;
                Lines.Add(kept ? $"The joint and member results of the kept analysis are shown while {program.Name} designs: they are worked out from its result files and say that they are not proven yet."
                    : $"The joint and member results are shown {(DateTime.UtcNow - started).TotalSeconds:0} s after the analysis started, while {program.Name} is still busy: they are worked out from its result files and say that they are not proven yet.");
            }
            Cuts(Path.Combine(EarlyResults.Folder(folder, copyName), copyName + ScratchProgram.ModelExtension(program)), program, designing, folder);
        }, why => { lock (Gate) Lines.Add(why); }, designing, Put(_made, program, folder),
            // Before it answers: only ETABS's order of writing is known (seven large Runs, Ahmed 2027-01-01) // ETABS itself
            kept || program != CsiProgram.Etabs ? null : () => !_answered && RunLog.Complete(mon.LogLines));
    }

    /// <summary>What reads a run's joint and member results into the folder beside its copy, with what the model says of its load cases.</summary>
    private static NumericResults.Writer Numbers(RunMonitor mon, CsiProgram program, string folder, string copyName, string stamp, IReadOnlyList<string> cases)
    {
        var w = new NumericResults.Writer(NumericResults.Folder(folder, copyName), AnalysedStampOf(folder, copyName) ?? stamp, cases, what => mon.Progress("results", what), Path.Combine(folder, "results read trace.txt"));
        if (YFromFiles()) { w.YModel = Path.Combine(folder, copyName + ScratchProgram.ModelExtension(program)); if (_model?.Model is { } analysed) (w.Spectra, w.Histories, w.StepLoads, w.Bends) = (SolvedResults.SpectraOf(analysed), SolvedResults.TimesOf(analysed), SolvedResults.StepLoadsOf(analysed), SolvedResults.BendsOf(analysed)); }
        return w;
    }

    /// <summary>
    /// The steps of a small model's pushovers, histories and load cases of several, made ready beside its run copy and named in the pack ("steps"), so that the
    /// Engine's forms offer them as they do a large model's: worked out from the program's own result files when they are picked, and set against the program for a
    /// load case of each kind here. Null, and nothing said, for a model with no such load case.
    /// </summary>
    private static NumericResults.Writer? Steps(RunMonitor mon, ICsiLink link, CsiProgram program, string folder, string copyName, string stamp, JsonObject pack)
    {
        try
        {
            var file = Path.Combine(folder, copyName + ScratchProgram.ModelExtension(program));
            if (!YFromFiles() || pack["tables"] is not JsonObject read || pack["manifest"] is not JsonObject manifest) return null;
            var off = EtabsTools.CasesWithoutResults(link);
            var cases = NumericResults.Shown(link.LoadCases(), _model!.Model.LoadCases.Select(c => c.Name)).Where(c => !off.Contains(c)).ToList();
            if (cases.Count == 0 || !SolvedResults.Several(file, cases)) return null;
            var held = read.Select(t => t.Key).Where(n => NumericResults.CallFor(n) is not null).ToList();
            if (held.Count == 0) return null;
            Say("Making the steps of the pushovers and histories ready to show");
            var w = Numbers(mon, program, folder, copyName, stamp, cases);
            var served = w.Fast(link, held.Select(n => NumericResults.CallFor(n)!));
            if (served.Count > 0) w.Prove(link, first: false);
            var said = new List<string>();
            var ready = w.Finish(link, said);
            foreach (var line in w.SolvedNotes.Concat(said)) Trace(folder, line);
            var tables = held.Where(n => ready.Contains(NumericResults.CallFor(n)!)).ToList();
            // A load case whose rows are every step already, as the model's own table options ask, keeps them as they are.
            var own = tables.SelectMany(n => WithSteps(read[n] as JsonObject)).ToHashSet(StringComparer.Ordinal);
            var steps = new JsonObject();
            foreach (var n in tables)
                foreach (var (c, s) in NumericResults.StepsIn(NumericResults.Folder(folder, copyName), cases.Where(c => !own.Contains(c)), [n]))
                    if (!steps.ContainsKey(c)) steps[c] = s!.DeepClone();
            if (steps.Count == 0) return w;
            manifest["steps"] = new JsonObject { ["tables"] = new JsonArray(tables.Select(n => (JsonNode)n).ToArray()), ["cases"] = steps };
            lock (Gate) Lines.Add($"Each step of {string.Join(", ", steps.Select(s => s.Key).Take(6))}{(steps.Count > 6 ? ", ..." : "")} can be picked in the result forms: it is worked out from {program.Name}'s result files when it is shown.");
            return w;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { lock (Gate) Lines.Add("The steps of the pushovers and histories could not be made ready, so their largest and smallest values are shown: " + ex.Message); return null; }
    }

    /// <summary>The load cases a table of the pack has row by row for each step.</summary>
    private static IEnumerable<string> WithSteps(JsonObject? t)
    {
        if (t?["fields"] is not JsonArray fields || t["rows"] is not JsonArray rows) return [];
        var f = fields.Select(x => x?.ToString() ?? "").ToList();
        int type = f.IndexOf("StepType"), of = f.IndexOf("OutputCase");
        return type < 0 || of < 0 ? [] : PackRows.Each(rows).Where(r => r.Length > Math.Max(type, of) && r[type] is var s && (s.StartsWith("Step", StringComparison.OrdinalIgnoreCase) || s == "Time")).Select(r => r[of]).Distinct();
    }

    /// <summary>The pier, spandrel, wall and story forces made from the result files beside whatever comes next, and put with the results on the model (Ahmed 2026-12-31).</summary>
    private static void Cuts(string? files, CsiProgram program, bool designing, string folder)
    {
        if (files is null || CheckLoss) return;
        var made = _made;
        made.Cuts(files, _model!, program, designing, Put(made, program, folder), why => { lock (Gate) Lines.Add(why); });
    }

    /// <summary>What puts tables made from the result files with the results on the model.</summary>
    private static Action<List<(string Name, TableData Data)>, TimeSpan> Put(MadeTables made, CsiProgram program, string folder) => (tables, took) =>
    {
        var rows = tables.Sum(t => t.Data.Rows.Count);
        lock (Gate)
        {
            if (made != _made) return; // another run has begun
            if (made.Add(tables, MadeTables.Said(program)) is { } more) With(more);
            Lines.Add($"{string.Join(", ", tables.Select(t => t.Name))} are shown, made from the result files in {took.TotalSeconds:0} s ({rows:N0} rows); {program.Name}'s own tables take their place when they are read.");
        }
        Trace(folder, $"made from the files: {string.Join(", ", tables.Select(t => $"{t.Name} {t.Data.Rows.Count} rows"))} in {took.TotalMilliseconds:0} ms");
    };

    /// <summary>Puts tables with what the page shows, or is about to take: a pack it has not taken yet, or others that wait for it. Within <see cref="Gate"/>.</summary>
    private static void With(JsonObject more)
    {
        var waiting = _first is null ? _more : _first["tables"] as JsonObject;
        if (waiting is null) { _more = more; return; }
        foreach (var (name, t) in more.ToList()) { more.Remove(name); waiting[name] = t; }
    }

    /// <summary>The design's tables read before any other, and put with the results on the model as they come (<see cref="Pack.DesignFirst"/>).</summary>
    private static void DesignFirst(ICsiLink link, CsiProgram program)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Say("Reading the design results first");
        try
        {
            foreach (var tables in Pack.DesignFirst(link, () => _cancel))
                lock (Gate)
                {
                    if (_made.Own(tables) is { } more) With(more);
                    Lines.Add($"{program.Name}'s design results are read, {tables.Count} tables {watch.Elapsed.TotalSeconds:0} s after the results step began: {string.Join(", ", tables.Select(t => t.Name))}.");
                }
        }
        catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { lock (Gate) Lines.Add("The design results could not be read first, so they come with the others: " + ex.Message); }
    }

    /// <summary>A line in the run's "results read trace.txt".</summary>
    private static void Trace(string folder, string line)
    {
        try { File.AppendAllText(Path.Combine(folder, "results read trace.txt"), line + Environment.NewLine); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The program has answered the analysis: its result files may be read beside it (<see cref="Early"/>).</summary>
    private static volatile bool _answered;

    /// <summary>
    /// Whether a program that answered the analysis with an error still gives results; null when it does, else what to say.
    /// The large check of 2026-12-30: ETABS 23.2 answered 1, called every load case finished and the model locked, gave no
    /// row of any joint, wrote "Handle not found" in its log through the designs, and crashed at the first frame forces an
    /// hour later. The model is then saved and opened again, which has the program open its own result files anew; without
    /// results even so the Run stops there, before a design is made from nothing.
    /// </summary>
    internal static string? ResultsHeld(ICsiLink link, IReadOnlyList<string> cases, string modelPath, Action<string> say)
    {
        bool Gives()
        {
            foreach (var c in cases.Take(3))
                try { if (NumericResults.Call(link, "JointDispl", c).Rows > 0) return true; }
                catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { }
            return false;
        }
        if (cases.Count == 0 || Gives()) return null;
        var name = link.Program.Name;
        var no = $"{name} finished the analysis but answered with an error, and gives no results for it";
        if (modelPath.Length == 0) return no + ". Run it again.";
        say($"{name} gives no results after its analysis: its copy is saved and opened again");
        try
        {
            link.Save();
            CsiTools.OpenFile(link, "open the analysed copy again", modelPath);
            if (link.Info().Locked && Gives()) return null;
        }
        catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { return $"{no}, also after its copy was opened again ({ex.Message}). Run it again."; }
        return no + ", also after its copy was saved and opened again. Run it again.";
    }

    /// <summary>The program's analysis log read as it grows.</summary>
    private sealed class LogTail
    {
        private readonly object _gate = new();
        private long _offset;
        private string _partial = "";
        public string File { get; set; } = "";

        /// <summary>From the end of what is there now: the log an earlier run wrote is not this one's.</summary>
        public void Restart()
        {
            lock (_gate)
            {
                _partial = "";
                try { _offset = File.Length > 0 && System.IO.File.Exists(File) ? new FileInfo(File).Length : 0; } catch (IOException) { _offset = 0; }
            }
        }

        public void Read(RunMonitor mon)
        {
            List<string> lines;
            lock (_gate)
            {
                if (File.Length == 0) return;
                // The program may start a log of another case of the name (ETABS writes MODEL.LOG; SAP2000 MODEL.LOG or .OUT).
                if (!System.IO.File.Exists(File) && RunLog.FileOf(mon.ModelFile) is { Length: > 0 } other && System.IO.File.Exists(other)) { File = other; mon.LogFile = other; _offset = 0; }
                lines = RunLog.Tail(File, ref _offset, ref _partial);
            }
            if (lines.Count > 0) mon.Log(lines);
        }
    }

    private static int _seenNotices;

    /// <summary>One look of the monitor: new log lines, the boxes answered, and a box the program waits on.</summary>
    private static int _watching;

    /// <summary>The program's windows are looked at every this many seconds; its log is read every second.</summary>
    internal const int LookEvery = 3;
    private static int _looks = -1;

    /// <summary>Tells the run's program and the processes it started not to be slowed by Windows, and says which, once each.</summary>
    private static void FullSpeedLines(int processId)
    {
        var told = CsiProMax.Assistant.Field.FullSpeed.Tree(processId);
        if (told.Count > 0) lock (Gate) Lines.Add($"Running at full speed and above-normal priority, not slowed by Windows while in the background: {string.Join(", ", told)}.");
    }

    private static void Watch(RunMonitor mon, LogTail tail)
    {
        // One look at a time: a look held by a slow window must not pile up behind the timer.
        if (Interlocked.Exchange(ref _watching, 1) == 1) return;
        try
        {
            tail.Read(mon);
            IScratchWindow? window;
            lock (Gate) window = _window;
            Notices(mon, window);
            if (window is not ScratchProgram sp) { mon.Wait(""); return; }
            // The solver is a process of its own, started when the analysis starts: it is told to run at full speed as it appears.
            FullSpeedLines(sp.ProcessId);
            // The program's windows are looked at every few seconds, not every second: each look is answered on the
            // program's own thread, which is busy building and running the analysis (0.4.77, Ahmed's real model).
            if (++_looks % LookEvery != 0) return;
            // What the program's own run window shows (ETABS's "Analyzing" window and its log box), and the windows it
            // has open: the Engine's run window shows them live (Ahmed 2026-11-28: "it is important to see what is happening").
            if (sp.RunWindow() is { } screen) mon.Screen(screen.Title, screen.Lines);
            mon.Status(sp.StatusText());
            var open = sp.OpenWindows();
            mon.Windows(open.Count == 0 ? "" : string.Join(" | ", open));
            var quiet = (DateTime.Now - mon.LastHeard).TotalSeconds;
            if (quiet < 30 || !sp.Asks()) { mon.Wait(""); return; }
            // Quiet for half a minute: what the program shows is said, so a box nobody answered is never a silent wait.
            mon.Wait(open.Count == 0 ? "" : open.Any(t => t.Contains("licen", StringComparison.OrdinalIgnoreCase))
                ? $"{mon.Program} is showing a licence message: " + string.Join(" | ", open) + ". Press Show program window and answer it there."
                : $"{mon.Program} has written nothing for {quiet:0} s. Its open windows: " + string.Join(" | ", open) + ". If one waits for an answer, press Show program window.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* the next look tries again */ }
        finally { Volatile.Write(ref _watching, 0); }
    }

    private static void Notices(RunMonitor mon, IScratchWindow? window)
    {
        if (window is not ScratchProgram sp) return;
        var all = sp.Answered();
        lock (Gate)
        {
            if (all.Count < _seenNotices) _seenNotices = 0;
            foreach (var n in all.Skip(_seenNotices)) { mon.Notice(n); Lines.Add($"{mon.Program} showed a box, answered by the run: {n}"); }
            _seenNotices = all.Count;
        }
    }

    /// <summary>
    /// The Run Report: whether the job finished, the step it stopped at, what the program said (its log, its boxes) in
    /// plain words with what to do, the instability check's findings, the design's members that do not pass, and the
    /// files to open. Made for every job, so a run that finished with warnings says so too.
    /// </summary>
    internal static JsonObject Report(RunMonitor mon, CsiProgram program)
    {
        string error;
        lock (Gate) error = _error;
        var steps = mon.All;
        var failed = steps.FirstOrDefault(s => s.State == "failed");
        var trouble = RunLog.Trouble(mon.LogLines);
        if (!mon.Cancelled && RunLog.Plain(error) is { } plain && !trouble.Any(t => t?["kind"]?.GetValue<string>() == plain["kind"]?.GetValue<string>())) trouble.Insert(0, plain);
        List<string> missing;
        lock (Gate) missing = [.. _short];
        if (!mon.Cancelled && error.Length == 0 && ResultsMissing(missing, program.Name) is { } few) trouble.Add(few);
        JsonArray design;
        lock (Gate) design = RunLog.DesignTrouble((_pack ?? new JsonObject())["tables"] as JsonObject);
        var inst = mon.Instabilities;
        var instErrors = inst?["errors"]?.GetValue<int>() ?? 0;
        var instWarnings = inst?["warnings"]?.GetValue<int>() ?? 0;
        var ok = error.Length == 0;
        var warn = trouble.Count > 0 || design.Count > 0 || instErrors + instWarnings > 0 || mon.Notices.Count > 0;
        var headline = mon.Cancelled ? $"Cancelled. {program.Name} was ended without saving; your model is as it was."
            : !ok ? $"The run stopped at \"{failed?.Name ?? "the run"}\"."
            : warn ? $"The run finished in {program.Name}, with things to look at below."
            : $"The run finished in {program.Name} with no warnings.";
        var report = new JsonObject
        {
            ["ok"] = ok, ["cancelled"] = mon.Cancelled, ["headline"] = headline, ["error"] = error,
            ["step"] = failed?.Name ?? "", ["program"] = program.Name,
            ["trouble"] = trouble, ["design"] = design, ["notices"] = new JsonArray(mon.Notices.Select(n => (JsonNode)n).ToArray()),
            ["log_file"] = mon.LogFile, ["model_file"] = mon.ModelFile,
            ["can_open"] = mon.ModelFile.Length > 0 && File.Exists(mon.ModelFile),
            ["log_tail"] = new JsonArray(mon.LogLines.TakeLast(60).Select(l => (JsonNode)l).ToArray()),
        };
        if (inst is not null && instErrors + instWarnings > 0) report["instabilities"] = inst.DeepClone();
        return report;
    }

    /// <summary>
    /// The Run Report's entry for results that did not come back or were not proven; null when there is none. The large
    /// timed run of 2026-12-23 said "no warnings" with five results missing and its check not made.
    /// </summary>
    internal static JsonObject? ResultsMissing(IReadOnlyList<string> said, string program) => said.Count == 0 ? null : new JsonObject
    {
        ["kind"] = "results", ["level"] = "warning", ["meaning"] = "Some results were not read, or could not be checked",
        ["said"] = new JsonArray(said.Take(6).Select(s => (JsonNode)(s.Length > 300 ? s[..300] + "..." : s)).Append(said.Count > 6 ? (JsonNode)$"... and {said.Count - 6} more, in the run's lines" : null).Where(n => n is not null).ToArray()),
        ["objects"] = new JsonArray(),
        ["todo"] = $"Run again without changing the model: the finished analysis is kept, so {program} only reads what is missing. Until then, look at these results in {program} itself.",
    };

    /// <summary>The Run Monitor's Cancel: the job stops, and the program it started is ended at once (its licence freed).</summary>
    public static JsonObject Cancel()
    {
        IScratchWindow? window;
        RunMonitor? mon;
        lock (Gate)
        {
            if (_waiting is { } wait && !_running)
            {
                StopWaiting(wait, "Cancelled while it waited for its turn. Nothing was started.", cancelled: true);
                return new JsonObject { ["ok"] = true, ["said"] = "the Run left the line, nothing was started" };
            }
            if (!_running) return new JsonObject { ["ok"] = false, ["error"] = "No run is going." };
            _cancel = true; window = _window; mon = _mon;
        }
        mon?.Stop("cancelled", cancelled: true);
        var said = window is ScratchProgram sp ? sp.Kill() : $"{mon?.Program ?? "The program"} is not open yet; the run stops as soon as it answers, and it is ended then";
        lock (Gate) Lines.Add("Cancel pressed: " + said + ".");
        return new JsonObject { ["ok"] = true, ["said"] = said };
    }

    /// <summary>The Run Monitor's Show program window: the hidden program comes on the screen, to read and answer a box there.</summary>
    public static JsonObject ShowProgram()
    {
        IScratchWindow? window;
        lock (Gate) window = _window;
        if (window is not ScratchProgram sp) return new JsonObject { ["ok"] = false, ["error"] = "The program of the run is not open." };
        var shown = sp.Show();
        return shown ? new JsonObject { ["ok"] = true, ["said"] = $"{_program} is on the screen. Answer what it shows there; the run carries on (and closes it after the job)." }
            : new JsonObject { ["ok"] = false, ["error"] = $"{_program} did not come on the screen: it may be held by a box. Look for its window on the taskbar." };
    }

    /// <summary>
    /// The Run Report's Open in the program: a copy of the model as the job ran it (its results files too) opens in the
    /// real program, visible, to inspect what it says. A copy, so nothing done there changes the run's own files.
    /// </summary>
    public static JsonObject OpenInProgram(Func<CsiProgram, string>? apiFile = null)
    {
        RunMonitor? mon;
        lock (Gate) { if (_running) return new JsonObject { ["ok"] = false, ["error"] = "The run is still going: wait for it, or Cancel it first." }; mon = _mon; }
        if (mon is null || mon.ModelFile.Length == 0 || !File.Exists(mon.ModelFile)) return new JsonObject { ["ok"] = false, ["error"] = "The run left no model file to open." };
        var program = CsiProgram.All.FirstOrDefault(p => p.Name == mon.Program) ?? CsiProgram.Etabs;
        var api = (apiFile ?? (p => EtabsApi.FindApiFile(p)))(program);
        var exe = Path.Combine(Path.GetDirectoryName(api) ?? "", program.ProcessName + ".exe");
        if (!File.Exists(exe)) return new JsonObject { ["ok"] = false, ["error"] = $"{program.Name} was not found on this PC ({exe})." };
        string copy;
        try { copy = CopyForInspection(mon.ModelFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new JsonObject { ["ok"] = false, ["error"] = "The model could not be copied to open: " + ex.Message }; }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "\"" + copy + "\"") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(copy)! }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return new JsonObject { ["ok"] = false, ["error"] = $"{program.Name} could not be started: {ex.Message}" }; }
        return new JsonObject { ["ok"] = true, ["file"] = copy, ["said"] = $"{program.Name} is opening a copy of the model as it ran ({copy}). It is yours to look at; the run's own files are not touched." };
    }

    /// <summary>The model file and its sidecar files (same name, any extension: results, log) copied into "inspect HHmmss" beside them.</summary>
    internal static string CopyForInspection(string modelFile)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(modelFile))!;
        var stem = Path.GetFileNameWithoutExtension(modelFile);
        var to = Path.Combine(dir, "inspect " + DateTime.Now.ToString("HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(to);
        foreach (var f in Directory.EnumerateFiles(dir, stem + ".*"))
            File.Copy(f, Path.Combine(to, Path.GetFileName(f)), overwrite: true);
        return Path.Combine(to, Path.GetFileName(modelFile));
    }

    /// <summary>The Run Report's Open run folder: Windows Explorer on the run's folder, the model file picked.</summary>
    public static JsonObject OpenFolder()
    {
        RunMonitor? mon;
        lock (Gate) mon = _mon;
        var file = mon?.ModelFile ?? "";
        if (file.Length == 0) return new JsonObject { ["ok"] = false, ["error"] = "No run yet." };
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", File.Exists(file) ? $"/select,\"{file}\"" : $"\"{Path.GetDirectoryName(file)}\"") { UseShellExecute = false }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return new JsonObject { ["ok"] = false, ["error"] = ex.Message }; }
        return new JsonObject { ["ok"] = true };
    }

    // ---- Results read when they are shown (Pack.Later) ----
    private static IScratchWindow? _later;
    private static string _laterFile = "", _laterName = "";
    private static Timer? _laterIdle;

    /// <summary>How long the program opened for tables read later stays open after the last one, for the next case shown.</summary>
    public static TimeSpan LaterIdle { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Tables read when they are shown (a large model's joint and member results, Pack.Later), for the load cases and
    /// combinations asked: the program opens the run's analysed copy (kept locked with its results, so no analysis
    /// runs), minimised, reads them, and is closed again <see cref="LaterIdle"/> after the last read, freeing its
    /// licence. Only for the model whose results are shown now (the run's pack is of it as it is). Waits for the read.
    /// </summary>
    internal static JsonObject Later(OfflineEtabs model, IReadOnlyList<string> names, IReadOnlyList<string> cases, bool keptOnly = false, NumericResults.Columns? columns = null)
    {
        static JsonObject No(string why) => new() { ["ok"] = false, ["error"] = why };
        if (names.Count == 0) return No("No table was asked for.");
        var program = ProgramOf(model);
        // While this model's run is reading them, the load cases already in the results folder are shown (Ahmed
        // 2026-12-02: "see things fast"); nothing else is read until the run is done.
        bool live;
        lock (Gate)
        {
            live = _running && ReferenceEquals(_model, model) && _startRevision == model.Revision;
            if (_running && !live) return No($"A run in {_program} is going: these results come once it is done.");
            // Read ahead of being shown (Ahmed 2026-12-31): never while the run itself is reading.
            // While the program designs, what its files gave is ready (_early), so a result picked then shows at once (Ahmed 2027-01-01).
            if (live && keptOnly && _early is null) return new() { ["ok"] = false, ["ahead"] = false, ["error"] = "The run is still reading: nothing is read ahead now." };
            if (!live && (!ReferenceEquals(_packModel, model) || _packRevision != model.Revision || _packFile.Length == 0))
                return No("The model has no results now: run it (Analyze > Run) to read these tables.");
        }
        var (folder, copyName) = live ? (RunFolder(model), ScratchProgram.RunCopyName(RunName(model))) : RunPlace(model);
        var copy = Path.Combine(folder, copyName + ScratchProgram.ModelExtension(program));
        // The program is still busy after its analysis (or designs): the results worked out from its files meanwhile.
        (string Folder, string Stamp)? early;
        lock (Gate) early = live ? _early : null;
        if (early is { } first && NumericResults.Index(EarlyResults.Results(first.Folder)) is { } soon && Kept(EarlyResults.Results(first.Folder), first.Stamp, soon.Cases) is { } shown) return shown;
        // The run read them into the results folder beside the run copy (NumericResults): shown from there, no program opened.
        if (AnalysedStampOf(folder, copyName) is { } analysed && NumericResults.Index(NumericResults.Folder(folder, copyName)) is { } kept && kept.Stamp == analysed
            && Kept(NumericResults.Folder(folder, copyName), analysed, kept.Cases) is { } given) return given;
        // What a results folder has of the tables asked; null when it has them not.
        JsonObject? Kept(string from, string stamp, List<string> every)
        {
            // never shown: an older version read them while the program's numbers were a thousand times too small or too large (2027-01-01)
            if (!live && NumericResults.Thousandth(from, model.Frames().Select(f => Math.Sqrt((f.X2 - f.X1) * (f.X2 - f.X1) + (f.Y2 - f.Y1) * (f.Y2 - f.Y1) + (f.Z2 - f.Z1) * (f.Z2 - f.Z1))).DefaultIfEmpty(0).Max()))
                return No($"These results were read by an earlier version of CSI ProMax while {program.Name} gave them in the wrong units, a thousand times too small or too large, so they are not shown. Run the model again (Analyze > Run): the finished analysis is kept, only the results are read again.");
            // The combinations are built from the load cases (Ahmed 2026-11-29), as the model defines them, or as the program had them after its designs.
            var defs = Combos.Kept(folder, copyName, stamp, model.Model) ?? Combos.Mark(Combos.Of(model.Model.Combos), model.Model);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var notes = new List<string>();
            JsonObject? tables;
            var served = new List<string>();
            try { tables = NumericResults.Tables(from, stamp, names, cases.Count > 0 ? cases : every, notes, served, defs, text: true, reading: live, columns: columns); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException) { return No($"The results kept beside the run copy could not be read: {ex.Message}"); }
            // None of the load cases asked is in the folder (yet): the Viewer says why and asks again when it is shown again.
            if (tables is not null && served.Count == 0 && notes.Count > 0) return No(notes[0]);
            if (tables is not null)
                return new JsonObject
                {
                    // Only the load cases given: one still being read is asked for again when it is shown again.
                    ["ok"] = true, ["tables"] = tables, ["cases"] = new JsonArray(served.Select(c => (JsonNode)c).ToArray()),
                    // how many modes a modal case has: a large model's shells come for the first ones, and the others when picked
                    ["modes"] = NumericResults.ModesIn(from, served),
                    // and how many steps a wind of several directions has: each is read when it is picked
                    ["steps"] = NumericResults.StepsIn(from, served, names),
                    ["notes"] = new JsonArray(notes.Select(n => (JsonNode)n).ToArray()), ["seconds"] = Math.Round(watch.Elapsed.TotalSeconds, 1),
                };
            return null;
        }
        if (live) return No("These results are still being read by the run: they are shown once it has them.");
        // Read ahead: only what is kept beside the run copy, so no program and no licence is taken for it.
        if (keptOnly) return new() { ["ok"] = false, ["ahead"] = false, ["error"] = "These results are not kept beside the run copy: they are read when they are shown." };
        if (!File.Exists(copy) || AnalysedStampOf(folder, copyName) is null)
            return No($"The analysed copy of the model ({Path.GetFileName(copy)}) is no longer in {folder}: run the model again to read these tables.");
        if (SavedSince(copy) is true && !ReadingFrom(copy)) return No($"Someone saved {Path.GetFileName(copy)} after the run, so it may no longer be this model: run the model again to read these tables. The saved file is then kept under another name.");
        var done = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try { done.SetResult(LaterWork(program, model, folder, copyName, copy, names, cases)); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { done.TrySetResult(No($"The tables could not be read: {ex.Message}")); }
            catch (OutOfMemoryException) { CsiProMax.Assistant.OutOfMemory.Free(); done.TrySetResult(No("The tables were too large for the memory CSI ProMax has: show fewer load cases at a time.")); }
        });
        return done.Task.GetAwaiter().GetResult();
    }

    /// <summary>True while the window opened for tables read later holds this copy.</summary>
    private static bool ReadingFrom(string copy) { lock (Gate) return _later is not null && string.Equals(_laterFile, copy, StringComparison.OrdinalIgnoreCase); }

    private static (string Stamp, SolvedResults Solved)? _cut;

    /// <summary>
    /// The forces of a response spectrum at a cut drawn on a view, each side: {"cut": {case, a, b, up, at, angle, kinds}} of the page's Section Cut Forces form.
    /// Its members' largest values do not add up along a line, so each mode is added up at the cut first and the modes then put together as the load case does,
    /// from the run's own files, as for a cut defined in the model (<see cref="EarlyCuts"/>; ETABS's own numbers in RS9B). Refused until 0.5.2 (gaps.md, line 86).
    /// </summary>
    internal static JsonObject DrawnCut(OfflineEtabs model, System.Text.Json.JsonElement asked)
    {
        double[] Three(string key) => asked.TryGetProperty(key, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Array && v.GetArrayLength() == 3 ? [.. v.EnumerateArray().Select(x => x.GetDouble())] : throw new ArgumentException($"{key} is a place of three numbers.");
        return OfRun(model, (solved, program) =>
        {
            var name = asked.GetProperty("case").GetString() ?? "";
            return EarlyCuts.Spectrum(solved, model, program, name, Three("a"), Three("b"), Three("up"), Three("at"), asked.GetProperty("angle").GetDouble(),
                    asked.TryGetProperty("kinds", out var k) && k.ValueKind == System.Text.Json.JsonValueKind.Array ? k.EnumerateArray().Select(x => x.GetString() ?? "").ToHashSet(StringComparer.Ordinal) : null);
        });
    }

    /// <summary>
    /// How stiff each member was in the analysis, E x I33 and E x I22 with their modifiers in the units shown: {"ok", "ei": {member's unique name: [3-3, 2-2]}}. The deformed
    /// shape bends a member by its moments with it, as ETABS draws it. From the run's own files, so a member with an auto select list or a library's size has
    /// the section the program analysed it with (the small models AS0 to AS4, Ahmed's PC, 2027-01-01). A member whose section changes along it is left out.
    /// </summary>
    internal static JsonObject Bending(OfflineEtabs model) => OfRun(model, (solved, program) =>
        new() { ["ok"] = true, ["ei"] = new JsonObject(BendingOf(solved.Members, program == CsiProgram.Sap2000, solved.ForceScale * solved.LengthScale * solved.LengthScale).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)new JsonArray(x.Value.Three, x.Value.Two)))) });

    /// <summary>The same from the members themselves, times <paramref name="unit"/>.</summary>
    internal static Dictionary<string, (double Three, double Two)> BendingOf(CsiProMax.ProgramFiles.SolvedMembers members, bool numbered, double unit)
    {
        var of = SolvedResults.ObjectsOf(members.Frames.Select(f => f.Frame.Name).ToList(), always: numbered);
        Dictionary<string, (double, double)> all = new(StringComparer.Ordinal); HashSet<string> uneven = new(StringComparer.Ordinal);
        for (var k = 0; k < of.Length; k++)
        {
            var f = members.Frames[k].Frame;
            if (f.Section < 0 || f.Section >= members.Sections.Count || !f.Even) { uneven.Add(of[k]); continue; }
            var s = members.Sections[f.Section];
            if (s.Material < 0 || s.Material >= members.Materials.Count) { uneven.Add(of[k]); continue; }
            double e = members.Materials[s.Material].E * unit, by2 = f.Modifiers is { Length: > 5 } m ? m[4] : 1, by3 = f.Modifiers is { Length: > 5 } n ? n[5] : 1;
            var own = (e * s.I33 * by3, e * s.I22 * by2);
            if (!(own.Item1 > 0) || all.TryGetValue(of[k], out var had) && had != own) uneven.Add(of[k]); else all[of[k]] = own;
        }
        foreach (var n in uneven) all.Remove(n);
        return all;
    }

    /// <summary>What is read straight from the files of the run on the model, or why it can't be.</summary>
    private static JsonObject OfRun(OfflineEtabs model, Func<SolvedResults, CsiProgram, JsonObject> read)
    {
        static JsonObject No(string why) => new() { ["ok"] = false, ["error"] = why };
        lock (Gate)
        {
            if (_running) return No("A run is going: this comes once it is done.");
            if (!ReferenceEquals(_packModel, model) || _packRevision != model.Revision || _packFile.Length == 0) return No("The model has no results now: run it (Analyze > Run).");
        }
        var program = ProgramOf(model);
        var (folder, copyName) = RunPlace(model);
        if (AnalysedStampOf(folder, copyName) is not { } stamp) return No("The analysed copy of the model is no longer beside its results: run the model again.");
        try
        {
            lock (CutGate)
            {
                if (_cut is not { } had || had.Stamp != copyName + stamp)
                {
                    if (EarlyCuts.Open(Path.Combine(folder, copyName + ScratchProgram.ModelExtension(program)), model, out var why) is not { } open) return No($"The run's own files could not be read for this: {why}.");
                    _cut = had = (copyName + stamp, open);
                }
                return read(had.Solved, program);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or KeyNotFoundException or AggregateException) { return No(ex.Message); }
    }
    private static readonly object CutGate = new();

    private static JsonObject LaterWork(CsiProgram program, OfflineEtabs model, string folder, string copyName, string copy, IReadOnlyList<string> names, IReadOnlyList<string> cases)
    {
        _laterIdle?.Change(Timeout.Infinite, Timeout.Infinite);
        lock (Gate) if (_running) return new JsonObject { ["ok"] = false, ["error"] = "A run started: these results come once it is done." };
        IScratchWindow? window;
        lock (Gate) window = _later;
        if (window is not null && (window is ScratchProgram { Running: false } || !string.Equals(_laterFile, copy, StringComparison.OrdinalIgnoreCase))) { CloseLater(); window = null; }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        if (window is null)
        {
            lock (Gate) Lines.Add($"Opening {program.Name} on the analysed copy, minimised, to read {string.Join(", ", names)} (closed again {LaterIdle.TotalMinutes:0} minutes after the last table, freeing its licence).");
            var ctx = new FieldContext(program, folder, model);
            window = ScratchProgram.Start(program, ctx, copy, asIs: true, name: copyName);
            if (window is null) return new JsonObject { ["ok"] = false, ["error"] = $"{program.Name} could not open the analysed copy. {Failed(ctx)}" };
            if (window is ScratchProgram sp)
            {
                sp.LongRuns(TimeSpan.FromHours(2));
                sp.Minimise();
                FullSpeedLines(sp.ProcessId);
            }
            lock (Gate) { _later = window; _laterFile = copy; _laterName = program.Name; }
            if (!Locked(window.Link))
            {
                CloseLater();
                ForgetAnalysed(folder, copyName);
                return new JsonObject { ["ok"] = false, ["error"] = $"{program.Name} opened the analysed copy without its results, so they cannot be read from it: run the model again." };
            }
        }
        var link = window.Link;
        var all = link.LoadCases().ToHashSet(StringComparer.Ordinal);
        var combos = link.Combos().ToHashSet(StringComparer.Ordinal);
        var asked = cases.Count > 0 ? cases : [.. all, .. combos];
        var notes = new List<string>();
        var tables = Pack.ReadLater(link, names, asked.Where(all.Contains).ToList(), asked.Where(c => combos.Contains(c) && !all.Contains(c)).ToList(), notes);
        var rows = tables.Sum(t => (t.Value?["rows"] as JsonArray)?.Count ?? 0);
        lock (Gate) Lines.Add($"Read {string.Join(", ", tables.Select(t => t.Key))} for {(cases.Count == 1 ? cases[0] : $"{asked.Count} load cases")}: {rows:N0} rows in {watch.Elapsed.TotalSeconds:0} s.");
        _laterIdle ??= new Timer(_ => Post(CloseLater));
        _laterIdle.Change(LaterIdle, Timeout.InfiniteTimeSpan);
        return new JsonObject
        {
            ["ok"] = true, ["tables"] = tables, ["cases"] = new JsonArray(asked.Select(c => (JsonNode)c).ToArray()),
            ["notes"] = new JsonArray(notes.Select(n => (JsonNode)n).ToArray()), ["seconds"] = Math.Round(watch.Elapsed.TotalSeconds, 1),
        };
    }

    /// <summary>Closes the program opened for tables read later, if it is open, and says whether its licence is free. On the run's thread.</summary>
    private static void CloseLater()
    {
        IScratchWindow? window; string program;
        lock (Gate) { window = _later; _later = null; _laterFile = ""; program = _laterName; }
        if (window is null) return;
        try { window.Close(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        try { window.Dispose(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        var ended = Ended(window);
        lock (Gate) Lines.Add(ended ? $"The {program} opened to read results was closed; its licence is free." : $"The {program} opened to read results did not end; close it yourself without saving.");
    }

    /// <summary>Closes the program the last run left open, if it is still there, and says so.</summary>
    private static void CloseKept()
    {
        IScratchWindow? kept; string name;
        lock (Gate) { kept = _kept; name = _keptName; _kept = null; }
        if (kept is null) return;
        if (kept is ScratchProgram sp && !sp.Running) { try { kept.Dispose(); } catch (Exception ex) when (ex is not OutOfMemoryException) { } return; }
        Say($"Closing the {name} the last run left open");
        try { kept.Close(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        try { kept.Dispose(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        if (!Ended(kept)) lock (Gate) Lines.Add($"The {name} the last run left open did not end; close it yourself without saving.");
    }

    /// <summary>True when the job's program process has ended (waited for up to a minute after it was told to close).</summary>
    internal static bool Ended(IScratchWindow window) => window is not ScratchProgram sp || sp.Ended(TimeSpan.FromMinutes(1));

    /// <summary>
    /// The last analysis of this window when it was of the model that runs now: its title may have changed since, and with it the copy's name. Another file's, or that of
    /// the file this one was saved from, is that file's own and stays: until 0.5.2 a Run took away the analysis of the model run before it (the PC's test, 2027-01-02).
    /// </summary>
    private static string Replaced() => SameRun(_analysedFile, _analysedOpens == _startOpens && string.Equals(_analysedOf, _startFile, StringComparison.OrdinalIgnoreCase)
        // one in another run folder is the first file's, from before Save As: it stays (F125, 2027-01-02)
        && _model is { } m && string.Equals(Path.GetDirectoryName(_analysedFile), RunFolder(m), StringComparison.OrdinalIgnoreCase)) ? _analysedFile : "";

    /// <summary>The field test's own scratch models are replaced whichever came before.</summary>
    internal static bool SameRun(string before, bool sameModel) => sameModel || Path.GetFileNameWithoutExtension(before).StartsWith("cpm-field-test-", StringComparison.Ordinal);

    /// <summary>The files of an earlier analysis this one replaces (the program's model and its result files, one name), in the run folder only.</summary>
    private static void Forget(string before, string now)
    {
        if (before.Length == 0 || string.Equals(before, now, StringComparison.OrdinalIgnoreCase)) return;
        var stem = Path.GetFileNameWithoutExtension(before);
        if (!(stem.StartsWith("cpm-field-test-", StringComparison.Ordinal) || stem.EndsWith(ScratchProgram.RunMark, StringComparison.Ordinal)) || Path.GetDirectoryName(before) is not { } dir || !Directory.Exists(dir)) return;
        if (stem.EndsWith(ScratchProgram.RunMark, StringComparison.Ordinal))
        {
            var safe = KeepTheirs(before, out var theirs);
            if (theirs.Length > 0) lock (Gate) Lines.Add(theirs);
            if (!safe) return;
        }
        foreach (var f in Directory.EnumerateFiles(dir, stem + ".*"))
            try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The file beside the run copy that says how the last run left it: its size and when it was written.</summary>
    internal static string LeftFile(string copy) => Path.ChangeExtension(copy, ".cpm-left");

    /// <summary>Notes the run copy as the run leaves it, so a later save by someone else is seen (<see cref="KeepTheirs"/>).</summary>
    internal static void NoteLeft(string copy)
    {
        try
        {
            var f = new FileInfo(copy);
            if (f.Exists) File.WriteAllText(LeftFile(copy), FormattableString.Invariant($"{f.Length} {f.LastWriteTimeUtc.Ticks}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The run itself is about to write the copy: what an earlier run noted of it is no longer true, should this one be cut off.</summary>
    private static void StartNote(string copy)
    {
        try { File.Delete(LeftFile(copy)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Whether a kind of design ran, as run_design answers it: SAP2000's names them "designed", the others' "ran". Its interaction surfaces were never read
    /// after a Run for that (RS2V at the PC, 2027-01-02).</summary>
    internal static bool Designed(JsonNode? answer, string kind) => (answer?["ran"] ?? answer?["designed"]) is JsonArray did && did.Any(k => k?.ToString() == kind);

    /// <summary>True for ETABS's box that the steel connection design has no combinations.</summary>
    internal static bool NoConnectionCombos(string box) => box.Contains("No design load combinations have been selected", StringComparison.OrdinalIgnoreCase) && box.Contains("connection", StringComparison.OrdinalIgnoreCase);

    /// <summary>How long the saved model is waited for: by its size, 30 s for a small one and 3 minutes for 30 MB and more.</summary>
    internal static TimeSpan ConnectionWait(string copy) => TimeSpan.FromSeconds(Math.Min(180, 30 + (File.Exists(copy) ? new FileInfo(copy).Length : 0) / 200_000d));

    /// <summary>True when the run copy was saved by someone after the run that left it, false when it is as it was left, null when no run noted it (versions to 0.5.2, or a run cut off).</summary>
    internal static bool? SavedSince(string copy)
    {
        var (file, note) = (new FileInfo(copy), LeftFile(copy));
        if (!file.Exists) return false;
        if (File.Exists(note) && File.ReadAllText(note).Split(' ') is [var size, var ticks] && long.TryParse(size, out var bytes) && long.TryParse(ticks, out var at))
            return file.Length != bytes || Math.Abs(file.LastWriteTimeUtc.Ticks - at) > 2 * TimeSpan.TicksPerSecond;
        // Before 0.5.3: written long after the run's own last note, it is someone's; else it can't be told.
        var last = new[] { ".cpm-analysed", ".cpm-mesh" }.Select(e => Path.ChangeExtension(copy, e)).Where(File.Exists).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MaxValue).Max();
        return last != DateTime.MaxValue && file.LastWriteTimeUtc - last > TimeSpan.FromMinutes(10) ? true : null;
    }

    /// <summary>
    /// Before a run writes over or removes a run copy: one that someone saved since the last run moves, with its results, to a free name beside it; one
    /// of which that can't be told is copied there. <paramref name="said"/> is the Run Report's line. False when it could not be kept: the file is then not to be touched.
    /// </summary>
    internal static bool KeepTheirs(string copy, out string said)
    {
        said = "";
        var stem = Path.GetFileNameWithoutExtension(copy);
        if (!stem.EndsWith(ScratchProgram.RunMark, StringComparison.Ordinal) || Path.GetDirectoryName(copy) is not { Length: > 0 } dir || !File.Exists(copy)) return true;
        try
        {
            if (SavedSince(copy) is not { } saved) saved = false;
            else if (!saved) return true;
            // Without the run's mark, so its window is never taken for the run's own.
            var name = stem[..^ScratchProgram.RunMark.Length] + " (kept " + DateTime.Now.ToString("yyyy-MM-dd HH.mm", System.Globalization.CultureInfo.InvariantCulture);
            var free = name + ")";
            for (var n = 2; Directory.EnumerateFiles(dir, free + ".*").Any(); n++) free = $"{name}, {n})";
            var target = Path.Combine(dir, free + Path.GetExtension(copy));
            if (!saved)
            {
                File.Copy(copy, target);
                said = $"The run copy {Path.GetFileName(copy)} was left by an earlier version of CSI ProMax, or by a run that was cut off, so it can't be told if someone saved work in it: a copy of it is kept as {Path.GetFileName(target)}.";
                return true;
            }
            File.Move(copy, target); // the model first: nothing else moves unless it did
            foreach (var f in Directory.EnumerateFiles(dir, stem + ".*").ToList())
                if (string.Equals(Path.GetFileNameWithoutExtension(f), stem, StringComparison.OrdinalIgnoreCase))
                    try
                    {
                        if (Path.GetExtension(f).StartsWith(".cpm-", StringComparison.OrdinalIgnoreCase)) File.Delete(f); // the run's notes are not of this file any more
                        else File.Move(f, Path.Combine(dir, free + Path.GetExtension(f)));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            said = $"Someone saved {Path.GetFileName(copy)} after the last run, so it is kept as {Path.GetFileName(target)} and the run makes a copy of its own.";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            said = $"{Path.GetFileName(copy)} may hold work someone saved after the last run, and it could not be kept under another name ({ex.Message}), so the file is left as it is. Close it where it is open, or save it under another name, then Run again.";
            return false;
        }
    }

    /// <summary>True when the program's own result files stand beside the copy, so an analysis of it finished.</summary>
    internal static bool Analysed(string copy) =>
        File.Exists(Path.ChangeExtension(copy, ".Y")) || File.Exists(Path.ChangeExtension(copy, ".Y_"));

    /// <summary>
    /// The files an earlier run left under the copy's name (its model and its analysis files), in the run folder only:
    /// the new copy is saved over them, and an old analysis must never be taken for this one's.
    /// </summary>
    internal static List<string> ClearCopy(string folder, string copyName, IReadOnlyCollection<string>? keep = null)
    {
        var said = new List<string>();
        bool Kept(string f) => keep is not null && keep.Any(k => string.Equals(Path.GetFullPath(k), Path.GetFullPath(f), StringComparison.OrdinalIgnoreCase));
        if (!copyName.EndsWith(ScratchProgram.RunMark, StringComparison.Ordinal) || !Directory.Exists(folder)) return said;
        List<string> Left()
        {
            var left = new List<string>();
            foreach (var f in Directory.EnumerateFiles(folder, copyName + ".*"))
                if (string.Equals(Path.GetFileNameWithoutExtension(f), copyName, StringComparison.OrdinalIgnoreCase) && !Kept(f))
                    try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { left.Add(f); }
            return left;
        }
        var held = Left();
        if (held.Count == 0) return said;
        // A file of the copy still open: the solver of an earlier run (a process of its own, left running when that run's
        // program was ended) holds it, and takes the PC's processors from every run after it (Ahmed's model, 2026-11-28).
        said.AddRange(FileHolders.EndHoldersOfCopy(held));
        held = Left();
        if (held.Count > 0) said.Add("Still held open, so the program may refuse them: " + string.Join(", ", held.Select(Path.GetFileName)));
        return said;
    }

    /// <summary>The file beside the run copy that says which model the copy holds a finished analysis of.</summary>
    internal static string AnalysedStampFile(string folder, string copyName) => Path.Combine(folder, copyName + ".cpm-analysed");

    /// <summary>The stamp of the model the copy holds a finished analysis of, or null.</summary>
    internal static string? AnalysedStampOf(string folder, string copyName)
    {
        try { var f = AnalysedStampFile(folder, copyName); return File.Exists(f) ? File.ReadAllText(f).Trim() : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Said once the program has analysed the copy to the end: a run of the same model again reads these results.</summary>
    internal static void KeepAnalysedStamp(string folder, string copyName, string stamp)
    {
        try { File.WriteAllText(AnalysedStampFile(folder, copyName), stamp); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The copy's analysis is not to be read again (a failed analysis, or Unlock Model): the next run analyses afresh.</summary>
    internal static void ForgetAnalysed(string folder, string copyName)
    {
        try { File.Delete(AnalysedStampFile(folder, copyName)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The file beside the run copy that says which model the mesh saved in the copy was built for.</summary>
    internal static string MeshStampFile(string folder, string copyName) => Path.Combine(folder, copyName + ".cpm-mesh");

    /// <summary>What the program said while it imported the model's text file: the errors of its import boxes, in its own words.</summary>
    private static List<string> ImportMessages(IScratchWindow window) =>
        window is ScratchProgram sp
            ? sp.Answered().Where(n => n.Contains("errors:", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Log", StringComparison.OrdinalIgnoreCase)).ToList()
            : [];

    /// <summary>The file beside the run copy that names the program version it was saved by (when a version was chosen).</summary>
    internal static string VersionFile(string folder, string copyName) => Path.Combine(folder, copyName + ".cpm-version");

    /// <summary>Notes the version the run copy is opened in, or removes the note when none was chosen (one version installed).</summary>
    internal static void KeepVersion(string folder, string copyName, CsiInstall? install)
    {
        try
        {
            var file = VersionFile(folder, copyName);
            if (install?.Number is { } n) File.WriteAllText(file, n.ToString() + "\n" + install.Name + "\n");
            else if (File.Exists(file)) File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// The version that saved the run copy (its name), when it is another version than <paramref name="install"/>, the one
    /// this run starts in: the copy is then not opened again, and the model goes in as its text file (Ahmed 2026-12-04:
    /// the text file's export and import is the way for upgrading and downgrading alike). Null when it is the same, or
    /// either is not known.
    /// </summary>
    internal static string? SavedByOther(string folder, string copyName, CsiInstall? install)
    {
        if (install?.Number is not { } now) return null;
        try
        {
            var lines = File.Exists(VersionFile(folder, copyName)) ? File.ReadAllLines(VersionFile(folder, copyName)) : [];
            return lines.Length > 0 && Version.TryParse(lines[0].Trim(), out var saved) && Major(saved) != Major(now) ? (lines.Length > 1 && lines[1].Trim().Length > 0 ? lines[1].Trim() : saved.ToString()) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static Version Major(Version v) => new(v.Major, Math.Max(v.Minor, 0));

    /// <summary>
    /// What to say when the version a run starts in is another one than the model was last saved by (its PROGRAM
    /// VERSION), newer or older: the model goes in as its text file, exported by the Engine and imported by that version
    /// (Ahmed 2026-12-04: "it goes without saying as an export and import e2k ... with giving the user a notification").
    /// Null when they are the same version, or either is not known.
    /// </summary>
    internal static string? Differs(CsiInstall? install, string? modelVersion)
    {
        if (install?.Number is not { } now || SavedIn(install, modelVersion) is not { } saved || Major(now) == Major(saved)) return null;
        return $"The model is from version {saved.ToString(3)} and runs in {install.Label}, so it goes in as its text file, exported by the Engine and imported by {install.Label}.";
    }

    /// <summary>The version a model was last saved by. SAFE 22.7's own file says 23.01, its file format, which the Engine keeps as the model's version.</summary>
    static Version? SavedIn(CsiInstall install, string? modelVersion) =>
        install.Name.StartsWith(CsiProgram.Safe.Name, StringComparison.OrdinalIgnoreCase) && modelVersion?.Trim() == "23.01" ? new Version(22, 7, 0) : CsiInstalls.ModelVersion(modelVersion);

    /// <summary>The version a run of this program starts in: the one chosen, or the only one installed; null when it cannot be told.</summary>
    static CsiInstall? RunsIn(CsiProgram program) => CsiInstalls.Chosen(program) ?? (InstallsOf(program) is [var only] ? only : null);

    /// <summary>
    /// True when the model goes in as its text file whatever its own file is: a version picked among several that is not the
    /// model's, or the only one installed when it is older than the model, as no CSI program opens a newer version's file (Ahmed
    /// 2026-12-30: a SAFE 20.3 model on a PC with SAFE 20.1 only). A newer one alone on the PC still opens a copy of the file itself.
    /// </summary>
    internal static bool AsText(CsiInstall? chosen, CsiInstall? runsIn, string? modelVersion) =>
        Differs(chosen, modelVersion) is not null || Differs(runsIn, modelVersion) is not null && runsIn!.Number < SavedIn(runsIn, modelVersion);

    /// <summary>The versions of the program installed here (empty when they cannot be listed).</summary>
    private static IReadOnlyList<CsiInstall> InstallsOf(CsiProgram program)
    {
        try { return CsiInstalls.Of(program); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
    }

    /// <summary>The program and the version it runs in, for the in-memory "analysed as it is now".</summary>
    private static string ProgramKey(CsiProgram program) => program.Key + "|" + (CsiInstalls.Chosen(program)?.Folder ?? "");

    /// <summary>The version last picked in the Run form for this program (Settings), or null.</summary>
    internal static Func<CsiProgram, string?> LastInstall { get; set; } = program =>
    {
        try { return CsiProMax.Settings.AgentSettings.Load().RunInstalls.TryGetValue(program.Key, out var f) ? f : null; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    };

    /// <summary>Keeps the version picked in the Run form as the next run's default.</summary>
    private static void RememberInstall(CsiProgram program, string folder)
    {
        try
        {
            var st = CsiProMax.Settings.AgentSettings.Load();
            if (st.RunInstalls.TryGetValue(program.Key, out var was) && string.Equals(was, folder, StringComparison.OrdinalIgnoreCase)) return;
            st.RunInstalls[program.Key] = folder;
            st.Save();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }

    /// <summary>
    /// The versions of each program installed here, for the Run form: {"etabs":[{name, label, folder}]}, and the one a
    /// run takes when nothing is picked ({"etabs": folder}).
    /// </summary>
    public static JsonObject Installs()
    {
        var all = new JsonObject();
        var pick = new JsonObject();
        foreach (var program in CsiProgram.All)
        {
            var list = InstallsOf(program);
            all[program.Key] = new JsonArray(list.Select(i => (JsonNode)new JsonObject { ["name"] = i.Name, ["label"] = i.Label, ["folder"] = i.Folder, ["version"] = i.Number?.ToString() }).ToArray());
            if (CsiInstalls.Pick(list, null, LastInstall(program)) is { } p) pick[program.Key] = p.Folder;
        }
        return new JsonObject { ["installs"] = all, ["install"] = pick };
    }

    /// <summary>
    /// What the run copy is made from: the text file the program opens (without its "$ File ... saved" line, which
    /// changes with every write) and the Modeler's whole model (what goes in through the program's tables). Null when
    /// either cannot be read, and then the copy is always made afresh.
    /// </summary>
    /// <remarks>
    /// The model part is the model as its file holds it (<see cref="ModelFile.Stamp"/>: read back from its JSON, without
    /// the file it was opened from), and without the Modeler's work planes, which never go into the program. So the
    /// same model in memory and opened again from its .cpme give the same stamp (Ahmed 2026-11-29: the 0.4.90 run of
    /// his model imported the text file and meshed it again because they did not).
    /// </remarks>
    internal static string? MeshStamp(string textFile, OfflineEtabs model)
    {
        try
        {
            var text = string.Join("\n", File.ReadLines(textFile).Where(l => !l.StartsWith("$ File ", StringComparison.Ordinal)));
            var bytes = System.Text.Encoding.UTF8.GetBytes(text + "\n" + ModelFile.Stamp(model.Model, workPlanes: false)
                // the copy of an earlier run, and its results, had the file's wrong design sections: never taken again
                + model.Model.OpenedFrom?.Mended);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    /// <summary>The stamp as runs before 2026-11-29 wrote it (the model's JSON as it was in memory), to know their copies.</summary>
    internal static string? OldMeshStamp(string textFile, OfflineEtabs model)
    {
        try
        {
            var text = string.Join("\n", File.ReadLines(textFile).Where(l => !l.StartsWith("$ File ", StringComparison.Ordinal)));
            var bytes = System.Text.Encoding.UTF8.GetBytes(text + "\n" + ModelFile.ToJson(model.Model));
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    /// <summary>
    /// The mesh and analysis stamps an earlier run wrote the old way for this same model are written again the new way,
    /// so the copy and its results are used as they are. Says what it did.
    /// </summary>
    internal static List<string> AdoptOldStamps(string folder, string copyName, string stamp, string? old)
    {
        var said = new List<string>();
        if (old is null || old == stamp) return said;
        try
        {
            var mesh = MeshStampFile(folder, copyName);
            if (File.Exists(mesh) && File.ReadAllText(mesh).Trim() == old) { File.WriteAllText(mesh, stamp); said.Add("The copy an earlier run left was stamped the old way for this same model: its mesh is used"); }
            if (AnalysedStampOf(folder, copyName) == old) { KeepAnalysedStamp(folder, copyName, stamp); said.Add("Its finished analysis is for this same model: its results are used"); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return said;
    }

    /// <summary>Why a copy an earlier run left is not opened again (the run then imports the text file and meshes afresh), or null when there is none.</summary>
    internal static string? WhyNotReused(string folder, string copyName, string extension)
    {
        var model = Path.Combine(folder, copyName + extension);
        if (!File.Exists(model)) return null;
        return File.Exists(MeshStampFile(folder, copyName))
            ? $"The copy an earlier run left ({Path.GetFileName(model)}) was meshed for the model as it was then; the model has changed since, so its changes go in and the program meshes what changed"
            : $"The copy an earlier run left ({Path.GetFileName(model)}) was not saved with its mesh (that run stopped before its analysis began), so the model goes in afresh";
    }

    /// <summary>The run copy an earlier run of the same model (same <paramref name="stamp"/>) left with its mesh saved, or null.</summary>
    internal static string? MeshedCopy(string folder, string copyName, string stamp, string extension)
    {
        var model = Path.Combine(folder, copyName + extension);
        var stampFile = MeshStampFile(folder, copyName);
        try { return File.Exists(model) && File.Exists(stampFile) && File.ReadAllText(stampFile).Trim() == stamp ? model : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Writes the stamp once the program has saved the copy with its mesh: the program rewrites the model file when it
    /// has built the mesh, and only then starts the analysis log, so both written since the run started say the mesh is in.
    /// </summary>
    internal static void KeepMeshStamp(string folder, string copyName, string stamp, string modelPath, DateTime runStartedUtc)
    {
        try
        {
            var log = Path.ChangeExtension(modelPath, ".LOG");
            if (modelPath.Length > 0 && File.Exists(modelPath) && File.Exists(log)
                && File.GetLastWriteTimeUtc(modelPath) >= runStartedUtc.AddSeconds(-2) && File.GetLastWriteTimeUtc(log) >= runStartedUtc.AddSeconds(-2))
                File.WriteAllText(MeshStampFile(folder, copyName), stamp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// The engineer's own model file (an .edb) this model was opened from, when the model has not changed since and the
    /// file is still as it was then; null otherwise. Only the program's own kind of file is ever taken.
    /// </summary>
    internal static string? SourceToRunFrom(StructuralModel model, CsiProgram program)
    {
        if (model.OpenedFrom is not { Path.Length: > 0, Mended: null } from) return null; // one with something put right is written anew
        try
        {
            if (!File.Exists(from.Path) || !Path.GetExtension(from.Path).Equals(ScratchProgram.ModelExtension(program), StringComparison.OrdinalIgnoreCase)) return null;
            if (Math.Abs((File.GetLastWriteTimeUtc(from.Path) - from.WrittenUtc.ToUniversalTime()).TotalSeconds) > 2) return null;
            return ModelFile.Stamp(model) == from.Stamp ? from.Path : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException) { return null; }
    }

    /// <summary>
    /// Moves the copy an earlier run left with its mesh (its stamp file says so) to <paramref name="baseFile"/>, so the
    /// edited model can go into it. False when there is none or it cannot be moved.
    /// </summary>
    internal static bool KeepAsBase(string copy, string stampFile, string baseFile)
    {
        try
        {
            if (!File.Exists(copy) || !File.Exists(stampFile)) return false;
            File.Move(copy, baseFile, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The engineer's own model file this model was opened from, still as it was then, when the model has been
    /// edited since; null otherwise (an unchanged one is <see cref="SourceToRunFrom"/>'s).</summary>
    internal static string? EditedSource(StructuralModel model, CsiProgram program)
    {
        if (model.OpenedFrom is not { Path.Length: > 0 } from) return null;
        try
        {
            if (!File.Exists(from.Path) || !Path.GetExtension(from.Path).Equals(ScratchProgram.ModelExtension(program), StringComparison.OrdinalIgnoreCase)) return null;
            if (Math.Abs((File.GetLastWriteTimeUtc(from.Path) - from.WrittenUtc.ToUniversalTime()).TotalSeconds) > 2) return null;
            return from.Mended is null && ModelFile.Stamp(model) == from.Stamp ? null : from.Path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException) { return null; }
    }

    private static List<string> Said() { lock (Gate) return [.. Lines]; }

    /// <summary>Why a model opened from its program's own file goes in as its text file instead; null for a model with no such file.</summary>
    internal static string? WhyAsText(StructuralModel model, CsiProgram program, IReadOnlyList<string> said)
    {
        if (model.OpenedFrom is not { Path.Length: > 0 } from || !Path.GetExtension(from.Path).Equals(ScratchProgram.ModelExtension(program), StringComparison.OrdinalIgnoreCase)) return null;
        var name = Path.GetFileName(from.Path);
        var why = !File.Exists(from.Path) ? "the file is no longer there"
            : Math.Abs((File.GetLastWriteTimeUtc(from.Path) - from.WrittenUtc.ToUniversalTime()).TotalSeconds) > 2 ? "the file was written by something else since it was opened here"
            : said.LastOrDefault(l => l.Contains("could not", StringComparison.Ordinal) && l.Contains(name, StringComparison.OrdinalIgnoreCase)) ?? "the run's copy of it could not be made";
        return $"AS A TEXT FILE: {program.Name} gets the model as its text file and not {name} itself: {why.TrimEnd('.')}. The import takes longer, and the mesh is built again.";
    }

    /// <summary>
    /// Writes the edited model into a copy of the engineer's own model file, with no program (ETABS .EDB only, in the
    /// format the writer knows): the copy is read back and must be the model, or nothing is kept. The path is null when
    /// the writer does not make every change, and the lines then say which, for the run's report.
    /// </summary>
    internal static (string? Path, List<string> Lines) EditIntoCopy(CsiProgram program, string source, StructuralModel model, string copy)
    {
        // ETABS and SAP2000, and SAFE once its own saves prove the writer (EdbEdits.SafeProven, Ahmed 2026-12-05).
        if (program != CsiProgram.Etabs && program != CsiProgram.Sap2000 && !(program == CsiProgram.Safe && CsiProMax.ProgramFiles.EdbEdits.SafeProven)) return (null, []);
        try
        {
            var sap = program == CsiProgram.Sap2000 ? CsiProMax.ProgramFiles.SdbSave.Save(source, model, copy) : null;
            var r = sap is not null
                ? Same(sap)
                : Same(CsiProMax.ProgramFiles.EdbSave.Save(source, model, copy));
            // Nothing for the file itself, only design settings kept beside it (SapKept): the file goes as it is, and the run puts them in.
            if (sap is { Written: false, Refused.Count: 0, Kept.Count: > 0 }) 
            {
                File.Copy(source, copy, true);
                var go = sap.Kept.Where(k => !SapKept.IsDesignTarget(k.Table)).ToList();
                return (copy, go.Count == 0 ? [] : [$"{Path.GetFileName(source)} holds the rest of the model; {SapKept.Names(go)} go{(go.Count == 1 ? "es" : "")} into {program.Name} through its own tables."]);
            }
            if (r.Written && !NoPanels(program, copy)) return (null, ["The slab panels could not be taken out of the run's copy, so the model goes in as its text file."]);
            if (r.Written) return (copy, [$"The Engine wrote {r.Edits.Count} change(s) into a copy of {Path.GetFileName(source)} itself: {string.Join("; ", r.Edits.Take(8))}{(r.Edits.Count > 8 ? " ..." : "")}{OfflineEtabs.UnprovenSaid(sap?.NotProven, program.Name)}{CsiProMax.ProgramFiles.EdbSave.NotProvenSaid(r.Edits, program.Name, r.Unproven)}"]);
            return (null, r.Refused.Count == 0 ? [] : [$"The Engine could not write every change into {Path.GetFileName(source)} itself ({string.Join("; ", r.Refused.Take(4))}{(r.Refused.Count > 4 ? " ..." : "")}), so the model goes in as its text file."]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            return (null, [$"The Engine could not write the changes into {Path.GetFileName(source)} itself ({ex.Message}), so the model goes in as its text file."]);
        }
    }

    private static (bool Written, IReadOnlyList<string> Edits, IReadOnlyList<string> Refused, IReadOnlyList<string>? Unproven) Same(CsiProMax.ProgramFiles.EdbSave.Result r) => (r.Written, r.Edits, r.Refused, r.Unproven);
    private static (bool Written, IReadOnlyList<string> Edits, IReadOnlyList<string> Refused, IReadOnlyList<string>? Unproven) Same(CsiProMax.ProgramFiles.SdbSave.Result r) => (r.Written, r.Edits, r.Refused, null);

    /// <summary>Copies the engineer's file to the run copy's name (the engineer's file is only read); null when it cannot.</summary>
    internal static string? SeedCopy(string source, string copy)
    {
        // A virus scanner or a cloud folder can hold a file just written for a moment: tried again before the text file is taken.
        for (var go = 0; ; go++)
        {
            string why;
            try
            {
                File.Copy(source, copy, overwrite: true);
                File.SetAttributes(copy, FileAttributes.Normal);
                if (NoPanels(null, copy)) return copy;
                why = "its slab panels could not be taken out";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { why = ex.Message; }
            if (go == 3 || !File.Exists(source)) { lock (Gate) Lines.Add($"A copy of {Path.GetFileName(source)} could not be made for the run: {why}"); return null; }
            Thread.Sleep(500);
        }
    }

    /// <summary>Takes the slab panels and support lines out of a run's copy of an .EDB or .FDB: their record is a guess
    /// (EdbEdits.Panels.cs, 2026-12-24) and could stop the program opening it. False when it could not.</summary>
    static bool NoPanels(CsiProgram? program, string copy)
    {
        if (program == CsiProgram.Sap2000 || Path.GetExtension(copy).ToLowerInvariant() is not (".edb" or ".fdb")) return true;
        try { CsiProMax.ProgramFiles.EdbSave.WithoutPanels(copy, copy); return true; }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException) { return true; } // a file this reader does not know holds none of ours
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The pack and its Viewer page: beside the model's own file, named after it; in the run folder for a model never saved.</summary>
    internal static (string Pack, string Page) PackFiles(OfflineEtabs model) => model.Path.Length > 0
        ? (Packs.AutoPack.PackFile(model.Path), Packs.AutoPack.PageFile(model.Path))
        : (Path.Combine(RunFolder(model), RunName(model) + ".cpmx"), Path.Combine(RunFolder(model), RunName(model) + " viewer.html"));

    /// <summary>
    /// The model changed after its run (a hand edit, the chat, Undo): its results are put aside (<see cref="PutAside"/>), as the
    /// program has none once its model is unlocked. Nothing happens when the pack is of this
    /// model as it is. Said in the run's lines; what could not be removed (held open elsewhere) is said too.
    /// </summary>
    public static JsonObject Changed(OfflineEtabs model)
    {
        var said = Looked(model);
        if (said["kept"]?.GetValue<bool>() == true) Follow(model);
        return said;
    }

    private static JsonObject Looked(OfflineEtabs model)
    {
        string? was;
        StructuralModel? ran;
        int turn;
        lock (Gate)
        {
            // Kept: the run's results are of this model as it is (the page keeps them on it); otherwise it has none to keep.
            if (_running || !ReferenceEquals(_packModel, model) || _packRevision == model.Revision || _packFile.Length == 0)
                return new JsonObject { ["removed"] = "", ["kept"] = !_running && ReferenceEquals(_packModel, model) && _packRevision == model.Revision && _packFile.Length > 0, ["opened"] = _packModel is null && _letGo == model.Opens };
            // Another file (or the same one again) was opened in the window: the results held stay with their own file on the disk, and the page asks for those
            // of the one opened. Asked before anything is compared, as a copy of the same building says the same as the first (the PC's test, 2027-01-02).
            if (_packOpens != model.Opens) return LetGo(model);
            (was, ran, turn) = (_packStamp, _packInput, _packTurn);
        }
        // Whether the results held are still those this look began with: comparing a large model takes seconds, and another file may be open by then.
        bool Still() => ReferenceEquals(_packModel, model) && _packTurn == turn && _packOpens == model.Opens;
        JsonObject Moved() => new() { ["removed"] = "", ["kept"] = false, ["opened"] = true };
        // A change of what the analysis does not read leaves its results; the design's go when its own settings changed.
        var at = model.Revision;
        if (ran is not null && AnalysisInput.Same(ran, model.History.AsItStands(), out var design))
        {
            lock (Gate) { if (!Still()) return Moved(); _packRevision = at; }
            if (SameFile(model)) MarkFile(model);
            return new JsonObject { ["removed"] = "", ["kept"] = true, ["design_changed"] = !design };
        }
        // Saved (File > Save counts as a new revision) or shown in other units, the model is still the one that ran: its results stay.
        string? now = null;
        at = model.Revision;
        try { if (was is not null) now = ModelFile.Stamp(model.Model); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { now = null; }
        if (now is not null && now == was)
        {
            lock (Gate) { if (!Still()) return Moved(); _packRevision = at; }
            if (SameFile(model)) MarkFile(model);
            return new JsonObject { ["removed"] = "", ["kept"] = true };
        }
        // Saved under another name since: the first file's results stay with it, for when it is opened again (2027-01-01).
        lock (Gate)
        {
            if (!Still()) return Moved();
            if (!SameFile(model)) return LetGo(model);
        }
        return ran is null ? Unlock(model, "the model changed", turn) : PutAside(model, turn);
    }

    /// <summary>The window holds no results any more; nothing on the disk is touched. Called inside the gate.</summary>
    private static JsonObject LetGo(OfflineEtabs model)
    {
        NoneHeld(); _letGo = model.Opens;
        if (ReferenceEquals(_analysedModel, model)) { _analysedModel = null; _analysedRevision = -1; }
        return new JsonObject { ["removed"] = "", ["kept"] = false, ["opened"] = true };
    }

    /// <summary>
    /// The results of the model as it was before a change: not shown, and their files stay as they are until the changed model is saved or run, so Undo and
    /// closing without saving both have them again (they were deleted at the first change; the PC's test, F21, 2027-01-02).
    /// </summary>
    private sealed record Aside(OfflineEtabs Model, int Opens, string File, string Page, DateTime Written, string? Stamp, StructuralModel Input, string Of);
    private static Aside? _aside;

    private static JsonObject PutAside(OfflineEtabs model, int turn)
    {
        lock (Gate)
        {
            if (_running || turn != _packTurn || !ReferenceEquals(_packModel, model) || _packOpens != model.Opens || _packInput is null) return new JsonObject { ["removed"] = "", ["kept"] = false, ["opened"] = true };
            Aside now = new(model, _packOpens, _packFile, _packPage, File.Exists(_packFile) ? File.GetLastWriteTimeUtc(_packFile) : default, _packStamp, _packInput, _packOf);
            NoneHeld(); _aside = now;
            if (ReferenceEquals(_analysedModel, model)) { _analysedModel = null; _analysedRevision = -1; }
            // The program opened to read results later is closed, and its licence freed.
            if (_later is not null) Post(CloseLater);
            var said = $"The model changed, so its results are not shown ({Path.GetFileName(now.File)} stays until the model is saved or run again; Undo shows them again).";
            Lines.Add(said);
            return new JsonObject { ["removed"] = "", ["kept"] = false, ["aside"] = true, ["said"] = said };
        }
    }

    /// <summary>The model was saved over its file: results of it from before a change are of nothing any more, and go, as the program's own do.</summary>
    internal static void SavedOver(OfflineEtabs model)
    {
        StructuralModel? input; string of;
        lock (Gate)
        {
            if (_running) return;
            var held = _packFile.Length > 0 && ReferenceEquals(_packModel, model) && _packOpens == model.Opens;
            var aside = _aside is { } a && ReferenceEquals(a.Model, model) && a.Opens == model.Opens ? a : null;
            (input, of) = held ? (_packInput, _packOf) : aside is not null ? (aside.Input, aside.Of) : (null, "");
        }
        if (input is null) return;
        // Saved under another name: the first file's results stay with it.
        if (of.Length > 0 && !string.Equals(of, model.FilePath, StringComparison.OrdinalIgnoreCase)) { lock (Gate) _aside = null; return; }
        if (!AnalysisInput.Same(input, model.History.AsItStands(), out _)) Unlock(model, "the changed model was saved");
    }

    private static void NoneHeld() { _aside = null; _packFile = ""; _packPage = ""; _packModel = null; _packRevision = -1; _packStamp = null; _packInput = null; _packOf = ""; _packTurn++; }

    /// <summary>Whether the window still has the file whose results it holds (a model never saved has none: it is the same one).</summary>
    private static bool SameFile(OfflineEtabs model) => _packOf.Length == 0 || string.Equals(_packOf, model.FilePath, StringComparison.OrdinalIgnoreCase);

    /// <summary>Analyze > Unlock Model: the results are removed (the pack and page beside the model, comments kept), and the next design analyses again.</summary>
    /// <param name="turn">The results a change was found for: when others are held by now, or another file is open, nothing is removed.</param>
    public static JsonObject Unlock(OfflineEtabs model, string why = "the model was unlocked", int? turn = null, bool always = false)
    {
        string pack, page;
        var opens = model.Opens;
        var (folder, copyName) = (RunFolder(model), ScratchProgram.RunCopyName(RunName(model)));
        // The same file is open in another Engine window (2027-01-02): the results on the disk are still of that file, and maybe shown there. This window lets them go and leaves them.
        var shared = !always && CsiProMax.Host.EngineWindows.HeldBy(model.FilePath) is not null;
        lock (Gate)
        {
            if (shared && !_running && model.Opens == opens && (turn is null || turn == _packTurn && _packOpens == opens))
            {
                NoneHeld();
                if (ReferenceEquals(_analysedModel, model)) { _analysedModel = null; _analysedRevision = -1; }
                return new JsonObject { ["ok"] = true, ["removed"] = "", ["kept"] = false, ["said"] = $"The results are no longer shown here ({why}). Their files stay, as another Engine window has this model open too." };
            }
            if (_running) return new JsonObject { ["ok"] = false, ["error"] = $"A run in {_program} is still going ({_phase})." };
            if (model.Opens != opens || turn is { } t && (t != _packTurn || _packOpens != opens)) return new JsonObject { ["ok"] = true, ["removed"] = "", ["kept"] = false, ["opened"] = true };
            // Saved under another name a moment ago: the first file's results are its own and stay with it.
            if (_packFile.Length > 0 && ReferenceEquals(_packModel, model) && _packOpens == opens && !SameFile(model)) { var gone = LetGo(model); gone["ok"] = true; gone["opened"] = false; return gone; }
            (pack, page) = _packFile.Length > 0 && ReferenceEquals(_packModel, model) && _packOpens == opens ? (_packFile, _packPage) : PackFiles(model);
            NoneHeld();
            if (ReferenceEquals(_analysedModel, model)) { _analysedModel = null; _analysedRevision = -1; }
        }
        // The kept copy's analysis is not read again either: the next run analyses the model afresh, as after Unlock in the program.
        try { ForgetAnalysed(folder, copyName); File.Delete(FollowMark(model)); }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { }
        // The program opened to read results later has nothing more to give: it is closed, and its licence freed.
        lock (Gate) if (_later is not null) Post(CloseLater);
        var had = File.Exists(pack);
        var left = Packs.PackLife.Remove(pack, page);
        var said = !had ? "" : left.Count == 0 ? $"The results were removed ({why}): {Path.GetFileName(pack)} is gone; its comments are kept in {Path.GetFileName(Packs.PackLife.CommentsFile(pack))} when it had any."
            : $"The results were removed ({why}), but {string.Join(", ", left)} could not be.";
        if (said.Length > 0) lock (Gate) Lines.Add(said);
        return new JsonObject { ["ok"] = true, ["removed"] = had && left.Count == 0 ? pack : "", ["left"] = new JsonArray(left.Select(l => (JsonNode)l).ToArray()), ["said"] = said };
    }

    /// <summary>
    /// The results kept with the model (Ahmed 2026-11-28: "if it is run the cpme is locked and therefore when I open I see
    /// the results and if I unlocked the model then the results are removed"): the pack beside the model's file, given
    /// when it was made from this model exactly as it is now (its manifest's model_stamp is the model's
    /// ModelFile.Stamp), so the model opens locked with them. Nothing when there is no such pack, it is of another
    /// state of the model, or a run is going. <paramref name="stamp"/> is taken on the window's thread, only when a pack is there.
    /// </summary>
    public static JsonObject Saved(OfflineEtabs model, Func<string?> stamp, bool whole = false)
    {
        var none = new JsonObject { ["ok"] = true };
        Aside? was;
        lock (Gate)
        {
            if (_running) return none;
            was = _aside is { } a && ReferenceEquals(a.Model, model) && a.Opens == model.Opens ? a
                : _packFile.Length > 0 && ReferenceEquals(_packModel, model) && _packOpens == model.Opens && _packInput is not null && File.Exists(_packFile)
                    ? new(model, _packOpens, _packFile, _packPage, File.GetLastWriteTimeUtc(_packFile), _packStamp, _packInput, _packOf) : null;
        }
        var (opens, revision) = (model.Opens, model.Revision);
        // The results from before a change, when Undo has brought the model back to them.
        if (was is not null && AnalysisInput.Same(was.Input, model.History.AsItStands(), out var design))
        {
            if (!File.Exists(was.File) || File.GetLastWriteTimeUtc(was.File) != was.Written) return none;
            JsonObject back;
            try { back = Pack.Read(File.ReadAllBytes(was.File)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException) { return none; }
            lock (Gate)
            {
                if (_running || model.Opens != opens || model.Revision != revision) return none;
                if (_packFile.Length == 0 && !ReferenceEquals(_aside, was)) return none;
                _aside = null; _packFile = was.File; _packPage = was.Page; _packModel = model; _packRevision = revision; _packStamp = was.Stamp; _packInput = was.Input; _packOpens = opens; _packTurn++; _packOf = was.Of;
            }
            return new JsonObject { ["ok"] = true, ["pack"] = whole ? back : Pack.ForWindow(back), ["pack_file"] = was.File, ["design_changed"] = !design };
        }
        // Still changed: nothing to look for (the stamp of a large model takes time, and this is asked after every change).
        if (was is not null && ReferenceEquals(_aside, was)) return none;
        if (model.FilePath.Length == 0 || model.Model.OpenedFrom?.Mended is not null) return none; // results of a file with wrong sections are not shown
        var (pack, page) = PackFiles(model);
        if (!File.Exists(pack)) return none;
        string? made;
        try { made = PackStamp(pack); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException) { return none; }
        var now = stamp();
        // An opened .EDB, .SDB or .FDB is known by its file too, as it was when the results were kept (MarkFile).
        if (made is null || now is null || made != now && !(!model.Unsaved && OpenedFile(model) is { } own && File.Exists(FileMark(model)) && HashOf(own) is { } hash && hash == File.ReadAllText(FileMark(model)).Trim())) return none;
        JsonObject content;
        try { content = Pack.Read(File.ReadAllBytes(pack)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException) { return new JsonObject { ["ok"] = false, ["error"] = $"The results kept in {Path.GetFileName(pack)} could not be read: {ex.Message}" }; }
        lock (Gate)
        {
            // another file was opened, or the model changed, while the pack was read: it is not of what is in the window now
            if (_running || model.Opens != opens || model.Revision != revision) return none;
            _packFile = pack; _packPage = File.Exists(page) ? page : ""; _packModel = model; _packRevision = revision; _packStamp = now; _packInput = model.History.AsItStands(); _packOpens = opens; _packTurn++; _packOf = model.FilePath;
            var (at, copy) = RunPlace(model); _heldAt = (at, copy, _packTurn);
        }
        return new JsonObject { ["ok"] = true, ["pack"] = whole ? content : Pack.ForWindow(content), ["pack_file"] = pack };
    }

    /// <summary>
    /// A file whose design sections were put right (<see cref="OpenedFromFile.Mended"/>) is being saved: the results kept of it from before, and the copy
    /// they came from, had the wrong sections, and the saved model has their stamp. They go; a run made since the file was opened stays (2027-01-01).
    /// </summary>
    internal static void DropBeforeMend(OfflineEtabs model)
    {
        bool own;
        lock (Gate) own = ReferenceEquals(_packModel, model) && _packOpens == model.Opens || _running && ReferenceEquals(_model, model);
        if (own) return;
        Unlock(model, "they were of the file with its design sections on the wrong place", always: true);
        try { File.Delete(MeshStampFile(RunFolder(model), ScratchProgram.RunCopyName(RunName(model)))); }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException) { }
    }

    /// <summary>The model_stamp in a pack's manifest (null for a pack that has none), read without the rest of the pack.</summary>
    internal static string? PackStamp(string packFile)
    {
        using var zip = System.IO.Compression.ZipFile.OpenRead(packFile);
        var entry = zip.GetEntry("manifest.json");
        if (entry is null) return null;
        using var reader = new StreamReader(entry.Open(), System.Text.Encoding.UTF8);
        return JsonNode.Parse(reader.ReadToEnd())?["model_stamp"]?.GetValue<string>();
    }

    private static bool Locked(ICsiLink link)
    {
        try { return link.Info().Locked; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    /// <summary>The failed steps of a start that leave the program's model short of the model given to it (<see cref="ScratchProgram.LeavesModelShort"/>).</summary>
    internal static List<string> ShortOf(FieldContext ctx) =>
        ctx.Steps.Where(s => !s.Ok && !s.Skipped && ScratchProgram.LeavesModelShort(s.Name)).Select(s => s.Name + ": " + s.Detail).ToList();

    private static string Failed(FieldContext ctx) =>string.Join(" ", ctx.Steps.Where(s => !s.Ok && !s.Skipped).Select(s => s.Name + ": " + s.Detail));

    private static void Fail(string why)
    {
        // A licence message is the engineer's to answer: said plainly, never pressed.
        var licence = RunLog.OfLicence(why);
        lock (Gate) { _error = why + (licence ? " If a licence message is showing in the program's window, answer it there, close that window and run again." : ""); Lines.Add(_error); }
        _mon?.Stop(why, cancelled: _cancel);
    }

    /// <summary>What the page shows while it waits, and the results once the run is done (taken once).</summary>
    /// <param name="whole">The results as they are, for whoever hands them on in its own way (ModelView, by <see cref="LaterRows"/>).</param>
    public static JsonObject Status(bool take, bool whole = false)
    {
        lock (Gate)
        {
            var o = new JsonObject
            {
                ["running"] = _running || _waiting is not null, ["waiting"] = _waiting is not null && !_running, ["done"] = _done, ["program"] = _program, ["phase"] = _phase, ["error"] = _error,
                ["lines"] = new JsonArray(Lines.Select(l => (JsonNode)l).ToArray()), ["pack_file"] = _packFile,
                ["probe"] = _probe?.DeepClone(),
                ["lost"] = _lost is null ? null : new JsonArray(_lost.Select(l => (JsonNode)l).ToArray()),
                ["model_changed"] = _model is not null && _model.Revision != _startRevision,
                // Whether the last analysis is of the model as it is now: a design then needs no new analysis.
                ["analysed"] = _analysedModel is not null && _analysedRevision == _analysedModel.Revision && File.Exists(_analysedFile),
                ["starts"] = _starts,
                ["analysed_file"] = _analysedFile,
                ["closed"] = _closed,
                ["kept_open"] = _keptOpen,
                ["monitor"] = _mon?.Json(),
                ["keep_open"] = KeepOpenSetting(),
                ["notice"] = _notice?.DeepClone(),
                ["kinds"] = new JsonObject(Kinds.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)new JsonArray(p.Value.Select(k => (JsonNode)new JsonObject { ["kind"] = k.Kind, ["name"] = k.Name }).ToArray())))),
            };
            if (take && whole && (_done ? _pack : _first) is { } results) { o[_done ? "pack" : "first_pack"] = results; if (_done) _pack = null; _first = null; }
            else if (take && _done && _pack is not null) { o["pack"] = Pack.ForWindow(_pack); _pack = null; _first = null; }
            else if (take && !_done && _first is not null) { o["first_pack"] = Pack.ForWindow(_first); _first = null; }
            else if (take && !_done && _more is not null) { o["more_tables"] = _more; _more = null; }
            return o;
        }
    }
}
