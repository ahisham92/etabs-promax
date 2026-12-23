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
        yield return ("safe20 sections: only sizes that make no section are refused; the ones no save shows are said to be not proven", () =>
        {
            Check(EdbEdits.Safe20SteelIUnknown(18, 10, 1, 0.5) is null && EdbEdits.Safe20SteelIUnknown(450, 250, 25, 12) is null && EdbEdits.Safe20SteelIUnknown(18, 10, 10, 0.5) is not null, "a steel I's sizes");
            Check(EdbEdits.Safe20FilletUnknown(18, 10, 1, 0.5, 0.5) is null && EdbEdits.Safe20FilletUnknown(18, 10, 1, 0.5, 6) is not null, "a fillet wider than the flange");
            Check(EdbEdits.Safe20TrapezoidUnknown(450, 300, 200) is null && EdbEdits.Safe20TrapezoidUnknown(450, 300, 0) is not null && EdbEdits.Safe20CircleUnknown(0) is not null, "a trapezoid's and a circle's sizes");
            Check(EdbEdits.Safe20SectionDoubt(0.0254) is null && EdbEdits.Safe20SectionDoubt(0.001)?.Contains("not the inch") == true, "a file in mm");
        });
        yield return ("safe20 sections: a trapezoid's torsion constant by the closest rule is within 0.13% of SAFE 20.1's three saves", () =>
        {
            foreach (var (d, top, bottom, own) in new[] { (36.0, 24.0, 18.0, 71361.97997090341), (30, 24, 12, 37376.114679747974), (24, 20, 18, 28759.47687890103) })
                Check(Math.Abs(EdbEdits.Safe20TrapezoidTorsionNear(d, top, bottom) / own - 1) < 0.0013, $"{d} x {top} / {bottom}: {EdbEdits.Safe20TrapezoidTorsionNear(d, top, bottom)}, SAFE's {own}");
            // The size only scales it, and without a slope it is a rectangle's to within its mesh.
            Check(Math.Abs(EdbEdits.Safe20TrapezoidTorsionNear(0.36, 0.24, 0.18) / EdbEdits.Safe20TrapezoidTorsionNear(36, 24, 18) - 1e-8) < 1e-14, "the size to the fourth power");
            Check(Math.Abs(EdbEdits.Safe20TrapezoidTorsionNear(36, 24, 24) / EdbEdits.Safe20RectangleTorsion(36, 24) - 1) < 0.01, "a rectangle");
        });
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;

        var steel = new Dictionary<string, double> { ["D"] = 18, ["B"] = 10, ["TF"] = 1, ["TW"] = 0.5 };
        yield return ("safe20 sections: a column's drawn bars follow its cover and bar sizes, and changed back they are SAFE's own again", () =>
        {
            var (changed, back) = (Path.Combine(Path.GetTempPath(), "cpm-safe20-bars.FDB"), Path.Combine(Path.GetTempPath(), "cpm-safe20-bars-back.FDB"));
            void Bars(string from, string to, string cover, string bar, string tie, string pattern)
            {
                var model = EdbSave.Open(from);
                DefineTables.SetRebar(model, "COL", new Dictionary<string, string> { ["COVER"] = cover, ["PATTERN"] = pattern });
                DefineTables.SetBarSizes(model, "COL", new Dictionary<string, string> { ["BarSizeLong"] = bar, ["BarSizeCorn"] = bar, ["BarSizeConf"] = tie });
                var r = EdbSave.Save(from, model, to);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            }
            try
            {
                Bars(start, changed, "2", "#8", "#3", "R-6-4");
                var col = ProgramModel.Open(changed).Section(2).Field("FrameSections")!.Items!.First(f => f.Field("Name")?.Text == "COL");
                var drawn = col.Field("Rebars")!.Items!;
                var area = drawn[0].Field("Area")!.Double;
                var inset = 2 + Math.Sqrt(4 * 0.11 / Math.PI) + Math.Sqrt(4 * area / Math.PI) / 2;
                Check(drawn.Count == 16 && drawn.All(b => Math.Abs(b.Field("Area")!.Double - 0.79) < 1e-6) && Math.Abs(drawn[0].Field("X")!.Double - inset) < 1e-6 && Math.Abs(drawn[0].Field("Y")!.Double - (12 - inset)) < 1e-6,
                    $"{drawn.Count} bars of {area}, the first at {drawn[0].Field("X")!.Double}, {drawn[0].Field("Y")!.Double}, not {inset}");
                Bars(changed, back, "1.5", "#9", "#4", "R-5-3");
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(back), ProgramModel.Open(start), new HashSet<int> { 1, 3, 4, 6, 7, 8, 9, 10, 11 }).Where(d => d.Path.Contains("/FrameSection@", StringComparison.Ordinal)
                    && !d.Path.EndsWith("/Guid", StringComparison.Ordinal) && !(double.TryParse(d.Ours, out var a) && double.TryParse(d.Theirs, out var b) && Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b)))).ToList();
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(12).Select(d => $"{d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(changed); File.Delete(back); }
        });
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
        // A file in metric units: SAFE keeps a section's values in the file's own units and the rules hold proportions only, so
        // RC-PN with its unit words changed and the same numbers typed gets the values of Ehab's saves, said to be not proven.
        foreach (var (save, define) in saves.Where(x => x.Save.StartsWith("sec-", StringComparison.Ordinal)))
        {
            var theirs = Path.Combine(folder, save + ".FDB");
            if (!File.Exists(theirs)) continue;
            yield return ($"safe20 sections: {save}'s sizes typed in a file in kN and m", () =>
            {
                var (metric, output) = (Path.Combine(Path.GetTempPath(), $"cpm-safe20-m-{save}.FDB"), Path.Combine(Path.GetTempPath(), $"cpm-safe20-m-{save}-out.FDB"));
                try
                {
                    Metric(start, metric);
                    var model = EdbSave.Open(metric);
                    Check(model.Units is { Force: "KN", Length: "M" }, $"the file's units read {model.Units.Force}, {model.Units.Length}");
                    define(model);
                    var r = EdbSave.Save(metric, model, output);
                    Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                    Check((r.Unproven ?? []).Any(u => u.Contains("not the inch", StringComparison.Ordinal)), "not said to be not proven: " + string.Join(" | ", r.Unproven ?? []));
                    var (ours, own) = (Values(output), Values(theirs));
                    // Field 53, the principal angle, is the sign of SAFE's own rounding on some of them (above).
                    var off = ours.Zip(own).Select((v, k) => (Field: k, Ours: v.First, Own: v.Second)).Where(v => v.Field != 53 && Math.Abs(v.Ours - v.Own) > 1e-7 * Math.Max(1, Math.Abs(v.Own))).ToList();
                    Check(ours.Count == own.Count && off.Count == 0, string.Join(" | ", off.Select(v => $"field {v.Field}: {v.Ours} / {v.Own}")));
                }
                finally { File.Delete(metric); File.Delete(output); }
            });
        }
        yield return ("safe20 sections: a steel I with two different flanges and a fillet is written by the rules of the two saves, and said to be not proven", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-unequal-fillet.FDB");
            List<double> Made(double bottom, double thick, double r, bool doubt)
            {
                var model = EdbSave.Open(start);
                PropertyDefs.SetShape(model, "FSec1", null, "Steel I/Wide Flange", "A992Fy50", new Dictionary<string, double>(steel) { ["BBOTTOM"] = bottom, ["TFBOTTOM"] = thick });
                PropertyDefs.SetFrameExtras(model.FrameSections.Find(x => x.Name == "FSec1")!, new Dictionary<string, string> { ["FilletRad"] = r.ToString(System.Globalization.CultureInfo.InvariantCulture) });
                var saved = EdbSave.Save(start, model, output);
                Check(saved.Written, "not written: " + string.Join(" | ", saved.Refused));
                Check((saved.Unproven ?? []).Any(u => u.Contains("two different flanges", StringComparison.Ordinal)) == doubt, "not proven: " + string.Join(" | ", saved.Unproven ?? []));
                return Values(output);
            }
            try
            {
                var (plain, round) = (Made(14, 1.5, 0, false), Made(14, 1.5, 0.5, true));
                // Each fillet of three 30 degree chords adds a quarter of the radius squared.
                Check(Math.Abs(round[34] - plain[34] - 0.25) < 1e-9, $"the area grew by {round[34] - plain[34]}");
                Check(round[21] == 0.5 && round[36] == plain[36] && round[37] > plain[37] && round[69] == plain[69], "the radius, J, I33 and the warping constant");
                // Flanges a hair apart give the equal section's own values, so the two ways to work them out agree.
                var (near, equal) = (Made(10 + 1e-7, 1, 0.5, true), Made(10, 1, 0.5, false));
                foreach (var k in new[] { 34, 36, 37, 38, 42, 43, 44, 46, 47, 48, 49 }) Check(Math.Abs(near[k] - equal[k]) < 1e-4 * equal[k], $"field {k}: {near[k]} / {equal[k]}");
            }
            finally { File.Delete(output); }
        });
    }

    /// <summary>The numbers of FSec1's record in a file, 0 for a field that is no number.</summary>
    static List<double> Values(string file) => ProgramModel.Open(file).Section(2).Field("FrameSections")!.Items!.Single(x => x.Field("Name")?.Text == "FSec1").Items!
        .Select(v => v.Kind == RecordLayouts.Kind.Double ? v.Double : 0).ToList();

    /// <summary>A copy of a SAFE file with its unit words made kN and m, its numbers as they are.</summary>
    internal static void Metric(string from, string to)
    {
        var model = ProgramModel.Open(from);
        var units = model.Section(1).Items![1].Items!;
        (units[1].Number, units[2].Number) = (6, 4); // M and KN of EdbModel.LengthUnits and ForceUnits
        File.WriteAllBytes(to, model.Write());
    }
}
