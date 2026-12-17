using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>
/// A floor of five corners is written into SAFE 20.1's own file with one entry a corner in each of its per-corner fields,
/// which sit at 112, 115 and 117 in SAFE 20.1's Shell@28 (SAFE 23.01's floors of 5 to 49 corners hold the same records,
/// pc-captures/safe-samples, 2026-12-17; every-option rerun on Ehab's RC-PN: "the model has nothing to copy for a floor's
/// per-corner field 110"). Needs CPM_SAFE20_OWN = the saves folder of branch ehab/safe20-own-saves (not in the repository).
/// </summary>
static class Safe20ManyCornerFloorTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.1 .FDB: a floor's per-corner fields are SAFE 20.1's own, not ETABS's", () =>
        {
            var text = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/ProgramFiles/EdbEdits.cs"));
            Check(text.Contains("Safe20ManyCornerFields = [SCurves, 57, 62, 112, 115, 117]", StringComparison.Ordinal), "SAFE 20.1's per-corner fields");
            Check(text.Contains("shell.Format == Safe20Shell ? Safe20ManyCornerFields : ManyCornerFields", StringComparison.Ordinal), "the fields picked by the shell's format");
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;

        yield return ("SAFE 20.1 .FDB: a five-corner floor is written into RC-PN and read back whole", () =>
        {
            var lines = E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
            int At(string head) => lines.FindIndex(l => l.TrimStart().StartsWith(head, StringComparison.Ordinal));
            lines.InsertRange(At("POINT  \"76\"") + 1, ["  POINT  \"201\"  1200  1200", "  POINT  \"202\"  1260  1200", "  POINT  \"203\"  1290  1240", "  POINT  \"204\"  1230  1280", "  POINT  \"205\"  1200  1240"]);
            lines.Insert(At("AREA  \"F17\"") + 1, "  AREA  \"F18\"  FLOOR  5  \"201\"  \"202\"  \"203\"  \"204\"  \"205\"  0  0  0  0  0");
            lines.Insert(At("AREAASSIGN  \"F1\"") + 1, "  AREAASSIGN  \"F18\"  \"Story1\"  SECTION  \"SLAB\"  OBJMESHTYPE  \"AUTOMESH\"  ADDRESTRAINT  \"No\"  CARDINALPOINT  \"MIDDLE\"  TRANSFORMSTIFFNESSFOROFFSETS  \"No\"");
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-five-corner.FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", lines)), output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                Check(r.Edits.Any(e => e.StartsWith("new area F18 at Story1: floor SLAB", StringComparison.Ordinal)), "no floor step: " + string.Join(" | ", r.Edits));
                Check(E2kWriter.Write(EdbSave.Open(output)).Contains("AREA  \"F18\"  FLOOR  5  ", StringComparison.Ordinal), "the floor read back");
            }
            finally { File.Delete(output); }
        });
    }
}
