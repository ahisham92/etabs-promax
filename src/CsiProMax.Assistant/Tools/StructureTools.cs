using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using static CsiProMax.E2k.E2kText;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The Modeler's Define and Assign items for how the structure is grouped: diaphragms (rigid or semi-rigid, on floors
/// or joints), pier and spandrel labels for shear wall design, groups, and section cuts by group. Modeler only;
/// written into the .e2k as ETABS writes them, and groups into the .s2k.
/// </summary>
public static class StructureTools
{
    private static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException("This is the Modeler's own Define or Assign item (no CSI program behind it). In a live program use assign_diaphragm, assign_group or assign_pier_spandrel.");

    public const string PierHeading = "PIER/SPANDREL NAMES", GroupHeading = "GROUPS", CutHeading = "SECTION CUTS";
    public static readonly string[] Colors = ["Red", "Green", "Blue", "Yellow", "Cyan", "Magenta", "Orange", "Gray"];

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("define_diaphragm",
            "Adds, changes or deletes a diaphragm (Define > Diaphragms): rigid or semi-rigid. Deleting one in use takes it off its floors and joints, with the user seismic and wind loads on it; the answer says what else changed (also_changed): tell the user.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"semi_rigid":{"type":"boolean"},"delete":{"type":"boolean"}}}""",
            Ask.Changes, DefineDiaphragm, a => a.Flag("delete") ? $"Delete the diaphragm {a.Text("name")}" : $"Define the diaphragm {a.Text("name")}"),
        new("assign_diaphragm_data",
            "Gives floors (label@story) or joints (point@story) a diaphragm (Assign > Shell > Diaphragms, Assign > Joint > Diaphragms); \"\" takes it off (a joint: From Shell Object); a joint can also take \"Disconnect\".",
            """{"type":"object","required":["objects","diaphragm"],"properties":{"objects":{"type":"array","items":{"type":"string"}},"joints":{"type":"boolean","description":"The objects are joints. Default false: floors."},"diaphragm":{"type":"string"}}}""",
            Ask.Changes, AssignDiaphragm, a => $"Assign the diaphragm {a.Text("diaphragm")}"),
        new("define_pier_spandrel",
            "Adds or deletes a pier or spandrel label (Define > Pier Labels, Spandrel Labels), for shear wall design. Deleting a label in use takes it off its walls and frames, with its design overwrites; the answer says what else changed (also_changed): tell the user.",
            """{"type":"object","required":["kind","name"],"properties":{"kind":{"type":"string","enum":["pier","spandrel"]},"name":{"type":"string"},"multistory":{"type":"boolean","description":"A spandrel: Multi-Story Spandrel."},"was":{"type":"string","description":"Change Name: the label's name now."},"delete":{"type":"boolean"}}}""",
            Ask.Changes, DefineLabel, a => $"{(a.Flag("delete") ? "Delete" : "Define")} the {a.Text("kind")} {a.Text("name")}"),
        new("assign_pier_spandrel_data",
            "Labels walls and frames (label@story) as a pier and/or spandrel (Assign > Shell > Pier Label, Spandrel Label); \"\" takes a label off. The label is made when it is not there.",
            """{"type":"object","required":["objects"],"properties":{"objects":{"type":"array","items":{"type":"string"}},"pier":{"type":"string"},"spandrel":{"type":"string"}}}""",
            Ask.Changes, AssignLabel, a => "Assign pier and spandrel labels"),
        new("define_group",
            "Adds, changes, renames (was) or deletes a group (Define > Groups), with its color. A renamed group keeps its objects and uses. Deleting a group keeps its objects, and deletes the section cuts and performance checks made of it and the stage operations on it; the answer says what else changed (also_changed): tell the user.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"was":{"type":"string"},"color":{"type":"string"},"delete":{"type":"boolean"},"uses":{"type":"object","additionalProperties":{"type":"boolean"},"description":"What the group is used for, by the program's field names: Steel, Concrete, Composite (design groups); SAP2000 also Selection, SectionCut, Aluminum, ColdFormed, Stage, Bridge, AutoSeismic, AutoWind, MassWeight, ConcShell (Concrete Shell Design Group, held by the Engine)."}}}""",
            Ask.Changes, DefineGroup, a => $"{(a.Flag("delete") ? "Delete" : "Define")} the group {a.Text("name")}"),
        new("assign_group_data",
            "Puts frames, slabs and walls (label@story) and joints (point@story, with joints) in a group, or takes them out with remove (Assign > Assign Objects to Group). In a SAP2000 model kind says cable, tendon, solid or link, and objects are their names. The group is made when it is not there.",
            """{"type":"object","required":["group","objects"],"properties":{"group":{"type":"string"},"objects":{"type":"array","items":{"type":"string"}},"joints":{"type":"boolean"},"kind":{"type":"string","enum":["cable","tendon","solid","link"]},"remove":{"type":"boolean"},"replace":{"type":"boolean","description":"Replace Group: the group's other objects leave it first."}}}""",
            Ask.Changes, AssignGroup, a => $"{(a.Flag("remove") ? "Take objects out of" : "Put objects in")} the group {a.Text("group")}"),
        new("define_section_cut",
            "Adds or deletes a section cut (Define > Section Cuts) from a group: the forces across the group's objects are reported after the analysis.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"group":{"type":"string"},"delete":{"type":"boolean"},"result_type":{"type":"string","enum":["Analysis","Design"],"description":"Analysis (F1, F2, F3, M1, M2, M3) or Design (P, V2, V3, T, M2, M3)."},"user_location":{"type":"boolean","description":"Section cut force location user defined at x, y, z; default false."},"x":{"type":"number"},"y":{"type":"number"},"z":{"type":"number"},"rot_z":{"type":"number","description":"Rotation of the cut's local axes about Z, Y, X (degrees)."},"rot_y":{"type":"number"},"rot_x":{"type":"number"},"defined_by":{"type":"string","enum":["Group","Quadrilateral"],"description":"SAP2000: the cut by the group, or by quadrilateral cutting planes."},"quads":{"type":"array","description":"SAP2000 quadrilateral cutting planes: each 4 points [x, y, z].","items":{"type":"array","items":{"type":"array","items":{"type":"number"}}}},"elem_side":{"type":"string","description":"SAP2000: side reported, Positive or Negative (quadrilaterals), Top or Bottom (design by group)."},"design_type":{"type":"string","enum":["Wall","Spandrel","Slab"],"description":"A design cut's local axes: Wall, Spandrel or Slab."},"design_angle":{"type":"number","description":"Angle from global X to local 2 (deg), design cuts."},"advanced_axes":{"type":"boolean"}}}""",
            Ask.Changes, DefineCut, a => $"{(a.Flag("delete") ? "Delete" : "Define")} the section cut {a.Text("name")}"),
        new("structure_definitions",
            "What the diaphragm, pier, spandrel, group and section cut forms show: each with where it is used.",
            """{"type":"object","properties":{}}""", Ask.Never, (_, e) => Definitions(Offline(e).Model)),
    ];

    private static T Core<T>(OfflineEtabs link, Func<StructuralModel, T> work)
    {
        try { return link.Edit(work); }
        catch (EtabsException ex) { throw new ToolInputException(ex.Message); }
        catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
    }

    private static void Name(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ToolInputException("Give it a name.");
        if (name.Contains('"')) throw new ToolInputException("A name cannot have a double quote in it.");
    }

    private static List<(string Label, string Story)> Objects(JsonElement a)
    {
        var list = new List<(string, string)>();
        foreach (var o in a.Texts("objects"))
        {
            var at = o.LastIndexOf('@');
            if (at <= 0) throw new ToolInputException($"'{o}' is not label@story.");
            list.Add((o[..at], o[(at + 1)..]));
        }
        if (list.Count == 0) throw new ToolInputException("Name the objects, as label@story.");
        return list;
    }

    // ---- raw sections the Modeler keeps word for word ----

    private static RawSection Section(StructuralModel m, string heading, string after)
    {
        var raw = m.Passthrough.Find(r => r.Heading == heading);
        if (raw is null) m.Passthrough.Add(raw = new RawSection { Heading = heading, After = after });
        return raw;
    }

    private static IEnumerable<List<string>> Lines(StructuralModel m, string heading) =>
        m.Passthrough.Where(r => r.Heading == heading).SelectMany(r => r.Lines).Select(Tokenize).Where(t => t.Count >= 2);

    private static void RemoveLines(StructuralModel m, string heading, Func<List<string>, bool> which)
    {
        foreach (var r in m.Passthrough.Where(r => r.Heading == heading)) r.Lines.RemoveAll(l => Tokenize(l) is { Count: >= 2 } t && which(t));
        m.Passthrough.RemoveAll(r => r.Heading == heading && r.Lines.Count == 0);
    }

    /// <summary>The answer to a delete: the name, and what else changed because the model had it in use.</summary>
    private static JsonObject Deleted(string name, List<string> also)
    {
        var done = new JsonObject { ["deleted"] = name };
        if (also.Count > 0) done["also_changed"] = new JsonArray([.. also.Select(x => (JsonNode)x)]);
        return done;
    }

    // ---- diaphragms ----

    private static JsonNode DefineDiaphragm(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var name = a.Need("name"); Name(name);
        var m0 = link.Model;
        if (a.Flag("delete"))
        {
            if (!m0.Diaphragms.Exists(d => d.Name == name)) throw new ToolInputException($"There is no diaphragm '{name}'.");
            return Deleted(name, Core(link, m => { var also = DefinitionUses.FreeDiaphragm(m, name); m.Diaphragms.RemoveAll(d => d.Name == name); return also; }));
        }
        var type = a.Flag("semi_rigid") ? "SEMIRIGID" : "RIGID";
        Core(link, m =>
        {
            var d = m.Diaphragms.Find(x => x.Name == name);
            if (d is null) m.Diaphragms.Add(d = new Diaphragm { Name = name });
            d.Type = type;
            return 0;
        });
        return new JsonObject { ["diaphragm"] = name, ["type"] = type };
    }

    private static JsonNode AssignDiaphragm(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var m0 = link.Model;
        var d = a.Text("diaphragm");
        // ETABS's Joint Assignment - Diaphragms lists "Disconnect" (the joint leaves the shell's diaphragm) beside the diaphragms.
        if (a.Flag("joints") && d.Equals("Disconnect", StringComparison.OrdinalIgnoreCase)) d = "DISCONNECT";
        else if (d.Length > 0 && !m0.Diaphragms.Exists(x => x.Name == d)) throw new ToolInputException($"There is no diaphragm '{d}'. Define it with define_diaphragm first.");
        var joints = a.Flag("joints");
        var objects = Objects(a);
        foreach (var (l, s) in objects)
        {
            var ok = joints ? m0.Point(l) is not null && m0.StoryIndex(s) >= 0 : m0.AreaAssigns.Exists(x => x.Label == l && x.Story == s && m0.Area(l)?.Kind == AreaKind.Floor);
            if (!ok) throw new ToolInputException($"There is no {(joints ? "joint" : "floor")} {l}@{s}.");
        }
        return Core(link, m =>
        {
            foreach (var (l, s) in objects)
                if (joints)
                {
                    var p = m.PointOn(l, s);
                    if (p is null) m.PointAssigns.Add(p = new PointAssign { Point = l, Story = s });
                    p.Diaphragm = d.Length == 0 ? null : d;
                }
                else m.AreaAssigns.First(x => x.Label == l && x.Story == s).Diaphragm = d.Length == 0 ? null : d;
            return (JsonNode)new JsonObject { ["assigned"] = objects.Count };
        });
    }

    // ---- pier and spandrel labels ----

    public static List<(string Kind, string Name)> Labels(StructuralModel m) =>
        Lines(m, PierHeading).Where(t => t[0] is "PIERNAME" or "SPANDRELNAME").Select(t => (t[0] == "PIERNAME" ? "pier" : "spandrel", Unquote(t[1]))).Distinct().ToList();

    private static IEnumerable<string> LabelUsers(StructuralModel m, string kind, string name)
    {
        var key = kind == "pier" ? "PIER" : "SPANDREL";
        return m.AreaAssigns.Where(x => PropertyDefs.Value(x.Extra, key) == name).Select(x => x.Label + "@" + x.Story)
            .Concat(m.LineAssigns.Where(x => PropertyDefs.Value(x.Extra, key) == name).Select(x => x.Label + "@" + x.Story));
    }

    private static void AddLabel(StructuralModel m, string kind, string name)
    {
        if (Labels(m).Contains((kind, name))) return;
        Section(m, PierHeading, "WALL PROPERTIES").Lines.Add("  " + Line([kind == "pier" ? "PIERNAME" : "SPANDRELNAME", Quote(name)]));
    }

    private static JsonNode DefineLabel(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        NoPiersOnSap2000(link.Model);
        var kind = a.Need("kind").ToLowerInvariant();
        if (kind is not ("pier" or "spandrel")) throw new ToolInputException("kind is pier or spandrel.");
        var name = a.Need("name"); Name(name);
        if (a.Flag("delete"))
        {
            if (!Labels(link.Model).Contains((kind, name))) throw new ToolInputException($"There is no {kind} '{name}'.");
            return Deleted(name, Core(link, m =>
            {
                var also = DefinitionUses.FreeLabel(m, kind, name);
                RemoveLines(m, PierHeading, t => t[0] == (kind == "pier" ? "PIERNAME" : "SPANDRELNAME") && Unquote(t[1]) == name);
                if (kind == "spandrel") StructureExtras.Remove(m, StructureExtras.SpandrelTable, name);
                return also;
            }));
        }
        var was = a.Text("was").Trim();
        if (was.Length > 0 && was != name)
        {
            if (!Labels(link.Model).Contains((kind, was))) throw new ToolInputException($"There is no {kind} '{was}'.");
            if (Labels(link.Model).Contains((kind, name))) throw new ToolInputException($"There is a {kind} '{name}' already.");
        }
        Core(link, m =>
        {
            if (was.Length > 0 && was != name)
            {
                // Change Name: the label and every wall or frame it labels.
                var key = kind == "pier" ? "PIERNAME" : "SPANDRELNAME";
                foreach (var r in m.Passthrough.Where(r => r.Heading == PierHeading))
                    r.Lines = r.Lines.Select(l => Tokenize(l) is { Count: >= 2 } t && t[0] == key && Unquote(t[1]) == was ? "  " + Line([key, Quote(name), .. t.Skip(2)]) : l).ToList();
                var word = kind == "pier" ? "PIER" : "SPANDREL";
                foreach (var extra in m.AreaAssigns.Select(x => x.Extra).Concat(m.LineAssigns.Select(x => x.Extra)))
                    if (PropertyDefs.Value(extra, word) == was) PropertyDefs.Put(extra, word, Quote(name));
                if (kind == "spandrel" && StructureExtras.Get(m, StructureExtras.SpandrelTable, was) is { Count: > 0 } old)
                {
                    StructureExtras.Remove(m, StructureExtras.SpandrelTable, was);
                    StructureExtras.Set(m, StructureExtras.SpandrelTable, name, old);
                }
            }
            else AddLabel(m, kind, name);
            if (kind == "spandrel" && a.ValueKind == JsonValueKind.Object && a.TryGetProperty("multistory", out _))
            {
                if (a.Flag("multistory")) StructureExtras.Set(m, StructureExtras.SpandrelTable, name, new Dictionary<string, string> { ["MultiStory"] = "Yes" });
                else StructureExtras.Remove(m, StructureExtras.SpandrelTable, name);
            }
            return 0;
        });
        return new JsonObject { [kind] = name };
    }

    private static bool Has(JsonElement a, string name) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String;

    /// <summary>SAP2000 has no pier or spandrel labels (ETABS's shear wall design; SAP2000 26.3's table list has no pier or
    /// spandrel table): a label set on a SAP2000 model was kept only in the Engine and the .SDB save found nothing to write
    /// (define_pier_spandrel spandrel on Model-B, every-command test 2026-12-06). Refused by name, as define_pdelta is.</summary>
    private static void NoPiersOnSap2000(StructuralModel m)
    {
        if (m.Target == ProgramOptions.Sap2000)
            throw new ToolInputException("SAP2000 has no pier or spandrel labels: they are ETABS's shear wall design. In SAP2000 group the walls (define_group) and cut forces with a section cut."); // ETABS itself
    }

    private static JsonNode AssignLabel(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        NoPiersOnSap2000(link.Model);
        var m0 = link.Model;
        var objects = Objects(a);
        string? pier = Has(a, "pier") ? a.Text("pier") : null, spandrel = Has(a, "spandrel") ? a.Text("spandrel") : null;
        if (pier is null && spandrel is null) throw new ToolInputException("Give pier, spandrel or both (\"\" takes one off).");
        if (pier is { Length: > 0 }) Name(pier);
        if (spandrel is { Length: > 0 }) Name(spandrel);
        foreach (var (l, s) in objects)
            if (m0.AreaOn(l, s) is null && m0.LineOn(l, s) is null)
                throw new ToolInputException($"There is no wall or frame {l}@{s}.");
        return Core(link, m =>
        {
            if (pier is { Length: > 0 }) AddLabel(m, "pier", pier);
            if (spandrel is { Length: > 0 }) AddLabel(m, "spandrel", spandrel);
            foreach (var (l, s) in objects)
            {
                var extra = m.AreaOn(l, s)?.Extra ?? m.LineAssigns.First(x => x.Label == l && x.Story == s).Extra;
                if (pier is not null) PropertyDefs.Put(extra, "PIER", pier.Length == 0 ? null : Quote(pier));
                if (spandrel is not null) PropertyDefs.Put(extra, "SPANDREL", spandrel.Length == 0 ? null : Quote(spandrel));
            }
            return (JsonNode)new JsonObject { ["assigned"] = objects.Count };
        });
    }

    // ---- groups ----

    public static List<Group> Groups(StructuralModel m) => GroupDefs.Groups(m);

    private static JsonNode DefineGroup(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var name = a.Need("name"); Name(name);
        if (a.Flag("delete"))
        {
            if (!Groups(link.Model).Exists(g => g.Name == name)) throw new ToolInputException($"There is no group '{name}'.");
            return Deleted(name, Core(link, m =>
            {
                var also = DefinitionUses.FreeGroup(m, name);
                RemoveLines(m, GroupHeading, t => t[0] == "GROUP" && Unquote(t[1]) == name);
                StructureExtras.Remove(m, StructureExtras.GroupTable, name);
                return also;
            }));
        }
        var was = a.Text("was", "");
        if (was.Length > 0 && was != name)
        {
            if (!Groups(link.Model).Exists(g => g.Name == was)) throw new ToolInputException($"There is no group '{was}'.");
            if (was.Equals("All", StringComparison.OrdinalIgnoreCase)) throw new ToolInputException("The group All cannot be renamed.");
            if (Groups(link.Model).Exists(g => g.Name == name)) throw new ToolInputException($"A group is already named '{name}'.");
            // The section cuts of the group go on by its new name, as in the programs, which keep a cut's group by its place in the list.
            Core(link, m =>
            {
                foreach (var r in m.Passthrough.Where(r => r.Heading == GroupHeading))
                    for (var i = 0; i < r.Lines.Count; i++)
                        if (Tokenize(r.Lines[i]) is { Count: >= 2 } t && t[0] == "GROUP" && Unquote(t[1]) == was) { t[1] = Quote(name); r.Lines[i] = "  " + Line(t); }
                foreach (var r in m.Passthrough.Where(r => r.Heading == CutHeading))
                    for (var i = 0; i < r.Lines.Count; i++)
                        if (Tokenize(r.Lines[i]) is { Count: > 2 } t && t[0] == "SECTIONCUT" && t.IndexOf("GROUP") is > 1 and var g && g + 1 < t.Count && Unquote(t[g + 1]) == was) { t[g + 1] = Quote(name); r.Lines[i] = "  " + Line(t); }
                foreach (var r in m.DefinitionTables?.GetValueOrDefault(StructureExtras.CutTable) ?? [])
                    if (r.GetValueOrDefault("Group") == was) r["Group"] = name;
                DefinitionUses.GroupRenamed(m, was, name);
                var old = StructureExtras.Get(m, StructureExtras.GroupTable, was);
                StructureExtras.Remove(m, StructureExtras.GroupTable, was);
                if (old.Count > 0) StructureExtras.Set(m, StructureExtras.GroupTable, name, old);
                return 0;
            });
        }
        // Every colour the program's file knows is a group's too: the form's own palette starts at Black, which was refused
        // (every-button run, Ahmed 2026-12-30). A colour the user mixed is a whole number.
        var asked = a.Text("color", "Red");
        var color = Colors.Concat(ProgramFiles.EdbEdits.ColourWords).FirstOrDefault(c => c.Equals(asked, StringComparison.OrdinalIgnoreCase))
            ?? (ProgramFiles.EdbEdits.ColourNumber(asked) is not null ? asked.Trim() : throw new ToolInputException($"The color is one of {string.Join(", ", Colors.Concat(ProgramFiles.EdbEdits.ColourWords).Distinct())}, or a whole number."));
        var uses = new Dictionary<string, string>();
        if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty("uses", out var u) && u.ValueKind == JsonValueKind.Object)
            foreach (var p in u.EnumerateObject())
            {
                var key = StructureExtras.Fields[StructureExtras.GroupTable].FirstOrDefault(f => f.Equals(p.Name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ToolInputException($"'{p.Name}' is not a group use. The uses: {string.Join(", ", StructureExtras.Fields[StructureExtras.GroupTable])}.");
                uses[key] = p.Value.ValueKind == JsonValueKind.True ? "Yes" : "No";
            }
        Core(link, m => { SetGroup(m, name, color); if (uses.Count > 0) StructureExtras.Set(m, StructureExtras.GroupTable, name, uses); return 0; });
        return new JsonObject { ["group"] = name, ["color"] = color };
    }

    private static void SetGroup(StructuralModel m, string name, string? color)
    {
        var raw = Section(m, GroupHeading, "AREA ASSIGNS");
        // The group's own line, with its colour or, as ETABS writes a group made with no colour, bare (GROUP "Drop" on
        // Ahmed's run copy: a second, red line was added for it, every-button rerun 2026-12-06).
        var at = raw.Lines.FindIndex(l => Tokenize(l) is { } t && t.Count >= 2 && t[0] == "GROUP" && Unquote(t[1]) == name && (t.Count == 2 || t.Count >= 4 && t[2] == "COLOR"));
        if (at >= 0) { if (color is not null) raw.Lines[at] = "  " + Line(["GROUP", Quote(name), "COLOR", Quote(color)]); return; }
        raw.Lines.Insert(raw.Lines.FindLastIndex(l => Tokenize(l) is { Count: >= 4 } t && t[2] == "COLOR") + 1, "  " + Line(["GROUP", Quote(name), "COLOR", Quote(color ?? "Red")]));
    }

    /// <summary>Puts an object in a group, made when it is not there (a DXF's layer, as SAP2000's own import makes one of each). Type is LINE, AREA, POINT or a word of GroupDefs.Others.</summary>
    internal static void PutInGroup(StructuralModel m, string group, string type, string label, string story)
    {
        SetGroup(m, group, null);
        m.Passthrough.First(r => r.Heading == GroupHeading).Lines.Add(GroupDefs.MemberLine(group, type, label, story));
    }

    private static JsonNode AssignGroup(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var m0 = link.Model;
        var group = a.Need("group"); Name(group);
        var joints = a.Flag("joints");
        // SAP2000's cables, tendons, solids and links, by their own names (2026-12-31).
        var kind = a.Text("kind", "");
        var have = kind.Length == 0 ? null : m0.Target == ProgramOptions.Sap2000 && SapOtherObjects.Kinds.Contains(kind) ? SapOtherObjects.List(m0).Where(o => o.Kind == kind).Select(o => o.Name).ToHashSet(StringComparer.Ordinal)
            : throw new ToolInputException("kind is one of cable, tendon, solid and link, in a SAP2000 model."); // SAP2000 itself
        var objects = have is not null ? a.Texts("objects").Select(n => have.Contains(n) ? (kind.ToUpperInvariant(), n, "") : throw new ToolInputException($"There is no {kind} {n}.")).ToList() : Objects(a).Select(o =>
        {
            if (joints) return m0.Point(o.Label) is not null && m0.StoryIndex(o.Story) >= 0 ? ("POINT", o.Label, o.Story) : throw new ToolInputException($"There is no joint {o.Label}@{o.Story}.");
            // area:1@Story1 where a frame is 1 too: the frame was put in the group in the area's place (2027-01-02).
            ModelOps.Obj found;
            try { found = ModelOps.Find(m0, o.Label + "@" + o.Story); } catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
            return (found.Line ? "LINE" : "AREA", found.Label, found.Story);
        }).ToList();
        var remove = a.Flag("remove");
        if (remove && !Groups(m0).Exists(g => g.Name == group)) throw new ToolInputException($"There is no group '{group}'.");
        return Core(link, m =>
        {
            SetGroup(m, group, null);
            var raw = m.Passthrough.First(r => r.Heading == GroupHeading);
            if (a.Flag("replace") && !remove) raw.Lines.RemoveAll(l => Tokenize(l) is { Count: >= 5 } t && t[0] == "GROUP" && Unquote(t[1]) == group);
            foreach (var (type, label, story) in objects)
            {
                raw.Lines.RemoveAll(l => Tokenize(l) is { Count: >= 5 } t && t[0] == "GROUP" && Unquote(t[1]) == group && t[2] == type && Unquote(t[3]) == label && Unquote(t[4]) == story);
                if (!remove) raw.Lines.Add(GroupDefs.MemberLine(group, type, label, story));
            }
            return (JsonNode)new JsonObject { ["group"] = group, [remove ? "removed" : "added"] = objects.Count, ["members"] = Groups(m).First(g => g.Name == group).Members.Count };
        });
    }

    // ---- section cuts ----

    public static List<(string Name, string Group)> Cuts(StructuralModel m) =>
        // One for each cut: a quadrilateral cut of ETABS's own has four QUADPOINT lines more, which listed it five times (2026-12-23).
        Lines(m, CutHeading).Where(t => t[0] == "SECTIONCUT" && t.Count > 2 && t[2] != "QUADPOINT").Select(t => (Unquote(t[1]), Unquote(Value(t, "GROUP") ?? "\"\""))).ToList();

    /// <summary>A cut's Section Cut Data fields: the Engine's own row or, for a cut read from ETABS's file, what its lines say
    /// (SC1's SCut1 and SCut2, 2026-12-23), so the form shows it as it was saved.</summary>
    public static Dictionary<string, string> CutOptions(StructuralModel m, string name)
    {
        var row = StructureExtras.Get(m, StructureExtras.CutTable, name);
        if (row.Count > 0) return new(row);
        var lines = m.Passthrough.Where(r => r.Heading == CutHeading).SelectMany(r => r.Lines).Where(l => Tokenize(l) is { Count: > 4 } t && t[0] == "SECTIONCUT" && Unquote(t[1]) == name).Select(l => l.Trim()).ToList();
        if (lines.Count == 0 || CsiProMax.ProgramFiles.EdbSectionCuts.Parse(name, lines) is not { } c) return [];
        var at = c.At ?? (0, 0, 0);
        var o = new Dictionary<string, string>
        {
            ["ResultType"] = c.Design ? "Design" : "Analysis", ["ResultLoc"] = c.At is null ? "Default" : "User", ["LocX"] = Number(at.X), ["LocY"] = Number(at.Y), ["LocZ"] = Number(at.Z),
            ["RotAboutZ"] = Number(c.TurnZ), ["RotAboutY"] = Number(c.TurnY), ["RotAboutX"] = Number(c.TurnX),
        };
        if (c.Quad is { } q) { o["DefinedBy"] = "Quadrilateral"; o["Quads"] = string.Join(";", q.Select(p => string.Join(",", p.Select(Number)))); o["ElemSide"] = c.Negative ? "Negative" : "Positive"; }
        if (c.Design) { o["DesignType"] = c.Axes; o["DesignAngle"] = Number(c.Angle); }
        return o;
    }

    private static JsonNode DefineCut(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var name = a.Need("name"); Name(name);
        if (a.Flag("delete"))
        {
            if (!Cuts(link.Model).Exists(c => c.Name == name)) throw new ToolInputException($"There is no section cut '{name}'.");
            Core(link, m => { RemoveLines(m, CutHeading, t => t[0] == "SECTIONCUT" && Unquote(t[1]) == name); StructureExtras.Remove(m, StructureExtras.CutTable, name); return 0; });
            return new JsonObject { ["deleted"] = name };
        }
        var group = a.Need("group");
        var quads = a.Text("defined_by", "Group").StartsWith("Quad", StringComparison.OrdinalIgnoreCase);
        // SAP2000's own ALL group holds every object: a quadrilateral cut may name it, and in a SAP2000 model a cut by
        // group may too (every SAP2000 model has ALL; SAP2000 button test, Ahmed 2026-12-05). ETABS's form offers its All the same
        // way, and ETABS saved ten cuts by it (GP10a, 2026-12-23).
        var g = Groups(link.Model).Find(x => x.Name == group);
        var sapAll = group.Equals("ALL", StringComparison.OrdinalIgnoreCase) ;
        if (g is null && !sapAll) throw new ToolInputException($"There is no group '{group}'. Make it with define_group and put the objects to cut in it.");
        if (g is not null && g.Members.Count == 0 && !quads) throw new ToolInputException($"The group {group} is empty: put the objects to cut in it first.");
        // A quadrilateral is 4 points; kept as "x,y,z;x,y,z;x,y,z;x,y,z" with "|" between quadrilaterals.
        var quadText = "";
        if (quads && a.TryGetProperty("quads", out var qa) && qa.ValueKind == JsonValueKind.Array)
            quadText = string.Join("|", qa.EnumerateArray().Select(qd => string.Join(";", qd.EnumerateArray().Select(pt => string.Join(",", pt.EnumerateArray().Select(v => Number(v.GetDouble())))))));
        var unused = false;
        Core(link, m =>
        {
            RemoveLines(m, CutHeading, t => t[0] == "SECTIONCUT" && Unquote(t[1]) == name);
            Section(m, CutHeading, GroupHeading).Lines.Add("  " + Line(["SECTIONCUT", Quote(name), "GROUP", Quote(group)]));
            // Section Cut Data's other fields: result type, force location, local axes.
            var user = a.Flag("user_location");
            string N(string k) => Number(a.Number(k, 0));
            StructureExtras.Remove(m, StructureExtras.CutTable, name);
            StructureExtras.Set(m, StructureExtras.CutTable, name, new Dictionary<string, string>
            {
                ["ResultType"] = a.Text("result_type", "Analysis").StartsWith("Design", StringComparison.OrdinalIgnoreCase) ? "Design" : "Analysis",
                ["ResultLoc"] = user ? "User" : "Default", ["LocX"] = user ? N("x") : "0", ["LocY"] = user ? N("y") : "0", ["LocZ"] = user ? N("z") : "0",
                ["RotAboutZ"] = N("rot_z"), ["RotAboutY"] = N("rot_y"), ["RotAboutX"] = N("rot_x"),
            });
            // SAP2000's own Section Cut Data fields, only when given. An analysis cut by a group has no element side: SAP2000
            // keeps none even when given one (P15f CPM-SC15), so the answer says it was not used.
            var sided = quads || a.Text("result_type", "").StartsWith("Design", StringComparison.OrdinalIgnoreCase);
            var sap = new Dictionary<string, string>();
            if (quads) { sap["DefinedBy"] = "Quadrilateral"; sap["Quads"] = quadText; }
            if (a.Text("design_type", "") is { Length: > 0 } dt) sap["DesignType"] = dt;
            if (a.TryGetProperty("design_angle", out _)) sap["DesignAngle"] = N("design_angle");
            if (a.Text("elem_side", "") is { Length: > 0 } es) { if (sided) sap["ElemSide"] = es; else unused = true; }
            if (a.Flag("advanced_axes")) sap["AdvanceAxes"] = "Yes";
            if (sap.Count > 0) StructureExtras.Set(m, StructureExtras.CutTable, name, sap);
            return 0;
        });
        var done = new JsonObject { ["section_cut"] = name, ["group"] = group };
        if (unused) done["note"] = "elem_side was not used: only a cut by quadrilaterals or a design cut has an element side.";
        return done;
    }

    /// <summary>Where a diaphragm's joints are: the joints given it, and the corners of the floors given it.</summary>
    private static IEnumerable<Xyz> DiaphragmJoints(StructuralModel m, string name)
    {
        var points = m.Points.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
        var floors = m.AreaAssigns.Where(a => a.Diaphragm == name).Select(a => (a.Label, a.Story)).ToHashSet();
        return m.PointAssigns.Where(a => a.Diaphragm == name && points.ContainsKey(a.Point) && m.StoryIndex(a.Story) >= 0).Select(a => Physical.At(m, points[a.Point], m.StoryIndex(a.Story)))
            .Concat(Physical.Areas(m).Where(a => floors.Contains((a.Label, a.Story))).SelectMany(a => a.Corners)).Distinct();
    }

    private static JsonNode Definitions(StructuralModel m) => new JsonObject
    {
        ["diaphragms"] = new JsonArray(m.Diaphragms.Select(d => (JsonNode)new JsonObject
        {
            ["name"] = d.Name, ["semi_rigid"] = d.Type.Contains("SEMI", StringComparison.OrdinalIgnoreCase),
            ["floors"] = m.AreaAssigns.Count(x => x.Diaphragm == d.Name), ["joints"] = m.PointAssigns.Count(x => x.Diaphragm == d.Name),
            // SAP2000's wind exposure widths go by where the diaphragm's joints are.
            ["at"] = m.Target == ProgramOptions.Sap2000 ? new JsonArray(DiaphragmJoints(m, d.Name).Select(j => (JsonNode)new JsonArray(j.X, j.Y, j.Z)).ToArray()) : null,
        }).ToArray()),
        ["piers"] = new JsonArray(Labels(m).Where(l => l.Kind == "pier").Select(l => (JsonNode)new JsonObject { ["name"] = l.Name, ["used_by"] = LabelUsers(m, "pier", l.Name).Count() }).ToArray()),
        ["spandrels"] = new JsonArray(Labels(m).Where(l => l.Kind == "spandrel").Select(l => (JsonNode)new JsonObject { ["name"] = l.Name, ["used_by"] = LabelUsers(m, "spandrel", l.Name).Count(), ["multistory"] = StructureExtras.Yes(StructureExtras.Get(m, StructureExtras.SpandrelTable, l.Name), "MultiStory", false) }).ToArray()),
        ["groups"] = new JsonArray(Groups(m).Select(g => (JsonNode)new JsonObject
        {
            ["name"] = g.Name, ["color"] = g.Color, ["members"] = g.Members.Count,
            ["uses"] = new JsonObject(StructureExtras.Get(m, StructureExtras.GroupTable, g.Name).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)(kv.Value == "Yes")))),
        }).ToArray()),
        ["section_cuts"] = new JsonArray(Cuts(m).Select(c => (JsonNode)new JsonObject
        {
            ["name"] = c.Name, ["group"] = c.Group,
            ["options"] = new JsonObject(CutOptions(m, c.Name).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
        }).ToArray()),
        ["colors"] = new JsonArray(Colors.Select(c => (JsonNode)c).ToArray()),
    };
}
