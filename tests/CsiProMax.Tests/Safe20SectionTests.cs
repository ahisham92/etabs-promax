using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The definitions of Ehab's SAFE 20.1 saves of 2026-12-22 (issue 784): a stiff and a waffle slab, a steel I without and
/// with a fillet radius, a concrete trapezoid and a concrete circle. Each defined on RC-PN by the Engine's own commands and
/// saved gives his file, record for record. Needs CPM_SAFE20_OWN = the saves folder.
/// </summary>
static class Safe20SectionTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe20 sections: sizes no save shows are refused by name", () =>
        {
            const double inch = 0.0254;
            Check(EdbEdits.Safe20SteelIUnknown(18, 10, 1, 0.5, inch) is null && EdbEdits.Safe20SteelIUnknown(21.1, 8.3, 0.7, 0.43, inch) is null, "a steel I of other sizes");
            Check(EdbEdits.Safe20SteelIUnknown(450, 250, 25, 12, 0.001)?.Contains("not the inch") == true, "a steel I in mm");
            Check(EdbEdits.Safe20FilletUnknown(18, 10, 1, 0.5, 0.5) is null && EdbEdits.Safe20FilletUnknown(18, 10, 1, 0.5, 6) is not null, "a fillet wider than the flange");
            Check(EdbEdits.Safe20TrapezoidUnknown(18, 12, 9, inch) is null && EdbEdits.Safe20TrapezoidUnknown(30, 24, 18, inch) is null && EdbEdits.Safe20TrapezoidUnknown(30, 24, 18, 0.001) is not null, "a trapezoid of another proportion, or in mm");
        });
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;

        var steel = new Dictionary<string, double> { ["D"] = 18, ["B"] = 10, ["TF"] = 1, ["TW"] = 0.5 };
        var saves = new (string Save, Action<StructuralModel> Define)[]
        {
            ("slab-stiff", m => PropertyDefs.SetShellType(m, "Slab2", null, false, "Stiff", "ShellThin", 8, "4000Psi", false, null)),
            ("slab-waffle", m => PropertyDefs.SetShellType(m, "Slab2", null, false, "Waffle", "ShellThin", 4, "4000Psi", false, new PropertyDefs.Ribs(8, 6, 6, 36, 1, 36))),
            ("sec-steel-i", m => PropertyDefs.SetShape(m, "FSec1", null, "Steel I/Wide Flange", "A992Fy50", steel)),
            ("sec-steel-i-fillet", m =>
            {
                PropertyDefs.SetShape(m, "FSec1", null, "Steel I/Wide Flange", "A992Fy50", steel);
                var f = m.FrameSections.Find(x => x.Name == "FSec1")!;
                PropertyDefs.SetFrameExtras(f, new Dictionary<string, string> { ["FilletRad"] = "0.5", ["Color"] = "Magenta" });
            }),
            ("sec-trapezoid", m => FrameTableShapes.Set(m, "FSec1", null, "Concrete Trapezoid", "4000Psi", new Dictionary<string, string> { ["t3"] = "36", ["t2"] = "24", ["t2b"] = "18" })),
            ("sec-trapezoid-2", m => FrameTableShapes.Set(m, "FSec1", null, "Concrete Trapezoid", "4000Psi", new Dictionary<string, string> { ["t3"] = "30", ["t2"] = "24", ["t2b"] = "12" })),
            ("sec-trapezoid-3", m => FrameTableShapes.Set(m, "FSec1", null, "Concrete Trapezoid", "4000Psi", new Dictionary<string, string> { ["t3"] = "24", ["t2"] = "20", ["t2b"] = "18" })),
            ("sec-circle-2", m => PropertyDefs.SetShape(m, "FSec1", null, "Concrete Circle", "4000Psi", new Dictionary<string, double> { ["D"] = 12 })),
            ("sec-steel-i-2", m =>
            {
                PropertyDefs.SetShape(m, "FSec1", null, "Steel I/Wide Flange", "A992Fy50", new Dictionary<string, double>(steel) { ["BBOTTOM"] = 14, ["TFBOTTOM"] = 1.5 });
                PropertyDefs.SetFrameExtras(m.FrameSections.Find(x => x.Name == "FSec1")!, new Dictionary<string, string> { ["Notes"] = "field check" });
            }),
            ("sec-circle", m => PropertyDefs.SetShape(m, "FSec1", null, "Concrete Circle", "4000Psi", new Dictionary<string, double> { ["D"] = 36 })),
        };
        foreach (var (save, define) in saves)
        {
            var theirs = Path.Combine(folder, save + ".FDB");
            if (!File.Exists(theirs)) continue;
            yield return ($"safe20 sections: {save} defined on RC-PN as SAFE 20.1 saved it", () =>
            {
                var model = EdbSave.Open(start);
                define(model);
                var output = Path.Combine(Path.GetTempPath(), $"cpm-safe20-{save}.FDB");
                try
                {
                    var r = EdbSave.Save(start, model, output);
                    Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                    // Numbers to rounding: SAFE's own inertia product and centroid offsets are its rounding (1e-13), and so is
                    // the angle of a circle's principal axes. Field 43 of the slabs already there is SAFE's to fill in.
                    bool Same(ProgramFileDiff.Difference d) =>
                        d.Path.EndsWith("/Guid", StringComparison.Ordinal)
                        || d.Path.EndsWith("/PrincipalAngle", StringComparison.Ordinal) && save is "sec-circle" or "sec-circle-2" or "sec-steel-i-fillet"
                        // 90 and -90 are the same axes: the sign is that of SAFE's rounding of the inertia product (sec-trapezoid-2).
                        || d.Path.EndsWith("/PrincipalAngle", StringComparison.Ordinal) && Number(d.Ours) is { } ours && Number(d.Theirs) is { } angle && Math.Abs(Math.Abs(ours - angle) - 180) < 1e-8
                        // sec-trapezoid-3's section has the next colour of SAFE's list, and its As3 5e-8 more from one slice line's rounding.
                        || save == "sec-trapezoid-3" && (d.Path.EndsWith("/Color", StringComparison.Ordinal) || d.Path.EndsWith("/As3", StringComparison.Ordinal) && Number(d.Ours) is { } as3 && Number(d.Theirs) is { } own && Math.Abs(as3 - own) < 1e-7 * own)
                        || d.Path.Contains("/ShellProperty@8/43", StringComparison.Ordinal)
                        || Number(d.Ours) is { } a && Number(d.Theirs) is { } b && Math.Abs(a - b) <= 1e-8 * Math.Max(1, Math.Abs(b));
                    static double? Number(string v) => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) ? x : null;
                    var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 1, 3, 6, 8, 9, 10, 11 }).Where(d => !Same(d)).ToList();
                    Check(diffs.Count == 0, $"{diffs.Count}: " + string.Join(" | ", diffs.Take(12).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
                }
                finally { File.Delete(output); }
            });
        }
    }
}
