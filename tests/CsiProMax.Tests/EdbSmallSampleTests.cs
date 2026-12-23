using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>The .EDB writer on the small sample 00-base (every-command test 2026-12-06), checked against ETABS 23.2's own
/// saves. Needs CPM_EDB_SAMPLES = the samples folder of edb-older-versions.</summary>
static class EdbSmallSampleTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static ProgramModel Open(string path) => ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(path)));
    static Value Section(ProgramModel m, string name) => m.Section(2).Field("FrameSections")!.Items!.Single(x => x.Field("Name")?.Text == name);
    static string Diff(Value x, Value y, string path = "")
    {
        if (x.Items is null || y.Items is null || x.Items.Count != y.Items.Count) return Dump(x) == Dump(y) ? "" : path;
        for (var i = 0; i < x.Items.Count; i++) if (Diff(x.Items[i], y.Items[i], path + "." + i) is { Length: > 0 } d) return d;
        return "";
    }
    // The brace's local axes to 15 digits: ETABS's own (B01, B02) differ from the closed form in the last bit of one value
    // (-0.447213595499958 against -0.4472135954999579), which no plain formula reproduced; every other value is exact.
    static string Near(Value v) => v.Name is "Guid" ? "" : v.Kind == Kind.Double ? v.Double.ToString("G15", System.Globalization.CultureInfo.InvariantCulture) : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(Near))}]";
    static string Brace(Value f) => string.Join("|", f.Items!.Select((v, i) => i == 19 ? Near(v) : Dump(v)));
    static string Dump(Value v) => v.Name is "Guid" ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(Dump))}]";

    /// <summary>One of a grid system's three story range fields, where both files say "all stories" (its first byte).</summary>
    static bool AllStories(Value ours, Value theirs, int field) => field is >= 34 and <= 36 && (ours.Items![34].Number & 255) == 1 && (theirs.Items![34].Number & 255) == 1;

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
        if (File.Exists(Path.Combine(samples, "grid-systems", "E4.EDB")))
        yield return ("edb edits: grid systems added, copied, placed, given a story range, a reference plane and point are ETABS's own E4 (2026-12-14)", () =>
        {
            var m = Open(Path.Combine(samples, "grid-systems", "00-base.EDB"));
            var e = new EdbEdits(m);
            e.AddGridSystem("G2");
            foreach (var (d, l, c) in new[] { ("X", "A", 0.0), ("X", "B", 6000), ("X", "C", 12000), ("Y", "1", 0), ("Y", "2", 6000), ("Y", "3", 12000) }) e.AddGridLine("G2", d, l, c, d == "X", true);
            e.SetGridSystemPlace("G2", 10000, 5000, 30);
            e.AddGridSystem("G3", "G1");
            e.SetGridSystemPlace("G1", 10000, 5000, 30);
            e.SetGridSystemStories("G1", "Story1", "Base");
            e.AddReferencePlane("G1", 5000, "CPM-PL", true);
            e.AddReferencePoint("G1", 1000, 2000, true);
            var back = ProgramFile.Read(m.Write());
            var ours = ProgramModel.Open(back).Section(1).Items![35].Items!;
            // E4 does not read whole (other threads' sections 4, 7 and 8 of it), so section 1 alone.
            var f4 = ProgramFile.Read(File.ReadAllBytes(Path.Combine(samples, "grid-systems", "E4.EDB")));
            var theirs = new RecordReader(f4.Data, RecordLayouts.Shipped("ETABS"), RecordCoverage.FormatVersion(f4)).ReadSection(1, (int)f4.Sections![0], (int)f4.Sections[1]).Items![35].Items!;
            static string D(Value v) => v.Name is "Guid" || v.Kind == Kind.Text && Guid.TryParse(v.Text, out _) ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(D))}]";
            Check(ours.Count == 3, "three systems");
            // Fields 23, 24 and 33 are what ETABS draws, rebuilt by it (left as they were for a moved line, series 3's 166). A system on all
            // stories has the flag alone, as ETABS's own form saves one (G5, SetStoryRange): the first and last story E4 and E7 have
            // beside the flag made ETABS drop the system.
            for (var s = 0; s < 3; s++)
                for (var i = 0; i < theirs[s].Items!.Count; i++)
                    if (i is not (23 or 24 or 33) && !AllStories(ours[s], theirs[s], i)) Check(D(ours[s].Items![i]) == D(theirs[s].Items![i]), $"G{s + 1} field {i} differs from ETABS's E4: {D(ours[s].Items![i])} | {D(theirs[s].Items![i])}");
            var lines = EdbModel.E2k(back).Split('\n').Select(l => string.Join(" ", l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).ToList();
            foreach (var want in File.ReadAllLines(Path.Combine(samples, "grid-systems", "E4.e2k")).SkipWhile(l => !l.StartsWith("$ GRIDS")).Skip(1).TakeWhile(l => l.Trim().Length > 0))
                Check(lines.Contains(string.Join(" ", want.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))), "not read back as ETABS wrote it: " + want.Trim());
        });
        if (File.Exists(Path.Combine(samples, "grid-systems", "E7.EDB")))
        yield return ("edb edits: a cylindrical grid system with R and T lines is ETABS's own G4 of E7 (2026-12-14)", () =>
        {
            var m = Open(Path.Combine(samples, "grid-systems", "00-base.EDB"));
            var e = new EdbEdits(m);
            e.AddGridSystem("G4", null, cylindrical: true);
            foreach (var (d, l, c) in new[] { ("R", "A", 0.0), ("R", "B", 6000), ("R", "C", 12000), ("R", "D", 18000), ("T", "4", 0), ("T", "3", 30), ("T", "2", 60), ("T", "1", 90) }) e.AddGridLine("G4", d, l, c, true, true);
            var back = ProgramFile.Read(m.Write());
            var ours = ProgramModel.Open(back).Section(1).Items![35].Items!.Single(g => g.Field("Name")!.Text == "G4");
            var f7 = ProgramFile.Read(File.ReadAllBytes(Path.Combine(samples, "grid-systems", "E7.EDB")));
            var theirs = new RecordReader(f7.Data, RecordLayouts.Shipped("ETABS"), RecordCoverage.FormatVersion(f7)).ReadSection(1, (int)f7.Sections![0], (int)f7.Sections[1]).Items![35].Items!.Single(g => g.Field("Name")!.Text == "G4");
            static string D(Value v) => v.Name is "Guid" || v.Kind == Kind.Text && Guid.TryParse(v.Text, out _) ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(D))}]";
            for (var i = 0; i < theirs.Items!.Count; i++)
                if (i is not (23 or 24 or 33) && !AllStories(ours, theirs, i)) Check(D(ours.Items![i]) == D(theirs.Items![i]), $"G4 field {i} differs from ETABS's E7: {D(ours.Items![i])} | {D(theirs.Items![i])}");
            var lines = EdbModel.E2k(back).Split('\n').Select(l => string.Join(" ", l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).ToList();
            foreach (var want in File.ReadAllLines(Path.Combine(samples, "grid-systems", "E7.e2k")).Where(l => l.Contains("\"G4\"")))
                Check(lines.Contains(string.Join(" ", want.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))), "not read back as ETABS wrote it: " + want.Trim());
        });
        if (File.Exists(Path.Combine(samples, "joint-moves", "M03-beam-end-reconnected.EDB")))
        yield return ("edb edits: a beam's end taken off its column's joint onto a new point is ETABS's own ChangeConnectivity (joint-moves M02 to M03)", () =>
        {
            var m = Open(Path.Combine(samples, "joint-moves", "M02-new-point.EDB"));
            new EdbEdits(m).ReconnectFrameEnd("10", 0, "28");
            var ours = ProgramModel.Open(ProgramFile.Read(m.Write()));
            var theirs = Open(Path.Combine(samples, "joint-moves", "M03-beam-end-reconnected.EDB"));
            Check(Diff(ours.Section(3), theirs.Section(3)) == "", "bays differ from ETABS's M03 at " + Diff(ours.Section(3), theirs.Section(3)));
            Check(Diff(ours.Section(4), theirs.Section(4)) == "", "objects differ from ETABS's M03 at " + Diff(ours.Section(4), theirs.Section(4)));
        });
        if (File.Exists(Path.Combine(samples, "run-flags", "R01-one-off.EDB")))
        yield return ("edb edits: a load case's run flag off and on is ETABS's own SetRunCaseFlag (run-flags R00 to R01 to R02)", () =>
        {
            static string Cases(ProgramModel m) => Dump(m.Section(6).Items![3]);
            var m = Open(Path.Combine(samples, "run-flags", "R00-control.EDB"));
            Check(EdbEdits.CasesNotRun(m).Count == 0, "R00 has a case set not to run");
            new EdbEdits(m).SetRunCase("Dead", false, "Dead");
            var off = ProgramModel.Open(ProgramFile.Read(m.Write()));
            Check(Cases(off) == Cases(Open(Path.Combine(samples, "run-flags", "R01-one-off.EDB"))), "the cases differ from ETABS's R01");
            Check(EdbEdits.CasesNotRun(off).SetEquals(["Dead"]), "R01 read back without Dead off");
            new EdbEdits(off).SetRunCase("Dead", true, "Dead");
            Check(Cases(ProgramModel.Open(ProgramFile.Read(off.Write()))) == Cases(Open(Path.Combine(samples, "run-flags", "R02-all-on.EDB"))), "the cases differ from ETABS's R02");
        });
        if (File.Exists(Path.Combine(samples, "run-flags", "R01-one-off.EDB")))
        yield return ("edb save: the file's cases set not to run are the opened model's, so a save writes no run flag nobody changed (R01; SAFE 22.7 file 2, Ahmed 2026-12-17)", () =>
        {
            // The Engine opens a file by ProgramModelOpen.ReadItself: Dead, which R01 sets not to run, must be off in the model,
            // and saving the model unchanged must not plan "load case Dead: run" (every save into Ahmed's SAFE 22.7 file 2,
            // whose Case-1 to Case-3 are off, was refused for it).
            var work = Path.Combine(Path.GetTempPath(), "cpm-runflag-" + Guid.NewGuid().ToString("N") + ".EDB");
            File.Copy(Path.Combine(samples, "run-flags", "R01-one-off.EDB"), work);
            try
            {
                var model = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model;
                Check(CsiProMax.Model.RunCases.NotRun(model).SetEquals(["Dead"]), "the opened model does not have Dead set not to run: " + string.Join(",", CsiProMax.Model.RunCases.NotRun(model)));
                Check(CsiProMax.Model.RunCases.NotRun(EdbSave.Open(work)).SetEquals(["Dead"]), "EdbSave.Open does not have Dead set not to run");
                var saved = EdbSave.Save(work, model, work);
                Check(!saved.Edits.Concat(saved.Refused).Any(x => x.StartsWith("load case ", StringComparison.Ordinal)), "the unchanged save plans a run flag: " + string.Join("; ", saved.Edits.Concat(saved.Refused)));
            }
            finally { File.Delete(work); }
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
            for (var k = ours.Count - 2; k < ours.Count; k++) Check(Dump(ours[k]) == Dump(theirs[k]), $"joint {k + 1} differs from ETABS's at " + Diff(ours[k], theirs[k]));
            var oursFrames = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(4).Items![1].Items!;
            var theirFrames = Open(Path.Combine(samples, "edits2", "29-new-column.EDB")).Section(4).Items![1].Items!;
            Check(Dump(oursFrames[^1]) == Dump(theirFrames[^1]), "the column differs from ETABS's frame 43");
        });
        yield return ("edb edits: a column on a level whose joints all carry loads takes its joint from another level and is ETABS's own (28 to 29 of series 2)", () =>
        {
            // The staggered truss template on 00-base (2026-12-22): Story2's joints all carry floors, and its new columns were refused.
            // Here a force on every joint at 3000 leaves none of that level to copy; the new joints must still be ETABS's 29 and 30.
            var m = Open(Path.Combine(samples, "edits2", "28-joint-spring.EDB"));
            var taken = m.Section(4).Items![0].Items!.Where(j => j.Items is { Count: > 20 } && j.Items[9].Double == 3000).ToList();
            Check(taken.Count > 0, "no joint at 3000");
            foreach (var j in taken) j.Items![36].Items ??= [];
            new EdbEdits(m).AddColumn(3000, 0, 3000, 6000, "COL400");
            var ours = m.Section(4).Items![0].Items!;
            var theirs = Open(Path.Combine(samples, "edits2", "29-new-column.EDB")).Section(4).Items![0].Items!;
            for (var k = ours.Count - 2; k < ours.Count; k++) Check(Dump(ours[k]) == Dump(theirs[k]), $"joint {k + 1} differs from ETABS's at " + Diff(ours[k], theirs[k]));
        });
        yield return ("edb edits: a new one-way membrane slab is ETABS's own Plank1 of 00-base (staggered truss template on the run copy, 2026-12-22)", () =>
        {
            var m = Open(Path.Combine(samples, "edits", "00-base.EDB"));
            var e = new EdbEdits(m);
            Value Slab(string name) => m.Section(2).Field("Shells")!.Items!.Single(x => x.Field("Name")?.Text == name);
            e.AddSlabPropertyOfType("CPM-PLANK", "Slab1", "Slab", "Membrane", Slab("Plank1").Field("SlabThickness")!.Double, null);
            e.SetSlabOneWay("CPM-PLANK", true);
            var (ours, theirs) = (Slab("CPM-PLANK").Items!, Slab("Plank1").Items!);
            Check(ours.Count == theirs.Count, "the record's length");
            // The program's own first slabs, Slab1 as Plank1, keep 0 in these two; a slab made later has its thickness there (series 2's 19).
            for (var k = 0; k < ours.Count; k++)
                if (ours[k].Name is not ("Name" or "Color" or "Guid" or "MembraneThickness" or "BendingThickness")) Check(Dump(ours[k]) == Dump(theirs[k]), $"field {k} {ours[k].Name}: {Dump(ours[k])}, ETABS {Dump(theirs[k])}");
        });
        foreach (var (file, below, above) in new[] { ("B01-brace-story1-to-story2", "2", "22"), ("B02-brace-base-to-story1", "1", "8") })
            if (File.Exists(Path.Combine(samples, "braces-first", file + ".EDB")))
                yield return ($"edb edits: the first brace in a model with none is ETABS's own ({file} of braces-first)", () =>
                {
                    // 00-base has no brace: the brace, its bay and its joints must be ETABS 23.2's own, GUIDs aside.
                    var m = Open(Path.Combine(samples, "edits", "00-base.EDB"));
                    var names = m.Section(4).Items![0].Items!;
                    new EdbEdits(m).AddBrace(below, above, "COL400");
                    var ours = ProgramModel.Open(ProgramFile.Read(m.Write()));
                    var theirs = Open(Path.Combine(samples, "braces-first", file + ".EDB"));
                    for (var (section, list) = (4, 1); list >= 0; list--)
                        Check(ours.Section(section).Items![list].Items!.Count == theirs.Section(section).Items![list].Items!.Count, $"list {list} count");
                    Check(Brace(ours.Section(4).Items![1].Items![^1]) == Brace(theirs.Section(4).Items![1].Items![^1]), "the brace differs from ETABS's at " + Diff(ours.Section(4).Items![1].Items![^1], theirs.Section(4).Items![1].Items![^1]));
                    Check(Dump(ours.Section(3).Items![3]) == Dump(theirs.Section(3).Items![3]), "the brace bays differ from ETABS's");
                    var (oj, tj) = (ours.Section(4).Items![0].Items!, theirs.Section(4).Items![0].Items!);
                    for (var k = 0; k < oj.Count; k++) Check(Dump(oj[k]) == Dump(tj[k]), $"joint {k + 1} differs from ETABS's at " + Diff(oj[k], tj[k]));
                });
        yield return ("edb edits: the first frame line load in a model with none is ETABS's own (08 of the series)", () =>
        {
            // 00-base has no line load: LL2 and 5 kN/m (5 N/mm) on beam 31 must give ETABS 23.2's frame 31 of 08, GUIDs aside.
            var m = Open(Path.Combine(samples, "edits", "00-base.EDB"));
            var e = new EdbEdits(m);
            e.AddLoadPattern("LL2", 3);
            e.AddFrameDistributedLoad("31", "LL2", false, 6, 0, 1, 5.000000000000001, 5.000000000000001, uniform: false);
            var ours = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(4).Items![1].Items!.Single(f => f.Items![1].Text == "31");
            var theirs = Open(Path.Combine(samples, "edits", "08-load-pattern.EDB")).Section(4).Items![1].Items!.Single(f => f.Items![1].Text == "31");
            Check(Dump(ours) == Dump(theirs), "frame 31 differs from ETABS's 08 at " + Diff(ours, theirs));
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
        // Every-command test on 00-base (2026-12-06): assign_frame_data cardinal 8 on a beam read back with OFFSETSYS LOCAL
        // and TRANSFORMSTIFF "Yes" that the Engine's line did not have. The point alone is written, as ETABS keeps a beam
        // drawn at a cardinal point (B608 of the run copy), and reads back as the Engine has it.
        yield return ("edb save: a cardinal point by assign_frame_data reads back as the Engine's line, on 00-base", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-cardinal-" + Guid.NewGuid().ToString("N") + ".EDB");
            File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), work);
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
            engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
            var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, Path.GetTempPath(), engine);
            ctx.Offer(CsiProMax.Assistant.Tools.PropertyTools.All);
            ctx.Call("assign_frame_data", """{"objects":["B3@Story1"],"cardinal":8}""");
            var said = engine.SaveIntoOpenedFile() ?? "";
            Check(!said.Contains("Not saved"), "not saved: " + said);
            var line = CsiProMax.ProgramFiles.EdbSave.Open(work).LineAssigns.Single(x => x.Label == "B3" && x.Story == "Story1");
            var words = string.Join(" ", line.Extra.SelectMany(l => l));
            Check(words.Contains("CARDINALPT 8") && !words.Contains("TRANSFORMSTIFF") && !words.Contains("OFFSETSYS"), "B3 reads back as " + words);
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
