using System.Reflection;
using System.Text;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;

/// <summary>
/// The field test's real models: a model saved by a newer version than the program on the PC is named as not in that
/// version, not failed (ETABS 20.0.0 could not open WSP-0070, saved by ETABS 21.2: main 8db3a65 field test, Ehab 2026-12-14).
/// </summary>
static class FieldNewerModelTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("field test: a real model saved by a newer version than the program is not opened, and is named as that version's", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), $"cpm-newer-{Guid.NewGuid():N}.EDB");
            var head = new byte[64];
            void Put(int at, string text) => Encoding.ASCII.GetBytes(text).CopyTo(head, at);
            Put(0, "ETABS"); Put(16, "21.20"); Put(32, "21.2.0");
            File.WriteAllBytes(path, head);
            try
            {
                Check(RealModelField.SavedBy(path) == "21.2.0", "the header's version: " + RealModelField.SavedBy(path));
                Check(RealModelField.NewerThanProgram("21.2.0", "20.0.0") == "21.2.0", "21.2 is newer than 20.0");
                Check(RealModelField.NewerThanProgram("23.2.0", "23.2.1") is null && RealModelField.NewerThanProgram("20.0.0", "23.2.0") is null, "the same or an older version opens");
                Check(RealModelField.NewerThanProgram(null, "20.0.0") is null && RealModelField.NewerThanProgram("21.2.0", "") is null, "an unknown version is not newer");
                Check(RealModelField.SavedBy(path + ".none") is null, "a file not there gives none");
            }
            finally { File.Delete(path); }
        });

        // Ehab's SAP2000 24 field test (issue #802, 2026-12-15): FLAT SLAB.SDB, Elevated Tank.SDB and Flat Slab Mahmoud
        // Elazab.sdb "answered 1". SAP2000 writes its saving version second in the header, and the real models run after
        // the scratch window closed, whose link no longer gives a version: the check had nothing to compare.
        yield return ("field test: a SAP2000 .SDB's saving version is the header's second text, and the version here comes from the install when the window is gone", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), $"cpm-newer-{Guid.NewGuid():N}.SDB");
            var head = new byte[64];
            void Put(int at, string text) => Encoding.ASCII.GetBytes(text).CopyTo(head, at);
            Put(0, "SAP2000"); Put(16, "26.3.0"); Put(32, "26.22");
            File.WriteAllBytes(path, head);
            try
            {
                Check(RealModelField.SavedBy(path) == "26.3.0", "SAP2000's saving version, not its file format: " + RealModelField.SavedBy(path));
                var gone = DispatchProxy.Create<ICsiLink, GoneLink>();
                var sap24 = new CsiInstall("SAP2000 24", "C:/CSI/SAP2000 24", "SAP2000.exe", "SAP2000v1.dll", new Version(24, 0, 0));
                var here = RealModelField.ProgramVersionHere(CsiProgram.Sap2000, gone, () => [sap24]);
                Check(here == "24.0.0", "the one install's version when the window is gone: " + here);
                Check(RealModelField.NewerThanProgram(RealModelField.SavedBy(path), here) == "26.3.0", "a 26.3 .SDB is newer than SAP2000 24");
                Check(RealModelField.NeedsTranslator(CsiProgram.Sap2000, "14.2.4", here) && !RealModelField.NeedsTranslator(CsiProgram.Sap2000, "17.0.0", here)
                    && !RealModelField.NeedsTranslator(CsiProgram.Sap2000, "14.2.4", "22.0.0") && !RealModelField.NeedsTranslator(CsiProgram.Etabs, "14.2.4", "23.2.0") && !RealModelField.NeedsTranslator(CsiProgram.Sap2000, null, here),
                    "SAP2000 23 and newer need CSI's translator for v16 and older");
                Check(RealModelField.ProgramVersionHere(CsiProgram.Sap2000, gone, () => [sap24, sap24 with { Number = new Version(26, 3, 0) }]) == "", "two installs and no window: no guess");
                Check(RealModelField.ProgramVersionHere(CsiProgram.Sap2000, new MemoryEtabs(), () => [sap24]) == "23.2.0", "the link's own version comes first");
                var said = RealModelField.VersionsSaid(CsiProgram.Sap2000, path, here);
                Check(said.Contains("SAP2000 26.3.0 saved it", StringComparison.Ordinal) && said.Contains("SAP2000 here is 24.0.0", StringComparison.Ordinal), said);
                var refused = ScratchProgram.OpenRefused(CsiProgram.Sap2000, path, 1);
                Check(!refused.Contains("Modeler", StringComparison.Ordinal) && refused.Contains(Path.GetFileName(path), StringComparison.Ordinal) && refused.Contains("SAP2000 26.3.0", StringComparison.Ordinal), "an engineer's own .SDB is named, with its version: " + refused);
                var text = ScratchProgram.OpenRefused(CsiProgram.Sap2000, Path.ChangeExtension(path, ".s2k"), 1);
                Check(text.Contains("the file the Modeler wrote", StringComparison.Ordinal) && text.Contains("could not open", StringComparison.Ordinal), text);
            }
            finally { File.Delete(path); }
        });

        // The same report: four Verification models each failed "no result table to compare". The pack keys its tables
        // by name and the program's own run by key; and a run that gave no result table has nothing to compare.
        yield return ("field test: the Engine's result tables are matched to the program's by key or name, and no result of the program's own is not a difference", () =>
        {
            var t = new TableData(["Joint", "U1"], [["1", "0.5"]]);
            var b = new Dictionary<string, TableData>(StringComparer.OrdinalIgnoreCase) { ["Joint Displacements"] = t, ["Base  Reactions"] = t };
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["JOINTDISPL"] = "Joint Displacements" };
            var m = RealModelField.MatchResults(["JOINTDISPL", "Base Reactions", "Modal Periods"], names, b);
            Check(m.ContainsKey("JOINTDISPL") && m.ContainsKey("Base Reactions") && !m.ContainsKey("Modal Periods"), "matched: " + string.Join(", ", m.Keys));
            var listed = new List<TableName> { new("Joint Displacements", "Joint Displacements", true, 0), new("Frame Section Properties", "Frame Section Properties", false, 1) };
            var why = RealModelField.NoResultsWhy(CsiProgram.Sap2000, listed, ["Joint Displacements"]);
            Check(why.Contains("marks all 1 result tables it lists empty", StringComparison.Ordinal), why);
            Check(SkipAudit.Allowed(SkipAudit.Of(why)), "a reason the report allows: " + why);
        });

        // The same report: in each of the four, the first Engine run read Base Reactions and the frame forces, and the run
        // with the carried rows brought back only preferences (SAP2000 24 held no result table after it). The first run's
        // results are compared, and the carried run's loss is its own failure, not "no result table to compare".
        yield return ("field test: when the run with the carried rows brings back no result table, the first run's are compared and the loss is named", () =>
        {
            static System.Text.Json.Nodes.JsonObject Pack(params string[] tables) => new()
            {
                ["tables"] = new System.Text.Json.Nodes.JsonObject(tables.Select(t => new KeyValuePair<string, System.Text.Json.Nodes.JsonNode?>(t,
                    new System.Text.Json.Nodes.JsonObject { ["fields"] = new System.Text.Json.Nodes.JsonArray("Joint", "U1"), ["rows"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonArray("1", "0.5")) }))),
            };
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] keys = ["Base Reactions", "Joint Displacements"];
            var first = Pack("Base Reactions", "Joint Displacements", "Preferences - Steel Design - AISC 360-10");
            var (t, lost) = RealModelField.ResultsToCompare(keys, names, first, Pack("Function - Plot Functions", "Preferences - Steel Design - AISC 360-10"));
            Check(t.ContainsKey("Base Reactions") && lost is not null && lost.Contains("brought 2", StringComparison.Ordinal) && lost.Contains("Function - Plot Functions", StringComparison.Ordinal), "first run's, loss named: " + lost);
            var (t2, lost2) = RealModelField.ResultsToCompare(keys, names, first, Pack("Base Reactions"));
            Check(lost2 is null && t2.ContainsKey("Base Reactions") && !t2.ContainsKey("Joint Displacements"), "the carried run's own when it has any");
            var (t3, lost3) = RealModelField.ResultsToCompare(keys, names, first, null);
            Check(lost3 is null && t3.Count == 3, "no carried run: the first");
            var (_, lost4) = RealModelField.ResultsToCompare(keys, names, Pack("Preferences - Dimensional"), Pack("Preferences - Dimensional"));
            Check(lost4 is null, "neither run had one: no loss to name");
        });
    }

    /// <summary>A program window that is gone: every call throws, as a closed window's link does.</summary>
    public class GoneLink : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new EtabsException("the window is gone");
    }
}
