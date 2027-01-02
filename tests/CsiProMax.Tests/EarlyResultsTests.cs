using System.Text;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// The results shown while the program is still busy after its analysis (EarlyResults), and the elements that are not worked
/// out read from the program on their own (Ahmed 2026-12-30: "check things for remaining results"), on the
/// same small models as the other worked out results.
/// </summary>
static partial class SolvedResultsTests
{
    /// <summary>The program with the objects selected in it, so that a call for the selection gives theirs.</summary>
    sealed class Picking(ICsiLink inner, ETABSv1.SolvedFake fake) : TesterBugTests.Forward(inner)
    {
        public int Picks;
        public override ModelInfo Info() => new("m5.EDB", "23.2.0", "kN", "m", "C", true);
        public override void ClearSelection() => fake.Picked.Clear();
        public override void Select(string kind, string name) { Picks++; fake.Picked.Add(name); }
    }

    /// <summary>The small model's load cases as the Engine's model has them.</summary>
    static CsiProMax.Model.StructuralModel OwnModel(string[] cases)
    {
        var m = new CsiProMax.Model.StructuralModel();
        m.Units.Force = "KN"; m.Units.Length = "M";
        foreach (var c in cases)
            m.LoadCases.Add(new() { Name = c, Lines = c.ToUpperInvariant() switch
            {
                "MODAL" => [["TYPE", "\"Modal - Eigen\""]],
                "P-DELTA" => [["TYPE", "\"Nonlinear Static\""], ["LOADPAT", "\"Dead\"", "SF", "1"]],
                _ => [["TYPE", "\"Linear Static\""], ["LOADPAT", $"\"{c}\"", "SF", "1"]],
            } });
        return m;
    }

    /// <summary>Gives elements an end release (a frame) or an edge release (a shell) in the analysis model's own file.</summary>
    static void Release(string y, params string[] names)
    {
        var b = File.ReadAllBytes(y);
        byte[] body = [0xE1, 0xAB, 0, 0, 1, 0, 0, 0];
        foreach (var name in names)
        {
            var record = Encoding.Unicode.GetBytes(name);
            var of = BitConverter.GetBytes(name.Length).Concat(record).ToArray();
            var done = false;
            for (var at = 0; !done && (at = b.AsSpan(at).IndexOf(of) is var i && i >= 0 ? at + i : -1) >= 0; at++)
            {
                var q = at + of.Length;
                var r = b.AsSpan(q, Math.Min(400, b.Length - q)).IndexOf(body);
                if (at < 24 || BitConverter.ToInt32(b, at - 24) is not (0x1B59 or 0x1B60) || r < 0 || BitConverter.ToInt32(b, q + r + 8) is not (6 or 16) || BitConverter.ToInt32(b, q + r + 12) != 333) continue;
                BitConverter.GetBytes(334).CopyTo(b, q + r + 12);
                done = true;
            }
            Check(done, "the record of " + name + " is in the file");
        }
        File.WriteAllBytes(y, b);
    }

    /// <summary>The building's tables made from a model's files, set against ETABS's own; how many values were compared.</summary>
    static string StoryTables(string edb, string[] cases, (string, double)[] stories, Dictionary<string, string[]> own, char between, bool masses, params (string Case, double By)[] sums)
    {
        static double N(string v) => v.Length == 0 ? 0 : double.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
        var made = EarlyTables.Make(edb, CsiProgram.Etabs, cases, 0.001, 0.001, stories, null, new Dictionary<string, Combos.Def> { ["LIN"] = new("LIN", "linear", sums.Select(x => (x.Case, false, x.By)).ToList()) }).ToDictionary(t => t.Name, t => t.Data);
        var said = new List<string>();
        foreach (var name in new[] { "Base Reactions", "Modal Periods And Frequencies", "Modal Participating Mass Ratios", "Story Drifts", "Story Max Over Avg Drifts" })
        {
            if (name == "Modal Participating Mass Ratios" && !masses) continue;
            var fields = own[name][0].Split(between).Select(f => f is "Max Drift" or "Avg Drift" ? f : f.Replace(" ", "")).ToArray();
            var rows = own[name].Skip(1).Select(l => l.Split(between)).Where(r => r[Array.FindIndex(fields, f => f is "OutputCase" or "Case")] is var c && (cases.Contains(c) || c == "LIN" && name.StartsWith("Story", StringComparison.Ordinal))).ToList();
            if (!made.TryGetValue(name, out var t)) { Check(rows.Count == 0, $"{name} was not made"); continue; }
            var mine = t.Fields.ToList();
            string Key(IReadOnlyList<string> f, string[] r) => string.Join("|", new[] { "Story", "OutputCase", "Case", "StepType", "StepNumber", "Mode", "Direction" }.Select(k => f.ToList().IndexOf(k) is var i && i >= 0 ? r[i] : ""));
            var by = t.Rows.ToDictionary(r => Key(mine, r));
            var values = 0;
            foreach (var r in rows)
            {
                var key = Key(fields, r);
                if (!by.Remove(key, out var m))
                {
                    // a drift of nothing but rounding: ETABS lists some of them as 0
                    Check(name.StartsWith("Story", StringComparison.Ordinal) && N(r[Array.FindIndex(fields, f => f is "Drift" or "Max Drift")]) == 0, $"{name}: {key} was not made; there are {string.Join(" ", by.Keys.Take(6))}");
                    continue;
                }
                for (var i = 0; i < fields.Length; i++)
                {
                    var at = mine.IndexOf(fields[i]);
                    if (at < 0 || fields[i] is "Label" || Key(fields, r).Split('|').Contains(r[i]) || fields[i] is "CaseType") { if (fields[i] == "CaseType") Check(m[at] == r[i], $"{name} {key}: {m[at]}, ETABS gave {r[i]}"); continue; }
                    // the joint of the largest drift is one of several alike in a model like these
                    if (name == "Story Drifts" && fields[i] is "X" or "Y" && name == "Story Drifts") continue;
                    // over an average of nothing but rounding the ratio is a number of no meaning (2E+13), left empty here
                    if (fields[i] == "Ratio" && m[at].Length == 0) { Check(N(r[i]) > 1e6, $"{name} {key}: no ratio, ETABS gave {r[i]}"); continue; }
                    var most = fields[i] is "Max Drift" or "Avg Drift" ? 1.01e-6 : fields[i] == "Ratio" ? 2e-3 * N(r[i]) : fields[i] == "Eigenvalue" ? 1e-6 * N(r[i]) : fields[i] == "Drift" ? 1.01e-6 : 1.01e-4;
                    Check(Math.Abs(N(m[at]) - N(r[i])) <= most || Math.Abs(N(m[at]) - N(r[i])) <= 1.1e-3 && fields[i] is "Period" or "Frequency", $"{name} {key}: {fields[i]} {m[at]}, ETABS gave {r[i]}");
                    values++;
                }
            }
            Check(by.Count == 0, $"{name}: {by.Count} rows ETABS does not list: {string.Join("\n", by.Take(60).Select(r => r.Key + " " + string.Join(" ", r.Value)))}");
            said.Add($"{name} {rows.Count} rows, {values} values" + (by.Count > 0 ? $" ({by.Count} more of 1e-6)" : ""));
        }
        return string.Join("; ", said);
    }

    /// <summary>A program's rows of a load case shown step by step (a wind of 12 directions) as its largest and smallest.</summary>
    private static List<string[]> Enveloped(List<string> fields, List<string[]> rows, int from)
    {
        int type = fields.IndexOf("StepType"), number = fields.IndexOf("StepNumber");
        var made = rows.Where(r => r[type] != "Step By Step").ToList();
        foreach (var g in rows.Where(r => r[type] == "Step By Step").GroupBy(r => string.Join("|", r.Take(from).Where((_, i) => i != number))))
            foreach (var (word, pick) in new (string, Func<IEnumerable<double>, double>)[] { ("Max", v => v.Max()), ("Min", v => v.Min()) })
            {
                var x = (string[])g.First().Clone(); x[type] = word; x[number] = "";
                for (var i = from; i < x.Length; i++) x[i] = pick(g.Select(r => ETABSv1.SolvedFake.Number(r[i]))).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                made.Add(x);
            }
        return made;
    }

    private static readonly string[] CutNames = [.. EarlyMembers.Names, EarlyCuts.Name];

    /// <summary>Sets the four tables of <see cref="EarlyMembers"/> made from a run's files against the program's own in its pack; how many values were the same.</summary>
    private static string CutTables(string edb, string pack)
    {
        var theirs = new Dictionary<string, (List<string>? Fields, List<string[]> Rows)>();
        if (Directory.Exists(pack))
            foreach (var name in CutNames.Where(n => File.Exists(Path.Combine(pack, n + ".txt"))))
            {
                var lines = File.ReadAllLines(Path.Combine(pack, name + ".txt")).Select(l => l.Split('\t')).ToList();
                theirs[name] = ([.. lines[0]], lines.Skip(1).ToList());
            }
        else using (var zip = System.IO.Compression.ZipFile.OpenRead(pack))
            foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith("tables/", StringComparison.Ordinal)))
            {
                using var s = e.Open();
                var t = System.Text.Json.Nodes.JsonNode.Parse(s)!;
                var name = t["name"]!.GetValue<string>();
                if (!CutNames.Contains(name)) continue;
                var had = theirs.GetValueOrDefault(name);
                theirs[name] = (had.Fields ?? t["fields"]?.AsArray().Select(f => f!.GetValue<string>()).ToList(), [.. had.Rows ?? [], .. t["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v?.ToString() ?? "").ToArray())]);
            }
        var model = new OfflineEtabs(CsiProMax.ProgramFiles.EdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(File.ReadAllBytes(edb))));
        var results = Path.Combine(Path.GetTempPath(), "cpm-cuts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(results);
        try
        {
            var cases = model.Model.LoadCases.Select(c => c.Name).ToList();
            // the units the tables were exported in, where they are not the model's own (units.txt: "kN,m")
            if (Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(edb))!, "units.txt") is var other && File.Exists(other)) { var u = File.ReadAllText(other).Trim().Split(','); model.ShowIn(new() { Force = u[0], Length = u[1] }); }
            var units = model.Info();
            var solved = SolvedResults.Early(edb, results, cases, model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf), units.Force, units.Length, out var why);
            if (solved is null) return "not read: " + why;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            // made the way a Run makes them, beside it
            List<(string Name, TableData Data)> mine = []; string? told = null;
            var beside = new MadeTables();
            using (var done = new ManualResetEventSlim())
            {
                beside.Cuts(edb, model, CsiProgram.Etabs, false, (t, _) => { mine = t; done.Set(); }, w => { told = w; done.Set(); });
                Check(done.Wait(TimeSpan.FromMinutes(10)) && (mine.Count > 0 || told is null), "made beside the Run: " + told);
            }
            beside.Stop();
            var said = new List<string> { $"{watch.ElapsedMilliseconds} ms" };
            foreach (var name in CutNames)
            {
                var t = mine.FirstOrDefault(m => m.Name == name).Data;
                if (!theirs.TryGetValue(name, out var own) || own.Fields is null) { said.Add($"{name}: {t?.Rows.Count ?? 0} rows, none of the program's"); continue; }
                if (t is null) { said.Add($"{name}: not made, the program has {own.Rows.Count}"); continue; }
                // a model without steps has no columns for them in ETABS's table
                string[] steps = ["StepType", "StepNumber"];
                Check(own.Fields.SequenceEqual(t.Fields.Where(f => own.Fields.Contains(f) || !steps.Contains(f))), $"{name}: {string.Join(" ", t.Fields)}, the program's {string.Join(" ", own.Fields)}");
                if (own.Fields.Count < t.Fields.Count) own = ([.. t.Fields], own.Rows.Select(r => { var x = r.ToList(); foreach (var f in steps) x.Insert(t.Fields.ToList().IndexOf(f), ""); return x.ToArray(); }).ToList());
                // the first 12 modes are made; a run whose window was told to show more lists more
                own.Rows = own.Rows.Where(r => own.Fields.IndexOf("StepNumber") is var n && !(n >= 0 && r[n - 1] == "Mode" && ETABSv1.SolvedFake.Number(r[n]) > 12)).ToList();
                var from = own.Fields.IndexOf(name == "Integrated Wall Reactions" ? "FX" : name == EarlyCuts.Name ? "F1" : "P");
                // the steps made beside the table are set against the program's steps, its largest and smallest against those of its steps
                int on = own.Fields.IndexOf("OutputCase"), kind = own.Fields.IndexOf("StepType");
                if (mine.FirstOrDefault(m => m.Name == name + PackTables.StepSuffix).Data is { } each && kind >= 0)
                {
                    var stepped = each.Rows.Select(r => r[on]).ToHashSet();
                    var ranged = t.Rows.Where(r => r[kind] is "Max" or "Min").Select(r => r[on]).ToHashSet();
                    own.Rows = [.. own.Rows.Where(r => stepped.Contains(r[on]) && r[kind] == StepRows.Type), .. Enveloped(own.Fields, own.Rows.Where(r => ranged.Contains(r[on]) || !stepped.Contains(r[on])).ToList(), from)];
                    t = new(t.Fields, [.. t.Rows, .. each.Rows]);
                }
                else own.Rows = Enveloped(own.Fields, own.Rows, from);
                string Key(string[] r) => string.Join("|", r.Take(from).Where((_, i) => own.Fields[i] != "CaseType"));
                var by = t.Rows.GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
                int same = 0, values = 0, absent = 0; var odd = new List<string>();
                foreach (var r in own.Rows)
                {
                    if (!by.Remove(Key(r), out var m)) { absent++; if (absent < 4) odd.Add("only the program's: " + Key(r)); continue; }
                    var combination = r[own.Fields.IndexOf("CaseType")] == "Combination";
                    if (m[own.Fields.IndexOf("CaseType")] != r[own.Fields.IndexOf("CaseType")]) odd.Add(Key(r) + " is " + m[own.Fields.IndexOf("CaseType")] + ", not " + r[own.Fields.IndexOf("CaseType")]);
                    var big = Enumerable.Range(from, r.Length - from).Max(i => Math.Abs(ETABSv1.SolvedFake.Number(r[i])));
                    for (var i = from; i < r.Length; i++)
                    {
                        double a = ETABSv1.SolvedFake.Number(m[i]), b = ETABSv1.SolvedFake.Number(r[i]);
                        values++;
                        if (Math.Abs(a - b) <= (combination ? 0.02 : 0.0051) + 2e-6 * Math.Abs(b) + 1e-9 * big) same++;
                        else if (odd.Count < 12) odd.Add($"{Key(r)} {own.Fields[i]}: {m[i]}, the program gave {r[i]}");
                    }
                }
                said.Add($"{name}: {same} of {values} values the same, {absent} rows only the program's, {by.Count} only ours{string.Concat(odd.Select(o => "\n          " + o))}");
            }
            return string.Join("; ", said);
        }
        finally { try { Directory.Delete(results, true); } catch (IOException) { } }
    }

    private static JsonObject Without(this JsonObject o, string name) { o.Remove(name); return o; }

    /// <summary>The story and diaphragm tables of displacements and drifts made for a run, against the program's own of the same run.</summary>
    private static string FloorTables(string edb, string pack)
    {
        var names = new[] { "Story Max Over Avg Displacements", "Diaphragm Max Over Avg Drifts", "Story Max Over Avg Drifts", "Story Stiffness" };
        var theirs = new Dictionary<string, (List<string> Fields, List<string[]> Rows)>();
        if (Directory.Exists(pack))
            foreach (var name in names.Where(n => File.Exists(Path.Combine(pack, n + ".txt"))))
            {
                var lines = File.ReadAllLines(Path.Combine(pack, name + ".txt")).Select(l => l.Split('\t')).ToList();
                theirs[name] = ([.. lines[0]], lines.Skip(1).ToList());
            }
        else using (var zip = System.IO.Compression.ZipFile.OpenRead(pack))
            foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith("tables/", StringComparison.Ordinal)))
            {
                using var s = e.Open();
                var t = System.Text.Json.Nodes.JsonNode.Parse(s)!;
                if (t["name"]?.ToString() is { } name && names.Contains(name) && t["fields"] is JsonArray f) theirs[name] = (f.Select(x => x!.ToString()).ToList(), t["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v?.ToString() ?? "").ToArray()).ToList());
            }
        var model = new OfflineEtabs(CsiProMax.ProgramFiles.EdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(File.ReadAllBytes(edb))));
        if (Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(edb))!, "units.txt") is var other && File.Exists(other)) { var u = File.ReadAllText(other).Trim().Split(','); model.ShowIn(new() { Force = u[0], Length = u[1] }); }
        var made = EarlyResults.Pack(model, CsiProgram.Etabs, [], null, "", edb)["tables"]!.AsObject();
        if (SolvedResults.Early(edb, Path.GetDirectoryName(edb)!, model.LoadCases(), model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf), model.Info().Force, model.Info().Length, out _) is { } solved
            && EarlyResults.Cuts(solved, model, CsiProgram.Etabs, []).FirstOrDefault(t => t.Name == "Story Stiffness").Data is { } stiff) made["Story Stiffness"] = MadeTables.Json("Story Stiffness", stiff, "");
        var said = new List<string>();
        static double N(string v) => ETABSv1.SolvedFake.Number(v);
        // what a Run says of them at its end
        var all = new MadeTables();
        all.Keep(new JsonObject { ["tables"] = new JsonObject(made.Where(t => names.Contains(t.Key)).Select(t => KeyValuePair.Create(t.Key, (JsonNode?)MadeTables.Json(t.Key, new(t.Value!["fields"]!.AsArray().Select(f => f!.ToString()).ToList(), t.Value["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).ToList()), "made")))) });
        said.AddRange(all.Against(new JsonObject(theirs.Select(t => KeyValuePair.Create(t.Key, (JsonNode?)MadeTables.Json(t.Key, new(t.Value.Fields, t.Value.Rows), "")!.Without("said")))), CsiProgram.Etabs));
        foreach (var name in names)
        {
            if (!theirs.TryGetValue(name, out var own)) { if (made[name] is JsonObject x) said.Add($"{name}: {x["rows"]!.AsArray().Count} rows, none of the program's"); continue; }
            if (made[name] is not JsonObject t) { said.Add($"{name}: not made, the program has {own.Rows.Count}"); continue; }
            var fields = t["fields"]!.AsArray().Select(f => f!.ToString()).ToList();
            string[] keys = ["Story", "OutputCase", "StepType", "StepNumber", "Direction", "Item"];
            string Key(List<string> f, IReadOnlyList<string> r) => string.Join(" ", keys.Select(k => f.IndexOf(k) is var i && i >= 0 ? r[i] : "").Where(k => k.Length > 0));
            var mine = t["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v?.ToString() ?? "").ToArray()).GroupBy(r => Key(fields, r)).ToDictionary(g => g.Key, g => g.First());
            // the steps of a case shown one by one are not made here, nor the modes after the twelfth
            int step = own.Fields.IndexOf("StepType"), number = own.Fields.IndexOf("StepNumber");
            var rows = own.Rows.Where(r => name == "Story Stiffness" || !(step >= 0 && (r[step] is "Step By Step" or "Max" or "Min" || r[step] == "Mode" && N(r[number]) > 12))).ToList();
            int values = 0, same = 0, absent = 0; var odd = new List<string>();
            foreach (var r in rows)
            {
                if (!mine.Remove(Key(own.Fields, r), out var m)) { absent++; if (absent < 5) odd.Add("only the program's: " + string.Join(" ", r)); continue; }
                foreach (var f in new[] { "Maximum", "Average", "Max Drift", "Avg Drift", "Ratio", "ShearX", "DriftX", "StiffX", "ShearY", "DriftY", "StiffY" })
                {
                    if (own.Fields.IndexOf(f) is not (>= 0 and var i) || fields.IndexOf(f) is not (>= 0 and var j)) continue;
                    if (f == "Ratio" && (m[j].Length == 0 || N(r[i]) > 1e6)) continue; // over nothing
                    values++;
                    var digits = r[i].Contains('E') || !r[i].Contains('.') ? 0 : r[i].Length - r[i].IndexOf('.') - 1;
                    var close = Math.Max(1.1 * (f == "Ratio" ? 2e-3 * N(r[i]) : digits > 0 ? Math.Pow(10, -Math.Max(digits, 3)) : 1e-3), f.Contains("Drift") || model.Info().Length == "m" ? 1.1e-6 : 0);
                    if (f.StartsWith("Stiff")) close = 1e-5 * N(r[i]);
                    if (f != "Ratio" && f.Contains("Drift") || model.Info().Length == "m" && f != "Ratio" && !f.StartsWith("S")) close = model.Info().Length == "m" || name.StartsWith("Dia") ? 1.1e-6 : 1.1e-3;
                    if (Math.Abs(N(m[j]) - N(r[i])) <= close) same++; else if (odd.Count < 10) odd.Add($"{Key(own.Fields, r)} {f}: {m[j]}, the program gave {r[i]}");
                }
            }
            said.Add($"{name}: {same} of {values} values the same, {absent} rows only the program's, {mine.Count} only ours{string.Concat(odd.Concat(mine.Take(4).Select(x => "only ours: " + string.Join(" ", x.Value))).Select(o => "\n          " + o))}");
        }
        return string.Join("; ", said);
    }

    public static IEnumerable<(string, Action)> Early()
    {
        foreach (var (sample, program, cases) in new[] { ("m5", CsiProgram.Etabs, new[] { "Dead", "Live", "PX", "Modal" }), ("s5", CsiProgram.Sap2000, new[] { "DEAD", "LIVE", "PX", "MODAL" }) })
            yield return ($"results before the program answers: every joint, frame and shell row made from the files alone is {program.Name}'s own, name by name and station by station (Ahmed 2026-12-30)", () => With((folder, fake, _) =>
            {
                var early = Path.Combine(folder, "early");
                var calls = EarlyResults.Make(Path.Combine(folder, sample + ".EDB"), early, program, OwnModel(cases), "S", out var why);
                Check(calls is not null && calls.Order().SequenceEqual(Calls.Order()), $"every call is ready: {string.Join(", ", calls ?? [])} {why}");
                var results = EarlyResults.Results(early);
                foreach (var call in Calls.Where(fake.Has))
                    foreach (var c in cases)
                    {
                        if (c.Equals("Modal", StringComparison.OrdinalIgnoreCase)) continue; // the program's API gives the first mode only
                        var mine = NumericResults.Load(results, call, Array.IndexOf(cases, c));
                        var (fields, rows) = fake.Rows(call, [c]);
                        Check(mine.Rows == rows.Count && rows.Count > 0, $"{call} {c}: {mine.Rows} rows, {program.Name} gave {rows.Count}");
                        foreach (var (name, v) in mine.Texts.Where(t => t.Name is "Obj" or "Elm" or "PointElm"))
                            for (var i = 0; i < rows.Count; i++) Check(v[i] == rows[i][Array.IndexOf(fields, name)].Trim(), $"{call} {c} row {i + 1}: {name} {v[i]}, {program.Name} gave {rows[i][Array.IndexOf(fields, name)]}");
                        foreach (var (name, v) in mine.Numbers.Where(n => !n.Name.Contains("Angle")))
                        {
                            var k = Array.IndexOf(fields, name);
                            var theirs = rows.Select(r => ETABSv1.SolvedFake.Number(r[k]) / (call == "AreaStrainShell" ? 1000 : 1)).ToArray();
                            var big = Math.Max(theirs.Max(Math.Abs), 1e-3);
                            for (var i = 0; i < v.Length; i++) Check(Math.Abs(v[i] - theirs[i]) <= 1e-6 * big, $"{call} {c} row {i + 1}: {name} {v[i]}, {program.Name} gave {theirs[i]}");
                        }
                    }
                var notes = new List<string>();
                var table = NumericResults.Tables(results, "S", ["Joint Displacements"], [cases[0], cases[3]], notes, text: true, reading: true);
                Check(table?["Joint Displacements"] is not null && notes.Count == 2 && notes.All(n => n.Contains("not proven yet")), "shown, and said to be not proven yet: " + string.Join("; ", notes));
            }, sample));

        yield return ("results before the program answers: the base reactions, periods and story drifts made from the files are ETABS's own tables' (Ahmed 2026-12-30)", () => With((folder, fake, _) =>
        {
            var tables = File.ReadAllText(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/story-tables-m5.txt")).Replace("\r", "").Split("== ", StringSplitOptions.RemoveEmptyEntries).Select(p => p.TrimEnd('\n').Split('\n')).ToDictionary(l => l[0], l => l[1..]);
            StoryTables(Path.Combine(folder, "m5.EDB"), ["Dead", "Live", "PX", "Modal"], [("Story2", 6), ("Story1", 3), ("Base", 0)], tables, '\t', masses: false, ("Dead", 1.2), ("Live", 1.6), ("PX", 1));
            // The large building's leaning braces (2026-12-31): no joint straight below in the next story, so the drift is against the brace's
            // own lower end, and the movement is that over one story's height. A joint no column, brace or wall comes up to has none, nor a wall's that passes a story.
            using (var y = YJointResults.Open(Path.Combine(folder, "m5.EDB"), out string? _)!)
            {
                var real = y.Joints.Where(j => !j.Name.StartsWith('~')).ToList();
                var top = real.First(j => Math.Abs(j.Z - 6000) < 1); var low = real.First(j => Math.Abs(j.Z) < 1 && Math.Abs(j.X - top.X) + Math.Abs(j.Y - top.Y) > 1000); var wall = real.Last(j => Math.Abs(j.Z - 6000) < 1);
                Check(top.Name != wall.Name, "two joints");
                (double, double, double) M(CsiProMax.ProgramFiles.RunJoint j) => (j.X / 1000, j.Y / 1000, j.Z / 1000);
                (string, double)[] levels = [("Top", 6), ("Between", 4.5), ("Base", 0)];
                var leans = EarlyTables.Make(Path.Combine(folder, "m5.EDB"), CsiProgram.Etabs, ["PX"], 0.001, 0.001, levels, uprights: [new(M(top), M(low)), new(M(wall), null)]);
                var u = y.GetDisplacements(y.Case("PX")!, 0)!;
                double Num(string v) => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
                var drift = leans.First(t => t.Name == "Story Drifts").Data.Rows.Single(r => r[5] == "X");
                var most = leans.First(t => t.Name == "Story Max Over Avg Drifts").Data.Rows.Single(r => r[5] == "X");
                var of = Math.Abs(u[top.Index][0] - u[low.Index][0]) / 6000;
                Check(drift[0] == "Top" && Math.Abs(Num(drift[6]) - of) < 1.1e-6 && Math.Abs(Num(most[6]) - of * 1.5) < 1.1e-6 && of > 1e-5, $"{string.Join(" ", drift)} / {string.Join(" ", most)} for {of}");
                Check(leans.All(t => !t.Name.StartsWith("Story") || t.Data.Rows.All(r => r[0] == "Top")), "nothing at the level without joints");
                // A wall's top whose base joint stands 0.4 mm aside has another label there, and ETABS lists no drift of it (the large building's Run, 2026-12-31).
                var over = real.First(j => Math.Abs(j.Z - 6000) < 1 && j.X > 1 && j.Y > 1);
                (string, double)[] whole = [("Top", 6), ("Base", 0)];
                int Of(string folder) => EarlyTables.Make(Path.Combine(folder, "m5.EDB"), CsiProgram.Etabs, ["PX"], 0.001, 0.001, whole, uprights: [new(M(over), null)]).Count(t => t.Name == "Story Drifts");
                Check(Of(folder) == 1, "a wall's top with the joint straight below");
                var aside = Path.Combine(folder, "aside"); Directory.CreateDirectory(aside);
                foreach (var f in Directory.GetFiles(folder, "m5.*")) File.Copy(f, Path.Combine(aside, Path.GetFileName(f)));
                var under = real.First(j => Math.Abs(j.Z) < 1 && Math.Abs(j.X - over.X) + Math.Abs(j.Y - over.Y) < 1e-6);
                var moved = 0;
                foreach (var f in Directory.GetFiles(aside, "m5.*"))
                {
                    var bytes = File.ReadAllBytes(f);
                    byte[] was = [.. BitConverter.GetBytes(under.X), .. BitConverter.GetBytes(under.Y), .. BitConverter.GetBytes(under.Z)];
                    for (var i = bytes.AsSpan().IndexOf(was); i >= 0; i = -1) { BitConverter.GetBytes(under.X + 0.4).CopyTo(bytes, i); moved++; File.WriteAllBytes(f, bytes); }
                }
                Check(moved > 0, "the joint is in the files");
                Check(Of(aside) == 0, "and none with one 0.4 mm aside");
            }
            // A base that is not at 0 (the large building's is at -10.35): ETABS takes the moments about it, and says its level.
            IReadOnlyList<string[]> Base(double z) => EarlyTables.Make(Path.Combine(folder, "m5.EDB"), CsiProgram.Etabs, ["PX", "Modal"], 0.001, 0.001, [("Base", z)], ritz: new HashSet<string> { "Modal" }).First(t => t.Name == "Base Reactions").Data.Rows;
            static double V(string v) => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
            foreach (var (at, low) in Base(0).Zip(Base(-10)))
                Check(Math.Abs(V(low[7]) - (V(at[7]) - 10 * V(at[5]))) < 2e-3 && Math.Abs(V(low[8]) - (V(at[8]) + 10 * V(at[4]))) < 2e-3 && low[9] == at[9] && low[12] == "-10" && low[1] == (low[0] == "Modal" ? "LinModRitz" : "LinStatic"), string.Join(" ", at) + " / " + string.Join(" ", low));
        }));

        yield return ("results before the program answers: the same tables of every small model we have ETABS's files and tables of (CPM_STORY_CAPTURE)", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_STORY_CAPTURE") is not { Length: > 0 } root) return;
            foreach (var folder in Directory.GetDirectories(root).Where(d => Directory.Exists(Path.Combine(d, "tables"))))
            {
                var tables = Directory.GetFiles(Path.Combine(folder, "tables"), "*.csv").ToDictionary(f => Path.GetFileNameWithoutExtension(f), File.ReadAllLines);
                Console.WriteLine("      " + Path.GetFileName(folder) + ": " + StoryTables(Path.Combine(folder, Path.GetFileName(folder) + ".EDB"), ["Dead", "Live", "PX", "Modal"], [("Story2", 6), ("Story1", 3), ("Base", 0)], tables, ',', masses: true, File.ReadLines(Path.Combine(folder, Path.GetFileName(folder) + ".e2k"))
                    .Select(l => System.Text.RegularExpressions.Regex.Match(l, "COMBO \"LIN\"  LOADCASE \"([^\"]+)\"  SF ([-.0-9E]+)")).Where(m => m.Success).Select(m => (m.Groups[1].Value, double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture))).ToArray()));
            }
        });

        yield return ("results before the program answers: several beams or panels of one spandrel are cut at the two ends of their row (2027-01-01)", () =>
        {
            // ES1, ETABS 23.2: two beams of 5 and 7 m with one label are listed at 130 and 142, two panels with a wall between them at 131 and 136
            var beams = EarlyMembers.InRow([((142, 40), (135, 40)), ((130, 40), (135, 40))], touching: true, 1e-3);
            Check(beams is { Left: (130, 40), Right: (142, 40), First: 1, Last: 0, Ex: 1, Ey: 0 }, "two beams: " + beams);
            Check(EarlyMembers.InRow([((131, 72), (133, 72)), ((134, 72), (136, 72))], touching: false, 1e-3) is { Left: (131, 72), Right: (136, 72), First: 0, Last: 1 }, "two panels with a wall between them");
            Check(EarlyMembers.InRow([((0, 6), (0, 0))], touching: true, 1e-3) is { Left: (0, 0), Right: (0, 6), Ey: 1 }, "one beam along Y, drawn backwards");
            Check(EarlyMembers.InRow([((0, 0), (5, 0)), ((6, 0), (9, 0))], touching: true, 1e-3) is null, "beams with a gap are left to ETABS");
            Check(EarlyMembers.InRow([((0, 0), (5, 0)), ((5, 0), (5, 4))], touching: true, 1e-3) is null, "and so are beams round a corner");
            Check(EarlyMembers.InRow([((0, 0), (5, 0)), ((4, 0), (9, 0))], touching: false, 1e-3) is null, "and members over each other");
        });

        yield return ("results before the program answers: a joint on a wall's side is held by a beam from end to joint to end, less one from end to end (2027-01-01)", () =>
        {
            // an edge of 3.5 m with a joint 2/3 of the way up, a tenth of a millimetre beside it; a wall 0.3 thick and 1.2 wide of E = 30 GPa
            double[] first = [0.0001, 0, 7.0 / 3], last = [-0.0001, 0, 3.5 / 3], across = [0, 1, 0];
            double[][] at = [[0, 0, 0], first, [0, 0, 3.5]];
            double[] On(double[,] pulls, double[][] moved) => [.. Enumerable.Range(0, 18).Select(r => Enumerable.Range(0, 18).Sum(c => pulls[r, c] * moved[c / 6][c % 6]))];
            double[][] Turned(double[] by, double[] to) => [.. at.Select(p => new[] { to[0] + by[1] * p[2] - by[2] * p[1], to[1] + by[2] * p[0] - by[0] * p[2], to[2] + by[0] * p[1] - by[1] * p[0], by[0], by[1], by[2] })];
            var pulls = Ties.Pulls(first, last, across, 3e7, 0.3, 1.2);
            var size = pulls.Cast<double>().Max(Math.Abs);
            Check(On(pulls, Turned([0.01, -0.02, 0.03], [0.1, 0.2, -0.3])).All(f => Math.Abs(f) < 1e-9 * size), "moved as one piece it pulls nowhere");
            // whatever the joint does, the three stay in balance
            var some = On(pulls, [[0.001, 0.002, 0, 0, 0.001, 0], [-0.002, 0.001, 0.0005, 0.001, 0, 0.002], [0, 0.001, 0.001, 0, 0.002, 0]]);
            for (var k = 0; k < 3; k++)
            {
                var (i, j) = ((k + 1) % 3, (k + 2) % 3);
                Check(Math.Abs(Enumerable.Range(0, 3).Sum(p => some[6 * p + k])) < 1e-9 * size, "forces in balance along " + "XYZ"[k]);
                Check(Math.Abs(Enumerable.Range(0, 3).Sum(p => some[6 * p + 3 + k] + at[p][i] * some[6 * p + j] - at[p][j] * some[6 * p + i])) < 1e-9 * size, "moments in balance about " + "XYZ"[k]);
            }
            // on the edge itself: pushed along it the joint gives the nearer end twice what it gives the other
            double[] still = [0, 0, 0, 0, 0, 0];
            var straight = Ties.Pulls([0, 0, 7.0 / 3], [0, 0, 3.5 / 3], across, 3e7, 0.3, 1.2);
            var pushed = On(straight, [still, [0, 0, 0.001, 0, 0, 0], still]);
            Check(Math.Abs(pushed[2] / pushed[8] + 1.0 / 3) < 1e-12 && Math.Abs(pushed[14] / pushed[8] + 2.0 / 3) < 1e-12, $"{pushed[2]} and {pushed[14]} of {pushed[8]}");
            // and ends that move with the joint just where the edge's own line takes it put nothing on each other
            Check(On(straight, [still, [0, 0, 0.002, 0, 0, 0], [0, 0, 0.003, 0, 0, 0]]).All(f => Math.Abs(f) < 1e-9 * size), "an edge drawn out evenly pulls nowhere");
        });

        yield return ("results before the program answers: pier, spandrel, wall and story forces are the program's own tables' in every run we have both of (CPM_CUTS)", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_CUTS") is not { Length: > 0 } root) return;
            foreach (var folder in Directory.GetDirectories(root).Order(StringComparer.Ordinal))
            {
                if (!Directory.Exists(Path.Combine(folder, "run")) || Directory.GetFiles(Path.Combine(folder, "run"), "*.EDB") is not { Length: 1 } edb) continue;
                var pack = Directory.GetFiles(folder, "*.cpmx").Concat(Directory.Exists(Path.Combine(folder, "tables")) ? [Path.Combine(folder, "tables")] : []).ToList();
                if (pack.Count != 1) continue;
                string said;
                try { said = CutTables(edb[0], pack[0]) + "\n        " + FloorTables(edb[0], pack[0]); }
                catch (InvalidDataException ex) { said = "not read: " + ex.Message; } // a file of another version
                Console.WriteLine("      " + Path.GetFileName(folder) + ": " + said);
            }
        });

        yield return ("section cuts: the place of a cut and the corners of a drawn one are lengths when the units change (RS9, 2027-01-01)", () =>
        {
            var m = new CsiProMax.Model.StructuralModel { Units = new() { Force = "KN", Length = "MM", Temperature = "C" } };
            m.Passthrough.Add(new CsiProMax.Model.RawSection { Heading = "SECTION CUTS", Lines = [
                "  SECTIONCUT \"X 1\"  DEFINEDBY \"Group\"  GROUP \"G1\"  CUTFOR \"Analysis\"  X 1000 Y -2500 Z 3000 ROTABOUTZ 30 ROTABOUTYY 0 ROTABOUTXXX 0",
                "  SECTIONCUT \"Q\"  QUADPOINT 1 QUADX 71100 QUADY -500 QUADZ 3000"] });
            var lines = CsiProMax.Model.ModelUnits.Convert(m, new() { Force = "KN", Length = "M", Temperature = "C" }).Passthrough[0].Lines;
            Check(lines[0].Contains("\"X 1\"") && lines[0].Contains(" X 1 Y -2.5 Z 3 ROTABOUTZ 30 ") && lines[1].EndsWith("QUADPOINT 1 QUADX 71.1 QUADY -0.5 QUADZ 3"), string.Join(" / ", lines));
        });

        yield return ("results before the program answers: which section cuts are made from the files, in both programs' ways of keeping them (2026-12-31)", () =>
        {
            var m = new CsiProMax.Model.StructuralModel();
            m.Passthrough.Add(new CsiProMax.Model.RawSection { Heading = "SECTION CUTS", Lines = [
                "  SECTIONCUT \"A\"  DEFINEDBY \"Group\"  GROUP \"G1\"  CUTFOR \"Analysis\"  ROTABOUTZ 0 ROTABOUTYY 0 ROTABOUTXXX 0",
                "  SECTIONCUT \"B\"  DEFINEDBY \"Group\"  GROUP \"G1\"  CUTFOR \"Analysis\"  X 1 Y 2 Z 3 ROTABOUTZ 0 ROTABOUTYY 0 ROTABOUTXXX 0",
                "  SECTIONCUT \"C\"  DEFINEDBY \"Group\"  GROUP \"G1\"  CUTFOR \"Analysis\"  ROTABOUTZ 30 ROTABOUTYY 0 ROTABOUTXXX 0",
                "  SECTIONCUT \"D\"  DEFINEDBY \"Quads\"  GROUP \"G1\"  CUTFOR \"Analysis\"  ROTABOUTZ 0 ROTABOUTYY 0 ROTABOUTXXX 0",
                "  SECTIONCUT \"E\"  DEFINEDBY \"Group\"  GROUP \"G1\"  CUTFOR \"Wall Design\"  DESIGNANGLE 0  CUTSIDE \"Top\""] });
            var (cuts, left) = EarlyCuts.Defs(m);
            Check(left == 1 && cuts.Select(c => c.Name + c.Group + c.At + c.Turn[0]).SequenceEqual(["AG10", "BG1(1, 2, 3)0", "CG130"]), "ETABS: " + string.Join(" ", cuts) + " " + left);
            var s = new CsiProMax.Model.StructuralModel { DefinitionTables = new() { ["Section Cut Definitions"] = [
                new() { ["Name"] = "SCG", ["ResultType"] = "Analysis", ["ResultLoc"] = "Default", ["LocX"] = "0", ["RotAboutZ"] = "0" },
                new() { ["Name"] = "SCQ", ["ResultType"] = "Analysis", ["ResultLoc"] = "Default", ["DefinedBy"] = "Quadrilateral", ["Quads"] = "-1,-1,5;13,-1,5;13,1,5" }, // one corner short: left to the program
                new() { ["Name"] = "SQ1", ["ResultType"] = "Analysis", ["ResultLoc"] = "Default", ["DefinedBy"] = "Quadrilateral", ["Quads"] = "-1,-1,5;13,-1,5;13,1,5;-1,1,5" }] } };
            s.Passthrough.Add(new CsiProMax.Model.RawSection { Heading = "SECTION CUTS", Lines = ["  SECTIONCUT \"SCG\" GROUP \"CUTG\"", "  SECTIONCUT \"SCQ\" GROUP \"ALL\"", "  SECTIONCUT \"SQ1\" GROUP \"ALL\""] });
            (cuts, left) = EarlyCuts.Defs(s);
            Check(left == 1 && cuts is [{ Name: "SCG", Group: "CUTG", At: null, Quads: null }, { Name: "SQ1", Quads: [{ Length: 4 }] }], "SAP2000: " + string.Join(" ", cuts) + " " + left);
        });

        yield return ("results before the program answers: the tables made from the files stay on the model from one shown pack to the next until the program's own come, and are held against those (Ahmed 2026-12-31)", () =>
        {
            static JsonObject Pack(string[] deferred, params (string Name, string Said, string Value)[] tables) => new()
            {
                ["manifest"] = new JsonObject { ["deferred"] = new JsonArray(deferred.Select(d => (JsonNode)d).ToArray()) },
                ["tables"] = new JsonObject(tables.Select(t => KeyValuePair.Create(t.Name, (JsonNode?)new JsonObject { ["name"] = t.Name, ["said"] = t.Said.Length > 0 ? t.Said : null, ["fields"] = new JsonArray("Story", "V"), ["rows"] = new JsonArray(new JsonArray("S1", t.Value)) }))),
            };
            static string Names(JsonObject p) => string.Join(",", p["tables"]!.AsObject().Select(t => t.Key + "=" + t.Value!["rows"]![0]![t.Value!["rows"]![0]!.AsArray().Count - 1]));
            TableData Forces(string p) => new(["Story", "Pier", "OutputCase", "CaseType", "StepType", "StepNumber", "Location", "P"], [["S1", "P1", "Dead", "LinStatic", "", "", "Top", p], ["S1", "P1", "C1", "Combination", "", "", "Top", p]]);
            var made = new MadeTables();
            Check(made.Add([("Story Forces", new(["Story", "V"], [["S1", "7"]]))], "made") is null, "nothing is put before a pack is shown");
            made.Keep(Pack(["Joint Displacements"], ("Base Reactions", "made", "1"), ("Point Coordinates", "", "2")));
            // the next pack has only its list of tables: what was made stays on the model, what was the program's is its own business
            var second = made.Into(Pack(["Joint Displacements"]));
            Check(Names(second) == "Story Forces=7,Base Reactions=1", "carried over: " + Names(second));
            Check(made.Add([("Pier Forces", Forces("5"))], "made")?.Select(t => t.Key).SequenceEqual(["Pier Forces"]) == true, "a table made since is put with it");
            Check(made.Add([("Pier Forces", Forces("5"))], "made") is null, "and only once");
            var third = made.Into(Pack(["Pier Forces"], ("Base Reactions", "", "3")));
            Check(Names(third) == "Base Reactions=3,Story Forces=7", "the program's own table wins, and one read when it is opened is not put beside that: " + Names(third));
            JsonObject Own(string dead, string combo) => new() { ["Pier Forces"] = new JsonObject { ["fields"] = new JsonArray("Story", "Pier", "OutputCase", "CaseType", "Location", "P"), ["rows"] = new JsonArray(new JsonArray("S1", "P1", "Dead", "LinStatic", "Top", dead), new JsonArray("S1", "P1", "C1", "Combination", "Top", combo), new JsonArray("S1", "P2", "Dead", "LinStatic", "Top", "1")) } };
            var same = made.Against(Own("5.004", "5.01"), CsiProgram.Etabs).Single();
            Check(same.StartsWith("Pier Forces: 2 of 2 values") && same.Contains("1 rows only in ETABS's table, 0 only"), same);
            var other = made.Against(Own("5.02", "5"), CsiProgram.Etabs).Single();
            Check(other.StartsWith("Pier Forces: 1 of 2 values") && other.Contains("first other value: S1 P1 Dead LinStatic Top P: 5, ETABS 5.02"), other);
            // a table without the case's type (periods, drifts) is held against the program's too: it stopped the Run of a small model (the PC's check, 2027-01-01)
            var modes = new MadeTables(); modes.Keep(Pack([]));
            modes.Add([("Modal Periods And Frequencies", new(["Case", "Mode", "Period"], [["Modal", "1", "0.5"]]))], "made");
            var periods = modes.Against(new() { ["Modal Periods And Frequencies"] = new JsonObject { ["fields"] = new JsonArray("Case", "Mode", "Period"), ["rows"] = new JsonArray(new JsonArray("Modal", "1", "0.5")) } }, CsiProgram.Etabs).Single();
            Check(periods.StartsWith("Modal Periods And Frequencies: 1 of 1 values"), periods);
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains("tables: {...st.more_tables, ...engine.res.tables}"), "the page keeps the program's own beside them");
            // SAFE's strips and section cuts are made too (2027-01-01); with no run files beside the copy it is said, and they come with SAFE's own tables
            var (none, told, shown) = (new MadeTables(), new List<string>(), 0);
            none.Cuts("x.FDB", new OfflineEtabs(OwnModel(["Dead"])), CsiProgram.Safe, false, (_, _) => shown++, told.Add); none.Stop();
            Check(shown == 0 && told.Count == 1 && told[0].StartsWith("The strips' forces and section cuts come with SAFE's own tables"), $"{shown}: " + string.Join("; ", told));
        });

        yield return ("results right after the program: the design's tables are read before any other, the summaries and envelopes first, and stay on the model (Ahmed 2027-01-01)", () =>
        {
            var m = new MemoryEtabs();
            TableData One(string v) => new(["Story", "Label", "Status"], [["S1", v, "OK"]]);
            foreach (var name in new[] { "Story Drifts", "Concrete Beam Design - Flexural Stress Check - Normal", "Pier Label Definitions", "Concrete Beam Design Summary - ACI 318-19", "Concrete Column PMM Envelope - ACI 318-19", "Concrete Column Design Summary - ACI 318-19", "Shear Wall Pier Design Summary - ACI 318-19", "Area Assignments - Pier Labels" }) m.ResultTables[name] = One(name);
            var read = Pack.DesignFirst(m, () => false).Select(some => string.Join(",", some.Select(t => t.Name))).ToList();
            Check(read.SequenceEqual(["Area Assignments - Pier Labels,Shear Wall Pier Design Summary - ACI 318-19", "Concrete Column Design Summary - ACI 318-19", "Concrete Beam Design Summary - ACI 318-19", "Concrete Column PMM Envelope - ACI 318-19", "Pier Label Definitions", "Concrete Beam Design - Flexural Stress Check - Normal"]), string.Join(" | ", read));
            Check(!Pack.DesignFirst(m, () => true).Any(), "a cancelled run reads none");
            var made = new MadeTables();
            Check(made.Own([("D", One("B1"))]) is null, "nothing is put before a pack is shown");
            var next = made.Into(new JsonObject { ["manifest"] = new JsonObject(), ["tables"] = new JsonObject() })["tables"]!;
            Check(next["D"]!["rows"]!.AsArray().Count == 1 && next["D"]!["said"] is null, "it is in the next pack, as the program's own");
            Check(made.Own([("D", One("B1")), ("E", One("B2"))])?.Select(t => t.Key).SequenceEqual(["E"]) == true, "and one read since is put with it, once");
        });

        yield return ("results before the program answers: a design's own combinations are left out until it has set them (RM2, 2026-12-31)", () =>
        {
            var m = OwnModel(["Dead", "Live"]);
            CsiProMax.Model.LoadCombo C(string name, params (string Kind, string Of)[] parts) => new() { Name = name, Lines = [["TYPE", "\"Linear Add\""], .. parts.Select(p => new List<string> { p.Kind, "\"" + p.Of + "\"", "SF", "1" })] };
            m.Combos.AddRange([C("DSTL1", ("LOADCASE", "Dead")), C("OWN", ("LOADCASE", "Live")), C("BOTH", ("LOADCOMBO", "DSTL1"), ("LOADCASE", "Live")), C("DCon2", ("LOADCASE", "Live"))]);
            m.Combos[^1].Auto = true;
            (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Combination Definitions"] = [new() { ["ComboName"] = "DSTL1", ["AutoDesign"] = "Yes" }, new() { ["ComboName"] = "OWN", ["AutoDesign"] = "No" }];
            Check(EarlyResults.Automatic(m).Order().SequenceEqual(["BOTH", "DCon2", "DSTL1"]), string.Join(" ", EarlyResults.Automatic(m)));
            string Listed(bool designing) => string.Join(" ", EarlyResults.Pack(new OfflineEtabs(m), CsiProgram.Etabs, [], null, "M", null, designing)["model"]!["combinations"]!.AsArray().Select(c => c!.ToString()));
            Check(Listed(true) == "OWN" && Listed(false).Split(' ').Length == m.Combos.Count, $"with a design: {Listed(true)}; without: {Listed(false)}");
        });

        yield return ("results before the program answers: the copies of the files are taken away once nothing is made from them (2027-01-02)", () =>
        {
            var was = MadeTables.Grace; using var gone = new ManualResetEventSlim();
            try { MadeTables.Grace = TimeSpan.Zero; new MadeTables().Afterwards(gone.Set); Check(gone.Wait(5_000), "the copies stay"); }
            finally { MadeTables.Grace = was; }
        });

        yield return ("results before the program answers: a copy of its file gives way when the program wants the file for itself (Windows; Ahmed 2027-01-01)", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-giveway-").FullName;
            try
            {
                string from = Path.Combine(folder, "a.Y01"), to = Path.Combine(folder, "b.Y01");
                var data = new byte[200 << 20]; new Random(7).NextBytes(data); File.WriteAllBytes(from, data);
                if (!OperatingSystem.IsWindows()) { Check(!FinishedFiles.Copy(from, to, default), "a file is copied with no such lock"); return; }
                Check(FinishedFiles.Held([from]) == false, "a file nobody holds is said to be held, or Windows can't say");
                Check(FinishedFiles.Copy(from, to, default) && File.ReadAllBytes(to).AsSpan().SequenceEqual(data), "the copy is not the file");
                using (new FileStream(from, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Check(!FinishedFiles.Copy(from, to, default), "a file held by another is copied");
                // Opened for itself alone again and again while it is copied: never refused.
                for (var i = 0; i < 20; i++)
                {
                    var whole = false;
                    var copying = Task.Run(() => whole = FinishedFiles.Copy(from, to, default));
                    Thread.Sleep(5 * i);
                    using (new FileStream(from, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    copying.Wait();
                    Check(!whole || File.ReadAllBytes(to).AsSpan().SequenceEqual(data), "a copy called whole is not");
                }
                File.Delete(from);
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("results before the program answers: shown once its .LOG says the analysis is complete and its files are whole, with the program free to replace them (Ahmed 2026-12-30)", () => With((folder, fake, _) =>
        {
            const string copy = "m5";
            var was = EarlyResults.Every;
            EarlyResults.Every = TimeSpan.FromMilliseconds(20);
            var model = new OfflineEtabs(OwnModel(["Dead", "Live", "PX", "Modal"]));
            try
            {
                var started = DateTime.UtcNow.AddSeconds(-1);
                var complete = false;
                JsonObject? pack = null; string? said = null;
                List<(string Name, TableData Data)>? tables = null;
                using ManualResetEventSlim ready = new(), after = new();
                using (var early = new EarlyResults(() => Volatile.Read(ref complete), started, model, CsiProgram.Etabs, folder, copy, "S", "M", null, p => { pack = p; ready.Set(); }, w => said = w, more: (t, _) => { tables = t; after.Set(); }))
                {
                    Volatile.Write(ref complete, true);
                    Check(!ready.Wait(300), "the files of an earlier analysis are not shown");
                    foreach (var f in Directory.GetFiles(folder, "m5.*")) File.SetLastWriteTimeUtc(f, DateTime.UtcNow);
                    Check(ready.Wait(20_000), "shown once they are this analysis's: " + said);
                    early.Shown(TimeSpan.FromSeconds(20));
                    // the building's own tables do not keep the joint and member results waiting: they follow (Ahmed 2027-01-01)
                    Check(pack!["tables"]!.AsObject().Count == 0 && after.Wait(20_000) && tables!.Any(t => t.Name == "Base Reactions"), "its tables come after it: " + string.Join(", ", tables?.Select(t => t.Name) ?? []));
                }
                Check(pack!["manifest"]!["deferred"]!.AsArray().Count == EarlyResults.Names[CsiProgram.Etabs.Key].Length, "every joint, frame and shell table is named: " + pack["manifest"]!["deferred"]!.ToJsonString());
                Check(pack["manifest"]!["program"]!.GetValue<string>() == "ETABS" && pack["manifest"]!["model_stamp"]!.GetValue<string>() == "M", "for the program and the model that ran");
                var whole = File.ReadAllBytes(Path.Combine(folder, "m5.Y_"));
                // the program writes its own small files again and the shown ones stay as they were
                File.WriteAllBytes(Path.Combine(folder, "m5.Y_"), [0]);
                Check(NumericResults.Load(EarlyResults.Results(EarlyResults.Folder(folder, copy)), "FrameForce", 0).Rows > 0, "still shown");
                EarlyResults.Remove(EarlyResults.Folder(folder, copy));
                Check(!Directory.Exists(EarlyResults.Folder(folder, copy)), "taken away");
                // Before the program answers (Ahmed 2027-01-01, gap 77): only once .Y_ is written last, nothing changes and nobody holds a file, and never when the program wants one back.
                File.WriteAllBytes(Path.Combine(folder, "m5.Y_"), whole);
                var (heldWas, takeWas, quietWas) = (FinishedFiles.Held, FinishedFiles.Take, FinishedFiles.Quiet);
                try
                {
                    bool? held = true; var give = true; var taken = 0;
                    (FinishedFiles.Held, FinishedFiles.Quiet) = (_ => held, TimeSpan.FromMilliseconds(100));
                    FinishedFiles.Take = (from, to, _) => { taken++; if (!give) return false; File.Copy(from, to, true); return true; };
                    void Written(string last) { var t = DateTime.UtcNow; foreach (var f in Directory.GetFiles(folder, "m5.*")) File.SetLastWriteTimeUtc(f, f.EndsWith(last, StringComparison.Ordinal) ? t.AddSeconds(1) : t); }
                    JsonObject? Before(int ms, Action during, bool answers = false)
                    {
                        pack = null; said = null; taken = 0; var answered = false;
                        using (var early = new EarlyResults(() => Volatile.Read(ref answered), started, model, CsiProgram.Etabs, folder, copy, "S", "M", null, p => pack = p, w => said = w, logSaid: () => true))
                        {
                            during();
                            for (var i = 0; i < ms / 20 && pack is null; i++) Thread.Sleep(20);
                            if (answers) { Volatile.Write(ref answered, true); early.Shown(TimeSpan.FromSeconds(20)); }
                        }
                        return pack;
                    }
                    Written(".Y_"); Check(Before(400, () => { }) is null && taken == 0, "files that are held are read");
                    held = null; Check(Before(400, () => { }) is null && taken == 0, "files are read when Windows can't say who holds them");
                    held = false; Written(".Y"); Check(Before(400, () => { }) is null && taken == 0, "files are read before .Y_ is written");
                    Written(".Y_"); Check(Before(20_000, () => { }) is not null && taken > 3, "finished files are not shown before the answer: " + said);
                    give = false; Check(Before(400, () => { }, answers: true) is not null && taken == 1, "a file the program wanted back: its answer is not waited for: " + said);
                }
                finally { (FinishedFiles.Held, FinishedFiles.Take, FinishedFiles.Quiet) = (heldWas, takeWas, quietWas); }
                // a kept analysis's files are older than the Run that designs on it, and are shown as well (Ahmed 2027-01-01: the design's tables had nothing to be put with for 74 s)
                File.WriteAllBytes(Path.Combine(folder, "m5.Y_"), whole);
                foreach (var f in Directory.GetFiles(folder, "m5.*")) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-1));
                pack = null;
                using (var early = new EarlyResults(() => true, DateTime.MinValue, model, CsiProgram.Etabs, folder, copy, "S", "M", null, p => pack = p, w => said = w)) early.Shown(TimeSpan.FromSeconds(20));
                Check(pack is not null, "an earlier Run's analysis is shown: " + said);
                // the first results the program has answered for are the Engine's own model, with the combinations as the program has them
                var own = EarlyResults.Build(model, CsiProgram.Etabs, ["Joint Displacements"], null, "M", ["DWal1", "C1"]).Content;
                Check(own["model"]!["combinations"]!.ToJsonString() == "[\"DWal1\",\"C1\"]" && own["manifest"]!["deferred"]!.ToJsonString() == "[\"Joint Displacements\"]" && own["manifest"]!["analysis_run"]!.GetValue<bool>(), own["manifest"]!.ToJsonString());
                var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
                Check(run.Contains("designing: true, kept: true)"), "the Run shows a kept analysis while the program designs");
                File.WriteAllBytes(Path.Combine(folder, "m5.Y_"), [0]); foreach (var f in Directory.GetFiles(folder, "m5.*")) File.SetLastWriteTimeUtc(f, DateTime.UtcNow);
                // nothing usable: said in words, and nothing is shown
                pack = null;
                File.SetLastWriteTimeUtc(Path.Combine(folder, "m5.Y_"), DateTime.UtcNow);
                using (var early = new EarlyResults(() => true, started, model, CsiProgram.Etabs, folder, copy, "S", "M", null, p => pack = p, w => said = w)) Thread.Sleep(300);
                Check(pack is null && said is { Length: > 0 }, "trouble is said, and the results come the usual way: " + said);
            }
            finally { EarlyResults.Every = was; }
        }));

        yield return ("elements that are not worked out: only they are read from the program, selected in one call, and every other one is worked out (Ahmed 2026-12-30)", () => With((folder, fake, _) =>
        {
            Release(Path.Combine(folder, "m5.Y_"), "9", "5-3", "2-1");
            // the program works those three out another way: its rows must be the ones shown
            fake.Changed = (call, e) => call.StartsWith("Frame") && e is "9" or "5-3" || call.StartsWith("Area") && e == "2-1" ? 1.5 : 1;
            var link = new Picking(new WrappedApi(new MemoryEtabs(), new EtabsApi(fake.Model, typeof(ETABSv1.cSolvedSapModel))), fake);
            var w = Writer(folder);
            var served = w.Fast(link, Calls);
            Check(served.Order().SequenceEqual(Calls.Order()), "every call is ready: " + string.Join("; ", w.SolvedNotes));
            var results = Path.Combine(folder, "results");
            var notes = new List<string>();
            var soon = NumericResults.Tables(results, "S", ["Element Forces - Area Shells"], ["Live"], notes)!["Element Forces - Area Shells"]!["rows"]!.AsArray();
            var one = fake.Rows("AreaForceShell", ["Live"], "2-1").Rows.Count;
            Check(soon.Count == 200 - one && notes.Any(n => n.Contains("1 elements are not in it")), $"left out and said until they are read: {soon.Count} rows; {string.Join("; ", notes)}");
            w.Prove(link, first: true); w.Prove(link, first: false);
            Check(w.Solved!.Calls.Order().SequenceEqual(Calls.Order()), "every call stays worked out: " + string.Join("; ", w.SolvedNotes));
            Check(link.Picks == 3, $"each object is selected once: {link.Picks}");
            Check(fake.Asked.Where(a => a.Name == "").All(a => a.Cases.Length == 3) && fake.Asked.Count(a => a.Name == "") == Members.Length, "one call for the selection a table, for every load case");
            foreach (var call in Members)
                foreach (var c in Worked)
                {
                    var off = Worst(folder, fake, call, c, out var worked);
                    Check(off <= 1e-6, $"{call} {c}: {off} ({(worked ? "worked out" : "read")})");
                }
            notes.Clear();
            NumericResults.Tables(results, "S", ["Element Forces - Area Shells"], ["Live"], notes);
            Check(notes.Count == 0, "nothing left to say: " + string.Join("; ", notes));
            // kept with the results: opened again they are the same
            Check(Worst(folder, fake, "FrameForce", "Live", out var again) <= 1e-6 && again, "worked out when it is opened again");
        }));

        // The large building's 39 flat shells of 120,365 were read for each of its 108 load cases, 67 s (fault F105, 2027-01-02).
        yield return ("elements that are not worked out: very flat shells the program gives the same are not read for every load case, one that differs is", () => With((folder, fake, _) =>
        {
            var link = new Picking(new WrappedApi(new MemoryEtabs(), new EtabsApi(fake.Model, typeof(ETABSv1.cSolvedSapModel))), fake);
            var w = Writer(folder);
            w.Fast(link, Calls);
            var results = Path.Combine(folder, "results");
            var shells = NumericResults.Load(results, "AreaForceShell", 0).Texts.First(t => t.Name == "Elm").Values.Distinct().Take(6).ToList();
            var rest = (Dictionary<string, List<string>>)typeof(SolvedResults).GetField("_rest", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(w.Solved!)!;
            foreach (var call in Members.Where(c => c.StartsWith("Area"))) rest[call] = [.. shells];
            fake.Changed = (call, e) => call == "AreaForceShell" && e == shells[2] ? 1.0001 : 1;
            w.Prove(link, first: true); w.Prove(link, first: false);
            Check(w.Solved!.Rest("AreaForceShell").SequenceEqual([shells[2]]), "one stays read: " + string.Join(", ", w.Solved.Rest("AreaForceShell")) + "; " + string.Join("; ", w.SolvedNotes));
            Check(w.Solved.Rest("AreaJointForceShell").Count == 0 && w.SolvedNotes.Any(n => n.StartsWith("AreaJointForceShell: 6 very flat elements worked out as the others", StringComparison.Ordinal)), string.Join("; ", w.SolvedNotes));
            foreach (var c in Worked) Check(Worst(folder, fake, "AreaForceShell", c, out var worked) <= 1e-6, $"AreaForceShell {c} ({(worked ? "worked out" : "read")})");
        }));

        // One-check models O1 and design-engine-8 (2026-12-31): the modes were shown without a joist's and a coupled section's rows.
        yield return ("elements that are not worked out: their modes are read from the program last, one element at a time, every mode", () => With((folder, fake, _) =>
        {
            Release(Path.Combine(folder, "s5.Y_"), "9-1");
            fake.Changed = (call, e) => call.StartsWith("Frame") && e == "9-1" ? 1.5 : 1;
            var link = new Picking(new WrappedApi(new MemoryEtabs(), new EtabsApi(fake.Model, typeof(ETABSv1.cSolvedSapModel))), fake);
            string[] cases = ["DEAD", "LIVE", "PX", "TEMP", "MODAL", "P-DELTA", "MODAL"]; // a second modal case: F8 of the test of 0.5.3, its elements were never read (2027-01-02);
            string[] calls = ["JointDispl", "FrameForce", "FrameJointForce"];
            var results = Path.Combine(folder, "results");
            var w = new NumericResults.Writer(results, "S", cases, _ => { }) { YModel = Path.Combine(folder, "s5.sdb") };
            w.Fast(link, calls); w.Prove(link, true); w.Prove(link, false); w.Probe(link, calls); w.Finish(link, []);
            var at = Array.IndexOf(cases, "MODAL");
            foreach (var call in calls[1..])
            {
                var before = NumericResults.Load(results, call, at);
                Check(before.Rows == fake.Rows(call, ["MODAL"]).Rows.Count - fake.Rows(call, ["MODAL"], "9-1").Rows.Count && w.Solved!.Unproven(call, "MODAL")!.Contains("1 elements are not in it"), $"{call}: left out and said: {before.Rows}");
            }
            var said = w.ProveModes(link);
            Check(said.Count(l => l.Contains("1 elements") && l.EndsWith("every mode.")) == 4, string.Join("; ", said));
            foreach (var call in calls[1..])
            {
                Check(w.Solved!.HasOdd(call, cases.Length - 1), $"{call}: the second modal case's are not read");
                var all = NumericResults.Load(results, call, at);
                var (fields, rows) = fake.Rows(call, ["MODAL"]);
                Check(all.Rows == rows.Count && w.Solved!.Unproven(call, "MODAL") is null, $"{call}: {all.Rows} rows, {rows.Count} of the program's; {w.Solved!.Unproven(call, "MODAL")}");
                foreach (var (name, v) in all.Numbers) // the element's own are 1.5 times what would be worked out
                {
                    var own = rows.Select(r => ETABSv1.SolvedFake.Number(r[Array.IndexOf(fields, name)])).ToList();
                    var big = Math.Max(own.Max(Math.Abs), 1e-9);
                    for (var i = 0; i < own.Count; i++) Check(Math.Abs(v[i] - own[i]) <= 1e-6 * big, $"{call} row {i + 1}, {name}: {v[i]} for {own[i]}");
                }
                // one mode picked by its name has them too
                var second = w.Solved!.Mode(call, "MODAL", 2);
                var step = all.Numbers.First(n => n.Name == "StepNum").Values;
                var of = Enumerable.Range(0, all.Rows).Where(i => step[i] == 2).ToList();
                Check(second.Rows == of.Count && second.Numbers.All(n => of.Select((r, i) => Math.Abs(n.Values[i] - all.Numbers.First(x => x.Name == n.Name).Values[r])).Max() == 0), $"{call}: mode 2 alone, {second.Rows} rows for {of.Count}");
            }
        }, "s5"));

        yield return ("drifts of a load case of several steps, and of every kind of combination with one: each step's own, the largest and the smallest (Ahmed 2026-12-30)", () => With((folder, fake, plain) =>
        {
            // The modes taken as the steps of a static load case: ETABS's own drifts of each mode say what the largest must be.
            var y = Path.Combine(folder, "m5.Y");
            long at;
            using (var r = CsiProMax.ProgramFiles.RunResults.Open(Path.Combine(folder, "m5.EDB"))) at = r.Case("Modal").RecordOffset + 260;
            using (var f = File.OpenWrite(y)) { f.Position = at; f.Write(BitConverter.GetBytes(518)); }
            var w = Writer(folder);
            w.Fast(plain, Calls); w.Prove(plain, true); w.Prove(plain, false); w.Probe(plain, Calls); w.Finish(plain, []);
            var results = Path.Combine(folder, "results");
            static CsiProMax.Model.LoadCombo Of(string name, string type, params (string Case, string SF)[] parts) => new() { Name = name, Lines = [["TYPE", $"\"{type}\""], .. parts.Select(p => new List<string> { "LOADCASE", $"\"{p.Case}\"", "SF", p.SF })] };
            var defs = Combos.Of([Of("LIN", "Linear Add", ("Modal", "1")), Of("TWO", "Linear Add", ("Modal", "2"), ("Dead", "0")), Of("ENV", "Envelope", ("Modal", "1")), Of("ABS", "Absolute Add", ("Modal", "-1")), Of("SRSS", "SRSS", ("Modal", "1")), Of("RANGE", "Range Add", ("Modal", "1")), Of("DEAD", "Linear Add", ("Dead", "1"))]);
            var link = new JointTablesLink(plain) { Silent = c => c == "Modal" };
            var content = new JsonObject { ["manifest"] = new JsonObject { ["left_out_for_time"] = new JsonArray("Joint Drifts") }, ["tables"] = new JsonObject() };
            var lines = JointTables.Make(link, content, results, Calls.ToHashSet()); // no combination is set against the program here: it knows no steps
            var all = link.All("Joint Drifts");
            int F(string n) => all.Fields.ToList().IndexOf(n);
            double N(string v) => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
            var most = all.Rows.Where(r => r[F("OutputCase")] == "Modal").GroupBy(r => r[F("UniqueName")]).ToDictionary(g => g.Key, g => (X: g.Max(r => N(r[F("DriftX")])), Y: g.Max(r => N(r[F("DriftY")]))));
            Check(most.Count > 0, "the program's own drifts of the modes are there");
            foreach (var c in new[] { "Modal", "LIN", "TWO", "ENV", "ABS", "SRSS" })
            {
                var notes = new List<string>(); var served = new List<string>();
                var t = NumericResults.Tables(results, "S", ["Joint Drifts"], [c], notes, served, defs)!["Joint Drifts"]!;
                Check(served.SequenceEqual([c]) && notes.Count == 1 && notes[0].Contains("not proven"), $"{c}: {string.Join(" / ", notes)} {string.Join(" / ", lines)}");
                var rows = t["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).GroupBy(r => r[2]).ToDictionary(g => g.Key, g => g.ToList());
                Check(rows.Count == most.Count && rows.Values.All(r => r.Count == 2 && r[0][4] == "Max" && r[1][4] == "Min"), $"{c}: a largest and a smallest for each of {most.Count} joints");
                foreach (var (joint, m) in most)
                {
                    var by = c == "TWO" ? 2 : 1;
                    var (x, z) = (rows[joint].Max(r => N(r[8])) / by, rows[joint].Max(r => N(r[9])) / by);
                    Check(Math.Abs(x - m.X) <= 0.51e-6 && Math.Abs(z - m.Y) <= 0.51e-6, $"{c} joint {joint}: {x} and {z}, ETABS's largest are {m.X} and {m.Y}");
                }
            }
        }));

        yield return ("elements that are not worked out: when the program does not give them, the whole table is read from it as before (Ahmed 2026-12-30)", () => With((folder, fake, link) =>
        {
            Release(Path.Combine(folder, "m5.Y_"), "9");
            var w = Writer(folder); // this program gives nothing for a selection
            w.Fast(link, Calls); w.Prove(link, first: true); w.Prove(link, first: false);
            Check(!w.Solved!.Calls.Contains("FrameForce") && !w.Solved.Calls.Contains("FrameJointForce") && w.Solved.Calls.Contains("AreaForceShell"), "the frames' come from the program: " + string.Join("; ", w.SolvedNotes));
            var calls = w.Probe(link, Calls);
            w.Finish(link, []);
            Check(calls.Contains("FrameForce") && Worst(folder, fake, "FrameForce", "PX", out var worked) == 0 && !worked, "and are there");
        }));
    }
}
