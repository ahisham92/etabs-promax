using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// The frame stresses of a large SAP2000 model made from its frame forces (Ahmed 2026-12-31: "Find a way ... don't push to me
/// your gaps"): learnt from the program's rows of a load case or two, checked on another, shown for every load case. With
/// CPM_FRAME_STRESSES=folder (the results folder's FrameForce of two load cases, and "stresses.tsv" with SAP2000's own rows of them) on a real model too.
/// </summary>
static class FrameStressesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static CultureInfo Inv => CultureInfo.InvariantCulture;
    static readonly string[] Fields = ["Frame", "Station", "OutputCase", "CaseType", "Point", "X2", "X3", "S11", "S12", "S13", "SMax", "SMin", "SVM",
        "IsS11Max", "IsS12Max", "IsS13Max", "IsSMaxMax", "IsSMinMax", "IsSVMMax", "IsS11Min", "IsS12Min", "IsS13Min", "IsSMaxMin", "IsSMinMin", "IsSVMMin", "FrameElem", "ElemStation"];
    static readonly string[] F6 = ["P", "V2", "V3", "T", "M2", "M3"];

    /// <summary>A program with frames B1 to B3 (one section), C1 (a general section, S11 only) and a tendon T1 that is not in its list of frames.</summary>
    sealed class Sap(ICsiLink inner) : TesterBugTests.Forward(inner), ICsiLink
    {
        internal readonly List<string> Asked = [];
        internal Func<string, string, string, string> Changed = (_, _, v) => v;
        internal readonly Dictionary<string, double[][]> Forces = [];
        internal static readonly (string Frame, double Station)[] Places = [("B1", 0), ("B1", 2.5), ("B2", 0), ("B2", 1), ("B2", 1), ("B2", 2.35714285714), ("B2", 3), ("B3", 0), ("B3", 4), ("C1", 0), ("C1", 3), ("T1", 0), ("T1", 7)];
        public override CsiProgram Program => CsiProgram.Sap2000;
        /// <summary>The frames each group held its rows were asked for, and whether the program gives rows by a group.</summary>
        internal readonly List<string> ByGroup = [];
        internal bool Groups, Listed;
        public TableData? ReadTableOf(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos, IReadOnlyCollection<string> frames)
        {
            ByGroup.Add(string.Join(",", frames.Order(StringComparer.Ordinal)));
            return Groups && ReadTable(key, cases, combos) is var all ? new(all.Fields, all.Rows.Where(r => frames.Contains(r[0])).ToList()) : null;
        }
        public override IReadOnlyList<FrameRow> Frames() => [.. new[] { ("B1", "B"), ("B2", "B"), ("B3", "B"), ("C1", "C"), ("T1", "T") }.Where(f => Listed || f.Item1 != "T1").Select(f => new FrameRow(f.Item1, f.Item2, "", "beam", 0, 0, 0, 1, 0, 0))];
        public override IReadOnlyList<TableName> Tables() => [new(Pack.Stresses, Pack.Stresses, false, 0)];
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
        {
            var name = (cases ?? []).Concat(combos ?? []).Single();
            Asked.Add(name);
            return new(name is "ENV" or "SPEC" or "RS" ? [.. Fields, "StepType"] : Fields, Rows(name, combos is { Count: > 0 } ? "Combination" : "LinStatic").Select(r => name == "RS" ? [.. r, "Max"] : r).Select(r => r.Select((v, i) => i < Fields.Length ? Changed(name, Fields[i], v) : v).ToArray()).ToList());
        }

        List<string[]> Enveloped(string name, string kind)
        {
            List<string[]> dead = Rows("DEAD", kind), live = Rows(name == "ENV" ? "LIVE" : "RS", kind);
            var at = dead.Select((r, i) => (r, i)).ToDictionary(x => x.r, x => x.i);
            foreach (var r in dead) r[2] = name;
            double N(string v) => double.Parse(v, Inv);
            // an envelope of two; the dead load and a spectrum, which is plus or minus
            return Two(dead, (r, k) => (N(r[7 + k]), N(live[at[r]][7 + k])) is var (a, b) && name == "ENV" ? (Math.Max(a, b), Math.Min(a, b)) : (a + Math.Abs(b), a - Math.Abs(b)));
        }

        internal List<string[]> Rows(string name, string kind)
        {
            if (name is "ENV" or "SPEC") return Enveloped(name, kind);
            var f = name == "ULT" ? Forces["DEAD"].Zip(Forces["LIVE"], (a, b) => a.Zip(b, (x, y) => 1.2 * x + 1.6 * y).ToArray()).ToArray() : Forces[name];
            var rows = new List<string[]>();
            for (var i = 0; i < Places.Length; i++)
            {
                var (frame, at) = Places[i];
                // a rectangle 0.4 by 0.6: P/A, the moments over their inertias, a shear and a twist of its own at each point
                (double X2, double X3)[] points = frame == "T1" ? [(0, 0)] : [(0, 0), (-0.3, -0.2), (-0.3, 0.2), (0.3, -0.2), (0.3, 0.2)];
                var made = points.Select((p, n) =>
                {
                    double s = f[i][0] / 0.24 - f[i][5] * p.X2 / 0.0072 - f[i][4] * p.X3 / 0.0032, a = f[i][1] * (6 - 10 * Math.Abs(p.X2)) + f[i][3] * 40 * p.X3, b = f[i][2] * (6 - 20 * Math.Abs(p.X3)) - f[i][3] * 30 * p.X2;
                    if (frame == "T1") return [f[i][0] / 0.00014, 0, 0, 0, 0, 0];
                    if (frame == "C1") return [s, 0, 0, 0, 0, 0];
                    var r = Math.Sqrt(s * s / 4 + a * a + b * b);
                    return new[] { s, a, b, s / 2 + r, s / 2 - r, Math.Sqrt(s * s + 3 * (a * a + b * b)) };
                }).ToArray();
                for (var n = 0; n < points.Length; n++)
                {
                    string V(int k) => frame == "C1" && k > 0 ? "" : made[n][k].ToString("R", Inv);
                    string Y(int k, bool max) => frame == "C1" && k > 0 ? "" : Array.FindIndex(made, m => m[k] == (max ? made.Max(x => x[k]) : made.Min(x => x[k]))) == n ? "Yes" : "No";
                    rows.Add([frame, at.ToString("R", Inv), name, kind, n.ToString(Inv), points[n].X2.ToString("R", Inv), points[n].X3.ToString("R", Inv),
                        .. Enumerable.Range(0, 6).Select(V), .. Enumerable.Range(0, 6).Select(k => Y(k, true)), .. Enumerable.Range(0, 6).Select(k => Y(k, false)), frame + "-1", at.ToString("R", Inv)]);
                }
            }
            return rows;
        }
    }

    /// <summary>What the program writes of combinations with a largest and a smallest: a station's points with the one, then with the other, and no principal stress.</summary>
    static List<string[]> Two(List<string[]> rows, Func<string[], int, (double Max, double Min)> of)
    {
        var all = new List<string[]>();
        for (var i = 0; i < rows.Count;)
        {
            var seen = new HashSet<string>();
            var here = rows.Skip(i).TakeWhile(r => r[25] == rows[i][25] && r[26] == rows[i][26] && seen.Add(r[4])).ToList();
            foreach (var max in new[] { true, false })
            {
                var v = here.Select((r, n) => Enumerable.Range(0, 6).Select(k => k > 2 || r[7 + k].Length == 0 ? 0 : of(r, k) is var x && max ? x.Max : x.Min).ToArray()).ToList();
                for (var n = 0; n < here.Count; n++)
                {
                    var r = (string[])here[n].Clone();
                    for (var k = 0; k < 6; k++)
                    {
                        if (here[n][7 + k].Length == 0) continue;
                        r[7 + k] = v[n][k].ToString("R", Inv);
                        r[13 + k] = v.FindIndex(x => x[k] == v.Max(y => y[k])) == n ? "Yes" : "No";
                        r[19 + k] = v.FindIndex(x => x[k] == v.Min(y => y[k])) == n ? "Yes" : "No";
                    }
                    all.Add([.. r, max ? "Max" : "Min"]);
                }
            }
            i += here.Count;
        }
        return all;
    }

    static NumericResults.Read Forces((string Frame, double Station)[] places, double[][] forces, string? step = null)
    {
        var r = new NumericResults.Read { Rows = places.Length };
        r.Texts.Add(("Obj", places.Select(p => p.Frame).ToArray()));
        r.Texts.Add(("Elm", places.Select(p => p.Frame + "-1").ToArray()));
        r.Texts.Add(("StepType", places.Select(_ => step ?? "").ToArray()));
        r.Numbers.Add(("ObjSta", places.Select(p => p.Station).ToArray()));
        r.Numbers.Add(("ElmSta", places.Select(p => p.Station).ToArray()));
        r.Numbers.Add(("StepNum", places.Select(_ => step == "Mode" ? 1.0 : 0).ToArray()));
        for (var k = 0; k < 6; k++) { var at = k; r.Numbers.Add((F6[k], forces.Select(f => f[at]).ToArray())); }
        return r;
    }

    static void With(Action<Sap, string, string[]> work)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-stresses-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var link = new Sap(new OfflineEtabs());
            string[] cases = ["MODAL", "DEAD", "LIVE", "TWIST", "WIND", "RS", "TWIST2"];
            var random = new Random(7);
            for (var c = 0; c < cases.Length; c++)
            {
                // only TWIST and TWIST2 twist the beams, and a tendon has nothing but its force
                link.Forces[cases[c]] = Sap.Places.Select(p => Enumerable.Range(0, 6).Select(k => p.Frame == "T1" && k > 0 || k == 3 && !cases[c].StartsWith("TWIST", StringComparison.Ordinal) ? 0 : (random.NextDouble() - 0.5) * 200).ToArray()).ToArray();
                NumericResults.Keep(folder, "FrameForce", c, Forces(Sap.Places, link.Forces[cases[c]], cases[c] == "MODAL" ? "Mode" : cases[c] == "RS" ? "Max" : null));
            }
            File.WriteAllText(Path.Combine(folder, "index.json"), new JsonObject { ["stamp"] = "S", ["cases"] = new JsonArray(cases.Select(c => (JsonNode)c).ToArray()), ["calls"] = new JsonArray("FrameForce"), ["complete"] = true }.ToJsonString());
            work(link, folder, cases);
        }
        finally { Directory.Delete(folder, true); }
    }

    static JsonObject Content() => new()
    {
        ["manifest"] = new JsonObject { ["deferred"] = new JsonArray("Element Forces - Frames", Pack.Stresses) },
        ["tables"] = new JsonObject { ["Base Reactions"] = new JsonObject { ["fields"] = new JsonArray("OutputCase", "CaseType"), ["rows"] = new JsonArray(new JsonArray("DEAD", "LinStatic"), new JsonArray("WIND", "LinStatic")) } },
    };

    static void Same(List<string[]> theirs, JsonObject table, string what)
    {
        var fields = table["fields"]!.AsArray().Select(f => f!.ToString()).ToList();
        var mine = table["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).ToList();
        Check(mine.Count == theirs.Count, $"{what}: {mine.Count} rows, not {theirs.Count}");
        var scale = theirs.Max(r => Math.Abs(double.Parse(r[7], Inv)));
        string At(string[] r) => r.Length > 28 ? r[25] + "|" + r[26] + "|" + r[27] + r[28] : r[25] + "|" + r[26] + "|" + (r.Length > 27 ? r[27] : "");
        var marked = Enumerable.Range(13, 12).ToDictionary(k => k, k => theirs.Where(r => r[k] == "Yes").ToLookup(At));
        for (var i = 0; i < mine.Count; i++)
            for (var k = 0; k < Fields.Length; k++)
            {
                var (a, b) = (mine[i][fields.IndexOf(Fields[k])], theirs[i][k]);
                if (k == 3 && a.Length == 0) continue; // no table of the run named the load case's kind
                // Two points with the same value but for the last digits: the program marks one, by its own rounding (37 of 4,109 such stations of the real model).
                if (a != b && k is >= 13 and < 25 && marked[k][At(theirs[i])].Any(r => Math.Abs(double.Parse(r[7 + (k - 13) % 6], Inv) - double.Parse(theirs[i][7 + (k - 13) % 6], Inv)) <= 1e-9 * scale)) continue;
                Check(a == b || double.TryParse(a, NumberStyles.Float, Inv, out var x) && double.TryParse(b, NumberStyles.Float, Inv, out var y) && Math.Abs(x - y) <= 1e-8 * scale, $"{what}, row {i}: {Fields[k]} {a}, not {b}");
            }
    }

    static readonly Dictionary<string, Combos.Def> Defs = new()
    {
        ["ULT"] = new("ULT", Combos.Kind("Linear Add"), [("DEAD", false, 1.2), ("LIVE", false, 1.6)]),
        ["ENV"] = new("ENV", Combos.Kind("Envelope"), [("DEAD", false, 1), ("LIVE", false, 1)]),
        ["SPEC"] = new("SPEC", Combos.Kind("Linear Add"), [("DEAD", false, 1), ("RS", false, 1)]),
    };

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("the frame stresses of every load case are made from the frame forces, learnt from the program's own rows and checked on another load case", () => With((link, folder, cases) =>
        {
            var content = Content();
            var said = string.Join(" / ", FrameStresses.Make(link, content, folder, new HashSet<string> { "FrameForce" }, null, Defs));
            Check(said.Contains("is SAP2000's own", StringComparison.Ordinal) && said.Contains("combinations (linear) is SAP2000's own, checked on every value of ULT", StringComparison.Ordinal) && said.Contains("combinations (envelope) is SAP2000's own, checked on every value of ENV", StringComparison.Ordinal), said);
            Check(link.Asked.Any(a => a.StartsWith("TWIST", StringComparison.Ordinal)) && link.Asked.Contains("RS") && !link.Asked.Contains("MODAL") && link.Asked.Count == 7, "asked: " + string.Join(", ", link.Asked));
            Check(content["manifest"]!["deferred"]!.AsArray().Count == 2 && content["manifest"]!["left_out_for_time"] is null, "it is shown when it is opened");
            foreach (var c in new[] { "DEAD", "LIVE", "TWIST", "WIND", "RS", "TWIST2", "ULT", "ENV", "SPEC" })
            {
                var served = new List<string>(); var notes = new List<string>();
                var t = NumericResults.Tables(folder, "S", [Pack.Stresses], [c], notes, served, Defs)![Pack.Stresses]!.AsObject();
                Check(served.SequenceEqual([c]) && notes.Count == 0, c + ": " + string.Join(" / ", notes));
                Same(link.Rows(c, c is "ULT" or "ENV" or "SPEC" ? "Combination" : "LinStatic"), t, c);
            }
            var left = new List<string>(); var given = new List<string>();
            var modes = NumericResults.Tables(folder, "S", [Pack.Stresses, "Element Forces - Frames"], ["MODAL", "MODAL \u00B7 Mode 1", "NONE"], left, given, Defs)!;
            Check(modes[Pack.Stresses]!["rows"]!.AsArray().Count > 0 && left.Any(n => n.Contains("NONE is neither", StringComparison.Ordinal)) && given.SequenceEqual(["MODAL", "MODAL \u00B7 Mode 1"]), string.Join(" / ", left));
        }));

        yield return ("the frame stresses of a combination the program is asked for whole are its own rows, asked for as a combination (Ahmed 2027-01-01)", () => With((link, folder, cases) =>
        {
            // SPEC stands for a sum of two nonlinear cases: its forces were read with the load cases', after them
            var nonlinear = new HashSet<string> { "DEAD", "RS" };
            var defs = Defs.ToDictionary(d => d.Key, d => d.Value with { Nonlinear = nonlinear });
            Check(Combos.Whole(defs).SequenceEqual(["SPEC"]), string.Join(", ", Combos.Whole(defs)));
            double[][] dead = link.Forces["DEAD"], rs = link.Forces["RS"];
            var both = Forces([.. Sap.Places.SelectMany(p => new[] { p, p })], [.. dead.SelectMany((d, i) => new[] { d.Zip(rs[i], (a, b) => a + Math.Abs(b)).ToArray(), d.Zip(rs[i], (a, b) => a - Math.Abs(b)).ToArray() })]);
            for (var i = 0; i < both.Rows; i++) both.Texts.First(t => t.Name == "StepType").Values[i] = i % 2 == 0 ? "Max" : "Min";
            NumericResults.Keep(folder, "FrameForce", cases.Length, both);
            var index = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "index.json")))!; index["cases"]!.AsArray().Add((JsonNode)"SPEC"); File.WriteAllText(Path.Combine(folder, "index.json"), index.ToJsonString());
            var said = string.Join(" / ", FrameStresses.Make(link, Content(), folder, new HashSet<string> { "FrameForce" }, null, defs));
            var (notes, served) = (new List<string>(), new List<string>());
            var t = NumericResults.Tables(folder, "S", [Pack.Stresses], ["SPEC"], notes, served, defs)![Pack.Stresses]!.AsObject();
            Check(served.SequenceEqual(["SPEC"]) && notes.Count == 0, said + " / " + string.Join(" / ", notes));
            Same(link.Rows("SPEC", "Combination"), t, "SPEC");
            Check(t["rows"]!.AsArray().All(r => r!.AsArray().Any(v => v!.ToString() == "Combination")), "asked as a combination");
        }));

        yield return ("frame stresses of a kind of combination that is not the program's are not given, and the load cases are", () => With((link, folder, cases) =>
        {
            link.Changed = (c, f, v) => c == "ENV" && f == "S11" ? "7" : v;
            var said = string.Join(" / ", FrameStresses.Make(link, Content(), folder, new HashSet<string> { "FrameForce" }, null, Defs));
            Check(said.Contains("combinations (envelope) is not given: ENV is not the same", StringComparison.Ordinal), said);
            var (notes, served) = (new List<string>(), new List<string>());
            NumericResults.Tables(folder, "S", [Pack.Stresses], ["DEAD", "ULT", "ENV"], notes, served, Defs);
            Check(served.SequenceEqual(["DEAD", "ULT"]) && notes.Single().Contains("ENV is not given", StringComparison.Ordinal), string.Join(" / ", notes));
        }));

        yield return ("frame stresses learnt from every load case there is are not read once more, and one that is off is found all the same (S1, 2027-01-01)", () => With((link, folder, cases) =>
        {
            // DEAD and TWIST alone: what the one has none of the other has, so both are learnt from and none is left
            var index = new JsonObject { ["stamp"] = "S", ["cases"] = new JsonArray("MODAL", "DEAD", "TWIST"), ["calls"] = new JsonArray("FrameForce"), ["complete"] = true };
            foreach (var (c, at) in new[] { ("DEAD", 1), ("TWIST", 2) })
            {
                // and the column has a force and one moment only, so that its four stations are more than it has kinds of force
                link.Forces[c] = [.. link.Forces[c].Select((f, i) => f.Select((v, k) => c == "TWIST" && k == 2 || Sap.Places[i].Frame == "C1" && k is not (0 or 4) ? 0 : v).ToArray())];
                NumericResults.Keep(folder, "FrameForce", at, Forces(Sap.Places, link.Forces[c]));
            }
            foreach (var n in Enumerable.Range(3, 4)) foreach (var f in Directory.GetFiles(Path.Combine(folder, "FrameForce"), n + ".*")) File.Delete(f);
            File.WriteAllText(Path.Combine(folder, "index.json"), index.ToJsonString());
            var content = Content();
            var said = string.Join(" / ", FrameStresses.Make(link, content, folder, new HashSet<string> { "FrameForce" }));
            Check(said.Contains("learnt from every load case", StringComparison.Ordinal) && link.Asked.Count == 2, said + ": " + string.Join(", ", link.Asked));
            Check(content["manifest"]!["left_out_for_time"] is null, "not read again");
            foreach (var c in new[] { "DEAD", "TWIST" })
                Same(link.Rows(c, "LinStatic"), NumericResults.Tables(folder, "S", [Pack.Stresses], [c], [], [], null)![Pack.Stresses]!.AsObject(), c);
            FrameStresses.Forget(folder);
            link.Changed = (c, f, v) => c == "TWIST" && f == "S12" && v.Length > 0 && v != "0" ? "7" : v;
            said = string.Join(" / ", FrameStresses.Make(link, Content(), folder, new HashSet<string> { "FrameForce" }));
            Check(said.Contains("is read from SAP2000 a load case at a time", StringComparison.Ordinal), said);
        }));

        yield return ("frame stresses that are not the program's go back to be read from it, and a force no learnt load case had is named", () => With((link, folder, cases) =>
        {
            // one value of the load case it is checked on
            var learning = true;
            link.Changed = (c, f, v) => { if (!learning && f == "S12" && v.Length > 0) return "7"; return v; };
            var content = Content();
            var said = new List<string>();
            said = FrameStresses.Make(link, content, folder, new HashSet<string> { "FrameForce" }, s => learning = link.Asked.Count < 2);
            Check(said.Single().Contains("is read from SAP2000 a load case at a time", StringComparison.Ordinal), string.Join(" / ", said));
            Check(content["manifest"]!["left_out_for_time"]!.AsArray().Single()!.ToString() == Pack.Stresses && content["manifest"]!["deferred"]!.AsArray().Count == 1, content.ToJsonString());
            Check(!FrameStresses.Serves(folder, "S", Pack.Stresses), "and is not shown from the folder");
        }));

        yield return ("frame stresses SAP2000 rounds to two decimals are taken by the digits it writes, and a wrong one is still found (S1, 2027-01-01)", () => With((link, folder, cases) =>
        {
            // as S1's table has them: two decimals, and four digits under 0.1
            static string Rounded(string f, string v) => f is "S11" or "S12" or "S13" or "SMax" or "SMin" or "SVM" && v.Length > 0 && double.Parse(v, Inv) is var d && d != 0
                ? Math.Abs(d) >= 0.1 ? Math.Round(d, 2).ToString("0.##", Inv) : d.ToString("G4", Inv) : v;
            link.Changed = (c, f, v) => Rounded(f, v);
            var said = string.Join(" / ", FrameStresses.Make(link, Content(), folder, new HashSet<string> { "FrameForce" }, null, Defs));
            Check(said.Contains("is SAP2000's own, checked on every value of ULT", StringComparison.Ordinal) && !said.Contains("not the same", StringComparison.Ordinal), said);
            foreach (var wrong in new[] { 1.01, 0.99 })
            {
                FrameStresses.Forget(folder);
                link.Changed = (c, f, v) => Rounded(f, c == "ULT" && f == "S11" && v.Length > 0 ? (double.Parse(v, Inv) * wrong).ToString("R", Inv) : v);
                said = string.Join(" / ", FrameStresses.Make(link, Content(), folder, new HashSet<string> { "FrameForce" }, null, Defs));
                Check(said.Contains("ULT is not the same", StringComparison.Ordinal), said);
            }
        }));

        yield return ("the frame stresses of a large model are learnt from and checked on some of its members, asked for by a group (S1's 97 s, 2027-01-02)", () => With((link, folder, cases) =>
        {
            var was = FrameStresses.WholeTo;
            try
            {
                FrameStresses.WholeTo = 5;
                (link.Groups, link.Listed) = (true, true);
                string Make() { FrameStresses.Forget(folder); link.ByGroup.Clear(); return string.Join(" / ", FrameStresses.Make(link, Content(), folder, new HashSet<string> { "FrameForce" }, null, Defs)); }
                var said = Make();
                Check(said.Contains("is SAP2000's own", StringComparison.Ordinal) && said.Contains("checked on every value of 5 members", StringComparison.Ordinal) && link.ByGroup.Count >= 4, said + ": " + string.Join("; ", link.ByGroup));
                foreach (var c in new[] { "DEAD", "LIVE", "TWIST", "WIND", "RS", "ULT", "ENV", "SPEC" })
                    Same(link.Rows(c, c is "ULT" or "ENV" or "SPEC" ? "Combination" : "LinStatic"), NumericResults.Tables(folder, "S", [Pack.Stresses], [c], [], [], Defs)![Pack.Stresses]!.AsObject(), c);
                link.Changed = (c, f, v) => c == "ENV" && f == "S11" ? "7" : v;
                said = Make();
                Check(said.Contains("ENV is not the same", StringComparison.Ordinal), "a wrong one is found: " + said);
                // A program that gives no rows by a group is asked for whole load cases, once it has said so.
                (link.Groups, link.Changed) = (false, (_, _, v) => v);
                said = Make();
                Check(said.Contains("checked on every value of ULT", StringComparison.Ordinal) && link.ByGroup.Count == 1, said);
            }
            finally { FrameStresses.WholeTo = was; }
        }));

        if (Environment.GetEnvironmentVariable("CPM_ROUNDED_STRESSES") is { Length: > 0 } rounded)
            yield return ("the rounded frame stresses of a real SAP2000 model, made from its frame forces, are taken as its own", () => { for (var n = 0; n < (int.TryParse(Environment.GetEnvironmentVariable("CPM_ROUNDED_TIMES"), out var t) ? t : 1); n++) RealRounded(rounded, n); });

        if (Environment.GetEnvironmentVariable("CPM_FRAME_STRESSES") is { Length: > 0 } real)
            yield return ("the frame stresses of a real SAP2000 model, made from its frame forces, are SAP2000's own rows", () => Real(real));
    }

    sealed class RealSap(ICsiLink inner, Dictionary<string, List<string[]>> rows, List<FrameRow> frames) : TesterBugTests.Forward(inner), ICsiLink
    {
        internal int Given;
        public TableData? ReadTableOf(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos, IReadOnlyCollection<string> only)
        {
            if (Environment.GetEnvironmentVariable("CPM_ROUNDED_WHOLE") is not null) return null;
            var all = ReadTable(key, cases, combos);
            TableData part = new(all.Fields, all.Rows.Where(r => only.Contains(r[0])).ToList());
            Given += part.Rows.Count;
            return part;
        }
        public override CsiProgram Program => CsiProgram.Sap2000;
        public override IReadOnlyList<FrameRow> Frames() => frames;
        public override IReadOnlyList<TableName> Tables() => [new(Pack.Stresses, Pack.Stresses, false, 0)];
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos) =>
            combos is { Count: > 0 } ? new(rows[combos[0]][0].Length > 29 ? [.. Fields, "StepNum", "Kind", "StepType"] : Fields, rows[combos[0]]) : new(Fields, rows[cases!.Single()]);
    }

    /// <summary>A real model's rows (stresses.tsv, frames.tsv, a "FrameForce {load case}.tsv" each), every load case asked for as a Run does.</summary>
    static void RealRounded(string from, int round)
    {
        var mixed = new Random(round); // another order of load cases and members each time, so that others are asked for
        var folder = Path.Combine(Path.GetTempPath(), "cpm-stresses-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var rows = File.ReadLines(Path.Combine(from, "stresses.tsv")).Select(l => l.Split('\t')).GroupBy(r => r[2]).ToDictionary(g => g.Key, g => g.ToList());
            if (Environment.GetEnvironmentVariable("CPM_ROUNDED_CASES")?.Split(',') is { } some) foreach (var c in rows.Keys.Except(some).ToList()) rows.Remove(c); // only some of its load cases
            var frames = File.ReadLines(Path.Combine(from, "frames.tsv")).Select(l => l.Split('\t')).Select(f => new FrameRow(f[0], f[1], "", "", 0, 0, 0, 1, 0, 0)).ToList();
            var cases = round == 0 ? rows.Keys.ToArray() : rows.Keys.OrderBy(_ => mixed.Next()).ToArray();
            var order = frames.ToDictionary(f => f.Name, f => round == 0 ? 0 : mixed.Next());
            File.WriteAllText(Path.Combine(folder, "index.json"), new JsonObject { ["stamp"] = "S", ["cases"] = new JsonArray(cases.Select(c => (JsonNode)c).ToArray()), ["calls"] = new JsonArray("FrameForce"), ["complete"] = true }.ToJsonString());
            for (var c = 0; c < cases.Length; c++)
            {
                var lines = File.ReadLines(Path.Combine(from, $"FrameForce {cases[c]}.tsv")).Select(l => l.Split('\t')).ToList();
                var named = Array.IndexOf(lines[0], "Obj");
                lines = [lines[0], .. lines.Skip(1).OrderBy(r => order.GetValueOrDefault(r[named]))];
                var one = new NumericResults.Read { Rows = lines.Count - 1 };
                foreach (var n in new[] { "Obj", "Elm", "StepType" }) one.Texts.Add((n, lines.Skip(1).Select(r => r[Array.IndexOf(lines[0], n)]).ToArray()));
                foreach (var n in (string[])["ObjSta", "ElmSta", "StepNum", .. F6]) one.Numbers.Add((n, lines.Skip(1).Select(r => double.Parse(r[Array.IndexOf(lines[0], n)], Inv)).ToArray()));
                NumericResults.Keep(folder, "FrameForce", c, one);
            }
            // its combination as SAP2000 makes it: the rounded stresses of two load cases times 1.2 and 1.7, rounded again (ULT, 22.81 at frame 1000)
            static double N(string v) => double.TryParse(v, NumberStyles.Float, Inv, out var d) ? d : 0;
            static string Two(double d) => d == 0 ? "0" : Math.Abs(d) >= 0.1 ? Math.Round(d, 2).ToString("0.##", Inv) : d.ToString("G4", Inv);
            rows["ULT"] = rows[cases[0]].Zip(rows[cases[1]], (x, y) =>
            {
                var r = (string[])x.Clone();
                (r[2], r[3]) = ("ULT", "Combination");
                double On(int k) => 1.2 * N(x[k]) + 1.7 * N(y[k]);
                double s = On(7), t = On(8) * On(8) + On(9) * On(9), q = Math.Sqrt(s * s / 4 + t);
                double[] six = [s, On(8), On(9), s / 2 + q, s / 2 - q, Math.Sqrt(s * s + 3 * t)];
                for (var k = 0; k < 6; k++) if (r[7 + k].Length > 0) r[7 + k] = Two(six[k]);
                return r;
            }).ToList();
            var defs = new Dictionary<string, Combos.Def> { ["ULT"] = new("ULT", Combos.Kind("Linear Add"), [(cases[0], false, 1.2), (cases[1], false, 1.7)]) };
            var sap = new RealSap(new OfflineEtabs(), rows, frames);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var said = string.Join(" / ", FrameStresses.Make(sap, Content(), folder, new HashSet<string> { "FrameForce" }, null, defs));
            Console.WriteLine($"      {said} ({watch.Elapsed.TotalSeconds:0.0} s, {sap.Given:N0} of {rows.Values.Sum(r => r.Count):N0} rows asked for by a group)");
            Check(said.Contains("is SAP2000's own", StringComparison.Ordinal) && said.Contains("of ULT", StringComparison.Ordinal) && !said.Contains("not given", StringComparison.Ordinal), said);
            // Learnt from a part of the members, every row of every load case is looked at all the same: how far off the furthest is.
            foreach (var c in cases.Append("ULT"))
            {
                var t = NumericResults.Tables(folder, "S", [Pack.Stresses], [c], [], [], defs)![Pack.Stresses]!.AsObject();
                var at = t["fields"]!.AsArray().Select(f => f!.ToString()).ToList();
                var mine = new Dictionary<string, JsonArray>();
                foreach (var r in t["rows"]!.AsArray()) mine[r![at.IndexOf("FrameElem")] + "|" + Math.Round(double.Parse(r[at.IndexOf("ElemStation")]!.ToString(), Inv), 3) + "|" + r[at.IndexOf("Point")]] = r.AsArray();
                var (off, seen, far, where, refused) = (0.0, 0, 0, "", "");
                var section = frames.ToDictionary(f => f.Name, f => f.Section);
                var largest = rows[c].GroupBy(r => section[r[0]]).ToDictionary(g => g.Key, g => g.Max(r => Enumerable.Range(7, 3).Max(k => Math.Abs(N(r[k])))));
                foreach (var r in rows[c])
                    if (mine.TryGetValue(r[25] + "|" + Math.Round(double.Parse(r[26], Inv), 3) + "|" + r[4], out var m))
                        for (var k = 7; k < 13; k++)
                        {
                            if (r[k].Length == 0) continue;
                            var d = Math.Abs(N(r[k]) - N(m[at.IndexOf(Fields[k])]!.ToString()));
                            seen++;
                            // what the check allows a row of this frame at the least: the largest stress its section was learnt from is among the members asked for
                            var digit = 0.005 + 1e-4 * largest[section[r[0]]];
                            if (d > digit + (c == "ULT" ? 2.9 * digit * (k < 10 ? 1 : Math.Sqrt(3)) : k < 10 ? 0 : 0.005 * Math.Sqrt(3)) && ++far > 0 && refused.Length < 600) refused += $" {r[0]} at {r[1]}, {r[4]}: {Fields[k]} {r[k]}, {m[at.IndexOf(Fields[k])]} (section's largest {largest[section[r[0]]]});";
                            if (d > off) (off, where) = (d, $"frame {r[0]} at {r[1]}, point {r[4]}: {Fields[k]} {r[k]}, made {m[at.IndexOf(Fields[k])]}");
                        }
                Console.WriteLine($"      {c}: {seen:N0} values, {far} the check would refuse, the furthest {off:0.0000} ({where})");
                Check(far == 0, $"{c}: {far} values would be refused:{refused}");
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>Two load cases as SAP2000 gave them (1.bin, 2.bin), and a third that is a sum of them, to check on.</summary>
    static void Real(string from)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-stresses-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "FrameForce"));
        try
        {
            if (Directory.Exists(Path.Combine(from, "FrameForce"))) foreach (var f in Directory.GetFiles(Path.Combine(from, "FrameForce"))) File.Copy(f, Path.Combine(folder, "FrameForce", Path.GetFileName(f)));
            var rows = File.ReadLines(Path.Combine(from, "stresses.tsv")).Select(l => l.Split('\t')).GroupBy(r => r[2]).ToDictionary(g => g.Key, g => g.ToList());
            var frames = File.ReadLines(Path.Combine(from, "frames.tsv")).Select(l => l.Split('\t')).Select(f => new FrameRow(f[0], f[1], "", "", 0, 0, 0, 1, 0, 0)).ToList();
            var names = rows.Keys.ToArray();
            string[] cases = ["(none)", .. names, "SUM"];
            File.WriteAllText(Path.Combine(folder, "index.json"), new JsonObject { ["stamp"] = "S", ["cases"] = new JsonArray(cases.Select(c => (JsonNode)c).ToArray()), ["calls"] = new JsonArray("FrameForce"), ["complete"] = true }.ToJsonString());
            // or as the proof program writes them, a file a load case
            for (var c = 0; c < names.Length; c++)
                if (Path.Combine(from, $"FrameForce {names[c]}.tsv") is var tsv && File.Exists(tsv))
                {
                    var lines = File.ReadLines(tsv).Select(l => l.Split('\t')).ToList();
                    int At(string n) => Array.IndexOf(lines[0], n);
                    var one = new NumericResults.Read { Rows = lines.Count - 1 };
                    foreach (var n in new[] { "Obj", "Elm", "StepType" }) one.Texts.Add((n, lines.Skip(1).Select(r => r[At(n)]).ToArray()));
                    foreach (var n in (string[])["ObjSta", "ElmSta", "StepNum", .. F6]) one.Numbers.Add((n, lines.Skip(1).Select(r => double.Parse(r[At(n)], Inv)).ToArray()));
                    NumericResults.Keep(folder, "FrameForce", c + 1, one);
                }
            NumericResults.Read a = NumericResults.Load(folder, "FrameForce", 1), b = NumericResults.Load(folder, "FrameForce", 2), sum = new() { Rows = a.Rows, Texts = a.Texts };
            for (var n = 0; n < a.Numbers.Count; n++) sum.Numbers.Add((a.Numbers[n].Name, F6.Contains(a.Numbers[n].Name) ? a.Numbers[n].Values.Zip(b.Numbers[n].Values, (x, y) => 0.3 * x + 0.2 * y).ToArray() : a.Numbers[n].Values));
            NumericResults.Keep(folder, "FrameForce", names.Length + 1, sum);
            double N(string v) => v.Length == 0 ? 0 : double.Parse(v, Inv);
            rows["SUM"] = rows[names[0]].Zip(rows[names[1]], (x, y) =>
            {
                var r = (string[])x.Clone(); r[2] = "SUM";
                for (var k = 7; k < 10; k++) r[k] = x[k].Length == 0 ? "" : (0.3 * N(x[k]) + 0.2 * N(y[k])).ToString("R", Inv);
                double s = N(r[7]), t = N(r[8]) * N(r[8]) + N(r[9]) * N(r[9]), q = Math.Sqrt(s * s / 4 + t);
                if (r[8].Length > 0 && r[5] != "0" | r[6] != "0" | N(x[12]) != 0 | N(y[12]) != 0) (r[10], r[11], r[12]) = ((s / 2 + q).ToString("R", Inv), (s / 2 - q).ToString("R", Inv), Math.Sqrt(s * s + 3 * t).ToString("R", Inv));
                for (var k = 13; k < 25; k++) if (r[k].Length > 0) r[k] = "No"; // which point is the largest is not made here
                return r;
            }).ToList();
            // the same sum as a combination, and an envelope of the two (the rows' own step columns are set aside)
            var defs = new Dictionary<string, Combos.Def>
            {
                ["LIN"] = new("LIN", Combos.Kind("Linear Add"), [(names[0], false, 0.3), (names[1], false, 0.2)]),
                ["ENV"] = new("ENV", Combos.Kind("Envelope"), [(names[0], false, 1), (names[1], false, 1)]),
            };
            rows["LIN"] = rows["SUM"].Select(r => { var x = (string[])r.Clone(); x[2] = "LIN"; return x; }).ToList();
            var other = new Dictionary<string[], string[]>();
            foreach (var (r, s) in rows[names[0]].Zip(rows[names[1]])) other[[.. r.Take(2), "ENV", .. r.Skip(3).Take(24), "", ""]] = s;
            rows["ENV"] = Two([.. other.Keys], (r, k) => (Math.Max(N(r[7 + k]), N(other[r][7 + k])), Math.Min(N(r[7 + k]), N(other[r][7 + k]))));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var content = Content();
            content["tables"]!["Base Reactions"]!["rows"] = new JsonArray(names.Select(n => (JsonNode)new JsonArray(n, n == "MODAL" ? "LinModal" : "LinStatic")).ToArray());
            var said = string.Join(" / ", FrameStresses.Make(new RealSap(new OfflineEtabs(), rows, frames), content, folder, new HashSet<string> { "FrameForce" }, null, defs));
            Console.WriteLine($"      {said} ({watch.Elapsed.TotalSeconds:0.0} s)");
            Check(said.Split("is SAP2000's own").Length == 4, said);
            foreach (var c in names)
            {
                watch.Restart();
                var t = NumericResults.Tables(folder, "S", [Pack.Stresses], [c], [], [])![Pack.Stresses]!.AsObject();
                Console.WriteLine($"      {c} shown in {watch.Elapsed.TotalSeconds:0.0} s");
                // the same place in the same order: the mode, and the two sides of a point load
                List<(string[] Row, string Key)> Placed(IEnumerable<string[]> all)
                {
                    var nth = new Dictionary<string, int>();
                    return all.Select(r => (r, r[25] + "|" + (double.Parse(r[26], Inv) + 3.3e-6).ToString("F5", Inv) + "|" + r[4] + "|" + (r.Length > 28 ? r[27] + r[28] : "") is var k ? k + "|" + (nth[k] = nth.GetValueOrDefault(k) + 1) : "")).ToList();
                }
                var order = Placed(t["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray())).Select((x, i) => (x.Key, i)).ToDictionary(x => x.Key, x => x.i);
                Same(Placed(rows[c]).OrderBy(r => order[r.Key]).Select(r => r.Row).ToList(), t, c);
            }
        }
        finally { Directory.Delete(folder, true); }
    }
}
