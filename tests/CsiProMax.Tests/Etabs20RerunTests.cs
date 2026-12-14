using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// The ETABS 20.0.0 failures of the 0.4.114 rerun on Ehab's PC (2026-12-13, docs/test-reports/0.4.114/RERUN-2026-12-13.md),
/// one test for each fix, from what ETABS 20's own tables and import logs showed there.
/// </summary>
static class Etabs20RerunTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}");
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 20 rerun: a function's points are counted from the program's own table, which holds the points given", () =>
        {
            // ETABS 20's own table after define_function made CPM-FN-RS of three points (edit 74 of the rerun), with
            // another function around it; its API gave four, the first (0, 0).
            var data = new TableData(["Name", "Period", "Value", "DampRatio", "GUID"],
            [
                ["CPM-ERS-UBC97", "1.2", "0.3333", "", ""],
                ["CPM-FN-RS", "0", "0.2", "0.05", "4e48aeac"],
                ["CPM-FN-RS", "0.5", "0.5", "", ""],
                ["CPM-FN-RS", "2", "0.15", "", ""],
                ["CPM-RS", "0", "0.293333", "0.05", "bb1f9670"],
            ]);
            var p = FunctionTools.TablePoints(data, "CPM-FN-RS");
            Equal(3, p.Count, "the three points given");
            Equal((0d, 0.2d), p[0], "the first point as the table holds it");
            Equal((2d, 0.15d), p[^1], "the last point");
            var th = new TableData(["Name", "Time", "Value", "GUID"], [["CPM-FN-TH", "0", "0", "g"], ["CPM-FN-TH", "0.0625", "0.707107", ""]]);
            Equal(2, FunctionTools.TablePoints(th, "CPM-FN-TH").Count, "a time history by Time");
            Equal(0, FunctionTools.TablePoints(th, "OTHER").Count, "no rows: no points");
        });
    }
}
