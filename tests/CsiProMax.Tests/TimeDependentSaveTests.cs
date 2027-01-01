using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>A concrete's Time Dependent Properties saved into ETABS's and SAFE's own file and read back (Ahmed 2027-01-01: every ETABS form finished,
/// without waiting for the program's own save of each).</summary>
static class TimeDependentSaveTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly (string Code, string Word, Dictionary<string, string> Values)[] Codes =
    [
        ("ACI 209R-92", "ACI209R92", new() { ["RelHumid"] = "60", ["CuringType"] = "Steam", ["FineAgg"] = "45" }),
        ("CEB-FIP 2010", "CEBFIP2010", new() { ["CementType"] = "52.5R", ["LtwtGrade"] = "LC20 to LC80", ["ShrinkStart"] = "3" }),
        ("Eurocode 2-2004", "Eurocode22004", new() { ["CementType"] = "Class S", ["LtwtGrade"] = "LC 16/18 and lower" }),
        ("AS 3600-2009", "AS36002009", new() { ["Environment"] = "Tropical/Near-coastal", ["CreepCoeff"] = "3.5" }),
        ("AS 3600-2018", "AS36002018", new() { ["Environment"] = "Arid" }),
        ("GL2000", "GL2000", new() { ["CementType"] = "User Defined", ["StrDevParam"] = "0.35", ["Correction"] = "0.9" }),
        ("NZS 3101-2006", "NZS31012006", new() { ["CementType"] = "32.5R", ["DeltaF"] = "8" }),
    ];

    public static IEnumerable<(string Name, Action Body)> All()
    {
        var files = new List<(string Name, string File)> { ("SAFE's .FDB", Path.Combine(AppContext.BaseDirectory, "samples", "safe201-analysed-soil.FDB")) };
        // CPM_ETABS_LAYOUT: the saves of ETABS 23.2 the slab layout tests use.
        if (Environment.GetEnvironmentVariable("CPM_ETABS_LAYOUT") is { Length: > 0 } saves && Directory.GetFiles(saves, "*.EDB") is [var first, ..]) files.Add(("ETABS's .EDB", first));
        foreach (var (name, file) in files)
            yield return ($"time dependent: each code of a concrete, its lists, factors and creep analysis are saved into {name} and read back", () =>
            {
                foreach (var (code, word, values) in Codes)
                {
                    var back = Saved(file, m => Set(m, new() { ["TimeType"] = code, ["TimeE"] = "Yes", ["EFact"] = "1.1", ["TimeCreep"] = "Yes", ["CreepFact"] = "1.2", ["TimeShrink"] = "Yes", ["ShrinkFact"] = "1.3", ["CreepType"] = "Dirichlet Series", ["CreepTerms"] = "7" }, code, values));
                    var x = back.Materials.First(c => c.IsConcrete);
                    Check(x.Get("TIMEDEPCONCCODE") == word, $"{code}: the text has {x.Get("TIMEDEPCONCCODE")}");
                    var row = x.Tables!["Concrete Data"][0];
                    Check(string.Join(" ", new[] { "TimeType", "TimeE", "EFact", "TimeCreep", "CreepFact", "TimeShrink", "ShrinkFact", "CreepType", "CreepTerms" }.Select(k => row.GetValueOrDefault(k))) == code + " Yes 1.1 Yes 1.2 Yes 1.3 Dirichlet Series 7", $"{code}: read back {string.Join(", ", row)}");
                    var own = x.Tables["Time Dependence - " + code][0];
                    foreach (var (k, v) in values) Check(own.GetValueOrDefault(k) == v, $"{code}: {k} read back {own.GetValueOrDefault(k)}, not {v}");
                }
            });
        yield return ("time dependent: items unticked again and the code back at CEB-FIP 90 are saved too, and a list's unknown word is refused by name", () =>
        {
            var file = files[0].File;
            var middle = Path.Combine(Path.GetTempPath(), $"cpm-time-{Guid.NewGuid():N}.FDB");
            try
            {
                Saved(file, m => Set(m, new() { ["TimeType"] = "GL2000", ["TimeE"] = "Yes", ["TimeCreep"] = "No", ["TimeShrink"] = "No" }, "GL2000", []), middle);
                var back = Saved(middle, m => Set(m, new() { ["TimeType"] = "CEB-FIP 90", ["TimeE"] = "No" }, "CEB-FIP 90", []));
                var x = back.Materials.First(c => c.IsConcrete);
                Check(x.Get("TIMEDEPCONCCODE") == "CEBFIP90" && x.Tables?.GetValueOrDefault("Concrete Data")?[0].ContainsKey("TimeE") != true, "the code or a tick stayed");
            }
            finally { File.Delete(middle); }
            var bad = EdbSave.Open(file);
            Set(bad, new() { ["TimeType"] = "GL2000" }, "GL2000", new() { ["CementType"] = "Type IX" });
            var output = Path.Combine(Path.GetTempPath(), $"cpm-time-{Guid.NewGuid():N}.FDB");
            try { var r = EdbSave.Save(file, bad, output); Check(r.Refused.Any(w => w.Contains("GL2000", StringComparison.Ordinal)), "an unknown word was not refused: " + string.Join("; ", r.Refused)); }
            finally { File.Delete(output); }
        });
        // CPM_ETABS_TIME: a folder with TD1.EDB, ETABS 23.2's own save of one concrete of each code (2027-01-01).
        if (Environment.GetEnvironmentVariable("CPM_ETABS_TIME") is { Length: > 0 } own)
            yield return ("time dependent: ETABS's own save of each code is read as ETABS's tables and its text file say, and the same user curves written elsewhere are the same records", () =>
            {
                var file = Path.Combine(own, "TD1.EDB");
                var m = EdbSave.Open(file);
                var text = E2kReader.ReadFile(Path.Combine(own, "TD1.e2k"));
                string Row(string name, string table, params string[] keys) => m.Materials.First(x => x.Name == name).Tables?.GetValueOrDefault(table) is { } rows ? string.Join(" / ", rows.Select(r => string.Join(" ", keys.Select(k => r.GetValueOrDefault(k) ?? "-")))) : "none";
                void Same(string got, string want) => Check(got == want, $"read {got}, ETABS has {want}");
                foreach (var x in text.Materials.Where(x => x.Name.StartsWith("TD-", StringComparison.Ordinal))) Same(x.Name + " " + m.Materials.First(y => y.Name == x.Name).Get("TIMEDEPCONCCODE"), x.Name + " " + x.Get("TIMEDEPCONCCODE"));
                string[] main = ["TimeType", "TimeE", "EFact", "TimeCreep", "CreepFact", "TimeShrink", "ShrinkFact", "CreepType", "CreepTerms"];
                Same(Row("TD-ACI", "Concrete Data", main), "ACI 209R-92 Yes 1.1 - - - - - -");
                Same(Row("TD-CEB", "Concrete Data", main), "CEB-FIP 2010 - - Yes 1.2 - - Dirichlet Series 7");
                Same(Row("TD-EC2", "Concrete Data", main), "Eurocode 2-2004 - - - - Yes 1.3 - -");
                foreach (var (n, code) in new[] { ("TD-GL", "GL2000"), ("TD-AS", "AS 3600-2018"), ("TD-NZS", "NZS 3101-2006"), ("TD-USR", "User"), ("TD-AS9", "AS 3600-2009") }) Same(Row(n, "Concrete Data", main), code + " Yes 1.4 Yes 1.5 Yes 1.6 - -");
                Same(Row("TD-ACI", "Time Dependence - ACI 209R-92", "CuringType"), "Steam");
                Same(Row("TD-CEB", "Time Dependence - CEB-FIP 2010", "CementType", "LtwtGrade"), "52.5R LC20 to LC80");
                Same(Row("TD-EC2", "Time Dependence - Eurocode 2-2004", "CementType"), "Class S");
                Same(Row("TD-GL", "Time Dependence - GL2000", "CementType", "StrDevParam", "Correction"), "User Defined 0.35 0.9");
                Same(Row("TD-AS", "Time Dependence - AS 3600-2018", "Environment"), "Arid");
                Same(Row("TD-AS9", "Time Dependence - AS 3600-2009", "Environment"), "Tropical/Near-coastal");
                Same(Row("TD-NZS", "Time Dependence - NZS 3101-2006", "CementType"), "32.5R");
                string[][] user = [["Age", "Multiplier"], ["A", "B", "Ho", "AgeAtLoad", "Days", "CreepCoeff"], ["A", "B", "Ho", "Age", "ShrinkStrn"]];
                string Curves(string n) => Row(n, "Time Dependence - User Stiffness", user[0]) + " | " + Row(n, "Time Dependence - User Creep", user[1]) + " | " + Row(n, "Time Dependence - User Shrinkage", user[2]);
                Same(Curves("TD-USR"), "28 1 / 90 1.15 | 1.1 1.2 150 7 0 0 / 1.1 1.2 150 7 100 1.5 | 1.3 1.4 200 0 0 / 1.3 1.4 200 100 0.0002");
                // The text file made from the .EDB has ETABS's own lines of them, and opens with the same form values.
                var left = new List<string>();
                var made = E2kReader.Read(E2kWriter.Write(m, null, left));
                foreach (var s in new[] { made, text }) Same(s.Materials.First(x => x.Name == "TD-CEB").Tables!["Concrete Data"][0] is var r ? r.GetValueOrDefault("LtWtConc") + " " + r.GetValueOrDefault("LtWtFact") : "", "Yes 0.85");
                static string TimeLines(StructuralModel s, string n) => string.Join("\n", s.Materials.First(x => x.Name == n).Lines.Where(l => l.Any(w => w.StartsWith("TIMEDEP", StringComparison.Ordinal) || w.StartsWith("CONCRETES", StringComparison.Ordinal) || w.StartsWith("CONCRETEC", StringComparison.Ordinal))).Select(l => string.Join(" ", l)));
                foreach (var x in text.Materials.Where(x => x.Name.StartsWith("TD-", StringComparison.Ordinal))) Same(TimeLines(made, x.Name), TimeLines(text, x.Name));
                Check(!left.Any(l => l.Contains("TD-", StringComparison.Ordinal)), "left out: " + string.Join("; ", left));
                Same(string.Join(" ", made.Materials.First(x => x.Name == "TD-USR").Tables!["Time Dependence - User Creep"].SelectMany(r => r.Values)), "1.1 1.2 150 7 0 0 1.1 1.2 150 7 100 1.5");
                var all = E2kReader.Read(E2kWriter.Write(EdbSave.Open(Path.Combine(own, "TD1-aci-all.EDB")), null, left));
                Check(!left.Any(l => l.Contains("TD-", StringComparison.Ordinal)), "left out: " + string.Join("; ", left));
                Same(TimeLines(all, "TD-ACI"), TimeLines(E2kReader.ReadFile(Path.Combine(own, "TD1-aci-all.e2k")), "TD-ACI"));
                // TD2: the other words of the lists, and every value of ACI 209R-92 and the two CEB-FIP codes changed.
                var second = EdbSave.Open(Path.Combine(own, "TD2.EDB"));
                var (ours, theirs) = (E2kReader.Read(E2kWriter.Write(second, null, left)), E2kReader.ReadFile(Path.Combine(own, "TD2.e2k")));
                foreach (var x in theirs.Materials.Where(x => x.Name.StartsWith("T", StringComparison.Ordinal) && x.Name.Contains('-'))) Same(TimeLines(ours, x.Name), TimeLines(theirs, x.Name));
                Check(!left.Any(l => l.Contains("T2-", StringComparison.Ordinal)), "left out: " + string.Join("; ", left));
                // The same curves given to another concrete, which has none: what is written is what ETABS wrote for TD-USR.
                var tables = m.Materials.First(x => x.Name == "TD-USR").Tables!.ToDictionary(t => t.Key, t => t.Value);
                m = Saved(file, y => { var c = y.Materials.First(x => x.Name == "TD-AS"); PropertyDefs.SetMaterial(y, c.Name, c.Name, "Concrete", c.Get("GRADE"), new Dictionary<string, double> { ["FC"] = c.Number("FC")!.Value, ["E"] = c.Number("E")!.Value, ["U"] = c.Number("U")!.Value }, null, tables); }, Path.Combine(Path.GetTempPath(), "cpm-time-user.EDB"));
                Same(Curves("TD-AS") + Row("TD-AS", "Concrete Data", main), Curves("TD-USR") + Row("TD-USR", "Concrete Data", main));
                var back = ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(Path.Combine(Path.GetTempPath(), "cpm-time-user.EDB"))));
                Value User(string n) => back.Section(2).Field("Materials")!.Items!.First(x => x.Field("Name")?.Text == n).Field("Concrete")!.Field("User")!;
                Same(Text(User("TD-AS")), Text(User("TD-USR")));
                File.Delete(Path.Combine(Path.GetTempPath(), "cpm-time-user.EDB"));
            });
    }

    /// <summary>A record as text, every number, class and format in it.</summary>
    static string Text(Value v) => $"{v.Kind} {v.Class} {v.Format} {v.Number} {(v.Kind == RecordLayouts.Kind.Double ? v.Double : 0)} ({string.Join(",", (v.Items ?? []).Select(Text))})";

    static void Set(StructuralModel m, Dictionary<string, string> row, string code, Dictionary<string, string> values)
    {
        var c = m.Materials.First(x => x.IsConcrete);
        PropertyDefs.SetMaterial(m, c.Name, c.Name, "Concrete", c.Get("GRADE"), new Dictionary<string, double> { ["FC"] = c.Number("FC")!.Value, ["E"] = c.Number("E")!.Value, ["U"] = c.Number("U")!.Value, ["A"] = c.Number("A")!.Value, ["WEIGHTPERVOLUME"] = c.Number("WEIGHTPERVOLUME")!.Value },
            null, new Dictionary<string, List<Dictionary<string, string>>> { ["Concrete Data"] = [row], ["Time Dependence - " + code] = values.Count > 0 ? [values] : [] });
    }

    static StructuralModel Saved(string file, Action<StructuralModel> change, string? keep = null)
    {
        var m = EdbSave.Open(file);
        change(m);
        var output = keep ?? Path.Combine(Path.GetTempPath(), $"cpm-time-{Guid.NewGuid():N}{Path.GetExtension(file)}");
        try
        {
            var r = EdbSave.Save(file, m, output);
            Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join("; ", r.Refused));
            return EdbSave.Open(output);
        }
        finally { if (keep is null) File.Delete(output); }
    }
}
