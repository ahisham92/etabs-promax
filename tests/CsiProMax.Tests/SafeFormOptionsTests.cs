using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.F2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The options SAFE has that the Engine lacked (Ahmed 2026-12-30, "I see much options can be added"), each set as its form
/// sets it, saved into SAFE 20.1's own file and read back, and carried by the .f2k: slab design overwrites, a strip's user
/// covers, a tendon's assignments, a hyperstatic case on any linear static case, its support and its new name.
/// </summary>
static class SafeFormOptionsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe form options: slab overwrites, strip covers, tendon assignments and hyperstatic cases save into the .FDB and the .f2k", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-options-").FullName;
            try
            {
                var work = Path.Combine(folder, "S.FDB");
                using (var from = typeof(EdbSave).Assembly.GetManifestResourceStream("blank-safe.fdb")!) using (var to = File.Create(work)) from.CopyTo(to);
                OfflineEtabs Open() => new((ProgramModelOpen.ReadItself(work) ?? throw new Exception("the .FDB is not read by CSI ProMax itself")).Model);
                var link = Open();
                void Do(string tool, string json) => HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link);
                void Save(string what)
                {
                    var said = link.SaveIntoOpenedFile() ?? "";
                    Check(said.StartsWith("Saved", StringComparison.Ordinal), $"{what}: {said}");
                    link = Open();
                }
                var story = link.Model.Stories[^1].Name;
                Do("add_concrete", """{"name":"CPM-C","fc":4,"elastic_modulus":3600,"unit_weight":0.0000868}""");
                Do("define_material_data", """{"name":"CPM-T","type":"Tendon","values":{"WEIGHTPERVOLUME":0.000283,"E":28500,"FY":245,"FU":270}}""");
                Do("define_shell_type", """{"name":"CPM-S","kind":"slab","material":"CPM-C","thickness":10}""");
                Do("add_slabs", $$"""{"outlines":[[[0,0],[600,0],[600,600],[0,600]]],"section":"CPM-S","stories":["{{story}}"]}""");
                Do("define_tendon_section", """{"name":"CPM-TS","material":"CPM-T","strand_area":0.153}""");
                Do("define_load_pattern", """{"name":"CPM-PF","type":"Prestress-Final"}""");
                Do("define_load_pattern", """{"name":"CPM-PI","type":"Prestress-Transfer"}""");
                Do("draw_tendon", $$"""{"name":"CPM-T1","story":"{{story}}","points":[[0,300],[600,300]],"spans":[{"length":0,"depth_left":5,"depth_low":8,"depth_right":5}],"section":"CPM-TS","strands":2}""");
                Do("define_strip", $$"""{"name":"CPM-DS","story":"{{story}}","layer":"A","points":[[0,300],[600,300]],"width_left":60,"width_right":60}""");
                Do("define_load_case", """{"name":"CPM-LC","type":"Linear Static","loads":[{"pattern":"Dead","factor":1}]}""");
                Do("define_hyperstatic_case", """{"name":"CPM-NOW","base_case":"CPM-LC"}"""); // its base is new in the same save
                // A steel channel is made on a copy of a concrete column, whatever section is last in the file.
                Do("define_material_data", """{"name":"CPM-ST","type":"Steel","values":{"WEIGHTPERVOLUME":0.000283,"E":29000,"FY":50,"FU":65}}""");
                Do("define_frame_shape", """{"name":"CPM-CH","shape":"Steel Channel","material":"CPM-ST","dims":{"D":12,"B":3,"TF":0.5,"TW":0.3}}""");
                Save("a slab, a tendon, a strip and a case");
                Check(link.Model.LoadCases.Exists(c => c.Name == "CPM-NOW" && AnalysisDefs.CaseType(c) == "Hyperstatic"), "a hyperstatic case on a base made in the same save is not in the file");
                Do("define_hyperstatic_case", """{"name":"CPM-NOW","delete":true}""");

                // Assign > Tendon and Tendon Loads: what a form does not hold stays.
                Do("draw_tendon", """{"name":"CPM-T1","strands":4,"layer":"B","jacking":{"transfer_pattern":"CPM-PI","final_pattern":"CPM-PF","stress":200000,"end":"I"}}""");
                Do("define_strip", """{"name":"CPM-DS","points":[[0,300],[600,300]],"width_left":60,"width_right":60,"cover_type":"User Specified","cover_top":1.25,"cover_bottom":1.5}""");
                Do("define_hyperstatic_case", """{"name":"CPM-H0","base_case":"CPM-LC","support":"Restraints","scale":1}""");
                var slab = link.Model.AreaAssigns.First(a => link.Model.Area(a.Label)!.Kind == AreaKind.Floor);
                Do("assign_shell_data", $$"""{"objects":["{{slab.Label}}@{{story}}"],"tables":{"{{ProgramForms.SlabOverwrites}}":[{"DoDesign":"No","CoverType":"User Specified","Dir1TopCov":"1","Dir1BotCov":"1.1","Dir2TopCov":"1.2","Dir2BotCov":"1.3"}]} }""");
                Save("the options");
                Do("define_hyperstatic_case", """{"name":"CPM-HYP","was":"CPM-H0","base_case":"CPM-LC"}""");
                Save("the hyperstatic case's new name");

                void Has(StructuralModel m, string where)
                {
                    var t = SlabDefs.Tendons(m).Single(x => x.Name == "CPM-T1");
                    Check(t.Strands == 4 && t.Layer == "B" && t.Jack is { End: "I", Stress: > 199999 and < 200001 }, $"{where}: the tendon has {t.Strands} strands on layer {t.Layer}, jacked from {t.Jack?.End} at {t.Jack?.Stress}");
                    var s = SlabDefs.Strips(m).Single(x => x.Name == "CPM-DS");
                    Check(s.Covers is { } c && Math.Abs(c.Top - 1.25) < 1e-6 && Math.Abs(c.Bottom - 1.5) < 1e-6, $"{where}: the strip's covers are {s.Covers}");
                    var h = m.LoadCases.Single(x => AnalysisDefs.CaseType(x) == "Hyperstatic").Lines[0];
                    Check(m.LoadCases.Exists(x => x.Name == "CPM-HYP") && E2kText.Value(h, "HYPERSTATICCASE") == "CPM-LC" && E2kText.Value(h, "HYPERSTATICSUPPORT") == "Restraints", $"{where}: the hyperstatic case is {string.Join(" ", h)}");
                    var row = m.AreaAssigns.Select(a => a.Tables?.GetValueOrDefault(ProgramForms.SlabOverwrites)?.FirstOrDefault()).Single(r => r?.GetValueOrDefault("CoverType") == "User Specified")!;
                    Check(row.GetValueOrDefault("DoDesign") == "No" && row.GetValueOrDefault("CoverType") == "User Specified" && double.Parse(row["Dir2BotCov"], System.Globalization.CultureInfo.InvariantCulture) is > 1.2999 and < 1.3001,
                        $"{where}: the slab's overwrites are {string.Join(", ", row)}");
                }
                Has(link.Model, ".FDB");
                var text = F2kWriter.Write(link.Model).Text;
                var again = F2kReader.Read(text).Model;
                Has(again, ".f2k");

                // Changed in the model read from SAFE's own text: the change reaches the text, not only the first write.
                again.AreaAssigns.Select(a => a.Tables?.GetValueOrDefault(ProgramForms.SlabOverwrites)?.FirstOrDefault()).Single(r => r?.GetValueOrDefault("CoverType") == "User Specified")!["Dir1TopCov"] = "2";
                Check(F2kWriter.Write(again).Text.Contains("\"Dir 1 Top Cover\"=2 ", StringComparison.Ordinal), ".f2k: a slab overwrite changed after it was read is not written");
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("safe form options: a load case deleted while its pattern stays is not back in the .f2k", () =>
        {
            var file = Path.Combine(SourceText.Root(), "tests", "CsiProMax.Tests", "samples", "safe-PT-SL-v23.f2k");
            var m = F2kReader.Read(File.ReadAllText(file)).Model;
            Check(m.LoadCases.RemoveAll(c => c.Name == "Dead") == 1 && m.LoadPatterns.Exists(p => p.Name == "Dead"), "the sample has no case Dead");
            var back = F2kReader.Read(F2kWriter.Write(m).Text).Model;
            Check(!back.LoadCases.Exists(c => c.Name == "Dead") && back.LoadCases.Exists(c => c.Name == "Live") && back.LoadPatterns.Exists(p => p.Name == "Dead"), "the cases read back: " + string.Join(", ", back.LoadCases.Select(c => c.Name)));
        });

        yield return ("safe form options: OK on a material nobody changed keeps every digit of its values", () =>
        {
            var m = new StructuralModel { Target = ProgramOptions.Safe };
            var made = PropertyDefs.SetMaterial(m, "CPM-C", null, "Concrete", null, new Dictionary<string, double> { ["E"] = 3604.9965325918, ["WEIGHTPERVOLUME"] = 0.0000868055555555556, ["FC"] = 4 });
            var before = string.Join("|", made.Get("E"), made.Get("WEIGHTPERVOLUME"), made.Get("FC"));
            PropertyDefs.SetMaterial(m, "CPM-C", "CPM-C", "Concrete", null, new Dictionary<string, double> { ["E"] = 3604.99653259, ["WEIGHTPERVOLUME"] = 0.0000868055555556, ["FC"] = 4 });
            var now = m.Materials.Single(x => x.Name == "CPM-C");
            var after = string.Join("|", now.Get("E"), now.Get("WEIGHTPERVOLUME"), now.Get("FC"));
            Check(before == after, $"was {before}, is {after}");
        });

        yield return ("safe form options: OK in a property form leaves one list open, not the old one under the new", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("while (i >= 0 && all[i].pressing) i--;", StringComparison.Ordinal) && html.Contains("again = () => { closeList(); hmShellSections(kind); }", StringComparison.Ordinal), "the list is not closed by closeList");
            Check(!html.Contains("again = () => { const x = document.querySelector(\".dlg:last-of-type\")", StringComparison.Ordinal), "a list closes whichever form is on top");
        });

        yield return ("safe form options: the page has SAFE's File menu, tendon assignments, overwrite resets and the Automatic Tabular Output after a run", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var w in new[] { "\"m:safeTendon:props\"", "\"m:safeTendon:profile\"", "\"m:safeTendon:jack\"", "\"m:safeTendon:loss\"", "\"m:safeReset:strips\"", "\"m:safeReset:fem\"", "SAFE Database Tables in Excel...", "const safeShapeSpec", "define_hyperstatic_case" })
                Check(html.Contains(w, StringComparison.Ordinal), "missing: " + w);
            var write = html.IndexOf("async function etnAutoTabWrite()", StringComparison.Ordinal);
            Check(write > 0 && html.Substring(write, 300).Contains("program !== \"etabs\" && program !== \"safe\"", StringComparison.Ordinal), "the Automatic Tabular Output is written for ETABS only"); // ETABS itself
        });
    }
}
