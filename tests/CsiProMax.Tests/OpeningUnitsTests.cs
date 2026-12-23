using CsiProMax.Model;

/// <summary>An opening's line (AREA "x" AREA 4 ...) keeps its corner count when the model's units change: the count is not
/// an area. On 00-base (mm) shown in m, draw_opening's count went to 4000000 and the .EDB save refused the opening
/// (every-option test draw_opening delete, 2026-12-16).</summary>
static class OpeningUnitsTests
{
    public static IEnumerable<(string, Action)> All()
    {
        yield return ("units: an opening's AREA line keeps its corner count from m to mm and back", () =>
        {
            var m = CsiProMax.E2k.E2kReader.Read("$ CONTROLS\n  UNITS  \"KN\"  \"M\"  \"C\"\n$ STORIES - IN SEQUENCE FROM TOP\n  STORY \"L1\"  HEIGHT 3\n  STORY \"Base\"  ELEV 0\n");
            SlabDefs.SetOpening(m, "CPM-OPD", "L1", [[6600, 6600], [6601, 6600], [6601, 6601], [6600, 6601]]);
            var mm = ModelUnits.Convert(m, new Units { Force = "kN", Length = "mm", Temperature = "C" });
            var o = SlabDefs.Openings(mm).Find(x => x.Name == "CPM-OPD") ?? throw new Exception("the opening is gone in mm: " + string.Join(" | ", CsiProMax.E2k.E2kWriter.Write(mm).Split('\n').Where(l => l.Contains("CPM-OPD"))));
            if (o.Plan.Count != 4 || o.Plan[1][0] != 6601000) throw new Exception($"{o.Plan.Count} corners, second at {o.Plan.ElementAtOrDefault(1)?[0]}");
            var back = ModelUnits.Convert(mm, m.Units);
            if (CsiProMax.E2k.E2kWriter.Write(back) != CsiProMax.E2k.E2kWriter.Write(m)) throw new Exception("m -> mm -> m not the same");
        });
    }
}
