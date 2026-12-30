using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAFE's Concrete Design Code in its own file (2026-12-23): every code whose factors the slab preferences record keeps is
/// written by its name with its own edition's factors, and the rest are refused by name. On the new model's start file, and
/// on real SAFE files: CPM_SAFE20_OWN = Ehab's saves folder, CPM_SAFE22_FDB = a SAFE 22.7 .FDB.
/// </summary>
static class SafeDesignCodeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    const string Table = "Concrete Slab Design Preferences - ";

    static void InFolder(Action<string> body)
    {
        var dir = Directory.CreateTempSubdirectory("cpm-safe-code-").FullName;
        try { body(dir); } finally { Directory.Delete(dir, true); }
    }

    static EdbSave.Result Save(string start, string output, Action<StructuralModel> change)
    {
        var m = EdbSave.Open(start);
        m.Target = ProgramOptions.Safe;
        change(m);
        return EdbSave.Save(start, m, output);
    }

    static string CodeOf(string file) => ProgramForms.E2kPreferences(EdbSave.Open(file), "slab").GetValueOrDefault("CODE") ?? "";
    static Value Record(string file, string name) => ProgramModel.Open(file).Section(8).Field(name)!;

    // An item SAFE's table has no field for is kept by the form's name, as the page keeps it.
    static void Fill(StructuralModel m, string code, Dictionary<string, string> row)
    {
        var fields = ProgramForms.Fields(m.Target, Table + code);
        string? Label(string key) => EdbModel.Safe20Items.FirstOrDefault(i => i.Key == key)?.Label;
        ProgramForms.Set(m, Table + code, row.Where(x => fields.Exists(f => f.Key == x.Key)).ToDictionary());
        ProgramForms.SetPreferenceItems(m, "slab", row.Where(x => !fields.Exists(f => f.Key == x.Key) && Label(x.Key) is not null).ToDictionary(x => "kept:" + Label(x.Key), x => x.Value));
    }

    // SAFE 22.7's record keeps the factors after place 50 five places later.
    static int EdbModelPlace(string file, int at) => at + (Record(file, "ConcreteSlab").Format == 16 ? 5 : 0);

    /// <summary>Every item of a code's form with another value than the file has.</summary>
    static Dictionary<string, string> OtherItems(string start, EdbModel.Safe20Code code)
    {
        var fields = ProgramForms.Fields(ProgramOptions.Safe, Table + code.Code);
        var items = EdbModel.Safe20CodeItems(ProgramModel.Open(start), code).Where(x => fields.Exists(f => f.Key == x.Key) || EdbModel.Safe20Items.First(i => i.Key == x.Key).Label is not null);
        var row = new Dictionary<string, string>();
        foreach (var (key, value) in items)
        {
            var item = EdbModel.Safe20Items.FirstOrDefault(i => i.Key == key && i.Codes?.Contains(code.Code) != false);
            row[key] = item?.Words is { } words ? words.Last(w => w != value) : E2kText.Number(Math.Round(double.Parse(value, System.Globalization.CultureInfo.InvariantCulture) * (key.StartsWith("Phi", StringComparison.Ordinal) || key == "PatLLF" ? 0.9 : 1.07), 4));
        }
        return row;
    }

    public static IEnumerable<(string, Action)> All()
    {
        // The files of the one SAFE check (scripts/check-safe-results.ps1, scripts/safe-design-files.zip): one small model with each code and every
        // item of its form changed, with what SAFE should show. CPM_SAFE_DESIGN_FROM = Ehab's thin.FDB, CPM_SAFE_DESIGN_OUT = the folder to write.
        if (Environment.GetEnvironmentVariable("CPM_SAFE_DESIGN_FROM") is { Length: > 0 } from && Environment.GetEnvironmentVariable("CPM_SAFE_DESIGN_OUT") is { Length: > 0 } made)
            yield return ("safe design code: the files of the one SAFE check", () =>
            {
                Directory.CreateDirectory(made);
                foreach (var code in EdbModel.Safe20Codes.Where(c => !c.Only227))
                {
                    var file = Path.Combine(made, string.Concat(code.Code.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' ? c : ' ')) + ".FDB");
                    var row = OtherItems(from, code);
                    var r = Save(from, file, m => { ProgramForms.SetCode(m, "slab", code.Code); Fill(m, code.Code, row); });
                    Check(r.Written, code.Code + ": " + string.Join(" | ", r.Refused));
                    File.WriteAllLines(Path.ChangeExtension(file, ".txt"), row.Select(x => $"{Table}{code.Code} | {x.Key} | {x.Value}").Prepend("code | " + code.Code));
                }
            });
        yield return ("safe design code: a new SAFE model of each code saves as .FDB with that code", () => InFolder(dir =>
        {
            foreach (var code in EdbModel.Safe20Codes.Where(c => !c.Only227)) // the start file is SAFE 20.1's
            {
                var link = new OfflineEtabs();
                CsiProMax.Assistant.Tools.ModelerTools.All.Single(x => x.Name == "new_model").Run(System.Text.Json.JsonDocument.Parse("""{"title":"S","program":"safe","template":"single_footing","x_grids":[{"label":"A","at":0}],"y_grids":[{"label":"1","at":0}],"story_data":[{"name":"Story1","height":3}],"quick":{"left_edge":1,"right_edge":1,"top_edge":1,"bottom_edge":1,"footing_thickness":0.5,"subgrade":40000,"load_size":0.5,"dead_p":200,"diaphragm":"none"}}""").RootElement, link);
                ProgramForms.SetCode(link.Model, "slab", code.Code);
                var file = Path.Combine(dir, "new.FDB");
                link.SaveAsProgramFile(file);
                Check(CodeOf(file) == code.Code && Record(file, "ConcreteSlab").Items![0].Text == code.InFile && Record(file, "Concrete").Items![0].Text == code.InFile, code.Code + " came back as " + CodeOf(file));
                File.Delete(file);
            }
        }));

        var starts = new List<string>();
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } folder && File.Exists(Path.Combine(folder, "safe20-RC-PN-asis.FDB"))) starts.Add(Path.Combine(folder, "safe20-RC-PN-asis.FDB"));
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is { Length: > 0 } path && File.Exists(path)) starts.Add(path);
        foreach (var start in starts)
        {
            var which = Path.GetFileName(start);
            yield return ($"safe design code: {which} takes every code and no code's factors change but the frame's one AS 3600 set", () => InFolder(dir =>
            {
                var slab = Record(start, "ConcreteSlab").Items!;
                foreach (var code in EdbModel.Safe20Codes.Where(c => c.InFile != slab[0].Text && (which.StartsWith("safe20", StringComparison.Ordinal) ? !c.Only227 : c.Only227 || c.Code is "AS 3600-2018" or "Singapore CP 65-99"))) // a large file: two are enough
                {
                    var file = Path.Combine(dir, "code.FDB");
                    var r = Save(start, file, m => ProgramForms.SetCode(m, "slab", code.Code));
                    Check(r.Written && CodeOf(file) == code.Code, code.Code + ": " + string.Join(" | ", r.Refused));
                    if (which.StartsWith("safe20", StringComparison.Ordinal)) Check((r.Unproven ?? []).Any(x => x.Contains(code.Code, StringComparison.Ordinal)) == code.Code is not ("ACI 318-19" or "ACI 318-14"), code.Code + " proven: " + string.Join(" | ", r.Unproven ?? []));
                    var changed = ProgramFileDiff.Of(ProgramModel.Open(start), ProgramModel.Open(file), new HashSet<int>()).Where(d => d.Section == 8 && d.Path.Contains("/Concrete", StringComparison.Ordinal)).Select(d => d.Path.Split('/')[1] + "/" + d.Path.Split('/')[^1]).ToHashSet();
                    changed.ExceptWith(["Concrete/Code", "Concrete/0", "ConcreteSlab/Code", "ConcreteSlab/0"]);
                    if (code.Code.StartsWith("AS 3600", StringComparison.Ordinal)) changed.ExceptWith(["Concrete/30", "Concrete/31", "Concrete/32"]);
                    Check(changed.Count == 0, code.Code + " also changed " + string.Join(", ", changed));
                }
            }));
            yield return ($"safe design code: {which}, a code's own factor and back to ACI; one newer than the file refused by name", () => InFolder(dir =>
            {
                var (one, two) = (Path.Combine(dir, "one.FDB"), Path.Combine(dir, "two.FDB"));
                var r = Save(start, one, m => { ProgramForms.SetCode(m, "slab", "BS 8110-97"); ProgramForms.Set(m, Table + "BS 8110-97", new Dictionary<string, string> { ["GammaConc"] = "1.4", ["GammaSteel"] = "1.15" }); });
                Check(r.Written, "BS 8110-97 with GammaConc 1.4: " + string.Join(" | ", r.Refused));
                Check(Record(one, "ConcreteSlab").Items![18].Double == 1.4 && Record(one, "ConcreteSlab").Items![17].Double == 1.15, "GammaConc is not at its place");
                var back = Save(one, two, m => { ProgramForms.SetCode(m, "slab", "ACI 318-14"); ProgramForms.Set(m, Table + "ACI 318-14", new Dictionary<string, string> { ["PhiShear"] = "0.7" }); });
                Check(back.Written && CodeOf(two) == "ACI 318-14" && Record(two, "ConcreteSlab").Items![3].Double == 0.7, "back to ACI: " + string.Join(" | ", back.Refused));
                File.Delete(two);
                var other = Save(one, two, m => ProgramForms.SetCode(m, "slab", "BS 8110-97"));
                Check(!other.Written && other.Refused.Count == 0, "the file's own code is a change: " + string.Join(" | ", other.Refused));
                // The Engine saves its own model, then saves it again: what the file held other than the default (Model-A's Ignore
                // Beneficial Pu, No) went back to its default on that second save, unasked (Ahmed 2026-12-24).
                var twice = EdbSave.Open(one);
                ProgramForms.SetPreferenceItems(twice, "slab", new Dictionary<string, string> { ["e2k:COVERTOP"] = "1.25" });
                var first = EdbSave.Save(one, twice, two);
                Check(first.Written && twice.DefinitionTables?[Table + "BS 8110-97"].Single()["GammaConc"] == "1.4", "a save takes the file's GammaConc off the model: " + string.Join(" | ", first.Refused));
                var second = EdbSave.Save(two, twice, two + ".2");
                Check(!second.Written && second.Refused.Count == 0, "a second save changes: " + string.Join(" | ", second.Edits.Concat(second.Refused)));
                ProgramForms.SetCode(twice, "slab", "IS 456-2000");
                var coded = EdbSave.Save(two, twice, two + ".2");
                var after = EdbSave.Save(two + ".2", twice, two + ".3");
                Check(coded.Written && !after.Written && after.Refused.Count == 0, "a save after another code is picked changes: " + string.Join(" | ", after.Edits.Concat(after.Refused)));
                File.Delete(two + ".2");
                File.Delete(two);
                // What the file keeps for its code is what the Engine reads; the default again goes back into the file.
                Check(EdbSave.Open(one).DefinitionTables?[Table + "BS 8110-97"].Single()["GammaConc"] == "1.4", "the file's GammaConc is not read");
                var again = Save(one, two, m => ProgramForms.Set(m, Table + "BS 8110-97", new Dictionary<string, string> { ["GammaConc"] = "" }));
                Check(again.Written && Record(two, "ConcreteSlab").Items![18].Double == 1.5, "GammaConc back to its default: " + string.Join(" | ", again.Refused));
                File.Delete(two);
                // Another code starts with its own factors, whatever is set for the one before it.
                var next = Save(one, two, m => { ProgramForms.SetCode(m, "slab", "IS 456-2000"); });
                Check(next.Written && CodeOf(two) == "IS 456-2000" && Record(two, "ConcreteSlab").Items![EdbModelPlace(start, 69)].Double == 1.5, "from BS to IS 456: " + string.Join(" | ", next.Refused));
                File.Delete(two);
                // AS 3600's PhiTen is its own, not ACI's word of the same name.
                var australian = Save(start, two, m => { ProgramForms.SetCode(m, "slab", "AS 3600-2018"); ProgramForms.Set(m, Table + "AS 3600-2018", new Dictionary<string, string> { ["PhiTen"] = "0.8" }); });
                Check(australian.Written && Record(two, "ConcreteSlab").Items![5].Double == 0.8 && Record(two, "ConcreteSlab").Items![1].Double == 0.9 && Record(two, "Concrete").Items![30].Double == 0.8, "AS 3600's PhiTen: " + string.Join(" | ", australian.Refused));
                File.Delete(two);
                foreach (var code in new[] { "Eurocode 2-2023", "KDS 14 20 00:2022", "ACI 318-25" })
                {
                    var no = Save(start, two, m => ProgramForms.SetCode(m, "slab", code));
                    Check(!no.Written && no.Refused.Any(x => x.Contains(code, StringComparison.Ordinal)), code + " is not refused by name: " + string.Join(" | ", no.Refused));
                }
                // A code of the form's list whose factors' places are not known: its name alone, said to be not proven.
                foreach (var code in new[] { "Chinese 2010" })
                {
                    var named = Save(start, two, m => ProgramForms.SetCode(m, "slab", code));
                    Check(named.Written && Record(two, "ConcreteSlab").Items![0].Text == code && (named.Unproven ?? []).Any(x => x.Contains(code, StringComparison.Ordinal)), code + " by name: " + string.Join(" | ", named.Refused));
                    File.Delete(two);
                }
                // What no file shows a place for is said and kept beside the file, and read back with it; the rest of the row goes in (Ahmed 2026-12-24).
                var beside = Save(start, two, m => { ProgramForms.SetCode(m, "slab", "Chinese 2010"); ProgramForms.Set(m, Table + "Chinese 2010", new Dictionary<string, string> { ["MinNegRRatio"] = "0.3", ["Gamma0"] = "1.1" }); });
                Check(beside.Written && Record(two, "ConcreteSlab").Items![20].Double == 1.1, "Chinese 2010's MinNegRRatio stops the save: " + string.Join(" | ", beside.Refused));
                File.Delete(two);
                // China's four stress limits are the other codes' at the same places (ETABS 23.2's saves), under those items' names.
                var china = Save(start, two, m => { ProgramForms.SetCode(m, "slab", "Chinese 2010"); ProgramForms.Set(m, Table + "Chinese 2010", new Dictionary<string, string> { ["InitExtTen"] = "2.5", ["SusExtTen"] = "0.4" }); });
                var limits = china.Written ? EdbModel.Safe20CodeItems(ProgramModel.Open(two), EdbModel.Safe20Codes.First(c => c.Code == "Chinese 2010")) : [];
                Check(limits.GetValueOrDefault("InitTopTen") == "2.5" && limits.GetValueOrDefault("SusExComp") == "0.4", "Chinese 2010's stress limits: " + china.Written + " " + string.Join(", ", limits) + string.Join(" | ", china.Refused.Concat(china.Edits)));
                File.Delete(two);
                // Two places hold Eurocode's 1.15, bars and tendons, in CSA's order: written, said to be not proven (Ahmed 2026-12-24).
                var kept = Save(start, two, m => { ProgramForms.SetCode(m, "slab", "Eurocode 2-2004"); ProgramForms.Set(m, Table + "Eurocode 2-2004", new Dictionary<string, string> { ["GammaSteel"] = "1.1" }); });
                Check(kept.Written && Record(two, "ConcreteSlab").Items![EdbModelPlace(start, 57)].Double == 1.1 && (kept.Unproven ?? []).Any(x => x.Contains("GammaSteel", StringComparison.Ordinal)), "Eurocode's GammaSteel: " + string.Join(" | ", kept.Refused));
                File.Delete(two);
            }));
            yield return ($"safe design code: {which}, every item of every code's form is written and reads back", () => InFolder(dir =>
            {
                var big = !which.StartsWith("safe20", StringComparison.Ordinal) && new FileInfo(start).Length > 5_000_000;
                var (n, left) = (0, new List<string>());
                var codes = Environment.GetEnvironmentVariable("CPM_SAFE_CODES"); // a part of the codes, to split the run
                Parallel.ForEach(EdbModel.Safe20Codes.Where(c => codes is null || System.Text.RegularExpressions.Regex.IsMatch(c.Code, codes)).Where(c => !c.Only227 || Record(start, "ConcreteSlab").Format == 16).Where(c => !big || c.Code is "ACI 318-19" or "Eurocode 2-2004" or "SP 63-13330-2012"), new ParallelOptions { MaxDegreeOfParallelism = big ? 2 : 4 }, code =>
                {
                    var file = Path.Combine(dir, code.Code.Replace(' ', '_') + ".FDB");
                    var row = OtherItems(start, code);
                    var r = Save(start, file, m => { ProgramForms.SetCode(m, "slab", code.Code); Fill(m, code.Code, row); });
                    var got = r.Written ? EdbModel.Safe20CodeItems(ProgramModel.Open(file), code) : [];
                    lock (left)
                    {
                        n += row.Count;
                        if (!r.Written) left.Add(code.Code + ": " + string.Join(" | ", r.Refused));
                        else foreach (var (key, value) in row) if (got[key] != value || !(r.Unproven ?? []).Any(x => x.Contains(key, StringComparison.Ordinal))) left.Add($"{code.Code} {key} is {got[key]}, not {value}, or not said to be not proven");
                    }
                    File.Delete(file);
                });
                Console.WriteLine($"      {n} items written");
                Check(left.Count == 0, string.Join(Environment.NewLine + "      ", left));
            }));
        }
        yield return ("safe design code: a preference SAFE's file has no place for is kept beside it and goes into SAFE's own table at the Run", () => InFolder(dir =>
        {
            StructuralModel Model() { var m = new StructuralModel { Target = ProgramOptions.Safe, ProgramVersion = "22.7.0" }; ProgramForms.SetCode(m, "slab", "Chinese 2010"); return m; }
            var (file, m) = (Path.Combine(dir, "a.FDB"), Model());
            File.WriteAllText(file, "x");
            ProgramForms.Set(m, Table + "Chinese 2010", new Dictionary<string, string> { ["MinNegRRatio"] = "0.3", ["Gamma0"] = "1.1" });
            SafeKept.Write(m, file);
            Check(SafeKept.Said(m, file).Contains("MinNegRRatio 0.3", StringComparison.Ordinal), "not named: " + SafeKept.Said(m, file));
            var opened = Model();
            SafeKept.Read(opened, file);
            var row = opened.DefinitionTables?.GetValueOrDefault(Table + "Chinese 2010")?.Single() ?? [];
            Check(row.GetValueOrDefault("MinNegRRatio") == "0.3" && !row.ContainsKey("Gamma0"), "read back as " + string.Join(", ", row));
            var put = CsiProMax.Assistant.Sap2000.SapDesignAtRun.SafeItems(opened).Single();
            Check(put is { Field: "MinNegRRatio", Value: "0.3", Key: "" } && put.Table == Table + "Chinese 2010", "goes into the table as " + put);
        }));
        yield return ("safe design code: the form shows each code's own factors, and a new slab, wall or deck starts with the model's first concrete", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var w in new[] { "const firstConcrete = list => program !== \"safe\" && list.includes(\"4000Psi\") ? \"4000Psi\" : list[0];", "cur && cur.material || firstConcrete(concs())", "sv && conc().includes(sv) ? sv : firstConcrete(conc()))}" })
                Check(html.Contains(w, StringComparison.Ordinal), "not in the page: " + w);
            var line = html[html.IndexOf("const safeCodeFactors", StringComparison.Ordinal)..html.IndexOf("const safeFactorsOf", StringComparison.Ordinal)];
            foreach (var code in EdbModel.Safe20Codes)
            {
                var name = code.Aci ? "ACI 318" : code.Code;
                var own = line[line.IndexOf("\"" + name + "\": {", StringComparison.Ordinal)..];
                own = own[..own.IndexOf('}')];
                foreach (var (key, _, value) in code.Factors.Where(f => f.Key.Length > 0))
                    Check(own.Contains($"{key}: {E2kText.Number(value)}", StringComparison.Ordinal), $"{code.Code} {key} is not {value} in the form");
            }
        });
    }
}
