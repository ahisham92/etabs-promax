using CsiProMax.Assistant.Etabs;

/// <summary>
/// ETABS 20.0.0's Design Optimization - Lateral Displacement Targets names its point by story and label, with no UniqueName
/// in its editing read (0.4.114 rerun on Ehab's PC, 2026-12-13): a row given both is sent without the Modeler's UniqueName.
/// </summary>
static class Etabs20TargetTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 20 rerun: a lateral displacement target goes in by story and label when the table has no UniqueName", () =>
        {
            IReadOnlyDictionary<string, string> row = new Dictionary<string, string> { ["StaticCase"] = "Dead", ["UniqueName"] = "7", ["Story"] = "Story2", ["Label"] = "1", ["MaxDispl"] = "0.05", ["Active"] = "Yes" };
            string[] etabs20 = ["StaticCase", "Story", "Label", "MaxDispl", "Active"];
            var sent = EditableTables.WithoutUniqueName(etabs20, [row]);
            Check(!sent[0].ContainsKey("UniqueName"), "ETABS 20: no UniqueName sent");
            Check(sent[0]["Story"] == "Story2" && sent[0]["Label"] == "1" && sent[0]["MaxDispl"] == "0.05", "the rest of the row kept");
            string[] etabs23 = ["StaticCase", "UniqueName", "Story", "Label", "MaxDispl", "Active"];
            Check(EditableTables.WithoutUniqueName(etabs23, [row])[0].ContainsKey("UniqueName"), "ETABS 23.2 has UniqueName: kept");
            IReadOnlyDictionary<string, string> noLabel = new Dictionary<string, string> { ["StaticCase"] = "Dead", ["UniqueName"] = "7", ["MaxDispl"] = "0.05" };
            Check(EditableTables.WithoutUniqueName(etabs20, [noLabel])[0].ContainsKey("UniqueName"), "a row without story and label keeps its UniqueName");
        });
    }
}
