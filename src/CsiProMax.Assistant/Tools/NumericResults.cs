using System.Runtime.InteropServices;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// A large model's joint and member results, read with the program's numeric results calls (Results.JointDispl,
/// Results.FrameForce, Results.AreaForceShell...) for every load case and kept in a results folder beside the run copy,
/// so the program can be closed and the Engine shows them from the folder, a load case at a time, with no program open.
///
/// Why (measured on Ahmed's model on his PC, 2026-11-29, 129,816 joints, 467,854 shell rows a load case): the numeric
/// calls give the stored load case results directly, joints for all 111 load cases in 55 s and shell forces in 5 to 10 s a
/// case, where the program's display tables took about 4.5 minutes for the joints and 38 s for the shells of one case, and
/// refused the shells of 10 cases at once. Ahmed 2026-11-29 14:19: "ignore the combos as we're going to build them and
/// work for 2 screen get the results". So only the load cases are read; the combinations come later, built from them.
///
/// Ahmed 2026-12-02 ("we need to find a way for the results to return as a whole without missing anything"): nothing is
/// dropped. A load case that fails is tried again (on the other window, then on its own), a window that goes away hands
/// its load cases back, modes and steps keep their numbers, the shell strains and shell joint forces are read too, and
/// each load case is shown as soon as it is in the folder, while the others are read.
/// </summary>
internal static class NumericResults
{
    /// <summary>The numeric results call that gives a table's rows, by the table's name; null when there is none.</summary>
    internal static string? CallFor(string table)
    {
        var n = ResultTools.Norm(table);
        return n switch
        {
            // The numbers hold the joints of the analysis mesh too, so they are this second table as well. ETABS did not come
            // back from it in 3 minutes for one load case of a large model (large timed run, 2026-12-24).
            "jointdisplacements" or "jointdisplacementsincludinginternalmeshjoints" => "JointDispl",
            "jointreactions" => "JointReact",
            "elementforcesbeams" or "elementforcescolumns" or "elementforcesbraces" or "elementforcesframes" => "FrameForce",
            "elementjointforcesframe" or "elementjointforcesframes" => "FrameJointForce",
            "elementforcesareashells" => "AreaForceShell",
            "elementstressesareashells" => "AreaStressShell",
            "elementstrainsareashells" => "AreaStrainShell",
            "elementjointforcesshells" or "elementjointforcesareas" => "AreaJointForceShell",
            _ => null,
        };
    }

    /// <summary>
    /// The order the calls are read in: what the Engine draws first (displacements, reactions, member forces), then the
    /// shells, with the strains and the shells' joint forces last (each as many rows as the shell forces).
    /// </summary>
    /// <summary>
    /// The load cases whose results are read: not the ones the program makes for itself ("~P-Delta", "~LLRF"), which it
    /// never shows. ETABS refused most calls for them and did not come back from one within three minutes (the large
    /// timed run of 2026-12-23). One the model itself has under such a name is kept.
    /// </summary>
    internal static List<string> Shown(IEnumerable<string> cases, IEnumerable<string> own)
    {
        var mine = own.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return cases.Where(c => !c.StartsWith('~') || mine.Contains(c)).ToList();
    }

    private static readonly string[] Order = ["JointDispl", "JointReact", "FrameForce", "FrameJointForce", "AreaForceShell", "AreaStressShell", "AreaStrainShell", "AreaJointForceShell"];

    /// <summary>
    /// How many load cases a shell call reads at once. Measured on Ahmed's model (467,854 shell rows a case): 2026-11-29,
    /// AreaForceShell 10.5 s for one load case, 51.8 s for 10 in one call; 2026-12-04 on the 29 Nov run copy, 13-15 s for
    /// one case whatever the recovery threads (ETABS used about 1 s of CPU and read nothing from disk), 19.5-23 s for 3,
    /// and about 5.2 s a case for all 111 in one call: a fixed cost a call plus moving the arrays, so cases per call is
    /// the lever, not threads. Ten (4.7 million rows, which came back whole) is about 5.2 s a case against about 6.5 s at
    /// five, with a call's arrays near 2 GB on a 64 GB PC; a call that fails is read again a load case at a time.
    /// </summary>
    internal static int ShellCasesPerCall { get; set; } = 10;

    /// <summary>
    /// The bytes each number of a shell call is kept in: 8, the program's own double, exactly as it gives it (Ahmed
    /// 2026-12-02 chose "8-byte everywhere, about 25 GB" for his model's four shell tables of 109 load cases, so the
    /// combinations built from them match the program). 4 is kept for a test of the smaller files only.
    /// </summary>
    internal static int ShellBytes { get; set; } = 8;

    /// <summary>A failed load case of one call is tried this many times before it is named as not read.</summary>
    private const int Tries = 2;

    /// <summary>A call that failed for this many load cases in a row, with none read in between, is not tried any more.</summary>
    private const int MostFailuresInARow = 5;

    private static bool IsShell(string call) => call.StartsWith("Area", StringComparison.Ordinal);

    /// <summary>How many load cases one call of this kind reads at once.</summary>
    internal static int CasesPerCall(string call) => IsShell(call) ? Math.Max(1, ShellCasesPerCall) : 1;

    /// <summary>The program's own names for the key fields, as its tables name them.</summary>
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Obj"] = "UniqueName", ["Elm"] = "Element", ["PointElm"] = "Joint", ["LoadCase"] = "OutputCase", ["StepType"] = "StepType",
        ["ObjSta"] = "Station", ["ElmSta"] = "ElemStation",
    };

    /// <summary>The folder beside the run copy that keeps its results.</summary>
    internal static string Folder(string runFolder, string copyName) => Path.Combine(runFolder, copyName + " results");

    /// <summary>One call's answer for one load case (or several, before it is split).</summary>
    internal sealed class Read
    {
        public int Rows;
        /// <summary>The bytes its numbers were kept in (4 for a file 0.4.92 to 0.4.95 wrote): shown to the digits they hold.</summary>
        public int Width = 8;
        /// <summary>Whether they are a nonlinear case's largest and smallest, worked out here.</summary>
        public bool Nonlinear;
        public List<(string Name, string[] Values)> Texts = [];
        public List<(string Name, double[] Values)> Numbers = [];
    }

    /// <summary>
    /// A result field's name as the other calls and the tables write it. The API need not write every call's arguments with
    /// the same capitals: on ETABS 23.2 the shell strains gave rows and neither "Obj" nor "E11Top" (Ahmed's PC, 2026-12-23).
    /// </summary>
    internal static string FieldName(string call, string name)
    {
        foreach (var known in (string[])["NumberResults", "StepNum", .. Names.Keys, .. SolvedResults.Fields.TryGetValue(call, out var f) ? f.Names : []])
            if (known.Equals(name, StringComparison.OrdinalIgnoreCase)) return known;
        return name;
    }

    private static readonly ConcurrentDictionary<string, MethodInfo?> Methods = new();

    /// <summary>The program's results call by name, from its API's interface (so its arguments are known by name).</summary>
    private static MethodInfo? MethodOf(object results, string call) => Methods.GetOrAdd(call, c =>
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (asm.IsDynamic) continue;
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t is not null).ToArray()!; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { continue; }
            foreach (var t in types)
                if (t.IsInterface && t.Name == "cAnalysisResults" && t.IsInstanceOfType(results) && t.GetMethod(c) is { } m) return m;
        }
        return null;
    });

    /// <summary>Whether a call to the program is one of <see cref="Call(ICsiLink, string, IReadOnlyList{string}, IReadOnlyList{string}, string, int)"/>'s, which set the units before each read.</summary>
    internal static bool SetsUnits(string what) => 
        what.Split(' ', 4) is ["read", var call, "for", _] && call.Length > 4 && char.IsUpper(call[0]) && call.All(char.IsLetter);

    /// <summary>The results of one load case by one call (see the overload for several).</summary>
    internal static Read Call(ICsiLink link, string call, string loadCase) => Call(link, call, [loadCase]);

    /// <summary>
    /// The results of the load cases by one call, for every object ("All", by group), multi-step cases as envelopes (as
    /// the run's tables, Ahmed 2026-11-29). Throws EtabsException when the program refuses.
    /// </summary>
    internal static Read Call(ICsiLink link, string call, IReadOnlyList<string> loadCases) => Call(link, call, loadCases, [], "All", 2);

    /// <summary>
    /// The results of load cases and combinations by one call, for <paramref name="name"/> as <paramref name="item"/> (the
    /// program's eItemTypeElm: 0 an object, 2 a group, "All" every object). The run's check of the built combinations
    /// reads one combination this way, for one shell object.
    /// </summary>
    internal static Read Call(ICsiLink link, string call, IReadOnlyList<string> loadCases, IReadOnlyList<string> combos, string name, int item) => (Read)link.Raw($"read {call} for {string.Join(", ", [.. loadCases, .. combos])}", m =>
    {
        // The link hands the program's objects wrapped (EtabsApi: ETABS 23 is called through its API's interfaces, not
        // IDispatch), so the call is made on the object inside through its interface. 0.4.91 on Ahmed's model
        // (2026-11-29 18:54): looked up on the wrapper, every call was "not there" and the run fell back to tables.
        EditableTables.SetUnitsAgain(m); // or the numbers may be a thousand times too small or too large (2027-01-01)
        object results = m.Results;
        var target = results is EtabsApi api ? api.Target : results;
        dynamic setup = m.Results.Setup;
        setup.DeselectAllCasesAndCombosForOutput();
        foreach (var c in loadCases) setup.SetCaseSelectedForOutput(c, true);
        foreach (var c in combos) setup.SetComboSelectedForOutput(c, true);
        try { setup.SetOptionMultiStepStatic(1); } catch (Exception ex) when (ex is not OutOfMemoryException) { /* an older program: its default */ }
        var method = (results is EtabsApi wrapped ? wrapped.ApiType.GetMethod(call) : MethodOf(results, call))
            ?? throw new EtabsException($"{link.Program.Name} has no results call {call}.");
        var ps = method.GetParameters();
        if (ps.Length < 3 || ps[0].ParameterType != typeof(string)) throw new EtabsException($"{link.Program.Name}'s results call {call} is not one for every object by name.");
        var args = new object?[ps.Length];
        for (var i = 0; i < ps.Length; i++)
        {
            var t = ps[i].ParameterType.IsByRef ? ps[i].ParameterType.GetElementType()! : ps[i].ParameterType;
            args[i] = i == 0 ? name : t.IsEnum ? Enum.ToObject(t, item) /* eItemTypeElm: 2 GroupElm */ : t == typeof(string[]) ? Array.Empty<string>()
                : t == typeof(double[]) ? Array.Empty<double>() : t == typeof(int[]) ? Array.Empty<int>() : t.IsValueType ? Activator.CreateInstance(t) : null;
        }
        var ret = EtabsApi.Invoke(method, target, args);
        if (ret is int code && code != 0) throw new EtabsException($"{link.Program.Name} did not give {call} for {string.Join(", ", [.. loadCases, .. combos])} (answer {code}).");
        var read = new Read();
        for (var i = 1; i < ps.Length; i++)
        {
            var field = FieldName(call, ps[i].Name!);
            switch (args[i])
            {
                case int n when field == "NumberResults": read.Rows = n; break;
                // The program leaves a name it does not have (the object of a mesh joint) null, not empty: that stopped the
                // timed run of 2026-12-23 in its check of the combinations.
                case string?[] s: for (var j = 0; j < s.Length; j++) s[j] ??= ""; read.Texts.Add((field, s!)); break;
                case double[] d: read.Numbers.Add((field, d)); break;
            }
        }
        return read;
    })!;

    /// <summary>
    /// One call's answer for several load cases, a part for each by its LoadCase field (rows in the order given). A load
    /// case with no rows gets an empty part.
    /// </summary>
    internal static Dictionary<string, Read> Split(Read read, IReadOnlyList<string> cases)
    {
        var parts = cases.Distinct(StringComparer.Ordinal).ToDictionary(c => c, _ => new List<int>(), StringComparer.Ordinal);
        var lc = read.Texts.FindIndex(t => t.Name == "LoadCase");
        if (lc < 0)
        {
            if (parts.Count != 1) throw new EtabsException("The results came back without their load case, so they cannot be split by load case.");
            parts[cases[0]].AddRange(Enumerable.Range(0, read.Rows));
        }
        else
            for (var i = 0; i < read.Rows; i++)
            {
                var c = i < read.Texts[lc].Values.Length ? read.Texts[lc].Values[i] : "";
                if (parts.TryGetValue(c, out var rows)) rows.Add(i);
            }
        return parts.ToDictionary(p => p.Key, p => Pick(read, p.Value), StringComparer.Ordinal);
    }

    internal static Read Pick(Read read, List<int> rows)
    {
        // the same rows in another order are not the same read
        if (rows.Count == read.Rows) { var i = 0; while (i < rows.Count && rows[i] == i) i++; if (i == rows.Count) return read; }
        var part = new Read { Rows = rows.Count };
        foreach (var (name, values) in read.Texts) part.Texts.Add((name, rows.Select(i => i < values.Length ? values[i] : "").ToArray()));
        foreach (var (name, values) in read.Numbers) part.Numbers.Add((name, rows.Select(i => i < values.Length ? values[i] : 0).ToArray()));
        return part;
    }

    /// <summary>
    /// Reads calls for every load case into a results folder, with the window that ran the model and a helper window
    /// as it becomes ready, from one shared list (Ahmed 2026-11-29: two windows for now). <see cref="Probe"/> reads the
    /// first load case of each call on the window that ran the model, so the run knows which tables come this way before
    /// it reads the others; <see cref="Helpers"/> lets helper windows start on the rest while that window reads the story,
    /// modal and design tables; <see cref="Finish"/> has it join them and waits.
    /// </summary>
    internal sealed class Writer(string folder, string stamp, IReadOnlyList<string> cases, Action<string> say, string? trace = null)
    {
        private sealed record Job(string Call, int[] Cases, int Tried);

        private readonly ConcurrentQueue<Job> _work = new();
        private readonly ConcurrentDictionary<string, string> _failed = new(StringComparer.Ordinal);       // calls that did not work at all (read as tables)
        private readonly ConcurrentDictionary<(string Call, int Case), string> _missing = new();           // load cases not read, with why
        private readonly ConcurrentDictionary<string, int> _inARow = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, string> _stopped = new(StringComparer.Ordinal);       // calls given up on mid-way
        private readonly List<Thread> _threads = [];
        private readonly System.Diagnostics.Stopwatch _watch = System.Diagnostics.Stopwatch.StartNew();
        private readonly object _traceLock = new();
        private HashSet<string> _calls = new(StringComparer.Ordinal);
        private int _done, _total, _windows = 1;
        private const string Feeder = "CSI ProMax numeric results helpers";

        /// <summary>
        /// Those of the load cases that are combinations, at the end of them: the ones the program is asked for whole, as they are not
        /// built from their load cases here (<see cref="Combos.Whole"/>). They are kept and shown as a load case is (Ahmed 2027-01-01).
        /// </summary>
        public IReadOnlySet<string> Combinations { get; set; } = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>The combinations' parts, for those of <see cref="Combinations"/> that are added up here step by step (<see cref="Sums"/>).</summary>
        public IReadOnlyDictionary<string, Combos.Def>? Defs { get; set; }

        /// <summary>The first load case of each call, on the window that ran the model; the calls that worked.</summary>
        public HashSet<string> Probe(ICsiLink main, IEnumerable<string> calls)
        {
            // What an earlier run of this same analysis read is kept and not read again (Ahmed 2026-11-29: the 0.4.92 run
            // read every joint and member result of his model in about 2 hours, then could not finish for one table).
            var keep = Begin();
            var ordered = calls.Distinct(StringComparer.Ordinal).OrderBy(c => Array.IndexOf(Order, c) is var i && i < 0 ? 99 : i).ToList();
            _total = ordered.Count * cases.Count;
            if (cases.Count == 0) return _calls;
            var kept = 0;
            foreach (var c in ordered)
            {
                if (Solved?.Calls.Contains(c) == true) { _calls.Add(c); continue; }
                if ((keep || Checked(c)) && Current(folder, c, 0)) { _calls.Add(c); kept++; continue; }
                // Tried twice: a call that does not work at all is read as a table, one that failed once is not.
                string? why = null;
                for (var attempt = 0; attempt < Tries && !Read(main, c, [0], out why, out _) && !_stopped.ContainsKey(c); attempt++) { }
                if (why is null) _calls.Add(c);
                else _failed[c] = $"{c} for {cases[0]}: {why}";
            }
            // With the results worked out the joints' come from the .Y files too, a load case at a time (SolvedResults).
            var fromY = FromY(main, ordered.Where(c => _calls.Contains(c) && Solved?.Calls.Contains(c) != true).ToList(), keep);
            foreach (var c in ordered.Where(_calls.Contains))
            {
                OwnSums(main, c);
                var todo = new List<int>();
                var solved = Solved?.Calls.Contains(c) == true;
                for (var i = solved ? 0 : 1; i < cases.Count; i++)
                    if (solved && (Solved!.Has(c, cases[i]) || InFolder(folder, c, i))) Interlocked.Increment(ref _done);
                    else if (fromY.TryGetValue(c, out var taken) && taken.Contains(i)) continue;
                    else if ((keep || Checked(c)) && Current(folder, c, i)) kept++;
                    else todo.Add(i);
                foreach (var chunk in todo.Chunk(CasesPerCall(c))) _work.Enqueue(new Job(c, chunk, 0));
            }
            if (kept > 0) { Interlocked.Add(ref _done, kept); say($"{kept} of {_total} kept from an earlier run of this same analysis"); }
            // The Engine shows each load case as soon as it is in the folder (Ahmed 2026-12-02: "see things fast").
            WriteIndex(complete: false);
            return _calls;
        }

        private bool? _keep;

        /// <summary>One call's combinations that add nonlinear load cases step by step, made here once the program's own of the first of them is the same (<see cref="Sums"/>).</summary>
        private void OwnSums(ICsiLink main, string call)
        {
            if (Solved is not { } solved || Defs is not { } defs || Combinations.Count == 0 || solved.EachCase) return;
            var (made, said) = Sums(call, [.. Enumerable.Range(0, cases.Count).Where(i => Combinations.Contains(cases[i]))], i => cases[i], defs, solved, main.Program.Name,
                c => solved.Unproven(call, c) is null && (solved.StepsShown(call, c) < 2 || solved.UnprovenStep(call, c) is null),
                i => (InFolder(folder, call, i) || Read(main, call, [i], out _, out _)) && InFolder(folder, call, i) ? Load(folder, call, i) : null,
                (i, rows) => Keep(folder, call, i, rows));
            if (said is null) return;
            SolvedNotes.Add(said);
            TraceLine($"{said} ({made} made)");
        }

        /// <summary>Whether a call's load cases in the folder were read by this run to check them one by one (SAFE's), so they are not read again.</summary>
        private bool Checked(string call) => Solved is { EachCase: true } && SolvedResults.Fields.ContainsKey(call);

        /// <summary>The results folder made ready, once: kept when it is of this same analysis, else emptied.</summary>
        private bool Begin()
        {
            if (_keep is { } had) return had;
            var keep = KeepsFor(folder, stamp, cases);
            if (!keep && Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, ReadingFile), new JsonObject { ["stamp"] = stamp, ["units"] = "set again", ["cases"] = new JsonArray(cases.Select(c => (JsonNode)c).ToArray()) }.ToJsonString());
            // A combination may have other factors than in the run before of this same analysis: read again, with what was made from it.
            if (keep && Combinations.Count > 0)
            {
                foreach (var call in Directory.GetDirectories(folder).Select(d => Path.GetFileName(d)).ToList())
                    for (var i = 0; i < cases.Count; i++) if (Combinations.Contains(cases[i]) && File.Exists(CaseFile(folder, call, i))) File.Delete(CaseFile(folder, call, i));
                FrameStresses.Forget(folder);
                JointTables.Forget(folder);
            }
            _keep = keep;
            return keep;
        }

        /// <summary>What works out the results when they are shown, once <see cref="Fast"/> has made it; null when the model's files do not allow it.</summary>
        public SolvedResults? Solved { get; private set; }

        /// <summary>What the check against the program found, in words, for the run's report.</summary>
        public List<string> SolvedNotes { get; } = [];

        /// <summary>
        /// The joint and member results made ready to show the moment the analysis is done (Ahmed 2026-12-23: "you click
        /// run then it returns the results in no time"): they are worked out from the program's own displacements a load
        /// case at a time when they are shown (<see cref="SolvedResults"/>). The joints and frames are set against one
        /// load case of the program first (under a second each, and it gives the frames' stations); the shells, 14 s a
        /// read on his model, are shown as not proven until <see cref="Prove"/>. The calls it serves.
        /// </summary>
        public IReadOnlyList<string> Fast(ICsiLink main, IEnumerable<string> calls)
        {
            if (YModel is null || cases.Count == 0) return [];
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var keep = Begin();
            string? why = null;
            Solved = keep ? SolvedResults.Of(folder) : null;
            var anew = Solved is null;
            if (Solved is null) { Solved = SolvedResults.Make(main, YModel, folder, cases.Where(c => !Combinations.Contains(c)).ToList(), out why); if (Spectra is not null) Solved?.Give(Spectra, Histories ?? new Dictionary<string, SolvedResults.Timed>(), StepLoads, Bends); }
            if (Solved is null) { SolvedNotes.Add($"The joint and member results are read from {main.Program.Name}: its result files could not be used ({why})."); TraceLine(SolvedNotes[^1]); return []; }
            var strains = Path.Combine(folder, "AreaStrainShell");
            foreach (var c in calls.Distinct(StringComparer.Ordinal).OrderBy(c => Array.IndexOf(Order, c)))
            {
                if (Solved.Take(c) is { } not) { SolvedNotes.Add($"{c} is read from {main.Program.Name} ({not})."); TraceLine(SolvedNotes[^1]); continue; }
                // SAFE's shells too: nothing of it is shown before one load case of it was found the same (no model of it has been proven)
                if (!IsShell(c) || Solved.EachCase) Check(main, c, only: SolvedResults.Plain);
                // strains an older version read are in the size ETABS's API gives them, not its table's: read again
                if (c == "AreaStrainShell" && anew && Directory.Exists(strains)) WhenFree(() => Directory.Delete(strains, true));
            }
            Solved.Save();
            foreach (var c in Solved.Calls) _calls.Add(c);
            WriteIndex(complete: false);
            TraceLine($"worked out: {string.Join(", ", Solved.Calls)} ready after {watch.ElapsedMilliseconds} ms");
            return Solved.Calls;
        }

        /// <summary>
        /// Sets what is worked out against the program: a load case of each class of each call, row by row. A class that
        /// differs is read from the program instead (<see cref="Probe"/>, which comes after); a few elements that differ
        /// are read from it for every load case. <paramref name="first"/>: only what the Engine draws first (every call
        /// but the shells' stresses, strains and joint forces).
        /// </summary>
        public void Prove(ICsiLink main, bool first)
        {
            if (Solved is null) return;
            foreach (var c in Solved.Calls)
            {
                if (first && IsShell(c) && c != "AreaForceShell" && !Solved.EachCase && Solved.Sample(c).Count == 0) continue;
                var had = Solved.Checks(c).All(k => Solved.MemberModes(c, cases[k.Case])); // proven by an earlier run of this same analysis, or by the first part of this one
                if (first) Quick(main, c);
                Check(main, c, only: null);
                // the flat elements take a call each, so they wait until the story results are shown; the view says so meanwhile
                if (!first && (!had || !Solved.HasRest(c))) Rest(main, c);
                Others(main, c);
                Solved.Save();
            }
            foreach (var c in _calls.Where(c => Solved.Calls.Contains(c) == false && !InFolder(folder, c, 0)).ToList()) _calls.Remove(c);
            WriteIndex(complete: false);
        }

        /// <summary>The shell calls set against the program for a few elements so far, each with its plain load case (<see cref="ProveWhole"/>).</summary>
        private readonly List<(string Call, string Kind, int Case)> _few = [];

        /// <summary>
        /// A large model's shells set against the program for a few elements spread over it, for a load case of each kind: ETABS
        /// takes a minute and a half to give every element of three load cases, for each of the four calls (large-10 of 2026-12-31),
        /// and the story, modal and design results waited for it. Every element is set against it at the end (<see cref="ProveWhole"/>).
        /// What is not settled here goes the longer way.
        /// </summary>
        private void Quick(ICsiLink main, string call)
        {
            if (!IsShell(call) || Solved!.EachCase || Solved.Sample(call) is not { Count: > 0 } sample) return;
            var checks = Solved.Checks(call).Where(k => !Solved.MemberModes(call, cases[k.Case])).ToList();
            if (checks.Count == 0 || checks.Any(k => InFolder(folder, call, k.Case))) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var parts = checks.ToDictionary(k => k.Case, _ => new List<Read>());
            var names = checks.Select(k => cases[k.Case]).ToList();
            var asked = new List<string>();
            foreach (var e in sample)
            {
                if (watch.Elapsed > FewTime) break;
                try
                {
                    var split = Split(Call(main, call, names, [], e, 1), names);
                    foreach (var k in checks) parts[k.Case].Add(split[cases[k.Case]]);
                    asked.Add(e);
                }
                catch (Exception ex) when (ex is EtabsException or InvalidOperationException or TargetInvocationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or System.Runtime.InteropServices.COMException)
                { TraceLine($"{call}: {e} was not given ({(ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message})"); break; }
            }
            if (asked.Count < Math.Min(LeastFew, sample.Count)) return;
            foreach (var k in checks)
            {
                var differs = Solved.Prove(call, k.Kind, cases[k.Case], Joined(parts[k.Case]), asked);
                TraceLine($"{call} ({k.Kind}, {cases[k.Case]}) worked out against {main.Program.Name} for {asked.Count} elements: {differs ?? "the same"} ({watch.ElapsedMilliseconds} ms)");
                SolvedNotes.Add(differs is null ? $"{call} ({k.Kind} load cases) worked out from the displacements is {main.Program.Name}'s own, checked on {cases[k.Case]} for {asked.Count} elements spread over the model."
                    : $"{call} ({k.Kind} load cases) is read from {main.Program.Name}: what was worked out for {cases[k.Case]} is not the same ({differs}).");
                if (differs is null && k.Kind == SolvedResults.Plain) _few.Add((call, k.Kind, k.Case));
            }
        }

        /// <summary>
        /// Every element of the shell forces and joint forces set against the program for one load case, after all else is read
        /// (<see cref="Quick"/> took a few of them): it holds nothing back. The stresses and strains are made from the same
        /// forces, so the few say enough of them. What was found, in words.
        /// </summary>
        public List<string> ProveWhole(ICsiLink main)
        {
            var said = new List<string>();
            foreach (var (call, kind, at) in _few.Where(k => k.Call is "AreaForceShell" or "AreaJointForceShell").ToList())
            {
                if (!Solved!.Has(call, cases[at])) continue;
                // A very large model's: other elements than the first few, twice as many, instead of all. ETABS needs about half a minute for each load case of every
                // element of the large building, and its own files give them all by the same rule (fault F105, 2027-01-02).
                if (Solved.Sample(call, WiderSample) is { Count: > 0 } wider)
                {
                    var (some, asked) = Few(main, call, cases[at], wider, out var silent);
                    if (asked.Count < Math.Min(LeastFew, wider.Count)) { said.Add($"{call} for {cases[at]} is checked for a few elements only: {main.Program.Name} did not give more ({silent ?? "no answer"})."); break; }
                    var odd = Solved.Rest(call).Count;
                    var other = Solved.Prove(call, kind, cases[at], some, asked);
                    TraceLine($"{call} ({kind}, {cases[at]}) worked out against {main.Program.Name}, {asked.Count} more elements: {other ?? "the same"}");
                    // a few of them differ: then every one is looked at, as before
                    if (other is not null || Solved.Rest(call).Count == odd)
                    {
                        said.Add(other is null ? $"{call} worked out from the displacements is {main.Program.Name}'s own, checked on {asked.Count} more elements for {cases[at]}." : $"{call} is not {main.Program.Name}'s and is not shown for its {kind} load cases: what was worked out for {cases[at]} differs ({other}).");
                        continue;
                    }
                }
                if (!Read(main, call, [at], out var why, out _) || !InFolder(folder, call, at)) { said.Add($"{call} for {cases[at]} is not checked for every element: {main.Program.Name} did not give it ({why ?? _diskFull ?? "no answer"})."); break; }
                var before = Solved.Rest(call).Count;
                var differs = Solved.Prove(call, kind, cases[at], Load(folder, call, at));
                TraceLine($"{call} ({kind}, {cases[at]}) worked out against {main.Program.Name}, every element: {differs ?? "the same"}");
                said.Add(differs is null ? $"{call} worked out from the displacements is {main.Program.Name}'s own, checked on every element for {cases[at]}." : $"{call} is not {main.Program.Name}'s and is not shown for its {kind} load cases: what was worked out for {cases[at]} differs ({differs}).");
                if (differs is null && Solved.Rest(call).Count > before) Rest(main, call);
            }
            if (said.Count > 0) { Solved!.Save(); WriteIndex(complete: true); }
            return said;
        }

        /// <summary>Reads of one element each, one after the other.</summary>
        private static Read Joined(List<Read> all)
        {
            var rows = new Read { Rows = all.Sum(r => r.Rows) };
            if (all.Count == 0) return rows;
            T[] One<T>(IEnumerable<(T[] Values, int Rows)> of) => of.SelectMany(p => p.Values.Take(p.Rows)).ToArray();
            for (var i = 0; i < all[0].Texts.Count; i++) rows.Texts.Add((all[0].Texts[i].Name, One(all.Select(r => (r.Texts[i].Values, r.Rows)))));
            for (var i = 0; i < all[0].Numbers.Count; i++) rows.Numbers.Add((all[0].Numbers[i].Name, One(all.Select(r => (r.Numbers[i].Values, r.Rows)))));
            return rows;
        }

        /// <summary>
        /// The frames' and shells' modes set against the program, when everything else has been read and checked: on a large
        /// model ETABS may not come back from them (<see cref="SolvedResults.MemberModes"/>), and is then asked nothing more.
        /// What is not proven stays shown and says so. What was found, in words.
        /// </summary>
        public List<string> ProveModes(ICsiLink main)
        {
            var said = new List<string>();
            if (Solved is null) return said;
            string? silent = null;
            foreach (var c in Solved.Calls.OrderBy(c => Array.IndexOf(Order, c)).ToList())
                foreach (var (_, kind, at) in Solved.Checks(c).Where(k => Solved.MemberModes(c, cases[k.Case])).ToList())
                {
                    var why = silent;
                    if (why is null && !InFolder(folder, c, at) && Solved.Sample(c) is { Count: > 0 } sample)
                    {
                        var (rows, asked) = Few(main, c, cases[at], sample, out silent);
                        if (asked.Count < Math.Min(LeastFew, sample.Count)) { said.Add($"{c} for {cases[at]} is worked out from the modes' displacements and not proven: {main.Program.Name} did not give it ({silent ?? "no answer"})."); continue; }
                        var off = Solved.Prove(c, kind, cases[at], rows, asked);
                        TraceLine($"{c} ({kind}, {cases[at]}) worked out against {main.Program.Name} for {asked.Count} elements: {off ?? "the same"}");
                        said.Add(off is null ? $"{c} (modes load cases) worked out from the displacements is {main.Program.Name}'s own, checked on {cases[at]} row by row for {asked.Count} elements spread over the model."
                            : $"{c} for {cases[at]} is not {main.Program.Name}'s and is not shown: what was worked out differs ({off}).");
                        continue;
                    }
                    if (why is null && !InFolder(folder, c, at) && !Read(main, c, [at], out why, out _)) silent = why;
                    if (why is not null || !InFolder(folder, c, at)) { said.Add($"{c} for {cases[at]} is worked out from the modes' displacements and not proven: {main.Program.Name} did not give it ({why ?? _diskFull ?? "no answer"})."); continue; }
                    var differs = Solved.Prove(c, kind, cases[at], Load(folder, c, at));
                    TraceLine($"{c} ({kind}, {cases[at]}) worked out against {main.Program.Name}: {differs ?? "the same"}");
                    said.Add(differs is null ? $"{c} (modes load cases) worked out from the displacements is {main.Program.Name}'s own, checked on {cases[at]} row by row." : $"{c} for {cases[at]} is {main.Program.Name}'s: what was worked out is not the same ({differs}).");
                    // the worked out rows have every mode, the program's the first one: those are shown when they are the same
                    if (differs is null) WhenFree(() => File.Delete(CaseFile(folder, c, at)));
                }
            // The elements that are not worked out, for every modal load case: a second one had none of them, as only the first is set against the program
            // (the PC's full test of 0.5.3, 2027-01-02, fault F8: RS22's case MU, 1,416 rows of SAP2000's 1,488).
            foreach (var c in Solved.Calls.OrderBy(c => Array.IndexOf(Order, c)).ToList())
                for (var at = 0; at < cases.Count && silent is null; at++)
                    if (Solved.MemberModes(c, cases[at]) && OtherModes(main, c, at) is { } others) said.Add(others);
            // A call read from the program whole has the first mode only, and every later mode was picked empty (an ETABS 21.2 example with a
            // deck and a steel beam, 2026-12-31: 40 rows of 480). Those are read again with every mode.
            foreach (var c in _calls.OrderBy(c => Array.IndexOf(Order, c)).ToList())
                for (var at = 0; at < cases.Count && silent is null; at++)
                    if (Solved.ModesOfCase(cases[at]) is var modes && modes > 1 && !Solved.Has(c, cases[at]) && InFolder(folder, c, at)
                        && Load(folder, c, at) is var had && had.Rows > 0 && had.Numbers.FirstOrDefault(n => n.Name == "StepNum").Values is { } steps && steps.All(s => s == 1))
                    {
                        if ((long)had.Rows * modes > MostModesAsked) { said.Add($"{c} for {cases[at]}: only the first of {modes} modes is read from {main.Program.Name}, as the model is large. Open the others there."); continue; }
                        var whole = EveryMode(main, () => Read(main, c, [at], out silent, out _));
                        whole = whole && silent is null && Load(folder, c, at).Numbers.First(n => n.Name == "StepNum").Values.Distinct().Count() == modes;
                        said.Add(whole ? $"{c} for {cases[at]} is read from {main.Program.Name}, every mode." : $"{c} for {cases[at]}: only the first of {modes} modes is read from {main.Program.Name} ({silent ?? "no answer"}).");
                    }
            if (said.Count > 0) { Solved.Save(); WriteIndex(complete: true); }
            return said;
        }

        /// <summary>The most rows of every mode asked of the program in one call: a large model's did not come back in 3 minutes (2026-12-24).</summary>
        internal static int MostModesAsked { get; set; } = 200_000;

        /// <summary>Asks the program with its output options set to every mode: it gives the first one only otherwise. The options are put back.</summary>
        private static T EveryMode<T>(ICsiLink main, Func<T> ask)
        {
            var had = main.Raw("ask for every mode", m =>
            {
                dynamic setup = m.Results.Setup;
                int first = 1, last = 1; var all = false;
                try { setup.GetOptionModeShape(ref first, ref last, ref all); setup.SetOptionModeShape(1, 1, true); return (object)(first, last, all); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { return null!; }
            });
            try { return ask(); }
            finally
            {
                if (had is (int f, int l, bool a)) main.Raw("put the modes asked for back", m => { try { m.Results.Setup.SetOptionModeShape(f, l, a); } catch (Exception ex) when (ex is not OutOfMemoryException) { } return (object)0; });
            }
        }

        /// <summary>
        /// The modes of the elements that are not worked out (a joist, a beam with coupled axes), read from the program one at a
        /// time: until 2026-12-31 the modes were shown without them (one-check models O1 and design-engine-8). What is said of them.
        /// </summary>
        private string? OtherModes(ICsiLink main, string call, int at)
        {
            if (!Solved!.Has(call, cases[at]) || Solved.Odd(call) is not { Count: > 0 } odd || Solved.HasOdd(call, at)) return null;
            var why = default(string);
            var (rows, asked) = EveryMode(main, () => Few(main, call, cases[at], [.. odd], out why));
            if (asked.Count == odd.Count && Solved.KeepOdd(call, at, rows)) return $"{call} for {cases[at]}: {odd.Count:N0} elements ({Solved.OddWhy(call)}) are read from {main.Program.Name}, every mode.";
            return $"{call} for {cases[at]}: {odd.Count:N0} elements ({Solved.OddWhy(call)}) are not in it, as {main.Program.Name} did not give every mode of them ({why ?? "not in the time given"}).";
        }

        /// <summary>The fewest elements of <see cref="SolvedResults.Sample"/> that say anything of a whole model, and how long one call's are asked for.</summary>
        private const int LeastFew = 10;
        /// <summary>How many elements the last check takes of a model of so many that all would take ETABS minutes.</summary>
        internal static int WiderSample { get; set; } = 120;
        internal static TimeSpan FewTime { get; set; } = TimeSpan.FromSeconds(60);

        /// <summary>
        /// One load case of a call for a few elements, asked one at a time: the modes of a large model's every frame or shell
        /// did not come back in 3 minutes (large timed run, 2026-12-24). The rows one after the other, and the elements they are of.
        /// </summary>
        private (Read Rows, List<string> Asked) Few(ICsiLink main, string call, string loadCase, IReadOnlyList<string> elements, out string? why)
        {
            why = null;
            var all = new List<Read>();
            var asked = new List<string>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var e in elements)
            {
                if (watch.Elapsed > FewTime) break;
                try { all.Add(Call(main, call, [loadCase], [], e, 1)); asked.Add(e); }
                catch (Exception ex) when (ex is EtabsException or InvalidOperationException or TargetInvocationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or System.Runtime.InteropServices.COMException)
                { why = (ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message; break; }
            }
            TraceLine($"{call} for {loadCase}: {asked.Count} of {elements.Count} elements, {watch.ElapsedMilliseconds} ms{(why is null ? "" : "; " + why)}");
            return (Joined(all), asked);
        }

        private void Check(ICsiLink main, string call, string? only)
        {
            if (only is not null && Solved!.EachCase) { CheckFirst(main, call, only); return; }
            var checks = Solved!.Checks(call).Where(k => (only is null || k.Kind == only) && !Solved.MemberModes(call, cases[k.Case])).ToList();
            // the frames' and joints' rows are laid out from a plain load case: without one the call stays with the program
            if (checks.Count == 0) { if (only == SolvedResults.Plain && !Solved.HasPlain(call)) GiveUp(main, call, "it has no plain load case to check it on"); return; }
            Check(main, call, checks);
        }

        /// <summary>The most load cases a SAFE call is tried on before it is shown, when they give nothing but zeros.</summary>
        private const int MostFirst = 3;

        /// <summary>
        /// SAFE's: one load case found the same before anything of the call is shown (<see cref="SolvedResults.Shows"/>).
        /// One that moves nothing, or has only zeros in this call (the reactions of a mat on soil), proves nothing, so the
        /// next one is taken; after a few the call stays with the program.
        /// </summary>
        private void CheckFirst(ICsiLink main, string call, string kind)
        {
            if (Solved!.Shows(call)) return; // by an earlier run of this same analysis
            var tried = 0;
            foreach (var k in Solved.Checks(call).Where(k => k.Kind == kind && Solved.Moves(cases[k.Case])).Take(MostFirst).ToList())
            {
                Check(main, call, [k]);
                tried++;
                if (Solved.Shows(call) || !Solved.Calls.Contains(call)) return;
            }
            GiveUp(main, call, tried > 0 ? $"the {tried} load case{(tried == 1 ? "" : "s")} it was checked on gave nothing but zeros" : "it has no plain load case that moves the model to check it on");
        }

        private void Check(ICsiLink main, string call, List<(string Class, string Kind, int Case)> checks)
        {
            var todo = checks.Where(k => !InFolder(folder, call, k.Case)).Select(k => k.Case).ToArray();
            string? why = null;
            foreach (var chunk in todo.Chunk(CasesPerCall(call))) if (!Read(main, call, chunk, out why, out _)) break;
            var same = new List<string>();
            foreach (var (_, kind, at) in checks)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                // A program that does not come back gives nothing in the place of what is worked out either: that stays shown and says it
                // is not proven (large-6 of 2026-12-31: one call ETABS did not answer took every joint and member result off the model).
                if (!InFolder(folder, call, at) && !Solved!.EachCase && why is not null && Silent(why))
                {
                    SolvedNotes.Add($"{call} is worked out from the displacements and not proven: {main.Program.Name} did not give {cases[at]} to check it on ({why}).");
                    TraceLine(SolvedNotes[^1]);
                    break;
                }
                if (!InFolder(folder, call, at)) { GiveUp(main, call, $"it did not give {cases[at]} to check it on ({why ?? _diskFull ?? "no answer"})"); break; }
                // a call given up while its load cases are checked one by one: the ones read are the program's own
                if (Solved!.EachCase && !Solved.Has(call, cases[at])) break;
                var differs = Solved.Prove(call, kind, cases[at], Load(folder, call, at));
                TraceLine($"{call} ({kind}, {cases[at]}) worked out against {main.Program.Name}: {differs ?? "the same"}{(Solved.Rest(call) is { Count: > 0 } rest ? $" but {string.Join(", ", rest.Take(12))}{(rest.Count > 12 ? ", ..." : "")}" : "")} ({watch.ElapsedMilliseconds} ms)");
                if (differs is null && Solved.EachCase) same.Add(cases[at]); // said once for all of them
                else SolvedNotes.Add(differs is null ? $"{call} ({kind} load cases) worked out from the displacements is {main.Program.Name}'s own, checked on {cases[at]} row by row." : $"{call} ({kind} load cases) is read from {main.Program.Name}: what was worked out for {cases[at]} is not the same ({differs}).");
                // ETABS gives the shell strains without names, a thousand times its own table's, and only the first mode of
                // the modes: the worked out rows, which are whole, are shown instead. Strains that differ are read again, in
                // the size of the table once another load case has shown it.
                if (call == "AreaStrainShell" || differs is null && kind == SolvedResults.ModesOf) WhenFree(() => File.Delete(CaseFile(folder, call, at)));
            }
            if (same.Count > 0) SolvedNotes.Add($"{call} worked out from the displacements is {main.Program.Name}'s own, checked row by row on {string.Join(", ", same.Take(6))}{(same.Count > 6 ? $" and {same.Count - 6} more load cases" : "")}.");
        }

        /// <summary>Whether a refused call is one the program did not come back from, by the link's own words.</summary>
        private static bool Silent(string why) => why.Contains("did not come back from", StringComparison.Ordinal) || why.Contains("has still not come back from", StringComparison.Ordinal);

        /// <summary>A call is not worked out after all, and the run's report says why.</summary>
        private void GiveUp(ICsiLink main, string call, string why)
        {
            Solved!.Drop(call, why);
            SolvedNotes.Add($"{call} is read from {main.Program.Name} ({why}).");
            TraceLine(SolvedNotes[^1]);
        }

        private string? _picked;

        /// <summary>
        /// The elements of a call that are not worked out (<see cref="SolvedResults.Odd"/>), read from the program: their objects
        /// selected there once, and each call then asked for the selection only, many load cases at a time. When the
        /// program does not give them the whole call is read from it, so nothing is left out.
        /// </summary>
        private void Others(ICsiLink main, string call)
        {
            if (!Solved!.Calls.Contains(call) || Solved.Odd(call) is not { Count: > 0 } odd) return;
            var at = Enumerable.Range(0, cases.Count).Where(i => Solved.Has(call, cases[i]) && !Solved.MemberModes(call, cases[i]) && !Solved.HasOdd(call, i)).ToList();
            if (at.Count == 0) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            say($"reading {odd.Count:N0} elements from {main.Program.Name} ({call})");
            try
            {
                var kind = IsShell(call) ? "area" : "frame";
                if (_picked != kind)
                {
                    _picked = null;
                    main.ClearSelection();
                    foreach (var o in Solved.OddObjects(call))
                        try { main.Select(kind, o); }
                        catch (EtabsException) when (kind == "frame") { main.Select("tendon", o); } // a tendon modelled as elements gives frame forces too
                    _picked = kind;
                }
                // as many rows a call as the shells' of ten load cases of a large model, or every load case of a few elements
                foreach (var chunk in at.Chunk(Math.Clamp(200_000 / odd.Count, 1, 60)))
                {
                    var names = chunk.Select(i => cases[i]).ToList();
                    var split = Split(Call(main, call, names, [], "", 3), names); // eItemTypeElm 3: the selected objects' elements
                    foreach (var i in chunk) if (!Solved.KeepOdd(call, i, split[cases[i]])) throw new EtabsException($"it did not give all {odd.Count:N0} elements selected for {cases[i]}");
                }
                SolvedNotes.Add($"{call}: {odd.Count:N0} elements ({Solved.OddWhy(call)}) are read from {main.Program.Name}, the others are worked out.");
                TraceLine($"{SolvedNotes[^1]} {at.Count} load cases, {watch.ElapsedMilliseconds} ms");
            }
            catch (Exception ex) when (ex is EtabsException or InvalidOperationException or TargetInvocationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or System.Runtime.InteropServices.COMException)
            { GiveUp(main, call, $"{odd.Count:N0} elements are not worked out ({Solved.OddWhy(call)}), and {(ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message}"); }
        }

        /// <summary>
        /// The elements too flat to work out to every digit whose values are the program's all the same, to one in a hundred thousand of their largest, in a load case of each
        /// kind: they are not read for every load case. On the large building the 39 flat shells of 120,365 took 67 s for 108 load cases (fault F105; Ahmed 2027-01-01: a
        /// difference like 100.001 against 100 is fine).
        /// </summary>
        private List<string> Near(ICsiLink main, string call, IReadOnlyList<string> elements)
        {
            var names = Solved!.OneOfEach(call);
            if (names.Count == 0 || elements.Count < 4) return [];
            var mine = new Dictionary<string, Dictionary<string, Read>>(StringComparer.Ordinal);
            try
            {
                foreach (var c in names) mine[c] = Solved.Of(call, c, elements);
                var near = new List<string>();
                foreach (var e in elements)
                {
                    var split = Split(Call(main, call, names, [], e, 1), names);
                    if (names.All(c => mine[c].TryGetValue(e, out var m) && SolvedResults.Near(split[c], m, Solved.Times(call)))) near.Add(e);
                }
                TraceLine($"{call}: {near.Count} of {elements.Count} very flat elements are {main.Program.Name}'s own to one in {1 / SolvedResults.Close:N0} for {string.Join(", ", names)} ({_rest.ElapsedMilliseconds} ms so far)");
                if (near.Count > 0) SolvedNotes.Add($"{call}: {near.Count} very flat element{(near.Count == 1 ? "" : "s")} worked out as the others: {main.Program.Name}'s own to one in {1 / SolvedResults.Close:N0}, checked on {string.Join(", ", names)}.");
                return near;
            }
            catch (Exception ex) when (ex is EtabsException or InvalidOperationException or IOException or ArgumentException or KeyNotFoundException or TargetInvocationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or System.Runtime.InteropServices.COMException)
            { return []; } // read as before, where any trouble is said
        }

        /// <summary>How long the elements that differ are read for, all calls together, before the rest are only named.</summary>
        internal static TimeSpan RestTime { get; set; } = TimeSpan.FromSeconds(60);
        private readonly System.Diagnostics.Stopwatch _rest = new();

        private void Rest(ICsiLink main, string call)
        {
            var elements = Solved!.Rest(call);
            var at = Enumerable.Range(0, cases.Count).Where(i => Solved.Has(call, cases[i]) && !Solved.MemberModes(call, cases[i])).ToList();
            // a call whose every load case is the program's own has no elements left to read
            if (elements.Count == 0 || at.Count == 0) return;
            _rest.Start();
            if (!Solved.EachCase && Near(main, call, elements) is { Count: > 0 } near)
            {
                Solved.Settle(call, near);
                elements = elements.Except(near).ToList();
                if (elements.Count == 0) { _rest.Stop(); return; }
            }
            var parts = at.ToDictionary(i => i, _ => new List<(string, Read)>());
            string? why = null;
            var read = new List<string>();
            foreach (var e in elements)
            {
                if (_rest.Elapsed > RestTime) { why = "not read in the time given"; break; }
                try
                {
                    var names = at.Select(i => cases[i]).ToList();
                    var split = Split(Call(main, call, names, [], e, 1), names);
                    foreach (var i in at) parts[i].Add((e, split[cases[i]]));
                    read.Add(e);
                }
                catch (Exception ex) when (ex is EtabsException or InvalidOperationException or TargetInvocationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or System.Runtime.InteropServices.COMException)
                { why = (ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message; break; }
            }
            _rest.Stop();
            string Said(IReadOnlyList<string> of) => $"{of.Count} element{(of.Count == 1 ? "" : "s")} ({string.Join(", ", of.Take(8))}{(of.Count > 8 ? ", ..." : "")})";
            if (read.Count > 0)
            {
                foreach (var (i, p) in parts) Solved.KeepRest(call, i, p);
                SolvedNotes.Add($"{call}: {Said(read)} too flat to work out to every digit, or found to differ, {(read.Count == 1 ? "is" : "are")} read from {main.Program.Name}.");
            }
            if (why is not null)
            {
                var left = elements.Except(read).ToList();
                Solved.Differ(call, $"{Said(left)} can differ from {main.Program.Name}'s in the last digits and {(left.Count == 1 ? "was" : "were")} not read from it ({why})");
                SolvedNotes.Add($"{call}: {Said(left)} can differ from {main.Program.Name}'s in the last digits and could not be read from it ({why}).");
            }
            TraceLine($"{call}: {read.Count} of {elements.Count} elements read from {main.Program.Name} for {at.Count} load cases ({_rest.ElapsedMilliseconds} ms so far{(why is null ? "" : "; " + why)})");
        }

        /// <summary>
        /// The analysed model (the run copy's .EDB) whose .Y files may give the joint results (<see cref="YJointResults"/>);
        /// null to read them all through the program's API.
        /// </summary>
        public string? YModel { get; set; }

        /// <summary>The response spectrum cases of the model that was run (<see cref="SolvedResults.SpectraOf"/>): worked out from their modes too.</summary>
        public IReadOnlyDictionary<string, SolvedResults.Spectrum>? Spectra { get; set; }

        /// <summary>Its time histories from modes, each with its steps and the time of one (<see cref="SolvedResults.TimesOf"/>).</summary>
        public IReadOnlyDictionary<string, SolvedResults.Timed>? Histories { get; set; }
        /// <summary>The loads of its multi-step static load cases, step by step (SAP2000 only).</summary>
        public IReadOnlyDictionary<string, List<CsiProMax.ProgramFiles.SdbEdits.StepLoad>>? StepLoads { get; set; }
        /// <summary>Its nonlinear load cases with P-delta (<see cref="SolvedResults.BendsOf"/>).</summary>
        public IReadOnlyList<string>? Bends { get; set; }

        /// <summary>What the .Y files gave, or why they were not used, in words (said once by the run).</summary>
        public string? YNote { get; private set; }

        /// <summary>
        /// The joint calls whose load cases the .Y files gave, after one load case read through the API was found to be
        /// the same, row by row. The other calls, and these when anything differs, are read through the API as before.
        /// </summary>
        private Dictionary<string, HashSet<int>> FromY(ICsiLink main, List<string> calls, bool keep)
        {
            var done = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
            var joint = calls.Where(YJointResults.Calls.ContainsKey).ToList();
            // checked on one load case only, which is not enough for a program no model of has been proven (SAFE)
            if (YModel is null || joint.Count == 0 || cases.Count == 0 || SolvedResults.IsSafe(YModel)) return done;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            using var y = YJointResults.Open(YModel, out var why);
            if (y is null) { YNote = "Joint results read through the program: the .Y files could not be read (" + why + ")."; TraceLine(YNote); return done; }
            List<(string Obj, int Joint)> order;
            try { order = YJointResults.Order(y, main.Points().Select(p => p.Name).ToList()); }
            catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { YNote = "Joint results read through the program: its point list could not be read (" + ex.Message + ")."; return done; }
            // the load case checked against the program: the first plain one (a single value), read through the API
            var check = Enumerable.Range(0, cases.Count).FirstOrDefault(i => y.Case(cases[i]) is { Kind: CsiProMax.ProgramFiles.RunCaseKind.LinearStatic, Steps: 1, HasResults: true }, -1);
            if (check < 0) { YNote = "Joint results read through the program: no plain load case to check the .Y files against."; return done; }
            foreach (var call in joint)
            {
                if (!(keep && Current(folder, call, check)) && !Read(main, call, [check], out var failed, out _)) { TraceLine($"{call}: the check case could not be read ({failed})"); continue; }
                var api = Load(folder, call, check);
                var mine = YJointResults.Rows(y, order, call, cases[check]);
                var differs = mine is null ? "the .Y files do not hold it" : YJointResults.Differs(api, mine);
                if (differs is not null) { YNote = $"Joint results read through the program: {call} for {cases[check]} from the .Y files is not the program's ({differs})."; TraceLine(YNote); return done; }
                // the check case is in the folder already; case 0 too when the probe read it through the API
                var taken = new HashSet<int> { check };
                for (var i = 1; i < cases.Count; i++)
                {
                    if (i == check) continue;
                    if (YJointResults.Rows(y, order, call, cases[i]) is not { } rows) continue; // not held that way: read through the API
                    Keep(folder, call, i, rows);
                    _missing.TryRemove((call, i), out _);
                    taken.Add(i);
                }
                Interlocked.Add(ref _done, taken.Count(i => i > 0));
                done[call] = taken;
                TraceLine($"{call}: {taken.Count} load cases from the .Y files, {cases.Count - 1 - taken.Count(i => i > 0)} left to the program");
            }
            if (done.Count > 0)
                YNote = $"Joint {string.Join(" and ", done.Keys.Select(c => c == "JointDispl" ? "displacements" : "reactions"))} of {cases.Count} load cases taken from the program's own result files (.Y) in {watch.Elapsed.TotalSeconds:0.0} s, after {cases[check]} was checked against the program row by row.";
            return done;
        }

        /// <summary>The calls the program refused for the first load case, with its words: they are read as tables.</summary>
        public IReadOnlyList<string> Failures => _failed.Values.ToList();

        /// <summary>
        /// Set when the disk the results folder is on has less than <see cref="DiskReserve"/> left: nothing more is
        /// written, so Windows and the program keep room to work, and every load case not read is named with this.
        /// </summary>
        private volatile string? _diskFull;

        /// <summary>
        /// The disk space the rest of the read needs, against what is free, said once after <see cref="Probe"/> (Ahmed's
        /// model: about 25 GB of results). Worked out from the first load case of each call, which Probe has written:
        /// every other load case of a call gives the same rows. Null when nothing is left to read.
        /// </summary>
        public string? Space()
        {
            long need = 0;
            var left = _work.ToArray();
            foreach (var call in _calls)
            {
                var first = CaseFile(folder, call, 0);
                if (!File.Exists(first)) continue;
                need += new FileInfo(first).Length * left.Where(j => j.Call == call).Sum(j => (long)j.Cases.Length);
            }
            if (need == 0) return null;
            var free = FreeBytes(folder);
            var drive = Drive(folder);
            if (free is not long f) return $"The rest of the results need about {Gb(need)} on {drive}.";
            if (f - need >= DiskReserve) return $"The rest of the results need about {Gb(need)}; {Gb(f)} is free on {drive}.";
            return $"Not enough disk space: the rest of the results need about {Gb(need)}, and {Gb(f)} is free on {drive}. " +
                   $"Free about {Gb(need + DiskReserve - f)} on {drive} while the run reads; it stops writing when {Gb(DiskReserve)} is left, " +
                   "names every load case it could not keep, and the next run of the same analysis reads only those.";
        }

        /// <summary>The load cases read by numbers that did not come back, each with why ("call for case: why").</summary>
        public IReadOnlyList<string> Missing => _missing.OrderBy(m => Array.IndexOf(Order, m.Key.Call)).ThenBy(m => m.Key.Case).Select(m => $"{m.Key.Call} for {cases[m.Key.Case]}: {m.Value}").ToList();

        /// <summary>Helper windows take load cases from the list as each becomes ready, in the background.</summary>
        public void Helpers(Packs.PackHelpers? helpers)
        {
            if (helpers is not { Asked: > 0 } || _work.IsEmpty) return;
            var feeder = new Thread(() =>
            {
                foreach (var link in helpers.AsReady())
                {
                    if (_work.IsEmpty) break;
                    var t = new Thread(() => { Take(link, once: false); }) { IsBackground = true, Name = "CSI ProMax numeric results helper" };
                    lock (_threads) { t.Start(); _threads.Add(t); _windows++; }
                }
            }) { IsBackground = true, Name = Feeder };
            lock (_threads) _threads.Add(feeder);
            feeder.Start();
        }

        /// <summary>The window that ran the model reads what is left with the helpers, then the folder is marked finished.</summary>
        public HashSet<string> Finish(ICsiLink main, List<string> lines)
        {
            var here = Take(main, once: false);
            // The helpers reading finish their load cases; a load case a helper handed back is read here.
            while (true)
            {
                List<Thread> reading;
                lock (_threads) reading = _threads.Where(t => t.IsAlive && t.Name != Feeder).ToList();
                if (reading.Count == 0 && (_work.IsEmpty || !here)) break;
                foreach (var t in reading) t.Join();
                if (here) here = Take(main, once: false);
            }
            // No window is left to read what is still on the list: named, not lost without a word.
            while (_work.TryDequeue(out var left))
                foreach (var i in left.Cases) _missing[(left.Call, i)] = $"not read: {main.Program.Name} went away before it";
            var ok = _calls.Where(c => !_failed.ContainsKey(c)).ToHashSet(StringComparer.Ordinal);
            foreach (var f in _failed.Values) lines.Add("Not read: " + f);
            WriteIndex(complete: true);
            int windows; lock (_threads) windows = _windows;
            var by = $"{windows} window{(windows == 1 ? "" : "s")}";
            var missing = Missing;
            if (ok.Count > 0)
                lines.Add($"Joint and member results for {cases.Count} load cases read with the numeric results calls by {by} in {_watch.Elapsed.TotalMinutes:0.0} min ({string.Join(", ", ok)}), kept in \"{Path.GetFileName(folder)}\" beside the run copy" +
                          (missing.Count == 0 ? ", every load case whole." : $"; {missing.Count} not read: {string.Join("; ", missing.Take(6))}{(missing.Count > 6 ? "; ..." : "")}."));
            foreach (var (call, why) in _stopped) lines.Add(_inARow.GetValueOrDefault(call) >= MostFailuresInARow ? $"{call} was stopped after {MostFailuresInARow} load cases failed in a row: {why}" : $"{call} was not asked again: {why}");
            return ok;
        }

        private void WriteIndex(bool complete)
        {
            int windows; lock (_threads) windows = _windows;
            var missing = new JsonObject();
            foreach (var g in _missing.GroupBy(m => m.Key.Call))
                missing[g.Key] = new JsonArray(g.OrderBy(m => m.Key.Case).Select(m => (JsonNode)cases[m.Key.Case]).ToArray());
            var index = new JsonObject
            {
                ["stamp"] = stamp,
                ["cases"] = new JsonArray(cases.Select(c => (JsonNode)c).ToArray()),
                ["calls"] = new JsonArray(_calls.Where(c => !_failed.ContainsKey(c)).Select(c => (JsonNode)c).ToArray()),
                ["complete"] = complete,
                ["missing"] = missing,
                ["seconds"] = Math.Round(_watch.Elapsed.TotalSeconds),
                ["by"] = $"{windows} window{(windows == 1 ? "" : "s")}",
            };
            var file = Path.Combine(folder, "index.json");
            File.WriteAllText(file + ".part", index.ToJsonString());
            // An index on the way only says how far the read is: one that cannot be replaced now is written again at the end,
            // and the results stay read by numbers (the first run on m5, 2026-12-23, gave them all up for one refused write).
            try { MoveIn(file + ".part", file); }
            catch (Exception ex) when (!complete && File.Exists(file) && (ex is IOException or UnauthorizedAccessException)) { TraceLine($"index.json could not be replaced now ({ex.Message}); it is written again at the end"); }
        }

        /// <summary>Reads jobs from the list on one window; false when the window went away (what it held is back on the list).</summary>
        private bool Take(ICsiLink link, bool once)
        {
            while (_work.TryDequeue(out var job))
            {
                if (_diskFull is { } full) foreach (var i in job.Cases) _missing[(job.Call, i)] = "not read: " + full;
                else if (_stopped.TryGetValue(job.Call, out var why)) foreach (var i in job.Cases) _missing[(job.Call, i)] = "not tried: " + why;
                else if (!Do(link, job)) return false;
                if (once) break;
            }
            return true;
        }

        /// <summary>
        /// One job on one window. A job of several load cases that fails goes back on the list a load case at a time; a
        /// load case that fails goes back once more, for another window or later, and is then named as not read; the
        /// window going away puts the job back as it was. False only when the window went away (it takes no more).
        /// </summary>
        private bool Do(ICsiLink link, Job job)
        {
            if (Read(link, job.Call, job.Cases, out var why, out var gone)) return true;
            if (gone) { _work.Enqueue(job); return false; }
            if (job.Cases.Length > 1) { foreach (var i in job.Cases) _work.Enqueue(new Job(job.Call, [i], 0)); return true; }
            if (job.Tried + 1 < Tries) { _work.Enqueue(job with { Tried = job.Tried + 1 }); return true; }
            _missing[(job.Call, job.Cases[0])] = why!;
            if (_inARow.AddOrUpdate(job.Call, 1, (_, k) => k + 1) >= MostFailuresInARow) _stopped.TryAdd(job.Call, why!);
            return true;
        }

        /// <summary>How long the read waits in all for a program that is still working on a call it was given up on (a test gives its own).</summary>
        internal static TimeSpan Patience { get; set; } = TimeSpan.FromMinutes(15);
        internal static TimeSpan AskAgain { get; set; } = TimeSpan.FromSeconds(5);
        private TimeSpan _waited;

        /// <summary>
        /// A call the program did not come back from in time is often only slow: after the designs of the large building ETABS 23.2
        /// needed more than three minutes for one call it had answered in two seconds, and every later one was refused for it, 432 reads
        /// of them (large-11, 2027-01-01). So the read waits here until the program answers again, and leaves that one call alone after.
        /// </summary>
        private void WaitForAnswer(ICsiLink link, string call, string why)
        {
            _stopped.TryAdd(call, why);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var answers = false;
            while (!answers && _waited + watch.Elapsed < Patience)
            {
                try { link.Raw("ask whether it answers", m => (object?)m.GetModelIsLocked()); answers = true; }
                catch (EtabsException ex) when (ex.NoAnswer) { Thread.Sleep(AskAgain); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { answers = true; }
            }
            _waited += watch.Elapsed;
            TraceLine($"{link.Program.Name} {(answers ? "answers again" : "still does not answer")} after {watch.Elapsed.TotalSeconds:0} s more; {call} for every element is not asked again");
        }

        /// <summary>Reads load cases of one call on one window, split by load case and kept. False with why when it did not.</summary>
        private bool Read(ICsiLink link, string call, int[] at, out string? why, out bool gone)
        {
            why = null; gone = false;
            var names = at.Select(i => cases[i]).ToList();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                // The disk is looked at before each read: a full disk would leave half-written files and stop Windows
                // itself, so the read stops while there is still room and says what was not kept.
                if (FreeBytes(folder) is long free && free < DiskReserve)
                {
                    _diskFull ??= $"the disk is full ({Gb(free)} left on {Drive(folder)}); free space and run again to read it";
                    foreach (var i in at) _missing[(call, i)] = "not read: " + _diskFull;
                    TraceLine($"{call} for {string.Join(", ", names)}: not read, {_diskFull}");
                    return true;
                }
                var read = Call(link, call, names.Where(n => !Combinations.Contains(n)).ToList(), names.Where(Combinations.Contains).ToList(), "All", 2);
                // the size of ETABS's own table, as the load cases worked out beside it have
                if (Solved?.Times(call) is { } times && times != 1)
                    foreach (var (name, v) in read.Numbers)
                        if (name is not "StepNum" && !name.Contains("Angle", StringComparison.Ordinal)) for (var k = 0; k < v.Length; k++) v[k] /= times;
                var parts = at.Length == 1 && read.Texts.All(t => t.Name != "LoadCase") ? new Dictionary<string, Read> { [names[0]] = read } : Split(read, names);
                foreach (var i in at) { Keep(folder, call, i, parts[cases[i]]); _missing.TryRemove((call, i), out _); }
                _inARow[call] = 0;
                var n = Interlocked.Add(ref _done, at.Length);
                say($"{call} for {(names.Count == 1 ? names[0] : $"{names.Count} load cases")} ({n} of {_total}, {_watch.Elapsed.TotalMinutes:0.0} min)");
                TraceLine($"{call} for {string.Join(", ", names)}: {watch.ElapsedMilliseconds} ms, {read.Rows} rows");
                return true;
            }
            catch (Exception ex) when (ex is EtabsException or IOException or UnauthorizedAccessException or InvalidOperationException or TargetInvocationException or OutOfMemoryException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or System.Runtime.InteropServices.COMException)
            {
                if (ex is OutOfMemoryException) CsiProMax.Assistant.OutOfMemory.Free();
                why = (ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message;
                gone = ex is InvalidOperationException;
                TraceLine($"{call} for {string.Join(", ", names)}: failed after {watch.ElapsedMilliseconds} ms: {why}");
                if (ex is EtabsException { NoAnswer: true }) WaitForAnswer(link, call, why);
                return false;
            }
        }

        private void TraceLine(string line)
        {
            if (trace is not { Length: > 0 } file) return;
            try { lock (_traceLock) File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss.fff} numbers {line}{Environment.NewLine}"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* only a trace */ }
        }
    }

    /// <summary>
    /// The combinations that add two or more nonlinear load cases step by step, added up from the steps the program's files hold instead of asked of the program
    /// (Ahmed 2027-01-01: nothing of SAP2000's results is left to SAP2000). The first is read from the program and set against ours, every row and value; only when they
    /// are the same are the others made here. One with a load case that is not proven, or whose steps are not here, is left to the program. How many were made, and what to say.
    /// </summary>
    internal static (int Made, string? Said) Sums(string call, IReadOnlyList<int> combinations, Func<int, string> name, IReadOnlyDictionary<string, Combos.Def> defs, SolvedResults solved, string program,
        Func<string, bool> proven, Func<int, Read?> own, Action<int, Read> keep)
    {
        string? on = null; var made = 0;
        foreach (var i in combinations)
        {
            Read ours;
            try
            {
                ours = Combos.Build(call, name(i), defs,
                    c => solved.Has(call, c) && proven(c) ? solved.Rows(call, c) : throw new KeyNotFoundException("not worked out here"),
                    c => solved.StepsShown(call, c) is > 1 and var n ? new(n, s => solved.Step(call, c, s + 1)) : null);
            }
            catch (Exception ex) when (ex is Combos.NotBuilt or IOException or InvalidOperationException) { continue; }
            if (ours.Rows == 0) continue;
            if (on is null)
            {
                if (own(i) is not { } theirs) return (0, null);
                var apart = Combos.Compare(ours, theirs);
                var off = ours.Rows != theirs.Rows || apart.Count == 0 || apart.Any(f => f.Rows != ours.Rows) ? $"{theirs.Rows} rows of {program}'s against {ours.Rows}"
                    : apart.FirstOrDefault(f => !Combos.Same(f.Diff, f.Scale)) is { Field: { } field } worst ? $"{field} by {worst.Diff.ToString("G4", CultureInfo.InvariantCulture)} of {worst.Scale.ToString("G4", CultureInfo.InvariantCulture)}" : null;
                if (off is not null) return (0, $"{call} of the combinations that add nonlinear load cases step by step is read from {program}: what was added up for {name(i)} is not the same ({off}).");
                on = name(i);
                continue;
            }
            keep(i, ours);
            made++;
        }
        return (made, on is null ? null : $"{call} of the combinations that add nonlinear load cases step by step is added up here and is {program}'s own, checked on {on}.");
    }

    /// <summary>What is left on a disk before the read stops writing to it: 1 GB, room for Windows and the program.</summary>
    internal static long DiskReserve { get; set; } = 1L << 30;

    /// <summary>The bytes free on the disk a folder is on; null when it cannot be told (a network share may not say).</summary>
    internal static Func<string, long?> FreeBytes { get; set; } = path =>
    {
        try { return Path.GetPathRoot(Path.GetFullPath(path)) is { Length: > 0 } root ? new DriveInfo(root).AvailableFreeSpace : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { return null; }
    };

    /// <summary>The disk a folder is on, as Windows names it ("C:").</summary>
    internal static string Drive(string path)
    {
        try { return Path.GetPathRoot(Path.GetFullPath(path))?.TrimEnd('\\', '/') is { Length: > 0 } r ? r : "its disk"; }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or System.Security.SecurityException) { return "its disk"; }
    }

    /// <summary>Bytes as gigabytes, one decimal, invariant ("25.3 GB").</summary>
    internal static string Gb(long bytes) => (bytes / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB";

    /// <summary>The file a reading run writes first: which analysis and load cases the folder's files are of.</summary>
    internal const string ReadingFile = "reading.json";

    /// <summary>
    /// Whether the folder's files are of this same analysis and these load cases, so a run keeps them: its reading file
    /// says so, and that it was written with the program's units set again (<see cref="EditableTables.SetUnitsAgain"/>).
    /// </summary>
    internal static bool KeepsFor(string folder, string stamp, IReadOnlyList<string> cases)
    {
        try
        {
            if (!Directory.Exists(folder)) return false;
            var reading = Path.Combine(folder, ReadingFile);
            if (File.Exists(reading))
            {
                var j = JsonNode.Parse(File.ReadAllText(reading))!;
                // one written before 2027-01-01 may hold numbers a thousand times too small or too large: read again (EditableTables.SetUnitsAgain)
                return j["units"] is not null && j["stamp"]?.GetValue<string>() == stamp && (j["cases"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).SequenceEqual(cases);
            }
            return false; // 0.4.91 and 0.4.92 wrote no reading file, and their numbers may be wrong the same way
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException) { return false; }
    }

    private static (string Folder, DateTime At, bool Wrong)? _thousandth;

    /// <summary>
    /// Whether the folder holds numbers a thousand times too small or too large, read by an older version
    /// (<see cref="EditableTables.SetUnitsAgain"/>). The frames' own stations tell: the furthest is the longest frame's
    /// length, and here a thousandth or a thousand times it. Nothing is said of a folder this version read, or one without frame forces.
    /// </summary>
    internal static bool Thousandth(string folder, double longest)
    {
        try
        {
            var reading = Path.Combine(folder, ReadingFile);
            if (!File.Exists(reading)) reading = Path.Combine(folder, "index.json"); // 0.4.91 and 0.4.92
            if (longest <= 0 || !File.Exists(reading)) return false;
            var at = File.GetLastWriteTimeUtc(reading);
            if (_thousandth is { } had && had.Folder == folder && had.At == at) return had.Wrong;
            if (JsonNode.Parse(File.ReadAllText(reading))?["units"] is not null) return false;
            if (Index(folder) is not { } index || Enumerable.Range(0, index.Cases.Count).Where(i => InFolder(folder, "FrameForce", i)).Cast<int?>().FirstOrDefault() is not { } first) return false;
            var stations = Load(folder, "FrameForce", first).Numbers.FirstOrDefault(n => n.Name == "ObjSta").Values;
            var wrong = stations is { Length: > 0 } && stations.Max() / longest is > 0.0005 and < 0.0011 or > 500 and < 1100;
            _thousandth = (folder, at, wrong);
            return wrong;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or InvalidDataException) { return false; }
    }

    /// <summary>How long a results file another reader has open is waited for before it counts as refused.</summary>
    internal static TimeSpan HeldTime { get; set; } = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Puts a file written aside in its place. The Engine reads the folder while the run writes it, and Windows does not
    /// let a file be replaced while it is open ("Access to the path is denied", the timed run of 2026-12-23), so it is
    /// tried again until the reader is done with it.
    /// </summary>
    internal static void MoveIn(string part, string file) => WhenFree(() => File.Move(part, file, overwrite: true));

    private static void WhenFree(Action act)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try { act(); return; }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && watch.Elapsed < HeldTime) { Thread.Sleep(50); }
        }
    }

    /// <summary>Opens a results file so that the run can still write or replace it meanwhile.</summary>
    private static FileStream OpenShared(string file) => new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    internal static string ReadShared(string file)
    {
        using var r = new StreamReader(OpenShared(file));
        return r.ReadToEnd();
    }

    // ---- The files. A load case's file holds its numbers; the names of its rows (objects, elements, joints, step
    // types) are the same for most load cases and are kept once for each call in a keys file the case files name
    // (Ahmed's model, 2026-11-29: the names were written again for each of the 109 load cases, about 23 MB a case of shells).
    // Files 0.4.92 to 0.4.95 wrote (names in each file, numbers as 4 bytes) are read as they are. ----

    /// <summary>What a load case file written with a keys file starts with (an older file starts with its row count).</summary>
    private const int Version2 = -2;

    private static string CaseFile(string folder, string call, int caseIndex) => Path.Combine(folder, call, caseIndex.ToString(CultureInfo.InvariantCulture) + ".bin");

    private static string KeysFile(string folder, string call, string id) => Path.Combine(folder, call, "keys-" + id + ".bin");

    /// <summary>
    /// Whether one call's results for one load case can be given: they are in the folder whole, or they are worked out
    /// from the program's own displacements when they are shown (<see cref="SolvedResults"/>).
    /// </summary>
    internal static bool Have(string folder, string call, int caseIndex) => InFolder(folder, call, caseIndex) || Worked(folder, call, caseIndex) is not null;

    /// <summary>What works out a call's rows for a load case, with the case's name; null when they are not worked out.</summary>
    private static (SolvedResults From, string Case)? Worked(string folder, string call, int caseIndex) =>
        SolvedResults.Of(folder) is { } solved && Index(folder) is { } index && caseIndex >= 0 && caseIndex < index.Cases.Count && solved.Shows(call) && solved.Has(call, index.Cases[caseIndex]) ? (solved, index.Cases[caseIndex]) : null;

    /// <summary>Whether one call's results for one load case are in the folder whole (a file is written aside and then moved in).</summary>
    internal static bool InFolder(string folder, string call, int caseIndex)
    {
        var f = CaseFile(folder, call, caseIndex);
        try
        {
            if (!File.Exists(f) || new FileInfo(f).Length < 9) return false;
            using var r = new BinaryReader(OpenShared(f));
            var first = r.ReadInt32();
            if (first >= 0) return true;
            if (first != Version2) return false;
            r.ReadInt32(); r.ReadByte();
            var id = r.ReadString();
            return id.Length == 0 || File.Exists(KeysFile(folder, call, id));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException) { return false; }
    }

    /// <summary>
    /// Whether a load case file is whole and written the way this version writes it (numbers in the bytes it keeps them
    /// in), so a run keeps it. A file 0.4.92 to 0.4.95 wrote has its numbers in 4 bytes and is read again (Ahmed
    /// 2026-12-02 chose the program's own 8-byte numbers everywhere); the Engine still shows it until then.
    /// </summary>
    internal static bool Current(string folder, string call, int caseIndex)
    {
        if (!InFolder(folder, call, caseIndex)) return false;
        try
        {
            using var r = new BinaryReader(OpenShared(CaseFile(folder, call, caseIndex)));
            if (r.ReadInt32() != Version2) return false;
            r.ReadInt32();
            return r.ReadByte() == Width(call);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException) { return false; }
    }

    private static int Width(string call) => IsShell(call) && ShellBytes == 4 ? 4 : 8;

    /// <summary>One call's results for one load case, to the folder: names once in a keys file, numbers in the case file.</summary>
    internal static void Keep(string folder, string call, int caseIndex, Read read)
    {
        var dir = Path.Combine(folder, call);
        Directory.CreateDirectory(dir);
        // The load case's own name is not kept: the file is the load case's.
        var keys = read.Texts.Where(t => t.Name != "LoadCase").ToList();
        var id = "";
        if (keys.Count > 0)
        {
            id = KeysId(keys, read.Rows);
            var kf = KeysFile(folder, call, id);
            if (!File.Exists(kf))
            {
                var aside = kf + "." + Environment.CurrentManagedThreadId.ToString(CultureInfo.InvariantCulture) + ".part";
                using (var w = new BinaryWriter(File.Create(aside), Encoding.UTF8))
                {
                    w.Write(read.Rows);
                    w.Write(keys.Count);
                    foreach (var (name, values) in keys)
                    {
                        w.Write(name);
                        for (var i = 0; i < read.Rows; i++) w.Write(i < values.Length ? values[i] ?? "" : "");
                    }
                }
                try { File.Move(aside, kf, overwrite: false); }
                catch (IOException) when (File.Exists(kf)) { File.Delete(aside); } // another window wrote the same names first
            }
        }
        var file = CaseFile(folder, call, caseIndex);
        var part = file + ".part";
        var width = Width(call);
        using (var w = new BinaryWriter(File.Create(part), Encoding.UTF8))
        {
            w.Write(Version2);
            w.Write(read.Rows);
            w.Write((byte)width);
            w.Write(id);
            w.Write(read.Numbers.Count);
            foreach (var (name, values) in read.Numbers)
            {
                w.Write(name);
                for (var i = 0; i < read.Rows; i++)
                {
                    var v = i < values.Length ? values[i] : 0;
                    if (width == 4) w.Write((float)v); else w.Write(v);
                }
            }
        }
        MoveIn(part, file);
    }

    /// <summary>The same names in the same order give the same keys file.</summary>
    private static string KeysId(List<(string Name, string[] Values)> keys, int rows)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[256];
        void Add(string s)
        {
            var n = Encoding.UTF8.GetMaxByteCount(s.Length) + 1;
            if (buffer.Length < n) buffer = new byte[n * 2];
            var k = Encoding.UTF8.GetBytes(s, 0, s.Length, buffer, 0);
            buffer[k] = 0;
            hash.AppendData(buffer, 0, k + 1);
        }
        Add(rows.ToString(CultureInfo.InvariantCulture));
        foreach (var (name, values) in keys)
        {
            Add(name);
            for (var i = 0; i < rows; i++) Add(i < values.Length ? values[i] ?? "" : "");
        }
        return Convert.ToHexString(hash.GetHashAndReset())[..16].ToLowerInvariant();
    }

    /// <summary>One call's results for one load case, from the folder, or worked out when they are not in it.</summary>
    internal static Read Load(string folder, string call, int caseIndex)
    {
        if (!InFolder(folder, call, caseIndex) && Worked(folder, call, caseIndex) is { } worked) return worked.From.Rows(call, worked.Case);
        using var r = new BinaryReader(OpenShared(CaseFile(folder, call, caseIndex)), Encoding.UTF8);
        var first = r.ReadInt32();
        if (first >= 0) return LoadOld(r, first);
        if (first != Version2) throw new IOException($"{call} {caseIndex}.bin is not a results file this version reads.");
        var read = new Read { Rows = r.ReadInt32() };
        var width = r.ReadByte();
        read.Width = width;
        var id = r.ReadString();
        if (id.Length > 0)
        {
            using var k = new BinaryReader(OpenShared(KeysFile(folder, call, id)), Encoding.UTF8);
            var rows = k.ReadInt32();
            var count = k.ReadInt32();
            for (var j = 0; j < count; j++)
            {
                var name = k.ReadString();
                var v = new string[rows];
                for (var i = 0; i < rows; i++) v[i] = k.ReadString();
                read.Texts.Add((name, v));
            }
        }
        var numbers = r.ReadInt32();
        for (var j = 0; j < numbers; j++)
        {
            var name = r.ReadString();
            var v = new double[read.Rows];
            for (var i = 0; i < read.Rows; i++) v[i] = width == 4 ? r.ReadSingle() : r.ReadDouble();
            read.Numbers.Add((name, v));
        }
        return read;
    }

    /// <summary>A file 0.4.92 to 0.4.95 wrote: its names, then its numbers as 4-byte floats.</summary>
    private static Read LoadOld(BinaryReader r, int rows)
    {
        var read = new Read { Rows = rows, Width = 4 };
        var texts = r.ReadInt32();
        for (var k = 0; k < texts; k++)
        {
            var name = r.ReadString();
            var v = new string[read.Rows];
            for (var i = 0; i < read.Rows; i++) v[i] = r.ReadString();
            read.Texts.Add((name, v));
        }
        var numbers = r.ReadInt32();
        for (var k = 0; k < numbers; k++)
        {
            var name = r.ReadString();
            var v = new double[read.Rows];
            for (var i = 0; i < read.Rows; i++) v[i] = r.ReadSingle();
            read.Numbers.Add((name, v));
        }
        return read;
    }

    /// <summary>What the folder holds: its stamp, load cases and calls; null when there is no folder being read or read.</summary>
    internal static (string Stamp, List<string> Cases, HashSet<string> Calls)? Index(string folder)
    {
        try
        {
            var f = Path.Combine(folder, "index.json");
            if (!File.Exists(f)) return null;
            var j = JsonNode.Parse(ReadShared(f))!;
            return (j["stamp"]!.GetValue<string>(), (j["cases"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList(),
                (j["calls"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToHashSet(StringComparer.Ordinal));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or NullReferenceException) { return null; }
    }

    /// <summary>Whether the run that reads the folder has finished it (a folder written before 0.4.96 is finished when it has an index).</summary>
    internal static bool Complete(string folder)
    {
        try { return JsonNode.Parse(ReadShared(Path.Combine(folder, "index.json")))?["complete"] is not JsonValue v || v.GetValue<bool>(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or FormatException) { return false; }
    }

    /// <summary>
    /// The columns of a load case of very many rows as the numbers themselves, which follow the answer's text (Ahmed 2027-01-01: what comes after the
    /// program's analysis must not be felt). One load case of the large building's floors and walls is 467,854 rows: its numbers are ready in 0.15 s,
    /// but writing them as 129 MB of text took 2 s and reading that back in the page 1.5 s more. The page makes a row only where one is shown.
    /// </summary>
    internal sealed class Columns
    {
        /// <summary>Fewer rows are sent as text, which takes no time then.</summary>
        internal static int Least { get; set; } = 50_000;
        private readonly List<(long At, Array Values)> _parts = [];
        private long _length;

        /// <summary>Where the values come in the answer, each column at a place a number may begin; they are copied once, when it is made.</summary>
        private long Put(Array values) { var at = _length; _parts.Add((at, values)); _length = (at + Buffer.ByteLength(values) + 7) / 8 * 8; return at; }

        /// <summary>A table: each field is a list of names with each row's place in it, one name for every row, or numbers with the form they are written in.</summary>
        internal JsonObject Of(string name, Read read, string loadCase, List<(string Name, string[] Values)> keys, List<(string Name, double[] Values)> nums, int obj, int elm, List<string> fields)
        {
            static string Clean(string s) => s.AsSpan().IndexOfAny('\t', '\n', '\r') < 0 ? s : s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
            var coded = new (List<string> Names, int[] At)[keys.Count];
            Parallel.For(0, keys.Count, k =>
            {
                List<string> names = []; var place = new Dictionary<string, int>(StringComparer.Ordinal); var at = new int[read.Rows];
                string? last = null; var of = 0;
                for (var i = 0; i < at.Length; i++)
                {
                    var v = keys[k].Values[i];
                    // A joint of the analysis mesh has no object of its own: it is named by its element joint.
                    if (k == obj && v.Length == 0 && elm >= 0) v = keys[elm].Values[i];
                    if (!ReferenceEquals(v, last)) { last = v; if (!place.TryGetValue(v, out of)) { place[v] = of = names.Count; names.Add(Clean(v)); } }
                    at[i] = of;
                }
                coded[k] = (names, at);
            });
            var columns = new JsonArray(coded.Select(c => (JsonNode)new JsonObject { ["names"] = new JsonArray(c.Names.Select(n => (JsonNode)n).ToArray()), ["at"] = Put(c.At) }).ToArray()) { new JsonObject { ["one"] = Clean(loadCase) } };
            foreach (var n in nums) columns.Add(new JsonObject { ["digits"] = n.Name == "StepNum" ? 0 : read.Width == 4 ? 7 : 10, ["at"] = Put(n.Values.Length == read.Rows ? n.Values : n.Values[..read.Rows]) });
            return new JsonObject { ["name"] = name, ["fields"] = new JsonArray(fields.Select(f => (JsonNode)f).ToArray()), ["count"] = read.Rows, ["columns"] = columns };
        }

        /// <summary>The whole answer: how long its text is, in eight bytes, the text filled up to eight, and the columns.</summary>
        internal byte[]? With(JsonObject answer)
        {
            if (_length == 0) return null;
            var text = Encoding.UTF8.GetBytes(answer.ToJsonString());
            var start = 8 + (text.Length + 7) / 8 * 8;
            var all = GC.AllocateUninitializedArray<byte>(checked((int)(start + _length)));
            BitConverter.TryWriteBytes(all, (long)text.Length);
            all.AsSpan(8, start - 8).Fill((byte)' ');
            text.CopyTo(all, 8);
            Parallel.ForEach(_parts, p =>
            {
                var (to, length) = ((int)(start + p.At), Buffer.ByteLength(p.Values));
                Buffer.BlockCopy(p.Values, 0, all, to, length);
                all.AsSpan(to + length, (8 - length % 8) % 8).Clear();
            });
            return all;
        }
    }

    /// <summary>
    /// A load case's rows as text for the Engine's page: a line a row, tabs between the fields. The shells of a large
    /// model are 467,854 rows of 23 fields a load case; as a list of lists they took 10 s to write and read back
    /// (Ahmed 2026-12-23: "in no time"), as text about one.
    /// </summary>
    private static string[] Written(Read read, string loadCase, List<(string Name, string[] Values)> keys, List<(string Name, double[] Values)> nums, int[] place, int fields, int obj, int elm)
    {
        const int Block = 20000;
        // which key or number each field is: keys first, then the load case, then the numbers, as Tables lays them out
        var from = Enumerable.Repeat(-1, fields).ToArray();
        for (var k = 0; k < place.Length; k++) from[place[k]] = k;
        var forms = nums.Select(n => n.Name == "StepNum" ? "G" : read.Width == 4 ? "G7" : "G10").ToArray();
        static string Clean(string s) => s.AsSpan().IndexOfAny('\t', '\n', '\r') < 0 ? s : s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
        var name = Clean(loadCase);
        var blocks = new string[(read.Rows + Block - 1) / Block];
        Parallel.For(0, blocks.Length, b =>
        {
            var o = new StringBuilder(Block * fields * 9);
            Span<char> number = stackalloc char[40];
            for (var i = b * Block; i < Math.Min(read.Rows, (b + 1) * Block); i++)
            {
                if (o.Length > 0) o.Append('\n');
                for (var f = 0; f < fields; f++)
                {
                    if (f > 0) o.Append('\t');
                    var k = from[f];
                    if (k < 0) continue;
                    if (k < keys.Count)
                    {
                        var v = keys[k].Values[i];
                        // A joint of the analysis mesh has no object of its own: it is named by its element joint.
                        if (k == obj && v.Length == 0 && elm >= 0) v = keys[elm].Values[i];
                        o.Append(Clean(v));
                    }
                    else if (k == keys.Count) o.Append(name);
                    else if (nums[k - keys.Count - 1].Values[i] is var x && x.TryFormat(number, out var n, forms[k - keys.Count - 1], CultureInfo.InvariantCulture)) o.Append(number[..n]);
                    else o.Append(x.ToString(CultureInfo.InvariantCulture));
                }
            }
            blocks[b] = o.ToString();
        });
        return blocks;
    }

    /// <summary>
    /// The tables asked for, for the load cases and combinations asked, from the folder, in the shape the Viewer reads
    /// (fields and rows, the program's field names). One table per call: the beam, column and brace forces come as one
    /// table of frame forces. A combination is built from the load cases in the folder (<see cref="Combos"/>) when its
    /// definition is given. A load case not in the folder yet (or not read) is said in the notes and left out of
    /// <paramref name="served"/>; <paramref name="reading"/> is false once the run that reads the folder has ended. Null when the folder is not of this analysis or does not have every table asked.
    /// </summary>
    internal static JsonObject? Tables(string folder, string stamp, IReadOnlyList<string> names, IReadOnlyList<string> cases, List<string> notes, List<string>? served = null, IReadOnlyDictionary<string, Combos.Def>? combos = null, bool text = false, bool reading = true, Columns? columns = null)
    {
        if (Index(folder) is not { } index || index.Stamp != stamp) return null;
        // SAP2000's joint velocities, accelerations and absolute displacements, made from its files one table at a time (EarlyMotions.One)
        if (combos is not null && names.Count > 0 && names.All(n => EarlyMotions.Serves(folder, n)) && SolvedResults.Of(folder) is { } moving)
        {
            var five = new JsonObject();
            foreach (var n in names)
            {
                if (EarlyMotions.One(moving, n, index.Cases, cases, combos) is not { } data) return null;
                five[n] = MadeTables.Json(n, data, "made from the run's result files");
            }
            served?.AddRange(cases);
            return five;
        }
        // Joint Drifts and Joint Design Reactions of a large model, made from the joint results (JointTables)
        // and its frame stresses and the forces its frames are designed for, made from the frame forces (FrameStresses, DesignForces)
        if (names.Where(n => JointTables.Serves(folder, stamp, n) || FrameStresses.Serves(folder, stamp, n) || DesignForces.Serves(folder, stamp, n)).ToList() is { Count: > 0 } joint)
        {
            var given0 = new List<string>();
            var others = names.Except(joint).ToList();
            var all = others.Count > 0 ? Tables(folder, stamp, others, cases, notes, given0, combos, text, reading) : [];
            if (all is null) return null;
            IEnumerable<string> both = others.Count > 0 ? given0 : cases;
            foreach (var n in joint)
            {
                var mine = new List<string>();
                all[n] = DesignForces.Is(n) ? DesignForces.Table(folder, stamp, index.Cases, n, cases, notes, mine, text, combos) : FrameStresses.Is(n) ? FrameStresses.Table(folder, stamp, index.Cases, n, cases, notes, mine, text, combos) : JointTables.Table(folder, stamp, index.Cases, n, cases, notes, mine, text, combos);
                both = both.Intersect(mine).ToList();
            }
            served?.AddRange(both);
            return all;
        }
        var byCall = names.GroupBy(n => CallFor(n) ?? "").ToList();
        if (byCall.Any(g => g.Key.Length == 0 || !index.Calls.Contains(g.Key))) return null;
        // Nothing is "still being read" once no run is reading, whether or not that run could finish the folder.
        var complete = !reading || Complete(folder);
        var checks = ComboChecks(folder);
        var tables = new JsonObject();
        var given = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var g in byCall)
        {
            var name = g.Count() == 1 ? g.First() : g.Key == "FrameForce" ? "Element Forces - Frames" : g.First();
            List<string>? fields = null;
            var rows = new JsonArray();
            var written = new List<string>();
            // SAP2000's plane areas are rows of its table of the shells' joint forces too, and its API gives the two apart (Ahmed 2027-01-01)
            var flat = new List<string>();
            Read Whole(Read read, string loadCase, int only = 0) => SolvedResults.WithPlanes(g.Key == "AreaJointForceShell" ? SolvedResults.Of(folder) : null, g.Key, loadCase, read, only, flat);
            foreach (var c in cases)
            {
                Read read;
                var at = index.Cases.IndexOf(c);
                // one mode of a modal case, by the name the Viewer gives it
                var (modal, mode) = at < 0 ? OneMode(c, index.Cases, folder) : ("", 0);
                if (mode > 0)
                {
                    at = index.Cases.IndexOf(modal);
                    if (IsStep(c, modal))
                    {
                        // one step of a wind of several directions: from the program's own files only, as the run reads the largest and smallest
                        read = OfMode(folder, g.Key, at, c, modal, mode) is { } step1 ? Whole(step1, modal, mode) : new Read();
                        if (read.Rows == 0) { notes.Add($"{name} for {c} is not in the results the run read: only its largest and smallest values are."); continue; }
                        if (Worked(folder, g.Key, at)?.From.UnprovenStep(g.Key, modal) is { } step) notes.Add($"{name} for {c}: {step}.");
                    }
                    else if (InFolder(folder, g.Key, at)) read = Only(Load(folder, g.Key, at), mode);
                    else if (Worked(folder, g.Key, at) is { } by && mode <= by.From.ModesOfCase(modal))
                    {
                        read = by.From.Mode(g.Key, modal, mode);
                        if (by.From.Unproven(g.Key, modal, oneMode: true) is { } still) notes.Add($"{name} for {c}: {still}.");
                    }
                    else read = new Read();
                    if (!IsStep(c, modal) && read.Rows > 0) read = Whole(read, modal, mode);
                    if (read.Rows == 0) { notes.Add($"{name} for {c} is not in the results the run read."); continue; }
                }
                else if (at >= 0)
                {
                    if (!Have(folder, g.Key, at))
                    {
                        notes.Add(complete ? $"{name} for {c} could not be read from the program in the run (the run report says why)." : $"{name} for {c} is still being read; shown when it is in.");
                        continue;
                    }
                    read = Whole(Load(folder, g.Key, at), c);
                    if (!InFolder(folder, g.Key, at) && Worked(folder, g.Key, at) is { } worked && worked.From.Unproven(g.Key, c) is { } unproven) notes.Add($"{name} for {c}: {unproven}.");
                }
                else if (combos is not null && combos.TryGetValue(c, out var def))
                {
                    // one of its load cases is not in yet: said as of a load case, and asked for again once it is (C4, 2027-01-01: it read as if the combination could not be made)
                    if (!complete && Combos.Cases(c, combos).FirstOrDefault(lc => index.Cases.IndexOf(lc) is var i && i >= 0 && !Have(folder, g.Key, i)) is { } late)
                    { notes.Add($"{name} for {c} waits for its load case {late}, which is still being read; shown when it is in."); continue; }
                    string? waits = null;
                    try
                    {
                        read = Combos.Build(g.Key, c, combos, lc =>
                        {
                            var i = index.Cases.IndexOf(lc);
                            if (i < 0 || !Have(folder, g.Key, i)) throw new KeyNotFoundException(complete ? "not read in the run" : "still being read");
                            if (!InFolder(folder, g.Key, i) && Worked(folder, g.Key, i) is { } from) waits ??= from.From.Unproven(g.Key, lc);
                            return Whole(Load(folder, g.Key, i), lc);
                        }, lc => index.Cases.IndexOf(lc) is >= 0 and var i && Worked(folder, g.Key, i) is { } by && by.From.StepsShown(g.Key, lc) is > 1 and var n
                            ? new(n, s => Whole(by.From.Step(g.Key, lc, s + 1), lc, s + 1)) : null);
                    }
                    catch (Combos.NotBuilt ex) { notes.Add($"{name} for {c} is not built: {ex.Message}."); continue; }
                    if (!checks.TryGetValue(def.Type, out var said)) notes.Add($"{name} for {c}: {ComboNotProven}");
                    else if (said.Length > 0) notes.Add($"{name} for {c}: {said}");
                    if (waits is not null) notes.Add($"{name} for {c}: {waits}.");
                }
                else { notes.Add($"{c} is neither a load case nor a combination of this model's results."); continue; }
                var keys = read.Texts.Where(t => t.Name != "LoadCase").ToList();
                // The step number is kept where there are steps: a modal case's modes, a spectrum's or envelope's max and min.
                var steps = keys.Any(k => k.Name == "StepType");
                var nums = read.Numbers.Where(n => steps || n.Name != "StepNum").ToList();
                var mine = new List<string>([.. keys.Select(k => Names.GetValueOrDefault(k.Name, k.Name)), "OutputCase", .. nums.Select(n => Names.GetValueOrDefault(n.Name, n.Name))]);
                // The fields of the first load case or combination given; a later one's are put in their places by name.
                fields ??= mine;
                foreach (var f in mine) if (!fields.Contains(f)) fields.Add(f);
                var place = mine.Select(f => fields.IndexOf(f)).ToArray();
                var obj = keys.FindIndex(k => k.Name == "Obj");
                var elm = keys.FindIndex(k => k.Name == "Elm");
                var of = mode > 0 ? modal : c;
                if (columns is not null && cases.Count == 1 && g.Count() == 1 && read.Rows >= Columns.Least)
                {
                    tables[name] = columns.Of(name, read, of, keys, nums, obj, elm, fields);
                    given[c] = given.GetValueOrDefault(c) + 1;
                    foreach (var say in flat.Distinct()) notes.Add($"{name}: {say}.");
                    continue;
                }
                if (text) written.AddRange(Written(read, of, keys, nums, place, fields.Count, obj, elm));
                else for (var i = 0; i < read.Rows; i++)
                {
                    var cells = new string[fields.Count];
                    Array.Fill(cells, "");
                    var m = 0;
                    for (var k = 0; k < keys.Count; k++)
                    {
                        var v = keys[k].Values[i];
                        // A joint of the analysis mesh has no object of its own: it is named by its element joint.
                        if (k == obj && v.Length == 0 && elm >= 0) v = keys[elm].Values[i];
                        cells[place[m++]] = v;
                    }
                    cells[place[m++]] = of;
                    foreach (var n in nums) cells[place[m++]] = n.Values[i].ToString(n.Name == "StepNum" ? "G" : read.Width == 4 ? "G7" : "G10", CultureInfo.InvariantCulture);
                    rows.Add(new JsonArray(cells.Select(x => (JsonNode)x).ToArray()));
                }
                given[c] = given.GetValueOrDefault(c) + 1;
            }
            if (tables.ContainsKey(name)) continue; // given as columns
            foreach (var say in flat.Distinct()) notes.Add($"{name}: {say}.");
            // A row read before a later field was added is as long as the fields it had: the Viewer reads it by index.
            tables[name] = new JsonObject { ["name"] = name, ["fields"] = new JsonArray((fields ?? []).Select(f => (JsonNode)f).ToArray()), [text ? "text" : "rows"] = text ? string.Join("\n", written.Where(w => w.Length > 0)) : rows };
            // The joint displacements asked for under both their names: the same rows, under each.
            if (g.Key == "JointDispl")
                foreach (var other in g.Skip(1)) { var same = (JsonObject)tables[name]!.DeepClone(); same["name"] = other; tables[other] = same; }
        }
        // A load case or combination counts as given only when every table asked has it.
        served?.AddRange(cases.Where(c => given.GetValueOrDefault(c) == byCall.Count));
        return tables;
    }

    /// <summary>Whether a name <see cref="OneMode"/> took is a step of a load case ("Wind · Step 3"), not a mode.</summary>
    internal static bool IsStep(string name, string loadCase) => name.AsSpan(loadCase.Length).StartsWith(StepMark, StringComparison.Ordinal) || name.AsSpan(loadCase.Length).StartsWith(TimeMark, StringComparison.Ordinal);
    private const string StepMark = " \u00B7 Step ", TimeMark = " \u00B7 Time ";

    /// <summary>A name as "Modal · Mode 9" or "Wind · Step 3" (the Viewer's caseKey) in two; the number is 0 when it is not one of these load cases'.</summary>
    /// <remarks>A step is found by the number the program gives it (<see cref="StepsIn"/>): a pushover's first is 0, a history's is a time. Counted from 1 until
    /// 0.5.3, the step picked of a pushover or a history was not the one that came, and the view stayed empty (found with fault 29, 2027-01-02).</remarks>
    internal static (string Case, int Mode) OneMode(string name, IReadOnlyList<string> cases, string? folder = null)
    {
        if (folder is not null)
            foreach (var mark in new[] { StepMark, TimeMark })
                if (name.LastIndexOf(mark, StringComparison.Ordinal) is > 0 and var cut && cases.Contains(name[..cut]) && SolvedResults.Of(folder) is { } solved)
                    return double.TryParse(name[(cut + mark.Length)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && solved.StepAt(name[..cut], number) is > 0 and var step ? (name[..cut], step) : ("", 0);
        const string Between = " \u00B7 Mode ";
        var at = name.LastIndexOf(Between, StringComparison.Ordinal);
        if (at < 0) at = name.LastIndexOf(StepMark, StringComparison.Ordinal); // as long as the other
        return at > 0 && cases.Contains(name[..at]) && int.TryParse(name[(at + Between.Length)..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? (name[..at], n) : ("", 0);
    }

    /// <summary>One mode's or step's rows of a call (by the name <see cref="OneMode"/> took), from the folder or from the program's own files; null when neither has it.</summary>
    internal static Read? OfMode(string folder, string call, int at, string name, string modal, int mode) =>
        IsStep(name, modal) ? (SolvedResults.Of(folder) is { } solved && mode <= solved.StepsShown(call, modal) ? solved.Step(call, modal, mode) : null)
        : InFolder(folder, call, at) ? Only(Load(folder, call, at), mode) : Worked(folder, call, at) is { } by && mode <= by.From.ModesOfCase(modal) ? by.From.Mode(call, modal, mode) : null;

    private static Read Only(Read all, int mode)
    {
        var type = all.Texts.FirstOrDefault(t => t.Name == "StepType").Values;
        var step = all.Numbers.FirstOrDefault(n => n.Name == "StepNum").Values;
        var take = type is null || step is null ? [] : Enumerable.Range(0, all.Rows).Where(i => type[i] == "Mode" && step[i] == mode).ToArray();
        var one = new Read { Rows = take.Length, Width = all.Width };
        foreach (var (n, v) in all.Texts) one.Texts.Add((n, take.Select(i => v[i]).ToArray()));
        foreach (var (n, v) in all.Numbers) one.Numbers.Add((n, take.Select(i => v[i]).ToArray()));
        return one;
    }

    /// <summary>The steps each of these load cases has that can be shown one by one for all these tables: what they are called (Step or Time) and each one's number
    /// in the rows; "counted" where the page calls a step by its place and not by its time (ETABS's histories). // ETABS itself
    /// </summary>
    internal static JsonObject StepsIn(string folder, IEnumerable<string> cases, IEnumerable<string> tables)
    {
        var o = new JsonObject();
        var calls = tables.Select(t => FrameStresses.Is(t) ? "FrameForce" : CallFor(t)).ToList();
        if (SolvedResults.Of(folder) is { } solved)
            foreach (var c in cases) if (calls.Count > 0 && calls.Min(k => k is null ? 0 : solved.StepsShown(k, c)) is > 1 and var n) o[c] = solved.StepsNamed(c, n);
        return o;
    }

    /// <summary>How many modes each of these load cases has in the results folder, for the modal ones.</summary>
    internal static JsonObject ModesIn(string folder, IEnumerable<string> cases)
    {
        var o = new JsonObject();
        if (SolvedResults.Of(folder) is { } solved)
            foreach (var c in cases) if (solved.ModesOfCase(c) is var n && n > 0) o[c] = n;
        return o;
    }

    /// <summary>
    /// Said beside a combination of a kind the run has not set against the program: not yet, or it did not come that far
    /// (Ahmed's large model, 2026-12-24, whose runs ended or went on without it, and nothing said so).
    /// </summary>
    internal const string ComboNotProven = "not proven (built from the load cases; the run has not set a combination of this kind against the program's own)";

    /// <summary>The file the run writes its check of the built combinations to, beside the folder's index.</summary>
    internal const string ComboCheckFile = "combinations check.json";

    /// <summary>What the run's check said of each kind of combination that did not match the program ("" when it did).</summary>
    internal static Dictionary<string, string> ComboChecks(string folder)
    {
        try
        {
            var f = Path.Combine(folder, ComboCheckFile);
            if (!File.Exists(f)) return [];
            return (JsonNode.Parse(ReadShared(f)) as JsonObject ?? []).ToDictionary(kv => kv.Key, kv => kv.Value?["said"]?.GetValue<string>() ?? "", StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException) { return []; }
    }
}
