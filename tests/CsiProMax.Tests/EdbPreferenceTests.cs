using System.Globalization;
using System.Text.RegularExpressions;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The design preferences of every code (Design > ... > View/Revise Preferences, Ahmed 2026-12-24), against ETABS 23.2's own saves
/// PR00 to PR28, each with every item of its codes at a value of its own. The saves are beside the big-test folder (CPM_BIG_TEST),
/// which is not in the public repo: the .EDB, the text ETABS wrote of it, and log.txt with what its own tables gave back ("BACK").
/// </summary>
static class EdbPreferenceTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static bool Number(string text, out double d) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out d);

    /// <summary>The same value, as far as ETABS's text and tables show it: they round to six figures, and the text a percentage to a whole one.</summary>
    static bool Same(string a, string b, double percent = 0) => a.Equals(b, StringComparison.OrdinalIgnoreCase)
        || Number(a, out var x) && Number(b, out var y) && Math.Abs(x - y) <= Math.Max(Math.Max(6e-5 * Math.Abs(y), percent), 6e-6);

    /// <summary>The words ETABS's text has that say nothing of the file: the driving forces run into their numbers (P065), the Italian
    /// and Turkish slab factors always the same, and the Canadian ones the .EDB does not hold.</summary>
    static bool Unread(string kind, string code, string word) => Regex.IsMatch(word, @"^[PQ]\d") || kind == "slab" && word is "NTCGAMMAS08" or "NTCGAMMAC08" or "GAMMASHEARTS"
        || kind == "shear_wall" && code == "AS 3600-2018" && word == "DUCTILITY" // always MODERATE there and in its table, whatever the file has (ETABS's saves WD, 2026-12-31)
        || kind == "slab" && code == "CSA A23.3-19" && word.EndsWith("CSA", StringComparison.Ordinal) || kind == "concrete" && code == "CSA A23.3-24" && (word is "SC" or "FRAMETYPE");

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("design overwrites: a Chinese steel's F and Fv and SP 16's Ry change with the units, and AISC's Ry does not", () =>
        {
            var m = new StructuralModel { Target = ProgramOptions.Etabs, Units = new Units { Force = "KN", Length = "M", Temperature = "C" } };
            void Add(string label, string table, params (string, string)[] row) => m.LineAssigns.Add(new LineAssign { Label = label, Story = "Story1", Tables = new() { [table] = [row.ToDictionary(x => x.Item1, x => x.Item2)] } });
            Add("B1", "Steel Frame Design Overwrites - Chinese 2010", ("F", "215000"), ("Fv", "125000"));
            Add("B2", "Steel Frame Design Overwrites - SP 16-13330-2017", ("Ry", "240000"));
            Add("B3", "Steel Frame Design Overwrites - AISC 360-16", ("Ry", "1.1"));
            var o = ModelUnits.Convert(m, new Units { Force = "N", Length = "MM", Temperature = "C" }).LineAssigns.SelectMany(a => a.Tables!.Values.First()[0].Values).ToList();
            Check(o is ["215", "125", "240", "1.1"], string.Join(" ", o));
        });

        yield return ("design preferences: every field of every code's form has its item, once", () =>
        {
            var m = new StructuralModel { Target = "etabs" };
            foreach (var d in ProgramForms.Designs("etabs"))
                foreach (var code in ProgramForms.Codes("etabs", d.Kind))
                {
                    if (code == ProgramForms.CompositeWallCode) continue;
                    ProgramForms.SetCode(m, d.Kind, code);
                    var items = EdbModel.PreferencesOf(m, d.TablePrefix + code).Items;
                    var twice = items.Where(p => p.Key.Length > 0).GroupBy(p => p.Key).Where(g => g.Count() > 1).Select(g => g.Key).Concat(items.GroupBy(p => p.Word).Where(g => g.Count() > 1).Select(g => g.Key)).ToList();
                    var missing = ProgramForms.Fields("etabs", d.TablePrefix + code).Select(f => f.Key).Where(k => k is not ("Damp2" or "Damp3") && !(k == "PMax" && code.StartsWith("SP 63", StringComparison.Ordinal)) && !items.Any(p => p.Key == k)).ToList();
                    Check(twice.Count == 0 && missing.Count == 0, $"{d.TablePrefix}{code}: missing {string.Join(", ", missing)}; twice {string.Join(", ", twice)}");
                }
        });

        yield return ("design preferences: a wall's ductility stands where ETABS reads it for its code, and AS 3600-2018 has three wall types", () =>
        {
            foreach (var (code, at) in new[] { ("ACI 318-19", 27), ("ACI 318-25", 27), ("CSA A233-14", 38), ("CSA A233-19", 37), ("CSA A233-24", 37), ("AS 3600-2018", 85), ("NZS 3101-2006", 85) })
            {
                var m = new StructuralModel { Target = "etabs" };
                ProgramForms.SetCode(m, "shear_wall", code);
                var item = EdbModel.PreferencesOf(m, "Shear Wall Design Preferences - " + code).Items.Single(p => p.Word == "DUCTILITY");
                Check(item.At == at && (code != "AS 3600-2018" || item.Choices is ["MODERATE=Moderately Ductile Wall", ..] and { Length: 3 }), $"{code}: {item.At} {string.Join(", ", item.Choices ?? [])}");
            }
        });

        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var saves = Path.Combine(Path.GetDirectoryName(folder)!, "tonight", "sapsaves26", "results", "PREFS");
        if (!Directory.Exists(saves)) yield break;
        // ETABS 23.2 took a ductility from its own table and saved it at both places (WD, 2026-12-31); written at one alone, ETABS showed the old one.
        yield return ("edb save: a wall's ductility picked in the Engine stands at both places ETABS writes it", () =>
        {
            var done = 0;
            static Value Wall(Value v) => v.Class == "WallPreferences" ? v : v.Items!.Select(x => x.Items is null ? null : Find(x)).First(x => x is not null)!;
            static Value? Find(Value v) => v.Class == "WallPreferences" ? v : v.Items?.Select(Find).FirstOrDefault(x => x is not null);
            static string Of(StructuralModel m, string table, string key) => ProgramForms.Values(m, table).First(v => v.Field.Key == key).Value;
            foreach (var name in new[] { "PR04", "PR09", "PR10", "PR20" })
            {
                var file = Path.Combine(saves, name, name + ".EDB");
                var model = EdbSave.Open(file);
                var table = "Shear Wall Design Preferences - " + ProgramForms.Code(model, "shear_wall");
                var item = EdbModel.PreferencesOf(model, table).Items.SingleOrDefault(p => p.Word == "DUCTILITY");
                if (item is null || item.At == 85) continue;
                var texts = item.Choices!.Select(c => c[(c.IndexOf('=') + 1)..]).ToList();
                var pick = texts.First(t => t != Of(model, table, item.Key));
                ProgramForms.Set(model, table, new Dictionary<string, string> { [item.Key] = pick });
                var output = Path.Combine(Path.GetTempPath(), "cpm-wall-ductility.EDB");
                var r = EdbSave.Save(file, model, output);
                Check(r.Written && r.Refused.Count == 0, $"{table}: " + string.Join(" | ", r.Refused));
                var record = Wall(ProgramModel.Open(output).Section(8));
                Check(Of(EdbSave.Open(output), table, item.Key) == pick && record.Items![item.At].Number == texts.IndexOf(pick) + 1 && record.Items[85].Number == texts.IndexOf(pick) + 1,
                    $"{table}: {record.Items![item.At].Number} {record.Items[85].Number}");
                File.Delete(output);
                done++;
            }
            Check(done > 0, "no save has a wall code with a ductility of its own place");
        });
        foreach (var name in Enumerable.Range(0, 29).Select(i => $"PR{i:00}").Concat(["PR19b", "PR23c", "PR25b", "PR26b", "PR26c"]).Where(n => File.Exists(Path.Combine(saves, n, n + ".EDB"))))
        {
            var file = Path.Combine(saves, name, name);
            yield return ($"edb save: design preferences as ETABS saved {name}: read as its own text and tables say", () => Read(file));
            yield return ($"edb save: design preferences as ETABS saved {name}: every item changed, read back, and put back as it was", () => ChangedAndBack(file, name));
        }

        yield return ("edb save: a composite beam's damping and driving force go with the vibration criterion picked, and every Phi for bending with the one the form has", () =>
        {
            var file = Path.Combine(saves, "PR00", "PR00.EDB");
            var model = EdbSave.Open(file);
            var table = "Composite Beam Design Preferences - " + ProgramForms.Code(model, "composite");
            ProgramForms.Set(model, table, new Dictionary<string, string> { ["Damp2"] = "0.031", ["Criteria"] = "Rythmic", ["phib"] = "0.87" });
            var output = Path.Combine(Path.GetTempPath(), "cpm-pref-criteria.EDB");
            var r = EdbSave.Save(file, model, output);
            Check(r.Written && r.Refused.Count == 0, string.Join(" | ", r.Refused));
            var back = EdbSave.Open(output);
            string Of(StructuralModel m, string key) => ProgramForms.Values(m, table).First(v => v.Field.Key == key).Value;
            Check(Of(back, "Damp2") == "0.031" && Of(back, "Criteria") == "Rythmic" && Of(back, "phib") == "0.87" && ProgramForms.E2kPreferences(back, "composite")["PHI-BCNP"] == "0.87", $"{Of(back, "Damp2")} {Of(back, "Criteria")} {Of(back, "phib")}");
            ProgramForms.Set(back, table, new Dictionary<string, string> { ["Criteria"] = "Running", ["DrivingForce"] = "172" });
            var second = Path.Combine(Path.GetTempPath(), "cpm-pref-running.EDB");
            r = EdbSave.Save(output, back, second);
            Check(r.Written && r.Refused.Count == 0 && Of(EdbSave.Open(second), "DrivingForce") == "172", string.Join(" | ", r.Refused) + Of(EdbSave.Open(second), "DrivingForce"));
            File.Delete(output); File.Delete(second);
        });

        yield return ("edb save: a preference no save shows a place for does not stop the save, and its note says it is not in the file", () =>
        {
            var file = Path.Combine(saves, "PR09", "PR09.EDB");
            var model = EdbSave.Open(file);
            var table = "Concrete Slab Design Preferences - CSA A233-19";
            Check(ProgramForms.Code(model, "slab") == "CSA A233-19", ProgramForms.Code(model, "slab"));
            ProgramForms.Set(model, table, new Dictionary<string, string> { ["PhiSteel"] = "0.8", ["CoverTop"] = "31" });
            var output = Path.Combine(Path.GetTempPath(), "cpm-pref-noplace.EDB");
            var r = EdbSave.Save(file, model, output);
            Check(r.Written && r.Refused.Count == 0 && r.Unproven!.Any(u => u.Contains("PHISTEELCSA 0.8")), string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
            Check(ProgramForms.Values(EdbSave.Open(output), table).First(v => v.Field.Key == "CoverTop").Value == "31", "the cover is written");
            // It goes to ETABS with the text file, by the word ETABS's own text of this save has, and is kept beside the .EDB (2026-12-24).
            Check(ProgramForms.E2kPreferences(model, "slab").GetValueOrDefault("PHISTEELCSA") == "0.8", "PHISTEELCSA is on the text's line");
            var kept = EdbSave.Open(output);
            Check(DesignKept.Read(kept, output).Contains("PhiSteel 0.8") && ProgramForms.Values(kept, table).First(v => v.Field.Key == "PhiSteel").Value == "0.8" && !File.Exists(DesignKept.FileFor(output)), "put back from the file's own Comments and Log");
            // Not shown among the engineer's own comments, kept when those change, and nothing to write when nothing changed.
            Check(!ProjectInformation.Log(kept).Contains("PhiSteel") && ProjectInformation.LogLines(kept).Count(l => l.StartsWith(ProjectInformation.KeptLine, StringComparison.Ordinal)) == 1, "the log as the form shows it: " + ProjectInformation.Log(kept));
            r = EdbSave.Save(output, kept, output);
            Check(!r.Written && r.Refused.Count == 0, "saved again: " + string.Join(" | ", r.Edits.Concat(r.Refused)));
            ProjectInformation.SetLog(kept, ProjectInformation.Log(kept) + "\r\nChecked by the office");
            r = EdbSave.Save(output, kept, output);
            kept = EdbSave.Open(output);
            Check(r.Written && ProjectInformation.Log(kept).EndsWith("Checked by the office", StringComparison.Ordinal) && DesignKept.Read(kept, output).Contains("PhiSteel 0.8"), "after a comment: " + string.Join(" | ", r.Refused));
            File.Delete(output);
        });

        yield return ("edb save: a column overwrite no save shows a place for does not stop the save, and its note names it", () =>
        {
            // ETABS's own table does not keep the crack width factor either (PR12: 1.75355 sent, nothing back).
            const string table = "Concrete Column Overwrites - EN 1992-1-1-2023";
            var file = Path.Combine(saves, "PR12", "PR12.EDB");
            var model = EdbSave.Open(file);
            var column = model.LineAssigns.First(a => model.Line(a.Label)?.Kind == LineKind.Column);
            AssignTables.Set(column, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [new() { ["CrackKw"] = "1.3", ["LLRF"] = "0.8" }] });
            var output = Path.Combine(Path.GetTempPath(), "cpm-overwrite-noplace.EDB");
            var r = EdbSave.Save(file, model, output);
            Check(r.Written && r.Refused.Count == 0 && r.Unproven!.Any(u => u.Contains("CrackKw 1.3")), string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
            Check(EdbSave.Open(output).LineAssigns.First(a => a.Label == column.Label && a.Story == column.Story).Tables!.Any(t => t.Value[0].GetValueOrDefault("LLRF") == "0.8"), "the reduction factor beside it is written");
            var kept = EdbSave.Open(output);
            Check(DesignKept.Read(kept, output).Contains("CrackKw 1.3") && kept.LineAssigns.First(a => a.Label == column.Label && a.Story == column.Story).Tables![table][0] is var back && back["CrackKw"] == "1.3" && back["LLRF"] == "0.8", "put back from the file's own Comments and Log");
            File.Delete(output);
        });

        // As the engineer does it in the Engine: set, saved, opened again, saved again and taken off (Ahmed 2026-12-24).
        var deck = Path.Combine(saves, "..", "PREFSOV", "OV03", "OV03.EDB");
        // The form's b-eff each side (WF, 2026-12-31): typed in ETABS as 700 and 850. Taken off and typed again in the Engine, the file is ETABS's own.
        if (Environment.GetEnvironmentVariable("CPM_ETABS_BEFF") is { Length: > 0 } typed && File.Exists(typed))
            yield return ("edb save: a composite beam's b-eff each side is what ETABS's own form saves", () =>
            {
                var work = Path.Combine(Path.GetTempPath(), "cpm-beff-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(typed, work);
                try
                {
                    string[] items = ["BEffLeftCond", "BEffLeft", "BEffRightCond", "BEffRight"];
                    string Set(params string[] values)
                    {
                        var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                        engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                        var beam = engine.Model.LineAssigns.First(a => a is { Label: "B11" } && a.Tables?.Keys.Any(t => t.StartsWith("Composite Beam Design Overwrites", StringComparison.Ordinal)) == true);
                        var table = beam.Tables!.Keys.First(t => t.StartsWith("Composite Beam Design Overwrites", StringComparison.Ordinal));
                        var row = new Dictionary<string, string>(beam.Tables[table][0]);
                        var was = string.Join("|", items.Select(k => row.GetValueOrDefault(k)));
                        foreach (var (key, value) in items.Zip(values)) if (value.Length == 0) row.Remove(key); else row[key] = value;
                        AssignTables.Set(beam, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [row] });
                        var said = engine.SaveIntoOpenedFile() ?? "";
                        Check(said.StartsWith("Saved", StringComparison.Ordinal) && !said.Contains("BEff"), said);
                        return was;
                    }
                    var read = Set("", "", "", "");
                    Check(read == "User Defined|700|User Defined|850", read);
                    read = Set("User Defined", "700", "User Defined", "850");
                    Check(read == "|||", "taken off: " + read);
                    read = Set("User Defined", "701", "", "");
                    Check(read == "User Defined|700|User Defined|850", "typed again: " + read);
                }
                finally { File.Delete(work); }
            });
        if (File.Exists(deck))
            yield return ("edb save: a composite beam's own slab width, which ETABS's save loses, is there again when the Engine opens the file", () =>
            {
                var work = Path.Combine(Path.GetTempPath(), "cpm-kept-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(deck, work);
                try
                {
                    CsiProMax.Assistant.Etabs.OfflineEtabs Opened()
                    {
                        var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                        engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                        return engine;
                    }
                    static (LineAssign Beam, string Table, Dictionary<string, string> Row) Of(CsiProMax.Assistant.Etabs.OfflineEtabs e)
                    {
                        var beam = e.Model.LineAssigns.First(a => a.Tables?.Keys.Any(t => t.StartsWith("Composite Beam Design Overwrites", StringComparison.Ordinal)) == true);
                        var table = beam.Tables!.Keys.First(t => t.StartsWith("Composite Beam Design Overwrites", StringComparison.Ordinal));
                        return (beam, table, new(beam.Tables[table][0]));
                    }
                    static void Set(CsiProMax.Assistant.Etabs.OfflineEtabs e, string? width)
                    {
                        var (beam, table, row) = Of(e);
                        foreach (var (key, value) in new[] { ("DeckLeftWidthCond", width is null ? null : "User Defined"), ("DeckWidthLeft", width) }) if (value is null) row.Remove(key); else row[key] = value;
                        AssignTables.Set(beam, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [row] });
                    }
                    var engine = Opened();
                    Set(engine, "37.5");
                    var said = engine.SaveIntoOpenedFile() ?? "";
                    Check(said.StartsWith("Saved", StringComparison.Ordinal) && said.Contains("DeckWidthLeft 37.5") && !File.Exists(DesignKept.FileFor(work)), said);
                    engine = Opened();
                    Check(Of(engine).Row.GetValueOrDefault("DeckWidthLeft") == "37.5", "not there after opening: " + string.Join(" ", Of(engine).Row.Select(x => x.Key + "=" + x.Value)));
                    said = engine.SaveIntoOpenedFile() ?? "";
                    Check(said.Contains("already holds the model"), "saved again: " + said);
                    Set(engine, null);
                    said = engine.SaveIntoOpenedFile() ?? "";
                    Check(!Of(Opened()).Row.ContainsKey("DeckWidthLeft"), "taken off: " + said);
                    // The file 0.4.121 to 0.4.125 kept beside the .EDB is read, and goes once its values are in the .EDB (its length unit is the file's own).
                    var frame = Of(engine).Beam.Label + "@" + Of(engine).Beam.Story;
                    File.WriteAllText(DesignKept.FileFor(work), $$$"""[{"Table":"{{{Of(engine).Table}}}","Name":"{{{frame}}}","Values":{"DeckWidthLeft":"41.5"}}]""");
                    engine = Opened();
                    Check(Of(engine).Row.GetValueOrDefault("DeckWidthLeft") == "41.5", "not read from the file beside it");
                    said = engine.SaveIntoOpenedFile() ?? "";
                    Check(!File.Exists(DesignKept.FileFor(work)) && Of(Opened()).Row.GetValueOrDefault("DeckWidthLeft") == "41.5", "moved into the .EDB: " + said);
                }
                finally { File.Delete(work); File.Delete(DesignKept.FileFor(work)); }
            });

        // Items no save had shown, each set through ETABS's own tables and saved by ETABS 23.2 (E6, 2026-12-31): read as ETABS's table gave them back,
        // then taken off and given again in the Engine, which must leave ETABS's own file.
        if (Environment.GetEnvironmentVariable("CPM_ETABS_E6") is { Length: > 0 } e6 && Directory.Exists(e6))
            foreach (var (file, table, name, given) in new[]
            {
                ("E6-EC4-a", "Composite Column Design Overwrites", "C1", "Rolled=No;ConsRebar=Yes;BCurveYY=b;BCurveZZ=d"), ("E6-EC4-b", "Composite Column Design Overwrites", "C1", "Rolled=Yes;ConsRebar=No;BCurveYY=a0;BCurveZZ=c"),
                ("E6-IS-c", "Composite Column Design Overwrites", "C1", "Rolled=No;ConsRebar=Yes;BCurveYY=c;BCurveZZ=a"),
                ("E6-CW-a", "Shear Wall Pier Design Overwrites - AISC 360-22 Composite", "P1", "ProtectedZone=Yes;NonPlanar=No;PNAIter=150;PNAStep=20;ConcModifier1=0.52;ConcModifier2=0.41;NeglectConcTensStiff=No"),
                ("E6-CW-b", "Shear Wall Pier Design Overwrites - AISC 360-22 Composite", "P1", "ProtectedZone=No;NonPlanar=Yes;NeglectConcTensStiff=No"),
                ("E6-CW-c", "Shear Wall Pier Design Overwrites - AISC 360-22 Composite", "P1", "ProtectedZone=No;NonPlanar=No;NeglectConcTensStiff=Yes"),
                ("E6-A19-p", "Shear Wall Pier Design Overwrites", "P1", "SDGrade=Ordinary Wall"), ("E6-A19-q", "Shear Wall Pier Design Overwrites", "P1", "SDGrade=Special Ductile Coupled Wall"),
                ("E6-A25-p", "Shear Wall Pier Design Overwrites", "P1", "SDGrade=Special Structural Wall Precast"), ("E6-EC2-p", "Shear Wall Pier Design Overwrites", "P1", "SDGrade=DC Medium"), ("E6-IS-q", "Shear Wall Pier Design Overwrites", "P1", "SDGrade=Ordinary Wall"), ("E7-IS-p", "Shear Wall Pier Design Overwrites", "P1", "SDGrade=Special Wall"),
                ("E6-A19-s", "Shear Wall Spandrel Design Overwrites", "", "SDGrade=Ordinary Wall"), ("E6-SLAB", "Concrete Slab Design Overwrites", "", "RebarMat=CPM-BAR2"),
                ("E7-PL-form", "Composite Beam Design Overwrites", "B10", "CoverPlate=Yes;PlWidth=165;PlThick=14;PlateFy=310"), ("E7-IS-form", "Composite Beam Design Overwrites", "B1", "LongTermLLRatio=0.37"), // typed in its forms
            })
                yield return ($"edb save: what ETABS's own tables set in {file} is read, and written as ETABS saved it", () =>
                {
                    var etabs = Path.Combine(e6, file + ".EDB");
                    string Temp(string what) => Path.Combine(Path.GetTempPath(), $"cpm-e6-{what}-{Guid.NewGuid():N}.EDB");
                    var (off, again) = (Temp("off"), Temp("again"));
                    var items = given.Split(';').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
                    List<Dictionary<string, string>> Rows(StructuralModel m)
                    {
                        var all = (m.DefinitionTables ?? []).Where(t => t.Key.StartsWith(table, StringComparison.Ordinal)).SelectMany(t => t.Value);
                        var assigned = m.LineAssigns.Select(a => (a.Label, a.Tables)).Concat(m.AreaAssigns.Select(a => (a.Label, a.Tables)))
                            .SelectMany(a => (a.Tables ?? []).Where(t => t.Key.StartsWith(table, StringComparison.Ordinal)).SelectMany(t => t.Value));
                        return [.. all.Concat(assigned)];
                    }
                    List<Dictionary<string, string>> With(StructuralModel m) => [.. Rows(m).Where(r => items.All(i => r.GetValueOrDefault(i.Key) == i.Value))];
                    try
                    {
                        var model = EdbSave.Open(etabs);
                        var rows = With(model);
                        Check(rows.Count > 0, "read: " + string.Join(" | ", Rows(model).Take(4).Select(r => string.Join(" ", r.Select(x => x.Key + "=" + x.Value)))));
                        foreach (var row in rows) foreach (var key in items.Keys) row.Remove(key);
                        var r = EdbSave.Save(etabs, model, off);
                        Check(r.Written && r.Refused.Count == 0, "taken off: " + string.Join(" | ", r.Refused.Concat(r.Edits)));
                        var (own, bare) = (EdbSave.Open(etabs), EdbSave.Open(off));
                        Check(With(bare).Count == 0, "still there");
                        r = EdbSave.Save(off, own, again);
                        Check(r.Written && r.Refused.Count == 0 && !(r.Unproven ?? []).Any(u => items.Keys.Any(u.Contains)), "given again: " + string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
                        var other = ProgramFileDiff.Of(ProgramModel.Open(etabs), ProgramModel.Open(again), new HashSet<int> { 9, 10, 11 }).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}").ToList();
                        Check(other.Count == 0, $"{other.Count} different: " + string.Join(" | ", other.Take(6)));
                    }
                    finally { File.Delete(off); File.Delete(again); }
                });

        // Preferences ETABS's tables did not take, imported from its own text with those words changed or picked in its form, and saved by it (E7, 2026-12-31).
        if (Environment.GetEnvironmentVariable("CPM_ETABS_E6") is { Length: > 0 } e7 && Directory.Exists(e7))
            foreach (var (file, prefix, given, another) in new[]
            {
                ("E7-BS-text", "", "VibLL=17;ConsidFreq=Yes;MinFreq=7;MurrayDamp=Yes;InherDamp=3", "9"), ("E7-IS-text", "", "LongTermLLRatio=23", "9"),
                ("E7-MA-form", "Shear Wall Design Preferences - ACI 530-11 Masonry", "DuctType=Ordinary Reinforced", "Intermediate Reinforced"), ("E7-SH-form", "Concrete Shell Preferences - Eurocode 2-2004", "RebarMaterial=CPM-BAR2", "A615Gr60"),
            })
                yield return ($"edb save: the preferences ETABS saved in {file} are read, and written as ETABS saved them", () =>
                {
                    var etabs = Path.Combine(e7, file + ".EDB");
                    string Temp(string what) => Path.Combine(Path.GetTempPath(), $"cpm-e7-{what}-{Guid.NewGuid():N}.EDB");
                    var (off, again) = (Temp("off"), Temp("again"));
                    var items = given.Split(';').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
                    var own = EdbSave.Open(etabs);
                    var table = prefix.Length > 0 ? prefix : "Composite Beam Design Preferences - " + ProgramForms.Code(own, "composite");
                    string Said(StructuralModel m) => string.Join(";", items.Keys.Select(k => k + "=" + ProgramForms.Values(m, table).FirstOrDefault(v => v.Field.Key == k).Value));
                    try
                    {
                        Check(Said(own) == given, "read: " + Said(own));
                        // The overwrites form starts at the preference (E7-IS-form-as-opened: 23), as a share of the whole.
                        if (file == "E7-IS-text") Check(EdbModel.OverwriteStarts(own, "Composite Beam Design Overwrites - " + ProgramForms.Code(own, "composite")).GetValueOrDefault("LongTermLLRatio") == "0.23", "the overwrites do not start at the preference");
                        var other = EdbSave.Open(etabs);
                        ProgramForms.Set(other, table, items.ToDictionary(x => x.Key, x => x.Value == "Yes" ? "No" : another));
                        var r = EdbSave.Save(etabs, other, off);
                        Check(r.Written && r.Refused.Count == 0 && Said(EdbSave.Open(off)) != given, "changed: " + string.Join(" | ", r.Refused.Concat(r.Edits)));
                        r = EdbSave.Save(off, own, again);
                        Check(r.Written && r.Refused.Count == 0 && (r.Unproven ?? []).Count == 0, "given again: " + string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
                        // The mesh and wall sections ETABS worked out go with any save of the Engine's; the preferences are what is compared.
                        var left = ProgramFileDiff.Of(ProgramModel.Open(etabs), ProgramModel.Open(again), new HashSet<int> { 9, 10, 11 }).Where(d => d.Path.Contains("Preferences")).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}").ToList();
                        Check(left.Count == 0, $"{left.Count} different: " + string.Join(" | ", left.Take(6)));
                    }
                    finally { File.Delete(off); File.Delete(again); }
                });

        // ETABS's form lists Special Structural Wall and its sisters for ACI 318-19, not the Chinese grades its table's description names (2026-12-31).
        var graded = Path.Combine(saves, "..", "PREFS2", "OW03", "OW03.EDB");
        if (File.Exists(graded))
            yield return ("edb save: an ACI 318-19 pier's Seismic Design Grade is one of the code's own, in the .EDB and in the text", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-pier-grade.EDB");
                try
                {
                    var model = EdbSave.Open(graded);
                    var row = model.DefinitionTables!.First(t => t.Key.StartsWith("Shear Wall Pier Design Overwrites", StringComparison.Ordinal)).Value[0];
                    row["SDGrade"] = "Ordinary Wall";
                    var r = EdbSave.Save(graded, model, output);
                    Check(r.Written && r.Refused.Count == 0 && !(r.Unproven ?? []).Any(u => u.Contains("SDGrade")), string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
                    var back = EdbSave.Open(output);
                    Check(back.DefinitionTables!.First(t => t.Key.StartsWith("Shear Wall Pier Design Overwrites", StringComparison.Ordinal)).Value[0].GetValueOrDefault("SDGrade") == "Ordinary Wall", "not read back");
                    Check(Regex.IsMatch(E2kWriter.Write(back, null, []), "PIERDATA .*DUCTILITY +\"ORDINARY\""), "not in the text");
                    row["SDGrade"] = "Grade I";
                    Check(EdbSave.Save(graded, model, output).Refused.Any(x => x.Contains("SDGrade Grade I")), "a Chinese grade is not refused");
                }
                finally { File.Delete(output); }
            });

        var piers = Path.Combine(saves, "..", "PREFSOV", "OV00", "OV00.EDB");
        if (File.Exists(piers))
            yield return ("edb save: a Chinese pier's end column and middle zone have no place in the .EDB and are kept in its Comments and Log", () =>
            {
                const string table = "Shear Wall Pier Design Overwrites - Chinese 2010";
                var model = EdbSave.Open(piers);
                var row = model.DefinitionTables!.First(t => t.Key.StartsWith("Shear Wall Pier Design Overwrites", StringComparison.Ordinal)).Value[0];
                ProgramForms.SetCode(model, "shear_wall", "Chinese 2010");
                model.DefinitionTables![table] = [new() { ["Pier"] = row["Pier"], ["Story"] = row["Story"], ["EndDepth"] = "300", ["EndThick"] = "250", ["MidZoneRebarRatio"] = "0.012", ["LLRF"] = "0.8" }];
                var output = Path.Combine(Path.GetTempPath(), "cpm-pier-endcolumn.EDB");
                var r = EdbSave.Save(piers, model, output);
                Check(r.Written && r.Refused.Count == 0 && r.Unproven!.Any(u => u.Contains("EndDepth")), string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
                StructuralModel Opened() { var m = EdbSave.Open(output); DesignKept.Read(m, output); return m; }
                bool Has(string key, string value) => Opened().DefinitionTables![table].Any(x => x["Pier"] == row["Pier"] && x["Story"] == row["Story"] && x.GetValueOrDefault(key) == value);
                Check(Has("EndDepth", "300") && Has("EndThick", "250") && Has("MidZoneRebarRatio", "0.012") && Has("LLRF", "0.8"), "read back: " + string.Join(" ", Opened().DefinitionTables![table][0].Select(x => x.Key + "=" + x.Value)));
                File.Delete(output);
            });
    }

    static void Read(string file)
    {
        var model = EdbSave.Open(file + ".EDB");
        var text = E2kReader.Read(File.ReadAllText(file + ".e2k"));
        var wrong = new List<string>();
        foreach (var d in ProgramForms.Designs("etabs").Where(d => d.E2kKeyword is not null))
        {
            var (ours, theirs) = (ProgramForms.E2kPreferences(model, d.Kind), ProgramForms.E2kPreferences(text, d.Kind));
            var code = theirs["CODE"];
            foreach (var (word, value) in theirs.Where(w => !Unread(d.Kind, code, w.Key)))
                if (!Same(ours.GetValueOrDefault(word) ?? "nothing", value, word.Contains('%') ? 0.51 : 0)) wrong.Add($"{d.Kind} {code} {word}: ETABS {value}, the Engine {ours.GetValueOrDefault(word) ?? "nothing"}");
            wrong.AddRange(ours.Keys.Where(w => !theirs.ContainsKey(w)).Select(w => $"{d.Kind} {code} {w}: not in ETABS's text"));
            // Its table, for the code the model designs by; lengths are in the model's units there and in metres in the log.
            var table = d.TablePrefix + ProgramForms.Code(model, d.Kind);
            if (File.ReadLines(file[..^Path.GetFileName(file).Length] + "log.txt").LastOrDefault(l => Regex.IsMatch(l, @"\bBACK\d* " + Regex.Escape(table) + ": ")) is not { } line) continue;
            var held = ProgramForms.Values(model, table).ToDictionary(v => v.Field.Key, v => v.Value);
            foreach (var pair in line[(line.IndexOf(table + ": ", StringComparison.Ordinal) + table.Length + 2)..].Split("; ").Select(x => x.Split('=', 2)).Where(x => x.Length == 2 && x[1].Length > 0))
            {
                var mine = held.GetValueOrDefault(pair[0]) ?? "nothing";
                // A word of the form's own list, a bar and a length in metres are laid beside the text above.
                if (!Number(pair[1], out var said) ? mine.Equals(pair[1], StringComparison.OrdinalIgnoreCase) || mine == "nothing" : Same(mine, pair[1]) || Number(mine, out var m) && Math.Abs(m - said * 1000) <= Math.Max(1e-4 * m, 0.006)) continue;
                if (mine.Length == 0 || pair[0] is "WallType" or "TypeOfWalking" or "DrivingForce" or "Damp1" or "Damp2" or "Damp3") continue;
                wrong.Add($"{table} {pair[0]}: ETABS's table {pair[1]}, the Engine's form {mine}");
            }
        }
        Check(wrong.Count == 0, $"{wrong.Count}: " + string.Join(" | ", wrong.Take(12)));
    }

    static void ChangedAndBack(string file, string name)
    {
        var source = file + ".EDB";
        var model = EdbSave.Open(source);
        var was = new Dictionary<string, Dictionary<string, string>>();
        var set = new Dictionary<string, Dictionary<string, string>>();
        foreach (var d in ProgramForms.Designs("etabs"))
        {
            var table = d.TablePrefix + ProgramForms.Code(model, d.Kind);
            var items = EdbModel.PreferencesOf(model, table).Items.Where(p => p.Key.Length > 0).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First());
            var (old, now) = (new Dictionary<string, string>(), new Dictionary<string, string>());
            foreach (var (field, value) in ProgramForms.Values(model, table))
            {
                if (value.Length == 0 || field.Key is "Criteria" or "PMax" or "Damp1" or "Damp2" or "Damp3" or "DrivingForce" || items.GetValueOrDefault(field.Key) is not { } p || p.At < 0) continue;
                var to = p.How switch
                {
                    EdbModel.Pref.Number or EdbModel.Pref.Percent => Number(value, out var n) ? (Math.Round(n * 0.9, 6) + 0.01).ToString(CultureInfo.InvariantCulture) : null,
                    EdbModel.Pref.Whole => Number(value, out var n) ? (n + 1).ToString(CultureInfo.InvariantCulture) : null,
                    EdbModel.Pref.YesNo or EdbModel.Pref.Flag => value == "Yes" ? "No" : "Yes",
                    EdbModel.Pref.Choice => p.Choices!.Select(c => c[(c.IndexOf('=') + 1)..]).FirstOrDefault(c => c != value),
                    EdbModel.Pref.BarPlace => DefineTables.RebarSizes(model).Select(b => b.Name).FirstOrDefault(b => b != value),
                    _ => null,
                };
                if (to is null) continue;
                old[field.Key] = value; now[field.Key] = to;
            }
            was[table] = old; set[table] = now;
        }
        foreach (var (table, values) in set) if (values.Count > 0) ProgramForms.Set(model, table, values);
        var (changed, again) = (Path.Combine(Path.GetTempPath(), $"cpm-pref-{name}-1.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-pref-{name}-2.EDB"));
        var r = EdbSave.Save(source, model, changed);
        Check(r.Written && r.Refused.Count == 0, "changed: " + string.Join(" | ", r.Refused.Take(12)));
        var back = EdbSave.Open(changed);
        var wrong = new List<string>();
        foreach (var (table, values) in set)
            foreach (var (field, value) in ProgramForms.Values(back, table).Where(v => values.ContainsKey(v.Field.Key)))
                if (!Same(value, values[field.Key])) wrong.Add($"{table} {field.Key}: {value}, not {values[field.Key]}");
        Check(wrong.Count == 0, $"{wrong.Count} read back otherwise: " + string.Join(" | ", wrong.Take(12)));
        foreach (var (table, values) in was) if (values.Count > 0) ProgramForms.Set(back, table, values);
        r = EdbSave.Save(changed, back, again);
        Check(r.Written && r.Refused.Count == 0, "put back: " + string.Join(" | ", r.Refused.Take(12)));
        var diffs = ProgramFileDiff.Of(ProgramModel.Open(again), ProgramModel.Open(source), new HashSet<int> { 9, 10, 11 }).Where(d => d.Section == 8 && !d.Path.EndsWith("Guid")
            // LRFD 93's own two Phi, which ETABS writes the right way round with any change of another code's (J01).
            && !(d.Path.Contains("/SteelPreferences") && (d.Path.EndsWith("/60") || d.Path.EndsWith("/62")))
            && !(double.TryParse(d.Ours, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(d.Theirs, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && Math.Abs(a - b) < 1e-9 * Math.Max(1, Math.Abs(b)))).ToList();
        Check(diffs.Count == 0, $"{diffs.Count} not as ETABS had them: " + string.Join(" | ", diffs.Take(8).Select(d => $"{d.Path}: {d.Ours} / {d.Theirs}")));
        File.Delete(changed); File.Delete(again);
    }
}
