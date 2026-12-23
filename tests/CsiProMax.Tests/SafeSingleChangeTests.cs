using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// One change to a combination, a point spring or the order of the load patterns a SAFE file already has, saved into the .FDB by
/// itself (the 59 such changes refused on Ahmed's SAFE 22.7 file and Ehab's RC-PN, 2026-12-23). Run on the SAFE 20.1 file a
/// new model starts from; on a SAFE 22.7 file too when CPM_SAFE22_FDB names one.
/// </summary>
static class SafeSingleChangeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Text(IEnumerable<List<string>> lines) => string.Join(" / ", lines.Select(l => string.Join(" ", l)));

    static void OnFile(string start, bool new227)
    {
        var folder = Directory.CreateTempSubdirectory("cpm-single-").FullName;
        try
        {
            var work = Path.Combine(folder, "S.FDB");
            File.Copy(start, work);
            File.SetAttributes(work, FileAttributes.Normal);
            OfflineEtabs Open() => new((ProgramModelOpen.ReadItself(work) ?? throw new Exception("the .FDB is not read by CSI ProMax itself")).Model);
            var link = Open();
            void Do(string tool, string json) => HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link);
            string Save(string what)
            {
                var said = link.SaveIntoOpenedFile() ?? "";
                Check(said.StartsWith("Saved", StringComparison.Ordinal), $"{what}: {said}");
                link = Open();
                return said;
            }
            LoadCombo Combo(string name) => link.Model.Combos.Find(c => c.Name == name) ?? throw new Exception($"{name} is not in the file");
            List<Value> Record(string name) => ProgramModel.Open(ProgramFile.Read(work)).Section(6).Items![5].Items!.Find(c => c.Items![0].Text == name)!.Items!;

            Do("define_load_pattern", """{"name":"CPM-A","type":"Live","self_weight":0}""");
            Do("define_load_pattern", """{"name":"CPM-B","type":"Super Dead","self_weight":0}""");
            Save("two patterns");
            Do("define_combination", """{"name":"CPM-C1","type":"Linear Add","cases":[{"case":"CPM-A","factor":1.4}]}""");
            Do("define_combination", """{"name":"CPM-C2","type":"Linear Add","cases":[{"case":"CPM-A","factor":1.2},{"case":"CPM-B","factor":1.6}]}""");
            Do("define_spring", """{"kind":"point","name":"CPM-P","values":{"UX":0,"UY":0,"UZ":5,"RX":0,"RY":0,"RZ":0},"extras":{}}""");
            Save("two combinations and a point spring");
            var formats = ProgramModel.Open(ProgramFile.Read(work)).Section(6).Items![5].Items!.Select(c => c.Format).Distinct().ToList();
            Check(formats.SequenceEqual([new227 ? 9 : 8]), $"combinations of record formats {string.Join(", ", formats)}");

            var guid = Record("CPM-C2")[1].Text;
            Do("define_combination", """{"name":"CPM-C2","was":"CPM-C2","type":"Range Add","cases":[{"case":"CPM-B","factor":1.5},{"case":"CPM-C1","factor":1}],"notes":"CPM note"}""");
            var changed = Save("a combination's type, loads and notes");
            Check(changed.Contains("Not proven", StringComparison.Ordinal), changed);
            Check(Text(Combo("CPM-C2").Lines) is var c2 && c2.Contains("\"Range Add\"") && c2.Contains("LOADCASE \"CPM-B\" SF 1.5") && c2.Contains("LOADCOMBO \"CPM-C1\" SF 1") && !c2.Contains("CPM-A") && c2.Contains("CPM note"), "CPM-C2 reads " + Text(Combo("CPM-C2").Lines));
            Check(Record("CPM-C2")[1].Text == guid, "it is another combination");

            // The case of each pattern still loads its own pattern, wherever the pattern stands.
            Do("define_load_pattern", """{"name":"CPM-B","was":"CPM-B","type":"Super Dead","self_weight":0,"position":0}""");
            Save("a pattern put first");
            Check(link.Model.LoadPatterns[0].Name == "CPM-B", "the first pattern is " + link.Model.LoadPatterns[0].Name);
            foreach (var c in link.Model.LoadCases.Where(c => link.Model.LoadPatterns.Exists(p => p.Name == c.Name)))
                Check(Text(c.Lines).Contains($"LOADPAT \"{c.Name}\""), $"case {c.Name} loads {Text(c.Lines)}");

            Do("define_spring", """{"kind":"point","name":"CPM-P","was":"CPM-P","values":{"UX":0,"UY":0,"UZ":7,"RX":0,"RY":0,"RZ":0},"extras":{"NonlinOpt":"Compression Only","Color":"Yellow","Notes":"pile"}}""");
            Save("a point spring's stiffness, option, colour and notes");
            var spring = link.Model.DefinitionTables![StructureExtras.SpringTable("point")].Find(r => r["Name"] == "CPM-P")!;
            Check(spring["NonlinOpt"] == "Compression Only" && spring["Color"] == "Yellow" && spring["Notes"] == "pile", string.Join(", ", spring));
            Check(PropertyDefs.Springs(link.Model).Find(s => s.Name == "CPM-P")!.Values["UZ"] is > 6.999 and < 7.001, "its stiffness is not the new one");
            Do("define_spring", """{"kind":"point","name":"CPM-P","was":"CPM-P","values":{"UX":0,"UY":0,"UZ":7,"RX":0,"RY":0,"RZ":0},"extras":{"NonlinOpt":"None","Color":"Yellow","Notes":""}}""");
            Save("the option and notes taken off");
            spring = link.Model.DefinitionTables![StructureExtras.SpringTable("point")].Find(r => r["Name"] == "CPM-P")!;
            Check(!spring.ContainsKey("NonlinOpt") && !spring.ContainsKey("Notes"), string.Join(", ", spring));

            // Made a default design combination: SAFE's own list, which its text leaves out, has it.
            Do("define_combination", """{"name":"CPM-C1","was":"CPM-C1","type":"Linear Add","cases":[{"case":"CPM-A","factor":1.4}],"auto":true}""");
            Save("a default design combination");
            Check(Record("CPM-C1")[new227 ? 48 : 53].Number == 1, "it is not marked");
            Check((link.SaveIntoOpenedFile() ?? "").StartsWith("Saved", StringComparison.Ordinal) == false, "a second save writes something again");
        }
        finally { Directory.Delete(folder, true); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe single: a combination, a point spring and the order of the patterns changed in SAFE 20.1's file", () =>
        {
            var start = Path.Combine(Path.GetTempPath(), $"cpm-single-{Guid.NewGuid():N}.FDB");
            try
            {
                using (var from = typeof(EdbSave).Assembly.GetManifestResourceStream("blank-safe.fdb")!) using (var to = File.Create(start)) from.CopyTo(to);
                OnFile(start, false);
            }
            finally { File.Delete(start); }
        });
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is not { Length: > 0 } path || !File.Exists(path)) yield break;
        yield return ("safe22 single: the same in a SAFE 22.7 file, whose combinations keep their record format", () => OnFile(path, true));
    }
}
