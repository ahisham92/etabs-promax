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
        yield return ("edb steel fillet: the outline with no fillet gives the plain I's properties, and a radius ETABS was not seen to make is by the rules", () =>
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
            // By the rules against ETABS's own on every size of SWEEP16 and SWEEP17, in mm: how far one it was not seen to make can be off (Ahmed 2026-12-23).
            var rule = typeof(EdbEdits).GetMethod("FilletByRule", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            var (exact, sizes) = (0, 0);
            foreach (var line in File.ReadLines(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/Seeds/sections-metres-etabs.txt")).Where(l => l.StartsWith("IFM ", StringComparison.Ordinal)))
            {
                static double Num(string x) => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture);
                var words = line.Trim().Split(' ');
                var s = words[1..6].Select(Num).ToArray();
                var own = words[6..].Select(x => x.Split('=')).ToDictionary(x => int.Parse(x[0]), x => Num(x[1]));
                var ours = (((int Field, double Value)[])rule.Invoke(null, [0.001, s[0], s[1], s[2], s[3], s[4]])!).ToDictionary(x => x.Field, x => x.Value);
                double Off(int k) => Math.Abs(ours[k] / own[k] - 1);
                sizes++;
                if (Off(39) < 1e-9) exact++;
                Check(Off(35) < (s[4] > 3 ? 0.013 : 0.08) && Off(39) < 0.012 && Off(40) < 0.017, $"{line}: {Off(35)} {Off(39)} {Off(40)}");
            }
            Check(sizes == 456 && exact >= 390, $"{exact} of {sizes} As2 are ETABS's own");
            // The rolled sizes ETABS 23.2 made with their radii (SWEEP16, 2026-12-22), in metres and in millimetres; no others.
            foreach (var (h, w, f, t, r) in new[] { (300.0, 150.0, 10.7, 7.1, 15.0), (290.0, 300.0, 14.0, 8.5, 27.0), (300.0, 300.0, 19.0, 11.0, 27.0), (500.0, 200.0, 16.0, 10.0, 12.0) })
                Check(EdbEdits.FilletKnown(0.001, h, w, f, t, r) && EdbEdits.FilletKnown(1, h / 1000, w / 1000, f / 1000, t / 1000, r / 1000), $"{h} x {w} with radius {r} is not known");
            Check(!EdbEdits.FilletKnown(1, 0.5, 0.2, 0.016, 0.01, 0.0133) && !EdbEdits.FilletKnown(0.001, 300, 150, 10.7, 7.1, 15.0004) && !EdbEdits.FilletKnown(0.0254, 12, 6, 0.4, 0.3, 0.6), "a size ETABS was not seen to make is taken");
        });
    }
}
