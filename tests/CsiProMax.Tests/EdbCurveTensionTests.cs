using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>A spline's tension (W17), a wall's circular edges (W18, on W08a) and a circular beam made straight again
/// (W19a -> W19), as ETABS 23.2 Plus saved them in FINALSAVES2 (2026-12-17).</summary>
static class EdbCurveTensionTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    const string Root = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES2";
    const string Vd02 = "/mnt/project-files/pc-captures/tonight/verify/demcbl/VD02-spandrel.EDB";
    static string Full(Value v) => v.Items is { } l ? "[" + string.Join(",", l.Select(Full)) + "]" : v.Kind is Kind.Double or Kind.Single ? v.Double.ToString("R") : v.Kind == Kind.Text ? v.Text : v.Number.ToString();
    static ProgramModel Read(string f) => ProgramModel.ReadOnly(ProgramFile.Read(f));
    static string W(string save) => Path.Combine(Root, save, save + ".EDB");
    static Value Frame(string file, string guid) => Read(file).Section(4).Items![1].Items!.Single(f => f.Items![0].Text == guid);

    /// <summary>Saves a copy of <paramref name="from"/> with the Engine's change made, and gives the new file.</summary>
    static string Saved(string from, Action<StructuralModel> change)
    {
        var copy = Path.Combine(Path.GetTempPath(), "cpm-ct-" + Guid.NewGuid().ToString("N") + ".EDB");
        File.Copy(from, copy);
        try
        {
            var m = EdbSave.Open(copy);
            change(m);
            var r = EdbSave.Save(copy, m, copy + ".1.EDB");
            if (!r.Written) throw new Exception("not written: " + string.Join(" | ", r.Refused));
            return copy + ".1.EDB";
        }
        finally { File.Delete(copy); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb curve: a spline's tension is the double in the two whole numbers after the type (W17: 0 and 0x3FE00000 for 0.5)", () =>
        {
            Value I(long x) => new() { Kind = Kind.Int32, Number = x };
            var curve = new Value { Kind = Kind.Record, Class = "CurveData", Format = 1, Items = [I(4), I(0), I(1071644672), I(3)] };
            Check(EdbEdits.CurveTension(curve) == 0.5, $"tension {EdbEdits.CurveTension(curve)}, W17 0.5");
            curve.Items[2].Number = 0;
            Check(EdbEdits.CurveTension(curve) == 0, "G06b's 0 and 0 are not tension 0");
        });
        if (!File.Exists(Vd02) || !File.Exists(W("W17")) || !File.Exists(W("W18")) || !File.Exists(W("W19"))) yield break;

        yield return ("edb curve: the reader gives W17's B1 its Spline Curve at TENSION 0.5", () =>
        {
            var c = EdbSave.Open(W("W17")).Curves?.SingleOrDefault(x => x.Label == "B1" && x.Story == "Story2");
            Check(c is { Type: "Spline Curve", Extra: ["TENSION", "0.5"], Points.Count: 3 }, $"B1's curve: {c?.Type} {string.Join(" ", c?.Extra ?? [])}");
        });

        yield return ("edb save: beam B1 a Spline Curve through (3000, 500) at tension 0.5 is W17's record (ETABS 23.2 Plus, 2026-12-17)", () =>
        {
            var saved = Saved(Vd02, m => EtabsObjects.SetCurve(m, "line", "B1", "Story2", 0, "Spline Curve", [[3000, 500]], "0.5"));
            try
            {
                const string b1 = "55274f49-104a-4905-b402-455560324388";
                var (ours, theirs) = (Full(Frame(saved, b1).Field("Curve")!), Full(Frame(W("W17"), b1).Field("Curve")!));
                Check(ours == theirs, $"curve {ours} / W17's {theirs}");
            }
            finally { File.Delete(saved); }
        });

        yield return ("edb save: wall W1's Circular Curve through (3000, 13000) is W18's edges 1 and 3 (ETABS 23.2 Plus, 2026-12-17)", () =>
        {
            var saved = Saved(W("W08a"), m => EtabsObjects.SetCurve(m, "wall", "W1", "Story2", 0, "Circular Curve", [[3000, 13000]]));
            try
            {
                var (ours, theirs) = (Read(saved).Section(4).Items![2].Items!, Read(W("W18")).Section(4).Items![2].Items!);
                Check(ours.Count == theirs.Count, $"{ours.Count} shells, W18 {theirs.Count}");
                for (var k = 0; k < ours.Count; k++)
                    for (var e = 0; e < ours[k].Items![7].Items!.Count; e++)
                        Check(Full(ours[k].Items![7].Items![e]) == Full(theirs[k].Items![7].Items![e]), $"shell {k + 1} edge {e + 1}: {Full(ours[k].Items![7].Items![e])} / W18's {Full(theirs[k].Items![7].Items![e])}");
            }
            finally { File.Delete(saved); }
        });

        yield return ("edb save: W19a's circular B1 made a Straight Line is W19's record, its third point now the J end (ETABS 23.2 Plus, 2026-12-17)", () =>
        {
            var saved = Saved(W("W19a"), m => EtabsObjects.SetCurve(m, "line", "B1", "Story2", 0, "Straight Line", []));
            try
            {
                const string b1 = "55274f49-104a-4905-b402-455560324388";
                var (ours, theirs) = (Full(Frame(saved, b1).Field("Curve")!), Full(Frame(W("W19"), b1).Field("Curve")!));
                Check(ours == theirs, $"curve {ours} / W19's {theirs}");
            }
            finally { File.Delete(saved); }
        });
    }
}
