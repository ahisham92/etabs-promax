using CsiProMax;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;

/// <summary>
/// A colleague's full test on older programs (ETABS 20.0.0 with API 1.19, SAP2000 24.0.0, SAFE 20.1.0; CSI ProMax
/// 0.4.106, 2026-12-05): each failure that was the test's or CSI ProMax's, answered here as the programs answered there.
/// The ETABS 20 rows are its own tables of the field test's scratch model (the report's Reference data).
/// </summary>
static class OlderVersionFieldTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("older programs: the carry step takes a SAP2000 table with nameless fields (no 'same key' throw)", () =>
        {
            // SAP2000 24 gave a model table's field list with empty entries: two of them made Measure throw
            // "An item with the same key has already been added. Key: " on four Verification models.
            var before = new Dictionary<string, TableCarry.Table>
            {
                ["Project Information"] = new(["Item", "Data", "", ""], [["Company Name", "CSI", "", ""], ["Client Name", "", "", ""]]),
            };
            var after = new Dictionary<string, TableCarry.Table>
            {
                ["Project Information"] = new(["Item", "Data", "", ""], [["Company Name", "", "", ""]]),
            };
            var carried = TableCarry.Measure("sap2000", before, after);
            Check(carried.Rows.TryGetValue("Project Information", out var rows) && rows.Count == 2, "both rows the text file lost are carried: " + carried.Count);
            Check(rows!.All(r => !r.ContainsKey("")), "a nameless field is not carried");
        });

        yield return ("older programs: Program Control is never carried, and its current units are not a model difference (safe-PT-SL, Ehab 2026-12-13)", () =>
        {
            // SAFE 20.1 gave the model as "lb, in, F" and the Engine's copy as "kip, in, F"; carrying the row back made
            // SAFE set every concrete frame design preference to its defaults (147 differences).
            TableCarry.Table Control(string units) => new(["ProgramName", "Version", "CurrUnits", "ConcFrmCode"], [["SAFE", "20.1.0", units, "ACI 318-19"]]);
            var carried = TableCarry.Measure("safe", new Dictionary<string, TableCarry.Table> { ["Program Control"] = Control("lb, in, F") },
                new Dictionary<string, TableCarry.Table> { ["Program Control"] = Control("kip, in, F") });
            Check(carried.Count == 0, "nothing of Program Control is carried: " + string.Join(", ", carried.Rows.Keys));
            TableData D(string units) => new(["ProgramName", "CurrUnits"], [["SAFE", units]]);
            var off = RealModelField.Compare(new(StringComparer.OrdinalIgnoreCase) { ["Program Control"] = D("lb, in, F") }, new(StringComparer.OrdinalIgnoreCase) { ["Program Control"] = D("kip, in, F") }, model: true);
            Check(off.Count == 0, "the program's current units are not compared: " + string.Join(" | ", off));
        });

        yield return ("older programs: a definitions table with Summary in its name is the model's, not a result (gap F12, Ehab 2026-12-13)", () =>
        {
            Check(!RealModelField.IsResult("Frame Section Property Definitions - Summary"), "SAFE's frame section summary is a model table");
            Check(RealModelField.IsResult("Base Reactions") && RealModelField.IsResult("Story Drifts"), "result tables are still results");
        });

        yield return ("older programs: SAP2000's own ALL group and DEFAULT pattern match its All and Default after the open", () =>
        {
            TableData T(string f, params string[] v) => new([f, "Color"], v.Select(x => new[] { x, "Red" }).ToList());
            var a = new Dictionary<string, TableData>(StringComparer.OrdinalIgnoreCase) { ["Groups 1 - Definitions"] = T("GroupName", "ALL", "DBO1"), ["Joint Pattern Definitions"] = T("Pattern", "DEFAULT") };
            var b = new Dictionary<string, TableData>(StringComparer.OrdinalIgnoreCase) { ["Groups 1 - Definitions"] = T("GroupName", "All", "DBO1"), ["Joint Pattern Definitions"] = T("Pattern", "Default") };
            var off = RealModelField.Compare(a, b, model: true);
            Check(off.Count == 0, "no difference for a name that differs only in case: " + string.Join(" | ", off));
            var results = RealModelField.Compare(new(a, StringComparer.OrdinalIgnoreCase), new(b, StringComparer.OrdinalIgnoreCase), model: false);
            Check(results.Count == 0, "the result tables too: " + string.Join(" | ", results));
            var gone = RealModelField.Compare(a, new Dictionary<string, TableData>(StringComparer.OrdinalIgnoreCase) { ["Groups 1 - Definitions"] = T("GroupName", "ALL"), ["Joint Pattern Definitions"] = T("Pattern", "DEFAULT") }, model: true);
            Check(gone.Any(x => x.Contains("DBO1", StringComparison.Ordinal)), "a group that is gone is still found");
        });

        yield return ("older programs: a section 1-1/2\" x 3/8\" keeps its quotes through SAP2000's table text, and a doubled quote is read in an .e2k line", () =>
        {
            const string name = "1-1/2\" x 3/8\"";
            // SAP2000 24's own .$2k line for the section.
            var row = CsiTableText.Pairs("SectionName=\"1-1/2\"\" x 3/8\"\"\"   Material=5052H34   Shape=Rectangular   Notes=\"\"   t3=1.5");
            Check(row["SectionName"] == name, "SAP2000's line reads back as the name: " + row["SectionName"]);
            Check(row["Material"] == "5052H34" && row["Notes"] == "" && row["t3"] == "1.5", "the fields after it: " + string.Join(", ", row.Select(kv => kv.Key + "=" + kv.Value)));
            Check(CsiTableText.Value(name) == "\"1-1/2\"\" x 3/8\"\"\"", "written as SAP2000 writes it: " + CsiTableText.Value(name));
            Check(CsiTableText.Pairs("AnalSect=" + CsiTableText.Value(name) + "   MatProp=Default")["AnalSect"] == name, "written and read back");
            var tokens = E2kText.Tokenize("  FRAMESECTION  \"1-1/2\"\" x 3/8\"\"\"  MATERIAL  \"5052H34\"  NOTES  \"\"");
            Check(tokens.Count == 6 && E2kText.Unquote(tokens[1]) == name && E2kText.Unquote(tokens[3]) == "5052H34" && E2kText.Unquote(tokens[5]) == "", "the .e2k line: " + string.Join(" | ", tokens));
            Check(E2kText.Unquote(E2kText.Quote("W14X22")) == "W14X22" && E2kText.Quote("W14X22") == "\"W14X22\"", "a name without quotes is as before");
            // As ETABS 23.2 writes them (pc-captures/quote-in-names, 2026-12-05): the quote inside a name twice.
            Check(E2kText.Quote("1-1/2\" x 3/8\"") == "\"1-1/2\"\" x 3/8\"\"\"", "FRAMESECTION \"1-1/2\"\" x 3/8\"\"\" as ETABS writes it");
            var words = E2kText.Tokenize("  LOADCASE \"A\"\"B\" LOADPAT \"A\"\"B\"");
            Check(string.Join("|", words.Select(E2kText.Unquote)) == "LOADCASE|A\"B|LOADPAT|A\"B", "ETABS's own LOADCASE line reads back the names");
        });

        yield return ("older programs: the instability check agrees with SAP2000 when SAP2000's own log calls the model unstable", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm older log " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                Check(RealModelField.ProgramSaysUnstable(folder) is null, "no log: nothing said");
                File.WriteAllText(Path.Combine(folder, "cpm-field-test-86659f.LOG"), " L I N E A R   E Q U A T I O N   S O L U T I O N\r\n * * * W A R N I N G * * *\r\n THE STRUCTURE IS UNSTABLE OR ILL-CONDITIONED !!\r\n");
                Check(RealModelField.ProgramSaysUnstable(folder) is { } said && said.Contains("UNSTABLE", StringComparison.Ordinal), "SAP2000 24's own words are found");
                File.WriteAllText(Path.Combine(folder, "cpm-field-test-86659f.LOG"), " NUMBER OF NEGATIVE EIGENVALUES         =           0,  OK.\r\n");
                Check(RealModelField.ProgramSaysUnstable(folder) is null, "a log without them says nothing");
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("older programs: ETABS 20's shorter words and rounded numbers are the form's values; 23.2 stays strict", () =>
        {
            Check(OlderProgram.IsOlder("20.0.0") && OlderProgram.IsOlder("22.7.0") && !OlderProgram.IsOlder("23.2.0") && !OlderProgram.IsOlder("24.0.0") && !OlderProgram.IsOlder(""), "which versions are older");
            foreach (var (full, shorter) in new[] { ("Preset P-Delta", "P-Delta"), ("Load Pattern", "Load"), ("Global X", "X"), ("Constant Damping", "Constant"), ("Yield Rotation", "Yield"), ("Elastic-Perfectly Plastic", "EPP"), ("Doubly Symmetric", "Double"), ("User Definition", "User"), ("Independent", "Independent of P"), ("Create All Sets", "Create All") })
            {
                Check(OlderProgram.Same(full, shorter, older: true), $"{full} is ETABS 20's {shorter}");
                Check(!OlderProgram.Same(full, shorter, older: false), $"{full} is not {shorter} on 23.2");
            }
            Check(OlderProgram.Same("9.80665", "9.8067", older: true) && !OlderProgram.Same("9.80665", "9.8067", older: false), "ETABS 20 gives g to five figures");
            Check(!OlderProgram.Same("Global X", "Y", older: true) && !OlderProgram.Same("0.35", "0.25", older: true), "a different value is still different");
        });

        yield return ("older programs: what ETABS 20 has no table or field for is named as not in this version, an allowed reason", () =>
        {
            var why = OlderProgram.Why(new OfflineEtabs(), "Hinge Definitions - Moment M3 CPM-FH-M3: LengthType");
            Check(SkipAudit.Of(why) == SkipAudit.Why.OlderVersion && SkipAudit.Allowed(SkipAudit.Why.OlderVersion), "named, not failed: " + why);
            Check(SkipAudit.Of("ETABS's API has no file export here (no eFileTypeIO)") != SkipAudit.Why.OlderVersion, "a missing call on a new version is not this reason");
        });

        yield return ("older programs: ETABS 20's Moment M3 hinge holds every value the form set, its missing fields and mirrored points named", () =>
        {
            var (table, name, rows) = EtabsHingeRoundTrip.All().First(h => h.Name == "CPM-FH-M3");
            // ETABS 20.0.0's own "Hinge Definitions - Moment M3" of the scratch model: a symmetric hinge's points A to E only.
            string[] fields = ["Name", "IsSymmetric", "AddBC", "AddCD", "FDType", "Point", "Force", "Displ", "UseYldForce", "UseYldDispl", "BeyondE", "IOPos", "LSPos", "CPPos", "HysType", "PivotAlpha1", "PivotAlpha2", "PivotBeta1", "PivotBeta2", "PivotEta", "GUID"];
            string[] Row(string point, string force, string displ) => [name, "", "", "", "", point, force, displ, "", "", "", "", "", "", "", "", "", "", "", "", ""];
            var data = new TableData(fields, [
                [name, "Yes", "No", "No", "Moment-Rotation", "A", "0", "0", "Yes", "Yes", "Drops to Zero", "1.5", "4", "6", "Pivot", "10", "10", "0.7", "0.7", "0", "78149b05-b0bb-4fa3-a6dc-ad5cb6ccea6d"],
                Row("B", "1", "0"), Row("C", "1.3", "6"), Row("D", "0.2", "6"), Row("E", "0.2", "8")]);
            var (wrong, absent) = EtabsHingeRoundTrip.Compare(data, name, rows, older: true);
            Check(wrong.Count == 0, table + ": nothing differs on ETABS 20: " + string.Join("; ", wrong));
            Check(absent.Contains("LengthType") && absent.Contains("IONeg") && absent.Count(a => a.Contains("symmetric hinge", StringComparison.Ordinal)) == 4, "named: " + string.Join(", ", absent));
            var (strict, _) = EtabsHingeRoundTrip.Compare(data, name, rows, older: false);
            Check(strict.Count > 0, "on 23.2 the same rows are a failure");
            data.Rows[2][6] = "1.4";
            Check(EtabsHingeRoundTrip.Compare(data, name, rows, older: true).Wrong.Count > 0, "a changed value is still found on ETABS 20");
        });
        yield return ("SAFE 22.7/23.1 floors at 3.2: the blank model's grid datum goes to the floors' level, tables go in one at a time, the import's verdict leads", () =>
        {
            // Colleague's SAFE field test, 0.4.110, 2026-12-05: SAFE refused every floor at Z = 3.2 after the story was
            // moved there; SAFE's own export puts its floors at the grid's "Model Datum". The one apply answered 1 and
            // the report cut the answer at the table list, before the import's log.
            var root = SourceText.Root();
            var story = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Safe/SafeStory.cs"));
            var scratch = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Field/ScratchProgram.cs"));
            var rebuild = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Safe/F2kRebuild.cs"));
            Check(story.Contains("public static string Datum(dynamic m, double level)") && story.Contains("\"modeldatum\"") && story.Contains("\"griddefinitionsgeneral\""), "SafeStory.Datum sets the grid's Model Datum, the table taken from the program's list");
            Check(scratch.Contains("SafeStory.Datum(m, level.Value)"), "the blank SAFE model takes the datum after its story");
            Check(rebuild.Contains("one_by_one_refused") && rebuild.Contains("staged.Add(new Staged(have.Key, fields, rows.Count, data))") && rebuild.Contains("ApplyInParts(e, \"import the file's tables\", staged, before, wholeRefused: true"), "a refused one apply goes again in parts");
            Check(scratch.Contains("F2kRebuild.ImportVerdict(tables)"), "the floor failure carries the import's verdict, not the table list");
            var tables = new System.Text.Json.Nodes.JsonObject
            {
                ["applied"] = 1, ["fatal"] = 0, ["errors"] = 0, ["warnings"] = 0,
                ["tables"] = new System.Text.Json.Nodes.JsonArray(Enumerable.Range(0, 70).Select(i => (System.Text.Json.Nodes.JsonNode?)("Table " + i)).ToArray()),
                ["log"] = "its own log words",
            };
            var verdict = CsiProMax.Assistant.Safe.F2kRebuild.ImportVerdict(tables);
            Check(verdict.StartsWith("{\"applied\":1", StringComparison.Ordinal) && verdict.Contains("its own log words") && verdict.Contains("\"tables_sent\":70") && !verdict.Contains("Table 5"), verdict);
        });
    }
}
