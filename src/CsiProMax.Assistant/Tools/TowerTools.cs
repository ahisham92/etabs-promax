using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// Several towers in the Engine (Ahmed 2026-12-31): Options > Allow Multiple Towers, and the Tower part of Edit > Edit Towers, Stories
/// and Grid Systems. The stories of one tower are define_stories' ('tower'), its grid systems define_grid_system's. What each does
/// to the model is in Towers (Core), as ETABS 23.2 saved it.
/// </summary>
public static class TowerTools
{
    public static IReadOnlyList<Tool> All { get; } =
    [
        new("edit_towers",
            "Several towers in one model, each with its own stories, base and grid systems. allow: Options > Allow Multiple Towers on (the model becomes tower T1). disallow: off again; 'tower' is the one to retain, and with 'combine' the other towers' objects go into it where they stand, without it they are deleted. add: Add New Tower with 'stories', 'typical_height' and 'bottom_height'. copy: Add Copy of Tower of 'tower', named 'new_name'. set: a tower's new name, display colour or notes. delete: Delete Tower; its objects are deleted with it, or go to tower 'keep_in' and stay where they stand. assign: Assign Objects to Tower for the 'objects' given. draw_in: the tower that objects drawn by their coordinates alone go into (Tower in Properties of Object); without 'tower' it is Auto, the first tower with those levels. While there are several towers every story and grid system is named with its tower: T1-Story2, T2-G1.",
            """{"type":"object","required":["action"],"properties":{"action":{"type":"string","enum":["allow","disallow","add","copy","set","delete","assign","draw_in"]},"tower":{"type":"string","description":"The tower the action is on; for add, the new tower's name."},"new_name":{"type":"string"},"color":{"type":"string","description":"Display Color, r,g,b. Color and notes are kept in the model file; the .e2k has no place for them."},"notes":{"type":"string","description":"Tower Notes for add, copy and set; an empty text takes them away."},"stories":{"type":"integer","description":"Number of Stories; default 4."},"typical_height":{"type":"number","description":"Typical Story Height, in the model's length; default 3 m."},"bottom_height":{"type":"number","description":"Bottom Story Height; default 3 m."},"combine":{"type":"boolean","description":"disallow: Combine into Retained Tower (default) or, with false, Delete."},"keep_in":{"type":"string","description":"delete: Associate Objects with this Tower; left out: Delete All Objects in the Tower."},"objects":{"type":"array","items":{"type":"string"},"description":"assign: frames and areas as Label@Story."}}}""",
            Ask.Changes, Edit, a => (a.TryGetProperty("action", out var x) ? x.GetString() : "") switch
            {
                "allow" => "Allow several towers", "disallow" => "Do not allow several towers", "add" => $"Add tower {Text(a, "tower")}", "copy" => $"Copy tower {Text(a, "tower")}",
                "delete" => $"Delete tower {Text(a, "tower")}", "assign" => $"Assign objects to tower {Text(a, "tower")}", _ => $"Change tower {Text(a, "tower")}",
            }),
    ];

    static string? Text(JsonElement a, string key) => a.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s.Trim() : null;
    static double? Number(JsonElement a, string key) => a.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    static JsonNode Edit(JsonElement a, ICsiLink e)
    {
        var link = e as OfflineEtabs ?? throw new ToolInputException("Towers are changed in the Modeler (no CSI program behind it).");
        if (link.Model.Target is ProgramOptions.Sap2000 or ProgramOptions.Safe) throw new ToolInputException($"{StructuralModel.TargetName(link.Model.Target)} has no towers.");
        var action = Text(a, "action") ?? throw new ToolInputException("Give 'action'.");
        string Need(string key) => Text(a, key) ?? throw new ToolInputException($"Give '{key}'.");
        if (action == "draw_in")
        {
            var name = Text(a, "tower");
            if (name is not null && link.Model.Towers?.Exists(t => t.Name == name) != true) throw new ToolInputException($"There is no tower '{name}'.");
            link.DrawTower = name;
            return Said(link.Model, name is null ? "objects drawn go into the first tower with their levels" : $"objects drawn go into tower {name}");
        }
        return link.Edit(m =>
        {
            try
            {
                var metre = 1 / (ModelUnits.LengthM(m.Units.Length) ?? 1);
                switch (action)
                {
                    case "allow": Towers.Allow(m); return Said(m, $"several towers are allowed; the model is tower {m.Towers![0].Name}");
                    case "disallow":
                        if (m.Towers is null) return Said(m, "the model does not allow several towers");
                        var keep = Text(a, "tower") ?? (m.Towers.Count == 1 ? m.Towers[0].Name : Need("tower"));
                        var combine = !a.TryGetProperty("combine", out var c) || c.ValueKind != JsonValueKind.False;
                        var others = m.Towers.Count - 1;
                        var moved = Towers.Disallow(m, keep, combine);
                        return Said(m, $"several towers are not allowed any more; {keep} is the model" + (others == 0 ? "" : combine ? $", with {moved} objects of the others in it" : $"; {others} deleted with {moved} objects"));
                    case "add":
                        var name = Text(a, "tower") ?? Text(a, "new_name") ?? Next(m);
                        Towers.Add(m, name, (int)(Number(a, "stories") ?? 4), Number(a, "typical_height") ?? Math.Round(3 * metre, 6), Number(a, "bottom_height") ?? Number(a, "typical_height") ?? Math.Round(3 * metre, 6));
                        Look(m, name, a);
                        return Said(m, $"tower {name} added");
                    case "copy":
                        var copy = Text(a, "new_name") ?? Next(m);
                        Towers.Copy(m, Need("tower"), copy);
                        Look(m, copy, a);
                        return Said(m, $"tower {copy} added with the stories and grid systems of {Need("tower")}");
                    case "set":
                        var tower = Need("tower");
                        if (m.Towers?.Exists(t => t.Name == tower) != true) throw new ToolInputException(m.Towers is null ? "The model does not allow several towers: turn on Options > Allow Multiple Towers first." : $"There is no tower '{tower}'. Towers: {string.Join(", ", m.Towers.Select(t => t.Name))}.");
                        if (Text(a, "new_name") is { } to) { Towers.Rename(m, tower, to); tower = to; }
                        Look(m, tower, a);
                        return Said(m, $"tower {tower} changed");
                    case "delete":
                        var into = Text(a, "keep_in");
                        var n = Towers.Delete(m, Need("tower"), into);
                        return Said(m, $"tower {Need("tower")} deleted" + (into is null ? $" with {n} objects" : $"; its {n} objects are in {into}"));
                    case "assign":
                        var objects = a.TryGetProperty("objects", out var o) && o.ValueKind == JsonValueKind.Array ? o.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [];
                        if (objects.Count == 0) throw new ToolInputException("Give 'objects', frames and areas as Label@Story.");
                        var found = new List<(bool, string, string)>();
                        foreach (var x in objects)
                        {
                            var at = x.LastIndexOf('@');
                            var (label, story) = at > 0 ? (x[..at], x[(at + 1)..]) : (x, "");
                            if (m.LineAssigns.Exists(l => l.Label == label && l.Story == story)) found.Add((false, label, story));
                            else if (m.AreaAssigns.Exists(l => l.Label == label && l.Story == story)) found.Add((true, label, story));
                            else throw new ToolInputException($"The model has no frame or area {x}.");
                        }
                        return Said(m, $"{Towers.Assign(m, found, Need("tower"))} objects are in tower {Need("tower")} now, where they stood");
                    default: throw new ToolInputException($"'{action}' is not one of allow, disallow, add, copy, set, delete, assign and draw_in.");
                }
            }
            catch (ArgumentException x) { throw new ToolInputException(x.Message); }
        });
    }

    /// <summary>The name ETABS gives the next tower: T2 after T1.</summary>
    static string Next(StructuralModel m)
    {
        var n = 1;
        while (m.Towers?.Exists(t => t.Name.Equals("T" + n, StringComparison.OrdinalIgnoreCase)) == true) n++;
        return "T" + n;
    }

    static void Look(StructuralModel m, string tower, JsonElement a)
    {
        if (a.TryGetProperty("notes", out var n) && n.ValueKind == JsonValueKind.String) m.Towers!.Find(t => t.Name == tower)!.Notes = n.GetString() is { Length: > 0 } text ? text.ReplaceLineEndings("\r\n") : null;
        if (Text(a, "color") is not { } colour) return;
        var parts = colour.Split(',');
        if (parts.Length != 3 || !parts.All(p => byte.TryParse(p.Trim(), out _))) throw new ToolInputException("Give 'color' as r,g,b, each from 0 to 255.");
        m.Towers!.Find(t => t.Name == tower)!.Color = string.Join(",", parts.Select(p => p.Trim()));
    }

    static JsonNode Said(StructuralModel m, string what) => new JsonObject { ["done"] = what, ["towers"] = List(m) };

    /// <summary>The towers as the form lists them, for model_definitions too; null while several are not allowed.</summary>
    internal static JsonNode? List(StructuralModel m) => m.Towers is null ? null : new JsonArray(m.Towers.Select(t =>
    {
        var levels = Towers.StoriesOf(m, t.Name);
        return (JsonNode)new JsonObject
        {
            ["name"] = t.Name, ["color"] = t.Color, ["notes"] = t.Notes ?? "", ["base"] = new JsonObject { ["name"] = levels[0].Name, ["elevation"] = levels[0].Elevation },
            ["stories"] = new JsonArray(levels.Skip(1).Select(s => (JsonNode)s.Name).ToArray()),
            ["grid_systems"] = new JsonArray(m.MoreGridSystems.Select(g => g.Name).Prepend(m.GridSystem).Where(g => Towers.OfSystem(m, g) == t.Name).Select(g => (JsonNode)g).ToArray()),
        };
    }).ToArray());
}
