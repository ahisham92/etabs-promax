using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// Load cases of several steps (a wind of 12 directions, a seismic load of 6) shown step by step, held against ETABS's own tables of the
/// same run, every value of every step (Ahmed 2026-12-31: every result in seconds, every case, step and combination).
/// DIA, solved by ETABS 23.2 on 2026-12-31, is samples/solved-steps.zip (its shells' tables cut to four load cases and steps); CPM_STEPS = a folder of &lt;name&gt;/run (the .EDB and its result files), &lt;name&gt;/tables (ETABS's tables as tab separated text, step by step)
/// and &lt;name&gt;/units.txt ("kN,m": the units of the tables).
/// </summary>
static class SteppedResultsTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    /// <summary>The program's table, the call it comes from, its first value's field, its element's and its joint's or station's.</summary>
    static readonly (string Table, string Call, string First, string Element, string Place, double Half)[] Calls =
    [
        ("Joint Displacements (Including Internal Mesh Joints)", "JointDispl", "Ux", "UniqueName", "", 5.1e-7),
        ("Joint Reactions", "JointReact", "FX", "UniqueName", "", 5.1e-5),
        ("Element Forces - Beams", "FrameForce", "P", "Element", "ElemStation", 5.1e-5),
        ("Element Forces - Columns", "FrameForce", "P", "Element", "ElemStation", 5.1e-5),
        ("Element Forces - Braces", "FrameForce", "P", "Element", "ElemStation", 5.1e-5),
        ("Element Joint Forces - Frame", "FrameJointForce", "F1", "FrameElm", "Joint", 5.1e-5),
        ("Element Forces - Area Shells", "AreaForceShell", "F11", "ShellElm", "Joint", 5.1e-4),
        ("Element Stresses - Area Shells", "AreaStressShell", "S11Top", "ShellElm", "Joint", 5.1e-3),
        ("Element Strains - Area Shells", "AreaStrainShell", "E11Top", "ShellElm", "Joint", 5.1e-7),
        ("Element Joint Forces - Shells", "AreaJointForceShell", "F1", "ShellElm", "Joint", 5.1e-5),
    ];

    /// <summary>The same of SAP2000, whose tables have fields of other names and every digit.</summary>
    static readonly (string Table, string Call, string First, string Element, string Place, double Half)[] SapCalls =
    [
        ("Joint Displacements", "JointDispl", "U1", "Joint", "", 1e-12),
        ("Joint Reactions", "JointReact", "F1", "Joint", "", 1e-9),
        ("Element Forces - Frames", "FrameForce", "P", "FrameElem", "ElemStation", 1e-9),
        ("Element Joint Forces - Frames", "FrameJointForce", "F1", "FrameElem", "Joint", 1e-9),
        ("Element Forces - Area Shells", "AreaForceShell", "F11", "AreaElem", "Joint", 1e-9),
        ("Element Stresses - Area Shells", "AreaStressShell", "S11Top", "AreaElem", "Joint", 1e-7),
        ("Element Strains - Area Shells", "AreaStrainShell", "E11Top", "AreaElem", "Joint", 1e-14),
        ("Element Joint Forces - Areas", "AreaJointForceShell", "F1", "AreaElem", "Joint", 1e-9),
    ];

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("stepped load cases of SAP2000: every value of every step is its own, in every table, with its word for a step (RS7, SAP2000 26.3, 2027-01-01)", () => Sap((tables, model, solved) =>
        {
            var wrong = new List<string>();
            foreach (var t in SapCalls) if (solved.Take(t.Call) is { } not) wrong.Add($"{t.Call}: {not}"); else try { Console.WriteLine("      " + Compare(tables, t, solved)); } catch (Exception e) { wrong.Add(e.Message); }
            // what a run reads: the plain load cases, and the largest and smallest of those of several steps
            var read = new JsonObject(); var own = new Dictionary<string, (List<string> Fields, List<string[]> Rows)>();
            foreach (var name in new[] { "Base Reactions", "Section Cut Forces - Analysis" })
            {
                var lines = File.ReadAllLines(Path.Combine(tables, name + ".txt")).Select(l => l.Split('\t')).ToList();
                var f = lines[0].ToList(); int st = f.IndexOf("StepType"), from = f.IndexOf("StepLabel") + 1;
                lines = lines.Skip(1).Select(l => l.Length < f.Count ? [.. l, .. Enumerable.Repeat("", f.Count - l.Length)] : l).ToList();
                own[name] = (f, lines);
                var rows = lines.Where(r => r[st] != "Step").ToList();
                foreach (var g in lines.Where(r => r[st] == "Step").GroupBy(r => string.Join("|", r.Take(st))))
                    foreach (var (type, pick) in new (string, Func<IEnumerable<double>, double>)[] { ("Max", v => v.Max()), ("Min", v => v.Min()) })
                    {
                        var r = (string[])g.First().Clone(); (r[st], r[st + 1], r[st + 2]) = (type, "", "");
                        for (var i = from; i < r.Length; i++) r[i] = pick(g.Select(x => Number(x[i]))).ToString("R", CultureInfo.InvariantCulture);
                        rows.Add(r);
                    }
                read[name] = new JsonObject { ["name"] = name, ["fields"] = new JsonArray(f.Select(x => (JsonNode)x).ToArray()), ["rows"] = new JsonArray(rows.Select(r => (JsonNode)new JsonArray(r.Select(x => (JsonNode)x).ToArray())).ToArray()) };
            }
            var said = StepRows.Add(model, CsiProgram.Sap2000, solved, read);
            if (said.Count != 1 || !own.Keys.All(n => said[0].Contains(n, StringComparison.Ordinal))) wrong.Add(string.Join(" / ", said));
            foreach (var (name, (f, rows)) in own)
            {
                if (read[name + PackTables.StepSuffix] is not JsonObject t) { wrong.Add($"{name} has no steps"); continue; }
                var g = t["fields"]!.AsArray().Select(x => x!.ToString()).ToList();
                wrong.AddRange(Against(name, f, rows.Where(r => r[f.IndexOf("StepType")] == "Step" && r[f.IndexOf("CaseType")] == "LinMSStat"), g, t["rows"]!.AsArray().Select(r => r!.AsArray().Select(x => x!.ToString()).ToArray())));
            }
            // and with the combinations: one that adds the case to another, and one of the largest and smallest of two
            foreach (var (name, data) in EarlyResults.Tables(model, CsiProgram.Sap2000, solved.ModelFile, []).Concat(EarlyResults.Cuts(solved, model, CsiProgram.Sap2000, [])).Where(t => own.ContainsKey(t.Name)))
                wrong.AddRange(Against(name, own[name].Fields, own[name].Rows.Where(r => r[own[name].Fields.IndexOf("CaseType")] == "Combination" && r[own[name].Fields.IndexOf("OutputCase")].StartsWith("MS", StringComparison.Ordinal)), [.. data.Fields], data.Rows.Where(r => r[data.Fields.ToList().IndexOf("OutputCase")] is "MSADD" or "MSENV")));
            Check(wrong.Count == 0, string.Join("\n        ", wrong));
        }));
        yield return ("stepped load cases: every joint, frame and shell value of every step is the program's own (CPM_STEPS)", () => Each((edb, tables, model, solved) =>
        {
            var wrong = new List<string>(); // every table is held against the program's, also after one that is not the same
            foreach (var t in Calls) try { Console.WriteLine("      " + Compare(tables, t, solved)); } catch (Exception e) { wrong.Add(e.Message); }
            Check(wrong.Count == 0, string.Join("\n      ", wrong));
        }));
        yield return ("mesh tables: ETABS's list of the joints of its mesh is made from the Run's own files, row by row (fault F105, 2027-01-02)", () => Each((edb, tables, model, solved) =>
        {
            TableData? T(string n) => File.Exists(Path.Combine(tables, n + ".txt")) && File.ReadAllLines(Path.Combine(tables, n + ".txt")).Select(l => l.Split('\t')).ToList() is var l ? new TableData(l[0], [.. l.Skip(1)]) : null;
            if (T(MeshTables.Joints) is not { } theirs || T("Area Assignments - Summary") is not { } areas || T("Frame Assignments - Summary") is not { } frames) return;
            // the centres of mass get new names in every run, and this table is of another: they are found by their place
            var m = solved.Members;
            string Place(double x, double y, double z) => FormattableString.Invariant($"{Math.Round(x, 2) + 0.0:F2} {Math.Round(y, 2) + 0.0:F2} {Math.Round(z, 2) + 0.0:F2}");
            string Own(int j) => Place(m.Xyz[3 * j] * solved.LengthScale, m.Xyz[3 * j + 1] * solved.LengthScale, m.Xyz[3 * j + 2] * solved.LengthScale);
            string At(string[] r) => Place(Number(r[5]), Number(r[6]), Number(r[7]));
            var same = theirs.Rows.Select(r => r[1] + " " + At(r)).ToHashSet(); var ours0 = m.JointNames.Select((n, j) => n.Trim() + " " + Own(j)).ToHashSet();
            var free = Enumerable.Range(0, m.JointNames.Count).Where(j => !same.Contains(m.JointNames[j].Trim() + " " + Own(j))).GroupBy(Own).ToDictionary(g => g.Key, g => new Queue<string>(g.Select(j => m.JointNames[j].Trim())));
            foreach (var r in theirs.Rows.Where(r => !ours0.Contains(r[1] + " " + At(r))).ToList()) if (free.TryGetValue(At(r), out var names) && names.Count > 0) { var to = names.Dequeue(); if (r[4] == r[1]) r[4] = to; r[1] = to; }
            Check(free.Values.All(q => q.Count == 0), "no place in the table: " + string.Join("; ", free.Where(q => q.Value.Count > 0).Select(q => q.Key + " " + string.Join(",", q.Value))));
            var own = new TableData(["Story", "Label", "UniqueName"], [.. theirs.Rows.Where(r => r[2] == "Joint").Select(r => new[] { r[0], r[3], r[1] })]);
            var levels = theirs.Rows.Where(r => r[2] == "Joint").GroupBy(r => r[0]).Select(g => (g.Key, g.Max(r => Number(r[7])))).ToList();
            var made = solved.Mesh(levels, areas, frames, own, model.Info().Length, out var why) ?? throw new Exception(why);
            var ours = made[MeshTables.Joints];
            Check(ours.Fields.SequenceEqual(theirs.Fields), string.Join(",", ours.Fields));
            var off = ours.Rows.Select(r => string.Join(" ", r)).Except(theirs.Rows.Select(r => string.Join(" ", r))).ToList();
            var left = theirs.Rows.Select(r => string.Join(" ", r)).Except(ours.Rows.Select(r => string.Join(" ", r))).ToList();
            Check(off.Count == 0 && left.Count == 0 && ours.Rows.Count == theirs.Rows.Count, $"{off.Count} of {ours.Rows.Count} rows are not ETABS's: {string.Join("; ", off.Take(5))}; not made: {string.Join("; ", left.Take(5))}");
            Check(made[MeshTables.Areas].Rows.Count == solved.Members.Shells.Count && made[MeshTables.Frames].Rows.Count == solved.Members.Frames.Count + solved.Members.Ties.Count, "an element without a row");
        }));

        yield return ("stepped load cases: base reactions, piers, walls, stories and drifts of every step are the program's own (CPM_STEPS)", () => Each((edb, tables, model, solved) =>
        {
            var steps = new Dictionary<string, List<string[]>>();
            var early = EarlyResults.Tables(model, CsiProgram.Etabs, edb, [], steps, combine: false);
            foreach (var (name, data) in early.Concat(StepRows.Extra.Select(e => (e.Key, new TableData(e.Value, steps.GetValueOrDefault(e.Key) ?? [])))).Concat(EarlyResults.Cuts(solved, model, CsiProgram.Etabs, [], null, steps, combine: false)))
                if (data.Fields.Contains("StepType") && File.Exists(Path.Combine(tables, name + ".txt"))) Console.WriteLine("      " + Rows(tables, name, new(data.Fields, steps.GetValueOrDefault(name) ?? [])));
        }));
        yield return ("results worked out at once: a load case of several steps is shown a step at a time as well, each step by its number, beside its largest and smallest (Ahmed 2026-12-31)", () => Each((edb, tables, model, solved) =>
        {
            var results = _results;
            var names = model.Model.LoadCases.Select(c => c.Name).ToList(); var plain = names.First(c => solved.Has("JointDispl", c) && solved.StepsOfCase(c) <= 1 && !solved.IsModes(c));
            File.WriteAllText(Path.Combine(results, "index.json"), new JsonObject { ["stamp"] = "S", ["cases"] = new JsonArray(names.Select(c => (JsonNode)c).ToArray()), ["calls"] = new JsonArray(solved.Calls.Select(c => (JsonNode)c).ToArray()), ["complete"] = false }.ToJsonString());
            solved.Save();
            var stepped = names.Where(c => solved.StepsOfCase(c) > 1).ToList();
            Check(stepped.Count > 0, "the model has a load case of several steps");
            foreach (var (call, table) in new[] { ("JointDispl", "Joint Displacements"), ("JointReact", "Joint Reactions"), ("FrameForce", "Element Forces - Beams"), ("AreaForceShell", "Element Forces - Area Shells") })
                foreach (var c in stepped)
                {
                    var n = solved.StepsOfCase(c);
                    Check(NumericResults.StepsIn(results, [c, plain], [table]) is var told && told.Count == 1 && told[c]!["at"]!.AsArray().Count == n && told[c]!["by"]!.GetValue<string>() == "Step", $"{table}: {told.ToJsonString()}");
                    var both = solved.Rows(call, c);
                    var type = both.Texts.First(t => t.Name == "StepType").Values;
                    var steps = Enumerable.Range(1, n).Select(s => solved.Step(call, c, s)).ToList();
                    Check(steps.Select((s, i) => s.Rows * 2 == both.Rows && s.Numbers.First(x => x.Name == "StepNum").Values.All(v => v == i + 1)).All(x => x), $"{call} {c}: each step's rows");
                    foreach (var field in SolvedResults.Fields[call].Names.Take(SolvedResults.Fields[call].Worked))
                    {
                        double[] V(NumericResults.Read r) => r.Numbers.First(x => x.Name == field).Values;
                        // element by element: the largest over the steps are the rows the program itself gave as "Max"
                        double Sum(IEnumerable<double> v) => v.Sum();
                        var most = Enumerable.Range(0, steps[0].Rows).Select(i => steps.Max(s => V(s)[i])).ToList();
                        var least = Enumerable.Range(0, steps[0].Rows).Select(i => steps.Min(s => V(s)[i])).ToList();
                        double[] Of(string t) => Enumerable.Range(0, both.Rows).Where(i => type[i] == t).Select(i => V(both)[i]).ToArray();
                        var big = Math.Max(1e-12, V(both).Max(Math.Abs));
                        Check(Math.Abs(Sum(most) - Sum(Of("Max"))) <= 1e-9 * big * both.Rows && Math.Abs(Sum(least) - Sum(Of("Min"))) <= 1e-9 * big * both.Rows, $"{call} {c} {field}");
                    }
                    var notes = new List<string>(); var served = new List<string>();
                    var t = NumericResults.Tables(results, "S", [table], [$"{c} \u00B7 Step 2"], notes, served)![table]!;
                    var f = t["fields"]!.AsArray().Select(x => x!.GetValue<string>()).ToList();
                    var rows = t["rows"]!.AsArray();
                    Check(served.Count == 1 && rows.Count == steps[1].Rows && rows.All(r => r![f.IndexOf("OutputCase")]!.GetValue<string>() == c && r[f.IndexOf("StepNum")]!.GetValue<string>() == "2" && r[f.IndexOf("StepType")]!.GetValue<string>() == "Step By Step"), $"{table}: {rows.Count} rows, {string.Join("; ", notes)}");
                    Check(NumericResults.Tables(results, "S", [table], [$"{c} \u00B7 Step {n + 1}"], notes = [], served = [])![table]!["rows"]!.AsArray().Count == 0 && served.Count == 0 && notes.Count == 1, "no step after the last");
                }
        }));
        yield return ("stepped load cases: the drifts and displacements of combinations, an envelope of cases of several steps too, are the program's own (2027-01-01)", () => Each((edb, tables, model, solved) =>
        {
            // ETABS's own rows of DIA's two combinations, ADD and ENV, from the same run as the sample
            var own = File.ReadAllText(Path.Combine(SourceText.Root(), "tests/fixtures/steps-combinations.txt")).Replace("\r", "", StringComparison.Ordinal).Split("# ", StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Split('\n')).ToDictionary(t => t[0], t => t.Skip(1).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList());
            var made = EarlyResults.Tables(model, CsiProgram.Etabs, edb, []).ToDictionary(t => t.Name, t => t.Data);
            foreach (var name in new[] { "Story Drifts", "Story Max Over Avg Drifts", "Diaphragm Max Over Avg Drifts", "Story Max Over Avg Displacements" })
            {
                var lines = own[name];
                List<string> f = [.. lines[0]], g = [.. made[name].Fields];
                string[] keys = name.StartsWith("Diaphragm", StringComparison.Ordinal) ? ["Story", "OutputCase", "StepType", "Item"] : ["Story", "OutputCase", "StepType", "Direction"];
                static string Key(string[] r, List<string> of, string[] keys) => string.Join("|", keys.Select(k => of.IndexOf(k) is >= 0 and var i && i < r.Length ? r[i] : ""));
                var theirs = lines.Skip(1).Where(r => r[f.IndexOf("CaseType")] == "Combination").ToDictionary(r => Key(r, f, keys));
                var ours = made[name].Rows.Where(r => r[g.IndexOf("CaseType")] == "Combination").ToDictionary(r => Key(r, g, keys));
                Check(theirs.Count > 0 && theirs.Keys.ToHashSet().SetEquals(ours.Keys), $"{name}: {theirs.Count} rows of combinations, {ours.Count} made");
                foreach (var (key, r) in theirs)
                    foreach (var v in new[] { "Drift", "Max Drift", "Avg Drift", "Maximum", "Average" }.Where(f.Contains))
                        Check(Math.Abs(Number(r[f.IndexOf(v)]) - Number(ours[key][g.IndexOf(v)])) <= 1.1e-6, $"{name} {key} {v}: {r[f.IndexOf(v)]}, made {ours[key][g.IndexOf(v)]}");
            }
        }));
        yield return ("stepped load cases: a run puts every step beside its tables when their own rows are the ones made, and leaves out a table that is another", () => Each((edb, tables, model, solved) =>
        {
            // what a run reads: the plain load cases, and the largest and smallest of those of several steps
            var read = new JsonObject();
            string[] four = ["Base Reactions", "Pier Forces", "Integrated Wall Reactions", "Story Forces"];
            // ETABS was asked for each step here, so it has no largest and smallest drifts of a load case: a run asks for those, which are of each joint's own first
            var drifts = EarlyResults.Tables(model, CsiProgram.Etabs, edb, [], combine: false).ToDictionary(t => t.Name, t => t.Data);
            foreach (var name in four.Concat([.. StepRows.Extra.Keys, "Story Max Over Avg Displacements", "Diaphragm Max Over Avg Drifts", "Story Drifts", "Story Max Over Avg Drifts", "Diaphragm Center Of Mass Displacements"]))
            {
                var lines = File.ReadAllLines(Path.Combine(tables, name + ".txt")).Select(l => l.Split('\t')).ToList();
                var f = lines[0].ToList();
                lines = lines.Skip(1).Select(l => l.Length < f.Count ? [.. l, .. Enumerable.Repeat("", f.Count - l.Length)] : l).ToList();
                int st = f.IndexOf("StepType"), sn = f.IndexOf("StepNumber"), from = f.FindIndex(sn + 1, n => n != "Location");
                if (name.StartsWith("Diaphragm Center", StringComparison.Ordinal)) Renamed(solved, f, lines);
                var rows = lines.Where(r => r[st] == "").ToList();
                foreach (var g in lines.Where(r => r[st] != "").GroupBy(r => string.Join("|", r.Take(from).Where((_, i) => i != sn))))
                    foreach (var (type, pick) in new (string, Func<IEnumerable<double>, double>)[] { ("Max", v => v.Max()), ("Min", v => v.Min()) })
                    {
                        if (!four.Contains(name) && !name.StartsWith("Diaphragm Center", StringComparison.Ordinal)) continue;
                        var r = (string[])g.First().Clone(); (r[st], r[sn]) = (type, "");
                        for (var i = from; i < r.Length; i++) r[i] = pick(g.Select(x => Number(x[i]))).ToString("G10", CultureInfo.InvariantCulture);
                        rows.Add(r);
                    }
                if (!four.Contains(name) && drifts.TryGetValue(name, out var made))
                {
                    var g = made.Fields.ToList();
                    rows.AddRange(made.Rows.Where(r => r[g.IndexOf("StepType")] is "Max" or "Min").Select(r => f.Select(x => g.IndexOf(x) is >= 0 and var k ? r[k] : "").ToArray()));
                }
                read[name] = new JsonObject { ["name"] = name, ["fields"] = new JsonArray(f.Select(x => (JsonNode)x).ToArray()), ["rows"] = new JsonArray(rows.Select(r => (JsonNode)new JsonArray(r.Select(x => (JsonNode)x).ToArray())).ToArray()) };
            }
            var names = read.Select(t => t.Key).ToList();
            var other = (JsonObject)read.DeepClone();
            var said = StepRows.Add(model, CsiProgram.Etabs, solved, read);
            Check(said.Count == 1 && names.All(n => said[0].Contains(n, StringComparison.Ordinal)), string.Join(" / ", said));
            foreach (var n in names)
            {
                var t = (JsonObject)read[n + PackTables.StepSuffix]!;
                Console.WriteLine("      " + Rows(tables, n, new([.. t["fields"]!.AsArray().Select(x => x!.ToString())], t["rows"]!.AsArray().Select(r => r!.AsArray().Select(x => x!.ToString()).ToArray()).ToList()), steps: true, solved));
            }
            // and the viewer has each step as a case of its own, as in a pack of a run that asked for no largest and smallest
            foreach (var n in drifts.Keys.Where(n => !four.Contains(n) && read[n] is JsonObject))
            {
                var at = read[n]!["fields"]!.AsArray().Select(x => x!.ToString()).ToList().IndexOf("StepType");
                var all = read[n]!["rows"]!.AsArray();
                for (var i = all.Count - 1; i >= 0; i--) if (all[i]![at]!.ToString() is "Max" or "Min") all.RemoveAt(i);
            }
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            string Part(string from, string to) { int a = html.IndexOf(from, StringComparison.Ordinal), b = a < 0 ? -1 : html.IndexOf(to, a, StringComparison.Ordinal); Check(b > a, $"the viewer has {from}"); return html[a..b] + "\n"; }
            var json = Path.Combine(Path.GetDirectoryName(edb)!, "steps.json"); File.WriteAllText(json, read.ToJsonString());
            var script = "let P, drifts = new Map(), disp = new Map(), pointXyz = new Map(); const unit = 'm', fmt = String, later = {modes: new Set(), at: new Map()}, res = {}, tol = () => 1e-3, envOf = k => ({base: k}), etrUnits = () => ({f: 'kN', l: 'm'}), displUnit = () => ({label: 'm', show: v => v}), meshPts = new Map();\n"
                + "const stories = [{name: 'Base', elevation: 0}, {name: 'Story1', elevation: 3.5, height: 3.5}, {name: 'Story2', elevation: 7, height: 3.5}, {name: 'Story3', elevation: 10.5, height: 3.5}];\n"
                + Part("const isNum =", "\n") + Part("const norm = s =>", "\n") + Part("function col(fields", "\n") + Part("const caseCol =", "const objWords") + Part("let caseSteps = new Set()", "// The Engine names its objects") + Part("function readDrifts()", "const resCasesRead")
                + Part("const casePart =", "\n") + Part("let wallReacts", "function etrReactions()") + Part("const etrWallForceTables", "\n") + Part("const etrStoryTypes", "function etrStoryResponse()");
            if (SpectrumFormCurveTests.Node(script + File.ReadAllText(Path.Combine(SourceText.Root(), "tests/fixtures/steps-check.js")), json) is { } wrong) Check(wrong.Length == 0, wrong);
            // one value of the program's that is another: that table alone has no steps, and it is said
            var pier = (JsonArray)other["Pier Forces"]!["rows"]![0]!;
            pier[^1] = "12345";
            said = StepRows.Add(model, CsiProgram.Etabs, solved, other);
            Check(!other.ContainsKey("Pier Forces" + PackTables.StepSuffix) && other.ContainsKey("Story Forces" + PackTables.StepSuffix) && said.Any(l => l.Contains("not shown in Pier Forces", StringComparison.Ordinal)), string.Join(" / ", said));
        }));
    }

    /// <summary>The centres of mass get new names in every run: the program's rows with the names of the run whose files these are.</summary>
    static void Renamed(SolvedResults solved, List<string> f, List<string[]> rows)
    {
        var m = solved.Members;
        foreach (var r in rows)
            for (var j = 0; j < m.JointNames.Count; j++)
                if (new[] { "X", "Y", "Z" }.Select((n, k) => Math.Abs(Number(r[f.IndexOf(n)]) - m.Xyz[3 * j + k] * solved.LengthScale)).Max() < 6e-5 && !m.JointNames[j].StartsWith('~')) { r[f.IndexOf("Point")] = m.JointNames[j].Trim(); break; }
    }

    /// <summary>A table's rows of single steps against the program's: every value either writes as a number within the last digit the program shows, every word the same.</summary>
    static string Rows(string tables, string name, TableData mine, bool steps = false, SolvedResults? solved = null)
    {
        var lines = File.ReadAllLines(Path.Combine(tables, name + ".txt")).Select(l => l.Split('\t')).ToList();
        List<string> f = [.. lines[0]], g = [.. mine.Fields];
        lines = lines.Select(l => l.Length < f.Count ? [.. l, .. Enumerable.Repeat("", f.Count - l.Length)] : l).ToList();
        if (solved is not null && name.StartsWith("Diaphragm Center", StringComparison.Ordinal)) Renamed(solved, f, lines.Skip(1).ToList());
        int at = f.IndexOf("StepType"), my = g.IndexOf("StepType");
        // what names a row: its words, and the step
        string[] names = ["Story", "Pier", "Spandrel", "WallBay", "UniqueName", "Label", "Diaphragm", "OutputCase", "CaseType", "StepNumber", "Direction", "Item", "Location"];
        var keys = names.Where(n => f.Contains(n) && g.Contains(n) && !(n == "Label" && name is "Story Drifts" or "Diaphragm Max Over Avg Drifts")).ToList();
        string Key(string[] r, List<string> of) => string.Join("|", keys.Select(k => r[of.IndexOf(k)]));
        var theirs = lines.Skip(1).Where(r => r[at] == "Step By Step" || !steps && StepRows.Extra.ContainsKey(name) && r[f.IndexOf("CaseType")] == "LinStatic").ToList();
        if (mine.Rows.FirstOrDefault(r => r.Length != g.Count) is { } bad) throw new Exception($"{name}: {bad.Length} cells for {g.Count} fields: {string.Join("|", bad)}");
        var ours = mine.Rows.Where(r => r[my] == "Step By Step" || !steps && StepRows.Extra.ContainsKey(name)).GroupBy(r => Key(r, g)).ToDictionary(x => x.Key, x => x.First());
        var shared = f.Where(n => g.Contains(n) && !keys.Contains(n) && n != "StepType").ToList();
        int values = 0, off = 0, absent = 0; var odd = new List<string>();
        foreach (var r in theirs)
        {
            if (!ours.Remove(Key(r, f), out var m)) { if (absent++ < 4) odd.Add("only the program's: " + string.Join("|", r)); continue; }
            foreach (var n in shared)
            {
                string a = m[g.IndexOf(n)], b = r[f.IndexOf(n)];
                values++;
                if (a == b || double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= Last(b)) continue;
                if (off++ < 40) odd.Add($"{Key(r, f)} {n}: {a}, the program gave {b}");
            }
        }
        foreach (var k in ours.Keys.Take(4)) odd.Add("only ours: " + k);
        if (theirs.Count == 0 || off + absent + ours.Count > 0) throw new Exception($"{name}: {theirs.Count} rows, {off} values differ, {absent} rows only the program's, {ours.Count} only ours{string.Concat(odd.Take(12).Select(o => "\n          " + o))}");
        return $"{name}: {theirs.Count} rows of steps, {values} values of {string.Join(", ", shared)}, {off} differ, {absent} only the program's, {ours.Count} only ours{string.Concat(odd.Select(o => "\n          " + o))}";
    }

    /// <summary>One and a tenth of the last digit a number is written with.</summary>
    static double Last(string s)
    {
        int e = s.IndexOfAny(['E', 'e']), dot = s.IndexOf('.');
        var digits = dot < 0 ? 0 : (e < 0 ? s.Length : e) - dot - 1;
        var power = e < 0 ? 0 : int.Parse(s[(e + 1)..], CultureInfo.InvariantCulture);
        return 1.1 * Math.Pow(10, power - (e < 0 ? digits : digits));
    }

    /// <summary>SAP2000's rows against the ones made: every one there, every word the same, every value to the digits the made ones are written with.</summary>
    static List<string> Against(string name, List<string> f, IEnumerable<string[]> theirs, List<string> g, IEnumerable<string[]> made)
    {
        string[] keys = [.. new[] { "SectionCut", "OutputCase", "StepType", "StepNum" }.Where(k => f.Contains(k) && g.Contains(k))];
        string Key(string[] r, List<string> of) => string.Join("|", keys.Select(k => r[of.IndexOf(k)]));
        var ours = made.ToDictionary(r => Key(r, g)); var odd = new List<string>(); int rows = 0, values = 0;
        foreach (var r in theirs)
        {
            rows++;
            if (!ours.Remove(Key(r, f), out var m)) { odd.Add($"{name}: only SAP2000's {Key(r, f)}"); continue; }
            foreach (var n in g.Where(n => f.Contains(n) && !keys.Contains(n)))
            {
                string a = m[g.IndexOf(n)], b = r[f.IndexOf(n)]; values++;
                if (a == b || double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= Math.Max(1e-9, StepRows.LastDigit(a) + 2e-6 * Math.Abs(y))) continue;
                odd.Add($"{name} {Key(r, f)} {n}: {a}, SAP2000 gave {b}");
            }
        }
        odd.AddRange(ours.Keys.Select(k => $"{name}: only ours {k}"));
        if (rows == 0) odd.Add(name + ": nothing to compare");
        Console.WriteLine($"      {name}: {rows} rows, {values} values, {odd.Count} differ");
        return odd.Count > 12 ? [.. odd.Take(12), $"... {odd.Count}"] : odd;
    }

    /// <summary>RS7, our own small model of SAP2000 26.3: two multi-step static load cases of four steps and two, and two combinations of them.</summary>
    static void Sap(Action<string, OfflineEtabs, SolvedResults> run)
    {
        var here = Path.Combine(Path.GetTempPath(), "cpm-stepped-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-sap-steps.zip"), here);
            var file = Path.Combine(here, "run", "RS7.sdb");
            var model = new OfflineEtabs(CsiProMax.ProgramFiles.SdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(File.ReadAllBytes(file))));
            model.ShowIn(new() { Force = "kN", Length = "m" });
            var solved = SolvedResults.Early(file, Directory.CreateDirectory(Path.Combine(here, "results")).FullName, SolvedResults.CasesOf(model.Model), model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf), "kN", "m", out var why) ?? throw new Exception(why);
            solved.Give(model.Model);
            Check(solved.StepsOfCase("MS1") == 4 && solved.StepsOfCase("MS2") == 2, "MS1 has four steps and MS2 two");
            run(Path.Combine(here, "tables"), model, solved);
        }
        finally { try { if (Directory.Exists(here)) Directory.Delete(here, true); } catch (IOException) { } }
    }

    private static string _results = "";

    static void Each(Action<string, string, OfflineEtabs, SolvedResults> run)
    {
        var here = Path.Combine(Path.GetTempPath(), "cpm-stepped-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var root = Environment.GetEnvironmentVariable("CPM_STEPS");
            if (root is not { Length: > 0 }) System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-steps.zip"), Path.Combine(root = here, "DIA"));
            foreach (var folder in Directory.GetDirectories(root).Order(StringComparer.Ordinal)) One(folder, run);
        }
        finally { try { if (Directory.Exists(here)) Directory.Delete(here, true); } catch (IOException) { } }
    }

    static void One(string folder, Action<string, string, OfflineEtabs, SolvedResults> run)
    {
        {
            var edb = Directory.GetFiles(Path.Combine(folder, "run"), "*.EDB").Single();
            var results = Path.Combine(Path.GetTempPath(), "cpm-steps-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(results); _results = results;
            try
            {
                var model = new FileInfo(edb).Length < 100 ? new OfflineEtabs(OfflineEtabs.Load(Path.ChangeExtension(edb, ".e2k"))) : new OfflineEtabs(CsiProMax.ProgramFiles.EdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(File.ReadAllBytes(edb))));
                if (Path.Combine(folder, "units.txt") is var other && File.Exists(other)) { var u = File.ReadAllText(other).Trim().Split(','); model.ShowIn(new() { Force = u[0], Length = u[1] }); }
                var cases = model.Model.LoadCases.Select(c => c.Name).ToList();
                var units = model.Info();
                var solved = SolvedResults.Early(edb, results, cases, model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf), units.Force, units.Length, out var why) ?? throw new Exception(why);
                solved.Give(model.Model);
                foreach (var call in Calls.Select(c => c.Call).Distinct()) if (solved.Take(call) is { } not) throw new Exception($"{call}: {not}");
                Check(cases.Any(c => solved.StepsOfCase(c) > 1) || Environment.GetEnvironmentVariable("CPM_STEPS_PLAIN") is not null, "a load case of several steps");
                run(edb, Path.Combine(folder, "tables"), model, solved);
            }
            finally { try { Directory.Delete(results, true); } catch (IOException) { } }
        }
    }

    internal static double Number(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : throw new FormatException($"\"{s}\" is not a number");

    static string Compare(string tables, (string Table, string Call, string First, string Element, string Place, double Half) t, SolvedResults solved)
    {
        var lines = File.ReadAllLines(Path.Combine(tables, t.Table + ".txt")).Select(l => l.Split('\t')).ToList();
        var f = lines[0].ToList();
        int first = f.IndexOf(t.First), element = f.IndexOf(t.Element), place = t.Place.Length > 0 ? f.IndexOf(t.Place) : -1, at = f.IndexOf("OutputCase"), number = Math.Max(f.IndexOf("StepNumber"), f.IndexOf("StepNum"));
        // the centres of mass get new names in every run: a joint whose place is another in the program's list is found by its place
        var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
        if (t.Call == "JointDispl" && File.Exists(Path.Combine(tables, "Objects and Elements - Joints.txt")))
        {
            var m = solved.Members;
            string At(double x, double y, double z) => FormattableString.Invariant($"{Math.Round(x, 2) + 0.0:F2} {Math.Round(y, 2) + 0.0:F2} {Math.Round(z, 2) + 0.0:F2}");
            var ours = Enumerable.Range(0, m.JointNames.Count).Select(j => (Name: m.JointNames[j].Trim(), At: At(m.Xyz[3 * j] * solved.LengthScale, m.Xyz[3 * j + 1] * solved.LengthScale, m.Xyz[3 * j + 2] * solved.LengthScale))).ToList();
            var own = ours.ToDictionary(j => j.Name, j => j.At);
            foreach (var r in File.ReadAllLines(Path.Combine(tables, "Objects and Elements - Joints.txt")).Skip(1).Select(l => l.Split('\t')))
                if (At(Number(r[5]), Number(r[6]), Number(r[7])) is var place2 && own.GetValueOrDefault(r[1]) != place2 && ours.FirstOrDefault(j => j.At == place2 && !j.Name.StartsWith('~')).Name is { } name) renamed[r[1]] = name;
        }
        int values = 0, off = 0, rows = 0, absent = 0;
        double worst = 0;
        var odd = new List<string>();
        foreach (var of in lines.Skip(1).Where(r => solved.StepsOfCase(r[at]) > 1 || Environment.GetEnvironmentVariable("CPM_STEPS_PLAIN") is not null && r[f.IndexOf("CaseType")] == "LinStatic").GroupBy(r => (Case: r[at], Step: number >= 0 && r[number].Length > 0 ? int.Parse(r[number], CultureInfo.InvariantCulture) : 0)))
        {
            var mine = of.Key.Step == 0 ? solved.Rows(t.Call, of.Key.Case) : solved.Step(t.Call, of.Key.Case, of.Key.Step);
            var elm = mine.Texts.First(x => x.Name == "Elm").Values;
            // ETABS's shell tables have no angles and an order of their own; the other tables name the same values their own way, in our order
            var names = SolvedResults.Fields[t.Call].Names;
            if (names.Length > 6) names = [.. f.Skip(first).Select(n => n.Replace("MaxVAvg", "MaxAvg", StringComparison.Ordinal))];
            var v = names.Select(n => mine.Numbers.First(x => x.Name == n).Values).ToArray();
            var by = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            for (var i = 0; i < mine.Rows; i++) { if (!by.TryGetValue(elm[i].Trim(), out var l)) by[elm[i].Trim()] = l = []; l.Add(i); }
            var point = mine.Texts.FirstOrDefault(x => x.Name == "PointElm").Values; var station = mine.Numbers.FirstOrDefault(x => x.Name == "ElmSta").Values;
            var most = v.Select(x => x.Length == 0 ? 0 : x.Max(Math.Abs)).ToArray();
            foreach (var r in of)
            {
                var at2 = by.GetValueOrDefault((r[element].Length > 0 ? r[element] : r[element - 1]) is var named && renamed.TryGetValue(named, out var now) ? now : named)?.FirstOrDefault(i => place < 0 || (point is not null ? point[i].Trim() == r[place] : Math.Abs(station![i] - Number(r[place])) < 6e-5), -1) ?? -1;
                if (at2 < 0 && r[^1] is "Before" or "After") continue; // the stations under a point load come with the program's own rows
                if (at2 < 0) { if (absent++ < 3) odd.Add($"only the program's: {string.Join("|", r.Take(first))}"); continue; }
                rows++;
                for (var k = 0; k < names.Length && first + k < r.Length && double.TryParse(r[first + k], NumberStyles.Float, CultureInfo.InvariantCulture, out var theirs); k++)
                {
                    values++;
                    var d = Math.Abs(v[k][at2] - theirs);
                    if (d <= t.Half + 1e-6 * most[k]) continue;
                    worst = Math.Max(worst, d / Math.Max(1e-12, most[k]));
                    if (off++ < (Environment.GetEnvironmentVariable("CPM_STEPS_ALL") is not null ? 60 : 6)) odd.Add($"{string.Join("|", r.Take(first))} {f[first + k]}: {v[k][at2].ToString("G8", CultureInfo.InvariantCulture)}, the program gave {r[first + k]}");
                }
            }
        }
        if (rows == 0 || off + absent > 0) throw new Exception($"{t.Table}: {rows} rows, {off} values differ, {absent} rows only the program's{string.Concat(odd.Select(o => "\n          " + o))}");
        return $"{t.Table}: {rows} rows, {values} values, {off} differ (most {worst:0.0E+0} of the largest), {absent} only the program's{string.Concat(odd.Select(o => "\n          " + o))}";
    }
}
