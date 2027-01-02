using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The joint and member results of a large model shown while the program is still busy with its designs after the analysis.
///
/// Why (Ahmed 2026-12-30: "check things for remaining results"): on the large timed run of 2026-12-23 ETABS had every
/// result file whole at 21:57:58 and wrote "ANALYSIS COMPLETE" in its .LOG, then saved its model for three and a half
/// minutes more before it answered (22:01:30), and a design ticked in the Run comes after that. The results are worked
/// out from those files anyway (<see cref="SolvedResults"/>). The Run lets this start only once the program has answered:
/// read from the moment the .LOG said complete, on the large check of 2026-12-30, ETABS was still writing its .Y files,
/// answered with an error, and lost its own results. That our reading was the cause is not proven. Nothing is asked of
/// the program: the load cases, their loads and the units are the model's own, and every value says it is not proven
/// yet. ETABS's are also read before it answers, once it has closed its last result file, from copies that give way to it // ETABS itself
/// (<see cref="FinishedFiles"/>, Ahmed 2027-01-01). When the program answers, the Run proves the results as before and shows those instead.
///
/// The program is never in the way of this, nor this in the way of the program: the small files are copied with the
/// program free to write them, and the large ones are given a second name in a folder of their own (a hard link, which takes
/// no room and no time), so the program can replace or delete its own.
/// </summary>
internal sealed class EarlyResults : IDisposable
{
    /// <summary>The tables shown this way, by the program's own names for them (ETABS 23.2's and SAP2000 26.3's lists).</summary>
    internal static readonly IReadOnlyDictionary<string, string[]> Names = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [CsiProgram.Etabs.Key] = ["Joint Displacements", "Joint Reactions", "Element Forces - Beams", "Element Forces - Columns", "Element Forces - Braces", "Element Joint Forces - Frame",
            "Element Forces - Area Shells", "Element Stresses - Area Shells", "Element Strains - Area Shells", "Element Joint Forces - Shells"],
        [CsiProgram.Sap2000.Key] = ["Joint Displacements", "Joint Reactions", "Element Forces - Frames", "Element Joint Forces - Frames",
            "Element Forces - Area Shells", "Element Stresses - Area Shells", "Element Strains - Area Shells", "Element Joint Forces - Areas"],
        // SAFE's names are taken to be ETABS's, which its versions 20 and later are made on; braces it has none (Ahmed 2027-01-01: build it, and check it when there is a SAFE)
        [CsiProgram.Safe.Key] = ["Joint Displacements", "Joint Reactions", "Element Forces - Beams", "Element Forces - Columns", "Element Joint Forces - Frame",
            "Element Forces - Area Shells", "Element Stresses - Area Shells", "Element Strains - Area Shells", "Element Joint Forces - Shells"],
    };

    /// <summary>How often the result files are looked at once the .LOG says the analysis is complete.</summary>
    internal static TimeSpan Every { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>How soon they are looked at again after that: the program has answered by then, so they are whole unless the disk is still at it.</summary>
    private static readonly TimeSpan Again = TimeSpan.FromMilliseconds(250);

    private readonly CancellationTokenSource _stop = new();
    private readonly Thread _thread;
    private readonly string _at;
    private readonly ManualResetEventSlim _shown = new();

    /// <summary>The folder a run copy's early results are in, beside its results folder.</summary>
    internal static string Folder(string runFolder, string copyName) => Path.Combine(runFolder, copyName + " first results");

    /// <summary>Its results, as <see cref="NumericResults.Tables"/> reads them.</summary>
    internal static string Results(string early) => Path.Combine(early, "results");

    /// <summary>
    /// Waits for the analysis to be complete (<paramref name="complete"/>: its .LOG says so) and its files to be whole,
    /// makes the results ready and gives <paramref name="ready"/> the pack the Engine shows and what was found. Any
    /// trouble only means the results come when the program answers, as they did before; it is said in <paramref name="say"/>.
    /// <paramref name="logSaid"/>: the .LOG says complete and the program has not answered yet; its files are then used once it has done with them.
    /// <paramref name="designing"/>: a design comes after the analysis (<see cref="Automatic"/>).
    /// </summary>
    public EarlyResults(Func<bool> complete, DateTime startedUtc, OfflineEtabs model, CsiProgram program, string runFolder, string copyName, string stamp, string modelStamp, JsonArray? comments, Action<JsonObject> ready, Action<string> say, bool designing = false, Action<List<(string Name, TableData Data)>, TimeSpan>? more = null, Func<bool>? logSaid = null)
    {
        _at = Folder(runFolder, copyName);
        _thread = new Thread(() =>
        {
            string? why = null;
            var said = false;
            try
            {
                var edb = Path.Combine(runFolder, copyName + CsiProMax.Assistant.ScratchProgram.ModelExtension(program));
                Dictionary<string, (long, DateTime)>? before = null;
                DateTime? saidUtc = null, quiet = null;
                var aside = logSaid is not null;
                while (!_stop.IsCancellationRequested)
                {
                    if (complete())
                    {
                        var now = Seen(edb);
                        // whole: written by this analysis, and the same as at the last look
                        if (now.ContainsKey(".Y") && now.ContainsKey(".Y_") && now.Values.All(f => f.Item2 >= startedUtc) && before is not null && now.Count == before.Count && now.All(f => before.TryGetValue(f.Key, out var b) && b == f.Value))
                        {
                            if (Make(edb, Folder(runFolder, copyName), program, model.Model, stamp, out why) is { } made)
                            {
                                // The joint and member results at once, and the building's own tables when they are made: on the large building those
                                // take seconds, and everything waited for them (Ahmed 2027-01-01: the user must not feel any difference after the program's analysis).
                                var pack = Pack(model, program, made, comments, modelStamp, designing: designing);
                                if (_stop.IsCancellationRequested) return;
                                ready(pack); said = true;
                                _shown.Set();
                                var watch = System.Diagnostics.Stopwatch.StartNew();
                                if (First(model, program, Path.Combine(Folder(runFolder, copyName), Path.GetFileName(edb)), designing) is { Count: > 0 } tables && !_stop.IsCancellationRequested) more?.Invoke(tables, watch.Elapsed);
                                return;
                            }
                        }
                        before = now;
                    }
                    else if (aside && logSaid!())
                    {
                        saidUtc ??= DateTime.UtcNow;
                        var now = Seen(edb);
                        var same = before is not null && now.Count == before.Count && now.All(f => before.TryGetValue(f.Key, out var b) && b == f.Value);
                        before = now;
                        if (!same || !now.Values.All(f => f.Item2 >= startedUtc) || !FinishedFiles.InOrder(now, saidUtc.Value)
                            || FinishedFiles.Held([.. now.Keys.Select(k => Path.ChangeExtension(edb, null) + k)]) != false) quiet = null;
                        else if ((quiet ??= DateTime.UtcNow) + FinishedFiles.Quiet <= DateTime.UtcNow)
                        {
                            // Tried once: whatever keeps it from being shown now, the program's answer is waited for as before.
                            aside = false; before = null;
                            string? still = "there is too little memory or disk for copies of them";
                            if (FinishedFiles.Room(runFolder, now.Values.Sum(f => f.Item1)) && Make(edb, Folder(runFolder, copyName), program, model.Model, stamp, out still, now, _stop.Token) is { } made)
                            {
                                Copies = true;
                                ready(Pack(model, program, made, comments, modelStamp, designing: designing)); said = true;
                                _shown.Set();
                                var watch = System.Diagnostics.Stopwatch.StartNew();
                                if (First(model, program, Path.Combine(Folder(runFolder, copyName), Path.GetFileName(edb)), designing) is { Count: > 0 } tables && !_stop.IsCancellationRequested) more?.Invoke(tables, watch.Elapsed);
                                return;
                            }
                            say($"The results were ready in {program.Name}'s files before it answered, and wait for its answer all the same: {still}.");
                        }
                    }
                    if (_stop.Token.WaitHandle.WaitOne(before is null || Every < Again ? Every : Again)) break;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { why = ex.Message; }
            catch (OutOfMemoryException) { CsiProMax.Assistant.OutOfMemory.Free(); why = "not enough memory"; }
            finally { _shown.Set(); if (!said && why is not null) say($"The results could not be shown before {program.Name} answered ({why}), so they come after it."); }
        }) { IsBackground = true, Name = "CSI ProMax early results" };
        _thread.Start();
    }

    /// <summary>
    /// Waits until the joint and member results are on the model, or cannot be, and no longer than <paramref name="most"/>. Without a design the Run's own
    /// reading begins as soon as the program has answered, and until 2027-01-01 it stopped these, which are ready in a few seconds, for its own after 25 s.
    /// </summary>
    internal void Shown(TimeSpan most, Func<bool>? cancelled = null)
    {
        var since = System.Diagnostics.Stopwatch.StartNew();
        while (!_shown.Wait(50) && since.Elapsed < most && cancelled?.Invoke() != true) { }
        if (!_shown.IsSet) _stop.Cancel(); // what comes later than that is not put over the Run's own
    }

    /// <summary>No more is shown: the program has answered. Waits for what is being made.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        if (Thread.CurrentThread != _thread) _thread.Join(TimeSpan.FromMinutes(2));
    }

    /// <summary>Takes its folder away, once the Run's own results are shown.</summary>
    public void Remove() => Remove(_at);

    /// <summary>Whether its files are copies, which take room on the disk, and not second names of the program's own.</summary>
    public bool Copies { get; private set; }

    /// <summary>The result files of the model, each with its size and time.</summary>
    private static Dictionary<string, (long, DateTime)> Seen(string edb)
    {
        var stem = Path.GetFileNameWithoutExtension(edb);
        var seen = new Dictionary<string, (long, DateTime)>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in new DirectoryInfo(Path.GetDirectoryName(edb)!).EnumerateFiles(stem + ".Y*"))
            if (Path.GetFileNameWithoutExtension(f.Name).Equals(stem, StringComparison.OrdinalIgnoreCase)) seen[f.Extension] = (f.Length, f.LastWriteTimeUtc);
        return seen;
    }

    /// <summary>
    /// The files' second names, and the results folder that works from them; the calls that can be shown. Null, with why,
    /// when nothing can.
    /// </summary>
    /// <param name="aside">The files as they were seen while the program had not answered: every one is copied, giving way to the program, and nothing is made when one has changed since.</param>
    internal static IReadOnlyList<string>? Make(string edb, string early, CsiProgram program, StructuralModel model, string stamp, out string? why, Dictionary<string, (long, DateTime)>? aside = null, CancellationToken stop = default)
    {
        Remove(early);
        Directory.CreateDirectory(Results(early));
        var stem = Path.GetFileNameWithoutExtension(edb);
        foreach (var ext in Seen(edb).Keys.Append(".LOG"))
        {
            string from = Path.ChangeExtension(edb, null) + ext, to = Path.Combine(early, stem + ext);
            if (!File.Exists(from)) continue;
            if (aside is not null)
            {
                if (FinishedFiles.Behind(() => FinishedFiles.Take(from, to, stop))) continue;
                Remove(early); why = $"{program.Name} still wanted {Path.GetFileName(from)}"; return null;
            }
            // those read whole are copied: a reader of the program's own file would keep the program from writing it
            if (ext.ToUpperInvariant() is ".Y" or ".Y_" or ".Y$$" or ".LOG") Copy(from, to);
            else if (OperatingSystem.IsWindows()) { if (!CreateHardLink(to, from, IntPtr.Zero)) { why = $"{Path.GetFileName(from)} could not be used beside the program"; return null; } }
            else Copy(from, to);
        }
        if (aside is not null && (Seen(edb) is var then && (then.Count != aside.Count || then.Any(f => !aside.TryGetValue(f.Key, out var a) || a != f.Value)) || stop.IsCancellationRequested))
        { Remove(early); why = $"{program.Name} was still writing"; return null; }
        var cases = SolvedResults.CasesOf(model);
        var loads = model.LoadCases.Where(c => c.Name.Length > 0).DistinctBy(c => c.Name).ToDictionary(c => c.Name, LoadsOf, StringComparer.Ordinal);
        var units = new OfflineEtabs(model).Info();
        var solved = SolvedResults.Early(Path.Combine(early, Path.GetFileName(edb)), Results(early), cases, loads, units.Force, units.Length, out why);
        if (solved is null) return null;
        solved.Give(model);
        foreach (var call in Names[program.Key].Select(NumericResults.CallFor).OfType<string>().Distinct()) if (solved.Take(call) is { } not) why = $"{call}: {not}";
        if (solved.Calls.Count == 0) return null;
        File.WriteAllText(Path.Combine(Results(early), "index.json"), new JsonObject
        {
            ["stamp"] = stamp, ["cases"] = new JsonArray(cases.Select(c => (JsonNode)c).ToArray()), ["calls"] = new JsonArray(solved.Calls.Select(c => (JsonNode)c).ToArray()), ["complete"] = false,
        }.ToJsonString());
        solved.Save();
        why = null;
        return solved.Calls;
    }

    private static void Copy(string from, string to)
    {
        using var r = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var w = File.Create(to);
        r.CopyTo(w);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateHardLinkW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string name, string existing, IntPtr security);

    /// <summary>A linear static load case's patterns and factors from the model's own lines; null for another kind, or one with an acceleration.</summary>
    internal static List<(string, double)>? LoadsOf(LoadCase c)
    {
        if (!AnalysisDefs.CaseType(c).Equals("Linear Static", StringComparison.OrdinalIgnoreCase)) return null;
        var loads = new List<(string, double)>();
        foreach (var l in c.Lines)
        {
            if (l.Contains("ACCEL")) return null;
            var at = l.IndexOf("LOADPAT");
            if (at < 0 || at + 1 >= l.Count) continue;
            var sf = l.IndexOf("SF");
            if (sf < 0 || sf + 1 >= l.Count) loads.Add((E2kText.Unquote(l[at + 1]), 1));
            else if (E2kText.TryNumber(l[sf + 1], out var f)) loads.Add((E2kText.Unquote(l[at + 1]), f));
            else return null;
        }
        return loads.Count > 0 ? loads : null;
    }

    /// <summary>The model with the tables of these results named in it, as a large model's first pack has them.</summary>
    internal static JsonObject Pack(OfflineEtabs model, CsiProgram program, IReadOnlyList<string> calls, JsonArray? comments, string modelStamp, string? files = null, bool designing = false)
    {
        var left = designing ? Automatic(model.Model) : [];
        var pack = Build(model, program, Names[program.Key].Where(n => NumericResults.CallFor(n) is { } c && calls.Contains(c)), comments, modelStamp).Content;
        if (left.Count > 0 && pack["model"]?["combinations"] is JsonArray listed)
            foreach (var gone in listed.Where(c => c is not null && left.Contains(c.ToString())).ToList()) listed.Remove(gone);
        // The building's own first tables; without them the joint and member results are still shown.
        if (files is not null) foreach (var (name, data) in First(model, program, files, designing)) pack["tables"]![name] = MadeTables.Json(name, data, MadeTables.Said(program));
        // A mode's view has its period in full, the table to three places (ETABS, RS1N, 2027-01-01). // ETABS itself
        if (files is not null && pack["tables"]?["Modal Periods And Frequencies"] is JsonObject modes) modes["full"] = EarlyTables.Periods(files, SolvedResults.CasesOf(model.Model));
        return pack;
    }

    /// <summary>The Engine's own model as a pack that names <paramref name="later"/>, the tables read when they are opened; <paramref name="combos"/>: the combinations as the program has them now.</summary>
    internal static Tools.Pack.Built Build(OfflineEtabs model, CsiProgram program, IEnumerable<string> later, JsonArray? comments, string modelStamp, IEnumerable<string>? combos = null)
    {
        var built = Tools.Pack.Build(model, [], [], [], null, (JsonArray?)comments?.DeepClone(), by: "CSI ProMax Engine", withTables: false, modelStamp: modelStamp, quick: true, zip: false);
        var manifest = (JsonObject)built.Content["manifest"]!;
        manifest["program"] = program.Name;
        manifest["analysis_run"] = true;
        manifest["deferred"] = new JsonArray(later.Select(n => (JsonNode)n).ToArray());
        if (combos is not null && built.Content["model"] is JsonObject shown) shown["combinations"] = new JsonArray(combos.Select(c => (JsonNode)c).ToArray());
        return built;
    }

    /// <summary>The building's own first tables (<see cref="Tables"/>); none when they cannot be made.</summary>
    private static List<(string Name, TableData Data)> First(OfflineEtabs model, CsiProgram program, string files, bool designing)
    {
        try { return Tables(model, program, files, designing ? Automatic(model.Model) : []); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or IndexOutOfRangeException or AggregateException) { return []; }
    }

    /// <summary>The combinations a design makes anew: the program's own design combinations, and those that hold one. Until the design has set them the file's
    /// may be another's under the same name (SAP2000's DSTL3 and DSTL4 of RM2, 2026-12-31: for 20 s the base reactions of the old ones stood there, beside DCON1
    /// and DCON2 that SAP2000 no longer had), so the first results leave them out and the Run's own bring them.</summary>
    internal static HashSet<string> Automatic(StructuralModel m)
    {
        var own = m.Combos.Where(c => c.Auto).Select(c => c.Name)
            .Concat((m.DefinitionTables?.GetValueOrDefault("Combination Definitions") ?? []).Where(r => r.GetValueOrDefault("AutoDesign") is "Yes").Select(r => r.GetValueOrDefault("ComboName") ?? "")).ToHashSet(StringComparer.Ordinal);
        var defs = Combos.Mark(Combos.Of(m.Combos), m);
        while (own.Count > 0 && defs.Values.FirstOrDefault(d => !own.Contains(d.Name) && d.Parts.Any(p => p.IsCombo && own.Contains(p.Name))) is { } holder) own.Add(holder.Name);
        return own;
    }

    /// <summary>The pier, spandrel, wall and story forces from the files (<see cref="EarlyMembers"/>, ETABS only) and the section cuts' (<see cref="EarlyCuts"/>), with the combinations built from the load cases, and each step of a load case of several in a table beside.</summary>
    internal static List<(string Name, TableData Data)> Cuts(SolvedResults solved, OfflineEtabs model, CsiProgram program, HashSet<string> left, Func<bool>? stop = null, Dictionary<string, List<string[]>>? steps = null, bool combine = true)
    {
        solved.Give(model.Model);
        var defs = combine ? Combos.Mark(Combos.Of(model.Model.Combos.Where(c => !left.Contains(c.Name))), model.Model) : [];
        steps ??= new(StringComparer.Ordinal);
        var shears = new Dictionary<(string, int), double[]?[]>();
        var etabs = program.Key == CsiProgram.Etabs.Key; // ETABS itself
        var safe = program.Key == CsiProgram.Safe.Key;
        var levels = etabs ? Levels(model) : [];
        var cases = SolvedResults.CasesOf(model.Model);
        var made = EarlyMembers.Make(solved, model, cases, levels, Ritz(model), stop, shears, steps);
        if (EarlyCuts.Make(solved, model, program, cases, Ritz(model), stop, steps) is { } cuts) made.Add((EarlyCuts.Name, cuts));
        // SAFE's strips as ETABS's are made; its own table takes their place when it is read
        if (safe)
        {
            if (EarlyStrips.Make(solved, model, cases, Ritz(model), stop, steps, defs) is { } own) made.Add((EarlyStrips.Name, own));
            if (defs.Count > 0) made = made.ConvertAll(t => (t.Name, Combos.WithCombos(t.Data, defs, [.. defs.Keys], [], t.Name)));
            return combine ? StepRows.Beside(made, steps, program) : made;
        }
        if (!etabs && EarlyCuts.Make(solved, model, program, cases, Ritz(model), stop, design: true) is { } walls) made.Add((EarlyCuts.Design, walls));
        if (etabs && EarlyStrips.Make(solved, model, cases, Ritz(model), stop, steps, defs) is { } strips) made.Add((EarlyStrips.Name, strips));
        List<(string Name, TableData Data)> solids = etabs ? [] : EarlySolids.Make(solved, cases, defs, stop);
        if (!etabs) solids.AddRange(EarlyLinks.Make(solved, cases, defs, stop));
        if (!etabs) solids.AddRange(EarlyMotions.Make(solved, model.Model, cases, defs, stop));
        if (!etabs) solids.AddRange(EarlyEnergy.Make(solved, model.Model, cases, defs, stop));
        if (!etabs && EarlyPlanes.Make(solved, cases, defs, stop) is { } planes) solids.Add((EarlyPlanes.Stresses, planes));
        if (!etabs && EarlyPlanes.JointForces(solved, cases, defs, stop) is { } corners) solids.Add((EarlyPlanes.Forces, corners));
        if (defs.Count > 0) made = made.AsParallel().AsOrdered().Select(t => (t.Name, Combos.WithCombos(t.Data, defs, [.. defs.Keys], [], t.Name))).ToList();
        if (made.Any(t => t.Name == "Story Forces") && EarlyTables.Stiffness(model, solved.ModelFile, levels, shears) is { } stiff) made.Add(("Story Stiffness", stiff));
        made.AddRange(solids);
        return combine ? StepRows.Beside(made, steps, program) : made;
    }

    private static HashSet<string> Ritz(OfflineEtabs model) => model.Model.LoadCases.Where(c => AnalysisDefs.CaseType(c).Contains("Ritz", StringComparison.OrdinalIgnoreCase)).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);

    /// <summary>Each story's name and level from the top down, and the base's: a model whose list of stories leaves it out has it below its lowest story.</summary>
    private static List<(string Name, double Z)> Levels(OfflineEtabs model)
    {
        var stories = model.Stories().OrderByDescending(s => s.Elevation).ToList();
        var levels = stories.Select(s => (s.Name, Z: s.Elevation)).ToList();
        if (stories.Count > 0 && stories[^1].Height > 0) levels.Add(("Base", stories[^1].Elevation - stories[^1].Height));
        return levels;
    }

    /// <summary>The base reactions, modes and story drifts from the files (<see cref="EarlyTables"/>), with the model's stories and labels; the combinations of the base reactions built from its load cases.</summary>
    internal static List<(string Name, TableData Data)> Tables(OfflineEtabs model, CsiProgram program, string files, HashSet<string> left, Dictionary<string, List<string[]>>? steps = null, bool combine = true)
    {
        var info = model.Info();
        using var y = YJointResults.Open(files, out _);
        if (y is null || SolvedResults.Times(y.Units.Force, info.Force, y.Units.Length, info.Length) is not { } times) return [];
        var levels = program.Key == CsiProgram.Etabs.Key ? Levels(model) : [];
        var plan = new Dictionary<(long, long), string>();
        static (long, long) At(double x, double y) => ((long)Math.Round(x * 1000), (long)Math.Round(y * 1000));
        foreach (var p in model.Model.Points) plan.TryAdd(At(p.X, p.Y), p.Name);
        var defs = combine ? Combos.Mark(Combos.Of(model.Model.Combos.Where(c => !left.Contains(c.Name))), model.Model) : [];
        steps ??= new(StringComparer.Ordinal);
        var made = EarlyTables.Make(files, program, SolvedResults.CasesOf(model.Model), times.Force, times.Length, levels, (x, z) => plan.GetValueOrDefault(At(x, z)), defs, Ritz(model), EarlyTables.Uprights(model), program.Key == CsiProgram.Etabs.Key ? EarlyTables.Diaphragms(model) : null, steps, spectra: SolvedResults.SpectraOf(model.Model), histories: SolvedResults.TimesOf(model.Model));
        return !combine ? made : StepRows.Beside(made.Select(t => t.Name == "Base Reactions" && defs.Count > 0 ? (t.Name, Combos.WithCombos(t.Data, defs, [.. defs.Keys], [], t.Name)) : t), steps, program);
    }

    /// <summary>Takes a run copy's folder away (a file still open goes with the next run's).</summary>
    internal static void Remove(string early)
    {
        try { if (Directory.Exists(early)) Directory.Delete(early, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
