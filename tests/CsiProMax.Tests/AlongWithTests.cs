using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Changes that were refused with what to do first, and that now do it themselves and say what else changed (AlongWith; Ahmed 2026-12-24:
/// "fix the gaps close them"). The first ones need no file; the last ones save on SAFE's own (CPM_SAFE20_OWN = the saves folder,
/// CPM_SAFE22_FDB = a SAFE 22.7 file) and read the file back.
/// </summary>
static class AlongWithTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Ok(ICsiLink link, string tool, string args)
    {
        var a = HandModel.Handle(link, JsonDocument.Parse($$"""{"tool":"{{tool}}","args":{{args}}}""").RootElement);
        Check(a["ok"]!.GetValue<bool>(), $"{tool} failed: {a["error"]}");
        return string.Join(" ", (a["result"]?["also_changed"] as JsonArray ?? []).Select(x => x!.GetValue<string>()));
    }

    static OfflineEtabs New()
    {
        HandModel.Reset();
        return new OfflineEtabs();
    }

    static string Text(object x) => JsonSerializer.Serialize(x);

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("along with: a material made another type leaves its sections on a copy of it as it was", () =>
        {
            var m = New();
            var section = m.Model.FrameSections.First(f => f.Shape == "Concrete Rectangular");
            var name = section.Material;
            var on = m.Model.FrameSections.Where(f => f.Material == name && f.Shape.StartsWith("Concrete ")).Select(f => f.Name).ToList();
            var fc = m.Model.Materials.Find(x => x.Name == name)!.Number("FC");
            var said = Ok(m, "define_material_data", Text(new { name, type = "Steel", values = new { E = 2e8, U = 0.3, FY = 345000, FU = 450000 } }));
            var copy = m.Model.Materials.Find(x => x.Name == name + "-Concrete");
            Check(m.Model.Materials.Find(x => x.Name == name)!.Type == "Steel" && copy is { IsConcrete: true } && copy.Number("FC") == fc, "the material and its copy");
            Check(on.All(n => m.Model.FrameSections.Find(f => f.Name == n)!.Material == copy!.Name), "the sections on the copy");
            Check(said.Contains(copy!.Name) && said.Contains(on[0]), "the answer says it: " + said);
        });
        yield return ("along with: an auto select list given no sizes takes the program's own, and adds the ones the model lacks", () =>
        {
            var m = New();
            m.Model.FrameSections.RemoveAll(f => f.Shape == "Auto Select" || LibrarySizes.Find(f.Shape) is not null);
            var steel = m.Model.Materials.First(x => x.Type == "Steel").Name;
            var said = Ok(m, "define_frame_shape", Text(new { name = "AL1", shape = "Auto Select", material = steel, dims = new { } }));
            var rows = m.Model.FrameSections.Find(f => f.Name == "AL1")!.Tables!["Auto Select"];
            Check(rows.Count > 10 && rows.All(r => m.Model.FrameSections.Exists(f => f.Name == r["IncludedSec"] && f.Shape == "Steel I/Wide Flange")), $"{rows.Count} sizes, each in the model");
            Check(rows.Any(r => r["IncludedSec"] == rows[0]["StartSect"]) && said.Contains("A-LatCol") && said.Contains("added"), "the start and the answer: " + said);
        });
        yield return ("along with: a library size not in the model is a steel I of its sizes, in the model's units", () =>
        {
            var m = New();
            var steel = m.Model.Materials.First(x => x.Type == "Steel").Name;
            var said = Ok(m, "define_frame_shape", Text(new { name = "C1", shape = "W14X90", material = steel, dims = new { } }));
            var f = m.Model.FrameSections.Find(x => x.Name == "C1")!;
            Check(f.Shape == "Steel I/Wide Flange" && Math.Abs(f.Number("D")!.Value - m.Model.FromMetres(14 * 0.0254)) < 1e-6 && said.Contains("W14X90"), $"{f.Shape} {f.Number("D")}: {said}");
        });
        yield return ("along with: a slab made Layered with no layer has one of its own material and thickness", () =>
        {
            var m = New();
            var slab = m.Model.ShellSections.First(s => !s.IsWall && s.Get("PROPTYPE") == "Slab" && s.Material is not null);
            var said = Ok(m, "define_shell_type", Text(new { name = slab.Name, was = slab.Name, kind = "slab", slab_type = "Slab", modeling = "Layered", thickness = slab.Thickness, material = slab.Material }));
            var row = m.Model.DefinitionTables!["Slab Property Definitions - Layers"].Single(r => r["Name"] == slab.Name);
            Check(row["Material"] == slab.Material && said.Contains("one layer"), "its layer and the answer: " + said);
        });
        yield return ("along with: a load case in use leaves its combinations, and one it leaves empty goes with it", () =>
        {
            var m = New();
            Ok(m, "define_load_pattern", """{"name":"SDL","type":"Super Dead","self_weight":0}""");
            Ok(m, "define_combination", """{"name":"U1","type":"Linear Add","cases":[{"case":"Dead","factor":1.4},{"case":"SDL","factor":1.4}]}""");
            Ok(m, "define_combination", """{"name":"U2","type":"Linear Add","cases":[{"case":"SDL","factor":1}]}""");
            Ok(m, "define_combination", """{"name":"U3","type":"Envelope","cases":[{"case":"U1","factor":1},{"case":"U2","factor":1}]}""");
            var said = Ok(m, "delete_definition", """{"kind":"load_case","name":"SDL"}""");
            var left = m.Model.Combos.Where(c => c.Name.StartsWith('U')).ToDictionary(c => c.Name, c => c.Lines.Count(l => l[0] is "LOADCASE" or "LOADCOMBO"));
            Check(!m.Model.LoadCases.Exists(c => c.Name == "SDL") && left.Count == 2 && left["U1"] == 1 && left["U3"] == 1, "what is left: " + Text(left));
            Check(said.Contains("U1") && said.Contains("U2 was deleted"), said);
        });

        var files = new List<string>();
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } own) files.Add(Path.Combine(own, "safe20-RC-PN-asis.FDB"));
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is { Length: > 0 } newer) files.Add(newer);
        foreach (var file in files.Where(File.Exists))
        {
            var (which, output) = (Path.GetFileName(file), Path.Combine(Path.GetTempPath(), $"cpm-along-{Path.GetFileName(file)}"));
            StructuralModel Saved(Action<StructuralModel> change)
            {
                try
                {
                    var model = EdbSave.Open(file);
                    change(model);
                    var r = EdbSave.Save(file, model, output);
                    Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                    return EdbSave.Open(output);
                }
                finally { File.Delete(output); }
            }
            static FrameSection Rectangle(StructuralModel m) => m.FrameSections.First(f => f.Shape == "Concrete Rectangular" && DefineTables.Rebar(m, f.Name) is { } r && r.GetValueOrDefault("PATTERN")?.StartsWith("R-") == true);
            yield return ($"along with: a rigid zone turned on for one section is in the file, on that one only ({which})", () =>
            {
                var back = Saved(m => { var f = Rectangle(m); PropertyDefs.SetFrameExtras(f, new Dictionary<string, string>(PropertyDefs.FrameExtras(f)) { ["RigidZone"] = "Yes" }); });
                Check(back.FrameSections.Count(f => PropertyDefs.FrameExtras(f).GetValueOrDefault("RigidZone") == "Yes") == 1, "one section with it on");
            });
            yield return ($"along with: layers on SAFE 20.1 are saved with an openable copy beside, and the save says so ({which})", () =>
            {
                var dir = Directory.CreateTempSubdirectory("cpm-layers-").FullName;
                try
                {
                    var path = Path.Combine(dir, "m.FDB");
                    File.Copy(file, path);
                    var link = new OfflineEtabs(); link.Replace(ProgramModelOpen.ReadItself(path)!.Model, "");
                    var slab = link.Model.ShellSections.First(s => !s.IsWall && s.Get("PROPTYPE") == "Slab" && s.Get("SLABTYPE") is null or "Slab" && s.Material is not null && s.Thickness is not null);
                    object Slab(string modeling) => new { name = slab.Name, was = slab.Name, kind = "slab", slab_type = "Slab", modeling, thickness = slab.Thickness, material = slab.Material };
                    Ok(link, "define_shell_type", Text(Slab("Layered")));
                    var said = link.SaveIntoOpenedFile()!;
                    var copy = EdbSave.NoLayersCopy(path);
                    var safe20 = EdbEdits.IsSafe20File(ProgramModel.Open(path));
                    Check(EdbSave.Open(path).ShellSections.Find(s => s.Name == slab.Name)!.Get("MODELINGTYPE") == "Layered", "the file has the layers");
                    Check(File.Exists(copy) == safe20 && said.Contains("(no layers)") == safe20, $"the copy only on SAFE 20.1: {said}");
                    if (!safe20) return;
                    var (plain, held) = (EdbSave.Open(copy).ShellSections.Find(s => s.Name == slab.Name)!, EdbSave.Open(file).ShellSections.Find(s => s.Name == slab.Name)!);
                    Check(plain.Get("MODELINGTYPE") == "ShellThin" && plain.Thickness == held.Thickness, $"the copy's slab: {plain.Get("MODELINGTYPE")} {plain.Thickness}");
                    Check(ProgramFile.Read(copy).Data.AsSpan().IndexOf("ShellPropertyLayer"u8) < 0, "no layer record in the copy");
                }
                finally { Directory.Delete(dir, true); }
            });
            yield return ($"along with: a ring of bars on a rectangle is in the file ({which})", () =>
            {
                var name = "";
                var back = Saved(m => { name = Rectangle(m).Name; DefineTables.SetRebar(m, name, new Dictionary<string, string> { ["PATTERN"] = "C-8" }); });
                Check(DefineTables.Rebar(back, name)!.GetValueOrDefault("PATTERN") == "C-8", "its pattern");
            });
            yield return ($"along with: a material's own curve with no points given is the program's own ({which})", () =>
            {
                var name = "";
                var back = Saved(m =>
                {
                    var x = m.Materials.First(x => x.Type == "Rebar"); name = x.Name;
                    var line = x.Lines.First(l => l[0] == "HYSTYPE"); line[line.IndexOf("SSTYPE") + 1] = "\"User\"";
                });
                Check(back.Materials.Find(x => x.Name == name)!.Lines.Count(l => l[0] == "STRAIN") > 2, "its points");
            });
        }
    }
}
