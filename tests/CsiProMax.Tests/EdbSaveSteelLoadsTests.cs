using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The every-button test on Ahmed's run copy (2026-12-06, 0.4.112): a new steel material (CPM-S355) and a partial
/// trapezoid force in local 2 on beam B608 in a new pattern (CPM-ASGL) saved straight into the .EDB, the file read back
/// holding the Engine's values. Needs the big-test folder (CPM_BIG_TEST), which is not in the public repo.
/// </summary>
static class EdbSaveSteelLoadsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");
        var saves = Path.Combine(folder, "etabs-saves", "run-copy");   // ETABS's own saves of the same sections

        StructuralModel Written(string name, Action<StructuralModel> change)
        {
            var model = EdbSave.Open(copy);
            change(model);
            var output = Path.Combine(Path.GetTempPath(), "cpm-steel-loads-" + name + ".EDB");
            var r = EdbSave.Save(copy, model, output);
            Check(r.Written, name + " not written: " + string.Join(" | ", r.Refused));
            var back = EdbSave.Open(output);
            File.Delete(output);
            return back;
        }

        yield return ("edb save steel: a new steel material with the Engine's grade, E, weight, strengths and strains (CPM-S355)", () =>
        {
            var back = Written("steel", m =>
            {
                var a992 = m.Materials.Single(x => x.Name == "A992Fy50");
                var lines = a992.Lines.Select(l => l.ToList()).ToList();
                void Set(string key, string value) { foreach (var l in lines) for (var i = 0; i + 1 < l.Count; i += 2) if (l[i] == key) l[i + 1] = value; }
                Set("GRADE", "\"S355\""); Set("WEIGHTPERVOLUME", "77"); Set("E", "210000000"); Set("FY", "355000"); Set("FU", "510000");
                Set("STRAINATHARDENING", "0.02"); Set("CPTENSION", "0.06");
                m.Materials.Add(new Material { Name = "CPM-S355", Lines = lines });
            });
            var s = back.Materials.Single(x => x.Name == "CPM-S355");
            Check(s.Type == "Steel" && s.Number("FY") == 355000 && s.Number("FU") == 510000 && s.Number("E") == 210000000 && s.Number("WEIGHTPERVOLUME") == 77
                && s.Get("GRADE") == "S355" && s.Number("STRAINATHARDENING") == 0.02 && s.Number("CPTENSION") == 0.06, string.Join(" / ", s.Lines.Select(l => string.Join(" ", l))));
        });

        yield return ("edb save steel: a steel I and a pipe in a new steel (CPM-W, CPM-PIPE), sizes as the Engine's and J as ETABS's T02", () =>
        {
            var back = Written("steel-sections", m =>
            {
                var lines = m.Materials.Single(x => x.Name == "A992Fy50").Lines.Select(l => l.ToList()).ToList();
                m.Materials.Add(new Material { Name = "CPM-S355", Lines = lines });
                m.FrameSections.Add(new FrameSection { Name = "CPM-W", Lines = [["MATERIAL", "\"CPM-S355\"", "SHAPE", "\"Steel I/Wide Flange\"", "D", "0.5", "B", "0.2", "TF", "0.016", "TW", "0.01"]] });
                m.FrameSections.Add(new FrameSection { Name = "CPM-PIPE", Lines = [["MATERIAL", "\"CPM-S355\"", "SHAPE", "\"Steel Pipe\"", "D", "0.3", "T", "0.01"]] });
            });
            var w = back.FrameSections.Single(x => x.Name == "CPM-W");
            Check(w.Shape == "Steel I/Wide Flange" && w.Number("D") == 0.5 && w.Number("B") == 0.2 && w.Number("TF") == 0.016 && w.Number("TW") == 0.01, string.Join(" ", w.Lines.SelectMany(l => l)));
            var p = back.FrameSections.Single(x => x.Name == "CPM-PIPE");
            Check(p.Shape == "Steel Pipe" && p.Number("D") == 0.3 && p.Number("T") == 0.01, string.Join(" ", p.Lines.SelectMany(l => l)));
            // ETABS 23.2's torsion constants (T02, T04): CPM-W and four more I sizes.
            foreach (var (d, b, tf, tw, j) in new[] { (0.5, 0.2, 0.016, 0.01, 6.923077233930095E-07), (0.4, 0.2, 0.02, 0.01, 1.1468697079443523E-06), (0.3, 0.3, 0.01, 0.01, 2.9648008382822527E-07), (0.6, 0.15, 0.012, 0.02, 1.7410352594256373E-06), (0.5, 0.2, 0.016, 0.005, 5.436325438260708E-07) })
                Check(Math.Abs(EdbEdits.IShapeTorsion(d, b, tf, tw) / j - 1) < 1e-8, $"J of I {d} {b} {tf} {tw}: {EdbEdits.IShapeTorsion(d, b, tf, tw)} vs {j}");
        });

        // The Engine's own define_frame_shape names a pipe's wall TW (ETABS's line says T): every-button test 2026-12-06,
        // CPM-PIPE refused on the run copy.
        yield return ("edb save steel: a pipe made by define_frame_shape (wall TW) is written with ETABS's wall T", () =>
        {
            var back = Written("pipe-tw", m =>
            {
                var lines = m.Materials.Single(x => x.Name == "A992Fy50").Lines.Select(l => l.ToList()).ToList();
                m.Materials.Add(new Material { Name = "CPM-S355", Lines = lines });
                PropertyDefs.SetShape(m, "CPM-PIPE", null, "Steel Pipe", "CPM-S355", new Dictionary<string, double> { ["D"] = 0.3, ["TW"] = 0.01 });
            });
            var p = back.FrameSections.Single(x => x.Name == "CPM-PIPE");
            Check(p.Shape == "Steel Pipe" && p.Number("D") == 0.3 && p.Number("T") == 0.01, string.Join(" ", p.Lines.SelectMany(l => l)));
        });

        // Steel angles as define_frame_shape makes them (every-button test 2026-12-06: CPM-ANGLE refused on the run copy), each
        // record against ETABS 23.2's own save of the same angle: V01 equal legs, V04 unequal legs, V05 unequal thicknesses,
        // V06 both, either leg the longer (README-20-V.txt, README-21-V2.txt).
        yield return ("edb save steel: new steel angles (CPM-ANGLE, CPM-ANG2 to 5) are ETABS's own records (V01, V04 to V06); a size ETABS was not seen to make in metres is written and said not proven", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-steel-loads-angle.EDB");
            var model = EdbSave.Open(copy);
            var lines = model.Materials.Single(x => x.Name == "A992Fy50").Lines.Select(l => l.ToList()).ToList();
            model.Materials.Add(new Material { Name = "CPM-S355", Lines = lines });
            var angles = new (string Name, string Save, double D, double B, double Tf, double Tw)[]
            {
                ("CPM-ANGLE", "V01-steel-angle", 0.1, 0.1, 0.01, 0.01), ("CPM-ANG2", "V04-angle-unequal-legs", 0.15, 0.1, 0.01, 0.01),
                ("CPM-ANG3", "V05-angle-unequal-t", 0.1, 0.1, 0.012, 0.008), ("CPM-ANG4", "V06-angle-both", 0.2, 0.1, 0.015, 0.01),
                ("CPM-ANG5", "V06-angle-both", 0.1, 0.16, 0.008, 0.014),
            };
            foreach (var g in angles)
                PropertyDefs.SetShape(model, g.Name, null, "Steel Angle", "CPM-S355", new Dictionary<string, double> { ["D"] = g.D, ["B"] = g.B, ["TF"] = g.Tf, ["TW"] = g.Tw });
            var r = EdbSave.Save(copy, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            var made = ProgramModel.Open(output).Section(2).Field("FrameSections")!.Items!;
            foreach (var g in angles)
            {
                var file = Path.Combine(saves, g.Save + ".EDB");
                if (!File.Exists(file)) continue;
                var ours = made.Single(x => x.Field("Name")!.Text == g.Name).Items!;
                var theirs = ProgramModel.Open(file).Section(2).Field("FrameSections")!.Items!.First(x => x.Items![8].Number == 4 && Math.Abs(x.Items[12].Double - g.D) + Math.Abs(x.Items[13].Double - g.B) + Math.Abs(x.Items[14].Double - g.Tf) < 1e-9).Items!;
                for (var k = 9; k < Math.Min(ours.Count, theirs.Count); k++)
                    if (k != 52 && ours[k].Kind == RecordLayouts.Kind.Double && theirs[k].Kind == RecordLayouts.Kind.Double
                        && Math.Abs(ours[k].Double - theirs[k].Double) > 1e-9 * Math.Max(Math.Abs(theirs[k].Double), k is >= 27 and <= 32 ? g.D : k == 38 ? theirs[37].Double : 1e-9))
                        throw new Exception($"{g.Name} field {k}: {ours[k].Double:R}, ETABS {theirs[k].Double:R}");
            }
            model = EdbSave.Open(copy);
            model.Materials.Add(new Material { Name = "CPM-S355", Lines = lines });
            PropertyDefs.SetShape(model, "CPM-ANGLE", null, "Steel Angle", "CPM-S355", new Dictionary<string, double> { ["D"] = 0.1013, ["B"] = 0.1013, ["TF"] = 0.0107, ["TW"] = 0.0107 });
            r = EdbSave.Save(copy, model, output);
            // Refused by name until 2026-12-23; since then it is written by the rules and said not proven (Ahmed: "No way for things you can't do").
            Check(r.Written && EdbSave.NotProven(r.Edits).Any(x => x.Contains("CPM-ANGLE", StringComparison.Ordinal)), "a size ETABS was not seen to make: " + string.Join(" | ", r.Refused) + " / " + string.Join(" | ", r.Edits));
            File.Delete(output);
        });

        // A strip drawn by hand where no column stands at either end (every-button test 2026-12-06: define_strip CPM-STRIP
        // from (0, 2.5) to (12, 2.5) on the run copy, refused "a strip with an end where no column stands"): its ends are
        // kept as ETABS's N06 kept its own, the start station mark 3 counted with no support, the end mark 4 numbered.
        yield return ("edb save strip: a hand-drawn strip with no column at its ends is written (CPM-STRIP)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-strip-free-ends.EDB");
            var model = EdbSave.Open(copy);
            SlabDefs.SetStrip(model, "CPM-STRIP", "LVL 02-TOC", "A", [new double[] { 0, 2.5 }, new double[] { 12, 2.5 }], 1, 1);
            var r = EdbSave.Save(copy, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            try
            {
                var strip = ProgramModel.Open(output).Section(4).Items![5].Items!.Single(x => x.Field("Name")?.Text == "CPM-STRIP");
                var stations = strip.Items![5].Items![0].Items![11].Items!;
                var (first, last) = (stations[0].Items!, stations[^1].Items!);
                Check(first[7].Number == 3 && first[4].Number == 0 && first[5].Number == -1 && first[6].Number == -1, $"start: mark {first[7].Number}, {first[4].Number} {first[5].Number} {first[6].Number}");
                Check(last[7].Number == 4 && last[4].Number == 1 && last[5].Number == -1 && last[6].Number == 1 && Math.Abs(last[0].Double - 12) < 1e-9, $"end: mark {last[7].Number} at {last[0].Double}, {last[4].Number} {last[5].Number} {last[6].Number}");
                Check(stations.Skip(1).SkipLast(1).All(x => x.Items![7].Number == 0 && x.Items[5].Number == -1), "a station between the ends is not a plain one");
                var again = EdbSave.Save(output, EdbSave.Open(output), output + ".2.EDB");
                Check(again.Refused.Count == 0 && again.Edits.Count == 0, "second save: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
                File.Delete(output + ".2.EDB");
            }
            finally { File.Delete(output); }
        });

        yield return ("edb save loads: a point moment about global Y and a partial trapezoid force in local 2 on B608 in a new pattern, as ETABS saved them (T03)", () =>
        {
            string[] moment = ["TYPE", "\"POINTM\"", "DIR", "\"Y\"", "LC", "\"CPM-ASGL\"", "MVAL", "4", "RDIST", "0.25"];
            string[] tokens = ["TYPE", "\"TRAPF\"", "DIR", "\"2\"", "LC", "\"CPM-ASGL\"", "FSTART", "2", "FEND", "6", "RDSTART", "0.25", "RDEND", "0.75"];
            var back = Written("loads", m =>
            {
                m.LoadPatterns.Add(new LoadPattern { Name = "CPM-ASGL", Type = "Other" });
                m.LineLoads.Add(new LineLoad { Object = "B608", Story = "LVL 03-TOC", Tokens = [.. moment] });
                m.LineLoads.Add(new LineLoad { Object = "B608", Story = "LVL 03-TOC", Tokens = [.. tokens] });
            });
            foreach (var t in new[] { moment, tokens })
                Check(back.LineLoads.Any(l => l.Object == "B608" && l.Story == "LVL 03-TOC" && string.Join(" ", l.Tokens) == string.Join(" ", t)), "missing on B608: " + string.Join(" ", t));
            // ETABS 23.2's own save of the same two loads (T03, on T02, which also holds the steel material and sections).
            var etabs = EdbSave.Open(Path.Combine(folder, "etabs-saves", "run-copy", "T03-frame-loads.EDB"));
            foreach (var t in new[] { moment, tokens })
                Check(etabs.LineLoads.Any(l => l.Object == "B608" && l.Story == "LVL 03-TOC" && string.Join(" ", l.Tokens) == string.Join(" ", t)), "ETABS's T03 differs: " + string.Join(" ", t));
        });
    }
}
