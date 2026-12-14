using CsiProMax.ProgramFiles;
/// <summary>A steel I's fillet radius (Ahmed 2026-12-14 22:48 UTC: every gap accepted as "not exact" must be identical):
/// the outline's properties with no fillet are the plain I's, and the fillet itself is refused by name, since ETABS's J,
/// As2 and As3 with a fillet are not known exactly. The U03 comparison is in EdbSaveFormRowsTests (needs ETABS's save).</summary>
static class EdbSteelFilletTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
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
