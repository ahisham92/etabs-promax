using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;

/// <summary>
/// ETABS 20.0.0 and a fiber hinge's default stress-strain curve (0.4.114 rerun on Ehab's PC, 2026-12-13): its import log
/// calls SSC1 "not recognized; default value assumed" and keeps SSC1, and its display table shows it blank.
/// </summary>
static class Etabs20FiberTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 20 rerun: a fiber's default curve SSC1, 'not recognized; default value assumed', is not a refusal", () =>
        {
            const string log = "Table name:  HINGE DEFINITIONS - FIBER PM2M3 Field name:  MATERIAL STRESS-STRAIN CURVE Record:  1 Item SSC1 not recognized; default value assumed\n"
                + "Table name:  HINGE DEFINITIONS - FIBER PM2M3 Field name:  MATERIAL STRESS-STRAIN CURVE Record:  2 Item SSC1 not recognized; default value assumed\n"
                + "Import Control for Errors:  Abort import after 20 errors | Number of errors:  2";
            Check(EditableTables.OnlyFieldsIgnored(log, 2), "the two default curves are taken");
            Check(!EditableTables.OnlyFieldsIgnored(log.Replace("Item SSC1", "Item MYCURVE"), 2), "another curve not recognized is still a refusal");
            Check(!EditableTables.OnlyFieldsIgnored(log, 3), "an error more than the curves is still a refusal");
            Check(OlderProgram.Same("SSC1", "", older: true), "ETABS 20 shows the default curve blank");
            Check(!OlderProgram.Same("SSC1", "", older: false), "ETABS 23.2 and newer must show SSC1");
        });
    }
}
