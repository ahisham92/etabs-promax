using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// A large model's joint and member results, read with the program's numeric results calls (Results.JointDispl,
/// Results.FrameForce, Results.AreaForceShell...) a load case at a time and kept in a results folder beside the run copy,
/// so the program can be closed and the Engine shows them from the folder, a load case at a time, with no program open.
///
/// Why (measured on Ahmed's model on his PC, 2026-11-29, 129,816 joints, 467,854 shell rows a load case): the numeric
/// calls give the stored load case results directly, joints for all 111 load cases in 55 s and shell forces in 5 to 10 s a
/// case, where the program's display tables took about 4.5 minutes for the joints and 38 s for the shells of one case, and
/// refused the shells of 10 cases at once. Ahmed 2026-11-29 14:19: "ignore the combos as we're going to build them and
/// work for 2 screen get the results". So only the load cases are read; the combinations come later, built from them.
/// </summary>
internal static class NumericResults
{
    /// <summary>The numeric results call that gives a table's rows, by the table's name; null when there is none.</summary>
    internal static string? CallFor(string table)
    {
        var n = ResultTools.Norm(table);
        return n switch
        {
            "jointdisplacements" => "JointDispl",
            "jointreactions" => "JointReact",
            "elementforcesbeams" or "elementforcescolumns" or "elementforcesbraces" or "elementforcesframes" => "FrameForce",
            "elementjointforcesframe" or "elementjointforcesframes" => "FrameJointForce",
            "elementforcesareashells" => "AreaForceShell",
            "elementstressesareashells" => "AreaStressShell",
            _ => null,
        };
    }

    /// <summary>
    /// Joint and member tables not read in this version: shell strains and the joint forces of shells, each as many rows
    /// as the shell forces (about 470,000 a load case on Ahmed's model), which would add 10 more minutes and 5 GB.
    /// </summary>
    internal static bool LeftOut(string table) => ResultTools.Norm(table) is "elementstrainsareashells" or "elementjointforcesshells" or "elementjointforcesareas";

    /// <summary>The order the calls are read in: what the Engine draws first (displacements, reactions, member forces).</summary>
    private static readonly string[] Order = ["JointDispl", "JointReact", "FrameForce", "FrameJointForce", "AreaForceShell", "AreaStressShell"];

    /// <summary>The program's own names for the key fields, as its tables name them.</summary>
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Obj"] = "UniqueName", ["Elm"] = "Element", ["PointElm"] = "Joint", ["LoadCase"] = "OutputCase", ["StepType"] = "StepType",
        ["ObjSta"] = "Station", ["ElmSta"] = "ElemStation",
    };

    /// <summary>The folder beside the run copy that keeps its results.</summary>
    internal static string Folder(string runFolder, string copyName) => Path.Combine(runFolder, copyName + " results");

    /// <summary>One call's answer for one load case.</summary>
    internal sealed class Read
    {
        public int Rows;
        public List<(string Name, string[] Values)> Texts = [];
        public List<(string Name, double[] Values)> Numbers = [];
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

    /// <summary>
    /// The results of one load case by one call, for every object ("All", by group), multi-step cases as envelopes (as
    /// the run's tables, Ahmed 2026-11-29). Throws EtabsException when the program refuses.
    /// </summary>
    internal static Read Call(ICsiLink link, string call, string loadCase) => (Read)link.Raw($"read {call} for {loadCase}", m =>
    {
        // The link hands the program's objects wrapped (EtabsApi: ETABS 23 is called through its API's interfaces, not
        // IDispatch), so the call is made on the object inside through its interface. 0.4.91 on Ahmed's model
        // (2026-11-29 18:54): looked up on the wrapper, every call was "not there" and the run fell back to tables.
        object results = m.Results;
        var target = results is EtabsApi api ? api.Target : results;
        dynamic setup = m.Results.Setup;
        setup.DeselectAllCasesAndCombosForOutput();
        setup.SetCaseSelectedForOutput(loadCase, true);
        try { setup.SetOptionMultiStepStatic(1); } catch (Exception ex) when (ex is not OutOfMemoryException) { /* an older program: its default */ }
        var method = (results is EtabsApi wrapped ? wrapped.ApiType.GetMethod(call) : MethodOf(results, call))
            ?? throw new EtabsException($"{link.Program.Name} has no results call {call}.");
        var ps = method.GetParameters();
        var args = new object?[ps.Length];
        for (var i = 0; i < ps.Length; i++)
        {
            var t = ps[i].ParameterType.IsByRef ? ps[i].ParameterType.GetElementType()! : ps[i].ParameterType;
            args[i] = i == 0 ? "All" : t.IsEnum ? Enum.ToObject(t, 2) /* eItemTypeElm.GroupElm */ : t == typeof(string[]) ? Array.Empty<string>()
                : t == typeof(double[]) ? Array.Empty<double>() : t == typeof(int[]) ? Array.Empty<int>() : t.IsValueType ? Activator.CreateInstance(t) : null;
        }
        var ret = EtabsApi.Invoke(method, target, args);
        if (ret is int code && code != 0) throw new EtabsException($"{link.Program.Name} did not give {call} for {loadCase} (answer {code}).");
        var read = new Read();
        for (var i = 1; i < ps.Length; i++)
        {
            switch (args[i])
            {
                case int n when ps[i].Name == "NumberResults": read.Rows = n; break;
                case string[] s: read.Texts.Add((ps[i].Name!, s)); break;
                case double[] d: read.Numbers.Add((ps[i].Name!, d)); break;
            }
        }
        return read;
    })!;

    /// <summary>
    /// Reads calls for every load case into a results folder, with the window that ran the model and a helper window
    /// as it becomes ready, a load case at a time from one shared list (Ahmed 2026-11-29: two windows for now).
    /// <see cref="Probe"/> reads the first load case of each call on the window that ran the model, so the run knows which
    /// tables come this way before it reads the others; <see cref="Helpers"/> lets helper windows start on the rest while
    /// that window reads the story, modal and design tables; <see cref="Finish"/> has it join them and waits.
    /// </summary>
    internal sealed class Writer(string folder, string stamp, IReadOnlyList<string> cases, Action<string> say, DateTime? analysedUtc = null)
    {
        private readonly ConcurrentQueue<(string Call, int Case)> _work = new();
        private readonly ConcurrentDictionary<string, string> _failed = new(StringComparer.Ordinal);
        private readonly List<Thread> _threads = [];
        private readonly System.Diagnostics.Stopwatch _watch = System.Diagnostics.Stopwatch.StartNew();
        private HashSet<string> _calls = new(StringComparer.Ordinal);
        private int _done, _total, _windows = 1;
        private const string Feeder = "CSI ProMax numeric results helpers";

        /// <summary>The first load case of each call, on the window that ran the model; the calls that worked.</summary>
        public HashSet<string> Probe(ICsiLink main, IEnumerable<string> calls)
        {
            // What an earlier run of this same analysis read is kept and not read again (Ahmed 2026-11-29: the 0.4.92 run
            // read every joint and member result of his model in about 2 hours, then could not finish for one table).
            var keep = KeepsFor(folder, stamp, cases, analysedUtc);
            if (!keep && Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, ReadingFile), new JsonObject { ["stamp"] = stamp, ["cases"] = new JsonArray(cases.Select(c => (JsonNode)c).ToArray()) }.ToJsonString());
            var ordered = calls.Distinct(StringComparer.Ordinal).OrderBy(c => Array.IndexOf(Order, c) is var i && i < 0 ? 99 : i).ToList();
            _total = ordered.Count * cases.Count;
            if (cases.Count == 0) return _calls;
            var kept = 0;
            foreach (var c in ordered)
            {
                if (keep && Have(folder, c, 0)) { _calls.Add(c); kept++; continue; }
                _work.Enqueue((c, 0));
                Take(main, once: true);
                if (!_failed.ContainsKey(c)) _calls.Add(c);
            }
            foreach (var c in ordered.Where(_calls.Contains))
                for (var i = 1; i < cases.Count; i++)
                    if (keep && Have(folder, c, i)) kept++;
                    else _work.Enqueue((c, i));
            if (kept > 0) { Interlocked.Add(ref _done, kept); say($"{kept} of {_total} kept from an earlier run of this same analysis"); }
            return _calls;
        }

        /// <summary>The calls the program refused so far, with its words.</summary>
        public IReadOnlyList<string> Failures => _failed.Values.ToList();

        /// <summary>Helper windows take load cases from the list as each becomes ready, in the background.</summary>
        public void Helpers(Packs.PackHelpers? helpers)
        {
            if (helpers is not { Asked: > 0 } || _work.IsEmpty) return;
            var feeder = new Thread(() =>
            {
                foreach (var link in helpers.AsReady())
                {
                    if (_work.IsEmpty) break;
                    var t = new Thread(() => Take(link, once: false)) { IsBackground = true, Name = "CSI ProMax numeric results helper" };
                    lock (_threads) { t.Start(); _threads.Add(t); _windows++; }
                }
            }) { IsBackground = true, Name = Feeder };
            lock (_threads) _threads.Add(feeder);
            feeder.Start();
        }

        /// <summary>The window that ran the model reads what is left with the helpers, then the folder is marked finished.</summary>
        public HashSet<string> Finish(ICsiLink main, List<string> lines)
        {
            Take(main, once: false);
            // The helpers reading finish their load case; a helper still starting finds the list empty and takes none.
            while (true)
            {
                List<Thread> reading;
                lock (_threads) reading = _threads.Where(t => t.IsAlive && t.Name != Feeder).ToList();
                if (reading.Count == 0) break;
                foreach (var t in reading) t.Join();
                Take(main, once: false);
            }
            var ok = _calls.Where(c => !_failed.ContainsKey(c)).ToHashSet(StringComparer.Ordinal);
            foreach (var f in _failed.Values) lines.Add("Not read: " + f);
            int windows; lock (_threads) windows = _windows;
            var by = $"{windows} window{(windows == 1 ? "" : "s")}";
            var index = new JsonObject
            {
                ["stamp"] = stamp,
                ["cases"] = new JsonArray(cases.Select(c => (JsonNode)c).ToArray()),
                ["calls"] = new JsonArray(ok.Select(c => (JsonNode)c).ToArray()),
                ["seconds"] = Math.Round(_watch.Elapsed.TotalSeconds),
                ["by"] = by,
            };
            File.WriteAllText(Path.Combine(folder, "index.json"), index.ToJsonString());
            if (ok.Count > 0)
                lines.Add($"Joint and member results for {cases.Count} load cases read with the numeric results calls by {by} in {_watch.Elapsed.TotalMinutes:0.0} min ({string.Join(", ", ok)}), kept in \"{Path.GetFileName(folder)}\" beside the run copy.");
            return ok;
        }

        private void Take(ICsiLink link, bool once)
        {
            while (_work.TryDequeue(out var job))
            {
                if (_failed.ContainsKey(job.Call)) { if (once) return; continue; }
                try
                {
                    var read = Call(link, job.Call, cases[job.Case]);
                    Keep(folder, job.Call, job.Case, read);
                    var n = Interlocked.Increment(ref _done);
                    say($"{job.Call} for {cases[job.Case]} ({n} of {_total}, {_watch.Elapsed.TotalMinutes:0.0} min)");
                }
                catch (Exception ex) when (ex is EtabsException or IOException or UnauthorizedAccessException or InvalidOperationException or TargetInvocationException or OutOfMemoryException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
                {
                    if (ex is OutOfMemoryException) CsiProMax.Assistant.OutOfMemory.Free();
                    _failed.TryAdd(job.Call, $"{job.Call} for {cases[job.Case]}: {(ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message}");
                    // The window went away: it takes no more, and what it held goes back on the list.
                    if (ex is InvalidOperationException) return;
                }
                if (once) return;
            }
        }
    }

    /// <summary>The file a reading run writes first: which analysis and load cases the folder's files are of.</summary>
    internal const string ReadingFile = "reading.json";

    /// <summary>
    /// Whether the folder's files are of this same analysis and these load cases, so a run keeps them: its reading file
    /// says so, or (a folder written before there was one, 0.4.92) every file in it was written after the analysis.
    /// </summary>
    internal static bool KeepsFor(string folder, string stamp, IReadOnlyList<string> cases, DateTime? analysedUtc)
    {
        try
        {
            if (!Directory.Exists(folder)) return false;
            var reading = Path.Combine(folder, ReadingFile);
            if (File.Exists(reading))
            {
                var j = JsonNode.Parse(File.ReadAllText(reading))!;
                return j["stamp"]?.GetValue<string>() == stamp && (j["cases"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).SequenceEqual(cases);
            }
            if (Index(folder) is { } index) return index.Stamp == stamp && index.Cases.SequenceEqual(cases);
            if (analysedUtc is not { } at) return false;
            var files = Directory.EnumerateFiles(folder, "*.bin", SearchOption.AllDirectories).ToList();
            return files.Count > 0 && files.All(f => File.GetLastWriteTimeUtc(f) > at);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException) { return false; }
    }

    /// <summary>Whether one call's results for one load case are in the folder whole (a file is written aside and then moved in).</summary>
    internal static bool Have(string folder, string call, int caseIndex)
    {
        var f = Path.Combine(folder, call, caseIndex.ToString(CultureInfo.InvariantCulture) + ".bin");
        try
        {
            if (!File.Exists(f) || new FileInfo(f).Length < 12) return false;
            using var r = new BinaryReader(File.OpenRead(f));
            return r.ReadInt32() >= 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>One call's results for one load case, to the folder: texts as they are, numbers as 4-byte floats.</summary>
    internal static void Keep(string folder, string call, int caseIndex, Read read)
    {
        var dir = Path.Combine(folder, call);
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, caseIndex.ToString(CultureInfo.InvariantCulture) + ".bin");
        var aside = file + ".part";
        using (var w = new BinaryWriter(File.Create(aside)))
            Write(w, read);
        File.Move(aside, file, overwrite: true);
    }

    private static void Write(BinaryWriter w, Read read)
    {
        w.Write(read.Rows);
        w.Write(read.Texts.Count);
        foreach (var (name, values) in read.Texts)
        {
            w.Write(name);
            for (var i = 0; i < read.Rows; i++) w.Write(i < values.Length ? values[i] ?? "" : "");
        }
        w.Write(read.Numbers.Count);
        foreach (var (name, values) in read.Numbers)
        {
            w.Write(name);
            for (var i = 0; i < read.Rows; i++) w.Write(i < values.Length ? (float)values[i] : 0f);
        }
    }

    /// <summary>One call's results for one load case, from the folder.</summary>
    internal static Read Load(string folder, string call, int caseIndex)
    {
        using var r = new BinaryReader(File.OpenRead(Path.Combine(folder, call, caseIndex.ToString(CultureInfo.InvariantCulture) + ".bin")));
        var read = new Read { Rows = r.ReadInt32() };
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

    /// <summary>What the folder holds: its stamp, load cases and calls; null when there is no finished folder.</summary>
    internal static (string Stamp, List<string> Cases, HashSet<string> Calls)? Index(string folder)
    {
        try
        {
            var f = Path.Combine(folder, "index.json");
            if (!File.Exists(f)) return null;
            var j = JsonNode.Parse(File.ReadAllText(f))!;
            return (j["stamp"]!.GetValue<string>(), (j["cases"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList(),
                (j["calls"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToHashSet(StringComparer.Ordinal));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or NullReferenceException) { return null; }
    }

    /// <summary>
    /// The tables asked for, for the load cases asked, from the folder, in the shape the Viewer reads (fields and rows,
    /// the program's field names). One table per call: the beam, column and brace forces come as one table of frame forces.
    /// Null when the folder does not have them all (then nothing is read from it).
    /// </summary>
    internal static JsonObject? Tables(string folder, string stamp, IReadOnlyList<string> names, IReadOnlyList<string> cases, List<string> notes)
    {
        if (Index(folder) is not { } index || index.Stamp != stamp) return null;
        var byCall = names.GroupBy(n => CallFor(n) ?? "").ToList();
        if (byCall.Any(g => g.Key.Length == 0 || !index.Calls.Contains(g.Key))) return null;
        var tables = new JsonObject();
        foreach (var g in byCall)
        {
            var name = g.Count() == 1 ? g.First() : g.Key == "FrameForce" ? "Element Forces - Frames" : g.First();
            JsonArray? fields = null;
            var rows = new JsonArray();
            foreach (var c in cases)
            {
                var at = index.Cases.IndexOf(c);
                if (at < 0) { notes.Add($"{c} is not a load case: joint and member results are read for the load cases only (Ahmed 2026-11-29: the combinations are built from them later)."); continue; }
                var read = Load(folder, g.Key, at);
                var keys = read.Texts.Where(t => t.Name != "LoadCase").ToList();
                var nums = read.Numbers.Where(n => n.Name != "StepNum").ToList();
                fields ??= new JsonArray([.. keys.Select(k => (JsonNode)Names.GetValueOrDefault(k.Name, k.Name)), (JsonNode)"OutputCase", .. nums.Select(n => (JsonNode)Names.GetValueOrDefault(n.Name, n.Name))]);
                var obj = keys.FindIndex(k => k.Name == "Obj");
                var elm = keys.FindIndex(k => k.Name == "Elm");
                for (var i = 0; i < read.Rows; i++)
                {
                    var row = new JsonArray();
                    for (var k = 0; k < keys.Count; k++)
                    {
                        var v = keys[k].Values[i];
                        // A joint of the analysis mesh has no object of its own: it is named by its element joint.
                        if (k == obj && v.Length == 0 && elm >= 0) v = keys[elm].Values[i];
                        row.Add((JsonNode)v);
                    }
                    row.Add((JsonNode)c);
                    foreach (var n in nums) row.Add((JsonNode)n.Values[i].ToString("G6", CultureInfo.InvariantCulture));
                    rows.Add(row);
                }
            }
            tables[name] = new JsonObject { ["name"] = name, ["fields"] = fields ?? [], ["rows"] = rows };
        }
        return tables;
    }
}
