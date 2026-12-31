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
    sealed class Sap(ICsiLink inner) : TesterBugTests.Forward(inner)
    {
        internal readonly List<string> Asked = [];
        internal Func<string, string, string, string> Changed = (_, _, v) => v;
        internal readonly Dictionary<string, double[][]> Forces = [];
        internal static readonly (string Frame, double Station)[] Places = [("B1", 0), ("B1", 2.5), ("B2", 0), ("B2", 1), ("B2", 1), ("B2", 3), ("B3", 0), ("B3", 4), ("C1", 0), ("C1", 3), ("T1", 0), ("T1", 7)];
        public override CsiProgram Program => CsiProgram.Sap2000;
        public override IReadOnlyList<FrameRow> Frames() => [.. new[] { ("B1", "B"), ("B2", "B"), ("B3", "B"), ("C1", "C") }.Select(f => new FrameRow(f.Item1, f.Item2, "", "beam", 0, 0, 0, 1, 0, 0))];
        public override IReadOnlyList<TableName> Tables() => [new(Pack.Stresses, Pack.Stresses, false, 0)];
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
        {
            var name = (cases ?? []).Concat(combos ?? []).Single();
            Asked.Add(name);
            return new(Fields, Rows(name, combos is { Count: > 0 } ? "Combination" : "LinStatic").Select(r => r.Select((v, i) => Changed(name, Fields[i], v)).ToArray()).ToList());
        }

        internal List<string[]> Rows(string name, string kind)
        {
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
        for (var i = 0; i < mine.Count; i++)
            for (var k = 0; k < Fields.Length; k++)
            {
                var (a, b) = (mine[i][fields.IndexOf(Fields[k])], theirs[i][k]);
                if (k == 3 && a.Length == 0) continue; // no table of the run named the load case's kind
                // Two points with the same value but for the last digits: the program marks one, by its own rounding (37 of 4,109 such stations of the real model).
                if (a != b && k is >= 13 and < 25 && theirs.Where(r => r[25] == theirs[i][25] && r[26] == theirs[i][26] && r[k] == "Yes").All(r => Math.Abs(double.Parse(r[7 + (k - 13) % 6], Inv) - double.Parse(theirs[i][7 + (k - 13) % 6], Inv)) <= 1e-9 * scale)) continue;
                Check(a == b || double.TryParse(a, NumberStyles.Float, Inv, out var x) && double.TryParse(b, NumberStyles.Float, Inv, out var y) && Math.Abs(x - y) <= 1e-8 * scale, $"{what}, row {i}: {Fields[k]} {a}, not {b}");
            }
    }

    static readonly Dictionary<string, Combos.Def> Defs = new()
    {
        ["ULT"] = new("ULT", Combos.Kind("Linear Add"), [("DEAD", false, 1.2), ("LIVE", false, 1.6)]),
        ["ENV"] = new("ENV", Combos.Kind("Envelope"), [("DEAD", false, 1), ("LIVE", false, 1)]),
    };

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("the frame stresses of every load case are made from the frame forces, learnt from the program's own rows and checked on another load case", () => With((link, folder, cases) =>
        {
            var content = Content();
            var said = string.Join(" / ", FrameStresses.Make(link, content, folder, new HashSet<string> { "FrameForce" }, null, Defs));
            Check(said.Contains("is SAP2000's own", StringComparison.Ordinal) && said.Contains("linear combinations is SAP2000's own, checked on ULT", StringComparison.Ordinal), said);
            Check(link.Asked.Any(a => a.StartsWith("TWIST", StringComparison.Ordinal)) && link.Asked.Contains("RS") && !link.Asked.Contains("MODAL") && link.Asked.Count == 6, "asked: " + string.Join(", ", link.Asked));
            Check(content["manifest"]!["deferred"]!.AsArray().Count == 2 && content["manifest"]!["left_out_for_time"] is null, "it is shown when it is opened");
            foreach (var c in new[] { "DEAD", "LIVE", "TWIST", "WIND", "RS", "TWIST2", "ULT" })
            {
                var served = new List<string>(); var notes = new List<string>();
                var t = NumericResults.Tables(folder, "S", [Pack.Stresses], [c], notes, served, Defs)![Pack.Stresses]!.AsObject();
                Check(served.SequenceEqual([c]) && notes.Count == 0, c + ": " + string.Join(" / ", notes));
                Same(link.Rows(c, c == "ULT" ? "Combination" : "LinStatic"), t, c);
            }
            var left = new List<string>(); var given = new List<string>();
            var modes = NumericResults.Tables(folder, "S", [Pack.Stresses, "Element Forces - Frames"], ["MODAL", "MODAL \u00B7 Mode 1", "ENV"], left, given, Defs)!;
            Check(modes[Pack.Stresses]!["rows"]!.AsArray().Count > 0 && left.Any(n => n.Contains("ENV is not given", StringComparison.Ordinal)) && left.Any(n => n.Contains("MODAL: not proven", StringComparison.Ordinal)) && !given.Contains("ENV"), string.Join(" / ", left));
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

        if (Environment.GetEnvironmentVariable("CPM_FRAME_STRESSES") is { Length: > 0 } real)
            yield return ("the frame stresses of a real SAP2000 model, made from its frame forces, are SAP2000's own rows", () => Real(real));
    }

    sealed class RealSap(ICsiLink inner, Dictionary<string, List<string[]>> rows, List<FrameRow> frames) : TesterBugTests.Forward(inner)
    {
        public override CsiProgram Program => CsiProgram.Sap2000;
        public override IReadOnlyList<FrameRow> Frames() => frames;
        public override IReadOnlyList<TableName> Tables() => [new(Pack.Stresses, Pack.Stresses, false, 0)];
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos) => new(Fields, rows[cases!.Single()]);
    }

    /// <summary>Two load cases as SAP2000 gave them (1.bin, 2.bin), and a third that is a sum of them, to check on.</summary>
    static void Real(string from)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-stresses-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "FrameForce"));
        try
        {
            foreach (var f in Directory.GetFiles(Path.Combine(from, "FrameForce"))) File.Copy(f, Path.Combine(folder, "FrameForce", Path.GetFileName(f)));
            var rows = File.ReadLines(Path.Combine(from, "stresses.tsv")).Select(l => l.Split('\t')).GroupBy(r => r[2]).ToDictionary(g => g.Key, g => g.ToList());
            var frames = File.ReadLines(Path.Combine(from, "frames.tsv")).Select(l => l.Split('\t')).Select(f => new FrameRow(f[0], f[1], "", "", 0, 0, 0, 1, 0, 0)).ToList();
            var names = rows.Keys.ToArray();
            string[] cases = ["MODAL", .. names, "SUM"];
            File.WriteAllText(Path.Combine(folder, "index.json"), new JsonObject { ["stamp"] = "S", ["cases"] = new JsonArray(cases.Select(c => (JsonNode)c).ToArray()), ["calls"] = new JsonArray("FrameForce"), ["complete"] = true }.ToJsonString());
            NumericResults.Read a = NumericResults.Load(folder, "FrameForce", 1), b = NumericResults.Load(folder, "FrameForce", 2), sum = new() { Rows = a.Rows, Texts = a.Texts };
            for (var n = 0; n < a.Numbers.Count; n++) sum.Numbers.Add((a.Numbers[n].Name, F6.Contains(a.Numbers[n].Name) ? a.Numbers[n].Values.Zip(b.Numbers[n].Values, (x, y) => 0.3 * x + 0.2 * y).ToArray() : a.Numbers[n].Values));
            NumericResults.Keep(folder, "FrameForce", 3, sum);
            double N(string v) => v.Length == 0 ? 0 : double.Parse(v, Inv);
            rows["SUM"] = rows[names[0]].Zip(rows[names[1]], (x, y) =>
            {
                var r = (string[])x.Clone(); r[2] = "SUM";
                for (var k = 7; k < 10; k++) r[k] = x[k].Length == 0 ? "" : (0.3 * N(x[k]) + 0.2 * N(y[k])).ToString("R", Inv);
                double s = N(r[7]), t = N(r[8]) * N(r[8]) + N(r[9]) * N(r[9]), q = Math.Sqrt(s * s / 4 + t);
                if (r[8].Length > 0 && r[5] != "0" | r[6] != "0" | N(x[10]) != 0 | N(y[10]) != 0) (r[10], r[11], r[12]) = ((s / 2 + q).ToString("R", Inv), (s / 2 - q).ToString("R", Inv), Math.Sqrt(s * s + 3 * t).ToString("R", Inv));
                for (var k = 13; k < 25; k++) if (r[k].Length > 0) r[k] = "No"; // which point is the largest is not made here
                return r;
            }).ToList();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var content = Content();
            content["tables"]!["Base Reactions"]!["rows"] = new JsonArray(names.Select(n => (JsonNode)new JsonArray(n, "LinStatic")).ToArray());
            var said = string.Join(" / ", FrameStresses.Make(new RealSap(new OfflineEtabs(), rows, frames), content, folder, new HashSet<string> { "FrameForce" }));
            Console.WriteLine($"      {said} ({watch.Elapsed.TotalSeconds:0.0} s)");
            Check(said.Contains("is SAP2000's own", StringComparison.Ordinal), said);
            foreach (var c in names)
            {
                watch.Restart();
                var t = NumericResults.Tables(folder, "S", [Pack.Stresses], [c], [], [])![Pack.Stresses]!.AsObject();
                Console.WriteLine($"      {c} shown in {watch.Elapsed.TotalSeconds:0.0} s");
                string Place(string[] r) => r[25] + "|" + (double.Parse(r[26], Inv) + 3.3e-6).ToString("F5", Inv) + "|" + r[4];
                var order = t["rows"]!.AsArray().Select((r, i) => (Key: Place(r!.AsArray().Select(v => v!.ToString()).ToArray()), i)).ToDictionary(x => x.Key, x => x.i);
                Same(rows[c].OrderBy(r => order[Place(r)]).ToList(), t, c);
            }
        }
        finally { Directory.Delete(folder, true); }
    }
}
