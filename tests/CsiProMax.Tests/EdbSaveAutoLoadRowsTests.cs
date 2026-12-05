using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The field test's auto seismic and wind forms (EtabsFormRoundTrip: CPM-EQ22 ASCE 7-22, CPM-EQUC User Coefficient,
/// CPM-W16 ASCE 7-16 wind), set as ETABS 23.2's table rows, saved straight into the .EDB by the Engine (Ahmed 2026-12-05).
/// The written records must be the ones ETABS 23.2 saved from the same rows (defs-I/I06-auto-loads, made from
/// deletes/00-base by ETABS's own table import), and the file read back must give the rows ETABS read back. Needs the
/// project files (CPM_BIG_TEST), which are not in the public repo.
/// </summary>
static class EdbSaveAutoLoadRowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var samples = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder.TrimEnd('/', '\\'))!)!, "edb-older-versions", "samples");
        var etabsFile = Path.Combine(samples, "defs-I", "I06-auto-loads.EDB");
        string[] patterns = ["CPM-EQ22", "CPM-EQUC", "CPM-W16"];

        // The start: I06 with its three automatic load records taken out, which is 00-base with the patterns as ETABS's
        // API added them (LoadPatterns.Add, I06's README) before its table import. 00-base itself has no seismic or wind
        // pattern for the Engine to copy a new one from (EdbEdits.AddLoadPattern), which is another matter.
        string Start()
        {
            var model = ProgramModel.Open(etabsFile);
            var s6 = model.Section(6).Items!;
            foreach (var p in s6[0].Items!) foreach (var f in new[] { "AutoSeismic", "AutoWind" }) p.Field(f)!.Number = 0;
            s6[6].Items = null; s6[7].Items = null;
            var start = Path.Combine(Path.GetTempPath(), "cpm-auto-load-rows-start.EDB");
            model.Write(start);
            return start;
        }

        StructuralModel WithRows(string source)
        {
            var model = EdbSave.Open(source);
            Check(patterns.All(p => model.LoadPatterns.Any(x => x.Name == p)) && model.LoadPatterns.All(p => p.Auto is null), "the start has not the three patterns alone");
            foreach (var form in EtabsFormRoundTrip.Forms(model.Stories[^1].Name, model.Stories[0].Name).Where(f => patterns.Contains(f.Name)))
                DefineTables.Set(model, form.Table, form.Name, form.Rows.Select(r => new Dictionary<string, string>(r)).ToList());
            return model;
        }

        // Every value of a pattern's automatic load record, by field, its pattern's place (checked on its own) and its
        // GUID aside.
        static List<string> Record(string file, string pattern, bool wind)
        {
            var model = ProgramModel.Open(file);
            var s6 = model.Section(6).Items!;
            var place = s6[0].Items!.FindIndex(p => p.Field("Name")?.Text == pattern) + 1;
            Check(place > 0, $"{Path.GetFileName(file)} has no pattern {pattern}");
            var at = (int)s6[0].Items![place - 1].Field(wind ? "AutoWind" : "AutoSeismic")!.Number;
            Check(at > 0, $"{Path.GetFileName(file)}: {pattern} has no automatic load record");
            var record = s6[wind ? 7 : 6].Items![at - 1];
            Check(record.Field("LoadPattern")!.Number == place, $"{pattern}'s record names pattern {record.Field("LoadPattern")!.Number}, not {place}");
            var lines = new List<string>();
            void Walk(string path, Value v)
            {
                if (v.Items is null)
                {
                    if (path.EndsWith("/LoadPattern", StringComparison.Ordinal) || path.EndsWith("/Guid", StringComparison.Ordinal)) return; // a new GUID each
                    lines.Add(path + ": " + (v.Kind is RecordLayouts.Kind.Double ? v.Double.ToString("R", CultureInfo.InvariantCulture) : v.Number + " " + Convert.ToHexString(v.Bytes)));
                    return;
                }
                lines.Add(path + ": " + v.Items.Count + " items " + v.Rows + "x" + v.Columns);
                for (var i = 0; i < v.Items.Count; i++) Walk(path + "/" + (v.Items[i].Name ?? i.ToString(CultureInfo.InvariantCulture)), v.Items[i]);
            }
            Walk("", record);
            return lines;
        }

        yield return ("edb save auto load rows: the ASCE 7-22, User Coefficient and ASCE 7-16 wind forms' rows written as ETABS saved them (I06)", () =>
        {
            if (!File.Exists(etabsFile)) return;
            var start = Start();
            var model = WithRows(start);
            Check(EdbSave.TableRowRefusals(EdbSave.Open(start), model).Count == 0, "rows refused: " + string.Join(" | ", EdbSave.TableRowRefusals(EdbSave.Open(start), model)));
            var output = Path.Combine(Path.GetTempPath(), "cpm-auto-load-rows.EDB");
            var r = EdbSave.Save(start, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            try
            {
                // Record for record as ETABS's own save of the same rows.
                foreach (var (pattern, wind) in new[] { ("CPM-EQ22", false), ("CPM-EQUC", false), ("CPM-W16", true) })
                {
                    var (ours, theirs) = (Record(output, pattern, wind), Record(etabsFile, pattern, wind));
                    var differ = ours.Zip(theirs).Where(x => x.First != x.Second).Select(x => x.First + " / ETABS " + x.Second).ToList(); // ETABS itself
                    Check(ours.Count == theirs.Count && differ.Count == 0, $"{pattern}: {ours.Count} / {theirs.Count} values; " + string.Join(" | ", differ.Take(8)));
                }
                // The lines read back are ETABS's own (its .e2k of I06), and so are the rows.
                var back = EdbSave.Open(output);
                var etabsLines = File.ReadAllLines(Path.ChangeExtension(etabsFile, ".e2k")).Select(Normal)
                    .Where(l => (l.StartsWith("SEISMIC ") || l.StartsWith("WIND")) && patterns.Any(p => l.Contains('"' + p + '"'))).ToList();
                var backLines = back.UnparsedLines.Values.SelectMany(l => l).Select(Normal).Where(l => etabsLines.Any(e => e.Split(' ')[1] == l.Split(' ')[1] && e.Split(' ')[0] == l.Split(' ')[0])).ToList();
                Check(etabsLines.Count == 4 && etabsLines.All(backLines.Contains), "lines read back: " + string.Join(" | ", backLines) + " ; ETABS's: " + string.Join(" | ", etabsLines)); // ETABS itself
                var rows = EtabsTableRows.Of(back);
                // The rows ETABS 23.2 read back after its save (README-I06-auto-loads.txt), the blank ones and those the
                // file's line cannot say aside: EccRatio with no eccentric direction, and MethodType (METHODTYPE "2" for both).
                foreach (var (table, want) in new (string, Dictionary<string, string>)[]
                {
                    ("Load Pattern Definitions - Auto Seismic - ASCE 7-22", Row("Name,IsAuto,XDir,XDirPlusE,XDirMinusE,YDir,YDirPlusE,YDirMinusE,TopStory,BotStory,PeriodType,CtAndX,Sds,Sd1,TL,SiteClass,S1,R,I,Omega,Cd",
                        "CPM-EQ22,No,Yes,No,No,No,No,No,Story2,Base,Program Calculated,0.028; 0.8,1.93,1.45,8,DEFAULT,0.869,8,1,3,5.5")),
                    ("Load Pattern Definitions - Auto Seismic - User Coefficient", Row("Name,IsAuto,XDir,XDirPlusE,XDirMinusE,YDir,YDirPlusE,YDirMinusE,TopStory,BotStory,C,K",
                        "CPM-EQUC,No,No,No,No,Yes,No,No,Story2,Base,0.06,1.2")),
                    ("Load Pattern Definitions - Auto Wind - ASCE 7-16", Row("Name,IsAuto,Exposure,TopStory,BotStory,Parapet,UserCp,ASCECase,e1,e2,WindSpeed,ExpType,GrdElevFact,kzt,GustFact,Kd",
                        "CPM-W16,No,Diaphragms,Story2,Base,No,No,Create All,0.15,0.15,85,B,1,1,0.85,0.85")),
                })
                {
                    var got = rows.GetValueOrDefault(table)?.Find(x => x.GetValueOrDefault("Name") == want["Name"]);
                    Check(got is not null, $"no row of {want["Name"]} in {table}");
                    var wrong = want.Where(kv => got!.GetValueOrDefault(kv.Key) != kv.Value).Select(kv => $"{kv.Key} {got!.GetValueOrDefault(kv.Key)} / {kv.Value}").ToList();
                    Check(wrong.Count == 0, $"{want["Name"]}: " + string.Join(", ", wrong));
                }
                // Saved again with the same rows: the file holds them already, nothing is written and nothing refused.
                var again = EdbSave.Save(output, WithRowsOn(output), output + ".again");
                Check(again is { Written: false, Refused.Count: 0 }, "a second save: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
            }
            finally { File.Delete(output); File.Delete(output + ".again"); File.Delete(start); }
        });

        yield return ("edb save auto load rows: a value no save of ETABS's has shown is refused by name, not guessed", () =>
        {
            if (!File.Exists(etabsFile)) return;
            var start = Start();
            var model = WithRows(start);
            DefineTables.Set(model, "Load Pattern Definitions - Auto Seismic - ASCE 7-22", "CPM-EQ22",
                [new() { ["XDir"] = "Yes", ["PeriodType"] = "Program Calculated", ["CtAndX"] = "0.028; 0.8", ["MethodType"] = "Method 2", ["SiteClass"] = "C", ["Sds"] = "1", ["Sd1"] = "0.6" }]);
            var refused = EdbSave.TableRowRefusals(EdbSave.Open(start), model);
            Check(refused.Count == 1 && refused[0].Contains("CPM-EQ22") && refused[0].Contains("site class C"), string.Join(" | ", refused));
            Check(!EdbSave.Save(start, model, Path.Combine(Path.GetTempPath(), "cpm-auto-load-rows-refused.EDB")).Written, "written");
            File.Delete(start);
        });

        // The rows set on a model read back from a file that holds their lines already (the second save).
        StructuralModel WithRowsOn(string file)
        {
            var model = EdbSave.Open(file);
            foreach (var form in EtabsFormRoundTrip.Forms(model.Stories[^1].Name, model.Stories[0].Name).Where(f => patterns.Contains(f.Name)))
                (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[form.Table] = form.Rows.Select(r => new Dictionary<string, string>(r) { ["Name"] = form.Name }).ToList();
            return model;
        }
    }

    static Dictionary<string, string> Row(string keys, string values) =>
        keys.Split(',').Zip(SplitValues(values)).ToDictionary(x => x.First, x => x.Second, StringComparer.Ordinal);

    // "0.028; 0.8" holds no comma, so a plain split is right.
    static string[] SplitValues(string values) => values.Split(',');

    static string Normal(string line) => System.Text.RegularExpressions.Regex.Replace(line.Trim(), @"\s+", " ");
}
