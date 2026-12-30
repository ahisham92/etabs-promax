using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The commands of ETABS's and SAP2000's Design menu that pick something: Select Design Groups, Select Design Combinations,
/// Overwrite Frame Design Procedure and Lateral Bracing, and SAP2000's displacement and time period targets. Until 2026-12-30
/// the Engine's forms said they had set these and the save lost them (every-button sweep, Ahmed's ask); they now go where the
/// program keeps them (DesignSelections). ETABS's targets are define_table_rows' own tables.
/// </summary>
public static class DesignMenuTools
{
    static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException("This is the Engine's own Design menu (no CSI program behind it). In a live program use its own Design menu.");

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("design_menu",
            "What the Design menu's own commands have picked in the model, for ETABS and SAP2000: each design's combinations by list (Strength, Deflection; SAP2000's concrete also Crack Width) and design groups, the frames whose design procedure is overwritten, the lateral bracing given to frames, and SAP2000's displacement and time period targets.",
            """{"type":"object","properties":{}}""",
            Ask.Never, (a, e) => Read(Offline(e).Model)),
        new("set_design_menu",
            "Sets what the Design menu's own commands pick. 'design' (steel, concrete, composite, composite_column, joist, shear_wall, slab, connection; SAP2000: steel, concrete, aluminum, cold_formed) with 'combinations' {\"Strength\":[names],\"Deflection\":[names]} is Select Design Combinations, the lists given being the whole choice; with 'groups' [names] Select Design Groups. 'procedure' with 'frames' (label@story) is Overwrite Frame Design Procedure (Program Determined, Steel Frame Design, Concrete Frame Design, Composite Beam Design, Composite Column Design, Steel Joist Design, No Design; SAP2000: Program Determined, No Design). 'bracing' {title:{\"point\":[rows],\"uniform\":[rows]}} with 'frames' is Lateral Bracing by the program's own table fields (Type Top/Bottom/All, DistType Relative/Absolute, RelDist/AbsDist; empty lists = Program Determined); titles: Lateral Bracing, and a composite beam's Construction Bracing and Strength Bracing. 'studs' [rows] with 'frames' is a composite beam's additional sections with studs. SAP2000's 'displacement_targets' and 'period_targets' are the whole list of rows by SAP2000's own fields.",
            """{"type":"object","properties":{"design":{"type":"string"},"combinations":{"type":"object","additionalProperties":{"type":"array","items":{"type":"string"}}},"groups":{"type":"array","items":{"type":"string"}},"procedure":{"type":"string"},"frames":{"type":"array","items":{"type":"string"}},"bracing":{"type":"object"},"studs":{"type":"array","items":{"type":"object"}},"displacement_targets":{"type":"array","items":{"type":"object"}},"period_targets":{"type":"array","items":{"type":"object"}}}}""",
            Ask.Changes, Set, Says),
    ];

    static string Says(JsonElement a) => a.Text("procedure") is { Length: > 0 } p ? $"Design procedure of {a.Texts("frames").Count} frames: {p}"
        : Has(a, "bracing") ? $"Lateral bracing of {a.Texts("frames").Count} frames" : Has(a, "studs") ? $"Stud sections of {a.Texts("frames").Count} beams"
        : a.Text("design") is { Length: > 0 } d ? $"Design {(Has(a, "groups") ? "groups" : "combinations")}: {d}" : "Design targets";

    static bool Has(JsonElement a, string name) => a.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.Array or JsonValueKind.Object;

    /// <summary>The designs of the model's program with combinations or groups of their own.</summary>
    static IEnumerable<DesignSelections.Kind> Kinds(StructuralModel m) => DesignSelections.Kinds.Where(k => m.Target == ProgramOptions.Sap2000 ? k.SapCombo.Length > 0 : k.Place > 0);

    static JsonArray Names(IEnumerable<string> names) => new([.. names.Select(n => (JsonNode)n)]);
    static JsonArray Rows(IEnumerable<IReadOnlyDictionary<string, string>> rows) => new([.. rows.Select(r => (JsonNode)new JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))))]);

    static (string Title, string Point, string Uniform)[] Bracing(StructuralModel m) => m.Target == ProgramOptions.Sap2000
        ? [("Lateral Bracing", DesignSelections.SapBracingPoint, DesignSelections.SapBracingUniform)] : [.. DesignSelections.EtabsBracing.Select(b => (b.Title, b.Point, b.Uniform))];

    static JsonNode Read(StructuralModel m)
    {
        var sap = m.Target == ProgramOptions.Sap2000;
        var designs = new JsonObject();
        foreach (var k in Kinds(m))
            designs[k.Key] = new JsonObject
            {
                ["combinations"] = new JsonObject(DesignSelections.Types(m, k).Select(t => KeyValuePair.Create(t, (JsonNode?)Names(m.Combos.Where(c => DesignSelections.TypeOf(m, c, k) == t).Select(c => c.Name))))),
                ["has_groups"] = DesignSelections.HasGroups(m, k),
                ["groups"] = DesignSelections.HasGroups(m, k) ? Names(DesignSelections.Groups(m, k)) : null,
            };
        var (procedures, bracing, studs) = (new JsonObject(), new JsonObject(), new JsonObject());
        foreach (var a in m.LineAssigns)
        {
            var name = a.Label + "@" + a.Story;
            if (DesignSelections.ProcedureOf(m, a) is var p && p != "Program Determined") procedures[name] = p;
            var given = Bracing(m).Where(b => AssignTables.Rows(a, b.Point).Count + AssignTables.Rows(a, b.Uniform).Count > 0)
                .Select(b => KeyValuePair.Create(b.Title, (JsonNode?)new JsonObject { ["point"] = Rows(AssignTables.Rows(a, b.Point)), ["uniform"] = Rows(AssignTables.Rows(a, b.Uniform)) })).ToList();
            if (given.Count > 0) bracing[name] = new JsonObject(given);
            if (!sap && AssignTables.Rows(a, DesignSelections.AddedStuds) is { Count: > 0 } s) studs[name] = Rows(s);
        }
        return new JsonObject
        {
            ["designs"] = designs, ["procedures"] = Names(DesignSelections.Procedures(m)), ["procedure_of"] = procedures, ["bracing"] = bracing, ["studs"] = studs,
            ["displacement_targets"] = sap ? Rows(DesignSelections.SapTargets(m, false)) : null, ["period_targets"] = sap ? Rows(DesignSelections.SapTargets(m, true)) : null,
        };
    }

    static List<Dictionary<string, string>> RowsOf(JsonElement rows, string[] fields, string what)
    {
        if (rows.ValueKind != JsonValueKind.Array) throw new ToolInputException($"{what} is a list of rows.");
        return [.. rows.EnumerateArray().Select(r => r.ValueKind != JsonValueKind.Object ? throw new ToolInputException($"A row of {what} is an object of fields.") : r.EnumerateObject().ToDictionary(
            f => Array.Find(fields, x => x.Equals(f.Name, StringComparison.OrdinalIgnoreCase)) ?? throw new ToolInputException($"{what} has no field '{f.Name}'. Its fields: {string.Join(", ", fields)}."),
            f => (f.Value.ValueKind == JsonValueKind.String ? f.Value.GetString() ?? "" : f.Value.ToString()).Trim()))];
    }

    static JsonNode Set(JsonElement a, ICsiLink e) => Offline(e).Edit<JsonNode>(m =>
    {
        var done = new JsonArray();
        try
        {
            var frames = a.Texts("frames").Select(f => m.LineAssigns.Find(x => x.Label + "@" + x.Story == f) ?? throw new ToolInputException($"There is no frame {f}.")).ToList();
            void NeedFrames() { if (frames.Count == 0) throw new ToolInputException("Name the frames, as label@story."); }
            if (Has(a, "combinations") || Has(a, "groups"))
            {
                var k = Kinds(m).FirstOrDefault(x => x.Key == a.Text("design")) ?? throw new ToolInputException($"design is one of {string.Join(", ", Kinds(m).Select(x => x.Key))}.");
                if (a.TryGetProperty("combinations", out var combos) && combos.ValueKind == JsonValueKind.Object)
                {
                    DesignSelections.SetCombinations(m, k, combos.EnumerateObject().ToDictionary(t => t.Name, t => (IReadOnlyList<string>)combos.Texts(t.Name)));
                    done.Add($"{k.Word} design combinations");
                }
                if (Has(a, "groups")) { DesignSelections.SetGroups(m, k, a.Texts("groups")); done.Add($"{k.Word} design groups"); }
            }
            if (a.Text("procedure") is { Length: > 0 } procedure)
            {
                NeedFrames();
                foreach (var f in frames) DesignSelections.SetProcedure(m, f, procedure);
                done.Add("design procedure");
            }
            if (a.TryGetProperty("bracing", out var bracing) && bracing.ValueKind == JsonValueKind.Object)
            {
                NeedFrames();
                foreach (var part in bracing.EnumerateObject())
                {
                    var b = Array.Find(Bracing(m), x => x.Title.Equals(part.Name, StringComparison.OrdinalIgnoreCase));
                    if (b.Title is null) throw new ToolInputException($"There is no '{part.Name}'. The bracing: {string.Join(", ", Bracing(m).Select(x => x.Title))}.");
                    foreach (var (name, table) in new[] { ("point", b.Point), ("uniform", b.Uniform) })
                        Put(table, part.Value.ValueKind == JsonValueKind.Object && part.Value.TryGetProperty(name, out var rows) ? rows : default, b.Title);
                    done.Add(b.Title.ToLowerInvariant());
                }
            }
            if (Has(a, "studs"))
            {
                NeedFrames();
                if (m.Target != ProgramOptions.Etabs) throw new ToolInputException("Additional sections with studs are of ETABS's composite beams.");
                Put(DesignSelections.AddedStuds, a.GetProperty("studs"), "Additional sections with studs");
                done.Add("stud sections");
            }
            foreach (var (name, period, fields) in new[] { ("displacement_targets", false, new[] { "StaticCase", "PointObj", "MaxDispl", "Active" }), ("period_targets", true, ["ModeNum", "Period", "Active", "ModalCase"]) })
                if (Has(a, name))
                {
                    if (m.Target != ProgramOptions.Sap2000) throw new ToolInputException("ETABS's targets are set with define_table_rows, in its own Design Optimization tables."); // ETABS itself
                    DesignSelections.SetSapTargets(m, period, RowsOf(a.GetProperty(name), fields, name));
                    done.Add(name.Replace('_', ' '));
                }

            void Put(string table, JsonElement given, string what)
            {
                var rows = given.ValueKind == JsonValueKind.Undefined ? [] : RowsOf(given, [.. AssignTables.Tables[table].Fields.Select(f => f.Key)], what);
                DesignSelections.CheckAlong(rows, what);
                foreach (var f in frames) AssignTables.Set(f, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [.. rows.Select(r => new Dictionary<string, string>(r))] });
            }
        }
        catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
        if (done.Count == 0) throw new ToolInputException("Give combinations, groups, a procedure, bracing, studs or targets.");
        return new JsonObject { ["set"] = done };
    });
}
