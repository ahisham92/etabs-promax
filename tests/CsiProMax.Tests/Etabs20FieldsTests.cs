using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;

/// <summary>
/// ETABS 20.0.0 has no FLDamper in Link Property Definitions - Damper - Exponential and no AMod in Frame Section Property
/// Definitions - Nonprismatic, and refused those rows whole (0.4.114 rerun on Ehab's PC, 2026-12-13): on a version older
/// than the forms' ETABS 23.2, a field the program does not know is left out and named.
/// </summary>
static class Etabs20FieldsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 20 rerun: an older ETABS takes a row without the fields it does not have, and they are named", () =>
        {
            // The test link says ETABS 22.0.0: older than 23.2.
            var (link, api, _) = CsiToolsTests.Model(CsiProgram.Etabs);
            const string key = "Link Property Definitions - Damper - Exponential";
            api.Tables[key] = (["Name", "Direction", "Fixed", "TransK", "TransC", "TransCExp", "Mass", "Weight", "PDM2I"], []);
            var answer = EditableTables.Put(link, key, "Name|Direction", [new Dictionary<string, string>
            {
                ["Name"] = "CPM-LDMP", ["Direction"] = "U1", ["Fixed"] = "No", ["TransK"] = "500", ["TransC"] = "10", ["TransCExp"] = "0.5",
                ["Mass"] = "0.01", ["Weight"] = "0.2", ["PDM2I"] = "0.25", ["FLDamper"] = "Yes", ["FLDLength"] = "4",
            }], "put the damper in");
            var (fields, rows) = api.Tables[key];
            Check(!fields.Contains("FLDamper") && !fields.Contains("FLDLength"), "the fields ETABS 20 has not are not sent: " + string.Join(",", fields));
            Check(rows.Single()[Array.IndexOf(fields, "Mass")] == "0.01" && rows.Single()[Array.IndexOf(fields, "PDM2I")] == "0.25", "the rest of the row went in");
            Check(answer.StartsWith(EditableTables.LeftOutWords, StringComparison.Ordinal) && answer.Contains("FLDamper") && answer.Contains("FLDLength"), "the fields left out are named: " + answer);
        });
    }
}
