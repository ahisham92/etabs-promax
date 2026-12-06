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
