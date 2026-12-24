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
        || kind == "slab" && code == "CSA A23.3-19" && word.EndsWith("CSA", StringComparison.Ordinal) || kind == "concrete" && code == "CSA A23.3-24" && (word is "SC" or "FRAMETYPE");

    public static IEnumerable<(string, Action)> All()
    {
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

        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var saves = Path.Combine(Path.GetDirectoryName(folder)!, "tonight", "sapsaves26", "results", "PREFS");
        if (!Directory.Exists(saves)) yield break;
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
            Check(r.Written && r.Refused.Count == 0 && r.Unproven!.Any(u => u.Contains("PhiSteel 0.8")), string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
            Check(ProgramForms.Values(EdbSave.Open(output), table).First(v => v.Field.Key == "CoverTop").Value == "31", "the cover is written");
            File.Delete(output);
        });

        yield return ("edb save: the Chinese code's column overwrites no save shows a place for do not stop the save, and its note names them", () =>
        {
            const string table = "Concrete Column Overwrites - Chinese 2010";
            var file = Path.Combine(saves, "PR11", "PR11.EDB");
            var model = EdbSave.Open(file);
            ProgramForms.SetCode(model, "concrete", "Chinese 2010");
            var column = model.LineAssigns.First(a => model.Line(a.Label)?.Kind == LineKind.Column);
            AssignTables.Set(column, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [new() { ["MMFTop"] = "1.3", ["LLRF"] = "0.8" }] });
            var output = Path.Combine(Path.GetTempPath(), "cpm-overwrite-noplace.EDB");
            var r = EdbSave.Save(file, model, output);
            Check(r.Written && r.Refused.Count == 0 && r.Unproven!.Any(u => u.Contains("MMFTop 1.3")), string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
            Check(EdbSave.Open(output).LineAssigns.First(a => a.Label == column.Label && a.Story == column.Story).Tables!.Any(t => t.Value[0].GetValueOrDefault("LLRF") == "0.8"), "the reduction factor beside it is written");
            File.Delete(output);
        });

        var piers = Path.Combine(saves, "..", "PREFSOV", "OV00", "OV00.EDB");
        if (File.Exists(piers))
            yield return ("edb save: the Chinese code's pier overwrites no save shows a place for do not stop the save, and its note names them", () =>
            {
                const string table = "Shear Wall Pier Design Overwrites - Chinese 2010";
                var model = EdbSave.Open(piers);
                var row = model.DefinitionTables!.First(t => t.Key.StartsWith("Shear Wall Pier Design Overwrites", StringComparison.Ordinal)).Value[0];
                ProgramForms.SetCode(model, "shear_wall", "Chinese 2010");
                model.DefinitionTables![table] = [new() { ["Pier"] = row["Pier"], ["Story"] = row["Story"], ["MMF"] = "1.2", ["LLRF"] = "0.8" }];
                var output = Path.Combine(Path.GetTempPath(), "cpm-pier-noplace.EDB");
                var r = EdbSave.Save(piers, model, output);
                Check(r.Written && r.Refused.Count == 0 && r.Unproven!.Any(u => u.Contains("MMF 1.2")), string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
                Check(EdbSave.Open(output).DefinitionTables![table].Any(x => x["Pier"] == row["Pier"] && x["Story"] == row["Story"] && x.GetValueOrDefault("LLRF") == "0.8"), "the reduction factor beside it is written");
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
                if (mine.Length == 0 || pair[0] is "TypeOfWalking" or "DrivingForce" or "Damp1" or "Damp2" or "Damp3") continue;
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
