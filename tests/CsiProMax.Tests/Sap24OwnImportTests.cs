using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// The four CSI examples of Ehab's SAP2000 24 field test (issue #802, 2026-12-15) kept the same table differences after the
/// carry step put each row back through SAP2000's own tables: what SAP2000 changes itself on any import is named as its
/// own change by version, never passed as the same, and every other difference still fails. The differences are the
/// report's own "model table differences after the carry step.txt".
/// </summary>
static class Sap24OwnImportTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly string[] Aisc = [
            "Auto Combination Option Data 01 - General: row Steel|Yes is gone",
            "Auto Combination Option Data 01 - General: row Steel|No was added",
            "Frame Section Properties 01 - General: row W14X176|A992Fy50|I/Wide Flange|No|No|Yellow|Yes|W14X176|C:\\Temp\\SAP2000_V16.0.0_3N\\sections8.pro|Imported 6/4/2008 1:31:... is gone",
            "Frame Section Properties 01 - General: row W14X176|A992Fy50|I/Wide Flange|No|No|Yellow|Yes|W14X176|C:\\Program Files\\Computers and Structures\\SAP2000 24\\sections8.p... was added",
            "Frame Section Properties 13 - Time Dependent: W14X176|Auto| AutoValSize is '0.25', not '0'",
            "Material Properties 01 - General: row 4000Psi|Concrete||Isotropic|No|Cyan|Normalweight f'c = 4 ksi added 6/4/2008 1:30:41 PM is gone",
            "Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Cyan|ASTM A416 Grade 270 12/7/2017 12:13:04 PM is gone",
            "Material Properties 01 - General: row A992Fy50|Steel||Isotropic|No|Green|ASTM A992 Fy=50 ksi added 6/4/2008 1:30:41 PM is gone",
            "Material Properties 01 - General: row 4000Psi|Concrete|f'c 4000 psi|Isotropic|No|Cyan|Normalweight f'c = 4 ksi added 6/4/2008 1:30:41 PM was added",
            "Material Properties 01 - General: row A992Fy50|Steel|Grade 50|Isotropic|No|Green|ASTM A992 Fy=50 ksi added 6/4/2008 1:30:41 PM was added",
        ];
    static readonly string[] Ts500 = [
            "Auto Combination Option Data 01 - General: row Concrete|Yes is gone",
            "Auto Combination Option Data 01 - General: row Concrete|No was added",
            "Auto Wave 3 - Wave Characteristics - General: the table is gone (1 rows)",
            "Frame Section Properties 13 - Time Dependent: 230x550 Con Bm|User AutoValSize is '0.16218', not '0'",
            "Material Properties 01 - General: row 4000Psi|Concrete||Isotropic|No|Gray8Dark|Customary f'c 4000 psi 5/10/2013 11:33:48 AM is gone",
            "Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Cyan|ASTM A416 Grade 270 12/7/2017 12:04:04 PM is gone",
            "Material Properties 01 - General: row A615Gr60-460|Rebar||Uniaxial|No|White|ASTM A615 Grade 60 5/10/2013 11:37:11 AM is gone",
            "Material Properties 01 - General: row A992Fy50|Steel||Isotropic|No|White|ASTM A992 Grade 50 5/10/2013 11:33:48 AM is gone",
            "Material Properties 01 - General: row C30/37|Concrete||Isotropic|No|Blue|Europe EN 1992-1-1 per EN 206-1 C30/37 added 5/10/2013 11:36:38 AM is gone",
            "Material Properties 01 - General: row 4000Psi|Concrete|f'c 4000 psi|Isotropic|No|Gray8Dark|Customary f'c 4000 psi 5/10/2013 11:33:48 AM was added",
            "Material Properties 01 - General: row A615Gr60-460|Rebar|Grade 60|Uniaxial|No|White|ASTM A615 Grade 60 5/10/2013 11:37:11 AM was added",
            "Material Properties 01 - General: row A992Fy50|Steel|Grade 50|Isotropic|No|White|ASTM A992 Grade 50 5/10/2013 11:33:48 AM was added",
            "Material Properties 01 - General: row C30/37|Concrete|f'c 4000 psi|Isotropic|No|Blue|Europe EN 1992-1-1 per EN 206-1 C30/37 added 5/10/2013 11:36:38 AM was added",
        ];
    static readonly string[] Ex1029a = [
            "Area Section Property - Time Dependent: the table is gone (1 rows)",
            "Auto Wave 3 - Wave Characteristics - General: the table is gone (1 rows)",
            "Frame Section Properties 01 - General: row W4X13|STEEL|I/Wide Flange|No|No|Red|Yes|W4X13|C:\\Program Files\\SAP2000 8 Nonlinear\\Sections8.pro| is gone",
            "Frame Section Properties 01 - General: row W4X13|STEEL|I/Wide Flange|No|No|Red|Yes|W4X13|C:\\Program Files\\Computers and Structures\\SAP2000 24\\Sections8.pro|Added 1... was added",
            "Frame Section Properties 13 - Time Dependent: W4X13|Auto| AutoValSize is '0.25', not '0'",
            "Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Blue|ASTM A416 Grade 270 added 6/26/2008 6:52:33 PM is gone",
            "Material Properties 01 - General: row ALUM|Aluminum||Isotropic|No|Green|Aluminum Alloy 6061 T6 added 9/19/2006 4:35:39 PM is gone",
            "Material Properties 01 - General: row CONC|Concrete||Isotropic|No|Blue|Normalweight f'c = 4 ksi added 9/19/2006 4:35:39 PM is gone",
            "Material Properties 01 - General: row STEEL|Steel||Isotropic|No|Gray8Dark|ASTM A36 added 9/19/2006 4:35:39 PM is gone",
            "Material Properties 01 - General: row ALUM|Aluminum|Alloy 6061 T6|Isotropic|No|Green|Aluminum Alloy 6061 T6 added 9/19/2006 4:35:39 PM was added",
            "Material Properties 01 - General: row CONC|Concrete|f'c 4000 psi|Isotropic|No|Blue|Normalweight f'c = 4 ksi added 9/19/2006 4:35:39 PM was added",
            "Material Properties 01 - General: row STEEL|Steel|Grade 50|Isotropic|No|Gray8Dark|ASTM A36 added 9/19/2006 4:35:39 PM was added",
            "Preferences - Concrete Design - ACI 318-08/IBC2009: row Envelopes|Yes||| is gone",
            "Preferences - Concrete Design - ACI 318-08/IBC2009: row Envelopes|Yes|||D was added",
        ];
    static readonly string[] Aa2015 = [
            "Auto Combination Option Data 01 - General: the table is gone (1 rows)",
        ];

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAP2000 24 real models: AISC LRFD-93 SFD Ex002's ten differences are all SAP2000's own import changes, each named", () =>
        {
            var (own, rest) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, Aisc);
            Check(rest.Count == 0, "left: " + string.Join(" | ", rest));
            Check(own.Count == 6, own.Count + ": " + string.Join(" | ", own));
            Check(own.Any(o => o.Contains("4000Psi has no Grade") && o.Contains("'f'c 4000 psi'")), "the concrete's Grade filled");
            Check(own.Any(o => o.Contains("tendon material A416Gr270 has no Grade, and SAP2000 drops it")), "the tendon dropped");
            Check(own.Any(o => o.Contains("W14X176's library file")), "the section's library file");
            Check(own.Any(o => o.Contains("AutoValSize 0 is worked out by SAP2000 (0.25)")), "AutoValSize");
            Check(own.Any(o => o.Contains("design type Steel's AutoGen is reset to No")), "AutoGen");
        });
        yield return ("SAP2000 24 real models: what no capture explains still fails (a table gone whole); a preference with no value gets SAP2000's default", () =>
        {
            var (_, ts) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, Ts500);
            Check(ts.Count == 1 && ts[0].StartsWith("Auto Wave 3"), "TS 500: " + string.Join(" | ", ts));
            var (made, none) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, Ts500, waves: false);
            Check(none.Count == 0 && made.Any(x => x.Contains("no load pattern of the model is a wave load")), "TS 500 has no wave load: " + string.Join(" | ", none));
            var (_, ex) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, Ex1029a);
            Check(ex.Count == 2 && ex.All(x => x.EndsWith("the table is gone (1 rows)")), "Example 1-029a: " + string.Join(" | ", ex));
            var (_, other) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, ["Preferences - X: row Envelopes|Yes|C is gone", "Preferences - X: row Envelopes|Yes|D was added"]);
            Check(other.Count == 2, "a preference that had a value and has another is a loss");
            var (_, aa) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, Aa2015);
            Check(aa.Count == 1 && aa[0].Contains("the table is gone"), "AA 2015: " + string.Join(" | ", aa));
        });
        yield return ("SAP2000 24 lists every table but the design ones empty after a table import: the results are still asked for (issue #802, 2026-12-21)", () =>
        {
            var list = CsiProMax.Assistant.Etabs.ComEtabs.ListTables(new AllEmptyLists(true), "SAP2000");
            bool Empty(string name) => list.Single(t => t.Name == name).Empty;
            Check(!Empty("Base Reactions") && !Empty("Load Case Definitions"), "a result table is asked for");
            Check(Empty("Steel Design 1 - Summary Data - AISC 360-10") && !Empty("Preferences - Steel Design - AISC 360-10"), "a design table keeps the program's word");
            var right = CsiProMax.Assistant.Etabs.ComEtabs.ListTables(new AllEmptyLists(false), "SAP2000");
            Check(right.Single(t => t.Name == "Base Reactions").Empty, "a model not analysed yet: the program's word stands");
        });
        yield return ("SAP2000 26.3 calls every design result table empty: those of a design that ran, in the code the model uses, are read (PC capture, 2026-12-24)", () =>
        {
            static TableName T(string name, bool empty) => new(name, name, empty, -1);
            IReadOnlyList<TableName> list = [T("Preferences - Steel Design - AISC 360-16", false), T("Preferences - Steel Design - AISC 360-10", true), T("Preferences - Concrete Design - ACI 318-19", false),
                T("Preferences - Cold Formed Design - AISI-16", false), T("Preferences - Concrete Shell Design - Eurocode 2-2004", false), T("Steel Design 1 - Summary Data - AISC 360-16", true),
                T("Steel Design 10 - Deflection Checks - AISC 360-16", true), T("Steel Design 1 - Summary Data - AISC 360-10", true), T("Steel Details 1 - Summary Data - AISC 360-16", true),
                T("Concrete Design 1 - Column Summary Data - ACI 318-19", true), T("Cold Formed Design 3a - Major Flexure Details - AISI-16", true), T("Concrete Shell Design 1 - Summary Data - Eurocode 2-2004", true),
                T("Overwrites - Steel Design - AISC 360-16", true)];
            var read = CsiProMax.Assistant.Etabs.ComEtabs.WithDesigns(list, (IReadOnlyCollection<string>)CsiProMax.Assistant.Etabs.ComEtabs.DesignsDone(new CpmFakes.SapTwoDesigns()));
            var now = read.Where((t, i) => list[i].Empty && !t.Empty).Select(t => t.Name).ToList();
            Check(now.SequenceEqual(["Steel Design 1 - Summary Data - AISC 360-16", "Steel Design 10 - Deflection Checks - AISC 360-16", "Cold Formed Design 3a - Major Flexure Details - AISI-16",
                "Concrete Shell Design 1 - Summary Data - Eurocode 2-2004"]), "taken: " + string.Join("; ", now));
            Check(Pack.DesignListedEmpty(read).All(t => !t.Name.Contains(" Details 1", StringComparison.Ordinal)), "the second set, blank in SAP2000, is not asked for");
            Check(!DesignResults.IsDesignTable("Hinges Def 19e - Steel Parametric PM2M3 - Deformation Capacity"), "a hinge definition is no design result");
            var said = RunLog.DesignTrouble(new System.Text.Json.Nodes.JsonObject { ["Concrete Shell Design 1 - Summary Data - Eurocode 2-2004"] = System.Text.Json.Nodes.JsonNode.Parse(
                """{"fields":["Area","Joint","ErrMsg"],"rows":[["1","6","Reinforcement is not found."],["1","9","Reinforcement is not found."],["2","9","Reinforcement is not found."]]}""") })[0]!;
            Check(said["errors"]!.GetValue<int>() == 2 && said["examples"]!.AsArray().Count == 2, "every area counted once, as the program counts members (F12, 2027-01-02)");
            Check(ReferenceEquals(CsiProMax.Assistant.Etabs.ComEtabs.WithDesigns(list, []), list), "no design ran: the program's word stands");
        });
        yield return ("SAP2000's concrete shell design is read for the design's combinations, not for each load case (model O4, 2026-12-30)", () =>
        {
            const string shell = "Concrete Shell Design 1 - Summary Data - Eurocode 2-2004", steel = "Steel Design 1 - Summary Data - AISC 360-16";
            var m = new MemoryEtabs { ModelFile = @"C:\Jobs\T\T.sdb" };
            m.AddFrame(0, 0, 0, 0, 0, 3, "C1");
            m.Locked = true;
            string Read(CsiProgram program, string[] requests, string[] cases, string[] combos)
            {
                var link = new ShellTables(m, program, requests, [shell, steel]);
                var content = Pack.Build(link, [], cases, combos, null, null).Content;
                var lost = Pack.Missing(link, content, cases, combos).Where(l => l.Contains(shell, StringComparison.Ordinal)).ToList();
                Check(lost.Count == 0, "counted as lost: " + string.Join("; ", lost));
                var got = string.Join(" ", content["tables"]![shell]!["rows"]!.AsArray().Select(r => r![0]!.ToString()));
                Check(content["tables"]![steel]!["rows"]!.AsArray().Count == cases.Length + combos.Length, "another design is read as before");
                Check((got != string.Join(" ", cases.Concat(combos))) == content["manifest"]!["notes"]!.ToJsonString().Contains("not for the load cases one by one", StringComparison.Ordinal), "it is said when load cases are left out");
                return got;
            }
            Check(Read(CsiProgram.Sap2000, [], ["DEAD", "LIVE"], ["ULT", "SERV"]) == "ULT SERV", "the combinations");
            Check(Read(CsiProgram.Sap2000, ["ULT"], ["DEAD", "LIVE"], ["ULT", "SERV"]) == "ULT", "the combinations of the design requests");
            Check(Read(CsiProgram.Sap2000, ["GONE"], ["DEAD"], ["ULT"]) == "ULT", "a request for a combination the run has not");
            Check(Read(CsiProgram.Sap2000, [], ["DEAD", "LIVE"], []) == "DEAD LIVE", "no combination: every load case");
            Check(Read(CsiProgram.Etabs, [], ["DEAD"], ["ULT"]) == "DEAD ULT", "ETABS is read as before");
        });
        // SAP2000's own design tables as its capture wrote them (a .tsv each, with its table list), not in the repo: every table and cell in the pack.
        if (Environment.GetEnvironmentVariable("CPM_SAP_DESIGN_TABLES") is { Length: > 0 } captured)
            yield return ("SAP2000's own design tables, every row and cell, are in the pack of a Run", () =>
            {
                var m = new MemoryEtabs { ModelFile = @"C:\Jobs\T\T.sdb" };
                m.AddFrame(0, 0, 0, 0, 0, 3, "C1");
                m.Locked = true;
                var listed = File.ReadAllLines(Path.Combine(captured, "all-tables-designed.txt")).Select(l => l.Split('|')).Where(l => l.Length > 2)
                    .Select(l => new TableName(l[1], l[2], l[0] == "empty", -1)).ToList();
                var taken = CsiProMax.Assistant.Etabs.ComEtabs.WithDesigns(listed, ["Steel Design", "Concrete Design", "Aluminum Design", "Cold Formed Design", "Concrete Shell Design"]);
                var rows = 0; var cells = 0; var had = 0;
                foreach (var t in taken.Where(t => DesignResults.IsDesignTable(t.Name)))
                {
                    var file = Path.Combine(captured, t.Name.Replace('/', '_') + ".tsv");
                    if (!File.Exists(file)) { Check(t.Empty, "captured: " + t.Name); continue; }
                    var lines = File.ReadAllLines(file);
                    var fields = lines[1].Split('\t');
                    if (fields.All(string.IsNullOrWhiteSpace)) continue; // blank field keys: SAP2000 has nothing in it (ComEtabs reads it so)
                    Check(!t.Empty, "a table with rows is taken: " + t.Name);
                    m.ResultTables[t.Name] = new(fields, lines[2..].Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList());
                    had++;
                }
                var tables = Pack.Build(m, [], [], [], null, null).Content["tables"]!.AsObject();
                foreach (var (name, data) in m.ResultTables)
                {
                    var held = tables[name] ?? throw new Exception("not in the pack: " + name);
                    var got = held["rows"]!.AsArray();
                    Check(data.Rows.Count == got.Count, $"{name}: {got.Count} of {data.Rows.Count} rows");
                    for (var r = 0; r < got.Count; r++, rows++)
                        for (var c = 0; c < data.Fields.Count; c++, cells++) Check(data.Rows[r][c] == (got[r]![c]?.ToString() ?? ""), $"{name}, row {r}, {data.Fields[c]}: {got[r]![c]} for {data.Rows[r][c]}");
                }
                Console.WriteLine($"        {had} tables, {rows:N0} rows, {cells:N0} cells the same");
                Check(had > 0, "tables were read");
            });
        yield return ("a section's library path alone is not put back into SAP2000: that table loses every result in SAP2000 24 (issue #802, 2026-12-23)", () =>
        {
            const string sections = "Frame Section Properties 01 - General";
            static Dictionary<string, CsiProMax.Model.TableCarry.Table> Of(string file, string depth) => new() { [sections] = new(["SectionName", "FileName", "t3"], [["W14", file, depth]]) };
            var before = Of(@"C:\Temp\sections8.pro", "14");
            Check(CsiProMax.Model.TableCarry.Measure("sap2000", before, Of(@"C:\Program Files\SAP2000 24\sections8.pro", "14")).Count == 0, "the path alone");
            var changed = CsiProMax.Model.TableCarry.Measure("sap2000", before, Of(@"C:\Program Files\SAP2000 24\sections8.pro", "12"));
            Check(changed.Rows[sections].Single() is { } row && row["t3"] == "14" && !row.ContainsKey("FileName"), "a changed depth still goes back, without the path");
        });
        yield return ("AA 2015 AFD Ex008 in SAP2000 24: a load case's run state is not put back, and the automatic combinations go in with no table import (issue #802, 2026-12-23)", () =>
        {
            const string cases = "Load Case Definitions", combos = "Auto Combination Option Data 01 - General";
            static CsiProMax.Model.TableCarry.Table Cases(string status) => new(["Case", "Type", "CaseStatus"], [["DEAD", "LinStatic", status], ["MODAL", "LinModal", status]]);
            var before = new Dictionary<string, CsiProMax.Model.TableCarry.Table> { [cases] = Cases("Not Run"), [combos] = new(["DesignType", "AutoGen"], [["Aluminum", "No"]]) };
            var carried = CsiProMax.Model.TableCarry.Measure("sap2000", before, new Dictionary<string, CsiProMax.Model.TableCarry.Table> { [cases] = Cases("Finished") });
            Check(carried.Count == 1 && carried.Rows.ContainsKey(combos), "carried: " + string.Join(", ", carried.Rows.Select(r => $"{r.Key} {r.Value.Count}")));
            // The model has no DatabaseTables: any table import would be refused.
            var model = new CpmFakes.SapAluminumOnly();
            using var link = new ComEtabs(CsiProgram.Sap2000, () => model);
            var (done, refused) = ProgramCarry.Apply(link, new CsiProMax.Model.StructuralModel { Carried = carried });
            Check(refused.Count == 0 && done.Count == 1 && model.DesignAluminum.Set is false, "done: " + string.Join(" | ", done) + "; refused: " + string.Join(" | ", refused));
            carried.Rows[combos][0]["DesignType"] = "Timber";
            Check(ProgramCarry.Apply(link, new CsiProMax.Model.StructuralModel { Carried = carried }) is ({ Count: 0 }, { Count: 1 }), "a design type with no call is said");
        });
        yield return ("SAP2000 24's shorter words are the form's own choices (issue #802, 2026-12-21)", () =>
        {
            foreach (var (form, held) in new[] { ("Z Projected", "Z Proj"), ("+Y", "Y"), ("+X", "X") })
                Check(OlderProgram.Same(form, held, older: true) && !OlderProgram.Same(form, held, older: false), form);
            Check(!OlderProgram.Same("+Y", "X", older: true), "another axis is another choice");
        });
        yield return ("the field test leaves out a model SAP2000 24 needs CSI's translator for, and rows it changes itself (issue #802, 2026-12-22)", () =>
        {
            foreach (var (why, kind) in new[]
            {
                ("SAP2000 24.0.0 does not open models of v16 and older without CSI's own translator (SAPTRANS.zip, wiki.csiamerica.com/x/qACbAg): FLAT SLAB.SDB's header says SAP2000 14.2.4 saved it", SkipAudit.Why.PcSetUpWithoutIt),
                ("SAP2000 24.0.0 changes 6 itself on any import, its own tables' as well as the text file's (each row was put back through its tables and came back changed): x", SkipAudit.Why.ProgramsOwnChange),
            })
                Check(SkipAudit.Of(why) == kind && SkipAudit.Allowed(kind), why);
            // Every form check of a SAP2000 24 table takes its shorter words: none compares with words of its own.
            foreach (var file in new[] { "SapFormRoundTrip.cs", "SapAssignRoundTrip.cs" })
                Check(!File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Sap2000", file)).Contains("static bool Same("), file);
        });
        yield return ("SAP2000 24 real models: a material that lost a Grade it had, or another field, is not SAP2000's own change", () =>
        {
            string[] lost = [
                "Material Properties 01 - General: row C1|Concrete|f'c 4000 psi|Isotropic|No|Blue|x is gone",
                "Material Properties 01 - General: row C1|Concrete||Isotropic|No|Blue|x was added",
                "Material Properties 01 - General: row C2|Concrete||Isotropic|No|Blue|x is gone",
                "Material Properties 01 - General: row C2|Concrete|f'c 4000 psi|Isotropic|No|Red|x was added",
                "Material Properties 01 - General: row S1|Steel||Isotropic|No|Blue|x is gone",
            ];
            var (own, rest) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, lost);
            Check(own.Count == 0 && rest.Count == 5, string.Join(" | ", own));
            var (ownEtabs, restEtabs) = RealModelField.ProgramOwnImport(CsiProgram.Etabs, Aisc);
            Check(ownEtabs.Count == 0 && restEtabs.Count == Aisc.Length, "ETABS: nothing is taken as the program's own");
        });
    }
}

/// <summary>SAP2000 24's table list as the runs with carried rows had it: every table empty but a preference one, or only the results.</summary>
public sealed class AllEmptyLists(bool all)
{
    public int GetAllTables(ref int n, ref string[] keys, ref string[] names, ref int[] import, ref bool[] empty)
    {
        keys = ["Load Case Definitions", "Load Pattern Definitions", "Base Reactions", "Steel Design 1 - Summary Data - AISC 360-10", "Preferences - Steel Design - AISC 360-10"];
        names = [.. keys]; import = [2, 2, 0, 0, 2]; empty = [all, all, true, true, false]; n = keys.Length;
        return 0;
    }
    public int GetAvailableTables(ref int n, ref string[] keys, ref string[] names, ref int[] import) => 1;
}

namespace CpmFakes
{
    /// <summary>An analysed SAP2000 with steel and cold formed designed, concrete not, and no call for aluminum.</summary>
    public sealed class SapTwoDesigns
    {
        public sealed class Design(bool has)
        {
            public bool GetResultsAvailable() => has;
        }
        public Design DesignSteel { get; } = new(true);
        public Design DesignConcrete { get; } = new(false);
        public Design DesignColdFormed { get; } = new(true);
        public bool GetModelIsLocked() => true;
    }

    /// <summary>A SAP2000 that has only the aluminium design's automatic combinations, and no tables.</summary>
    public sealed class SapAluminumOnly
    {
        public sealed class Design
        {
            public bool? Set;
            public int SetComboAutoGenerate(bool on) { Set = on; return 0; }
        }
        public Design DesignAluminum { get; } = new();
    }
}

/// <summary>Design tables with one row for each load case and combination they are asked for, as SAP2000 gives its shell design.</summary>
sealed class ShellTables(ICsiLink inner, CsiProgram program, string[] requests, string[] tables) : TesterBugTests.Forward(inner)
{
    public override CsiProgram Program => program;
    public override IReadOnlyList<TableName> Tables() => [.. tables.Select(t => new TableName(t, t, false, -1)), new("Area Design Requests", "Area Design Requests", requests.Length == 0, -1)];
    public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos) => key == "Area Design Requests"
        ? new(["Request", "Group", "LoadCombo"], requests.Select((c, i) => new[] { "R" + i, "ALL", c }).ToList())
        : new(["OutputCase"], (cases ?? []).Concat(combos ?? []).Select(c => new[] { c }).ToList());
}
