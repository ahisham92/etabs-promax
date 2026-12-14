using CsiProMax.Assistant.Etabs;

/// <summary>
/// ETABS 20.0.0 takes a lateral displacement target only under the point's own unique name: with none it skipped the
/// table, with a blank one or the Modeler's number it skipped the row (ETABS 20 probe on Ehab's PC, 2026-12-14).
/// </summary>
static class Etabs20UniqueNameTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 20: a displacement target by story and label goes in under the program's own unique name for the point", () =>
        {
            string[] etabs20 = ["StaticCase", "Story", "Label", "UniqueName", "MaxDispl", "Active"];
            string? Lookup(string label, string story) => label == "1" && story == "Story2" ? "12" : null;
            IReadOnlyDictionary<string, string> modeler = new Dictionary<string, string> { ["StaticCase"] = "Dead", ["Story"] = "Story2", ["Label"] = "1", ["UniqueName"] = "7", ["MaxDispl"] = "0.05" };
            IReadOnlyDictionary<string, string> none = new Dictionary<string, string> { ["StaticCase"] = "Dead", ["Story"] = "Story2", ["Label"] = "1", ["MaxDispl"] = "0.05" };
            var sent = EditableTables.WithProgramUniqueName(etabs20, [modeler, none], Lookup);
            Check(sent[0]["UniqueName"] == "12", "the Modeler's number is replaced by the program's: " + sent[0]["UniqueName"]);
            Check(sent[1]["UniqueName"] == "12", "a row with no unique name gets the program's");
            Check(sent[0]["Story"] == "Story2" && sent[0]["Label"] == "1" && sent[0]["MaxDispl"] == "0.05", "the rest of the row kept");
            IReadOnlyDictionary<string, string> unknown = new Dictionary<string, string> { ["Story"] = "Story9", ["Label"] = "5", ["UniqueName"] = "3" };
            Check(EditableTables.WithProgramUniqueName(etabs20, [unknown], Lookup)[0]["UniqueName"] == "3", "no object found: the row is as given");
            string[] noStory = ["StaticCase", "UniqueName", "MaxDispl", "Active"];
            Check(EditableTables.WithProgramUniqueName(noStory, [modeler], Lookup)[0]["UniqueName"] == "7", "a table without Story and Label is left alone");
        });
    }
}
