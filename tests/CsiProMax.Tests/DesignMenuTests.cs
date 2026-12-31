using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The Design menu's own commands (Select Design Groups and Combinations, Overwrite Frame Design Procedure, Lateral Bracing, the
/// targets): each reaches the program's file, or the file the Engine keeps beside it, and reads back (Ahmed 2026-12-30: "enhance the
/// options we have"; the forms had said Done and the save lost them). The real files: CPM_COMMANDS_MODEL (.EDB), CPM_SAP_DESIGN (.sdb).
/// </summary>
static class DesignMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static JsonObject Do(ICsiLink link, string tool, object args) =>
        HandModel.Handle(link, JsonDocument.Parse(JsonSerializer.Serialize(new { tool, args })).RootElement);

    static JsonNode Ok(ICsiLink link, string tool, object args)
    {
        var a = Do(link, tool, args);
        Check(a["ok"]!.GetValue<bool>(), $"{tool} failed: {a["error"]}");
        return a["result"]!;
    }

    static OfflineEtabs Open(string path) => new(ProgramModelOpen.ReadItself(path)!.Model, path);

    static void On(string file, Action<OfflineEtabs, Func<OfflineEtabs>> body)
    {
        var folder = Directory.CreateTempSubdirectory("cpm-design-menu").FullName;
        try
        {
            var work = Path.Combine(folder, "model" + Path.GetExtension(file));
            File.Copy(file, work); File.SetAttributes(work, FileAttributes.Normal);
            var link = Open(work);
            body(link, () => { var said = link.SaveIntoOpenedFile() ?? ""; Check(said.StartsWith("Saved"), "the save: " + said); return link = Open(work); });
        }
        finally { Directory.Delete(folder, true); }
    }

    static string TypeOf(LoadCase c) => c.Lines.Select(l => CsiProMax.E2k.E2kText.Value(l, "TYPE")).FirstOrDefault(t => t is not null) ?? "";

    static string[] List(JsonNode? n) => [.. (n as JsonArray ?? []).Select(x => x!.ToString())];

    public static IEnumerable<(string Name, Action Body)> All()
    {
        foreach (var target in new[] { "etabs", "sap2000" })
            yield return ($"design menu: combinations, groups, procedure and bracing are picked, read back and refused in words ({target})", () =>
            {
                var link = new OfflineEtabs(Templates.ConcreteFrame("Design", [6, 5], [4], 2, 3.2));
                var m = link.Model; m.Target = target;
                Ok(link, "define_combination", new { name = "CPM-1", cases = new[] { new { @case = "Dead", factor = 1.4 } } });
                var (combo, frame) = (m.Combos[0].Name, m.LineAssigns[0].Label + "@" + m.LineAssigns[0].Story);
                Ok(link, "set_design_menu", new { design = "concrete", combinations = new { Strength = new[] { combo } } });
                var d = Ok(link, "design_menu", new { })["designs"]!["concrete"]!;
                Check(List(d["combinations"]!["Strength"]).SequenceEqual([combo]), "the combination picked");
                Ok(link, "define_group", new { name = "CPM-G" });
                Ok(link, "set_design_menu", new { design = "steel", groups = new[] { "CPM-G" } });
                Check(List(Ok(link, "design_menu", new { })["designs"]!["steel"]!["groups"]).Contains("CPM-G"), "the group picked");
                Ok(link, "set_design_menu", new { procedure = "No Design", frames = new[] { frame } });
                Check(Ok(link, "design_menu", new { })["procedure_of"]![frame]!.ToString() == "No Design", "the procedure");
                Ok(link, "set_design_menu", new { frames = new[] { frame }, bracing = new Dictionary<string, object> { ["Lateral Bracing"] = new { point = new[] { new { Type = "Top", DistType = "Relative", RelDist = 0.25 }, new { Type = "All", DistType = "Relative", RelDist = 0.5 } } } } });
                Check((Ok(link, "design_menu", new { })["bracing"]![frame]?["Lateral Bracing"]?["point"] as JsonArray)?.Count == 2, "two bracing points");
                Check(!Do(link, "set_design_menu", new { frames = new[] { frame }, bracing = new Dictionary<string, object> { ["Lateral Bracing"] = new { point = new[] { new { Type = "Top", DistType = "Relative", RelDist = 1.5 } } } } })["ok"]!.GetValue<bool>(), "a point beyond the frame");
                Check(!Do(link, "set_design_menu", new { design = "concrete", combinations = new { Strength = new[] { "nope" } } })["ok"]!.GetValue<bool>(), "a combination that is not there");
            });

        yield return ("every button: one degree of freedom unticked alone is saved into the .EDB (real file)", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL") is not { Length: > 0 } file) return;
            On(file, (link, again) =>
            {
                Ok(link, "set_program_form", new { table = "Analysis Options - Active Degrees of Freedom", values = new { RZ = "No" } });
                link = again();
                Check(string.Join(",", ProgramForms.Values(link.Model, "Analysis Options - Active Degrees of Freedom").Select(v => v.Value)) == "Yes,Yes,Yes,Yes,Yes,No", "UX to RY on, RZ off");
            });
        });

        yield return ("design menu: displacement targets and bracing distances follow the units", () =>
        {
            var m = Templates.ConcreteFrame("Design", [6], [4], 1, 3); m.Target = "etabs";
            m.DefinitionTables = new(StringComparer.OrdinalIgnoreCase) { [DefineTables.DisplacementTargets] = [new() { ["StaticCase"] = "Dead", ["MaxDispl"] = "0.05" }] };
            AssignTables.Set(m.LineAssigns[0], new Dictionary<string, List<Dictionary<string, string>>> { [DesignSelections.AddedStuds] = [new() { ["DistType"] = "Absolute", ["AbsDistS"] = "1", ["AbsDistE"] = "2", ["NumStuds"] = "4" }] });
            var mm = ModelUnits.Convert(m, new CsiProMax.Model.Units { Force = m.Units.Force, Length = "mm", Temperature = m.Units.Temperature });
            Check(mm.DefinitionTables![DefineTables.DisplacementTargets][0]["MaxDispl"] == "50", "50 mm: " + mm.DefinitionTables[DefineTables.DisplacementTargets][0]["MaxDispl"]);
            Check(AssignTables.Rows(mm.LineAssigns[0], DesignSelections.AddedStuds)[0]["AbsDistE"] == "2000", "2000 mm");
        });

        yield return ("design menu: ETABS's picks, bracing and targets are saved into the .EDB and read back (real file)", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL") is not { Length: > 0 } file) return;
            On(file, (link, again) =>
            {
                var m = link.Model;
                foreach (var n in new[] { "CPM-1", "CPM-2" }) Ok(link, "define_combination", new { name = n, cases = new[] { new { @case = m.LoadPatterns[0].Name, factor = 1.4 } } });
                var (combos, frame, column) = (m.Combos.Select(c => c.Name).ToList(), m.LineAssigns.First(a => a.Label.StartsWith('B')), m.LineAssigns.First(a => a.Label.StartsWith('C')));
                string Name(LineAssign a) => a.Label + "@" + a.Story;
                Ok(link, "set_design_menu", new { design = "steel", combinations = new { Strength = new[] { combos[0] }, Deflection = combos.Skip(1).Take(1) } });
                Ok(link, "set_design_menu", new { design = "concrete", combinations = new { Strength = combos.Take(2) } });
                Ok(link, "define_group", new { name = "CPM-DG" });
                Ok(link, "set_design_menu", new { design = "steel", groups = new[] { "All", "CPM-DG" } });
                Ok(link, "set_design_menu", new { procedure = "No Design", frames = new[] { Name(frame) } });
                var points = new[] { new { Type = "Top", DistType = "Relative", RelDist = 0.25 }, new { Type = "Bottom", DistType = "Relative", RelDist = 0.75 } };
                Ok(link, "set_design_menu", new { frames = new[] { Name(frame) }, bracing = new Dictionary<string, object> { ["Lateral Bracing"] = new { point = points }, ["Construction Bracing"] = new { uniform = new[] { new { Type = "All", DistType = "Relative", RelDistS = 0, RelDistE = 1 } } } }, studs = new[] { new { DistType = "Relative", RelDistS = 0, RelDistE = 0.3, NumStuds = 6 } } });
                var (modal, stat) = (m.LoadCases.First(c => TypeOf(c).StartsWith("Modal")).Name, m.LoadCases.First(c => TypeOf(c).Contains("Static")).Name);
                Ok(link, "define_table_rows", new { table = DefineTables.DisplacementTargets, name = stat, rows = new[] { new { Story = column.Story, Label = m.Lines.Find(l => l.Label == column.Label)!.PointI, MaxDispl = "0.04", Active = "No" } } });
                Ok(link, "define_table_rows", new { table = DefineTables.PeriodTargets, name = modal, rows = new[] { new { ModeNum = "1", TargetPeriod = "0.75", Active = "Yes" } } });
                link = again();
                var now = Ok(link, "design_menu", new { });
                Check(List(now["designs"]!["steel"]!["combinations"]!["Strength"]).SequenceEqual([combos[0]]), "the steel strength combination: " + now["designs"]!["steel"]!.ToJsonString());
                Check(List(now["designs"]!["steel"]!["combinations"]!["Deflection"]).SequenceEqual(combos.Skip(1).Take(1)), "the steel deflection combination");
                Check(List(now["designs"]!["concrete"]!["combinations"]!["Strength"]).Order().SequenceEqual(combos.Take(2).Order()), "the concrete combinations");
                Check(List(now["designs"]!["steel"]!["groups"]).Order().SequenceEqual(["All", "CPM-DG"]), "the steel design group: " + now["designs"]!["steel"]!["groups"]);
                Check(now["procedure_of"]![Name(frame)]?.ToString() == "No Design", "the procedure: " + now["procedure_of"]!.ToJsonString());
                Check((now["bracing"]![Name(frame)]!["Lateral Bracing"]!["point"] as JsonArray)!.Count == 2 && (now["bracing"]![Name(frame)]!["Construction Bracing"]!["uniform"] as JsonArray)!.Count == 1, "the bracing: " + now["bracing"]!.ToJsonString());
                Check((now["studs"]![Name(frame)] as JsonArray)!.Count == 1, "the studs");
                Check(DesignKept.Rows(link.Model).Count == 0 && DesignKept.Rows(link.Model, fromText: true).Count == 4, "four rows for a Run from a text file, none for the .EDB");
                var targets = Ok(link, "design_settings", new { });
                Check(targets["displacement_targets"]![0]!["Active"]!.ToString() == "No" && targets["displacement_targets"]![0]!["MaxDispl"]!.ToString() == "0.04", "the displacement target: " + targets["displacement_targets"]!.ToJsonString());
                Check(targets["period_targets"]![0]!["TargetPeriod"]!.ToString() == "0.75", "the period target");
                // Cleared again; the joint of the target goes and its target with it.
                Ok(link, "set_design_menu", new { design = "steel", combinations = new { Strength = Array.Empty<string>(), Deflection = Array.Empty<string>() }, groups = Array.Empty<string>() });
                Ok(link, "set_design_menu", new { procedure = "Program Determined", frames = new[] { Name(frame) }, bracing = new Dictionary<string, object> { ["Lateral Bracing"] = new { }, ["Construction Bracing"] = new { } }, studs = Array.Empty<object>() });
                Ok(link, "define_table_rows", new { table = DefineTables.DisplacementTargets, name = stat, rows = Array.Empty<object>() });
                link = again();
                now = Ok(link, "design_menu", new { });
                Check(List(now["designs"]!["steel"]!["combinations"]!["Strength"]).Length == 0 && List(now["designs"]!["steel"]!["groups"]).Length == 0, "the steel picks taken off");
                Check(now["procedure_of"]![Name(frame)] is null && now["bracing"]!.AsObject().Count == 0 && now["studs"]!.AsObject().Count == 0, "the frame's own taken off");
                Check(List(Ok(link, "design_settings", new { })["displacement_targets"]).Length == 0, "the displacement target taken off");
            });
        });

        yield return ("design menu: SAP2000's picks are saved into the .SDB, bracing and targets too (real file)", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_SAP_DESIGN") is not { Length: > 0 } file) return;
            On(file, (link, again) =>
            {
                var m = link.Model;
                var (combo, a) = (m.Combos[0].Name, m.LineAssigns[0]);
                var frame = a.Label + "@" + a.Story;
                Ok(link, "set_design_menu", new { design = "steel", combinations = new { Strength = new[] { combo } } });
                Ok(link, "define_group", new { name = "CPM-DG" });
                Ok(link, "set_design_menu", new { design = "steel", groups = new[] { "CPM-DG" } });
                Ok(link, "set_design_menu", new { procedure = "No Design", frames = new[] { frame } });
                Ok(link, "set_design_menu", new { frames = new[] { frame }, bracing = new Dictionary<string, object> { ["Lateral Bracing"] = new { point = new[] { new { Type = "Top", DistType = "Relative", RelDist = 0.25 }, new { Type = "All", DistType = "Relative", RelDist = 0.75 } } } } });
                var stat = m.LoadCases.First(c => TypeOf(c).Contains("Static")).Name;
                Ok(link, "set_design_menu", new { displacement_targets = new[] { new { StaticCase = stat, PointObj = m.Points[0].Name, MaxDispl = 0.04, Active = "Yes" }, new { StaticCase = stat, PointObj = m.Points[1].Name, MaxDispl = 0.05, Active = "Yes" } } });
                link = again();
                var now = Ok(link, "design_menu", new { });
                Check(List(now["designs"]!["steel"]!["combinations"]!["Strength"]).SequenceEqual([combo]), "the steel combination: " + now["designs"]!["steel"]!.ToJsonString());
                Check(List(now["designs"]!["steel"]!["groups"]).SequenceEqual(["CPM-DG"]), "the steel design group: " + now["designs"]!["steel"]!.ToJsonString());
                Check(now["procedure_of"]![frame]?.ToString() == "No Design", "the procedure: " + now["procedure_of"]!.ToJsonString());
                // The file has the braces of every frame since 2026-12-31 (U01), a top and a bottom one where All was picked.
                Check((now["bracing"]![frame]?["Lateral Bracing"]?["point"] as JsonArray)?.Select(b => $"{b!["Type"]} {b["RelDist"]}").Order(StringComparer.Ordinal).SequenceEqual(["Bottom 0.75", "Top 0.25", "Top 0.75"]) == true, "the bracing: " + now["bracing"]!.ToJsonString());
                Check((now["displacement_targets"] as JsonArray)!.Count == 2, "the targets: " + now["displacement_targets"]!.ToJsonString());
            });
        });
    }
}
