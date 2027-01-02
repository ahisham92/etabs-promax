using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The Modeler's Define items beyond materials, sections, patterns, cases and combinations (Ahmed 2026-11-26: every
/// button): Reinforcing Bar Sizes, Frame Section > Modify/Show Rebar, and the definitions kept as rows of the program's
/// own tables (generalized displacements, shell uniform load sets, construction sequence, walking vibrations, panel
/// zones, frame releases, slab and wall layers, wall auto select lists, every hinge definition). Modeler only.
/// </summary>
public static class DefineTools
{
    private static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException("This is the Modeler's own Define item (no CSI program behind it). In a live program use its own Define menu.");

    private static T Core<T>(Func<T> work)
    {
        try { return work(); }
        catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
        catch (EtabsException ex) { throw new ToolInputException(ex.Message); }
    }

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("define_rebar_size",
            "Define > Reinforcing Bar Sizes: adds or changes a bar size (name, area, diameter, in the model's units; new_name gives it another name), or deletes it (delete true).",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"area":{"type":"number"},"diameter":{"type":"number"},"new_name":{"type":"string"},"delete":{"type":"boolean"}}}""",
            Ask.Changes, RebarSize, a => $"Rebar size {a.Text("name")}"),
        new("define_frame_rebar",
            "Define > Frame Sections > Modify/Show Rebar: a concrete section's reinforcement. TYPE Column or Beam. Column: LONGBARMATERIAL CONFINEBARMATERIAL PATTERN (R-n3-n2 or C-n) TRANSREINF (TIES or SPIRAL) DESIGNCHECK (DESIGN or CHECK) COVER LONGBARAREA CONFINEBARAREA CONFINEBARSPACING NUMCONFINEBARS3 NUMCONFINEBARS2. Beam: LONGBARMATERIAL CONFINEBARMATERIAL COVERTOP COVERBOTTOM ATI ABI ATJ ABJ. Only what is given changes. sizes: a column's bar sizes by name (BarSizeLong, BarSizeCorn, BarSizeConf; definition_data gives them as SIZE:...).",
            """{"type":"object","required":["section","values"],"properties":{"section":{"type":"string"},"values":{"type":"object","additionalProperties":{"type":["string","number"]}},"sizes":{"type":"object","additionalProperties":{"type":"string"}}}}""",
            Ask.Changes, FrameRebar, a => $"Rebar of {a.Text("section")}"),
        new("define_table_rows",
            "Define items kept as rows of the program's own definition tables (definition_data lists every table and its fields): generalized displacements, shell uniform load sets, auto construction sequence, walking vibrations, panel zone properties, frame release definitions, slab and wall layers, wall auto select lists, every hinge definition and SAP2000's cable sections (table Cable Section Definitions: Material, Specify Area, Area). Sets the rows of one definition by name; rows [] deletes it.",
            """{"type":"object","required":["table","name","rows"],"properties":{"table":{"type":"string"},"name":{"type":"string"},"names":{"type":"array","items":{"type":"string"},"description":"Several items given the same row in one step; only for a table named SAFE not proven."},"rows":{"type":"array","items":{"type":"object"}}}}""",
            Ask.Changes, TableRows, a => $"{a.Text("table")}: {a.Text("name")}"),
        new("program_forms",
            "Analyze, Design and Options menu forms of the model's program, with the program's own items: each design (Steel Frame, Concrete Frame, Composite Beam, Shear Wall, Concrete Slab, ...) with its code and the codes it has, the Analyze options (active degrees of freedom, SAPFire solver, mesh settings, nonlinear hinges, cracking), and the Options menu forms (Preferences: dimensions/tolerances and graphics; Colors: display and output; Miscellaneous Options). With 'table' it gives that form's items (field, the name the program shows, value; blank = the program's default). With 'code' it gives the preferences form of that design's code.",
            """{"type":"object","properties":{"table":{"type":"string"},"design":{"type":"string"},"code":{"type":"string"}}}""",
            Ask.Never, Forms),
        new("set_program_form",
            "Sets a form of the Analyze, Design or Options menu (program_forms lists them): 'design' with 'code' sets that design's code (Design > ... > View/Revise Preferences, Design Code); 'table' with 'values' (item by field or by the name the program shows; blank = the program's default) sets that form's items, e.g. a design code's preferences or Analyze > Set Active Degrees of Freedom. Designs that keep their preferences on .e2k lines: 'design' with 'items' {'e2k:WORD': value} sets a word of the design's .e2k preference lines (blank removes it), {'kept:Item': value} an item the program's form has outside its table and known .e2k words.",
            """{"type":"object","properties":{"design":{"type":"string"},"code":{"type":"string"},"table":{"type":"string"},"items":{"type":"object","additionalProperties":{"type":"string"}},"values":{"type":"object","additionalProperties":{"type":["string","number","boolean"]}}}}""",
            Ask.Changes, SetForm, a => a.Text("table") is { Length: > 0 } t ? t : $"{a.Text("design")} design code {a.Text("code")}"),
        new("definition_data",
            "Reads the Define items above: rebar sizes, each concrete section's rebar, the definition tables with their fields, and the rows the model has.",
            """{"type":"object","properties":{"file_links":{"type":"boolean","description":"Also the rows of the link properties as the opened model file holds them"}}}""",
            Ask.Never, Read),
    ];

    private static JsonObject FormJson(StructuralModel m, string table) => new()
    {
        ["table"] = table,
        ["items"] = new JsonArray(ProgramForms.Values(m, table).Select(v => (JsonNode)new JsonObject { ["field"] = v.Field.Key, ["name"] = v.Field.Label, ["value"] = v.Value }).ToArray()),
    };

    private static JsonNode Forms(JsonElement a, ICsiLink e)
    {
        var m = Offline(e).Model;
        if (a.Text("table") is { Length: > 0 } table) return Core(() => FormJson(m, table));
        if (ProgramForms.ObjectKept.Contains(a.Text("design") ?? "")) return new JsonObject { ["kept"] = new JsonObject(ProgramForms.PreferenceExtras(m, a.Text("design")!).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))) };
        if (a.Text("design") is { Length: > 0 } kind)
        {
            var d = Core(() => ProgramForms.Design(m.Target, kind));
            var code = a.Text("code") is { Length: > 0 } c ? c : ProgramForms.Code(m, kind);
            if (code.Length == 0) code = ProgramForms.CodesFor(m, kind).FirstOrDefault() ?? "";
            var form = Core(() => FormJson(m, d.TablePrefix + code));
            // ETABS keeps every preference on its .e2k lines too, and some only there: the form reads them.
            form["e2k"] = new JsonObject(ProgramForms.E2kPreferences(m, kind).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)));
            // The items ETABS's table has no field for, as the file holds them, under what the engineer set.
            var kept = ProgramForms.HeldLabels(m, kind);
            foreach (var (item, value) in ProgramForms.PreferenceExtras(m, kind)) kept[item] = value;
            form["kept"] = new JsonObject(kept.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)));
            // The fields the file itself holds: the program's default set over one is a value, not a blank.
            form["held"] = new JsonArray(ProgramForms.HeldFields(m, d.TablePrefix + code).Select(x => (JsonNode)x).ToArray());
            // What each field is picked from, for the form of a code no picture shows.
            form["picks"] = new JsonObject(CsiProMax.ProgramFiles.EdbModel.PreferenceChoices(m, d.Kind, code).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)new JsonArray(x.Value.Select(v => (JsonNode)v).ToArray()))));
            return form;
        }
        return new JsonObject
        {
            ["designs"] = new JsonArray(ProgramForms.Designs(m.Target).Select(d => (JsonNode)new JsonObject
            {
                ["design"] = d.Kind, ["name"] = d.Name, ["code"] = ProgramForms.Code(m, d.Kind), ["table_prefix"] = d.TablePrefix,
                ["codes"] = new JsonArray(ProgramForms.CodesFor(m, d.Kind).Select(c => (JsonNode)c).ToArray()),
                ["overwrites"] = new JsonArray(ProgramForms.OverwriteTables(m.Target, d.Kind, ProgramForms.Code(m, d.Kind) is { Length: > 0 } oc ? oc : ProgramForms.CodesFor(m, d.Kind).FirstOrDefault() ?? "").Select(t => (JsonNode)t).ToArray()),
            }).ToArray()),
            ["analysis"] = new JsonArray(ProgramForms.AnalysisForms(m.Target).Select(f => (JsonNode)new JsonObject { ["item"] = f.Item, ["table"] = f.Table, ["set"] = ProgramForms.Values(m, f.Table).Count(v => v.Value.Length > 0) }).ToArray()),
            ["options"] = new JsonArray(ProgramForms.OptionForms(m.Target).Select(f => (JsonNode)new JsonObject { ["group"] = f.Group, ["item"] = f.Item, ["table"] = f.Table, ["set"] = ProgramForms.Values(m, f.Table).Count(v => v.Value.Length > 0) }).ToArray()),
        };
    }

    private static JsonNode SetForm(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var table = a.Text("table") ?? "";
        var kind = a.Text("design") ?? "";
        var code = a.Text("code") ?? "";
        var items = new Dictionary<string, string>(StringComparer.Ordinal);
        if (a.TryGetProperty("items", out var it) && it.ValueKind == JsonValueKind.Object)
            foreach (var p in it.EnumerateObject()) items[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString();
        if (items.Count > 0 && kind.Length == 0) throw new ToolInputException("Give 'design' with 'items'.");
        if (table.Length == 0 && items.Count == 0 && (kind.Length == 0 || code.Length == 0)) throw new ToolInputException("Give 'table' with 'values', or 'design' with 'code'.");
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (a.TryGetProperty("values", out var v) && v.ValueKind == JsonValueKind.Object)
            foreach (var p in v.EnumerateObject())
                values[p.Name] = p.Value.ValueKind switch { JsonValueKind.String => p.Value.GetString() ?? "", JsonValueKind.True => "Yes", JsonValueKind.False => "No", _ => p.Value.ToString() };
        if (table.Length > 0 && values.Count == 0) throw new ToolInputException("Give the form's 'values'.");
        // Checked whole on a copy first: a refusal leaves the model as it was.
        Core(() =>
        {
            var copy = ModelFile.FromJson(ModelFile.ToJson(link.Model));
            if (kind.Length > 0 && code.Length > 0) ProgramForms.NeedsCode(link.Model, kind, code);
            if (kind.Length > 0 && code.Length > 0) ProgramForms.SetCode(copy, kind, code);
            if (table.Length > 0) ProgramForms.Set(copy, table, values);
            if (items.Count > 0) ProgramForms.SetPreferenceItems(copy, kind, items);
            return 0;
        });
        return Core(() => link.Edit(m =>
        {
            var o = new JsonObject();
            if (kind.Length > 0 && code.Length > 0) { ProgramForms.SetCode(m, kind, code); o["design"] = kind; o["code"] = ProgramForms.Code(m, kind); if (kind == "shear_wall" && code.Trim().Equals(ProgramForms.CompositeWallCode, StringComparison.OrdinalIgnoreCase)) o["note"] = ProgramForms.CompositeWallNote(m); }
            if (table.Length > 0) { ProgramForms.Set(m, table, values); o["form"] = FormJson(m, table); }
            if (items.Count > 0) { ProgramForms.SetPreferenceItems(m, kind, items); o["items"] = items.Count; }
            return (JsonNode)o;
        }));
    }

    private static JsonNode RebarSize(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var name = a.Need("name").Trim();
        var delete = a.TryGetProperty("delete", out var d) && d.ValueKind == JsonValueKind.True;
        if (delete && !DefineTables.RebarSizes(link.Model).Exists(x => x.Name == name)) throw new ToolInputException($"There is no bar size '{name}'.");
        double? area = delete ? null : a.Number("area"), dia = delete ? null : a.Number("diameter");
        return Core(() => link.Edit(m =>
        {
            DefineTables.SetRebarSize(m, name, area, dia, a.Text("new_name", "").Trim());
            return (JsonNode)new JsonObject { [delete ? "deleted" : "bar"] = name };
        }));
    }

    private static JsonNode FrameRebar(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var section = a.Need("section");
        if (!a.TryGetProperty("values", out var v) || v.ValueKind != JsonValueKind.Object) throw new ToolInputException("values is {keyword: value}.");
        var values = v.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText(), StringComparer.Ordinal);
        if (values.Count == 0) throw new ToolInputException("Give what to change in values.");
        var sizes = a.TryGetProperty("sizes", out var z) && z.ValueKind == JsonValueKind.Object
            ? z.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : throw new ToolInputException($"sizes.{p.Name} is a bar size's name.")) : null;
        // SAP2000 gives a round column a circle of bars only: told here, before the model is changed, and not at the save.
        if (link.Model.Target == ProgramOptions.Sap2000 && link.Model.FrameSections.Find(x => x.Name == section)?.Shape == "Concrete Circle"
            && values.FirstOrDefault(x => x.Key.Equals("PATTERN", StringComparison.OrdinalIgnoreCase)).Value is { } bars && bars.StartsWith("R-", StringComparison.OrdinalIgnoreCase))
            throw new ToolInputException($"{section} is a round column: its bars stand in a circle. Give PATTERN as C-n, n bars.");
        return Core(() => link.Edit(m =>
        {
            DefineTables.SetRebar(m, section, values);
            if (sizes is not null) DefineTables.SetBarSizes(m, section, sizes);
            return (JsonNode)new JsonObject { ["section"] = section, ["rebar"] = Obj(DefineTables.Rebar(m, section)!) };
        }));
    }

    private static JsonNode TableRows(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var table = a.Need("table");
        if (StructureExtras.IsLinkTable(table) && PropertyDefs.UnreadLink(link.Model, a.Need("name").Trim()) is { } unread && a.TryGetProperty("rows", out var givenRows) && givenRows.ValueKind == JsonValueKind.Array && givenRows.GetArrayLength() > 0)
            throw new ToolInputException(unread);
        // Convert Auto To User Prop, on a hinge ETABS made for a wall (its .EDB before and after, WALLHINGE of 2026-12-31).
        if (table == GeneratedHinge.Table)
        {
            var hinge = a.Need("name").Trim();
            var asked = a.TryGetProperty("rows", out var what) && what.ValueKind == JsonValueKind.Array ? what.EnumerateArray().ToList() : [];
            string Of(JsonElement x, string key) => x.TryGetProperty(key, out var v) ? v.ToString().Trim() : "";
            double Num(JsonElement x, string key) => E2kText.TryNumber(Of(x, key), out var v) ? v : throw new ToolInputException($"A fiber's {key} is a number.");
            var (act, to) = asked.Count == 0 ? ("Convert", "") : (Of(asked[0], "Do"), Of(asked[0], "To"));
            return Core(() => link.Edit(m =>
            {
                try
                {
                    if (act == "Convert") { if (!GeneratedHinges.Convert(m, hinge)) throw new ToolInputException($"The model has no hinge {hinge} the program made for a wall as it is now."); }
                    else if (act == "Copy") GeneratedHinges.Copy(m, hinge, to);
                    else if (act == "Delete") GeneratedHinges.Delete(m, hinge);
                    else if (act == "Rename") GeneratedHinges.Rename(m, hinge, to);
                    else if (act == "Fibers") GeneratedHinges.SetFibers(m, hinge, [.. asked.Skip(1).Select(x => new GeneratedFiber(Num(x, "Area"), Num(x, "Coord2"), Of(x, "Material"), long.TryParse(Of(x, "Color"), out var c) ? c : 0))]);
                    else throw new ToolInputException($"'{act}' is not Convert, Copy, Rename, Fibers or Delete.");
                }
                catch (ArgumentException x) { throw new ToolInputException(x.Message); }
                return (JsonNode)new JsonObject { ["table"] = table, ["name"] = to.Length > 0 ? to : hinge, ["user"] = true };
            }));
        }
        // What SAFE's forms set that no save of SAFE shows a place for (Ahmed 2026-12-23): kept by the Engine, said at each save.
        if (SafeKept.Full(table) is { } kept)
        {
            if (link.Model.Target != ProgramOptions.Safe) throw new ToolInputException($"'{kept}' is for a {StructuralModel.TargetName(ProgramOptions.Safe)} model only.");
            using var given = JsonDocument.Parse(new JsonObject { ["tables"] = new JsonObject { [table] = JsonNode.Parse(a.GetProperty("rows").GetRawText()) } }.ToJsonString());
            var set = PropertyTools.AssignRows(given.RootElement)![table];
            var names = a.Texts("names") is { Count: > 0 } several ? several.ToList() : [a.Text("name")];
            return Core(() => link.Edit(m => { foreach (var n in names) SafeKept.Set(m, kept, n, set); return (JsonNode)new JsonObject { ["table"] = kept, ["name"] = a.Text("name"), ["rows"] = set.Count, ["not_proven"] = true }; }));
        }
        // SAFE's staged construction case is one of the model's cases, not rows beside it (Ahmed 2026-12-23; StagedCases.cs).
        if (link.Model.Target == ProgramOptions.Safe && DefineTables.FullName(table) == StagedCases.Table)
        {
            using var staged = JsonDocument.Parse(new JsonObject { ["tables"] = new JsonObject { [table] = JsonNode.Parse(a.GetProperty("rows").GetRawText()) } }.ToJsonString());
            var stages = PropertyTools.AssignRows(staged.RootElement)![table];
            return Core(() => link.Edit(m => { StagedCases.Set(m, a.Need("name").Trim(), stages, a.Text("was")); return (JsonNode)new JsonObject { ["table"] = StagedCases.Table, ["name"] = a.Need("name").Trim(), ["rows"] = stages.Count }; }));
        }
        // A SAFE model takes none of what SAFE has not (hinges, nonlinear links, functions, auto lateral loads, response
        // spectrum or history cases, load sets): Ahmed 2026-12-17, the SAFE every-command test.
        if (ToolPrograms.SafeTableRefusal(link.Model.Target, DefineTables.FullName(table) ?? table) is { } noSafe) throw new ToolInputException(noSafe);
        // A one-row options table of SAFE's (preferences, analysis options) has no definition name.
        var name = SafeTables.Full(table) is { } safe && SafeTables.KeyField(safe) is null ? a.Text("name").Trim() : a.Need("name").Trim();
        if (!a.TryGetProperty("rows", out var r) || r.ValueKind != JsonValueKind.Array) throw new ToolInputException("rows is a list of {field: value}.");
        using var wrap = JsonDocument.Parse(new JsonObject { ["tables"] = new JsonObject { [table] = JsonNode.Parse(r.GetRawText()) } }.ToJsonString());
        var rows = PropertyTools.AssignRows(wrap.RootElement)![table];
        // A pier's or spandrel's force acceptance criteria: only what the type uses, as ETABS's own table (Ahmed 2026-12-31).
        if (WallAcceptance.Is(table))
        {
            if (rows.FirstOrDefault(x => x.GetValueOrDefault("Story") is { Length: > 0 } st && link.Model.Stories.All(s => s.Name != st)) is { } lost) throw new ToolInputException($"The model has no story {lost["Story"]}.");
            var pier = WallAcceptance.Table(true).Equals(table, StringComparison.OrdinalIgnoreCase);
            foreach (var x in rows) x[WallAcceptance.Key(pier)] = name;
            try { rows = WallAcceptance.Checked(table, rows); } catch (ArgumentException x) { throw new ToolInputException(x.Message); }
        }
        // SAP2000's link form starts with a General row that names the link's type: on a SAFE model only a Linear one is
        // taken (SAFE's links are linear; the damper and rubber isolator steps failed on Ehab's SAFE 20.1 file, Ahmed 2026-12-17).
        if (DefineTables.FullName(table) == DefineTables.SapLinkGeneral && rows.FirstOrDefault(x => x.GetValueOrDefault("LinkType") is { } t && !t.Equals("Linear", StringComparison.OrdinalIgnoreCase)) is { } nonlinear
            && ToolPrograms.SafeTableRefusal(link.Model.Target, "Link Property Definitions 99 - " + nonlinear["LinkType"]) is { } noLink)
            throw new ToolInputException(noLink);
        // An ETABS model takes only ETABS's own tables (Ahmed 2026-12-05 "exactly the ETABS input as is"): SAP2000's and
        // SAFE's own tables (cable, solid, area sections, joint patterns, "Hinges Def", "SAFE | ...") are refused on it.
        if (DefineTables.FullName(table) is { } own && link.Model.Target is ProgramOptions.Etabs or "" && !ProgramOptions.HasDefinitionTable(ProgramOptions.Etabs, own))
            throw new ToolInputException($"{StructuralModel.TargetName(ProgramOptions.Etabs)} has no table '{own}': it is another program's. Make the model for that program first (set_model_program).");
        // And a SAP2000 model only SAP2000's: an ETABS table (an ETABS hinge definition, "Hinge Definitions - Moment M3")
        // was kept only in the Engine and never reached the .SDB (every-command test on P01 and Model-B, 2026-12-06).
        if (DefineTables.FullName(table) is { } sapOwn && link.Model.Target == ProgramOptions.Sap2000 && !ProgramOptions.HasDefinitionTable(ProgramOptions.Sap2000, sapOwn))
            throw new ToolInputException($"{StructuralModel.TargetName(ProgramOptions.Sap2000)} has no table '{sapOwn}': it is another program's. Make the model for that program first (set_model_program).");
        // SAFE's linear static case starts unstressed or from a nonlinear case ("Initial Condition" in its own Load Case
        // Definitions - Linear Static table, SAFE 20.1 and 22.7 exports): it has no Preset P-Delta stiffness, which a SAFE
        // model kept only in the Engine (silent drop, SAFE every-command test on Ehab's SAFE 20.1 file, Ahmed 2026-12-17).
        if (link.Model.Target == ProgramOptions.Safe && DefineTables.FullName(table) is { } ls && ls.Equals("Load Case Definitions - Linear Static", StringComparison.OrdinalIgnoreCase)
            && rows.Any(x => x.GetValueOrDefault("StiffType") is { } st && st.Contains("P-Delta", StringComparison.OrdinalIgnoreCase)))
            throw new ToolInputException($"{StructuralModel.TargetName(ProgramOptions.Safe)} has no Preset P-Delta stiffness: its linear static case starts unstressed or from a nonlinear case. Leave StiffType out on a {StructuralModel.TargetName(ProgramOptions.Safe)} model.");
        // A SAP2000 link's direction rows (02 - Linear, 04 - Damper ...) belong to a link its 01 - General row names, as the
        // Link/Support Property Data form gives the type first: rows for a link with no such row were kept in the Engine
        // and never written (define_table_rows CPM-SLLIN on P01 and Model-B, 0.4.113 SAP2000 report bug 2, Ehab 2026-12-07).
        var sapLinkType = link.Model.Target == ProgramOptions.Sap2000 && DefineTables.FullName(table) is { } lt && DefineTables.SapLinkTypeTables.Values.Contains(lt, StringComparer.OrdinalIgnoreCase);
        if (sapLinkType && rows.Count > 0 && !DefineTables.HasRow(link.Model, DefineTables.SapLinkGeneral, name))
            throw new ToolInputException($"Link property {name} has no '{DefineTables.SapLinkGeneral}' row: give that row first (its Link Type, mass and weight), as {StructuralModel.TargetName(ProgramOptions.Sap2000)}'s Link/Support Property Data form does, then its directions.");
        if (sapLinkType && rows.Count > 0 && link.Model.DefinitionTables?.GetValueOrDefault(DefineTables.SapLinkGeneral)?.Find(x => x.GetValueOrDefault("Link") == name)?.GetValueOrDefault("LinkType") is { } linkType
            && !string.Equals(DefineTables.SapLinkTypeTables.GetValueOrDefault(linkType), DefineTables.FullName(table), StringComparison.OrdinalIgnoreCase))
            throw new ToolInputException($"Link property {name} is a {linkType} link: its directions go in '{DefineTables.SapLinkTypeTables.GetValueOrDefault(linkType) ?? "its type's table"}', not '{DefineTables.FullName(table)}'.");
        return Core(() => link.Edit(m =>
        {
            DefineTables.Set(m, table, name, rows);
            var full = DefineTables.FullName(table)!;
            if (full == DefineTables.SapFrameGeneral || full == DefineTables.SapAreaSections) DefineTables.SyncSapSection(m, full, name);
            else if (full == DefineTables.SapLinkGeneral || sapLinkType) DefineTables.SyncSapLink(m, name);
            else if (EtabsLinkTables.IsTypeTable(full)) EtabsLinkTables.Sync(m, name);
            var key = DefineTables.KeyField(full);
            return (JsonNode)new JsonObject { ["table"] = full, ["name"] = name, ["rows"] = m.DefinitionTables?.GetValueOrDefault(full)?.Count(x => key.Length == 0 || x.GetValueOrDefault(key) == name) ?? 0 };
        }));
    }

    private static JsonObject Obj(IReadOnlyDictionary<string, string> d) => new(d.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value)));

    private static JsonNode Read(JsonElement a, ICsiLink e)
    {
        var m = Offline(e).Model;
        var sections = new JsonObject();
        foreach (var s in m.FrameSections)
            if (DefineTables.Rebar(m, s.Name) is { } r) sections[s.Name] = Obj(new Dictionary<string, string>(r).Concat(DefineTables.BarSizes(s).Select(kv => KeyValuePair.Create("SIZE:" + kv.Key, kv.Value))).ToDictionary());
        var tables = new JsonObject();
        // The shear wall overwrites only for the code the shear wall design has now (each code has its own table).
        var walls = ProgramForms.Designs(m.Target).Any(d => d.Kind == "shear_wall") ? ProgramForms.OverwriteTables(m.Target, "shear_wall", ProgramForms.Code(m, "shear_wall") is { Length: > 0 } wc ? wc : ProgramForms.Codes(m.Target, "shear_wall").FirstOrDefault() ?? "") : [];
        // A model with composite walls has their pier overwrites beside the code's own (2026-12-24).
        if (m.Target == ProgramOptions.Etabs && m.ShellSections.Any(s => s.IsWall && s.Get("MODELINGTYPE") == "Composite")) walls = [.. walls, .. ProgramForms.OverwriteTables(m.Target, "shear_wall", ProgramForms.CompositeWallCode)];
        foreach (var name in DefineTables.Tables.Keys.Where(t => ProgramOptions.HasDefinitionTable(m.Target, t) && (!ProgramForms.IsWallOverwrite(t) || walls.Contains(t))))
            tables[name] = new JsonObject
            {
                ["fields"] = new JsonArray(DefineTables.FieldsFor(m.Target, name).Select(f => (JsonNode)new JsonArray(f.Key, f.Label)).ToArray()),
                // ETABS's panel zones are the model's own lines, so the form lists the ones of the file as well as those it made.
                ["rows"] = new JsonArray((m.Target == ProgramOptions.Etabs && name is PanelZoneDefs.Table or PanelZoneDefs.NonlinearTable ? PanelZoneDefs.Rows(m, name) : m.DefinitionTables?.GetValueOrDefault(name) ?? []).Select(x => (JsonNode)Obj(x)).ToArray()),
            };
        // The Link Properties form also shows what only the file holds of a link (FileLinkRows); a file that can't be read leaves it as the model has it.
        if (a.Flag("file_links") && m.Target != ProgramOptions.Sap2000 && e is OfflineEtabs { FilePath: { Length: > 0 } path } && path.EndsWith("DB", StringComparison.OrdinalIgnoreCase))
        {
            var held = new Dictionary<string, List<Dictionary<string, string>>>();
            try { held = CsiProMax.ProgramFiles.EdbSave.FileLinkRows(path, m); } catch (Exception x) when (x is not OutOfMemoryException) { }
            foreach (var (t, list) in held)
                if (tables[t] is JsonObject to) foreach (var r in list) to["rows"]!.AsArray().Add((JsonNode)Obj(r));
        }
        // The hinges ETABS made for walls, as its file has them (Show Generated Props), and the walls it has made none for yet.
        if (GeneratedHinges.Current(m) is { Count: > 0 } made)
            tables[GeneratedHinge.Table] = new JsonObject
            {
                ["rows"] = new JsonArray(made.SelectMany(h => h.Fibers.Select((f, i) => (JsonNode)new JsonObject
                {
                    ["Name"] = h.Name, ["AssignHinge"] = h.User ? "N.A." : "Auto", ["FiberNum"] = $"{i + 1}", ["Area"] = E2kText.Number(f.Area), ["Coord2"] = E2kText.Number(f.Coord2), ["Material"] = f.Material, ["SSCurve"] = "", ["Color"] = E2kText.Number(f.Color),
                })).ToArray()),
                ["walls"] = new JsonObject(made.Select(h => KeyValuePair.Create(h.Name, (JsonNode?)new JsonObject { ["label"] = h.Area, ["name"] = h.AreaName, ["story"] = h.Story, ["length"] = h.Length, ["thickness"] = h.Thickness, ["user"] = h.User }))),
            };
        var waiting = GeneratedHinges.Waiting(m);
        // SAFE's staged construction cases, from the cases themselves: its model keeps no rows of them (StagedCases.cs).
        var staged = m.Target != ProgramOptions.Safe ? null : new JsonObject
        {
            ["fields"] = new JsonArray(DefineTables.FieldsFor(m.Target, StagedCases.Table).Select(f => (JsonNode)new JsonArray(f.Key, f.Label)).ToArray()),
            ["rows"] = new JsonArray(StagedCases.Rows(m).Select(x => (JsonNode)Obj(x)).ToArray()),
        };
        // SAFE's own definition and option tables (the Engine's SAFE forms): every one SAFE writes, with SAFE's field names
        // (as [name, name]; the rows are kept by them), the API key of each field, the choices SAFE wrote, the rows the forms
        // set, and the rows of SAFE's own file the model was read from (file_rows: what SAFE has where a form set nothing).
        if (m.Target == ProgramOptions.Safe)
            foreach (var t in SafeTables.FormTables)
            {
                var full = SafeTables.Prefix + t;
                tables[full] = new JsonObject
                {
                    ["fields"] = new JsonArray(SafeTables.All[t].Select(f => (JsonNode)new JsonArray(f.Label, f.Label)).ToArray()),
                    ["keys"] = new JsonArray(SafeTables.All[t].Select(f => (JsonNode)f.Key).ToArray()),
                    ["key_field"] = SafeTables.KeyField(full),
                    ["choices"] = new JsonObject(SafeTables.Seen[t].Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)new JsonArray(kv.Value.Select(v => (JsonNode)v).ToArray())))),
                    ["rows"] = new JsonArray((m.DefinitionTables?.GetValueOrDefault(full) ?? []).Select(x => (JsonNode)Obj(x)).ToArray()),
                    ["file_rows"] = new JsonArray((m.Kept?.GetValueOrDefault("model|SAFE SOURCE|" + t.ToUpperInvariant()) ?? []).Select(x => (JsonNode)Obj(x)).ToArray()),
                };
            }
        if (m.Target == ProgramOptions.Safe)
            foreach (var (t, fields) in SafeKept.Tables)
                tables[SafeKept.Prefix + t] = new JsonObject
                {
                    ["fields"] = new JsonArray(fields.Where(x => x.Length > 0).Select(x => (JsonNode)new JsonArray(x, x)).ToArray()),
                    ["rows"] = new JsonArray((m.DefinitionTables?.GetValueOrDefault(SafeKept.Prefix + t) ?? []).Select(x => (JsonNode)Obj(x)).ToArray()),
                };
        // SAP2000's own load tables (Define > Load Patterns, Load Cases, Load Combinations) the model has rows of.
        if (m.Target == ProgramOptions.Sap2000)
            foreach (var (name, rows) in (m.DefinitionTables ?? []).Where(t => SapLoadTables.Has(t.Key)))
                tables[name] = new JsonObject
                {
                    ["fields"] = new JsonArray(SapLoadTables.Fields[name].Select(f => (JsonNode)new JsonArray(f, f)).ToArray()),
                    ["rows"] = new JsonArray(rows.Select(x => (JsonNode)Obj(x)).ToArray()),
                };
        return new JsonObject
        {
            ["program"] = m.Target,
            ["staged_cases"] = staged,
            ["rebar_sizes"] = new JsonArray(DefineTables.RebarSizes(m).Select(x => (JsonNode)new JsonObject { ["name"] = x.Name, ["area"] = x.Area, ["diameter"] = x.Diameter }).ToArray()),
            ["section_rebar"] = sections,
            ["tables"] = tables,
            ["generated_waiting"] = waiting.Count > 0 ? new JsonArray(waiting.Select(w => (JsonNode)w).ToArray()) : null,
            // SAP2000's load tables' fields (its load forms lay them out), the key first.
            ["sap_load_fields"] = m.Target == ProgramOptions.Sap2000 ? new JsonObject(SapLoadTables.Fields.Select(f => KeyValuePair.Create(f.Key, (JsonNode?)new JsonArray(f.Value.Select(x => (JsonNode)x).ToArray())))) : null,
        };
    }
}
