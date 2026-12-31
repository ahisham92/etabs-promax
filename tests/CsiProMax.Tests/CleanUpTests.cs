using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// Engine Commands > Model (Ahmed, 2026-12-30: "add them yes"): Compare Model Files, Delete Unused Sections and Materials,
/// Rename Many. On the Modeler's own model and on each program's new-model file, saved and read back.
/// </summary>
static class CleanUpTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static JsonObject Do(ICsiLink link, string tool, string args) => HandModel.Handle(link, JsonDocument.Parse($$"""{"tool":"{{tool}}","args":{{args}}}""").RootElement);
    static JsonNode Ok(ICsiLink link, string tool, string args)
    {
        var a = Do(link, tool, args);
        Check(a["ok"]!.GetValue<bool>(), $"{tool} failed: {a["error"]}");
        return a["answer"] ?? a["result"] ?? a;
    }
    static string Error(ICsiLink link, string tool, string args)
    {
        var a = Do(link, tool, args);
        Check(!a["ok"]!.GetValue<bool>(), $"{tool} should have been refused");
        return a["error"]!.GetValue<string>();
    }
    static JsonNode Call(ICsiLink link, string tool, string args) => CleanUpTools.All.First(t => t.Name == tool).Run(JsonDocument.Parse(args).RootElement, link);

    /// <summary>A small frame: ConcBm and ConcCol drawn, and definitions nothing uses.</summary>
    static OfflineEtabs Small()
    {
        HandModel.Reset();
        var e = new OfflineEtabs();
        Ok(e, "define_stories", """{"stories":[{"name":"L1","height":3}]}""");
        Ok(e, "define_material", """{"name":"M-Used","fc":40000,"elastic_modulus":35000000}""");
        Ok(e, "define_material", """{"name":"M-Free","fc":40000,"elastic_modulus":35000000}""");
        Ok(e, "define_frame_section", """{"name":"B-Used","kind":"beam","depth":0.6,"width":0.3,"material":"M-Used"}""");
        Ok(e, "define_frame_section", """{"name":"B-Free","kind":"beam","depth":0.5,"width":0.3,"material":"M-Free"}""");
        Ok(e, "add_beams", """{"lines":[[0,0,6,0]],"stories":["L1"],"section":"B-Used"}""");
        Ok(e, "define_load_pattern", """{"name":"LL1","type":"Live"}""");
        Ok(e, "define_combination", """{"name":"U1","type":"Linear Add","cases":[{"case":"LL1","factor":1.6}]}""");
        return e;
    }

    static List<string> Names(JsonNode answer, string list) => [.. answer[list]!.AsArray().Select(x => x!["name"]!.GetValue<string>())];

    static StructuralModel Copy(StructuralModel m)
    {
        var file = Path.Combine(Path.GetTempPath(), "cpm-clean-" + Guid.NewGuid().ToString("N") + Path.GetExtension(ModelFile.PathFor("a.e2k", m.Target)));
        try { ModelFile.Save(m, file); return OfflineEtabs.Load(file); } finally { File.Delete(file); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("clean up: a model compared with itself, also in other units, has no change", () =>
        {
            var m = Small().Model;
            var same = ModelCompare.Run(m, Copy(m));
            Check(same.Changes.Count == 0, "the same model: " + string.Join("; ", same.Changes.Select(c => $"{c.Group} {c.What} {string.Join(",", c.Names)}")));
            var other = ModelUnits.Convert(Copy(m), new CsiProMax.Model.Units { Force = "N", Length = "MM", Temperature = m.Units.Temperature });
            var units = ModelCompare.Run(m, other);
            Check(units.Changes.Count == 0, "in N, mm: " + string.Join("; ", units.Changes.Select(c => $"{c.Group} {c.What} {string.Join(",", c.Names)}: {string.Join(" ", c.Details)}")));
        });
        yield return ("clean up: SAFE's Tendon1 renamed is not back beside its new name in the .f2k, and a story has a height the file can hold", () =>
        {
            var e = Small();
            var m = e.Model;
            m.Target = "safe";
            m.Materials.Add(new Material { Name = "PT", Lines = [["TYPE", "\"Tendon\""]] });
            CsiProMax.Model.SlabDefs.SetTendonSection(m, "Tendon1", "PT", 0.000099);
            CsiProMax.Model.SlabDefs.SetTendonSection(m, "Tendon1X", "PT", 0.000099, null, "Tendon1");
            var back = CsiProMax.F2k.F2kReader.Read(CsiProMax.F2k.F2kWriter.Write(m).Text, "t").Model;
            var names = string.Join(",", CsiProMax.Model.SlabDefs.TendonSectionList(back).Select(x => x.Name));
            Check(names == "Tendon1X", "tendon sections read back: " + names);
            CsiProMax.Model.SlabDefs.KeepTendonSection(m, "Bare", 0.000099, ""); // a blank model's own has no material
            back = CsiProMax.F2k.F2kReader.Read(CsiProMax.F2k.F2kWriter.Write(m).Text, "t").Model;
            names = string.Join(",", CsiProMax.Model.SlabDefs.TendonSectionList(back).Select(x => x.Name));
            Check(names == "Tendon1X,Bare", "with one of no material: " + names);
            var refused = false;
            try { CsiProMax.Model.ModelEdit.AddStory(m, "C1", 1e-12); } catch (ArgumentException) { refused = true; }
            Check(refused && !m.Stories.Exists(s => s.Name == "C1"), "a story of no height was added");
        });
        yield return ("clean up: compare tells what was added, deleted, changed and renamed, with values and units", () =>
        {
            var e = Small();
            var before = Copy(e.Model);
            Ok(e, "define_frame_section", """{"name":"B-Used","was":"B-Used","kind":"beam","depth":0.7,"width":0.3,"material":"M-Used"}""");
            Ok(e, "delete_definition", """{"kind":"frame_section","name":"B-Free"}""");
            Ok(e, "define_load_pattern", """{"name":"SDL9","type":"Super Dead"}""");
            Ok(e, "rename_definitions", """{"kind":"combination","new_names":{"U1":"ULS-1"}}""");
            var r = ModelCompare.Run(before, e.Model);
            string All() => string.Join("; ", r.Changes.Select(c => $"{c.Group} {c.What} {string.Join(",", c.Names)}: {string.Join(" ", c.Details)}"));
            Check(r.Changes.Any(c => c.What == "changed" && c.Names.Contains("B-Used") && c.Details.Any(d => d.Contains("0.6") && d.Contains("0.7") && d.Contains(" m"))), "the depth's change is not told: " + All());
            Check(r.Changes.Any(c => c.What == "deleted" && c.Names.Contains("B-Free")), "the deleted section is not told: " + All());
            Check(r.Changes.Any(c => c.What == "added" && c.Names.Contains("SDL9")), "the added pattern is not told: " + All());
            Check(r.Changes.Any(c => c.What == "renamed" && string.Join(" ", c.Names.Concat(c.Details)).Contains("ULS-1")), "the renamed combination is not told: " + All());
        });
        yield return ("clean up: unused sections and materials are listed, only the ticked ones go, and Undo brings them back", () =>
        {
            var e = Small();
            var unused = Names(Call(e, "unused_definitions", "{}"), "unused");
            Check(unused.Contains("B-Free") && unused.Contains("M-Free") && !unused.Contains("B-Used") && !unused.Contains("M-Used"), "unused: " + string.Join(", ", unused));
            var use = Call(e, "definition_usage", """{"kind":"material","name":"M-Free"}""")["used"]!.AsArray();
            Check(use.Count == 1 && use[0]!["kind"]!.GetValue<string>() == "frame_section" && use[0]!["name"]!.GetValue<string>() == "B-Free", "Material Usage: " + use.ToJsonString());
            // The material goes only with the section that is made of it.
            var no = Error(e, "delete_unused_definitions", """{"items":[{"kind":"material","name":"M-Free"}]}""");
            Check(no.Contains("M-Free") && e.Model.Materials.Exists(x => x.Name == "M-Free"), "a material its section still uses: " + no);
            Error(e, "delete_unused_definitions", """{"items":[{"kind":"frame_section","name":"B-Free"},{"kind":"frame_section","name":"B-Used"}]}""");
            Check(e.Model.FrameSections.Exists(x => x.Name == "B-Free"), "half of a refused step was done");
            Ok(e, "delete_unused_definitions", """{"items":[{"kind":"material","name":"M-Free"},{"kind":"frame_section","name":"B-Free"}]}""");
            Check(!e.Model.FrameSections.Exists(x => x.Name == "B-Free") && !e.Model.Materials.Exists(x => x.Name == "M-Free") && e.Model.FrameSections.Exists(x => x.Name == "B-Used"), "not the ticked ones");
            HandModel.Handle(e, JsonDocument.Parse("""{"undo":true}""").RootElement);
            Check(e.Model.FrameSections.Exists(x => x.Name == "B-Free") && e.Model.Materials.Exists(x => x.Name == "M-Free"), "Undo did not bring both back");
        });
        yield return ("clean up: many renames carry each name to what uses it, refuse a bad name whole, and are one Undo", () =>
        {
            var e = Small();
            var rows = Call(e, "preview_renames", """{"kind":"frame_section","find":"b-","replace":"BM "}""");
            Check(rows["can_rename"]!.GetValue<bool>() && rows["renames"]!.AsArray().Any(x => x!["new_name"]!.GetValue<string>() == "BM Used"), "preview: " + rows.ToJsonString());
            Check(!Call(e, "preview_renames", """{"kind":"frame_section","find":"b-","replace":"BM ","match_case":true}""")["renames"]!.AsArray().Any(x => x!["name"]!.GetValue<string>() == "B-Used"), "match case found b- in B-Used");
            foreach (var bad in new[] { """{"M-Used":"M-Free"}""", """{"M-Used":"X","M-Free":"X"}""", """{"M-Used":""}""", """{"M-Used":"A\"B"}""" })
            {
                Error(e, "rename_definitions", $$"""{"kind":"material","new_names":{{bad}}}""");
                Check(e.Model.Materials.Exists(x => x.Name == "M-Used") && e.Model.Materials.Exists(x => x.Name == "M-Free"), "renamed in spite of " + bad);
            }
            Ok(e, "rename_definitions", """{"kind":"material","new_names":{"M-Used":"M-New"}}""");
            Check(e.Model.FrameSections.Find(x => x.Name == "B-Used")!.Material == "M-New", "the section did not take its material's new name");
            Ok(e, "rename_definitions", """{"kind":"frame_section","suffix":"-N"}""");
            Check(e.Model.LineAssigns.TrueForAll(a => a.Section == "B-Used-N"), "the beam did not take its section's new name");
            Ok(e, "rename_definitions", """{"kind":"load_pattern","names":["LL1"],"prefix":"P-"}""");
            Check(e.Model.Combos.Find(c => c.Name == "U1")!.Lines.Exists(l => l.Exists(t => t.Trim('"') == "P-LL1")), "the combination did not take the load case's new name");
            HandModel.Handle(e, JsonDocument.Parse("""{"undo":true}""").RootElement);
            Check(e.Model.LoadPatterns.Exists(p => p.Name == "LL1") && !e.Model.LoadPatterns.Exists(p => p.Name == "P-LL1"), "one Undo did not take the renames back");
        });
        yield return ("clean up: a kind the program has not is not offered", () =>
        {
            foreach (var (target, no, yes) in new[] { ("sap2000", "pier", "cable_section"), ("safe", "spandrel", "area_spring"), ("etabs", "cable_section", "pier") })
            {
                var e = new OfflineEtabs(); e.Model.Target = target;
                var why = Error(e, "preview_renames", $$"""{"kind":"{{no}}"}""");
                Check(why.Contains(StructuralModel.TargetName(target)), $"{target} {no}: {why}");
                Ok(e, "preview_renames", $$"""{"kind":"{{yes}}"}""");
            }
        });
        // SAFE's new-model file is in the repository; an .EDB and an .SDB to try are given by CPM_CLEANUP_ETABS and CPM_CLEANUP_SAP2000.
        foreach (var target in new[] { "etabs", "sap2000", "safe" }.Where(t => Start(t) is not null))
            yield return ($"clean up: renames and deletes saved into a {target} file read back with nothing lost", () => Saved(target));
        foreach (var target in new[] { "etabs", "sap2000", "safe" }.Where(t => Start(t) is not null))
            yield return ($"clean up: the checklist lists what a {target} file does not take, with the object, and saves nothing", () => Checklist(target));
        yield return ("clean up: the checklist finds the objects a refusal names", () =>
        {
            var m = Small().Model;
            var b = m.LineAssigns[0];
            Check(ProgramChecklist.Objects(m, $"beam {b.Label} at {b.Story}: other assignments (X 1)").SequenceEqual([$"{b.Label}@{b.Story}"]), "the beam at its story");
            Check(ProgramChecklist.Objects(m, "frame section B-Used (Nonprismatic) is not written into the .EDB by the Engine yet").Count == 0, "a section is no object");
            Check(ProgramChecklist.Objects(m, $"joints {m.Points[0].Name}, x").SequenceEqual(["joint:" + m.Points[0].Name]), "the joint");
            Check(ProgramChecklist.Short("load case W1 is not written into the .EDB by the Engine yet: no save") == "load case W1" && ProgramChecklist.Short("new links 3, 4 are not written into the .SDB by the Engine yet: x") == "new links 3, 4", "the line without its ending");
        });
        yield return ("clean up: Engine Commands has the three forms in every program", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var text in new[] { "\"Compare Model Files...\"", "\"Delete Unused Sections and Materials...\"", "\"Rename Many...\"", "m:cleanup:compare", "m:cleanup:unused", "m:cleanup:rename" })
                Check(page.Contains(text, StringComparison.Ordinal), "the page has no " + text);
            foreach (var t in CleanUpTools.All) Check(page.Contains("\"" + t.Name + "\"", StringComparison.Ordinal), "no form calls " + t.Name);
        });
    }

    static byte[]? Start(string target) => Environment.GetEnvironmentVariable("CPM_CLEANUP_" + target.ToUpperInvariant()) is { Length: > 0 } own ? File.ReadAllBytes(own) : CsiProMax.ProgramFiles.BlankFiles.For(target);

    static void Checklist(string target)
    {
        var file = Path.Combine(Path.GetTempPath(), "cpm-check-" + Guid.NewGuid().ToString("N") + (target switch { "sap2000" => ".SDB", "safe" => ".FDB", _ => ".EDB" }));
        File.WriteAllBytes(file, Start(target)!);
        try
        {
            HandModel.Reset();
            var e = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model, file);
            var start = File.ReadAllBytes(file);
            var none = Ok(e, "program_checklist", "{}");
            Check(none["steps"]!.AsArray().Count == 0 && none["file"]!.GetValue<string>() == Path.GetFileName(file), "a model as its file has it has steps: " + none.ToJsonString());
            // A frame with a word no writer knows.
            var story = e.Model.Stories[^1].Name;
            Ok(e, "define_material", """{"name":"M-New","fc":40000,"elastic_modulus":35000000}""");
            Ok(e, "define_frame_section", """{"name":"B-New","kind":"beam","depth":0.5,"width":0.3,"material":"M-New"}""");
            Ok(e, target == "sap2000" ? "add_frames_by_points" : "add_beams", target == "sap2000" ? """{"frames":[[0,0,0,6,0,0]],"section":"B-New"}""" : $$"""{"lines":[[0,0,6,0]],"stories":["{{story}}"],"section":"B-New"}""");
            var b = e.Model.LineAssigns[^1];
            b.Extra.Add(["CPMWORD", "\"1\""]);
            if (target == "sap2000")
            {
                Ok(e, "define_combination", $$"""{"name":"C-Odd","type":"Linear Add","cases":[{"case":"{{e.Model.LoadPatterns[0].Name}}","factor":1}]}""");
                foreach (var l in e.Model.Combos[^1].Lines) for (var i = 0; i < l.Count; i++) l[i] = l[i].Replace("Linear Add", "No Such Type", StringComparison.Ordinal);
            }
            var r = Ok(e, "program_checklist", "{}");
            Check(r["refused"]!.GetValue<int>() > 0, "nothing refused: " + r.ToJsonString());
            Check(File.ReadAllBytes(file).SequenceEqual(start), "the file was changed");
            Check(target == "sap2000" || r["steps"]!.AsArray().Any(x => x!["objects"]!.AsArray().Any(o => o!.GetValue<string>() == $"{b.Label}@{b.Story}")), "the beam is not named: " + r.ToJsonString());
            if (Environment.GetEnvironmentVariable("CPM_CLEANUP_SHOW") == "1") Console.WriteLine(r.ToJsonString());
        }
        finally { File.Delete(file); }
    }

    static void Saved(string target)
    {
        var file = Path.Combine(Path.GetTempPath(), "cpm-clean-" + Guid.NewGuid().ToString("N") + (target switch { "sap2000" => ".SDB", "safe" => ".FDB", _ => ".EDB" }));
        File.WriteAllBytes(file, Start(target)!);
        try
        {
            HandModel.Reset();
            var read = ProgramModelOpen.ReadItself(file) ?? throw new Exception("not read");
            var e = new OfflineEtabs(read.Model, file);
            string Save() { try { var said = e.SaveIntoOpenedFile() ?? ""; if (Environment.GetEnvironmentVariable("CPM_CLEANUP_SHOW") == "1") Console.WriteLine(said); return said; } catch (Exception ex) { throw new Exception("the save: " + ex, ex); } }
            void Same(string after)
            {
                var r = ModelCompare.Run(e.Model, ProgramModelOpen.ReadItself(file)!.Model);
                Check(r.Changes.Count == 0, $"{after}, read back: " + string.Join("; ", r.Changes.Select(c => $"{c.Group} {c.What} {string.Join(",", c.Names)}: {string.Join(" ", c.Details)}")));
            }
            Ok(e, "define_material", """{"name":"M-Free","fc":40000,"elastic_modulus":35000000}""");
            Ok(e, "define_frame_section", """{"name":"B-Free","kind":"beam","depth":0.5,"width":0.3,"material":"M-Free"}""");
            Ok(e, "define_shell_section", """{"name":"S-Free","kind":"slab","thickness":0.2,"material":"M-Free"}""");
            Save();
            e = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model, file); // as the program's file has them (a colour of its own choice)
            foreach (var kind in new[] { "material", "frame_section", "shell_section", "load_pattern", "load_case", "combination", "group" })
            {
                var names = Call(e, "preview_renames", $$"""{"kind":"{{kind}}"}""")["names"]!.AsArray().Select(x => x!.GetValue<string>()).Where(n => n is not ("All" or "ALL" or "MODAL" or "Modal")).ToList();
                var plan = Call(e, "preview_renames", $$"""{"kind":"{{kind}}","suffix":"-R"}""");
                var can = plan["renames"]!.AsArray().Where(x => x!["problem"] is null).Select(x => x!["name"]!.GetValue<string>()).Where(names.Contains).ToList();
                if (can.Count == 0) continue;
                Ok(e, "rename_definitions", $$"""{"kind":"{{kind}}","names":{{JsonSerializer.Serialize(can)}},"suffix":"-R"}""");
                Save(); Same(kind + " renamed");
            }
            var answer = Call(e, "unused_definitions", "{}");
            var unused = Names(answer, "unused");
            if (Environment.GetEnvironmentVariable("CPM_CLEANUP_SHOW") == "1") Console.WriteLine(answer.ToJsonString());
            foreach (var n in new[] { "M-Free-R", "B-Free-R", "S-Free-R" }) Check(unused.Contains(n), n + " is not listed as unused");
            Ok(e, "delete_unused_definitions", "{}");
            Save(); Same("the unused deleted");
            Check(!ProgramModelOpen.ReadItself(file)!.Model.FrameSections.Exists(x => x.Name == "B-Free-R"), "the unused section is still in the file");
        }
        finally { File.Delete(file); }
    }
}
