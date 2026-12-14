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
        yield return ("ETABS 20: an empty target table whose editing read leaves UniqueName out still gets the program's unique name", () =>
        {
            // ETABS 20.0.0's editing read of the empty table, and the table's own field list (main 8db3a65 field test, 2026-12-14).
            string[] editing = ["StaticCase", "Story", "Label", "MaxDispl", "Active"];
            string[] all = ["StaticCase", "Story", "Label", "UniqueName", "MaxDispl", "Active"];
            var fields = EditableTables.WithTableUniqueName(editing, all);
            Check(fields.Contains("UniqueName") && fields.Count == 6, "UniqueName added: " + string.Join(", ", fields));
            IReadOnlyDictionary<string, string> row = new Dictionary<string, string> { ["StaticCase"] = "Dead", ["Story"] = "Story2", ["Label"] = "1", ["MaxDispl"] = "0.05", ["Active"] = "Yes" };
            var sent = EditableTables.WithProgramUniqueName(fields, [row], (label, story) => label == "1" && story == "Story2" ? "12" : null);
            Check(sent[0].TryGetValue("UniqueName", out var u) && u == "12", "the row goes in under the point's unique name");
            Check(EditableTables.WithTableUniqueName(editing, editing).Count == 5, "a table with no UniqueName at all is left as read");
            Check(EditableTables.WithTableUniqueName(all, all).Count == 6, "a read that has it is left as it is");
        });
    }
}
