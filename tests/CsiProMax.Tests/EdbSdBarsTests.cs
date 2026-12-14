using System.Globalization;
using CsiProMax.ProgramFiles;

/// <summary>
/// The rebar shape of a concrete section with column bars made a section designer section (SdRectBars), against ETABS
/// 23.2's save SD2 of tonight's captures (2026-12-14, Ahmed's PC): CPM-COL 600 x 400, 4 bars along 3 and 3 along 2,
/// bar 20 (314.2), ties 10, cover 40, 4000Psi and A615Gr60, converted in place; FSec1 a copy of BM300x500.
/// </summary>
static class EdbSdBarsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    const string Sd2 = "/mnt/project-files/pc-captures/tonight/results/SD2/SD2-colbars.EDB";
    // SD2's 4000Psi f'c and A615Gr60 fy, as the file holds them.
    const double Fc = 27.57903155806312, Fy = 413.68547337094685;

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SD rebar shape: SD2's layout of CPM-COL and FSec1", () =>
        {
            var col = SdRectBars.Layout(600, 400, 40, 10, 20, 4, 3);
            Check(col.Depth == 500 && col.Width == 300, $"CPM-COL rebar shape {col.Depth} x {col.Width}, SD2 500 x 300");
            Check(col.Sides.SequenceEqual([1, 2, 1, 2]), "CPM-COL sides, SD2 1 2 1 2");
            Check(col.Spacings.SequenceEqual([240, 280.0 / 3, 240, 280.0 / 3]) && col.Spacings[1] == 93.33333333333333, "CPM-COL spacings, SD2 240 93.33333333333333");
            Check(col.Count == 10, "CPM-COL bars, SD2 10");
            var fsec = SdRectBars.Layout(500, 300, 40, 10, 20, 3, 5);
            Check(fsec.Depth == 400 && fsec.Width == 200 && fsec.Sides.SequenceEqual([3, 1, 3, 1]) && fsec.Spacings.SequenceEqual([95.0, 90, 95, 90]) && fsec.Count == 12,
                "FSec1 rebar shape, SD2 400 x 200, sides 3 1 3 1, spacings 95 90, 12 bars");
            Check(SdRectBars.MainBarArea(314.2) == 314.20001220703125, "bar area in single precision, SD2 314.20001220703125");
        });
        yield return ("SD rebar shape: SD2's fibre hinge of CPM-COL and FSec1", () =>
        {
            foreach (var (area, count, yield, squash) in new[] { (240000.0, 10, 1299799.8078302296, -6852266.923231389), (150000.0, 12, 1559759.7693962755, -4987699.906116868) })
            {
                var h = SdRectBars.Hinge(area, Fc, Fy, 314.2, count);
                // Both to ETABS's own sums over the fibres: within two binary digits (FSec1's squash load to the last digit).
                Check(Math.Abs(h.Squash - squash) <= 4e-15 * Math.Abs(squash), $"squash {h.Squash:R}, SD2 {squash:R}");
                Check(Math.Abs(h.Yield - yield) <= 1e-15 * 4 * yield, $"yield {h.Yield:R}, SD2 {yield:R}");
            }
        });
        yield return ("SD rebar shape: SD2's own records hold the rule (needs the capture)", () =>
        {
            if (!File.Exists(Sd2)) return;
            var m = ProgramModel.ReadOnly(ProgramFile.Read(Sd2));
            var lines = ProgramFileDiff.Dump(m, 2).Where(l => l.StartsWith("/SDSections/", StringComparison.Ordinal)).ToList();
            string Field(int entry, string tail) => lines.First(l => l.StartsWith($"/SDSections/{entry}/", StringComparison.Ordinal) && l.Contains(tail, StringComparison.Ordinal));
            double Num(string l) => double.Parse(l[(l.LastIndexOf(": ", StringComparison.Ordinal) + 2)..], CultureInfo.InvariantCulture);
            Check(Field(1, "S_SDSection@5/Name").EndsWith("\"CPM-COL\"", StringComparison.Ordinal), "SD2's second entry is CPM-COL");
            var col = SdRectBars.Layout(600, 400, 40, 10, 20, 4, 3);
            Check(Num(Field(1, "Shapes/1/S_SDSectionObject@2/RebarObject/S_SDRebarObject@3/0:")) == col.Depth && Num(Field(1, "Shapes/1/S_SDSectionObject@2/RebarObject/S_SDRebarObject@3/1:")) == col.Width, "CPM-COL size");
            for (var i = 0; i < 4; i++)
            {
                Check(Num(Field(1, $"Shapes/1/S_SDSectionObject@2/RebarObject/S_SDRebarObject@3/8/{i}:")) == col.Spacings[i], $"CPM-COL spacing {i}");
                Check(Num(Field(1, $"Shapes/1/S_SDSectionObject@2/RebarObject/S_SDRebarObject@3/10/{i}:")) == col.Sides[i], $"CPM-COL side {i}");
            }
            Check(Num(Field(1, "Shapes/1/S_SDSectionObject@2/RebarObject/S_SDRebarObject@3/NumBars:")) == col.Count, "CPM-COL bar count");
            var h = SdRectBars.Hinge(240000, Fc, Fy, 314.2, 10);
            var squash = Num(Field(1, "FiberHinge/S_SDFiberHinge@1/6:"));
            Check(Math.Abs(squash - h.Squash) <= 4e-15 * Math.Abs(squash), $"CPM-COL squash load {h.Squash:R}, SD2 {squash:R}");
        });
    }
}
