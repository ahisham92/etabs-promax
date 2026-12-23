using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.E2k;
using CsiProMax.Model;

/// <summary>
/// The every-option cases that rename or delete what the real model already has and uses: a story with everything on it, its
/// grid lines, sections, materials, load patterns, cases, combinations, groups, labels and objects. The other cases rename
/// and delete only what they made themselves a step before, so nothing stood on it, and each story case gave the whole
/// story list back: deleting a story was refused on the run copy and no case said so (Ahmed 2026-12-23).
/// </summary>
internal static class EdbOwnDefinitionCases
{
    public const string Prefix = "OWN:";

    public static readonly (string Name, string Steps)[] All =
    [
        .. new[]
        {
            "delete top story", "delete middle story", "delete lowest story", "rename middle story", "change middle story height",
            "delete grid line", "rename grid line", "move grid line",
            "rename frame section", "rename shell section", "rename wall section", "rename material",
            "change material", "change steel", "change rebar material", "change frame section", "change slab thickness", "change wall thickness",
            "rename load pattern", "rename load case", "rename combination", "rename group", "rename pier", "rename spandrel", "rename spring",
            "delete frame section", "delete shell section", "delete material", "delete load pattern", "delete load case", "delete combination",
            "delete group", "delete diaphragm",
            "delete beam", "delete column", "delete floor", "delete wall", "delete beam, column, floor and wall together",
        }.Select(what => ("the model's own: " + what, Prefix + what)),
    ];

    /// <summary>The calls that could do it on this model, in turn: the first the tool takes is the case (a definition still in
    /// use is not deleted, so a delete goes on to the next one of its kind). Empty when the model has none.</summary>
    public static IEnumerable<(string Tool, string Args)> Calls(StructuralModel m, string what)
    {
        static string J(object o) => JsonSerializer.Serialize(o);
        static string U(string s) => E2kText.Unquote(s);
        const string to = "CPM-OWN";
        LineKind? Kind(string label) => m.Lines.Find(o => o.Label == label)?.Kind;
        AreaKind? AKind(string label) => m.Areas.Find(o => o.Label == label)?.Kind;
        IEnumerable<string> Frames(LineKind k) => m.LineAssigns.Where(a => Kind(a.Label) == k).Select(a => a.Label + "@" + a.Story);
        IEnumerable<string> Areas(AreaKind k) => m.AreaAssigns.Where(a => AKind(a.Label) == k).Select(a => a.Label + "@" + a.Story);
        // The most used first: the hardest rename the model has.
        List<string> Used(IEnumerable<string?> names) => names.Where(n => n is { Length: > 0 }).GroupBy(n => n!).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
        (string, string) Stories(Func<Story, int, JsonObject?> row)
        {
            var list = new JsonArray();
            for (var i = 1; i < m.Stories.Count; i++) if (row(m.Stories[i], i) is { } o) list.Add(o);
            return ("define_stories", new JsonObject { ["stories"] = list }.ToJsonString());
        }
        static JsonObject Same(Story s) => new() { ["name"] = s.Name, ["height"] = s.Height, ["was"] = s.Name };
        var middle = (m.Stories.Count + 1) / 2;
        (string, string) Grids(Func<GridLine, bool, JsonObject?> row)
        {
            var system = m.Grids[0].System;
            var lines = m.Grids.Where(g => g.System == system).ToList();
            var list = new JsonArray();
            foreach (var g in lines) if (row(g, g == lines[lines.Count / 2]) is { } o) list.Add(o);
            return system is null ? ("define_grids", new JsonObject { ["grids"] = list }.ToJsonString())
                : ("define_grid_system", new JsonObject { ["name"] = system, ["grids"] = list }.ToJsonString());
        }
        static JsonObject Line(GridLine g, string? label = null, double by = 0) => new() { ["label"] = label ?? g.Label, ["direction"] = g.Direction, ["coordinate"] = g.Coordinate + by };
        IEnumerable<(string, string)> Delete(string kind, IEnumerable<string> names) => names.Select(n => ("delete_definition", J(new { kind, name = n })));
        IEnumerable<(string, string)> Shell(bool wall) => Used(m.AreaAssigns.Select(a => a.Section)).Select(n => m.ShellSections.Find(s => s.Name == n))
            .Where(s => s is not null && s.IsWall == wall && !s.IsDeck && s.Thickness > 0)
            .Select(s => ("define_shell_section", J(new { name = to, was = s!.Name, kind = wall ? "wall" : "slab", thickness = s.Thickness, material = s.Material })));
        IEnumerable<(string, string)> Label(string kind, IEnumerable<string?> names) => Used(names).Select(n => ("define_pier_spandrel", J(new { kind, name = to, was = n })));

        switch (what)
        {
            case "delete top story": return m.Stories.Count > 2 ? [Stories((s, i) => i == m.Stories.Count - 1 ? null : Same(s))] : [];
            case "delete middle story": return m.Stories.Count > 3 ? [Stories((s, i) => i == middle ? null : Same(s))] : [];
            case "delete lowest story": return m.Stories.Count > 2 ? [Stories((s, i) => i == 1 ? null : Same(s))] : [];
            case "rename middle story": return [Stories((s, i) => { var o = Same(s); if (i == middle) o["name"] = to; return o; })];
            case "change middle story height": return [Stories((s, i) => { var o = Same(s); if (i == middle) o["height"] = s.Height * 1.1; return o; })];
            case "delete grid line": return m.Grids.Count > 0 ? [Grids((g, one) => one ? null : Line(g))] : [];
            case "rename grid line": return m.Grids.Count > 0 ? [Grids((g, one) => Line(g, one ? "CPM" : null))] : [];
            case "move grid line": return m.Grids.Count > 0 ? [Grids((g, one) => Line(g, null, one ? 0.05 : 0))] : [];
            case "rename frame section":
                return Used(m.LineAssigns.Select(a => a.Section)).Select(n => m.FrameSections.Find(s => s.Name == n))
                    .Where(s => s is not null && s.Shape.Equals("Concrete Rectangular", StringComparison.OrdinalIgnoreCase))
                    .Select(s => ("define_frame_section", J(new { name = to, was = s!.Name, kind = "beam", depth = s.Number("D"), width = s.Number("B"), material = s.Material })));
            case "rename shell section": return Shell(false);
            case "rename wall section": return Shell(true);
            case "rename material":
                return Used(m.ShellSections.Select(s => (string?)s.Material).Concat(m.FrameSections.Select(s => s.Material))).Select(n => m.Materials.Find(x => x.Name == n))
                    .Where(x => x is { IsConcrete: true } && x.Number("FC") > 0)
                    .Select(x => ("define_material", J(new { name = to, was = x!.Name, fc = x.Number("FC"), elastic_modulus = x.Number("E") })));
            case "change material":
                return Used(m.ShellSections.Select(s => (string?)s.Material).Concat(m.FrameSections.Select(s => s.Material))).Select(n => m.Materials.Find(x => x.Name == n))
                    .Where(x => x is { IsConcrete: true } && x.Number("FC") > 0)
                    .Select(x => ("define_material", J(new { name = x!.Name, was = x.Name, fc = x.Number("FC") * 1.1, elastic_modulus = x.Number("E") * 1.05 })));
            case "change steel": case "change rebar material":
                return m.Materials.Where(x => x.Type == (what == "change steel" ? "Steel" : "Rebar") && x.Number("FY") > 0)
                    .Select(x => ("define_material_data", J(new { name = x.Name, was = x.Name, type = x.Type, grade = x.Get("GRADE"), values = new Dictionary<string, double> { ["FY"] = x.Number("FY")!.Value * 1.1 } })));
            case "change frame section":
                return Used(m.LineAssigns.Select(a => (string?)a.Section)).Select(n => m.FrameSections.Find(s => s.Name == n)).Where(s => s?.Get("SHAPE") == "Concrete Rectangular")
                    .Select(s => ("define_frame_section", J(new { name = s!.Name, was = s.Name, kind = "beam", depth = s.Number("D") * 1.1, width = s.Number("B"), material = s.Material })));
            case "change slab thickness": case "change wall thickness":
                return Shell(what == "change wall thickness").Select(c => (c.Item1, c.Item2.Replace(J(to), J(JsonNode.Parse(c.Item2)!["was"]!.GetValue<string>()))))
                    .Select(c => { var o = JsonNode.Parse(c.Item2)!; o["thickness"] = o["thickness"]!.GetValue<double>() * 1.1; return (c.Item1, o.ToJsonString()); });
            case "rename load pattern":
                return Used(m.AreaLoads.Select(l => (string?)l.Pattern).Concat(m.LineLoads.Select(l => l.Pattern))).Select(n => m.LoadPatterns.Find(p => p.Name == n)).Where(p => p is not null)
                    .Select(p => ("define_load_pattern", J(new { name = to, was = p!.Name, type = p.Type, self_weight = p.SelfWeight })));
            case "rename load case":
                // One of its own name first, else a pattern's own case (every one of the run copy's is).
                return m.LoadCases.Where(c => U(AnalysisDefs.CaseType(c)).Equals("Linear Static", StringComparison.OrdinalIgnoreCase)).OrderBy(c => m.LoadPatterns.Exists(p => p.Name == c.Name)).Select(c => ("define_load_case", J(new
                {
                    name = to, was = c.Name, type = "Linear Static",
                    loads = c.Lines.Where(l => E2kText.Value(l, "LOADPAT") is not null).Select(l => new { pattern = U(E2kText.Value(l, "LOADPAT")!), factor = E2kText.TryNumber(E2kText.Value(l, "SF"), out var f) ? f : 1 }),
                })));
            case "rename combination":
            {
                // One that other combinations hold comes first.
                var held = m.Combos.SelectMany(c => c.Lines).Where(l => l.Count > 1 && l[0] == "LOADCOMBO").Select(l => U(l[1])).ToHashSet();
                return m.Combos.Where(c => !c.Auto).OrderByDescending(c => held.Contains(c.Name)).Select(c => ("define_combination", J(new
                {
                    name = to, was = c.Name, type = c.Lines.Where(l => l.Count > 1 && l[0] == "TYPE").Select(l => U(l[1])).FirstOrDefault() ?? "Linear Add",
                    cases = c.Lines.Where(l => l.Count > 3 && l[0] is "LOADCASE" or "LOADCOMBO").Select(l => new Dictionary<string, object> { ["case"] = U(l[1]), ["factor"] = E2kText.TryNumber(l[3], out var f) ? f : 1 }),
                })));
            }
            case "rename group": return Groups(m).Select(g => ("define_group", J(new { name = to, was = g })));
            case "rename pier": return Label("pier", m.AreaAssigns.Select(a => a.Extra.Select(x => E2kText.Value(x, "PIER")).FirstOrDefault(v => v is not null)).Select(v => v is null ? null : U(v)));
            case "rename spandrel": return Label("spandrel", m.AreaAssigns.Select(a => a.Extra.Select(x => E2kText.Value(x, "SPANDREL")).FirstOrDefault(v => v is not null)).Select(v => v is null ? null : U(v)));
            case "rename spring": return PropertyDefs.Springs(m).OrderByDescending(s => PropertyDefs.SpringUsers(m, s.Kind, s.Name).Count()).Select(s => ("define_spring", J(new { kind = s.Kind, name = to, was = s.Name, values = s.Values })));
            case "delete frame section": return Delete("frame_section", m.FrameSections.Select(s => s.Name));
            case "delete shell section": return Delete("shell_section", m.ShellSections.Select(s => s.Name));
            case "delete material": return Delete("material", m.Materials.Select(s => s.Name));
            case "delete load pattern": return Delete("load_pattern", Used(m.AreaLoads.Select(l => (string?)l.Pattern).Concat(m.LineLoads.Select(l => l.Pattern))).Concat(m.LoadPatterns.Select(p => p.Name)).Distinct());
            case "delete load case": return Delete("load_case", m.LoadCases.Where(c => !m.LoadPatterns.Exists(p => p.Name == c.Name)).Select(c => c.Name));
            case "delete combination": return Delete("combination", m.Combos.Select(c => c.Name));
            case "delete group": return Groups(m).Select(g => ("define_group", J(new { name = g, delete = true })));
            case "delete diaphragm": return m.Diaphragms.Select(d => ("define_diaphragm", J(new { name = d.Name, delete = true })));
            case "delete beam": return Frames(LineKind.Beam).Take(1).Select(n => ("delete_objects", J(new { frames = new[] { n } })));
            case "delete column": return Frames(LineKind.Column).Take(1).Select(n => ("delete_objects", J(new { frames = new[] { n } })));
            case "delete floor": return Areas(AreaKind.Floor).Take(1).Select(n => ("delete_objects", J(new { areas = new[] { n } })));
            case "delete wall": return Areas(AreaKind.Wall).Take(1).Select(n => ("delete_objects", J(new { areas = new[] { n } })));
            case "delete beam, column, floor and wall together":
                return [("delete_objects", J(new { frames = Frames(LineKind.Beam).TakeLast(1).Concat(Frames(LineKind.Column).TakeLast(1)), areas = Areas(AreaKind.Floor).TakeLast(1).Concat(Areas(AreaKind.Wall).TakeLast(1)) }))];
            default: throw new Exception("no such case: " + what);
        }
    }

    // The groups with the most members first, without the program's own "All".
    private static IEnumerable<string> Groups(StructuralModel m) =>
        GroupDefs.Groups(m).Where(g => !g.Name.Equals("All", StringComparison.OrdinalIgnoreCase)).OrderByDescending(g => g.Members.Count).Select(g => g.Name);
}
