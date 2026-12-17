using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>
/// A column drawn on a plan point SAFE 20.1's file has already (a slab corner) shares the point and the joint there, as
/// SAFE 23.01's own files hold such columns (every-option rerun on Ehab's RC-PN, Ahmed 2026-12-17: add_template refused "a
/// column on a plan point the file has already"). Needs CPM_SAFE20_OWN = the saves folder (not in the repository).
/// </summary>
static class Safe20ColumnOnPointTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;

        yield return ("SAFE 20.1 .FDB: a column under slab F1's first corner shares its point and joint", () =>
        {
            var lines = E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
            int At(string head) => lines.FindIndex(l => l.TrimStart().StartsWith(head, StringComparison.Ordinal));
            lines.Insert(At("LINE  \"C16\"") + 1, "  LINE  \"C17\"  COLUMN  \"17\"  \"17\"  1");
            lines.Insert(At("LINEASSIGN  \"C1\"") + 1, lines[At("LINEASSIGN  \"C1\"")].Replace("\"C1\"", "\"C17\""));
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-column-on-point.FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", lines)), output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                Check(E2kWriter.Write(EdbSave.Open(output)).Contains("LINE  \"C17\"  COLUMN  \"17\"  \"17\"  1", StringComparison.Ordinal), "the column read back on point 17");
            }
            finally { File.Delete(output); }
        });
    }
}
