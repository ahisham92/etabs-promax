using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The review pack (.cpmx): one zip with the model as ETABS has it, the result and design tables ETABS produced, the
/// checks made from them, and review comments. A reviewer opens it in the CSI ProMax Viewer (one HTML file, nothing
/// to install, no ETABS). Results are copied from ETABS's tables as they are; nothing is analysed here.
/// </summary>
public static class Pack
{
    public const int Version = 1;
    /// <summary>
    /// Rows a pack takes of one table. Ahmed wants every result in the Viewer, and real element tables run past 60,000
    /// (0.4.33 field test: 44,000 shell rows and 139,000 SAP2000 frame stress rows on a small model), so a table is
    /// taken whole up to this, within <see cref="PackTables.TotalMostRows"/> for the whole pack.
    /// </summary>
    /// Ahmed 2026-11-26: lossless, no limits. Every row of every table is taken; a long table is stored in parts
    /// (<see cref="PartRows"/>) so no single text in the pack or its Viewer page grows past what .NET or a browser holds.
    public const int DefaultMostRows = int.MaxValue;

    /// <summary>Rows in one part of a long table, in the pack (tables/NNN-pK.json) and in the Viewer page (a script element each).</summary>
    public static int PartRows { get; set; } = 100_000;
    /// <summary>The largest model (frames and areas) whose instability check is made with the pack; a bigger one is checked with find_instabilities.</summary>
    public const int StabilityPackLimit = 8000;
    /// <summary>Design tables are taken longer: a concrete beam table has a row per station of every beam.</summary>
    public const int DesignMostRows = int.MaxValue;

    /// <summary>The result tables a pack takes when they have data. Design summaries are added by name.</summary>
    public static readonly string[] UsualTables =
    [
        "Story Definitions", "Modal Participating Mass Ratios", "Modal Periods And Frequencies", "Base Reactions", "Story Drifts",
        "Story Max Over Avg Displacements", "Story Max Over Avg Drifts", "Story Stiffness", "Story Forces", "Mass Summary by Story",
        "Centers Of Mass And Rigidity", "Joint Displacements", "Joint Reactions", "Diaphragm Center Of Mass Displacements",
        // What the Viewer draws force and moment diagrams from.
        "Element Forces - Beams", "Element Forces - Columns", "Element Forces - Braces",
    ];

    /// <summary>
    /// The usual tables of a quick first pack: a row for each story, mode or load case, never one for each joint or
    /// member ("Joint ..." and "Element ..." tables are millions of rows on a large model: Ahmed's real model,
    /// 2026-11-28, 762,926 degrees of freedom and 109 load cases). "Story Stiffness" comes with the other tables: it took ETABS
    /// 153 of the 311 s these tables took on the large model, for 48 rows (2026-12-24).
    /// </summary>
    internal static bool Quick(string usualTable) => !usualTable.Equals("Story Stiffness", StringComparison.OrdinalIgnoreCase) &&
        !usualTable.StartsWith("Joint ", StringComparison.OrdinalIgnoreCase) && !usualTable.StartsWith("Element ", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A result table with a row for each joint, member or shell element of each load case ("Joint Displacements",
    /// "Element Forces - Area Shells"): on a large model these are tens of millions of rows, and reading them all kept the
    /// program, and its licence, busy for over half an hour after the analysis (Ahmed's real model, 2026-11-28). Such a
    /// table is read when it is opened, for the load case shown (Ahmed 2026-11-28: "Read them when I open them"; 23:36:
    /// "we need to fix the pulling of results ... to allow us releasing the license"). Design results, story, modal and
    /// base tables, and the analysis mesh are always read with the run.
    /// </summary>
    public static bool Later(TableName t) =>
        PackTables.Kind(t) == "result" && !DesignResults.IsDesignTable(t.Name) && !DesignResults.IsWallTable(t.Name) && PerObject(t.Name);

    /// <summary>
    /// An envelope combination ("TYPE" "Envelope" on its line in the model file): the program's own maximum and minimum
    /// over what it holds. A large model's joint and member results are read for these only (Ahmed 2026-11-29: every
    /// joint and member result of his model for its 109 load cases and 497 combinations would be tens of GB; ETABS's own
    /// result files for the load cases alone are about 5 GB).
    /// </summary>
    public static bool IsEnvelope(CsiProMax.Model.LoadCombo c) => c.Lines.Any(l =>
    {
        var i = l.FindIndex(x => string.Equals(x.Trim('"'), "TYPE", StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < l.Count && string.Equals(l[i + 1].Trim('"'), "Envelope", StringComparison.OrdinalIgnoreCase);
    });

    private static readonly string[] PerObjectStarts = ["joint", "element", "area", "frame", "link", "point", "tendon", "solid", "shell", "cable", "plane", "asolid"];

    /// <summary>A results table named for joints, members or elements (one row for each of them, per case).</summary>
    internal static bool PerObject(string name)
    {
        var n = ResultTools.Norm(name);
        return !PackTables.IsMeshTable(n) && PerObjectStarts.Any(p => n.StartsWith(p, StringComparison.Ordinal));
    }

    /// <summary>
    /// Tables read later (<see cref="Later"/>), for the load cases and combinations asked, one at a time: the tables as a
    /// pack holds them, by name (a table with no rows for those cases is there with its fields and no rows). With the
    /// pack's tables given, the load cases read are kept when a later one does not come back.
    /// </summary>
    public static JsonObject ReadLater(ICsiLink e, IReadOnlyList<string> names, IReadOnlyList<string> cases, IReadOnlyList<string> combos, List<string> notes, JsonObject? packTables = null)
    {
        using var session = PackSession.Start(e);
        var known = e.Tables();
        var timing = new Timing();
        var tables = new JsonObject();
        foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var t = known.FirstOrDefault(k => string.Equals(k.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(k.Key, name, StringComparison.OrdinalIgnoreCase));
            if (t is null) { notes.Add($"{e.Program.Name} has no table '{name}'."); continue; }
            TableData data;
            // Only a joint or member table is long enough to be read a load case at a time. A table of the modes or the messages
            // was read once for each of a large model's 109 load cases and 497 combinations: 3 minutes for 3 rows (2026-12-24).
            try { data = cases.Count + combos.Count == 1 || cases.Count + combos.Count > 0 && !Later(t) ? timing.Read(e, t, cases, combos) : ByCase(e, t, cases, combos, timing, notes, packTables); }
            catch (EtabsException ex) { notes.Add($"'{t.Name}' could not be read ({ex.Message})."); continue; }
            tables[t.Name] = TableJson(t.Name, data, int.MaxValue, notes, null);
        }
        return tables;
    }

    /// <summary>
    /// The program's stories; for a program without stories (SAP2000), the levels its joints stand on, so the Viewer's
    /// plan and elevation views have levels to step through (0.4.20 field test: the SAP2000 pack had none).
    /// </summary>
    internal static IReadOnlyList<StoryRow> Levels(ICsiLink e, IReadOnlyList<PointRow> points)
    {
        var stories = e.Stories();
        if (stories.Count > 0 || e.Program.Key != CsiProgram.Sap2000.Key || points.Count == 0) return stories;
        var span = points.Max(p => p.Z) - points.Min(p => p.Z);
        var tolerance = Math.Max(1e-6, span * 1e-4);
        var zs = new List<double>();
        foreach (var z in points.Select(p => p.Z).OrderBy(z => z))
            if (zs.Count == 0 || z - zs[^1] > tolerance) zs.Add(z);
        if (zs.Count < 2 || zs.Count > 200) return [];
        var rows = new List<StoryRow> { new("Base", zs[0], 0) };
        for (var i = 1; i < zs.Count; i++) rows.Add(new StoryRow($"Z {Math.Round(zs[i], 3).ToString(CultureInfo.InvariantCulture)}", zs[i], zs[i] - zs[i - 1]));
        return rows;
    }

    /// <summary>
    /// A file each table's name is written to just before it is read, when set (the field test sets it in its work
    /// folder): SAP2000 26.3 crashed in the middle of writing the pack (0.4.59 full test, heap corruption in ntdll), and
    /// the file says which table it was reading.
    /// </summary>
    public static string? TraceFile { get; set; }

    private static readonly object CacheLock = new();
    private static Dictionary<string, TableData>? _reads;

    /// <summary>
    /// Keeps every table a pack reads until the returned scope ends, for packs of one model that does not change in
    /// between: the field test's pack, the Viewer's pack and the watcher's two packs of the analysed scratch model read the
    /// same 161 tables four times, at about 2.4 s a table in ETABS 23.2 (0.4.61 full test: 4 passes of 9 minutes; Ahmed
    /// 2026-11-27 asked why). A scope inside another one changes nothing. Never set where the model may change meanwhile.
    /// </summary>
    public static IDisposable SameModel()
    {
        lock (CacheLock)
        {
            if (_reads is not null) return new Scope(false);
            _reads = new Dictionary<string, TableData>(StringComparer.Ordinal);
            return new Scope(true);
        }
    }

    private sealed class Scope(bool owns) : IDisposable
    {
        private bool _done;
        public void Dispose()
        {
            if (_done || !owns) return;
            _done = true;
            lock (CacheLock) _reads = null;
        }
    }

    /// <summary>A table for a pack: from <see cref="SameModel"/>'s reads when one is open, else from the program.</summary>
    internal static TableData ReadTable(ICsiLink e, string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
    {
        var id = e.Program.Key + "\u0001" + key + "\u0001" + string.Join("\u0002", cases ?? []) + "\u0001" + string.Join("\u0002", combos ?? []);
        lock (CacheLock) if (_reads is not null && _reads.TryGetValue(id, out var kept)) return kept;
        var data = e.ReadTable(key, cases, combos);
        if (PunchingTable.Is(key)) data = PunchingTable.Once(data);
        lock (CacheLock) if (_reads is not null) _reads[id] = data;
        return data;
    }

    /// <summary>A table by its entry in the program's own table list, for these load cases and combinations.</summary>
    internal static TableData ReadTableFor(ICsiLink e, TableName t, IReadOnlyList<string> cases, IReadOnlyList<string> combos) => ReadTable(e, t.Key, cases, combos);

    private static void Trace(ICsiLink e, string table)
    {
        if (TraceFile is not { Length: > 0 } file) return;
        try { File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss.fff} {e.Program.Name} {table}{Environment.NewLine}"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* only a trace */ }
    }

    /// <summary>
    /// How long a pack may take to write (Ahmed 2026-11-27: "in a minute or two or 3 maximum"). The field test fails a
    /// pack that takes longer, and the manifest's "timing" says where the time went.
    /// </summary>
    public static readonly TimeSpan MostTime = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Told the name of each table as its read starts, with how many were read before it and the seconds so far (Ahmed
    /// 2026-11-28: "is it still reading the results?" 23 minutes into his real model's read, with nothing to say which
    /// table). The Engine's run shows it in the run window. Null when nobody asks.
    /// </summary>
    public static Action<string>? Reading { get; set; }

    /// <summary>Where a pack's time goes: each step and each table read, in milliseconds, for the manifest and the trace.</summary>
    /// <summary>The step of the pack last finished, for the lines that say how much memory is held when (EngineRun).</summary>
    internal static volatile string Doing = "";

    private sealed class Timing
    {
        private readonly System.Diagnostics.Stopwatch _all = System.Diagnostics.Stopwatch.StartNew();
        private readonly System.Diagnostics.Stopwatch _step = System.Diagnostics.Stopwatch.StartNew();
        private readonly JsonObject _steps = new();
        private readonly List<(string Table, int Rows, long Ms)> _tables = [];

        /// <summary>What the helper windows did (PackHelpers), when there were any.</summary>
        public JsonNode? Helpers { get; set; }

        /// <summary>The load assignment tables taken from the model that ran, by table name (<see cref="OwnLoads"/>): the program is not asked for them.</summary>
        public IReadOnlyDictionary<string, TableData>? Own { get; set; }

        /// <summary>The rows each table had as the program gave it, by table name (Missing checks the pack against them).</summary>
        public JsonObject ReadRows()
        {
            var o = new JsonObject();
            lock (_tables) foreach (var t in _tables) if (t.Rows >= 0) o[t.Table] = (o[t.Table]?.GetValue<int>() ?? 0) < t.Rows ? t.Rows : o[t.Table]?.GetValue<int>() ?? 0;
            return o;
        }

        public void Step(string name) { Doing = "after " + name; if (TraceFile is { Length: > 0 } file && _step.ElapsedMilliseconds > 500) try { File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss.fff} step {name}: {_step.ElapsedMilliseconds} ms{Environment.NewLine}"); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } _steps[name] = (_steps[name]?.GetValue<long>() ?? 0) + _step.ElapsedMilliseconds; _step.Restart(); }

        public TableData Read(ICsiLink e, TableName t, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
        {
            Trace(e, t.Key);
            int before; lock (_tables) before = _tables.Count;
            try { Reading?.Invoke($"reading {t.Name}{(cases?.Count == 1 && combos is not { Count: > 0 } ? " for " + cases[0] : combos?.Count == 1 && cases is not { Count: > 0 } ? " for " + combos[0] : "")} ({before} tables read in {_all.Elapsed.TotalMinutes:0.0} min)"); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* only a report */ }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var rows = -1;
            try { var data = Own?.GetValueOrDefault(t.Name) ?? Worked?.Take(t.Name, cases, combos, (c, k) => ReadTable(e, t.Key, c, k)) ?? (PunchingTable.Is(t.Name) ? Punching?.Invoke(e, t) : null) ?? ReadTable(e, t.Key, cases, combos); rows = data.Rows.Count; return data; }
            finally
            {
                lock (_tables) _tables.Add((t.Name, rows, watch.ElapsedMilliseconds));
                Trace(e, $"  {t.Key}: {watch.ElapsedMilliseconds} ms, {rows} rows");
            }
        }

        public JsonObject Json()
        {
            Step("the rest");
            return new JsonObject
            {
                ["seconds"] = Math.Round(_all.Elapsed.TotalSeconds, 1),
                ["most_seconds"] = MostTime.TotalSeconds,
                ["steps_ms"] = _steps,
                ["tables_read"] = _tables.Count,
                ["tables_ms"] = _tables.Sum(t => t.Ms),
                // The slowest reads first: what to look at when a pack is slow.
                ["slowest"] = new JsonArray(_tables.OrderByDescending(t => t.Ms).Take(25).Select(t => (JsonNode)new JsonArray(t.Table, t.Rows, t.Ms)).ToArray()),
                ["helpers"] = Helpers,
            };
        }
    }

    public sealed record Built(byte[] Zip, JsonObject Content, int Frames, int Areas, IReadOnlyList<string> Tables, IReadOnlyList<string> Notes);

    /// <summary>The model's objects and the number of its tables, read by who sends their rows itself (LiveView): the pack is then made without them.</summary>
    public sealed record ViewRows(IReadOnlyList<PointRow> Points, IReadOnlyList<FrameRow> Frames, IReadOnlyList<AreaRow> Areas, IReadOnlyList<TableName> Known, int Tables);

    /// <param name="extraTables">More tables to take, by name or key (for example "Element Forces - Beams").</param>
    /// <param name="given">What the caller sends itself.</param>
    public static Built Build(ICsiLink e, IReadOnlyList<string> extraTables, IReadOnlyList<string> cases, IReadOnlyList<string> combos,
        JsonObject? checks, JsonArray? comments, int mostRows = DefaultMostRows, string by = "", bool withTables = true,
        IReadOnlyList<string>? designFiles = null, bool instabilities = false, JsonObject? auto = null, string? fileAs = null, bool zip = true, Packs.PackHelpers? helpers = null, string? modelStamp = null, bool quick = false, Func<TableName, bool>? later = null,
        bool envelopes = false, IReadOnlyList<string>? objectCombos = null, bool objectCasesOnly = false, Func<TableName, bool>? leaveOut = null,
        IReadOnlyDictionary<string, Combos.Def>? buildCombos = null, bool onlyLater = false, Model.StructuralModel? ran = null, ViewRows? given = null)
    {
        // Every table is listed once and read once while the pack is written (with the checks before it, when the caller
        // started the session): the program is not asked again for what it gave already.
        using var session = PackSession.Start(e);
        var timing = new Timing();
        Interlocked.Exchange(ref _resultsUntil, ResultsBudget is { } most ? DateTime.UtcNow.Add(most).Ticks : 0);
        var cutForTime = new ConcurrentQueue<string>();
        var fewer = new List<(string Name, string Said)>();
        var info = e.Info();
        var notes = new List<string>();
        // A model opened from a program's own file (.EDB, .SDB, .FDB) has that file's name, not "Unsaved model" (2027-01-01).
        var file = (info.File.Length == 0 && e is OfflineEtabs { FilePath: var opened } ? opened : info.File).Replace('\\', '/').Split('/').Last();
        var manifest = new JsonObject
        {
            ["format"] = "cpmx", ["version"] = Version,
            ["model"] = file.Length > 0 ? Path.GetFileNameWithoutExtension(file) : e is OfflineEtabs { Model.Title.Length: > 0 } own ? own.Model.Title : "Unsaved model",
            // fileAs: the engineer's model, when the pack was read from a copy of it (PackCopy).
            ["file"] = fileAs ?? info.File, ["etabs"] = info.Version, ["program"] = e.Program.Name,
            // The Modeler's model is made for one program (Ahmed 2026-11-26): the page offers what that one has.
            ["target"] = e is OfflineEtabs { Model: var tm } ? tm.Target : null,
            ["units"] = new JsonObject { ["force"] = info.Force, ["length"] = info.Length, ["temperature"] = info.Temperature },
            // The Modeler's model shown in other units than its own (the units control): the units it is saved in.
            ["saved_units"] = e is OfflineEtabs { SavedUnits: { } su } ? new JsonObject { ["force"] = su.Force, ["length"] = su.Length, ["temperature"] = su.Temperature } : null,
            ["analysis_run"] = info.Locked,
            ["created"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            ["by"] = by,
            ["made_with"] = "CSI ProMax",
        };
        // A pack the watcher wrote by itself after a run or a design (AutoPack): what it was made from.
        if (auto is not null) manifest["auto"] = auto;
        // An Engine run's pack: the stamp of the Modeler's model it is the results of (ModelFile.Stamp). The model
        // opened again unchanged shows them again, locked, as a CSI program's saved model does (Ahmed 2026-11-28).
        if (modelStamp is not null) manifest["model_stamp"] = modelStamp;
        // The first results of a large model's run (Ahmed 2026-11-28: results back about 3 minutes after the analysis):
        // the story, modal and design tables only; the full pack follows (EngineRun).
        if (quick) manifest["partial"] = true;
        // Read once for all the packs of a run (PackSession.Keep): the results step does not change the model.
        var points = given?.Points ?? PackSession.Keep(e, "points", e.Points);
        var frames = given?.Frames ?? PackSession.Keep(e, "frames", e.Frames);
        var areas = given?.Areas ?? PackSession.Keep(e, "areas", e.Areas);
        // A SAP2000 joint has its own name after its place, where the file's is not the Engine's number.
        var ownJoint = given is null && e is OfflineEtabs offline ? SapOtherObjects.OwnJointNames(offline.Model) : (_, _, _) => "";
        var model = new JsonObject
        {
            ["stories"] = new JsonArray(Levels(e, points).Select(s => (JsonNode)new JsonObject { ["name"] = s.Name, ["elevation"] = R(s.Elevation), ["height"] = R(s.Height) }).ToArray()),
            ["frames"] = given is not null ? null : new JsonArray(frames.Select(f => (JsonNode)new JsonArray(f.Name, f.Kind, f.Section, f.Story, R(f.X1), R(f.Y1), R(f.Z1), R(f.X2), R(f.Y2), R(f.Z2))).ToArray()),
            ["areas"] = given is not null ? null : new JsonArray(areas.Select(a => (JsonNode)new JsonObject
            {
                ["n"] = a.Name, ["k"] = a.Kind, ["s"] = a.Section,
                ["c"] = new JsonArray(a.Corners.SelectMany(c => new[] { (JsonNode)R(c.X), R(c.Y), R(c.Z) }).ToArray()),
            }).ToArray()),
            ["points"] = given is not null ? null : new JsonArray(points.Select(p => ownJoint(p.X, p.Y, p.Z) is { Length: > 0 } own && own != p.Name ? new JsonArray(p.Name, R(p.X), R(p.Y), R(p.Z), own) : (JsonNode)new JsonArray(p.Name, R(p.X), R(p.Y), R(p.Z))).ToArray()),
            ["frame_sections"] = Texts(e.FrameSections()), ["area_sections"] = Texts(e.AreaSections()), ["materials"] = Texts(e.Materials()),
            ["load_patterns"] = new JsonArray(e.LoadPatterns().Select(p => (JsonNode)new JsonObject { ["name"] = p.Name, ["type"] = p.Type, ["self_weight"] = p.SelfWeight }).ToArray()),
            ["load_cases"] = Texts(e.LoadCases()), ["combinations"] = Texts(e.Combos()),
        };

        // The kind of each load case, for the step buttons of the Engine's results: they pass over histories and spectra, as the program's do (2027-01-01).
        if (e is OfflineEtabs kinds) model["case_types"] = new JsonObject(kinds.Model.LoadCases.DistinctBy(c => c.Name).Select(c => KeyValuePair.Create(c.Name, (JsonNode?)AnalysisDefs.CaseType(c))));
        if (given is not null) foreach (var part in new[] { "frames", "areas", "points" }) model.Remove(part);
        timing.Step("model");
        foreach (var (name, drawn) in PackSession.Keep(e, "drawing", () => { var o = new JsonObject(); Drawing.AddTo(o, e, points, assign: given is null); return o; })) model[name] = drawn?.DeepClone();
        timing.Step("drawing");

        var known = given?.Known ?? (withTables ? e.Tables() : []);
        // The first thing a large model's run shows: the model with the tables read when they are opened, and no other.
        if (onlyLater && later is not null) known = known.Where(later).ToList();
        // Tables a caller leaves out (leaveOut), named in the notes.
        if (leaveOut is not null && known.Where(t => !t.Empty && leaveOut(t)).Select(t => t.Name).Distinct().ToList() is { Count: > 0 } out1)
        {
            known = known.Where(t => !leaveOut(t)).ToList();
            notes.Add($"Not read in this version: {string.Join(", ", out1)} (as many rows as the shell forces; Ahmed 2026-11-29, next).");
        }
        timing.Step("table list");
        var wanted = new List<TableName>();
        foreach (var name in UsualTables.Where(n => !quick || Quick(n)))
            if (known.FirstOrDefault(t => !t.Empty && (ResultTools.Norm(t.Name) == ResultTools.Norm(name) || ResultTools.Norm(t.Key) == ResultTools.Norm(name))) is { } t && (later is null || !later(t))) wanted.Add(t);
        // The tables read when they are opened (a large model's joint and member results, EngineRun): named in the
        // manifest so the Viewer lists them and asks for the load case it shows.
        if (later is not null && withTables)
            manifest["deferred"] = new JsonArray(known.Where(t => !t.Empty && later(t)).DistinctBy(t => t.Key).Select(t => (JsonNode)t.Name).ToArray());
        // SAP2000's shell design comes after the first results are on the model: 54 s on S1, 144,648 rows (the coordinator for Ahmed, 2027-01-02).
        wanted.AddRange(known.Where(t => !t.Empty && (DesignResults.IsDesignTable(t.Name) || DesignResults.IsWallTable(t.Name)) && !(quick && IsSapShellDesign(t.Name))));
        wanted.AddRange(DesignListedEmpty(known, e.Program));
        // Not a table read when it is opened: a large SAP2000 run read its joint and frame results here once more, 145 s of a
        // real model's 12 minutes (P01, 2026-12-24).
        if (!quick) wanted.AddRange(known.Where(t => !t.Empty && ProgramTools.PackTable(e.Program, t.Name) && (later is null || !later(t))));
        foreach (var name in extraTables)
        {
            var t = known.FirstOrDefault(k => string.Equals(k.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(k.Key, name, StringComparison.OrdinalIgnoreCase));
            if (t is null) notes.Add($"There is no table '{name}', so it was left out.");
            else wanted.Add(t);
        }
        if (cases.Count == 0 && combos.Count == 0) { cases = e.LoadCases(); combos = e.Combos(); }
        if (buildCombos is not null) buildCombos = Combos.AsRan(e, buildCombos, combos);
        // those that add nonlinear load cases step by step are read with the load cases, the others built from them (Ahmed 2027-01-01)
        var whole = buildCombos is null ? [] : Combos.Whole(buildCombos).Where(combos.Contains).ToList();
        // A large Engine run: the load assignments are the engineer's input, held by the model that ran (ran), and took ETABS
        // 10 minutes to list. Only those the program lists are taken, so none is shown that it does not have.
        if (ran is not null)
        {
            TableData? Read(string name)
            {
                try { return known.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } t ? timing.Read(e, t, cases, combos) : null; }
                catch (EtabsException) { return null; } // asked again in its turn, and named in the notes there
            }
            timing.Own = OwnLoads.Of(ran, e.Program, info.Force, info.Length, Read, info.File);
            var taken = known.Where(t => !t.Empty && timing.Own.ContainsKey(t.Name)).Select(t => t.Name).ToList();
            if (taken.Count > 0) notes.Add($"Taken from the model that ran, not asked of {e.Program.Name}: {string.Join(", ", taken)}.");
        }
        // The mesh's tables of a large Run come from its own files, with the objects' names from tables that are read in any case (fault F105, 2027-01-02).
        if (Meshed is { } meshed && !quick && known.Any(t => !t.Empty && t.Name.Equals(MeshTables.Areas, StringComparison.Ordinal)))
        {
            TableData? Held(string name) => known.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } t ? timing.Read(e, t, cases, combos) : null;
            string? why = null;
            Dictionary<string, TableData>? made = null;
            try { made = meshed.Mesh([.. Levels(e, points).Select(s => (s.Name, s.Elevation))], Held("Area Assignments - Summary"), Held("Frame Assignments - Summary"), Held("Joint Assignments - Summary"), info.Length, out why); }
            catch (Exception ex) when (ex is EtabsException or ArgumentException or IndexOutOfRangeException or InvalidDataException or IOException) { why = ex.Message; }
            if (made is not null)
            {
                var all = new Dictionary<string, TableData>(timing.Own ?? new Dictionary<string, TableData>(), StringComparer.OrdinalIgnoreCase);
                foreach (var (name, t) in made) all[name] = t;
                timing.Own = all;
                notes.Add($"Made from the analysis model the Run wrote, not asked of {e.Program.Name}: {string.Join(", ", made.Keys)}.");
            }
            else notes.Add($"The tables of the mesh are read from {e.Program.Name}: {why ?? "they could not be made from the Run's own files"}.");
        }
        var tables = new JsonObject();
        var shellDesign = ShellDesignFor(e, known, combos, notes);
        // A large Run's slow design tables come after every other: ETABS 23.2 took 185 s over the punching of the large building, before the stories
        // were on the model, and gave the preferences and overwrites only after it (fault F105, 2027-01-02). The first results are without them.
        var behind = later is null ? [] : wanted.DistinctBy(t => t.Key).Where(t => PackTables.Slow(t.Name)).ToList();
        void Take(IEnumerable<TableName> some)
        {
        foreach (var t in some)
            {
                TableData data;
                // A large Engine run's joint and member tables: for its envelope combinations only, none when it has none.
                var objects = objectCombos is not null && Later(t);
                if (objects && objectCombos!.Count == 0) continue;
                // Joint and member tables of an Engine run: for the load cases only (Ahmed 2026-11-29: the combinations are built from them).
                var onlyCases = objectCasesOnly && Later(t);
                if (PackTables.Kind(t) is null or "result" && !DesignResults.IsDesignTable(t.Name) && PastBudget() || TooSlow(t.Name)) { cutForTime.Enqueue(t.Name); continue; }
                // A table of sums of the load cases (story, base forces...) of a large Engine run: read for the load cases, its
                // combinations built from them (Ahmed 2026-12-02: the program's time went into working out 497 combinations).
                var sum = buildCombos is not null && Combos.IsSumTable(t.Name) && combos.Count > 0;
                try { data = objects ? timing.Read(e, t, [], objectCombos!) : onlyCases ? timing.Read(e, t, cases, []) : sum ? Combos.WithCombos(timing.Read(e, t, cases, whole), buildCombos!, combos, notes, t.Name)
                    : shellDesign is not null && IsSapShellDesign(t.Name) ? timing.Read(e, t, [], shellDesign) : timing.Read(e, t, cases, combos); }
                catch (EtabsException ex) { notes.Add($"'{t.Name}' could not be read ({ex.Message})."); continue; }
                if (data.Rows.Count == 0) continue;
                if (shellDesign is not null && IsSapShellDesign(t.Name) && WithoutCombos(t.Name, data, shellDesign, e.Program.Name) is { } few) fewer.Add((t.Name, few));
                tables[t.Name] = TableJson(t.Name, data, DesignResults.IsDesignTable(t.Name) ? Math.Max(mostRows, DesignMostRows) : mostRows, notes, null);
            }
        }
        Take(wanted.DistinctBy(t => t.Key).Except(behind));
        timing.Step("usual tables");
        if (withTables && !quick) AddEverything(e, known, wanted, cases, combos, tables, mostRows, notes, manifest, timing, helpers, later, envelopes, objectCombos, objectCasesOnly, cutForTime, buildCombos);
        if (!quick) Take(behind);
        if (buildCombos is not null && tables.Select(t => t.Key).Any(Combos.IsSumTable)) manifest["combinations_built"] = new JsonArray(tables.Select(t => t.Key).Where(Combos.IsSumTable).Select(n => (JsonNode)n).ToArray());
        timing.Step("every other table");
        if (!cutForTime.IsEmpty)
        {
            var cut = cutForTime.Distinct().ToList();
            manifest["left_out_for_time"] = new JsonArray(cut.Select(n => (JsonNode)n).ToArray());
            notes.Add($"{cut.Count} result tables were not read, to keep the results read within {ResultsBudget?.TotalMinutes:0} minutes: " +
                      $"{string.Join(", ", cut.Take(12))}{(cut.Count > 12 ? $" and {cut.Count - 12} more" : "")}. Open them in {e.Program.Name}, or read them with read_table.");
        }
        Interlocked.Exchange(ref _resultsUntil, 0);
        // Tables read a load case at a time that took longer than one table may (ComEtabs.PagedTableBudget): named.
        notes.AddRange(Etabs.ComEtabs.TakeCuts());
        notes.AddRange(fewer.Where(f => !notes.Any(n => n.Contains($"'{f.Name}'", StringComparison.Ordinal) && n.Contains("left out", StringComparison.Ordinal))).Select(f => f.Said).ToList());
        if (withTables && tables.Count + (given?.Tables ?? 0) <= 1 && !info.Locked) notes.Add("The analysis has not been run, so the pack holds the model without results.");
        if (withTables) manifest["design"] = AddDesign(e, info, known, tables, designFiles ?? [], Math.Max(mostRows, DesignMostRows), notes,
            savedConnections: info.Locked && by != "CSI ProMax Engine"); // a run reads them itself, from the copy it saves after its own design: before that the copy can hold an older design's
        timing.Step("design");
        // The pushovers' steps as the program's own curve window takes them (its tables do not have them).
        if (withTables && !quick && info.Locked && PushoverPack.Make(e, info, known, tables) is { } pushovers) manifest["pushover_steps"] = pushovers;
        if (withTables && (areas.Any(a => a.Kind == "wall") || tables.Select(t => t.Key).Any(n => DesignResults.FamilyOf(n) is { On: "pier" or "spandrel" })))
            model["wall_labels"] = DesignResults.WallLabels(e, known, notes);
        else if (e is OfflineEtabs) model["wall_labels"] = DesignResults.WallLabels(e, [], notes);

        // The comments and checks are copied in: a run writes several packs with the same ones, and a node can only be in one
        // ("The node already has a parent" stopped the timed Run of a small model on Ahmed's PC, 2026-12-23).
        var content = new JsonObject { ["manifest"] = manifest, ["model"] = model, ["checks"] = checks?.DeepClone(), ["comments"] = comments?.DeepClone() ?? new JsonArray(), ["tables"] = tables };
        // What stops the analysis, as the checker found it when the pack was made: the Viewer lists and marks it.
        if (instabilities && !quick && frames.Count + areas.Count <= StabilityPackLimit)
        {
            // A large Run's model is the one the Engine holds: asked of the program joint by joint, frame by frame and area by area it was some 30,000 calls, over 6 minutes
            // with neither program at work, and the run window said "Analyzing" all the while (the large building on bda278511, 2027-01-02).
            try
            {
                var checkedModel = ran is null ? StabilityTools.Read(e) : CsiProMax.Checks.Stability.FromStructural.Read(ran, e.Program.Key);
                content["instabilities"] = StabilityTools.Json(CsiProMax.Checks.Stability.StabilityCheck.Run(checkedModel), e.Program, e is OfflineEtabs || ran is not null);
            }
            catch (Exception ex) when (ex is EtabsException or InvalidOperationException or ArgumentException) { notes.Add($"The instability check could not be made for the pack ({ex.Message})."); }
        }
        timing.Step("labels and instabilities");
        manifest["timing"] = timing.Json();
        manifest["read_rows"] = timing.ReadRows();
        if (withTables && manifest["timing"]!["seconds"]!.GetValue<double>() > MostTime.TotalSeconds)
            notes.Add($"The pack took {manifest["timing"]!["seconds"]} s to read from {e.Program.Name}, more than {MostTime.TotalMinutes:0} minutes: manifest.json's \"timing\" names the slowest tables.");
        // What the pack says about itself (tables read in parts, cut, left out or refused), for the Viewer and the checks.
        manifest["notes"] = new JsonArray(notes.Select(n => (JsonNode)n).ToArray());
        return new Built(zip ? ZipOf(content) : [], content, frames.Count, areas.Count, tables.Select(t => t.Key).ToList(), notes);
    }

    /// <summary>
    /// What the program has that the pack does not (Ahmed 2026-11-27: the results of an analysis or a design "complete,
    /// no way to lose anything"): every result, design and design-input table the program lists for this model, read
    /// from it (inside the pack's read session, so from what the pack read), against the pack's table of that name:
    /// a table with rows that is not in the pack, a row or a field fewer, or rows left out. Empty when nothing is lost.
    /// Call it while the program is still open, with the cases and combinations the pack was built with.
    /// </summary>
    public static List<string> Missing(ICsiLink e, JsonObject content, IReadOnlyList<string> cases, IReadOnlyList<string> combos)
    {
        if (cases.Count == 0 && combos.Count == 0) { cases = e.LoadCases(); combos = e.Combos(); }
        var tables = content["tables"] as JsonObject ?? [];
        var read = content["manifest"]?["read_rows"] as JsonObject;
        var parts = (content["manifest"]?["notes"] as JsonArray ?? []).Select(n => n?.ToString() ?? "").Where(n => n.Contains("at a time", StringComparison.Ordinal)).ToList();
        var lost = new List<string>();
        var readEmpty = DesignListedEmpty(e.Tables(), e.Program).Select(t => t.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shellDesign = ShellDesignFor(e, e.Tables(), combos, null);
        foreach (var t in e.Tables().DistinctBy(t => t.Key))
        {
            var kind = PackTables.Kind(t);
            if (kind is null && !DesignResults.IsDesignTable(t.Name) && !DesignResults.IsWallTable(t.Name)) continue;
            var held = tables[t.Name] as JsonObject;
            // A table the program lists as empty is not the model's (the pack leaves it out the same way): ETABS 23.2 lists
            // the design preferences of every code not in use as empty and still gives each its row of defaults, and
            // reading all 249 of them counted them as lost and took the field test's pack past 3 minutes (0.4.73).
            if (held is null && t.Empty && !readEmpty.Contains(t.Key)) continue;
            if (held is not null && held["left_out"] is { } cut) { lost.Add($"'{t.Name}': {cut} rows left out"); continue; }
            // A table read a load case at a time is not read whole again to count it: its rows came from the program.
            if (held is not null && parts.Any(n => n.Contains($"'{t.Name}'", StringComparison.Ordinal))) continue;
            // A table the pack read from the program (it or a helper window): the pack must hold every row it was given.
            if (held is not null && read?[t.Name]?.GetValue<int>() is int given)
            {
                var have = (held["rows"] as JsonArray)?.Count ?? 0;
                if (have < given) lost.Add($"'{t.Name}': {have} of {given} rows");
                continue;
            }
            TableData data;
            try { data = shellDesign is not null && IsSapShellDesign(t.Name) ? ReadTable(e, t.Key, [], shellDesign) : ReadTable(e, t.Key, cases, combos); }
            catch (EtabsException) { if (held is null && !t.Empty) lost.Add($"'{t.Name}': not in the pack, and the program would not give it"); continue; }
            if (data.Rows.Count == 0) continue;
            if (held is null) { lost.Add($"'{t.Name}': {data.Rows.Count} rows, not in the pack"); continue; }
            var rows = (held["rows"] as JsonArray)?.Count ?? 0;
            if (rows < data.Rows.Count) lost.Add($"'{t.Name}': {rows} of {data.Rows.Count} rows");
            var fields = (held["fields"] as JsonArray ?? []).Select(f => f?.ToString() ?? "").ToHashSet(StringComparer.Ordinal);
            var gone = data.Fields.Where(f => f.Length > 0 && !fields.Contains(f)).ToList();
            if (gone.Count > 0) lost.Add($"'{t.Name}': fields {string.Join(", ", gone)} not in the pack");
        }
        return lost;
    }

    /// <summary>
    /// What is said of a design table that came back with fewer combinations than it was asked for; null when all are in it. The results check
    /// (<see cref="ResultsCheck"/>) takes it into the Run's report: model P01's shell design held 2 of 7 and nothing was said (2027-01-01).
    /// </summary>
    internal static string? WithoutCombos(string table, TableData data, IReadOnlyList<string> asked, string program)
    {
        var at = data.Fields.ToList().FindIndex(f => ResultTools.Norm(f) == "outputcase");
        if (at < 0) return null;
        var have = data.Rows.Where(r => at < r.Length).Select(r => r[at]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var not = asked.Where(c => !have.Contains(c)).ToList();
        return not.Count == 0 ? null : $"'{table}' is without {string.Join(", ", not.Take(12))}{(not.Count > 12 ? $" and {not.Count - 12} more" : "")} ({asked.Count - not.Count} of {asked.Count} combinations came back): show them in {program}.";
    }

    internal static bool IsSapShellDesign(string table) => table.StartsWith("Concrete Shell Design ", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The combinations SAP2000's concrete shell design is read for, null for every load case and combination. SAP2000 designs the
    /// shells for whatever load case is selected for its tables and has no list of design combinations for them, so a Run brought
    /// 206,640 rows, most of them a "design" for Dead or Live alone, where its one combination has 20,664 (model O4, 2026-12-30). Read:
    /// the combinations of the model's own Area Design Requests when it has any, else its combinations; a model with none keeps every load case.
    /// </summary>
    internal static IReadOnlyList<string>? ShellDesignFor(ICsiLink e, IReadOnlyList<TableName> known, IReadOnlyList<string> combos, List<string>? notes)
    {
        if (e.Program.Key != CsiProgram.Sap2000.Key || combos.Count == 0 || !known.Any(t => !t.Empty && IsSapShellDesign(t.Name))) return null;
        List<string> asked = [];
        if (known.FirstOrDefault(t => !t.Empty && t.Name.Equals("Area Design Requests", StringComparison.OrdinalIgnoreCase)) is { } requests)
            try
            {
                var data = ReadTable(e, requests.Key, [], []);
                var at = data.Fields.ToList().FindIndex(f => f.Equals("LoadCombo", StringComparison.OrdinalIgnoreCase));
                if (at >= 0) asked = combos.Where(c => data.Rows.Any(r => at < r.Length && string.Equals(r[at], c, StringComparison.OrdinalIgnoreCase))).ToList();
            }
            catch (EtabsException) { } // the combinations then, as for a model without requests
        var read = asked.Count > 0 ? asked : combos;
        notes?.Add($"The concrete shell design is for the {(asked.Count > 0 ? "combinations of the model's Area Design Requests" : "model's combinations")} ({string.Join(", ", read.Take(8))}{(read.Count > 8 ? ", ..." : "")}), not for the load cases one by one.");
        return read;
    }

    /// <summary>
    /// Design tables the program lists as empty that are read all the same: ETABS 23.2 listed "Concrete Beam Design -
    /// Flexural Stress Check - Long Term / Normal / Transfer" as empty and gave 708 rows each (0.4.73 full test), so the
    /// pack left real design results out. Read: every such table of a design family that has data, unless it is of a
    /// design code other than the ones that family's tables with data are of (ETABS lists a table per code, all codes).
    /// A code's second table is of the same code: "AISC 360-16 Castellatd/Cellular" had 16 rows and was left out (2026-12-24).
    /// SAFE's slab, strip and punching results name no code and are asked for whatever SAFE's list says: ETABS lists its punching rows
    /// as empty and SAP2000 every design table, so a SAFE design would else come back as none. No designed SAFE file was seen yet (2026-12-24).
    /// </summary>
    internal static IReadOnlyList<TableName> DesignListedEmpty(IReadOnlyList<TableName> known, CsiProgram? program = null)
    {
        var with = known.Where(t => !t.Empty && DesignResults.IsDesignTable(t.Name)).ToList();
        var codes = with.GroupBy(t => DesignResults.FamilyOf(t.Name)!.Key)
            .ToDictionary(g => g.Key, g => g.Select(t => CodeOf(t.Name)).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase));
        // The punching table is the only one of its kind and names no code: ETABS 23.2 listed it as empty after a slab design
        // and gave its 40 rows (Ahmed's PC, 2026-12-24), so once any design has data it is asked for.
        return known.Where(t => t.Empty && !SapDetails(t.Name) && DesignResults.FamilyOf(t.Name) is { } f
                && (program?.Key == CsiProgram.Safe.Key && (f == DesignResults.Punching || f == DesignResults.Slab) && CodeOf(t.Name) is null
                    || f == DesignResults.Punching && with.Count > 0 && CodeOf(t.Name) is null || codes.TryGetValue(f.Key, out var used)
                && (CodeOf(t.Name) is not { } code || used.Count == 0 || used.Contains(code) || used.Any(u => code.StartsWith(u + " ", StringComparison.OrdinalIgnoreCase)))))
            .DistinctBy(t => t.Key).ToList();
    }

    /// <summary>
    /// The design's own tables, read before any other once a design is done: the summaries and the envelopes first, then the rest of them. The session keeps
    /// what is read, so the packs after it do not ask again. On the large building of 2027-01-01 they take the program about 6 s and 6 s more, but they
    /// were read behind the story tables and shown 144 s after the design (Ahmed, the same day: the user must not feel any difference after the design).
    /// </summary>
    internal static IEnumerable<List<(string Name, TableData Data)>> DesignFirst(ICsiLink e, Func<bool> stop)
    {
        var known = e.Tables().Where(t => !t.Empty && (DesignResults.IsDesignTable(t.Name) && !IsSapShellDesign(t.Name) || DesignResults.IsWallTable(t.Name))).DistinctBy(t => t.Key).ToList();
        if (!known.Any(t => DesignResults.IsDesignTable(t.Name))) yield break;
        IReadOnlyList<string> cases = e.LoadCases(), combos = e.Combos();
        var timing = new Timing();
        // The quick ones first: on the large building the walls' summary took ETABS 0.3 s, the joints' 0.5, the columns' 1.2 and the beams' (24,581 rows) 4.8,
        // and nothing was on the model before the beams' were here (Run of 2027-01-01, 7 s). The labels' and sections' own definitions wait for the rest.
        static int Turn(string name)
        {
            bool Has(string word) => name.Contains(word, StringComparison.OrdinalIgnoreCase);
            if (DesignResults.IsWallTable(name)) return Has("Assign") ? 0 : 9;
            if (!Has("Summary") && !Has("Envelope")) return 10;
            return (Has("Wall") || Has("Pier") || Has("Spandrel") ? 1 : Has("Joint") ? 2 : Has("Column") ? 3 : 4) + (Has("Summary") ? 0 : 4);
        }
        foreach (var some in known.OrderBy(t => Turn(t.Name)).GroupBy(t => Turn(t.Name) is 0 or 1 ? 1 : Turn(t.Name)))
        {
            // What is read is shown every 2 seconds, not when the last one is here.
            var (read, since) = (new List<(string, TableData)>(), System.Diagnostics.Stopwatch.StartNew());
            foreach (var t in some)
            {
                if (stop()) yield break;
                if (read.Count > 0 && since.Elapsed.TotalSeconds >= 2) { yield return read; read = []; since.Restart(); }
                try { if (timing.Read(e, t, cases, combos) is { Rows.Count: > 0 } data) read.Add((t.Name, data)); }
                catch (EtabsException) { /* asked again in its turn, and named in the notes there */ }
            }
            if (read.Count > 0) yield return read;
        }
    }

    /// <summary>SAP2000's second set of design tables ("Steel Details 1 - Summary Data - AISC 360-16"): all 23 came back blank for a
    /// model with every design run (SAP2000 26.3, 2026-12-24), a third of a second each, so they are read only when it says they have data.</summary>
    private static bool SapDetails(string table) =>
        table.IndexOf(" Details ", StringComparison.OrdinalIgnoreCase) is > 0 and var at && at + 9 < table.Length && char.IsAsciiDigit(table[at + 9]);

    /// <summary>The design code a table is named for: its last " - " part when that has a figure in it ("ACI 318-19",
    /// "Hong Kong CP2013", "Eurocode 2-2004"), else none ("Long Term").</summary>
    internal static string? CodeOf(string table)
    {
        var at = table.LastIndexOf(" - ", StringComparison.Ordinal);
        if (at < 0) return null;
        var last = table[(at + 3)..].Trim();
        return last.Any(char.IsDigit) ? last : null;
    }

    /// <summary>
    /// The .cpmx of a pack's content. Build makes it at once unless asked not to (zip: false): a pack read from a copy
    /// in a hidden program is zipped after that program is closed, so it holds a licence only while it reads.
    /// </summary>
    public static byte[] ZipOf(JsonObject content)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            Add(zip, "manifest.json", content["manifest"]!.AsObject());
            Add(zip, "model.json", content["model"]!.AsObject());
            if (content["checks"] is JsonObject checks) Add(zip, "checks.json", checks);
            if (content["instabilities"] is JsonObject found) Add(zip, "instabilities.json", found);
            if (content["surfaces"] is JsonObject surfaces) Add(zip, "surfaces.json", surfaces);
            if (content["details"] is JsonObject details) Add(zip, "details.json", details);
            Add(zip, "comments.json", content["comments"] as JsonArray ?? []);
            var n = 0;
            foreach (var (_, table) in content["tables"] as JsonObject ?? []) AddTable(zip, $"tables/{++n:000}", table!.AsObject());
        }
        return stream.ToArray();
    }

    /// <summary>The pack with its .cpmx made (after <c>Build(..., zip: false)</c>); as it is when it has one.</summary>
    public static Built Zipped(Built built) => built.Zip.Length > 0 ? built : built with { Zip = ZipOf(built.Content) };

    /// <summary>The worked out results of an ETABS Run whose own files give the tables of its mesh (<see cref="MeshTables"/>); null to read those tables.</summary>
    internal static SolvedResults? Meshed { get; set; }

    /// <summary>The tables a large ETABS Run already made from its files: only a proof of them is read. Null to read them in full.</summary>
    internal static WorkedTables? Worked { get; set; }

    /// <summary>Makes the punching table of a large ETABS Run from its saved file (<see cref="PunchingTable"/>); null to read it.</summary>
    internal static Func<ICsiLink, TableName, TableData?>? Punching { get; set; }

    /// <summary>Whether the piers' and spandrels' design forces are made once everything else is read (<see cref="DesignForces"/>), and so not asked for.</summary>
    internal static bool WallForces { get; set; }

    /// <summary>How long a program still busy with a table it was given up on is waited for, before the tables after it are asked for again.</summary>
    internal static TimeSpan AnswerMost { get; set; } = TimeSpan.FromMinutes(10);

    private static bool Answers(ICsiLink e, TimeSpan most)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try { e.Raw("ask whether it answers", m => (object?)m.GetModelIsLocked()); return true; }
            catch (EtabsException ex) when (ex.NoAnswer) { if (watch.Elapsed >= most) return false; Thread.Sleep(TimeSpan.FromSeconds(Math.Min(5, most.TotalSeconds / 20))); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return true; }
        }
    }

    /// <summary>The result tables an Engine run makes itself instead of reading them here: named as left out until it has. Null for none.</summary>
    internal static Func<string, bool>? Made { get; set; }

    /// <summary>
    /// Every other result, design and design-input table that has data (<see cref="PackTables"/>), within the pack's
    /// total of rows, and the steps of time history and nonlinear cases. What did not fit is named in the manifest, so
    /// the Viewer can say which tables to ask for.
    /// </summary>
    private static void AddEverything(ICsiLink e, IReadOnlyList<TableName> known, IReadOnlyList<TableName> wanted, IReadOnlyList<string> cases,
        IReadOnlyList<string> combos, JsonObject tables, int mostRows, List<string> notes, JsonObject manifest, Timing timing, Packs.PackHelpers? helpers = null, Func<TableName, bool>? later = null, bool envelopes = false, IReadOnlyList<string>? objectCombos = null, bool objectCasesOnly = false, ConcurrentQueue<string>? cutForTime = null,
        IReadOnlyDictionary<string, Combos.Def>? buildCombos = null)
    {
        cutForTime ??= new();
        if (later is not null) known = known.Where(t => !later(t)).ToList();
        // The cases left out of the Run, by the program's own status: the page does not begin with one of them (F127, 2027-01-02).
        if (e is not (OfflineEtabs or MemoryEtabs) && EtabsTools.CasesWithoutResults(e) is { Count: > 0 } none) manifest["cases_without_results"] = new JsonArray(none.Select(c => (JsonNode)c).ToArray());
        if (objectCasesOnly)
        {
            manifest["object_results_for"] = "load cases";
            notes.Add("Joint and member results are for the load cases only; the combinations are built from them later (Ahmed 2026-11-29). The story, base, modal, pier and design results are for every load case and combination.");
        }
        if (objectCombos is not null)
        {
            manifest["object_results_for"] = new JsonArray(objectCombos.Select(c => (JsonNode)c).ToArray());
            if (objectCombos.Count == 0) known = known.Where(t => !Later(t)).ToList();
            notes.Add(objectCombos.Count == 0
                ? "The model has no envelope combinations, so no joint and member results are in the pack: the story, base, modal, pier and design results are, for every load case and combination (Ahmed 2026-11-29)."
                : $"Joint and member results are for the envelope combinations only ({string.Join(", ", objectCombos.Take(8))}{(objectCombos.Count > 8 ? ", ..." : "")}); the story, base, modal, pier and design results are for every load case and combination (Ahmed 2026-11-29).");
        }
        // Which load cases and combinations a table is read for: a joint or member results table of a large model is
        // read for its envelope combinations only (objectCombos).
        (IReadOnlyList<string>, IReadOnlyList<string>) For(TableName t) => ModalOnly(t, tables) is { } modal ? (modal, []) : objectCombos is { Count: > 0 } && Later(t) ? ([], objectCombos) : objectCasesOnly && Later(t) ? (cases, []) : (cases, combos);
        if (helpers is { Asked: > 0 }) ReadTogether(e, known, wanted, For, tables, notes, timing, helpers, envelopes, cutForTime);
        var left = new JsonArray();
        // The results and the inputs beside them each have their own total, so that a model with many result rows
        // still brings its load assignments and design inputs (0.4.49: SAP2000's Load Assigns were greyed out).
        var budget = new Dictionary<string, int> { ["result"] = PackTables.TotalMostRows, ["input"] = PackTables.InputMostRows };
        // The modes' tables together: they are read for other load cases than the rest, so the selection changes once.
        // What is asked for while the program is still busy with the table before comes back without an answer, not empty: it is asked for
        // again when the program answers (the large building's design preferences, fault F105, 2027-01-02).
        var unanswered = new List<TableName>();
        void Take(IEnumerable<TableName> some, bool last)
        {
            foreach (var t in some)
            {
                if (tables.ContainsKey(t.Name)) continue;
                var kind = PackTables.Kind(t) ?? "result";
                if (budget[kind] <= 0) { left.Add((JsonNode)t.Name); continue; }
                var own = timing.Own?.ContainsKey(t.Name) == true;
                if (own && kind == "result") { /* no time of the program's */ }
                else if (kind == "result" && PastBudget()) { cutForTime.Enqueue(t.Name); continue; }
                if (TooSlow(t.Name)) { cutForTime.Enqueue(t.Name); continue; }
                // one a large model's run makes itself once the other tables are in (DiaphragmTable, 2026-12-31)
                if (kind == "result" && Made?.Invoke(t.Name) == true) { cutForTime.Enqueue(t.Name); continue; }
                // a run with a time limit reads the modes' slow table after its checks, where it may take longer (ResultsCheck.DirectionMost)
                if (Interlocked.Read(ref _resultsUntil) > 0 && ModalTurn(t, tables) == 2) { cutForTime.Enqueue(t.Name); continue; }
                TableData data;
                var (tc, tk) = For(t);
                // A table of sums of the load cases: read for them, its combinations built (as in the usual tables above).
                var built = buildCombos is not null && Combos.IsSumTable(t.Name) && tk.Count > 0 ? tk : null;
                if (built is not null) tk = Combos.Whole(buildCombos!).Where(tk.Contains).ToList();
                try { data = TooBig(e, t, known, tc, tk, tables, timing) ? ByCase(e, t, tc, tk, timing, notes, tables) : timing.Read(e, t, tc, tk); }
                catch (EtabsException ex) when (ex.NoAnswer && !last) { unanswered.Add(t); continue; }
                catch (EtabsException ex) { notes.Add($"'{t.Name}' could not be read ({ex.Message})."); continue; }
                if (built is not null) data = Combos.WithCombos(data, buildCombos!, built, notes, t.Name);
                if (data.Rows.Count == 0) continue;
                var most = Math.Min(mostRows, budget[kind]);
                tables[t.Name] = TableJson(t.Name, data, most, notes, kind == "input" ? "input" : null);
                budget[kind] -= Math.Min(data.Rows.Count, most);
            }
        }
        Take(PackTables.More(known, wanted).OrderBy(t => PackTables.Slow(t.Name) && timing.Own?.ContainsKey(t.Name) != true).ThenBy(t => ModalTurn(t, tables)).ToList(), last: false);
        if (unanswered.Count > 0)
        {
            // The one it was busy with goes last: it may take as long again.
            if (Answers(e, AnswerMost)) Take([.. unanswered.Skip(1), unanswered[0]], last: true);
            else notes.Add($"{e.Program.Name} did not answer any more, so these tables were not read: {string.Join(", ", unanswered.Select(t => t.Name))}.");
        }
        timing.Step("results and inputs");
        if (later is not null) notes.Add("The joint and member results are read when they are opened, a load case at a time, so the step-by-step tables of time history and nonlinear cases are not in the pack.");
        // Ahmed 2026-11-29: "let it be envelopes only for now until we find a way for the per step": an Engine run reads no
        // step by step tables, even for the plots.
        else if (envelopes) notes.Add("Envelopes only: the step by step tables of multi-step, time history and nonlinear cases are not in the pack (Ahmed 2026-11-29, for now).");
        else if (PackTables.AddSteps(e, known, cases, combos, tables, mostRows, notes, (name, data, most) => TableJson(name, data, most, notes, null)) is { } steps) manifest["step_output"] = steps;
        timing.Step("time history steps");
        if (left.Count > 0)
        {
            manifest["left_out_tables"] = left;
            notes.Add($"{left.Count} more result tables did not fit in the pack ({string.Join(", ", left.Take(8).Select(n => n!.GetValue<string>()))}{(left.Count > 8 ? ", ..." : "")}): make the pack again with those tables named, or with fewer load cases.");
        }
    }

    /// <summary>
    /// The result tables read by the window that ran the model and the helper windows at once, each a different table
    /// (<see cref="Packs.PackHelpers"/>), the largest first, into <paramref name="tables"/> in the pack's usual order.
    /// Design and input tables stay with the window that ran the model: a design is in it alone until it is saved. A
    /// table a helper could not give is read by that window. Whatever is left is read after, as before.
    /// </summary>
    private static void ReadTogether(ICsiLink e, IReadOnlyList<TableName> known, IReadOnlyList<TableName> wanted,
        Func<TableName, (IReadOnlyList<string> Cases, IReadOnlyList<string> Combos)> forTable, JsonObject tables, List<string> notes, Timing timing, Packs.PackHelpers helpers, bool envelopes = false, ConcurrentQueue<string>? cutForTime = null)
    {
        cutForTime ??= new();
        var todo = PackTables.More(known, wanted).Where(t => !tables.ContainsKey(t.Name)).ToList();
        bool Shared(TableName t) => PackTables.Kind(t) == "result" && !DesignResults.IsDesignTable(t.Name) && !DesignResults.IsWallTable(t.Name);
        var shared = new ConcurrentQueue<TableName>(todo.Where(Shared).OrderByDescending(Heavy));
        var own = new ConcurrentQueue<TableName>(); // what a helper could not give
        var got = new ConcurrentDictionary<string, TableData>(StringComparer.Ordinal);
        var byHelper = 0;
        void Note(string n) { lock (notes) notes.Add(n); }
        TableData ReadOne(ICsiLink by, TableName t)
        {
            // Past the results budget a result table is not started (an empty table is left out of the pack).
            if (PastBudget()) { cutForTime.Enqueue(t.Name); return new TableData([], []); }
            if (TooSlow(t.Name)) { cutForTime.Enqueue(t.Name); return new TableData([], []); }
            var (cases, combos) = forTable(t);
            return TooBig(by, t, known, cases, combos, new JsonObject(), timing) ? ByCase(by, t, cases, combos, timing, notes, tables) : timing.Read(by, t, cases, combos);
        }
        var helperThreads = new List<Thread>();
        var feeder = new Thread(() =>
        {
            foreach (var link in helpers.AsReady())
            {
                var h = new Thread(() =>
                {
                    // The helper's own copy gives multi-step cases as the window that ran the model does (envelopes, Ahmed 2026-11-29).
                    using var steps = envelopes ? PackTables.MultistepEnvelopes(link, null) : null;
                    using var session = Etabs.PackSession.Start(link);
                    while (shared.TryDequeue(out var t))
                    {
                        try { got[t.Name] = ReadOne(link, t); Interlocked.Increment(ref byHelper); }
                        catch (Exception ex) when (ex is EtabsException or System.Runtime.InteropServices.COMException or InvalidOperationException)
                        {
                            own.Enqueue(t);
                            if (ex is not EtabsException) break; // the helper went away: it takes no more
                        }
                    }
                }) { IsBackground = true, Name = "CSI ProMax pack helper read" };
                // Started inside the lock: the window that ran the model may join it as soon as it is on the list
                // ("Thread has not been started", a test run on 2026-11-29).
                lock (helperThreads) { h.Start(); helperThreads.Add(h); }
            }
        }) { IsBackground = true, Name = "CSI ProMax pack helpers" };
        feeder.Start();
        // The window that ran the model reads too, from the same queue, then what only it can give.
        while (shared.TryDequeue(out var t) || own.TryDequeue(out t))
        {
            try { got[t.Name] = ReadOne(e, t); }
            catch (EtabsException ex) { Note($"'{t.Name}' could not be read ({ex.Message})."); }
        }
        // Helpers still starting are not waited for once the queue is empty; those reading are.
        List<Thread> reading;
        lock (helperThreads) reading = helperThreads.ToList();
        foreach (var h in reading) h.Join();
        while (own.TryDequeue(out var t))
        {
            try { got[t.Name] = ReadOne(e, t); }
            catch (EtabsException ex) { Note($"'{t.Name}' could not be read ({ex.Message})."); }
        }
        foreach (var t in todo)
            if (got.TryGetValue(t.Name, out var data) && data.Rows.Count > 0)
                tables[t.Name] = TableJson(t.Name, data, int.MaxValue, notes, null);
        timing.Helpers = new JsonObject
        {
            ["asked"] = helpers.Asked, ["tables_by_helpers"] = byHelper,
            ["said"] = new JsonArray(helpers.Said.Select(x => (JsonNode)x).ToArray()),
        };
        timing.Step("results read together");
    }

    /// <summary>How large a result table is likely to be, to read the largest first: shell, then frame, then joint element results.</summary>
    private static int Heavy(TableName t)
    {
        var n = ResultTools.Norm(t.Name);
        return (n.Contains("shell") || n.Contains("area") ? 4 : 0) + (n.StartsWith("element", StringComparison.Ordinal) ? 2 : 0) + (n.Contains("frame") ? 1 : 0) + (n.StartsWith("joint", StringComparison.Ordinal) ? 1 : 0);
    }

    /// <summary>
    /// SAP2000's frame stresses: a row for every stress point of the section at every station of every case, about
    /// <see cref="StressRowsPerForceRow"/> rows for each row of the frame forces (0.4.67-test1: 215,488 of them for
    /// 79 frames; 0.4.67-test4: the large model's did not come back within 180 s). Read when it fits.
    /// </summary>
    public const string Stresses = "Element Stresses - Frames", StressesFrom = "Element Forces - Frames";

    /// <summary>Rows of <see cref="Stresses"/> for each row of <see cref="StressesFrom"/> (test1: 215,488 / 23,569).</summary>
    public const double StressRowsPerForceRow = 9.2;

    /// <summary>
    /// The most rows asked of the program in one call (about 30,000 rows a second, so under a minute): a bigger table is
    /// read one load case or combination at a time, so that each call comes back (0.4.67-test4: SAP2000 gave nothing of
    /// 6 million rows asked at once within the 3 minutes a call may take) and is not held whole twice in memory.
    /// </summary>
    public const int HeavyMostRows = 1_500_000;

    /// <summary>
    /// How long all the result tables of one pack may take to read, when set (the Engine sets it for a large model).
    /// Past it, the result tables not read yet are left out and named, and the inputs and design are still read, so the
    /// pack is written and the program closed instead of reading on for hours. Ahmed 2026-12-01, "it is 94 and still same
    /// thing": his real model's read (129,816 joints, 111 load cases) went on far past the 6 minutes a large model may take;
    /// on 0.4.92 "Diaphragm Forces" alone took 2 h 27 min (results read trace, 2026-11-29 22:26).
    /// </summary>
    public static TimeSpan? ResultsBudget { get; set; }

    private static long _resultsUntil; // UTC ticks; 0 for no limit

    /// <summary>Whether the results read of this pack is past <see cref="ResultsBudget"/>.</summary>
    internal static bool PastBudget() => Interlocked.Read(ref _resultsUntil) is var until && until > 0 && DateTime.UtcNow.Ticks > until;

    /// <summary>A table a run with a time limit never asks for (<see cref="ResultsCheck.IsFrameDesignForces"/>), however much time is left.</summary>
    private static bool TooSlow(string name) => Interlocked.Read(ref _resultsUntil) > 0 && (ResultsCheck.IsFrameDesignForces(name) || WallForces && WallForcesKept.Is(name));

    /// <summary>A time limit for a table read a load case at a time outside a pack, until disposed.</summary>
    internal static IDisposable Within(TimeSpan most)
    {
        Interlocked.Exchange(ref _resultsUntil, DateTime.UtcNow.Add(most).Ticks);
        return new NoLimit();
    }

    private sealed class NoLimit : IDisposable { public void Dispose() => Interlocked.Exchange(ref _resultsUntil, 0); }

    /// <summary>
    /// How long the pack of a large model may take (Ahmed 2026-11-27: more than 3 minutes "is fine but not much"); the
    /// large-model field step holds it to this.
    /// </summary>
    public static readonly TimeSpan LargeMostTime = TimeSpan.FromMinutes(6);

    /// <summary>A table read one load case, then one combination, at a time: the rows of each, one after the other.</summary>
    /// <param name="tables">The pack's tables so far, when a pack is being made. Its modes' table says how many modes a
    /// modal case has: one whose rows could not come back in one call is left out, last and named, and so is a part the
    /// program does not give or that is past the results budget (P01 of 2026-12-24: SAP2000 did not come back from the
    /// frame stresses of 12 modes in 3 minutes, and the 31 s read for the first load case were lost with it).</param>
    private static TableData ByCase(ICsiLink e, TableName t, IReadOnlyList<string> cases, IReadOnlyList<string> combos, Timing timing, List<string> notes, JsonObject? tables = null)
    {
        // Asked for load cases only, it reads no combination, and the other way round; asked for nothing, it reads them all.
        var every = cases.Count + combos.Count == 0;
        var caseList = every ? e.LoadCases() : cases;
        var comboList = every ? e.Combos() : combos;
        var modes = ModesOf(tables);
        var all = new TablePieces();
        var left = new List<string>();
        EtabsException? last = null;
        long most = 0; // the rows of the largest load case that has no modes
        var read = 0;
        void Part(string name, IReadOnlyList<string> oneCase, IReadOnlyList<string> oneCombo)
        {
            var steps = oneCase.Count > 0 ? modes.GetValueOrDefault(name) : 0;
            if (tables is not null && PastBudget()) { left.Add(name + " (no time left)"); return; }
            if (steps > 0 && most * steps > HeavyMostRows) { left.Add($"{name} ({steps} modes, about {most * steps:N0} rows)"); return; }
            try
            {
                var part = timing.Read(e, t, oneCase, oneCombo);
                if (steps == 0) most = Math.Max(most, part.Rows.Count);
                all.Add(part);
                read++;
            }
            catch (EtabsException ex) when (tables is not null) { last = ex; left.Add($"{name} ({ex.Message})"); }
        }
        foreach (var c in caseList.OrderBy(c => modes.ContainsKey(c) ? 1 : 0)) Part(c, [c], []);
        foreach (var c in comboList) Part(c, [], [c]);
        if (read == 0 && last is not null) throw last;
        lock (notes)
        {
            notes.Add($"'{t.Name}' ({all.Rows:N0} rows) was read one load case or combination at a time ({caseList.Count + comboList.Count} parts).");
            if (left.Count > 0) notes.Add($"'{t.Name}' is without {string.Join(", ", left.Take(12))}{(left.Count > 12 ? $" and {left.Count - 12} more" : "")}: show them in {e.Program.Name}.");
        }
        return all.Whole();
    }

    /// <summary>
    /// The load cases to select for a table of the modes: the modal cases alone, once the pack knows them; null for any other
    /// table. ETABS gives "Modal Participation Factors" of a large model in 0.3 s with only its modal case selected (timed on
    /// 2026-12-24), and no other load case or combination has a row in it.
    /// </summary>
    internal static IReadOnlyList<string>? ModalOnly(TableName t, JsonObject? tables) =>
        t.Name.StartsWith("Modal ", StringComparison.OrdinalIgnoreCase) && ModesOf(tables) is { Count: > 0 } modes ? modes.Keys.ToList() : null;

    /// <summary>
    /// When a table is read: the modes' tables first, then the others, and "Modal Direction Factors" last, which took ETABS over
    /// 2 minutes on a large model for 30 rows even with only its modal case selected (2026-12-24).
    /// </summary>
    internal static int ModalTurn(TableName t, JsonObject? tables) =>
        t.Name.Equals("Modal Direction Factors", StringComparison.OrdinalIgnoreCase) ? 2 : ModalOnly(t, tables) is null ? 1 : 0;

    /// <summary>The modal cases of a pack and how many modes each has, from its table of the modes.</summary>
    private static Dictionary<string, int> ModesOf(JsonObject? tables)
    {
        if (tables?["Modal Periods And Frequencies"] is not JsonObject modal || modal["fields"] is not JsonArray fields || modal["rows"] is not JsonArray rows) return [];
        var at = fields.Select(f => ResultTools.Norm(f!.GetValue<string>())).ToList().FindIndex(f => f is "outputcase" or "case" or "loadcase");
        return at < 0 ? [] : rows.Select(r => r![at]!.GetValue<string>()).GroupBy(c => c, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
    }

    /// <summary>
    /// Whether <paramref name="t"/> would have more than <see cref="HeavyMostRows"/> rows. It cannot be told when the
    /// frame forces are read later (a large Engine run), so the stresses are then read a load case at a time.
    /// </summary>
    private static bool TooBig(ICsiLink e, TableName t, IReadOnlyList<TableName> known, IReadOnlyList<string> cases, IReadOnlyList<string> combos, JsonObject tables, Timing timing)
    {
        if (!string.Equals(t.Name, Stresses, StringComparison.OrdinalIgnoreCase)) return false;
        int forces;
        if (tables[StressesFrom]?["rows"] is JsonArray have) forces = have.Count + (tables[StressesFrom]?["left_out"]?.GetValue<int>() ?? 0);
        else
        {
            var from = known.FirstOrDefault(k => string.Equals(k.Name, StressesFrom, StringComparison.OrdinalIgnoreCase));
            if (from is null) return true;
            try { forces = timing.Read(e, from, cases, combos).Rows.Count; }
            catch (EtabsException) { return false; }
        }
        return forces * StressRowsPerForceRow > HeavyMostRows;
    }

    internal static JsonObject TableJson(string name, TableData data, int most, List<string> notes, string? from)
    {
        var table = new JsonObject
        {
            ["name"] = name, ["fields"] = Texts(data.Fields),
            ["rows"] = PackRows.Of(data.Rows, most),
        };
        if (from is not null) table["from"] = from;
        if (data.Rows.Count > most)
        {
            table["left_out"] = data.Rows.Count - most;
            notes.Add($"'{name}' has {data.Rows.Count} rows; the first {most} are in the pack. Choose fewer load cases to take it whole.");
        }
        return table;
    }

    /// <summary>
    /// The design results beyond the tables that had data: the API's own summaries for the families no table gave,
    /// then tables exported from the program into files (given, or beside the model). Says per family where its
    /// results came from, and what to do in the program for a family that has none.
    /// </summary>
    private static JsonObject AddDesign(ICsiLink e, ModelInfo info, IReadOnlyList<TableName> known, JsonObject tables, IReadOnlyList<string> files, int most, List<string> notes, bool savedConnections)
    {
        var from = new Dictionary<string, List<string>>();
        void Took(string family, string what) { if (!from.TryGetValue(family, out var l)) from[family] = l = []; if (!l.Contains(what)) l.Add(what); }
        foreach (var (name, _) in tables) if (DesignResults.FamilyOf(name) is { } f) Took(f.Key, "the program's design tables");
        var have = new HashSet<string>(from.Keys);
        var apiNotes = new List<string>();
        foreach (var (name, data) in DesignResults.FromApi(e, have, apiNotes))
        {
            tables[name] = TableJson(name, data, most, notes, "api");
            Took(DesignResults.FamilyOf(name)!.Key, "the API's design summary");
        }
        if (savedConnections && AddConnections(e.Program, info.File, tables, most, notes, Took))
            notes.Add($"Steel Connection Design is read from the model as it was last saved: save it in {e.Program.Name} after a new design, then make the pack again.");
        // Exported files fill what is still missing: a family the live tables have is not replaced by an older file.
        var paths = files.Concat(DesignResults.ExportsBeside(info.File)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var path in paths)
        {
            List<(string Name, TableData Data)> read;
            try { read = DesignResults.ReadExport(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException)
            {
                if (files.Contains(path, StringComparer.OrdinalIgnoreCase)) notes.Add($"The file {path} could not be read ({ex.Message}).");
                continue;
            }
            var file = Path.GetFileName(path);
            foreach (var (name, data) in read)
            {
                var family = DesignResults.FamilyOf(name);
                var walls = DesignResults.IsWallTable(name);
                if (family is null && !walls || data.Rows.Count == 0 || tables.ContainsKey(name)) continue;
                if (family is not null && have.Contains(family.Key)) continue;
                tables[name] = TableJson(name, data, most, notes, "file: " + file);
                if (family is not null) Took(family.Key, $"the exported file {file} ({File.GetLastWriteTime(path):yyyy-MM-dd HH:mm})");
            }
        }
        foreach (var family in from.Keys.Where(k => !have.Contains(k) && from[k].Any(w => w.StartsWith("the exported", StringComparison.Ordinal))))
            notes.Add($"{DesignResults.All.First(f => f.Key == family).Name} came from {string.Join(", ", from[family])}: check it is from the model as it is now.");
        // Families the model has tables for, but empty: the design was not run (or not kept) in the program.
        var waiting = known.Where(t => t.Empty && DesignResults.FamilyOf(t.Name) is { } f && !from.ContainsKey(f.Key)).Select(t => DesignResults.FamilyOf(t.Name)!).DistinctBy(f => f.Key).ToList();
        foreach (var f in waiting) notes.Add(HowToGet(f, e.Program));
        notes.AddRange(apiNotes.Take(3));
        var o = new JsonObject();
        foreach (var (k, list) in from) o[k] = new JsonObject { ["name"] = DesignResults.All.First(f => f.Key == k).Name, ["from"] = new JsonArray(list.Select(x => (JsonNode)x).ToArray()) };
        var unproven = DesignResults.NotProven(e.Program, tables.Where(t => t.Value?["rows"] is JsonArray { Count: > 0 }).Select(t => t.Key));
        if (unproven.Count > 0)
        {
            o["not_proven"] = new JsonArray(unproven.Select(n => (JsonNode)n).ToArray());
            notes.Add($"Not proven yet: {string.Join(", ", unproven)}. The values are read from {e.Program.Name}'s own tables but were not yet compared with {e.Program.Name} one by one, so check them there.");
        }
        if (waiting.Count > 0) o["not_run"] = new JsonArray(waiting.Select(f => (JsonNode)f.Name).ToArray());
        return o;
    }

    /// <summary>
    /// The steel connection design from the model file the program saved, the only place it keeps it. True when there is any.
    /// Not looked for where no steel frame was designed, which that design needs, so other models are not read once more.
    /// </summary>
    internal static bool AddConnections(CsiProgram program, string modelFile, JsonObject tables, int most, List<string> notes, Action<string, string> took)
    {
        if (tables.Any(t => DesignResults.FamilyOf(t.Key) == DesignResults.Connection) || !tables.Any(t => DesignResults.FamilyOf(t.Key) == DesignResults.Steel)) return false;
        var found = DesignResults.Connections(program, modelFile, tables);
        if (found.Count == 0) return false;
        foreach (var (name, data) in found) tables[name] = TableJson(name, data, most, notes, "saved model");
        took(DesignResults.Connection.Key, $"the saved model ({File.GetLastWriteTime(modelFile):yyyy-MM-dd HH:mm})");
        return true;
    }

    /// <summary>The same for a run that has read all else, from the copy it saved just now: the names of its tables, none when the copy holds none.</summary>
    internal static List<string> AddConnectionsAfterRun(CsiProgram program, string modelFile, JsonObject content)
    {
        if (content["tables"] is not JsonObject tables) return [];
        var before = tables.Select(t => t.Key).ToHashSet();
        var manifest = content["manifest"] as JsonObject ?? [];
        var notes = new List<string>();
        if (!AddConnections(program, modelFile, tables, DesignMostRows, notes, (family, from) =>
            {
                if (manifest["design"] is not JsonObject design) manifest["design"] = design = [];
                design[family] = new JsonObject { ["name"] = DesignResults.Connection.Name, ["from"] = new JsonArray(from) };
                var added = tables.Select(t => t.Key).Where(t => !before.Contains(t));
                foreach (var not in DesignResults.NotProven(program, added))
                {
                    if (design["not_proven"] is not JsonArray list) design["not_proven"] = list = [];
                    list.Add((JsonNode)not);
                    notes.Add($"Not proven yet: {not}. The values are read from {program.Name}'s own saved model but were not yet compared with {program.Name} one by one, so check them there.");
                }
            })) return [];
        if (notes.Count > 0)
        {
            if (manifest["notes"] is not JsonArray all) manifest["notes"] = all = [];
            foreach (var n in notes) all.Add((JsonNode)n);
        }
        return [.. tables.Select(t => t.Key).Where(t => !before.Contains(t))];
    }

    /// <summary>The interaction surfaces of the designed concrete columns, for the Interaction window of a column's design details: kN and m, nine figures.
    /// Each list is kept as the text it is written as, not a node a number: a section has 19,008 (low memory, Ahmed 2027-01-02).</summary>
    internal static void AddSurfaces(IReadOnlyList<ProgramFiles.SapInteractionSurface> found, JsonObject content)
    {
        if (found.Count == 0) return;
        var all = new JsonObject();
        foreach (var s in found)
            all[s.Section] = new JsonObject
            {
                ["areas"] = new JsonArray([.. s.Areas.Select(v => (JsonNode)v)]),
                ["sets"] = new JsonArray([.. s.Sets.Select(x => (JsonNode)new JsonObject { ["P"] = List(x.P), ["M3"] = List(x.M3), ["M2"] = List(x.M2) })]),
            };
        content["surfaces"] = all;

        static JsonNode List(double[] values) => JsonNode.Parse("[" + string.Join(",", values.Select(v => Math.Abs(v) < 1e-9 ? "0" : v.ToString("G9", System.Globalization.CultureInfo.InvariantCulture))) + "]")!;
    }

    /// <summary>What to do in the program to have a family's results in the next pack.</summary>
    internal static string HowToGet(DesignResults.Family f, CsiProgram program)
    {
        var menu = f.Key switch
        {
            "pier" or "spandrel" => "Design > Shear Wall Design > Start Design/Check",
            "steel" => "Design > Steel Frame Design > Start Design/Check",
            "concrete" => "Design > Concrete Frame Design > Start Design/Check",
            "composite" => "Design > Composite Beam Design > Start Design/Check",
            "compcol" => "Design > Composite Column Design > Start Design/Check",
            "joist" => "Design > Steel Joist Design > Start Design/Check",
            "slab" or "punching" => "Design > Concrete Slab Design > Start Design/Check",
            "connection" => "Design > Steel Connection Design > Start Design/Check",
            "aluminum" => "Design > Aluminum Frame Design > Start Design/Check",
            "coldformed" => "Design > Cold-Formed Steel Frame Design > Start Design/Check",
            _ => "the Design menu",
        };
        return $"{f.Name} has no results in {program.Name} yet: run {menu} there, then make the pack again. If {program.Name} still gives none, " +
               "export the design tables (File > Export > tables to Excel) into the model's folder with the model's name: the next pack takes them from that file.";
    }

    private static double R(double v) => Math.Round(v, 5);
    private static JsonArray Texts(IEnumerable<string> items) => new(items.Select(i => (JsonNode)i).ToArray());

    /// <summary>A table into the pack: its first <see cref="PartRows"/> rows in NNN.json, the rest in NNN-p2.json, NNN-p3.json...</summary>
    private static void AddTable(ZipArchive zip, string stem, JsonObject table)
    {
        if (table["rows"] is not JsonArray rows || rows.Count <= PartRows) { Add(zip, stem + ".json", table); return; }
        var parts = (rows.Count + PartRows - 1) / PartRows;
        void Entry(string name, Action<Utf8JsonWriter> write)
        {
            using var s = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
            using var w = new Utf8JsonWriter(s);
            write(w);
        }
        Entry(stem + ".json", w => WriteSlice(w, table, rows, 0, PartRows, x => x.WriteNumber("parts", parts)));
        for (int start = PartRows, part = 2; start < rows.Count; start += PartRows, part++)
        {
            var (from, to, n) = (start, Math.Min(rows.Count, start + PartRows), part);
            Entry($"{stem}-p{part}.json", w =>
            {
                w.WriteStartObject();
                w.WritePropertyName("name"); if (table["name"] is { } name) name.WriteTo(w); else w.WriteNullValue();
                w.WriteNumber("part", n);
                w.WritePropertyName("rows");
                w.WriteStartArray();
                for (var i = from; i < to; i++) { if (rows[i] is { } r) r.WriteTo(w); else w.WriteNullValue(); }
                w.WriteEndArray();
                w.WriteEndObject();
            });
        }
    }

    private static void Add(ZipArchive zip, string name, JsonNode node)
    {
        // Written straight into the entry: never one text of the whole node (0.4.68 full test: the large model's pack
        // ran the test out of memory).
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var s = entry.Open();
        using var w = new Utf8JsonWriter(s);
        node.WriteTo(w);
    }

    /// <summary>A table's head (everything but its rows) with rows [from, to) of it, written without copying a row.</summary>
    private static void WriteSlice(Utf8JsonWriter w, JsonObject table, JsonArray rows, int from, int to, Action<Utf8JsonWriter>? more = null)
    {
        w.WriteStartObject();
        foreach (var (k, v) in table)
        {
            if (k == "rows") continue;
            w.WritePropertyName(k);
            if (v is null) w.WriteNullValue(); else v.WriteTo(w);
        }
        more?.Invoke(w);
        w.WritePropertyName("rows");
        w.WriteStartArray();
        for (var i = from; i < to; i++) { if (rows[i] is { } r) r.WriteTo(w); else w.WriteNullValue(); }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    /// <summary>Reads a pack back: its content as the Viewer gets it.</summary>
    public static JsonObject Read(byte[] zipBytes)
    {
        using var zip = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read);
        JsonNode? Text(string name)
        {
            var entry = zip.GetEntry(name);
            if (entry is null) return null;
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            return JsonNode.Parse(reader.ReadToEnd());
        }
        var content = new JsonObject
        {
            ["manifest"] = Text("manifest.json") ?? throw new InvalidDataException("This is not a CSI ProMax pack (it has no manifest)."),
            ["model"] = Text("model.json") ?? throw new InvalidDataException("This is not a CSI ProMax pack (it has no model)."),
            ["checks"] = Text("checks.json"),
            ["comments"] = Text("comments.json") ?? new JsonArray(),
        };
        if (Text("instabilities.json") is { } found) content["instabilities"] = found;
        if (Text("surfaces.json") is { } surfaces) content["surfaces"] = surfaces;
        if (Text("details.json") is { } details) content["details"] = details;
        var tables = new JsonObject();
        var parts = new List<JsonObject>();
        foreach (var entry in zip.Entries.Where(en => en.FullName.StartsWith("tables/", StringComparison.Ordinal)).OrderBy(en => en.FullName, StringComparer.Ordinal))
            if (Text(entry.FullName) is JsonObject t && t["name"] is { } name)
            {
                if (t["part"] is not null) parts.Add(t);
                else tables[name.GetValue<string>()] = t;
            }
        // The rest of a long table, in its parts' order, joined to its first rows.
        foreach (var part in parts.OrderBy(p => p["part"]!.GetValue<int>()))
            if (tables[part["name"]!.GetValue<string>()] is JsonObject whole && whole["rows"] is JsonArray into && part["rows"] is JsonArray more)
            {
                var moved = more.ToList(); more.Clear();
                foreach (var row in moved) into.Add(row);
                whole.Remove("parts");
            }
        content["tables"] = tables;
        return content;
    }

    /// <summary>The Viewer page. With <paramref name="content"/> the pack is inside it, so the reviewer opens one file.</summary>
    public static string ViewerHtml(JsonObject? content = null)
    {
        if (content is null) return Page();
        using var stream = new MemoryStream();
        WriteViewerHtml(stream, content);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    private static string Page()
    {
        using var stream = typeof(Pack).Assembly.GetManifestResourceStream("CsiProMax.viewer.html")
            ?? throw new InvalidOperationException("The Viewer page is missing from this build.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// The Viewer page with the pack inside, written straight to <paramref name="to"/>: never one text of the whole pack
    /// (0.4.68 full test: the large model's page ran the test out of memory). A long table's rows past the first part go
    /// in script elements of their own (pack-rows), which the page joins back. JSON written with the default encoder has
    /// no "&lt;", so nothing in it can end or confuse the script element.
    /// </summary>
    public static void WriteViewerHtml(Stream to, JsonObject content)
    {
        var html = Page();
        const string slot = "<script id=\"pack\" type=\"application/json\"></script>";
        var at = html.IndexOf(slot, StringComparison.Ordinal);
        if (at < 0) throw new InvalidOperationException("The Viewer page has no place for a pack.");
        var utf8 = new UTF8Encoding(false);
        void Text(string t) { var b = utf8.GetBytes(t); to.Write(b, 0, b.Length); }
        Text(html[..at]);
        Text("<script id=\"pack\" type=\"application/json\">");
        var big = new List<(string Name, JsonObject Table, JsonArray Rows)>();
        using (var w = new Utf8JsonWriter(to))
        {
            w.WriteStartObject();
            foreach (var (k, v) in content)
            {
                w.WritePropertyName(k);
                if (k != "tables" || v is not JsonObject tables) { if (v is null) w.WriteNullValue(); else v.WriteTo(w); continue; }
                w.WriteStartObject();
                foreach (var (name, node) in tables)
                {
                    w.WritePropertyName(name);
                    if (node is JsonObject t && t["rows"] is JsonArray rows && rows.Count > PartRows) { WriteSlice(w, t, rows, 0, PartRows); big.Add((name, t, rows)); }
                    else if (node is null) w.WriteNullValue();
                    else node.WriteTo(w);
                }
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
        Text("</script>\n");
        foreach (var (name, _, rows) in big)
            for (var start = PartRows; start < rows.Count; start += PartRows)
            {
                Text("<script class=\"pack-rows\" type=\"application/json\">");
                using (var w = new Utf8JsonWriter(to))
                {
                    w.WriteStartObject();
                    w.WriteString("table", name);
                    w.WritePropertyName("rows");
                    w.WriteStartArray();
                    for (var i = start; i < Math.Min(rows.Count, start + PartRows); i++) { if (rows[i] is { } r) r.WriteTo(w); else w.WriteNullValue(); }
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                Text("</script>\n");
            }
        Text(html[(at + slot.Length)..]);
    }

    /// <summary>How many bytes <paramref name="node"/> is as JSON, counted as it is written, never held.</summary>
    public static long JsonSize(JsonNode node)
    {
        using var count = new CountingStream();
        using (var w = new Utf8JsonWriter(count)) node.WriteTo(w);
        return count.Length;
    }

    private sealed class CountingStream : Stream
    {
        private long _n;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _n;
        public override long Position { get => _n; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => _n += count;
        public override void Write(ReadOnlySpan<byte> buffer) => _n += buffer.Length;
    }

    /// <summary>
    /// The most rows the Engine window is handed at once with a run's results (a browser holds about half a gigabyte of
    /// text in one string). A pack with more is handed with each long table's first part, marked with its whole row
    /// count and parts; the whole of it is in the .cpmx and its Viewer page beside the model.
    /// </summary>
    public static int WindowMostRows { get; set; } = 3_000_000;

    /// <summary>The pack as the Engine window is given it (see <see cref="WindowMostRows"/>); the pack itself when it fits.</summary>
    public static JsonObject ForWindow(JsonObject content)
    {
        if (content["tables"] is not JsonObject all) return content;
        var total = all.Sum(t => (long)((t.Value?["rows"] as JsonArray)?.Count ?? 0));
        if (total <= WindowMostRows) return content;
        var shown = new JsonObject();
        foreach (var (k, v) in content) if (k != "tables") shown[k] = v?.DeepClone();
        var tables = new JsonObject();
        foreach (var (name, node) in all)
        {
            if (node is not JsonObject t || t["rows"] is not JsonArray rows || rows.Count <= PartRows) { tables[name] = node?.DeepClone(); continue; }
            tables[name] = FirstPart(t, rows);
        }
        shown["tables"] = tables;
        return shown;
    }

    /// <summary>A long table's first rows, with how many there are and that the whole of it is in the .cpmx.</summary>
    internal static JsonObject FirstPart(JsonObject t, JsonArray rows)
    {
        var head = new JsonObject();
        foreach (var (k, v) in t) if (k != "rows") head[k] = v?.DeepClone();
        head["rows"] = new JsonArray(Enumerable.Range(0, Math.Min(PartRows, rows.Count)).Select(i => rows[i]?.DeepClone()).ToArray());
        head["rows_total"] = rows.Count;
        head["parts"] = (rows.Count + PartRows - 1) / PartRows;
        head["whole_in_pack"] = true;
        return head;
    }

    /// <summary>Writes the Viewer page of <paramref name="content"/> to <paramref name="file"/>, streamed.</summary>
    public static void WriteViewerHtml(string file, JsonObject content)
    {
        using var f = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
        WriteViewerHtml(f, content);
    }

    /// <summary>
    /// The page with its script asked for apart (<see cref="PageScript"/>): inside the page, its 7 MB stood in the browser twice, in two bytes a letter for
    /// the few letters past Latin in it; apart it is one text of one byte a letter, 22 MB less in every Engine window (memory of 0.5.4, 2027-01-02).
    /// </summary>
    public static string ScriptApart(string html)
    {
        var (start, end) = MainScript(html);
        return start < 0 ? html : string.Concat(html.AsSpan(0, start), "<script src=\"page.js\">", html.AsSpan(end));
    }

    /// <summary>The page's own script, in Latin letters only (a letter past them is written as its number).</summary>
    public static byte[] PageScript()
    {
        var html = Page();
        var (start, end) = MainScript(html);
        if (start < 0) return [];
        var script = html.AsSpan(start + "<script>".Length, end - start - "<script>".Length);
        var to = new MemoryStream(script.Length + 4096);
        foreach (var c in script) if (c < 256) to.WriteByte((byte)c); else to.Write(Encoding.ASCII.GetBytes("\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture)));
        return to.ToArray();
    }

    // The first script element without a word of its own; the pack before it has no "<" in it.
    private static (int Start, int End) MainScript(string html)
    {
        var start = html.IndexOf("<script>", StringComparison.Ordinal);
        return start < 0 ? (-1, -1) : (start, html.IndexOf("</script>", start, StringComparison.Ordinal));
    }

    /// <summary>
    /// The Viewer page for the model that is open now, served on this PC: it asks for the model again whenever the
    /// revision moves, and keeps the reader's view. With <paramref name="chat"/> (the AI chat is on in the window that
    /// serves it) the page has a Chat tab: the window's own conversation.
    /// </summary>
    public static string LiveViewerHtml(JsonObject content, int revision, bool chat = false)
    {
        var html = ViewerHtml(content);
        // cpmPull asks at once (after a hand edit); otherwise every second and a half (viewer.html, liveStart).
        var live = "<script>window.cpmLive=true;" + (chat ? "window.cpmChat=true;" : "") + "liveStart(" + revision.ToString(CultureInfo.InvariantCulture) + ");</script>";
        return html.Replace("</body>", live + "</body>", StringComparison.Ordinal);
    }

    /// <summary>The comments in a pack (.cpmx) or in a comments file the Viewer saved (.json).</summary>
    public static (string Model, JsonArray Comments) ReadComments(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length > 1 && bytes[0] == 'P' && bytes[1] == 'K')
        {
            var content = Read(bytes);
            return (content["manifest"]?["model"]?.GetValue<string>() ?? "", content["comments"]!.DeepClone().AsArray());
        }
        var text = Encoding.UTF8.GetString(bytes).TrimStart('﻿');
        if (JsonNode.Parse(text) is not JsonObject o || o["comments"] is not JsonArray list)
            throw new InvalidDataException("This file has no review comments. Give a pack (.cpmx) or the comments file the Viewer saved.");
        return (o["model"]?.GetValue<string>() ?? "", list.DeepClone().AsArray());
    }
}
