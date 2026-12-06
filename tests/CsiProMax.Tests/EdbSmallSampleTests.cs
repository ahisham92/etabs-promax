using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>The .EDB writer on the small sample 00-base (every-command test 2026-12-06), checked against ETABS 23.2's own
/// saves. Needs CPM_EDB_SAMPLES = the samples folder of edb-older-versions.</summary>
static class EdbSmallSampleTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static ProgramModel Open(string path) => ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(path)));
    static Value Section(ProgramModel m, string name) => m.Section(2).Field("FrameSections")!.Items!.Single(x => x.Field("Name")?.Text == name);
    static string Dump(Value v) => v.Name is "Guid" ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(Dump))}]";

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits3", "153-beam-rebar-cover-BM300x500.EDB"))) yield break;
        yield return ("edb edits: a beam's rebar on a column rectangle is ETABS's own SetRebarBeam (152 to 153 of series 3)", () =>
        {
            var m = Open(Path.Combine(samples, "edits3", "152-rebar-size-40.EDB"));
            new EdbEdits(m).SetBeamRebar("BM300x500", "A615Gr60", "A615Gr60", 50, 60);
            var theirs = Open(Path.Combine(samples, "edits3", "153-beam-rebar-cover-BM300x500.EDB"));
            Check(Dump(Section(ProgramModel.Open(ProgramFile.Read(m.Write())), "BM300x500")) == Dump(Section(theirs, "BM300x500")), "BM300x500 differs from ETABS's 153");
        });
        yield return ("edb edits: a column at a free plan point of a model with no column alone on a level is ETABS's own (28 to 29 of series 2)", () =>
        {
            // 28 has no joint of a column alone above the base (00-base's case): the column's joints are copied from framed
            // joints of the level and must be ETABS's own joints 29 and 30, GUIDs aside.
            var m = Open(Path.Combine(samples, "edits2", "28-joint-spring.EDB"));
            new EdbEdits(m).AddColumn(3000, 0, 3000, 6000, "COL400");
            var ours = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(4).Items![0].Items!;
            var theirs = Open(Path.Combine(samples, "edits2", "29-new-column.EDB")).Section(4).Items![0].Items!;
            Check(ours.Count == theirs.Count, $"{ours.Count} joints, ETABS {theirs.Count}");
            for (var k = ours.Count - 2; k < ours.Count; k++) Check(Dump(ours[k]) == Dump(theirs[k]), $"joint {k + 1} differs from ETABS's");
            var oursFrames = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(4).Items![1].Items!;
            var theirFrames = Open(Path.Combine(samples, "edits2", "29-new-column.EDB")).Section(4).Items![1].Items!;
            Check(Dump(oursFrames[^1]) == Dump(theirFrames[^1]), "the column differs from ETABS's frame 43");
        });
        yield return ("edb edits: 00-base's ConcBm (never computed by ETABS) is not a section to copy, BM300x500 is", () =>
        {
            var m = Open(Path.Combine(samples, "edits", "00-base.EDB"));
            Check(!EdbEdits.HasOutline(m, "ConcBm") && EdbEdits.HasOutline(m, "BM300x500") && EdbEdits.HasOutline(m, "COL400"), "outlines");
        });
        // Every-command test on 00-base (2026-12-06): the shell uniform load set CPM-LSET, defined by ETABS's table rows in a
        // model with no set yet and given to a slab, was refused. It is written as ETABS's own new set and assignment.
        yield return ("edb save: a first shell uniform load set by table rows and its assignment, on 00-base", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-lset-" + Guid.NewGuid().ToString("N") + ".EDB");
            File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), work);
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
            engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
            var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, Path.GetTempPath(), engine);
            foreach (var tools in new[] { CsiProMax.Assistant.Tools.TableTools.All, CsiProMax.Assistant.Tools.CaseTools.All, CsiProMax.Assistant.Tools.ModelerTools.All, CsiProMax.Assistant.Tools.DefineTools.All, CsiProMax.Assistant.Tools.EtabsTools.All }) ctx.Offer(tools);
            ctx.Call("define_table_rows", """{"table":"Shell Uniform Load Sets","name":"CPM-LSET","rows":[{"LoadPattern":"Dead","LoadValue":"0.001"},{"LoadPattern":"Live","LoadValue":"0.0025"}]}""");
            Check(!(engine.SaveIntoOpenedFile() ?? "").Contains("already holds"), "the set alone was not written");
            ctx.Call("assign_shell_load_set", """{"set":"CPM-LSET","objects":["F1@Story2"]}""");
            engine.SaveIntoOpenedFile();
            var back = Open(work);
            var set = back.Section(6).Items![1].Items!.Single(x => x.Field("Name")?.Text == "CPM-LSET");
            var loads = set.Items![4].Items!;
            Check(set.Field("NLoads")!.Number == 2 && loads.Count == 2 && Math.Abs(loads[0].Field("Value")!.Double - 0.001) < 1e-12 && Math.Abs(loads[1].Field("Value")!.Double - 0.0025) < 1e-12, "CPM-LSET Dead 1, Live 2.5 kN/m2 (00-base is in N, mm)");
            var model = CsiProMax.ProgramFiles.EdbSave.Open(work);
            Check(model.AreaLoads.Any(l => l.Object == "F1" && l.Story == "Story2" && CsiProMax.Model.LoadSets.SetOf(l) == "CPM-LSET"), "F1 at Story2 has CPM-LSET");
            // Taken off again (None).
            engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
            ctx.Call("assign_shell_load_set", """{"set":"","objects":["F1@Story2"]}""");
            engine.SaveIntoOpenedFile();
            Check(!CsiProMax.ProgramFiles.EdbSave.Open(work).AreaLoads.Any(l => CsiProMax.Model.LoadSets.SetOf(l) is not null), "the set taken off F1");
            File.Delete(work);
        });
        // The same through the save from 129 of series 3 gives ETABS's own 131 (SET1: Dead 1.1, Live 2.2 kN/m2 on slab 1;
        // the file is in N, mm, and the rows give the values ETABS's own unit change left in it).
        yield return ("edb save: a new load set and its slab are ETABS's own 130/131 of series 3", () =>
        {
            var start = Path.Combine(samples, "edits3", "129-area-load-temperature.EDB");
            var model = CsiProMax.ProgramFiles.EdbSave.Open(start);
            CsiProMax.Model.DefineTables.Set(model, "Shell Uniform Load Sets", "SET1", [new() { ["LoadPattern"] = "Dead", ["LoadValue"] = "0.0011000000000000003" }, new() { ["LoadPattern"] = "Live", ["LoadValue"] = "0.0022000000000000006" }]);
            var slab = CsiProMax.ProgramFiles.EdbSave.Open(Path.Combine(samples, "edits3", "131-area-load-uniform-set-slab1.EDB")).AreaLoads.Single(l => CsiProMax.Model.LoadSets.SetOf(l) == "SET1");
            var a = model.AreaAssigns.Single(x => x.Label == slab.Object && x.Story == slab.Story);
            (a.Tables ??= new(StringComparer.OrdinalIgnoreCase))[CsiProMax.Model.AssignTables.AreaLoadSet] = [new(StringComparer.Ordinal) { ["LoadSet"] = "SET1" }];
            var output = Path.Combine(Path.GetTempPath(), "cpm-lset-131.EDB");
            var r = CsiProMax.ProgramFiles.EdbSave.Save(start, model, output);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused));
            var (mine, theirs) = (Open(output), Open(Path.Combine(samples, "edits3", "131-area-load-uniform-set-slab1.EDB")));
            Check(Dump(mine.Section(6).Items![1]) == Dump(theirs.Section(6).Items![1]), "the set list differs from ETABS's 131:\n" + Dump(mine.Section(6).Items![1]) + "\n" + Dump(theirs.Section(6).Items![1]));
            static long LoadSetOf(ProgramModel m) => m.Section(4).Items![2].Items!.Select(x => x.Field("LoadSet")?.Number ?? 0).Max();
            Check(LoadSetOf(mine) == 1 && LoadSetOf(theirs) == 1, "slab 1 takes set 1");
        });
    }

}
