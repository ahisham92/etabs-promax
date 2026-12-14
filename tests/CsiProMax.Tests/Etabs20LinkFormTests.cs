using CsiProMax.Assistant.Etabs;

/// <summary>
/// ETABS 20.0.0's Link Property Definitions - Damper - Exponential has no FLDamper, FLDLength, FDLModulus or FDLArea: its
/// rows are compared on the fields it has, and those are named as not in that version (0.4.114 rerun and its check on
/// main, Ehab's PC, 2026-12-14). On ETABS 23.2 a missing field is still a failure.
/// </summary>
static class Etabs20LinkFormTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 20 rerun: the link form's check names the fields an older ETABS has not, and still compares the rest", () =>
        {
            string[] fields = ["Name", "Direction", "TransK", "TransC", "Mass", "Weight"];
            var mine = new List<string[]> { new[] { "CPM-LDMP", "U1", "500", "10", "0.01", "0.2" } };
            var rows = new[] { new Dictionary<string, string> { ["Name"] = "CPM-LDMP", ["TransK"] = "500", ["Mass"] = "0.01", ["Weight"] = "0.2", ["FLDamper"] = "Yes", ["FLDLength"] = "4" } };
            const string t = "Link Property Definitions - Damper - Exponential";
            var (wrong, absent) = EtabsLinkRoundTrip.CompareRows(t, "CPM-LDMP", fields, mine, rows, older: true);
            Check(wrong.Count == 0, "ETABS 20: " + string.Join("; ", wrong));
            Check(absent.Count == 2 && absent.All(a => a.Contains("FLD")), "the two fields named: " + string.Join("; ", absent));
            var (wrong23, _) = EtabsLinkRoundTrip.CompareRows(t, "CPM-LDMP", fields, mine, rows, older: false);
            Check(wrong23.Count == 2, "ETABS 23.2: a missing field is a failure");
            mine[0][4] = "0";
            Check(EtabsLinkRoundTrip.CompareRows(t, "CPM-LDMP", fields, mine, rows, older: true).Wrong.Count == 1, "a value that differs is still a failure on ETABS 20");
        });
    }
}
