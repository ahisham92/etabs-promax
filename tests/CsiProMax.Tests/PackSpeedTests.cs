using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using System.Text.Json.Nodes;

/// <summary>
/// The review pack in minutes, not 30-60 (Ahmed, 2026-11-27): while a pack is written the program lists its tables once
/// and gives each table once, and the pack says where its time went.
/// </summary>
static class PackSpeedTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}");
    }

    /// <summary>A program that gives a link table's combinations, with one column more than its load cases have.</summary>
    sealed class CombinationsLink() : TesterBugTests.Forward(new MemoryEtabs())
    {
        public int Asked;
        /// <summary>Combinations asked for without a load case give nothing of theirs: none (false) or the rows of the modal case (true).</summary>
        public bool? Stale;
        public override IReadOnlyList<TableName> Tables() => [new("Element Forces - Links", "Element Forces - Links", false, 0), new("Base Reactions", "Base Reactions", false, 0)];
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
        {
            Asked++;
            if (Stale is { } modal && cases is not { Count: > 0 })
                return key == "Base Reactions" ? new(["OutputCase", "StepType", "XCentroidFX"], modal ? [["Modal", "Mode", "3"]] : [])
                    : new(["UniqueName", "OutputCase", "CaseType", "StepNumber", "FX"], modal ? [["1", "Modal", "LinModEigen", "1", "9"]] : []);
            if (key == "Joint Design Reactions") return new(["UniqueName", "OutputCase", "CaseType", "FX"], [["1", "Dead", "LinStatic", "5"], ["1", "ADD", "Combination", "6"]]);
            if (key == "Base Reactions") return new(["OutputCase", "StepType", "XCentroidFX"], [["ADD", "", "15.3"], ["ENV", "Max", "0"]]);
            return new(["Link", "OutputCase", "StepType", "P"], [["K1", "ADD", "", "6"], ["K1", "ENV", "Max", "5"]]);
        }
    }

    sealed class CopyWindow(ICsiLink link, string path) : IScratchWindow
    {
        public int Closed;
        public ICsiLink Link => link;
        public string ModelPath => path;
        public string Close() { Closed++; return "closed without saving"; }
        public void Dispose() { }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("tables of the Run: a table that fails does not leave the next ones without their load cases, a soil pressure in N, mm has all its digits (F68, F69, 2027-01-02)", () =>
        {
            foreach (var follows in new[] { true, false })
            {
                var model = new CpmFakes.SoilModel(); model.Tables.Follows = follows;
                using var link = new ComEtabs(CsiProgram.Sap2000, () => model);
                var data = link.ReadTable("Soil Pressures", ["DEAD"], []);
                Check(data.Rows[0][1] == (follows ? "-0.004208" : "-0.0042") && data.Rows[0][2] == "36000" && data.Rows[1][1] == "0" && model.Tables.Units == 9, string.Join("|", data.Rows[0]));
                link.ReadTable("Soil Pressures", ["DEAD"], []);
                Check(model.Tables.Selected == 1, "the same selection is set once");
                try { link.ReadTable("Broken", ["DEAD"], []); Check(false, "it fails"); } catch (Exception ex) when (ex.Message != "it fails") { }
                link.ReadTable("Soil Pressures", ["DEAD"], []);
                Check(model.Tables.Selected == 2, "after a table that failed it is set again");
            }
        });

        yield return ("tables of the Run: a case that did not finish is not asked of SAP2000's energy and plane tables, which stop at a message box (F131, 2027-01-02)", () =>
        {
            var model = new CpmFakes.SoilModel();
            using var link = new ComEtabs(CsiProgram.Sap2000, () => model);
            link.ReadTable("Element Nonlinear Energy By Group", ["DEAD", "NP2"], ["LIN", "ADD", "TOP"]);
            Equal("DEAD|LIN", model.Tables.Chosen, "only what has results");
            link.ReadTable("Joint Displacements", ["DEAD", "NP2"], ["ADD"]);
            Equal("DEAD,NP2|ADD", model.Tables.Chosen, "the other tables as before");
            Equal(0, link.ReadTable("Element Stresses - Area Planes", ["NP2"], ["ADD"]).Rows.Count, "nothing to ask for");
            Equal("DEAD,NP2|ADD", model.Tables.Chosen, "and nothing was asked");
        });

        yield return ("tables of the Run: links, panel zones and layers get their combinations from the program, all at once (F67, 2027-01-02)", () =>
        {
            var link = new CombinationsLink();
            var defs = Combos.Of([new() { Name = "ADD", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"Dead\"", "SF", "1.2"]] }, new() { Name = "ENV", Lines = [["TYPE", "\"Envelope\""], ["LOADCASE", "\"Dead\"", "SF", "1"]] }]);
            var content = new System.Text.Json.Nodes.JsonObject { ["tables"] = new System.Text.Json.Nodes.JsonObject { ["Element Forces - Links"] = Pack.TableJson("Element Forces - Links", new TableData(["Link", "OutputCase", "P"], [["K1", "Dead", "5"]]), 100, [], null) } };
            var said = JointTables.Combine(link, content, Path.GetTempPath(), defs);
            var table = content["tables"]!["Element Forces - Links"]!;
            Check(link.Asked == 1 && said.Count == 0 && table["fields"]!.ToJsonString() == "[\"Link\",\"OutputCase\",\"P\",\"StepType\"]"
                && table["rows"]!.ToJsonString() == "[[\"K1\",\"Dead\",\"5\",\"\"],[\"K1\",\"ADD\",\"6\",\"\"],[\"K1\",\"ENV\",\"5\",\"Max\"]]", table.ToJsonString() + string.Join("/", said));
            Check(JointTables.Combine(link, content, Path.GetTempPath(), defs).Count == 0 && link.Asked == 1, "they are there");
            // where the base reactions of a combination act comes from the program too (F71), and its panel zones' own table is taken (F70)
            content = new() { ["manifest"] = new System.Text.Json.Nodes.JsonObject { ["notes"] = new System.Text.Json.Nodes.JsonArray("'Base Reactions': XCentroidFX are where a resultant acts, not sums") },
                ["tables"] = new System.Text.Json.Nodes.JsonObject { ["Base Reactions"] = Pack.TableJson("Base Reactions", new TableData(["OutputCase", "StepType", "FX", "XCentroidFX"], [["Dead", "", "5", "1"], ["ADD", "", "6", ""], ["ENV", "Max", "5", ""]]), 100, [], null) } };
            JointTables.Combine(link, content, Path.GetTempPath(), defs);
            Check(content["tables"]!["Base Reactions"]!["rows"]!.ToJsonString() == "[[\"Dead\",\"\",\"5\",\"1\"],[\"ADD\",\"\",\"6\",\"15.3\"],[\"ENV\",\"Max\",\"5\",\"0\"]]" && content["manifest"]!["notes"]!.AsArray().Count == 0, content.ToJsonString());
            // a program that answers combinations asked for alone with the modal case's rows, or with none (F20 and F71 on the PC, 2027-01-02)
            foreach (var modal in new[] { false, true })
            {
                link = new CombinationsLink() { Stale = modal };
                content = new() { ["tables"] = new System.Text.Json.Nodes.JsonObject {
                    ["Base Reactions"] = Pack.TableJson("Base Reactions", new TableData(["OutputCase", "StepType", "FX", "XCentroidFX"], [["Dead", "", "5", "1"], ["ADD", "", "6", ""], ["ENV", "Max", "5", ""]]), 100, [], null),
                    ["Joint Design Reactions"] = Pack.TableJson("Joint Design Reactions", new TableData(["UniqueName", "OutputCase", "CaseType", "StepNumber", "FX"], [["1", "Dead", "LinStatic", "", "5"], ["1", "Modal", "LinModEigen", "1", "9"]]), 100, [], null) } };
                said = JointTables.Combine(link, content, Path.GetTempPath(), defs);
                Check(content["tables"]!["Base Reactions"]!["rows"]!.ToJsonString() == "[[\"Dead\",\"\",\"5\",\"1\"],[\"ADD\",\"\",\"6\",\"15.3\"],[\"ENV\",\"Max\",\"5\",\"0\"]]", content.ToJsonString());
                Check(content["tables"]!["Joint Design Reactions"]!["rows"]!.ToJsonString() == "[[\"1\",\"Dead\",\"LinStatic\",\"\",\"5\"],[\"1\",\"Modal\",\"LinModEigen\",\"1\",\"9\"],[\"1\",\"ADD\",\"Combination\",\"\",\"6\"]]"
                    && said.Any(l => l.StartsWith("Not read: Joint Design Reactions for ENV")), content.ToJsonString() + string.Join("/", said));
            }
            Equal("input", PackTables.Kind(new("Generated Panel Zone Properties", "Generated Panel Zone Properties", false, 0)), "the panel zones ETABS made");
        });

        yield return ("pack speed: the large model of the field test is written for ETABS, SAP2000 and SAFE, with thousands of frames and slabs", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "cpm-large-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (var program in CsiProgram.All)
                {
                    var model = PackSpeedField.LargeModel(program, Path.Combine(dir, program.Key));
                    Check(model.Frames().Count >= 1000 || program.Key == CsiProgram.Safe.Key && model.Frames().Count >= 400, $"{program.Name}: {model.Frames().Count} frames");
                    Check(model.Areas().Count >= 400, $"{program.Name}: {model.Areas().Count} slabs");
                    var file = model.WriteForRun(Path.Combine(dir, program.Key, "run", "cpm-large-pack.e2k"));
                    Check(File.Exists(file) && new FileInfo(file).Length > 10000, $"{program.Name}: the run file {file}");
                    var ext = program.Key == CsiProgram.Sap2000.Key ? ".s2k" : program.Key == CsiProgram.Safe.Key ? ".f2k" : ".e2k";
                    Equal(ext, Path.GetExtension(file), $"{program.Name}: the file the program opens");
                }
            }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        });
        yield return ("pack speed: a pack after a run is read from a copy of the model and its results in a hidden program, which is closed, and the copy removed", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "cpm-copy-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var oldRoot = CsiProMax.Assistant.Packs.PackCopy.Root;
            var oldStart = CsiProMax.Assistant.Packs.PackCopy.Start;
            try
            {
                var model = Path.Combine(dir, "Tower.EDB");
                foreach (var f in new[] { "Tower.EDB", "Tower.Y01", "Tower.LOG", "Tower.cpmx", "Tower viewer.html", "Other.EDB" }) File.WriteAllText(Path.Combine(dir, f), f);
                var names = CsiProMax.Assistant.Packs.PackCopy.FilesOf(model).Select(Path.GetFileName).OrderBy(n => n).ToList();
                Equal("Tower.EDB,Tower.LOG,Tower.Y01", string.Join(",", names), "the model's own files");
                CsiProMax.Assistant.Packs.PackCopy.Root = Path.Combine(dir, "copies");
                CopyWindow? window = null;
                string? opened = null;
                CsiProMax.Assistant.Packs.PackCopy.Start = (p, ctx, f) =>
                {
                    opened = f;
                    Check(File.Exists(Path.ChangeExtension(f, ".Y01")), "the results were copied beside the copy");
                    Check(!File.Exists(Path.ChangeExtension(f, ".cpmx")), "the pack is not copied");
                    var m = new MemoryEtabs { ModelFile = f };
                    m.AddFrame(0, 0, 0, 0, 0, 3, "C1");
                    m.Locked = true;
                    return window = new CopyWindow(m, f);
                };
                var got = CsiProMax.Assistant.Packs.PackCopy.Read(CsiProgram.Etabs, model, l => Pack.Build(l, [], [], [], null, null, fileAs: model));
                Check(got.Value is not null, "read: " + got.Said);
                Check(opened is not null && !opened.StartsWith(dir + Path.DirectorySeparatorChar + "Tower", StringComparison.Ordinal), "the copy, not the model, was opened");
                Equal(1, window!.Closed, "the hidden program is closed");
                Equal(model, got.Value!.Content["manifest"]!["file"]!.GetValue<string>(), "the pack names the engineer's model");
                Check(!Directory.EnumerateDirectories(Path.Combine(dir, "copies")).Any(), "the copy is removed");
                Equal("Tower.EDB", File.ReadAllText(model), "the model is untouched");

                CsiProMax.Assistant.Packs.PackCopy.Start = (p, ctx, f) => window = new CopyWindow(new MemoryEtabs { ModelFile = f }, f);
                var none = CsiProMax.Assistant.Packs.PackCopy.Read(CsiProgram.Etabs, model, l => Pack.Build(l, [], [], [], null, null));
                Check(none.Value is null && none.Said.Contains("without its analysis results"), "a copy with no results is said: " + none.Said);
                Equal(1, window!.Closed, "closed then too");
                CsiProMax.Assistant.Packs.PackCopy.Start = (p, ctx, f) => null;
                var refused = CsiProMax.Assistant.Packs.PackCopy.Read(CsiProgram.Sap2000, model, l => Pack.Build(l, [], [], [], null, null));
                Check(refused.Value is null && refused.Said.Contains("could not open the copy"), "no second program is said: " + refused.Said);
            }
            finally
            {
                CsiProMax.Assistant.Packs.PackCopy.Root = oldRoot;
                CsiProMax.Assistant.Packs.PackCopy.Start = oldStart;
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        });
        yield return ("run analysis: an answer other than 0 is decided by the program's own status of each load case (timed Run on Ahmed's PC, 2026-12-23)", () =>
        {
            JsonNode Run(CpmFakes.RunModel model, CsiProgram program)
            {
                using var link = new ComEtabs(program, () => model);
                return CsiProMax.Assistant.Tools.EtabsTools.RunAnalysis(program == CsiProgram.Sap2000 ? new CsiProMax.Assistant.Sap2000.SapLink(link) : link);
            }
            string Refused(CpmFakes.RunModel model)
            {
                try { Run(model, CsiProgram.Etabs); }
                catch (EtabsException ex) { return ex.Message; }
                throw new Exception("the run was taken as done");
            }
            foreach (var program in new[] { CsiProgram.Etabs, CsiProgram.Sap2000 })
            {
                var done = Run(new() { Answer = 1, Status = [4, 4, 1], Flags = [true, true, false] }, program);
                Check(done["answered"]!.GetValue<string>().StartsWith(program.Name + " answered 1", StringComparison.Ordinal) && done["answered"]!.GetValue<string>().Contains("all 2 load cases"), done.ToJsonString());
                Check(Run(new() { Status = [4, 4, 4] }, program)["answered"] is null, "an answer of 0 says nothing more");
            }
            Check(Refused(new() { Answer = 1, Status = [4, 3, 1], Flags = [true, true, false] }).Contains("Not finished: Live (stopped)."), "a case that stopped");
            Check(Refused(new() { Answer = 1, Status = [4, 4, 1] }).Contains("Not finished: Wind (not run)."), "a case that did not run");
            Check(Refused(new() { Answer = 1, Status = [4, 4, 4], Locked = false }).Contains("not locked"), "no results held");
            Check(Refused(new() { Answer = 1, Status = [] }).Contains("could not be read"), "no status");
        });
        yield return ("pack speed: in a read session the table list is asked for once, though the program refuses tables it lists", () =>
        {
            var model = new CpmFakes.PackTablesModel();
            using var link = new ComEtabs(CsiProgram.Etabs, () => model);
            using (PackSession.Start(link))
            {
                link.Tables();
                for (var i = 0; i < 20; i++) Equal(0, link.ReadTable("Refused " + (i % 4), null, null).Rows.Count, "a listed table the program refuses is empty");
                Equal(1, model.Tables.Listed, "GetAllTables calls in the session");
            }
            link.ReadTable("Refused 0", null, null);
            Equal(2, model.Tables.Listed, "out of a session the list is asked for again");
        });
        yield return ("pack speed: in a read session the patterns and model file are asked for once, not before every table", () =>
        {
            var model = new CpmFakes.PackTablesModel();
            using var link = new ComEtabs(CsiProgram.Etabs, () => model);
            using (PackSession.Start(link))
                for (var i = 0; i < 10; i++) link.ReadTable("Story Drifts", ["DEAD", "C" + (i % 2 == 0 ? "" : "x")], []);
            Equal(2, model.FileAsked, "model file asked (once per cases asked for)");
            var before = model.FileAsked;
            for (var i = 0; i < 3; i++) link.ReadTable("Story Drifts", ["DEAD"], []);
            Equal(before + 3, model.FileAsked, "out of a session it is asked before every table");
        });
        yield return ("pack speed: a table is read once in a session; a change or a new output setting reads it again", () =>
        {
            var model = new CpmFakes.PackTablesModel();
            using var link = new ComEtabs(CsiProgram.Etabs, () => model);
            using (PackSession.Start(link))
            {
                using (PackSession.Start(link)) Equal(2, link.ReadTable("Story Drifts", ["DEAD"], []).Rows.Count, "rows");
                link.ReadTable("Story Drifts", ["DEAD"], []);
                Equal(1, model.Tables.Read, "reads of the same table in a session (a nested one shares it)");
                link.ReadTable("Story Drifts", ["LIVE"], []);
                Equal(2, model.Tables.Read, "other cases are another read");
                PackSession.Forget(link);
                link.ReadTable("Story Drifts", ["DEAD"], []);
                Equal(3, model.Tables.Read, "after the output options changed it is read again");
                link.AddLoadPattern("W", "Wind", 0);
                link.ReadTable("Story Drifts", ["DEAD"], []);
                Equal(4, model.Tables.Read, "after a change it is read again");
            }
            link.ReadTable("Story Drifts", ["DEAD"], []);
            Equal(5, model.Tables.Read, "out of a session every read goes to the program");
        });
        yield return ("pack speed: SAP2000's frame stresses are read whole; when they would be millions of rows, one load case or combination at a time", () =>
        {
            (System.Text.Json.Nodes.JsonObject Content, IReadOnlyList<string> Notes) Make(int forceRows)
            {
                var m = new MemoryEtabs { ModelFile = @"C:\Jobs\T\T.EDB" };
                m.AddFrame(0, 0, 0, 0, 0, 3, "C1");
                m.Locked = true;
                var forces = Enumerable.Range(0, forceRows).Select(i => new[] { "C1", (i * 0.1).ToString(), "Dead", "1" }).ToList();
                m.ResultTables[Pack.StressesFrom] = new(["Frame", "Station", "OutputCase", "P"], forces);
                m.ResultTables[Pack.Stresses] = new(["Frame", "Station", "OutputCase", "S11"], [["C1", "0", "Dead", "5"]]);
                var built = Pack.Build(m, [], [], [], null, null);
                return (built.Content, built.Notes);
            }
            var small = Make(20);
            Check(small.Content["tables"]![Pack.Stresses] is not null, "the stresses of a small model are in the pack");
            Check(!small.Notes.Any(n => n.Contains("at a time", StringComparison.Ordinal)), "a small table is read in one call");
            var big = Make(200_000);
            Check(big.Content["tables"]![Pack.Stresses] is not null, "the stresses of a large model are in the pack");
            Check(big.Notes.Any(n => n.Contains(Pack.Stresses, StringComparison.Ordinal) && n.Contains("one load case or combination at a time", StringComparison.Ordinal)), "read a case at a time: " + string.Join(" | ", big.Notes));
            Check(big.Content["manifest"]?["left_out_tables"]?.ToJsonString().Contains(Pack.Stresses) != true, "nothing is left out");
            Equal(6.0, Pack.LargeMostTime.TotalMinutes, "a large model's limit");
        });
        yield return ("pack speed: a pack read from a copy is zipped after the hidden program is closed, the same pack as one zipped at once", () =>
        {
            var m = new MemoryEtabs { ModelFile = @"C:\Jobs\T\T.EDB" };
            m.AddFrame(0, 0, 0, 0, 0, 3, "C1");
            m.Locked = true;
            m.ResultTables["Story Drifts"] = new(["Story", "Output Case", "Drift"], [["Story1", "Dead", "0.001"]]);
            var later = Pack.Build(m, [], [], [], new System.Text.Json.Nodes.JsonObject { ["ok"] = true }, null, zip: false);
            Equal(0, later.Zip.Length, "nothing is zipped while the program is open");
            var zipped = Pack.Zipped(later);
            var back = Pack.Read(zipped.Zip);
            Check(back["tables"]!["Story Drifts"] is not null, "the tables are in the zip");
            Check(back["checks"]?["ok"]?.GetValue<bool>() == true, "the checks are in the zip");
            Check(back["manifest"]!["timing"] is not null && back["manifest"]!["notes"] is not null, "the manifest is in the zip");
            Check(ReferenceEquals(zipped, Pack.Zipped(zipped)), "a zipped pack is not zipped again");
        });
        yield return ("pack complete: every result and design table the program has is in the pack, every row and field; what is not is named", () =>
        {
            var m = new MemoryEtabs { ModelFile = @"C:\Jobs\T\T.EDB" };
            m.AddFrame(0, 0, 0, 0, 0, 3, "C1");
            m.Locked = true;
            m.ResultTables["Joint Displacements"] = new(["Joint", "OutputCase", "Ux"], [["1", "Dead", "0.1"], ["2", "Dead", "0.2"]]);
            m.ResultTables["Concrete Frame Design - Summary"] = new(["Story", "Label", "Status"], [["S1", "C1", "OK"]]);
            // ETABS 23.2 lists every code's design preferences as empty, the codes not in use too, and gives each a row
            // of defaults (0.4.73 full test: 249 counted as lost): what the program lists as empty is not the model's.
            m.ResultTables["Composite Beam Design Preferences - AISC 360-05"] = new(["Item", "Value"], [["Phi", "0.9"]]);
            m.ListedEmpty.Add("Composite Beam Design Preferences - AISC 360-05");
            var built = Pack.Build(m, [], [], [], null, null);
            var none = Pack.Missing(m, built.Content, [], []);
            Check(none.Count == 0, "nothing lost: " + string.Join("; ", none));
            var tables = (System.Text.Json.Nodes.JsonObject)built.Content["tables"]!;
            tables.Remove("Concrete Frame Design - Summary");
            ((System.Text.Json.Nodes.JsonArray)tables["Joint Displacements"]!["rows"]!).RemoveAt(1);
            tables["Joint Displacements"]!["fields"] = new System.Text.Json.Nodes.JsonArray("Joint", "OutputCase");
            var lostRows = Pack.Missing(m, built.Content, [], []);
            Check(lostRows.Any(l => l.Contains("1 of 2 rows")), "a row lost against what the program gave is named: " + string.Join("; ", lostRows));
            // A table the pack has no read count for is read from the program again, field by field.
            ((System.Text.Json.Nodes.JsonObject)built.Content["manifest"]!["read_rows"]!).Remove("Joint Displacements");
            var lost = Pack.Missing(m, built.Content, [], []);
            Check(lost.Any(l => l.Contains("Concrete Frame Design - Summary") && l.Contains("not in the pack")), "a design table left out is named: " + string.Join("; ", lost));
            Check(lost.Any(l => l.Contains("1 of 2 rows")), "a row lost is named: " + string.Join("; ", lost));
            Check(lost.Any(l => l.Contains("fields Ux")), "a field lost is named: " + string.Join("; ", lost));
        });
        yield return ("pack complete: design tables ETABS lists as empty but gives rows are read (codes not in use left out), and model summaries the program cannot import go with the inputs", () =>
        {
            var m = new MemoryEtabs { ModelFile = @"C:\Jobs\T\T.EDB" };
            m.AddFrame(0, 0, 0, 0, 0, 3, "B1");
            m.Locked = true;
            m.ResultTables["Concrete Beam Design Summary - ACI 318-19"] = new(["Story", "Label", "Status"], [["S1", "B1", "OK"]]);
            m.ResultTables["Concrete Beam Design - Flexural Stress Check - Long Term"] = new(["Story", "Label", "Stress"], [["S1", "B1", "1.2"], ["S1", "B1", "1.3"]]);
            m.ListedEmpty.Add("Concrete Beam Design - Flexural Stress Check - Long Term");
            var built = Pack.Build(m, [], [], [], null, null);
            Check(built.Content["tables"]!["Concrete Beam Design - Flexural Stress Check - Long Term"] is not null, "the stress check listed as empty is in the pack");
            var lost = Pack.Missing(m, built.Content, [], []);
            Check(lost.Count == 0, "nothing lost: " + string.Join("; ", lost));
            built.Content["tables"]!.AsObject().Remove("Concrete Beam Design - Flexural Stress Check - Long Term");
            ((System.Text.Json.Nodes.JsonObject)built.Content["manifest"]!["read_rows"]!).Remove("Concrete Beam Design - Flexural Stress Check - Long Term");
            Check(Pack.Missing(m, built.Content, [], []).Any(l => l.Contains("Flexural Stress Check")), "left out, it is named as lost");
            TableName T(string n, bool empty, int import = -1) => new(n, n, empty, import);
            var read = Pack.DesignListedEmpty([T("Concrete Beam Design Summary - ACI 318-19", false), T("Concrete Beam Design Summary - Hong Kong CP2013", true),
                T("Concrete Joint Design Summary - ACI 318-19", true), T("Steel Frame Design Summary - AISC 360-16", true)]).Select(t => t.Name).ToList();
            Check(read.SequenceEqual(["Concrete Joint Design Summary - ACI 318-19"]), "only the code in use, of a family with data: " + string.Join(", ", read));
            read = Pack.DesignListedEmpty([T("Composite Beam Design Envelope - AISC 360-16", false), T("Composite Beam Design Envelope - AISC 360-16 Castellatd/Cellular", true),
                T("Composite Beam Design Envelope - AISC 360-22 Castellatd/Cellular", true)]).Select(t => t.Name).ToList();
            Check(Pack.DesignListedEmpty([T("Steel Frame Design Summary - AISC 360-16", false), T("Concrete Slab Design - Punching Shear Data", true), T("Concrete Slab Design - Flexure and Shear Data", true)]).Select(t => t.Name)
                .SequenceEqual(["Concrete Slab Design - Punching Shear Data"]), "punching, which ETABS lists as empty even with rows");
            Check(Pack.DesignListedEmpty([T("Concrete Slab Design - Punching Shear Data", true)]).Count == 0, "no design ran: not asked for");
            Check(Pack.DesignListedEmpty([T("Concrete Slab Design - Punching Shear Data", true), T("Concrete Slab Design - Flexure and Shear Data", true), T("Concrete Slab Design Overwrites - Strip Based", true)], CsiProgram.Safe).Select(t => t.Name)
                .SequenceEqual(["Concrete Slab Design - Punching Shear Data", "Concrete Slab Design - Flexure and Shear Data"]), "SAFE's slab and punching results are asked for whatever its list says");
            Check(read.SequenceEqual(["Composite Beam Design Envelope - AISC 360-16 Castellatd/Cellular"]), "a code's second table (16 rows in ETABS, 2026-12-24): " + string.Join(", ", read));
            Check(PackTables.Kind(T("Frame Assignments - Summary", false, 0)) == "input" && PackTables.Kind(T("Material List by Section Property", false, 0)) == "input", "model summaries go with the inputs");
            Check(PackTables.Kind(T("Frame Assignments - Section Properties", false, 1)) is null, "an importable assignment table is not added");
        });
        yield return ("pack memory: a large table goes into the pack and its Viewer page in parts, written as it goes, and reads back whole", () =>
        {
            var old = Pack.PartRows;
            var oldWindow = Pack.WindowMostRows;
            try
            {
                Pack.PartRows = 10;
                Pack.WindowMostRows = 20;
                var m = new MemoryEtabs { ModelFile = @"C:\Jobs\T\T.EDB" };
                m.AddFrame(0, 0, 0, 0, 0, 3, "C1");
                m.Locked = true;
                m.ResultTables["Joint Displacements"] = new(["Joint", "OutputCase", "Ux"], Enumerable.Range(0, 35).Select(i => new[] { i.ToString(), "</script><!--", "0." + i }).ToList());
                var built = Pack.Build(m, [], [], [], null, null);
                var back = Pack.Read(built.Zip);
                var rows = (System.Text.Json.Nodes.JsonArray)back["tables"]!["Joint Displacements"]!["rows"]!;
                Equal(35, rows.Count, "rows read back from the parts");
                Equal("34", rows[34]![0]!.GetValue<string>(), "the last row");
                var page = Pack.ViewerHtml(built.Content);
                Equal(3, System.Text.RegularExpressions.Regex.Matches(page, "class=\"pack-rows\"").Count, "the rows past the first part in their own script elements");
                var json = page[(page.IndexOf("<script id=\"pack\"", StringComparison.Ordinal) + 40)..];
                Check(!json[..json.IndexOf("</script>", StringComparison.Ordinal)].Contains("<!--"), "nothing in the pack's JSON can end its script element");
                Check(Pack.JsonSize(built.Content) > 1000, "the size is counted");
                var window = Pack.ForWindow(built.Content);
                Equal(10, ((System.Text.Json.Nodes.JsonArray)window["tables"]!["Joint Displacements"]!["rows"]!).Count, "the window is given the first part of a pack too large for it");
                Equal(35, window["tables"]!["Joint Displacements"]!["rows_total"]!.GetValue<int>(), "with the whole row count");
            }
            finally { Pack.PartRows = old; Pack.WindowMostRows = oldWindow; }
        });
        yield return ("pack helpers: two hidden windows on copies read result tables beside the one that ran, within three windows; the pack is the same", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "cpm-helpers-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var oldStart = CsiProMax.Assistant.Packs.PackCopy.Start;
            var oldRoot = CsiProMax.Assistant.Packs.PackCopy.Root;
            var oldRunning = CsiProMax.Assistant.Packs.PackHelpers.Running;
            try
            {
                var file = Path.Combine(dir, "Tower.EDB");
                File.WriteAllText(file, "model");
                MemoryEtabs Model(bool design)
                {
                    var m = new MemoryEtabs { ModelFile = file };
                    m.AddFrame(0, 0, 0, 0, 0, 3, "C1");
                    m.Locked = true;
                    for (var i = 0; i < 6; i++)
                        m.ResultTables[$"Element Forces - Area Shells {i}"] = new(["Area", "OutputCase", "F11"], Enumerable.Range(0, 50).Select(r => new[] { r.ToString(), "Dead", i.ToString() }).ToList());
                    m.ResultTables["Joint Displacements"] = new(["Joint", "OutputCase", "Ux"], [["1", "Dead", "0.1"]]);
                    if (design) m.ResultTables["Concrete Frame Design - Summary"] = new(["Story", "Label", "Status"], [["S1", "C1", "OK"]]);
                    return m;
                }
                var opened = 0;
                var windows = new List<CopyWindow>();
                CsiProMax.Assistant.Packs.PackCopy.Root = Path.Combine(dir, "copies");
                CsiProMax.Assistant.Packs.PackCopy.Start = (p, ctx, f) => { Interlocked.Increment(ref opened); var w = new CopyWindow(Model(design: false), f); lock (windows) windows.Add(w); return w; };
                CsiProMax.Assistant.Packs.PackHelpers.Running = _ => 1;
                var main = Model(design: true);
                var alone = Pack.Build(main, [], [], [], null, null);
                using (var helpers = CsiProMax.Assistant.Packs.PackHelpers.Open(CsiProgram.Etabs, file))
                {
                    Equal(1, helpers.Asked, "one helper beside the window that ran (two windows, Ahmed 2026-11-29 14:19)");
                    var together = Pack.Build(main, [], [], [], null, null, helpers: helpers);
                    var a = (System.Text.Json.Nodes.JsonObject)alone.Content["tables"]!;
                    var b = (System.Text.Json.Nodes.JsonObject)together.Content["tables"]!;
                    Equal(string.Join(",", a.Select(t => t.Key).OrderBy(k => k)), string.Join(",", b.Select(t => t.Key).OrderBy(k => k)), "the same tables");
                    foreach (var (name, t) in a) Equal(t!["rows"]!.ToJsonString(), b[name]!["rows"]!.ToJsonString(), name + " rows");
                    Check(b["Concrete Frame Design - Summary"] is not null, "the design, only in the window that ran, is in the pack");
                    Check(together.Content["manifest"]!["timing"]!["helpers"]!["asked"]!.GetValue<int>() == 1, "the manifest says the helpers");
                    Check(Pack.Missing(main, together.Content, [], []).Count == 0, "nothing lost");
                }
                Check(windows.All(w => w.Closed == 1), "every helper window is closed after");
                Check(!Directory.EnumerateDirectories(Path.Combine(dir, "copies")).Any(), "the copies are removed");
                Equal(0, CsiProMax.Assistant.Packs.PackHelpers.ForSize(80, 15, 20), "a small model: one window");
                Check(CsiProMax.Assistant.Packs.PackHelpers.ForSize(5115, 1500, 3) == 2, "the field test's large model: three windows");
                CsiProMax.Assistant.Packs.PackHelpers.Running = _ => 2;
                using (var none = CsiProMax.Assistant.Packs.PackHelpers.Open(CsiProgram.Etabs, file)) Equal(0, none.Asked, "no helper when two windows are open");
            }
            finally
            {
                CsiProMax.Assistant.Packs.PackCopy.Start = oldStart;
                CsiProMax.Assistant.Packs.PackCopy.Root = oldRoot;
                CsiProMax.Assistant.Packs.PackHelpers.Running = oldRunning;
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        });
        yield return ("pack speed: the manifest says how long the pack took and which tables were slowest, against 3 minutes", () =>
        {
            var m = new MemoryEtabs { ModelFile = @"C:\Jobs\T\T.EDB" };
            m.AddFrame(0, 0, 0, 0, 0, 3, "C1");
            m.Locked = true;
            m.ResultTables["Story Drifts"] = new(["Story", "Output Case", "Drift"], [["Story1", "Dead", "0.001"]]);
            var built = Pack.Build(m, [], [], [], null, null);
            var timing = built.Content["manifest"]!["timing"]!;
            Check(timing["seconds"]!.GetValue<double>() >= 0, "seconds");
            Equal(180.0, timing["most_seconds"]!.GetValue<double>(), "the limit");
            Check(timing["slowest"] is System.Text.Json.Nodes.JsonArray, "slowest tables");
            Check(timing["steps_ms"]!["table list"] is not null, "the steps");
        });

        yield return ("a concrete shell design in which no joint was designed, for want of rebar, is asked for two combinations and not for all 225 when there is no time for them, and what is left out is said (a large SAP2000 model, 2026-12-31; P01, 2027-01-01)", () =>
        {
            var (above, most, fakes) = (ComEtabs.PageAboveCells, ComEtabs.PagedTableBudget, new CpmFakes.ShellDesignTables { Takes = 20 });
            string[] combos = [.. Enumerable.Range(1, 225).Select(i => "C" + i)];
            try
            {
                (ComEtabs.PageAboveCells, ComEtabs.PagedTableBudget) = (10, TimeSpan.FromSeconds(1.5));
                using var link = new ComEtabs(CsiProgram.Sap2000, () => new CpmFakes.ShellDesignModel { DatabaseTables = fakes });
                Equal(4, link.ReadTable("Concrete Shell Design 1 - Summary Data - Eurocode 2-2004", [], combos).Rows.Count, "the rows of two combinations");
                Equal(2, fakes.Read, "asked");
                var said = string.Join(" ", ComEtabs.TakeCuts());
                Check(said.Contains("SAP2000 designed no shell joint, because it found no reinforcement", StringComparison.Ordinal), "why is said: " + said);
                Check(said.Contains("left out: C3, C4", StringComparison.Ordinal), "and the combinations left out, for the Run's report: " + said);
                // P01's 7 combinations are all read, designed or not: 2 came back since 0.5.0.
                (fakes.Read, fakes.Takes, ComEtabs.PagedTableBudget) = (0, 0, most);
                var seven = link.ReadTable("Concrete Shell Design 1 - Summary Data - Eurocode 2-2004", [], combos[..7]);
                Equal(14, seven.Rows.Count, "all seven"); Equal(0, ComEtabs.TakeCuts().Count, "nothing left out");
                Check(Pack.WithoutCombos("T", seven, combos[..7], "SAP2000") is null, "all in it");
                Check(Pack.WithoutCombos("T", seven, combos[..9], "SAP2000") == "'T' is without C8, C9 (7 of 9 combinations came back): show them in SAP2000.", "the ones not in it are named");
                // One joint that was designed: every combination is read.
                (fakes.Read, fakes.OneDesigned) = (0, true);
                Equal(450, link.ReadTable("Concrete Shell Design 1 - Summary Data - Eurocode 2-2004", [], combos).Rows.Count, "every combination");
                Equal(0, ComEtabs.TakeCuts().Count, "nothing to say");
            }
            finally { (ComEtabs.PageAboveCells, ComEtabs.PagedTableBudget) = (above, most); ComEtabs.TakeCuts(); }
        });
    }
}

namespace CpmFakes
{
    /// <summary>SAP2000 and ETABS as 0.5.3's test found them: a table that fails leaves another selection, and a soil pressure has four decimals.</summary>
    public sealed class SoilTables
    {
        public int Units = 9, Selected;
        public bool Follows = true;
        public string Chosen = "";
        public int SetLoadCasesSelectedForDisplay(ref string[] list) { Selected++; Chosen = string.Join(",", list); return 0; }
        public int SetLoadCombinationsSelectedForDisplay(ref string[] list) { Chosen += "|" + string.Join(",", list); return 0; }
        public int SetLoadPatternsSelectedForDisplay(ref string[] list) => 0;
        public int GetTableForDisplayArray(string key, ref string[] ask, string group, ref int version, ref string[] fields, ref int records, ref string[] data)
        {
            if (key == "Broken") throw new InvalidOperationException("no answer");
            fields = ["Joint", "SoilPressure", "GlobalX"]; records = 2;
            data = Units == 9 || !Follows ? ["1", "-0.0042", "36000", "2", "0", "0"] : ["1", "-4208", "36", "2", "0", "0"];
            return 0;
        }
    }
    /// <summary>A model whose case NP2 could not start: ADD holds it, TOP holds ADD, and LIN does not.</summary>
    public sealed class SoilAnalyze
    {
        public int GetCaseStatus(ref int NumberItems, ref string[] CaseName, ref int[] Status) { NumberItems = 2; CaseName = ["DEAD", "NP2"]; Status = [4, 2]; return 0; }
    }
    public sealed class SoilCombos
    {
        public int GetCaseList(string Name, ref int NumberItems, ref int[] CNameType, ref string[] CName, ref double[] SF)
        {
            NumberItems = 1; SF = [1]; CNameType = [Name == "TOP" ? 1 : 0]; CName = [Name switch { "TOP" => "ADD", "ADD" => "NP2", _ => "DEAD" }];
            return 0;
        }
    }
    public sealed class SoilModel
    {
        public object Analyze { get; } = new SoilAnalyze();
        public object RespCombo { get; } = new SoilCombos();
        public SoilTables Tables = new();
        public object DatabaseTables => Tables;
        public object LoadPatterns = new PackPatterns();
        public string GetModelFilename(bool path) => "";
        public int GetPresentUnits() => Tables.Units;
        public int SetPresentUnits(int units) { Tables.Units = units; return 0; }
    }
    public sealed class PackCountingTables
    {
        public int Listed, Read;
        public int GetAllTables(ref int n, ref string[] keys, ref string[] names, ref int[] import, ref bool[] empty)
        {
            Listed++;
            keys = ["Story Drifts", "Refused 0", "Refused 1", "Refused 2", "Refused 3"];
            names = keys; n = keys.Length; import = [0, 0, 0, 0, 0]; empty = [false, false, false, false, false];
            return 0;
        }
        public int GetAvailableTables(ref int n, ref string[] keys, ref string[] names, ref int[] import) { n = 0; keys = []; names = []; import = []; return 0; }
        public int SetLoadCasesSelectedForDisplay(ref string[] list) => 0;
        public int SetLoadCombinationsSelectedForDisplay(ref string[] list) => 0;
        public int SetLoadPatternsSelectedForDisplay(ref string[] list) => 0;
        public int GetTableForDisplayArray(string key, ref string[] ask, string group, ref int version, ref string[] fields, ref int records, ref string[] data)
        {
            if (key.StartsWith("Refused", StringComparison.Ordinal)) { fields = ["A"]; records = 0; data = []; return 1; }
            Read++;
            fields = ["Story", "Drift"]; records = 2; data = ["S2", "0.002", "S1", "0.001"];
            return 0;
        }
    }
    /// <summary>A concrete shell design read a combination at a time: every joint says no rebar was found, or in one combination one joint does not.</summary>
    public sealed class ShellDesignTables
    {
        public int Read;
        public bool OneDesigned;
        public int Takes;
        private string _combo = "";
        public int GetAllFieldsInTable(string key, ref int version, ref int n, ref string[] keys, ref string[] names, ref string[] about, ref string[] units, ref bool[] importable)
        {
            keys = names = ["Area", "OutputCase", "As1Top", "ErrMsg"]; n = keys.Length;
            return 0;
        }
        public int SetLoadCasesSelectedForDisplay(ref string[] list) => 0;
        public int SetLoadCombinationsSelectedForDisplay(ref string[] list) { _combo = list.FirstOrDefault() ?? ""; return 0; }
        public int SetLoadPatternsSelectedForDisplay(ref string[] list) => 0;
        public int GetTableForDisplayArray(string key, ref string[] ask, string group, ref int version, ref string[] fields, ref int records, ref string[] data)
        {
            Read++; if (Takes > 0) Thread.Sleep(Takes);
            const string none = "Reinforcement is not found. Design will not be performed at this joint.";
            fields = ["Area", "OutputCase", "As1Top", "ErrMsg"]; records = 2;
            data = ["1", _combo, "0", none, "2", _combo, "0", OneDesigned ? "No Messages" : none];
            return 0;
        }
    }
    public sealed class ShellDesignModel
    {
        public object DatabaseTables = new ShellDesignTables();
        public object LoadPatterns = new PackPatterns();
        public object PointObj { get; } = new ManyObjects();
        public string GetModelFilename(bool path) => "";
        public bool GetModelIsLocked() => true;
        public int GetPresentUnits() => 6;
    }
    public sealed class ManyObjects { public int Count() => 100_000; }
    public sealed class PackPatterns
    {
        public int Asked;
        public int GetNameList(ref int n, ref string[] names) { Asked++; n = 1; names = ["DEAD"]; return 0; }
        public int Add(string name, int type, double selfWeight, bool addCase) => 0;
    }
    /// <summary>A program that answers a run with a number, and has its own status of each load case.</summary>
    public sealed class RunModel
    {
        public int Answer;
        public int[] Status = [];
        public bool[]? Flags;
        public bool Locked = true;
        public RunModel Analyze => this;
        public int RunAnalysis() => Answer;
        public int GetCaseStatus(ref int NumberItems, ref string[] CaseName, ref int[] CaseStatus)
        { NumberItems = Status.Length; CaseName = new[] { "Dead", "Live", "Wind" }[..Status.Length]; CaseStatus = Status; return 0; }
        public int GetRunCaseFlag(ref int NumberItems, ref string[] CaseName, ref bool[] Run)
        { if (Flags is null) return 1; NumberItems = Flags.Length; CaseName = ["Dead", "Live", "Wind"]; Run = Flags; return 0; }
        public string GetModelFilename(bool path) => @"C:\x\cpm.EDB";
        public bool GetModelIsLocked() => Locked;
        public int GetPresentUnits() => 6;
    }
    public sealed class PackTablesModel
    {
        public PackCountingTables Tables { get; } = new();
        public PackCountingTables DatabaseTables => Tables;
        public PackPatterns LoadPatterns { get; } = new();
        public int FileAsked;
        public string GetModelFilename(bool path) { FileAsked++; return @"C:\x\cpm.EDB"; }
    }
}
