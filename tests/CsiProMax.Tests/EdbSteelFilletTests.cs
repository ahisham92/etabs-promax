using CsiProMax.ProgramFiles;
/// <summary>A steel I's fillet radius (Ahmed 2026-12-14 22:48 UTC: every gap accepted as "not exact" must be identical):
/// the outline's properties with no fillet are the plain I's, and the fillet itself is refused by name, since ETABS's J,
/// As2 and As3 with a fillet are not known exactly. The U03 comparison is in EdbSaveFormRowsTests (needs ETABS's save).</summary>
static class EdbSteelFilletTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        // The Ultimate sweep (FR01-FR12, ETABS 23.2 PropFrame.GetSectProps in N mm, 2026-12-14 22:58 UTC): the outline's
        // area, inertia, moduli and radii are ETABS's own on every fillet; J and the shear areas are what stays refused.
        var sweep = "/mnt/project-files/pc-captures/tonight/results/SWEEP";
        if (File.Exists(Path.Combine(sweep, "sweep-props.txt")) && File.Exists(Path.Combine(sweep, "SWEEP.e2k")))
            yield return ("edb steel fillet: the outline gives ETABS's area, inertia, moduli and radii on the FR01-FR12 sweep", () =>
            {
                var dims = File.ReadLines(Path.Combine(sweep, "SWEEP.e2k")).Where(l => l.TrimStart().StartsWith("FRAMESECTION  \"FR", StringComparison.Ordinal) && l.Contains(" D ", StringComparison.Ordinal))
                    .ToDictionary(l => l.Split('"')[1], l => { var w = l.Split(' ', StringSplitOptions.RemoveEmptyEntries); double V(string k) { var i = Array.IndexOf(w, k); return i < 0 ? 0 : double.Parse(w[i + 1], System.Globalization.CultureInfo.InvariantCulture); } return (D: V("D"), B: V("B"), TF: V("TF"), TW: V("TW"), R: V("R")); });
                var off = new List<string>();
                foreach (var line in File.ReadLines(Path.Combine(sweep, "sweep-props.txt")).Where(l => l.StartsWith("FR", StringComparison.Ordinal)))
                {
                    var c = line.Split('\t'); var (d, b, tf, tw, r) = dims[c[0]];
                    double E(int i) => double.Parse(c[i], System.Globalization.CultureInfo.InvariantCulture);
                    var v = EdbEdits.FilletValues(d, b, tf, tw, r).ToDictionary(x => x.Field, x => x.Value);
                    // Columns: 3 Area, 7 I22, 8 I33, 9 S22, 10 S33, 11 Z22, 12 Z33, 13 R22, 14 R33.
                    foreach (var (col, field) in new[] { (3, 33), (7, 37), (8, 36), (9, 43), (10, 41), (11, 46), (12, 45), (13, 48), (14, 47) })
                        if (Math.Abs(v[field] - E(col)) > 1e-12 * Math.Abs(E(col))) off.Add($"{c[0]} {col}: {v[field]} / {E(col)}");
                }
                Check(off.Count == 0, string.Join(" | ", off.Take(12)));
            });
        yield return ("edb steel fillet: the outline with no fillet gives the plain I's properties, and a fillet radius is refused by name", () =>
        {
            double d = 0.5, b = 0.2, tf = 0.016, tw = 0.01, hw = d - 2 * tf;
            var v = EdbEdits.FilletValues(d, b, tf, tw, 0).ToDictionary(x => x.Field, x => x.Value);
            var want = new Dictionary<int, double>
            {
                [33] = 2 * b * tf + hw * tw, [36] = (b * d * d * d - (b - tw) * hw * hw * hw) / 12, [37] = (2 * tf * b * b * b + hw * tw * tw * tw) / 12,
                [45] = b * tf * (d - tf) + tw * hw * hw / 4, [46] = tf * b * b / 2 + hw * tw * tw / 4,
            };
            foreach (var (k, w) in want) Check(Math.Abs(v[k] - w) <= 1e-12 * Math.Abs(w), $"{k}: {v[k]} / {w}");
            Check(EdbEdits.FilletRefusal.StartsWith("fillet radius:", StringComparison.Ordinal) && EdbEdits.FilletRefusal.Contains("J/As2/As3"), EdbEdits.FilletRefusal);
            var source = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/ProgramFiles/EdbSave.DefinitionNotes.cs"));
            Check(source.Contains("refused.Add($\"frame section {name}: {EdbEdits.FilletRefusal}", StringComparison.Ordinal) && !source.Contains("e.SetSteelFillet(", StringComparison.Ordinal),
                "the save plan does not refuse the fillet radius by name");
        });
    }
}
