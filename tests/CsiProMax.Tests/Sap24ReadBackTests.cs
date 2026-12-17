using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;

/// <summary>
/// Ehab's SAP2000 24 field test (issue #802, 2026-12-15): 22 form round trips failed on "SAP2000 has =SAP2000, =24.0.0,
/// =Ultimate, ..." or "has no field Temp (, , , ...)": SAP2000 24 answered 0 for those tables and gave 13 blank field
/// keys with one row of Program Control's values, and the read took that row as the table's. A table read now gives
/// such an answer as an empty table with the program's own field keys, and says whether every load pattern took the
/// display selection (the field test's pattern CPM-ASGL was missing from tables that kept their other rows).
/// </summary>
static class Sap24ReadBackTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAP2000 24 read-back: a table answered with blank field keys and another table's row reads as empty, with its own fields", () =>
        {
            using var link = new ComEtabs(CsiProgram.Sap2000, () => new CpmFakes.Sap24Model());
            var data = link.ReadTable("Frame Loads - Gravity", null, null);
            Check(data.Rows.Count == 0, "Program Control's row was taken as the table's: " + string.Join(" | ", data.Rows.Select(r => string.Join(",", r))));
            Check(data.Fields.SequenceEqual(["Frame", "LoadPat", "CoordSys", "MultiplierX", "MultiplierY", "MultiplierZ"]), "the program's own fields: " + string.Join(",", data.Fields));
            Check(ComEtabs.LastRead.Contains("'Frame Loads - Gravity'") && ComEtabs.LastRead.Contains("13 field keys came back blank"), "the read says what came back: " + ComEtabs.LastRead);
            var other = link.ReadTable("Area Loads - Uniform", null, null);
            Check(other.Rows.Count == 1 && other.Fields[0] == "Area", "a table with its keys reads as before");
        });

        yield return ("SAP2000 24 read-back: a load pattern the program would not select for display is named in the read", () =>
        {
            var model = new CpmFakes.Sap24Model();
            model.DatabaseTables.KeepOnlyFirst = true;
            using var link = new ComEtabs(CsiProgram.Sap2000, () => model);
            link.ReadTable("Area Loads - Uniform", null, null);
            Check(ComEtabs.LastRead.Contains("1 of 2 patterns selected for display, not CPM-ASGL"), "the pattern left out is named: " + ComEtabs.LastRead);
            model.DatabaseTables.KeepOnlyFirst = false;
            Check(EditableTables.ShowEveryPattern(model) == "", "every pattern shown: nothing to say");
        });

        yield return ("SAP2000 24 read-back: the load form check says what the read gave when no row is in the pattern", () =>
        {
            var src = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Sap2000/SapFormRoundTrip.cs"));
            Check(src.Contains("(the read: {last})"), "CheckLoads names the read");
        });
    }
}

namespace CpmFakes
{
    /// <summary>SAP2000 24 as the field test saw it: a table with nothing to show answers 0 with Program Control's row
    /// under blank keys; the pattern display selection keeps only some of the patterns it is given.</summary>
    public sealed class Sap24Tables
    {
        public string[] Shown = [];
        public bool KeepOnlyFirst;
        public int GetAllTables(ref int n, ref string[] keys, ref string[] names, ref int[] import, ref bool[] empty)
        { keys = ["Program Control", "Frame Loads - Gravity", "Area Loads - Uniform"]; names = keys; n = 3; import = [2, 2, 2]; empty = [false, true, false]; return 0; }
        public int SetLoadCasesSelectedForDisplay(ref string[] list) => 0;
        public int SetLoadCombinationsSelectedForDisplay(ref string[] list) => 0;
        public int SetLoadPatternsSelectedForDisplay(ref string[] list) { Shown = KeepOnlyFirst ? list.Take(1).ToArray() : list; return 0; }
        public int GetLoadPatternsSelectedForDisplay(ref int n, ref string[] list) { list = Shown; n = Shown.Length; return 0; }
        public int GetAllFieldsInTable(string key, ref int version, ref int n, ref string[] keys, ref string[] names, ref string[] about, ref string[] units, ref bool[] importable)
        {
            keys = key == "Frame Loads - Gravity" ? ["Frame", "LoadPat", "CoordSys", "MultiplierX", "MultiplierY", "MultiplierZ"] : ["Area", "LoadPat", "CoordSys", "Dir", "UnifLoad"];
            names = keys; about = keys; units = keys.Select(_ => "").ToArray(); importable = keys.Select(_ => true).ToArray(); n = keys.Length; return 0;
        }
        public int GetTableForDisplayArray(string key, ref string[] ask, string group, ref int version, ref string[] fields, ref int records, ref string[] data)
        {
            if (key == "Frame Loads - Gravity")
            {
                // As Ehab's run showed it: 13 blank keys, Program Control's one row.
                fields = Enumerable.Repeat("", 13).ToArray(); records = 1;
                data = ["SAP2000", "24.0.0", "Ultimate", "<licence>", "Yes", "Yes", "No", "KN, m, C", "AISC 360-16", "ACI 318-19", "AA 2015", "AISI-16", "Yes"];
                return 0;
            }
            fields = ["Area", "LoadPat", "CoordSys", "Dir", "UnifLoad"]; records = 1; data = ["F1", "Dead", "GLOBAL", "Gravity", "2"]; return 0;
        }
    }
    public sealed class Sap24Patterns
    {
        public int GetNameList(ref int n, ref string[] names) { names = ["Dead", "CPM-ASGL"]; n = 2; return 0; }
    }
    public sealed class Sap24Model
    {
        public Sap24Tables DatabaseTables { get; } = new();
        public Sap24Patterns LoadPatterns { get; } = new();
    }
}
