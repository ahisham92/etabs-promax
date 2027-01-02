using System.Diagnostics;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.F2k;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>
/// A large model through every way out of and back into the Modeler (Ahmed, 2026-11-26: "everything is imported and
/// exported ... without any losses whatever the number of joints, cases, combinations, no limits"): thousands of
/// joints, members and slabs, hundreds of load patterns and cases, a thousand combinations (with envelopes and
/// combinations of combinations) and tens of thousands of loads. Each check counts what came out against the model.
/// What a format cannot carry is checked as it is, so a change that makes it carry more shows up here.
/// </summary>
static class LargeModelTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}");
    }

    public const int Patterns = 300, Combos = 1000;

    /// <summary>15 by 15 bays, 20 stories: 5,376 joints, 14,720 frames, 4,500 slabs; 300 patterns, 1,000 combinations, ~60,000 loads.</summary>
    internal static StructuralModel Large()
    {
        var m = Templates.ConcreteFrame("Large", Enumerable.Repeat(6.0, 15).ToArray(), Enumerable.Repeat(5.0, 15).ToArray(), 20, 3.2);
        var types = new[] { "Dead", "Super Dead", "Live", "Reducible Live", "Roof Live", "Other", "Wind", "Seismic", "Snow", "Temperature" };
        for (var i = 1; i <= Patterns - 2; i++) m.AddLoadPattern($"P{i:000}", types[i % types.Length]);
        var slabs = m.AreaAssigns.Where(a => m.Area(a.Label)!.Kind == AreaKind.Floor).ToList();
        var beams = m.LineAssigns.Where(a => m.Line(a.Label)!.Kind == LineKind.Beam).ToList();
        // Every slab carries three more patterns, and every beam one.
        for (var k = 0; k < slabs.Count; k++)
            for (var j = 0; j < 3; j++) m.AddAreaLoad(slabs[k].Label, slabs[k].Story, $"P{1 + (k + j * 97) % (Patterns - 2):000}", 0.5 + j);
        for (var k = 0; k < beams.Count; k++) m.AddLineLoad(beams[k].Label, beams[k].Story, $"P{1 + k % (Patterns - 2):000}", 4.5);
        var cases = m.LoadCases.Select(c => c.Name).ToList();
        for (var c = 1; c <= Combos; c++)
        {
            if (c % 10 == 0)
            {
                // An envelope of the ten combinations before it.
                var envelope = new LoadCombo { Name = $"ENV{c:0000}", Lines = [["TYPE", "\"Envelope\""]] };
                for (var b = c - 9; b < c; b++) envelope.Lines.Add(["LOADCOMBO", E2kText.Quote($"C{b:0000}"), "SF", "1"]);
                m.Combos.Add(envelope);
            }
            else m.AddCombo($"C{c:0000}", (cases[c % cases.Count], 1.2), (cases[(c * 7) % cases.Count], 1.6), (cases[(c * 13) % cases.Count], 0.5));
        }
        return m;
    }

    static int Terms(StructuralModel m) => m.Combos.Sum(c => c.Lines.Count(l => E2kText.Value(l, "LOADCASE") is not null || E2kText.Value(l, "LOADCOMBO") is not null));

    static void SameModel(StructuralModel a, StructuralModel b, string how)
    {
        Equal(a.Points.Count, b.Points.Count, how + ": plan points");
        Equal(a.Lines.Count, b.Lines.Count, how + ": line objects");
        Equal(a.Areas.Count, b.Areas.Count, how + ": area objects");
        Equal(a.LineAssigns.Count, b.LineAssigns.Count, how + ": frames on stories");
        Equal(a.AreaAssigns.Count, b.AreaAssigns.Count, how + ": areas on stories");
        Equal(a.PointAssigns.Count, b.PointAssigns.Count, how + ": supports and joint assignments");
        Equal(a.LoadPatterns.Count, b.LoadPatterns.Count, how + ": load patterns");
        Equal(a.LoadCases.Count, b.LoadCases.Count, how + ": load cases");
        Equal(a.Combos.Count, b.Combos.Count, how + ": combinations");
        Equal(Terms(a), Terms(b), how + ": combination terms");
        Equal(a.AreaLoads.Count, b.AreaLoads.Count, how + ": area loads");
        Equal(a.LineLoads.Count, b.LineLoads.Count, how + ": frame loads");
    }

    static string Timed(Stopwatch w) => $"{w.Elapsed.TotalSeconds:0.0} s";

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("large model: .e2k, .cpm and the Excel tables give every joint, member, load, case and combination back, with no limit", () =>
        {
            var m = Large();
            var physicalFrames = Physical.Frames(m).Count();
            Check(physicalFrames > 14000 && m.Combos.Count == Combos && m.LoadPatterns.Count == Patterns, $"the model is large: {physicalFrames} frames, {m.LoadPatterns.Count} patterns, {m.Combos.Count} combinations");
            var savedAt = E2kWriter.SavedAt; // the whole run's fixed time, put back after
            E2kWriter.SavedAt = new DateTime(2026, 11, 26, 12, 0, 0);
            try
            {
                var w = Stopwatch.StartNew();
                var text = E2kWriter.Write(m);
                var back = E2kReader.Read(text);
                SameModel(m, back, ".e2k");
                Equal(text, E2kWriter.Write(back), ".e2k written again is the same file");
                // Lines the reader does not take apart are kept as they are and written back (the controls); no model data is among them.
                Check(back.UnparsedLines.Keys.All(k => k == "CONTROLS"), "model data in the .e2k was left unread: " + string.Join(", ", back.UnparsedLines.Keys));
                var e2k = Timed(w);

                w.Restart();
                var cpm = ModelFile.FromJson(ModelFile.ToJson(m));
                SameModel(m, cpm, ".cpm");
                Equal(text, E2kWriter.Write(cpm), ".cpm gives the same .e2k");
                var cpmTime = Timed(w);

                w.Restart();
                var path = Path.Combine(Path.GetTempPath(), "cpm-large-" + Guid.NewGuid().ToString("N")[..8] + ".xlsx");
                try
                {
                    TableTools.Write(path, ModelTables.Export(m));
                    var fromExcel = ModelEdit.New("Large");
                    ModelTables.Import(fromExcel, TableTools.Read(path));
                    SameModel(m, fromExcel, "Excel");
                    Equal(text, E2kWriter.Write(fromExcel), "Excel gives the same .e2k");
                }
                finally { File.Delete(path); }
                Console.WriteLine($"      large model: {m.Points.Count} plan points, {physicalFrames} frames, {Physical.Areas(m).Count()} areas, {m.LoadPatterns.Count} patterns, {m.LoadCases.Count} cases, {m.Combos.Count} combinations ({Terms(m)} terms), {m.AreaLoads.Count + m.LineLoads.Count} loads; .e2k {text.Length / 1048576.0:0.0} MB {e2k}, .cpm {cpmTime}, Excel {Timed(w)}");
            }
            finally { E2kWriter.SavedAt = savedAt; }
        });

        yield return ("large model: the .s2k for SAP2000 holds every joint, frame, area, pattern, case, combination and load", () =>
        {
            var m = Large();
            var result = S2kWriter.Write(m);
            var tables = CsiTableText.Parse(result.Text);
            List<Dictionary<string, string>> T(string name) => tables.TryGetValue(name, out var rows) ? rows : [];
            Equal(Physical.Frames(m).Count(), result.Frames, "frames written");
            Equal(Physical.Frames(m).Count(), T("CONNECTIVITY - FRAME").Count, "frame rows");
            Equal(Physical.Areas(m).Count(), T("CONNECTIVITY - AREA").Count, "area rows");
            Equal(result.Joints, T("JOINT COORDINATES").Count, "joint rows");
            Equal(m.LoadPatterns.Count, T("LOAD PATTERN DEFINITIONS").Count, "load patterns");
            Equal(m.LoadCases.Count, T("LOAD CASE DEFINITIONS").Count, "load cases");
            var combos = T("COMBINATION DEFINITIONS");
            Equal(m.Combos.Count, combos.Select(r => r.GetValueOrDefault("ComboName")).Distinct().Count(), "combinations");
            Equal(Terms(m), combos.Count(r => r.ContainsKey("CaseName")), "combination terms");
            Equal(m.LineLoads.Count, T("FRAME LOADS - DISTRIBUTED").Count, "frame loads");
            Equal(m.AreaLoads.Count, T("AREA LOADS - UNIFORM").Count, "area loads");
            Console.WriteLine($"      .s2k: {result.Text.Length / 1048576.0:0.0} MB, {result.Joints} joints, {result.Frames} frames, {result.Areas} areas, {combos.Count} combination rows");
        });

        yield return ("large model: the .f2k for SAFE holds one floor (its slabs, beams, columns below and loads) and every pattern and linear combination", () =>
        {
            var m = Large();
            var result = F2kWriter.Write(m);
            var tables = CsiTableText.Parse(result.Text);
            List<Dictionary<string, string>> T(string name) => tables.TryGetValue(name, out var rows) ? rows : [];
            // SAFE models one floor: the busiest story goes in, the others do not (said in the notes).
            Equal(15 * 15, result.Slabs, "the slabs of one story");
            Equal(m.LoadPatterns.Count, T("LOAD PATTERN DEFINITIONS").Count, "load patterns");
            var combos = T("LOAD COMBINATION DEFINITIONS").Select(r => r.GetValueOrDefault("Name") ?? r.GetValueOrDefault("Combo")).Where(n => n is not null).Distinct().Count();
            Console.WriteLine($"      .f2k: story {result.Story}, {result.Slabs} slabs, {result.Beams} beams, {result.Columns} columns, {result.Loads} loads, {combos} combinations of {m.Combos.Count}; notes: {string.Join(" | ", result.Notes.Take(3))}");
            Check(combos >= m.Combos.Count(c => c.Lines.Any(l => E2kText.Value(l, "LOADCASE") is not null)), $"every combination of load cases is in the .f2k ({combos})");
        });

        yield return ("large model: the review pack of the Modeler's model holds every joint, frame, area, case and combination", () =>
        {
            var m = Large();
            var link = new OfflineEtabs(m);
            var built = Pack.Build(link, [], [], [], null, null, withTables: false);
            Equal(Physical.Frames(m).Count(), built.Frames, "frames in the pack");
            Equal(Physical.Areas(m).Count(), built.Areas, "areas in the pack");
            Equal(m.LoadCases.Count, built.Content["model"]!["load_cases"]!.AsArray().Count, "load cases in the pack");
            Equal(m.Combos.Count, built.Content["model"]!["combinations"]!.AsArray().Count, "combinations in the pack");
            Equal(link.Points().Count, built.Content["model"]!["points"]!.AsArray().Count, "joints in the pack");
            Console.WriteLine($"      pack: {built.Zip.Length / 1048576.0:0.0} MB zipped, {link.Points().Count} joints");
        });

        yield return ("the load assignment tables of a large run come from the model that ran, and the program is asked for one with a load not known here", () =>
        {
            var m = Templates.ConcreteFrame("Loads", [6.0], [5.0], 1, 3.2);
            m.LineLoads.Clear(); m.AreaLoads.Clear(); m.PointLoads.Clear();
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam);
            var slab = m.AreaAssigns.First(a => m.Area(a.Label)!.Kind == AreaKind.Floor);
            void Beam(params string[] tokens) => m.LineLoads.Add(new LineLoad { Object = beam.Label, Story = beam.Story, Tokens = [.. tokens] });
            void Slab(params string[] tokens) => m.AreaLoads.Add(new AreaLoad { Object = slab.Label, Story = slab.Story, Tokens = [.. tokens] });
            Beam("TYPE", "\"UNIFF\"", "DIR", "\"GRAV\"", "LC", "\"Dead\"", "FVAL", "4.5");
            Beam("TYPE", "\"TRAPM\"", "DIR", "\"1\"", "LC", "\"Live\"", "MSTART", "2", "MEND", "3", "RDSTART", "0.25", "RDEND", "0.5");
            Beam("TYPE", "\"TEMP\"", "LC", "\"Live\"", "T", "20");
            Slab("TYPE", "\"TEMP\"", "LC", "\"Live\"", "T", "-15");
            Slab("TYPE", "\"NONUNIF\"", "DIR", "\"3\"", "LC", "\"Live\"", "A", "0", "B", "0", "C", "-10", "D", "30", "RESTRICTION", "\"All\"");
            m.PointLoads.Add(new PointLoad { Object = "1", Story = beam.Story, Tokens = ["TYPE", "\"FORCE\"", "LC", "\"Dead\"", "FX", "7", "MZ", "-2"] });
            var link = new Listing(new OfflineEtabs(m), new()
            {
                ["Frame Assignments - Summary"] = new(["Story", "Label", "UniqueName"], [[beam.Story, beam.Label, "77"]]),
                ["Area Assignments - Summary"] = new(["Story", "Label", "UniqueName"], [[slab.Story, slab.Label, "88"]]),
                ["Joint Assignments - Summary"] = new(["Story", "Label", "UniqueName"], [[beam.Story, "1", "99"]]),
            });
            string Rows(JsonObject content, string table) => content["tables"]![table] is { } t ? string.Join(" / ", t["rows"]!.AsArray().Select(r => string.Join("|", r!.AsArray().Skip(2).Select(x => x!.ToString())))) : "none";
            string[] all = ["Frame Loads Assignments - Distributed", "Frame Loads Assignments - Temperature", "Area Load Assignments - Temperature", "Area Load Assignments - Non-uniform", "Joint Loads Assignments - Force"];
            JsonObject Built(StructuralModel? ran) { link.Asked.Clear(); link.Supports = 0; return Pack.Build(link, [], [], [], null, null, zip: false, instabilities: true, ran: ran).Content; }

            var own = Built(m);
            var supports = link.Supports; // those the pack shows
            Equal(Physical.Frames(m).Count(), own["instabilities"]!["checked"]!["frames"]!.GetValue<int>(), "frames checked");
            Equal("", string.Join(", ", link.Asked.Intersect(all)), "load tables asked of the program");
            Equal("77|Dead|Force|Gravity|Relative|0|1|0|6|4.5|4.5|| / 77|Live|Moment|Local-1|Relative|0.25|0.5|1.5|3|||2|3", Rows(own, all[0]), all[0]);
            Equal("77|Live|Temperature|20|No", Rows(own, all[1]), all[1]);
            Equal("88|Live|Temperature|-15|No", Rows(own, all[2]), all[2]);
            Equal("88|Live|Local-3|0|0|-10|30|Use All Values", Rows(own, all[3]), all[3]);
            Equal("99|Dead|7|0|0|0|0|-2|0|0", Rows(own, all[4]), all[4]);

            // A pack that is not of a large run asks the program for all of them.
            var theirs = Built(null);
            Equal(supports + link.Points().Count, link.Supports, "only another pack's instability check asks the program joint by joint");
            Equal(theirs["instabilities"]!["errors"]!.GetValue<int>(), own["instabilities"]!["errors"]!.GetValue<int>(), "errors found either way");
            Equal(all.Length, link.Asked.Intersect(all).Count(), "load tables asked without the model");
            // A direction not seen in the program's own rows, and a joint the program does not name: those two tables are asked for.
            Beam("TYPE", "\"UNIFF\"", "DIR", "\"XPROJ\"", "LC", "\"Dead\"", "FVAL", "1");
            m.PointLoads.Add(new PointLoad { Object = "2", Story = beam.Story, Tokens = ["TYPE", "\"FORCE\"", "LC", "\"Dead\"", "FX", "7"] });
            Built(m);
            Equal(all[0] + ", " + all[4], string.Join(", ", all.Intersect(link.Asked)), "asked for what is not known");
            // Tables in other units than the model's are the program's to give.
            link.Force = "N";
            Built(m);
            Equal(all.Length, link.Asked.Intersect(all).Count(), "load tables asked in other units");
        });

        yield return ("a large run asks for a table of the modes with only the modal cases, and reads a table the time limit ended once, with no combination (2026-12-24)", () =>
        {
            var link = new ModalTables(new OfflineEtabs(Templates.ConcreteFrame("Modes", [6.0], [5.0], 1, 3.2)));
            var content = Pack.Build(link, [], [], [], null, null, zip: false).Content;
            string Asked(string table) => string.Join("; ", link.Asked.Where(a => a.StartsWith(table + "|", StringComparison.Ordinal)).Select(a => a.Split('|')[1]));
            Equal("MODAL", Asked("Modal Participation Factors"), "the factors, for the modal case");
            Equal("MODAL", Asked("Modal Direction Factors"), "the directions, for the modal case");
            Equal("DEAD+LIVE+MODAL+ULT", Asked("Diaphragm Forces"), "any other table, for everything");
            Equal("Modal Direction Factors", link.Asked[^1].Split('|')[0], "the slow one last");

            // A run with a time limit leaves the slow one until after its checks, and then waits longer for it than for another call.
            var limit = Pack.ResultsBudget;
            try
            {
                Pack.ResultsBudget = TimeSpan.FromMinutes(6);
                link.Asked.Clear();
                var run = Pack.Build(link, [], [], [], null, null, zip: false).Content;
                Equal("", Asked("Modal Direction Factors"), "not read in the pack of a large run");
                Check(run["manifest"]!["left_out_for_time"]!.AsArray().Any(n => n!.ToString() == "Modal Direction Factors"), "named to be read later");
                Check(ResultsCheck.ReadCutForCases(link, run, null, slow: true).Contains("Modal Direction Factors"), "and read then");
            }
            finally { Pack.ResultsBudget = limit; }
            using (var com = new ComEtabs(CsiProgram.Etabs, () => new object()))
            {
                using (ResultsCheck.Longer(com, ResultsCheck.DirectionMost)) Check(com.CallLimit > TimeSpan.FromSeconds(268), "ETABS came back in 268 seconds");
                Equal(TimeSpan.FromMinutes(3), com.CallLimit, "the usual limit again");
            }

            // The time limit ended four of them.
            string[] cut = ["Modal Direction Factors", "Analysis Messages", "Modal Participation Factors", "Joint Displacements"];
            foreach (var name in cut) ((JsonObject)content["tables"]!).Remove(name);
            content["manifest"]!["left_out_for_time"] = new JsonArray(cut.Select(n => (JsonNode)n).ToArray());
            link.Asked.Clear();
            Equal(4, ResultsCheck.ReadCutForCases(link, content).Count, "read again");
            Equal("MODAL", Asked("Modal Participation Factors"), "the factors again");
            Equal("DEAD+LIVE+MODAL", Asked("Analysis Messages"), "one read, no combination");
            Equal("DEAD; LIVE; MODAL", Asked("Joint Displacements"), "a joint table, a load case at a time, no combination");
            Equal("Modal Direction Factors", link.Asked[^1].Split('|')[0], "the slow one last again");

            // The run reads the ones the program may not come back from after its checks (the large timed run of 2026-12-24).
            string[] slow = ["Joint Displacements (Including Internal Mesh Joints)", "Modal Direction Factors", "Joint Design Reactions"];
            string[] both = [slow[0], "Analysis Messages", slow[1], slow[2], "Joint Displacements"];
            foreach (var name in both) ((JsonObject)content["tables"]!).Remove(name);
            content["manifest"]!["left_out_for_time"] = new JsonArray(both.Select(n => (JsonNode)n).ToArray());
            link.Asked.Clear();
            Equal("Analysis Messages", string.Join(", ", ResultsCheck.ReadCutForCases(link, content, null, slow: false)), "before the checks");
            Check(!link.Asked.Any(a => slow.Contains(a.Split('|')[0])), "a slow table asked before the checks");
            Equal(4, content["manifest"]!["left_out_for_time"]!.AsArray().Count, "still named as not read");
            link.Asked.Clear();
            link.Silent = slow[0] + "|LIVE";
            Equal("Joint Design Reactions, Joint Displacements, Modal Direction Factors, " + slow[0], string.Join(", ", ResultsCheck.ReadCutForCases(link, content, null, slow: true)), "after the checks, the one that did not come back last");
            Equal(2, content["tables"]![slow[0]]!["rows"]!.AsArray().Count, "the load cases that came back are kept");
            // One that takes too long keeps the load cases it had time for, and names the others.
            ((JsonObject)content["tables"]!).Remove("Joint Design Reactions");
            content["manifest"]!["left_out_for_time"] = new JsonArray("Joint Design Reactions");
            var most = ResultsCheck.SlowMost;
            try
            {
                ResultsCheck.SlowMost = TimeSpan.FromMilliseconds(150);
                link.Wait = 200;
                ResultsCheck.ReadCutForCases(link, content, null, slow: true);
            }
            finally { ResultsCheck.SlowMost = most; link.Wait = 0; }
            Equal(1, content["tables"]!["Joint Design Reactions"]!["rows"]!.AsArray().Count, "the load case there was time for");
            Check(content["manifest"]!["notes"]!.AsArray().Any(n => n!.ToString().Contains("'Joint Design Reactions' is without LIVE (no time left), MODAL (no time left)", StringComparison.Ordinal)), "the others are named");
            Check(!Pack.PastBudget(), "no limit is left behind");
            Check(ResultsCheck.Run(link, content, [], [], new HashSet<string>()).Lines.Any(l => l.StartsWith("'Joint Design Reactions'", StringComparison.Ordinal) && l.Contains("without LIVE", StringComparison.Ordinal)), "the check says the table is not whole");
            // Every table is named once by the check, from the list read before the program stopped answering.
            var known = link.Tables();
            link.Silent = "";
            Check(ResultsCheck.Run(link, content, [], [], new HashSet<string>(), known).Lines.Count > 0 && link.ListsAfter == 0, "the check asks a program that no longer answers");
        });

        yield return ("the large model's Diaphragm Forces is whole: 109 load cases listed, 77 with rows and 32 without, the program's own two in no table, the last 8 asked past the time limit (2026-12-31)", () =>
        {
            // ETABS's own answer for that model: 109 load cases in Base Reactions, 32 of them with no rows in this table, 8 of those the last ones asked for.
            var link = new LastCases(new OfflineEtabs(Templates.ConcreteFrame("Last", [6.0], [5.0], 1, 3.2)));
            var bases = new JsonObject { ["fields"] = new JsonArray("OutputCase", "CaseType", "FX", "FZ"), ["rows"] = new JsonArray(LastCases.Listed.Select(c => (JsonNode)new JsonArray(c, "LinStatic", "0", LastCases.Loaded(c) ? "10" : "0")).ToArray()) };
            var held = new JsonObject { ["fields"] = new JsonArray("Story", "OutputCase", "CaseType", "P"), ["rows"] = new JsonArray(LastCases.Listed.Take(65).Select(c => (JsonNode)new JsonArray("S1", c, "LinStatic", "10")).ToArray()) };
            var content = new JsonObject { ["tables"] = new JsonObject { ["Base Reactions"] = bases, ["Diaphragm Forces"] = held }, ["manifest"] = new JsonObject { ["notes"] = new JsonArray("'Diaphragm Forces' was read for 65 of 111 load cases; left out: C66 and 45 more. Open it in ETABS for those.") } };
            var most = ResultsCheck.LeftMost;
            // Time for the first two calls only: 40 of the 44 load cases left, the last 4 past the limit.
            ResultsCheck.LeftMost = TimeSpan.FromMilliseconds(300);
            try { Equal("Diaphragm Forces", string.Join(", ", ResultsCheck.ReadLeftCases(link, content, new Dictionary<string, Combos.Def>())), "read on"); } finally { ResultsCheck.LeftMost = most; }
            Equal(77, content["tables"]!["Diaphragm Forces"]!["rows"]!.AsArray().Count, "the load cases with rows");
            Equal(0, content["manifest"]!["notes"]!.AsArray().Count(n => n!.ToString().Contains("was read for", StringComparison.Ordinal)), "nothing named as not read");
            Equal(44, link.Asked.Sum(a => a.Count), "each of the others asked for once");
            Check(!link.Asked.Any(a => a.Any(c => c.StartsWith('~'))), "the program's own load cases are not asked for");
        });

        yield return ("a table of sums the time ended has its combinations, one ended part way is read on, and a design table listed late is read (large model, 2026-12-31)", () =>
        {
            var link = new SumTables(new OfflineEtabs(Templates.ConcreteFrame("Sums", [6.0], [5.0], 1, 3.2)));
            var defs = new Dictionary<string, Combos.Def> { ["ULT"] = new("ULT", "linear", [new("DEAD", false, 1.2), new("LIVE", false, 1.6)]) };
            string Rows(JsonObject c, string table) => string.Join("; ", c["tables"]![table]!["rows"]!.AsArray().Select(r => r![1] + "=" + r[3]));
            static JsonObject Held(params (string, string)[] rows) => new()
            {
                ["fields"] = new JsonArray("Pier", "OutputCase", "CaseType", "P"),
                ["rows"] = new JsonArray(rows.Select(r => (JsonNode)new JsonArray("P1", r.Item1, r.Item1 == "ULT" ? "Combination" : "LinStatic", r.Item2)).ToArray()),
            };
            var content = new JsonObject { ["tables"] = new JsonObject { ["Diaphragm Forces"] = Held(("DEAD", "10")), ["Story Forces"] = Held(("DEAD", "10")) }, ["manifest"] = new JsonObject
            {
                ["left_out_for_time"] = new JsonArray("Pier Forces"),
                ["notes"] = new JsonArray("'Diaphragm Forces' was read for 1 of 2 load cases and combinations in 3.0 minutes, the most one table may take; left out: LIVE. Open it in ETABS for those."),
                ["design"] = new JsonObject { ["not_run"] = new JsonArray("Shear Wall Pier Design", "Steel Frame Design") },
            } };
            Equal("Pier Forces", string.Join(", ", ResultsCheck.ReadCutForCases(link, content, null, false, defs)), "the table there was no time for");
            Equal("DEAD=10; LIVE=5; ULT=20", Rows(content, "Pier Forces"), "with its combination built");
            // The forces of the design are of its combinations, read last; a table that gives none stays named as not read.
            content["manifest"]!["left_out_for_time"] = new JsonArray("Design Forces - Piers", "Design Forces - Spandrels");
            Equal("", string.Join(", ", ResultsCheck.ReadCutForCases(link, content, null, false, defs)), "not among the fast ones");
            Equal("Design Forces - Piers", string.Join(", ", ResultsCheck.ReadCutForCases(link, content, null, true, defs)), "read last");
            Check(link.Asked.Contains("Design Forces - Piers|ULT"), "for the combinations");
            Equal("Design Forces - Spandrels", string.Join(", ", content["manifest"]!["left_out_for_time"]!.AsArray().Select(n => n!.ToString())), "the one without rows is not shown empty");
            content["manifest"]!.AsObject().Remove("left_out_for_time");
            var most0 = ResultsCheck.LeftMost;
            ResultsCheck.LeftMost = TimeSpan.Zero;
            try { Equal("Diaphragm Forces", string.Join(", ", ResultsCheck.ReadLeftCases(link, content, defs)), "only the one ended part way"); } finally { ResultsCheck.LeftMost = most0; }
            // Past the time limit too, as the last load cases have no load and fit in one call; the program's own load cases are not asked for.
            Equal("DEAD=10; LIVE=5; ULT=20", string.Join("; ", content["tables"]!["Diaphragm Forces"]!["rows"]!.AsArray().Select(r => r![1] + "=" + r[4])), "whole now, the columns put together by name");
            Equal("LIVE", link.Asked[^1].Split('|')[1], "only the load case left out is asked for");
            Check(!content["manifest"]!["notes"]!.AsArray().Any(n => n!.ToString().Contains("was read for", StringComparison.Ordinal)), "no longer named as cut");
            Equal("Shear Wall Pier Design Summary - ACI 318-19", string.Join(", ", ResultsCheck.ReadLateDesigns(link, content, link.Tables())), "the design table listed late");
            Equal("Steel Frame Design", string.Join(", ", content["manifest"]!["design"]!["not_run"]!.AsArray().Select(n => n!.ToString())), "the walls are no longer named as not designed");
            Check(content["manifest"]!["design"]!["pier"] is JsonObject, "and where they come from is said");
            Equal(0, ResultsCheck.ReadLateDesigns(link, content, link.Tables()).Count, "read once");
            // A wall bay named by a number is a name, not a value to add up.
            var bays = CsiProMax.Assistant.Tools.Combos.WithCombos(new(["Story", "WallBay", "UniqueName", "OutputCase", "CaseType", "FX"], [["S1", "7", "9", "DEAD", "LinStatic", "10"], ["S1", "7", "9", "LIVE", "LinStatic", "5"]]), defs, ["ULT"], [], "Integrated Wall Reactions");
            Equal("S1 7 9 ULT Combination 20", string.Join(" ", bays.Rows[^1]), "the wall bay's combination");
            // A combination has the joints of all its load cases, and a load case without a load adds nothing: it is not one that was not read.
            string[] fields = ["Joint", "OutputCase", "CaseType", "StepType", "FX"];
            var three = new TableData(fields, [["1", "A", "LinStatic", "", "10"], ["1", "B", "LinStatic", "", "5"], ["2", "B", "LinStatic", "", "7"]]);
            var sums = new Dictionary<string, Combos.Def> { ["SUM"] = new("SUM", "linear", [new("A", false, 1), new("B", false, 2), new("IDLE", false, 1)]), ["ENV"] = new("ENV", "envelope", [new("SUM", true, 1), new("A", false, 1)]) };
            // combinations within combinations use one another's columns again, and keep their values (F133, 2027-01-02)
            sums["DEEP"] = new("DEEP", "linear", [new("ENV", true, 1), new("SUM", true, 1), new("A", false, 1), new("ENV", true, -1)]);
            Equal("1 Max 40; 1 Min 20; 2 Max 28; 2 Min 0", string.Join("; ", CsiProMax.Assistant.Tools.Combos.WithCombos(three, sums, ["DEEP"], [], "Joint Reactions", ["IDLE"]).Rows.Where(r => r[1] == "DEEP")
                .Select(r => $"{r[0]} {r[3]} {r[4]}").Order(StringComparer.Ordinal)), "a combination of combinations");
            string Made(IReadOnlyCollection<string>? idle) => string.Join("; ", CsiProMax.Assistant.Tools.Combos.WithCombos(three, sums, ["SUM", "ENV"], [], "Story Forces", idle).Rows.Skip(3).Select(r => $"{r[1]} {r[0]} {r[3]} {r[4]}".Replace("  ", " ")));
            Equal("SUM 1 20; SUM 2 14; ENV 1 Max 20; ENV 1 Min 10; ENV 2 Max 14; ENV 2 Min 0", Made(["IDLE"]), "every joint, the idle load case as nothing");
            Equal("", Made(null), "one that was not read stays not built");
            Equal(1, CsiProMax.Assistant.Tools.Combos.CompareRows(fields, [["1", "SUM", "Combination", "", "20"]], new TableData(fields, [["1", "SUM", "Combination", "", "20"], ["2", "SUM", "Combination", "", "14"], ["3", "SUM", "Combination", "", "0"]])).Only, "a row only the program has is counted");
            // No more combinations than there is room for; the others are named.
            var most = CsiProMax.Assistant.Tools.Combos.MostBuilt;
            try
            {
                CsiProMax.Assistant.Tools.Combos.MostBuilt = 0;
                var notes = new List<string>();
                Equal(2, CsiProMax.Assistant.Tools.Combos.WithCombos(link.ReadTable("Pier Forces", ["DEAD", "LIVE"], []), defs, ["ULT"], notes, "Pier Forces").Rows.Count, "none built without room");
                Check(notes.Any(n => n.Contains("1 combinations left out", StringComparison.Ordinal) && n.Contains("ULT", StringComparison.Ordinal)), "and named");
            }
            finally { CsiProMax.Assistant.Tools.Combos.MostBuilt = most; }
        });

        yield return ("a large SAP2000 run reads no joint or member table it has already, and the frame stresses a load case at a time without the modes that would not come back (P01, 2026-12-24)", () =>
        {
            var link = new SapResults(new OfflineEtabs(Templates.ConcreteFrame("Sap", [6.0], [5.0], 1, 3.2)));
            JsonObject Built(Func<TableName, bool>? later) { link.Asked.Clear(); return Pack.Build(link, [], [], [], null, null, zip: false, later: later, objectCasesOnly: true).Content; }
            string Stresses() => string.Join(", ", link.Asked.Where(a => a.StartsWith("Element Stresses - Frames", StringComparison.Ordinal)).Select(a => a.Split('|')[1]));

            var content = Built(t => Pack.Later(t) && NumericResults.CallFor(t.Name) is not null);
            Equal("", string.Join(", ", link.Asked.Where(a => NumericResults.CallFor(a.Split('|')[0]) is not null)), "asked again");
            Check(link.Asked.Any(a => a.StartsWith("Assembled Joint Masses", StringComparison.Ordinal)), "the tables that are not read later are still read");
            Equal(4, content["manifest"]!["deferred"]!.AsArray().Count, "read when they are opened");
            Equal("DEAD, LIVE, WIND", Stresses(), "the stresses, a load case at a time, no combination");
            Equal(2 * SapResults.Many, content["tables"]!["Element Stresses - Frames"]!["rows"]!.AsArray().Count + (content["tables"]!["Element Stresses - Frames"]!["left_out"]?.GetValue<int>() ?? 0), "the two load cases that came back are kept");
            var said = string.Join(" ", content["manifest"]!["notes"]!.AsArray().Select(n => n!.ToString()));
            Check(said.Contains("without WIND (it did not come back), MODAL (12 modes", StringComparison.Ordinal), "what is missing is named: " + said);
            // Without the tables read later, as a small model's pack: they are all read.
            Built(null);
            Equal(4, link.Asked.Select(a => a.Split('|')[0]).Where(a => NumericResults.CallFor(a) is not null).Distinct().Count(), "a pack that reads everything");
        });

        yield return ("the joints, frames and areas are read once for all the packs of a run, and again after it", () =>
        {
            using var com = new ComEtabs(CsiProgram.Sap2000, () => new object());
            var link = new CsiProMax.Assistant.Sap2000.SapLink(com);
            var read = 0;
            List<string> Read() { read++; return []; }
            using (PackSession.Start(link))
            {
                for (var pack = 0; pack < 3; pack++) using (PackSession.Start(link)) PackSession.Keep(link, "frames", Read);
                PackSession.Forget(link); // the output options changed, not the model
                PackSession.Keep(link, "frames", Read);
                Equal(1, read, "reads in the run");
                PackSession.Keep(link, "areas", Read);
                Equal(2, read, "another thing is read on its own");
            }
            PackSession.Keep(link, "frames", Read);
            Equal(3, read, "after the run");
        });
    }

    /// <summary>Tables of the modes beside others, and which load cases and combinations each was asked for.</summary>
    sealed class ModalTables(ICsiLink inner) : TesterBugTests.Forward(inner)
    {
        internal readonly List<string> Asked = [];
        /// <summary>The table and load case that does not come back; empty: the program answers nothing any more.</summary>
        internal string? Silent;
        internal int ListsAfter, Wait;
        public override IReadOnlyList<string> LoadCases() => ["DEAD", "LIVE", "MODAL"];
        public override IReadOnlyList<string> Combos() => ["ULT"];
        public override IReadOnlyList<TableName> Tables()
        {
            if (Silent == "") ListsAfter++;
            return [.. new[] { "Modal Direction Factors", "Diaphragm Forces", "Analysis Messages", "Modal Participation Factors", "Joint Displacements",
                "Modal Periods And Frequencies", "Joint Design Reactions", "Joint Displacements (Including Internal Mesh Joints)" }.Select(n => new TableName(n, n, false, 0))];
        }
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
        {
            Asked.Add($"{key}|{string.Join("+", (cases ?? []).Concat(combos ?? []))}");
            Thread.Sleep(Wait);
            if (Asked[^1] == Silent) throw new EtabsException("it did not come back");
            return new(["Case", "Mode"], [[key.StartsWith("Modal", StringComparison.Ordinal) ? "MODAL" : "DEAD", "1"]]);
        }
    }

    /// <summary>A large model's load cases, two of them the program's own, a third without a load; 200 ms for each call.</summary>
    sealed class LastCases(ICsiLink inner) : TesterBugTests.Forward(inner)
    {
        internal static readonly string[] Listed = [.. Enumerable.Range(1, 109).Select(i => "C" + i)];
        internal static bool Loaded(string c) => !c.StartsWith('~') && int.Parse(c[1..]) <= 77;
        internal readonly List<IReadOnlyList<string>> Asked = [];
        public override IReadOnlyList<string> LoadCases() => ["~P-Delta", "~LLRF", .. Listed];
        public override IReadOnlyList<string> Combos() => [];
        public override IReadOnlyList<TableName> Tables() => [new TableName("Diaphragm Forces", "Diaphragm Forces", false, 0)];
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
        {
            Asked.Add([.. cases ?? []]);
            Thread.Sleep(200);
            return new(["Story", "OutputCase", "CaseType", "P"], (cases ?? []).Where(Loaded).Select(c => new[] { "S1", c, "LinStatic", "10" }).ToArray());
        }
    }

    /// <summary>Two tables of sums and a wall design table.</summary>
    sealed class SumTables(ICsiLink inner) : TesterBugTests.Forward(inner)
    {
        internal readonly List<string> Asked = [];
        public override IReadOnlyList<string> LoadCases() => ["DEAD", "LIVE"];
        public override IReadOnlyList<string> Combos() => ["ULT"];
        public override IReadOnlyList<TableName> Tables() => [.. new[] { "Pier Forces", "Diaphragm Forces", "Story Forces", "Shear Wall Pier Design Summary - ACI 318-19", "Design Forces - Piers", "Design Forces - Spandrels" }.Select(n => new TableName(n, n, false, 0)),
            new TableName("Steel Frame Design Summary - AISC 360-22", "Steel Frame Design Summary - AISC 360-22", true, 0)];
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
        {
            Asked.Add($"{key}|{string.Join("+", (cases ?? []).Concat(combos ?? []))}");
            if (key.StartsWith("Design Forces", StringComparison.Ordinal)) return new(["Pier", "Combo", "P"], key.EndsWith("Piers", StringComparison.Ordinal) ? (combos ?? []).Select(c => new[] { "P1", c, "20" }).ToArray() : []);
            if (key.Contains("Design", StringComparison.Ordinal)) return new(["Pier", "DCRatio"], [["P1", "0.5"]]);
            // A load case with steps has a column more than the others, as ETABS gives it.
            if (key == "Diaphragm Forces" && cases is ["LIVE"]) return new(["Pier", "OutputCase", "CaseType", "StepType", "P"], [["P1", "LIVE", "LinStatic", "", "5"]]);
            return new(["Pier", "OutputCase", "CaseType", "P"], (cases ?? []).Select(c => new[] { "P1", c, "LinStatic", c == "DEAD" ? "10" : "5" }).ToArray());
        }
    }

    /// <summary>SAP2000's joint and member tables of a large model: one load case does not come back.</summary>
    sealed class SapResults(ICsiLink inner) : TesterBugTests.Forward(inner)
    {
        internal const int Many = 130_000;
        internal readonly List<string> Asked = [];
        private static readonly string[] Row = ["1", "2"];
        private static readonly IReadOnlyList<string[]> Big = Enumerable.Repeat(Row, Many).ToArray();
        public override CsiProgram Program => CsiProgram.Sap2000;
        public override IReadOnlyList<string> LoadCases() => ["MODAL", "DEAD", "LIVE", "WIND"];
        public override IReadOnlyList<string> Combos() => ["ULT"];
        public override IReadOnlyList<TableName> Tables() => [.. new[] { "Joint Displacements", "Joint Reactions", "Element Forces - Frames", "Element Joint Forces - Frames",
            "Element Stresses - Frames", "Assembled Joint Masses", "Modal Periods And Frequencies" }.Select(n => new TableName(n, n, false, 0))];
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
        {
            var asked = string.Join("+", (cases ?? []).Concat(combos ?? []));
            Asked.Add($"{key}|{asked}");
            if (key.StartsWith("Modal", StringComparison.Ordinal)) return new(["OutputCase", "StepNum"], Enumerable.Range(1, 12).Select(i => new[] { "MODAL", i.ToString() }).ToArray());
            if (!key.StartsWith("Element Stresses", StringComparison.Ordinal)) return new(["Joint", "U1"], [Row]);
            return asked == "WIND" ? throw new EtabsException("it did not come back") : new(["Frame", "S11"], Big);
        }
    }

    /// <summary>A link that lists the load assignment tables with one row each, and says which tables it was asked for.</summary>
    sealed class Listing(ICsiLink inner, Dictionary<string, TableData> summaries) : TesterBugTests.Forward(inner)
    {
        internal readonly List<string> Asked = [];
        internal string? Force;
        internal int Supports;
        public override bool[] Restraint(string point) { Supports++; return base.Restraint(point); }
        private static readonly string[] Loads = ["Frame Loads Assignments - Distributed", "Frame Loads Assignments - Temperature", "Area Load Assignments - Temperature", "Area Load Assignments - Non-uniform", "Joint Loads Assignments - Force"];
        public override ModelInfo Info() => Force is null ? base.Info() : base.Info() with { Force = Force };
        public override IReadOnlyList<TableName> Tables() => [.. Loads.Concat(summaries.Keys).Select(n => new TableName(n, n, false, 2))];
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
        {
            Asked.Add(key);
            return summaries.GetValueOrDefault(key) ?? new TableData(["UniqueName", "LoadPattern"], [["1", "asked"]]);
        }
    }
}
