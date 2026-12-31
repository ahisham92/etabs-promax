using System.Globalization;
using CsiProMax.Model;
using static CsiProMax.E2k.E2kText;

namespace CsiProMax.S2k;

/// <summary>
/// The part of a SAP2000 file beyond members, sections and loads: groups, joint constraints of every type, joint
/// springs, link properties, auto hinges, the mass source and moving loads (lanes, vehicles, vehicle classes, moving
/// load cases). Each goes where the Modeler keeps it, so a file SAP2000 wrote opens with all of it.
/// </summary>
public static partial class S2kReader
{
    private static void Extras(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, Dictionary<string, List<Dictionary<string, string>>> t,
        Dictionary<string, Xyz> joints, Func<string, string> jointAt, Dictionary<string, (string Label, string Story)> frameAt,
        Dictionary<string, (string Label, string Story)> areaAt, List<string> stories, List<string> notes)
    {
        MassSourceOf(m, use("MASS SOURCE"));
        RebarSizes(m, use("REBAR SIZES"), notes);
        Groups(m, use("GROUPS 1 - DEFINITIONS"), use("GROUPS 2 - ASSIGNMENTS"), joints, jointAt, frameAt, areaAt, stories, table => t.GetValueOrDefault(table) ?? []);
        Cuts(m, use("SECTION CUTS 1 - GENERAL"), use("SECTION CUTS 2 - ADVANCED LOCAL AXES"), use("SECTION CUTS 3 - QUADRILATERAL DEFINITIONS"));
        Constraints(m, use, t, joints, jointAt, notes);
        Springs(m, use("JOINT SPRING ASSIGNMENTS 1 - UNCOUPLED"), joints, jointAt, notes);
        Links(m, use, t, notes);
        Hinges(m, use, t, frameAt, notes);
        Moving(m, use, frameAt, notes);
        ExtrasDefs.Tidy(m);
    }

    /// <summary>
    /// Define > Section Cuts, as S2kWriter writes them (and SAP2000 does): each cut by its group, with the result type,
    /// location and axes of its Section Cut Data form, and its quadrilaterals. Before, a SAP2000 file's section cuts were
    /// not read, so a model opened from SAP2000 lost them (Ahmed 2026-12-04: no modelling gap in and out).
    /// </summary>
    private static void Cuts(StructuralModel m, List<Dictionary<string, string>> rows, List<Dictionary<string, string>> axes, List<Dictionary<string, string>> quads)
    {
        foreach (var r in rows.Where(r => S(r, "CutName").Length > 0))
        {
            var name = S(r, "CutName");
            var raw = m.Passthrough.Find(x => x.Heading == "SECTION CUTS");
            if (raw is null) m.Passthrough.Add(raw = new RawSection { Heading = "SECTION CUTS", After = "GROUPS" });
            raw.Lines.RemoveAll(l => Tokenize(l) is { Count: >= 2 } t && t[0] == "SECTIONCUT" && Unquote(t[1]) == name);
            raw.Lines.Add("  " + Line(["SECTIONCUT", Quote(name), "GROUP", Quote(S(r, "Group"))]));
            var user = S(r, "DefaultLoc", "Yes").Equals("No", StringComparison.OrdinalIgnoreCase);
            var values = new Dictionary<string, string>
            {
                ["ResultType"] = S(r, "ResultType", "Analysis").StartsWith("Design", StringComparison.OrdinalIgnoreCase) ? "Design" : "Analysis",
                ["ResultLoc"] = user ? "User" : "Default", ["LocX"] = S(r, "GlobalX", "0"), ["LocY"] = S(r, "GlobalY", "0"), ["LocZ"] = S(r, "GlobalZ", "0"),
                ["RotAboutZ"] = S(r, "AngleA", "0"), ["RotAboutY"] = S(r, "AngleB", "0"), ["RotAboutX"] = S(r, "AngleC", "0"),
            };
            if (S(r, "DefinedBy").StartsWith("Quad", StringComparison.OrdinalIgnoreCase))
            {
                values["DefinedBy"] = "Quadrilateral";
                // Four rows a quadrilateral, in order, as SAP2000 26.3 exports them (P15f); an older file's QuadNum/PointNum still group them.
                var mine = quads.Where(q => S(q, "SectionCut") == name).ToList();
                var byQuad = mine.Any(q => S(q, "QuadNum").Length > 0)
                    ? mine.GroupBy(q => S(q, "QuadNum")).Select(g => g.OrderBy(q => D(q, "PointNum", 0)).ToList())
                    : mine.Chunk(4).Select(g => g.ToList());
                values["Quads"] = string.Join("|", byQuad.Select(g => string.Join(";", g.Select(q => $"{S(q, "X", "0")},{S(q, "Y", "0")},{S(q, "Z", "0")}"))));
            }
            // SAP2000 26.3 says it with a row in Section Cuts 2, not with a field of Section Cuts 1 (S11 SC-ADV, 2026-12-22).
            if (S(r, "AdvanceAxes").Equals("Yes", StringComparison.OrdinalIgnoreCase) || axes.Any(q => S(q, "SectionCut") == name)) values["AdvanceAxes"] = "Yes";
            foreach (var k in new[] { "DesignType", "DesignAngle", "ElemSide" }) if (S(r, k).Length > 0) values[k] = S(r, k);
            StructureExtras.Set(m, StructureExtras.CutTable, name, values);
        }
    }

    /// <summary>SAP2000's bar sizes replace the Modeler's own, so an edit to one reaches SAP2000 again (the audit of 2026-12-04).</summary>
    private static void RebarSizes(StructuralModel m, List<Dictionary<string, string>> rows, List<string> notes)
    {
        if (rows.Count == 0) return;
        m.Passthrough.Find(x => x.Heading == "REBAR DEFINITIONS")?.Lines.Clear();
        foreach (var r in rows.Where(r => S(r, "RebarID").Length > 0))
            try { DefineTables.SetRebarSize(m, S(r, "RebarID"), D(r, "Area", 0), D(r, "Diameter", 0)); }
            catch (ArgumentException ex) { notes.Add($"Bar size {S(r, "RebarID")}: {ex.Message}"); }
    }

    /// <summary>SAP2000's mass sources, every one by name with its loads (its first row has the options, the next rows
    /// only the pattern and multiplier: sap-writer x032), the default as the file says.</summary>
    private static void MassSourceOf(StructuralModel m, List<Dictionary<string, string>> rows)
    {
        if (rows.Count == 0) return;
        var named = rows.GroupBy(r => S(r, "MassSource")).ToList();
        var chosen = rows.FirstOrDefault(r => Yes(r, "IsDefault")) is { } d ? S(d, "MassSource") : S(rows[0], "MassSource");
        Lateral.MassSource.WriteAll(m, named.Select(g =>
        {
            var mine = g.ToList();
            var loads = mine.Exists(r => Yes(r, "Loads")) ? mine.Where(r => S(r, "LoadPat").Length > 0).Select(r => (S(r, "LoadPat"), D(r, "Multiplier", 1))).ToList() : [];
            return new Lateral.MassSource(g.Key.Length > 0 ? g.Key : "MsSrc1", !mine.Exists(r => S(r, "Elements").Equals("No", StringComparison.OrdinalIgnoreCase)),
                !mine.Exists(r => S(r, "Masses").Equals("No", StringComparison.OrdinalIgnoreCase)), loads) { IsDefault = g.Key == chosen };
        }).ToList());
    }

    /// <summary>A group's colour as the file words it (Gray8Dark, or the number of one the user mixed); Red where it gives none we know.</summary>
    private static string GroupColor(string c) => ProgramFiles.EdbEdits.ColourNumber(c) is null ? "Red"
        : ProgramFiles.EdbModel.ColourNames.Values.FirstOrDefault(x => x.Equals(c, StringComparison.OrdinalIgnoreCase)) ?? (c.Equals("Gray", StringComparison.OrdinalIgnoreCase) ? "Gray" : c);

    private static void Groups(StructuralModel m, List<Dictionary<string, string>> defs, List<Dictionary<string, string>> members, Dictionary<string, Xyz> joints,
        Func<string, string> jointAt, Dictionary<string, (string Label, string Story)> frameAt, Dictionary<string, (string Label, string Story)> areaAt, List<string> stories, Func<string, List<Dictionary<string, string>>> table)
    {
        // "ALL" is SAP2000's own; a group named for a story is the one CSI ProMax writes for it when it has members and all
        // of them are on that story. An empty one, or one reaching other stories, is the engineer's own (edit carry,
        // 2026-12-04: define_group "Story1" was dropped from SAP2000's and SAFE's files).
        string? On(Dictionary<string, string> r) => S(r, "ObjectType").ToUpperInvariant() switch
        {
            "FRAME" => frameAt.TryGetValue(S(r, "ObjectLabel"), out var f) ? f.Story : null,
            "AREA" => areaAt.TryGetValue(S(r, "ObjectLabel"), out var a) ? a.Story : null,
            "JOINT" when joints.ContainsKey(S(r, "ObjectLabel")) => jointAt(S(r, "ObjectLabel")).Split('@') is { Length: 2 } j ? j[1] : null,
            _ => null,
        };
        var own = new HashSet<string>(stories.Where(s => members.Where(r => S(r, "GroupName").Equals(s, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } held
            && held.All(r => string.Equals(On(r), s, StringComparison.OrdinalIgnoreCase))), StringComparer.OrdinalIgnoreCase);
        bool Skip(string g) => g.Length == 0 || g.Equals("ALL", StringComparison.OrdinalIgnoreCase) || own.Contains(g);
        var others = GroupDefs.Others.ToDictionary(o => o.Word, o => table(SapOtherObjects.Connectivity(o.Type.ToLowerInvariant())).Select(r => S(r, o.Type)).ToHashSet(StringComparer.Ordinal));
        var lines = new List<string>();
        var names = defs.Select(r => S(r, "GroupName")).Concat(members.Select(r => S(r, "GroupName"))).Where(g => !Skip(g)).Distinct(StringComparer.Ordinal).ToList();
        foreach (var g in names)
        {
            var c = defs.Find(r => S(r, "GroupName") == g) is { } r0 ? S(r0, "Color") : "";
            lines.Add("  " + Line(["GROUP", Quote(g), "COLOR", Quote(GroupColor(c))]));
            // Design > Select Design Groups: the designs it is picked for.
            var picked = defs.Find(r => S(r, "GroupName") == g)?.Where(kv => kv.Key.StartsWith("SelDes", StringComparison.OrdinalIgnoreCase) && kv.Value.Equals("Yes", StringComparison.OrdinalIgnoreCase)).ToList() ?? [];
            if (picked.Count == 0) continue;
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            if (!m.DefinitionTables.TryGetValue(StructureExtras.GroupTable, out var uses)) m.DefinitionTables[StructureExtras.GroupTable] = uses = [];
            uses.Add(new(picked.Select(kv => KeyValuePair.Create(kv.Key, "Yes")).Prepend(KeyValuePair.Create("Name", g)), StringComparer.OrdinalIgnoreCase));
        }
        foreach (var r in members)
        {
            var g = S(r, "GroupName");
            if (Skip(g)) continue;
            var label = S(r, "ObjectLabel");
            var type = S(r, "ObjectType").ToUpperInvariant();
            (string, string, string)? member = type switch
            {
                "JOINT" when joints.ContainsKey(label) => jointAt(label).Split('@') is var j ? ("POINT", j[0], j[1]) : null,
                "FRAME" when frameAt.TryGetValue(label, out var f) => ("LINE", f.Label, f.Story),
                "AREA" when areaAt.TryGetValue(label, out var a) => ("AREA", a.Label, a.Story),
                // SAP2000 calls a cable and a tendon "Frame" here, as the three share their names (CK13-all, SAP2000 26.3, 2026-12-31).
                "FRAME" when others["CABLE"].Contains(label) => ("CABLE", label, ""),
                "FRAME" when others["TENDON"].Contains(label) => ("TENDON", label, ""),
                // A solid or link by its own name, on no story.
                "CABLE" or "TENDON" or "SOLID" or "LINK" when others[type].Contains(label) => (type, label, ""),
                _ => null,
            };
            if (member is var (k, l, s)) lines.Add("  " + Line(["GROUP", Quote(g), k, Quote(l), Quote(s)]));
        }
        if (lines.Count > 0) m.Passthrough.Add(new RawSection { Heading = GroupDefs.Heading, After = "AREA ASSIGNS", Lines = lines.Distinct().ToList() });
    }

    private static void Constraints(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, Dictionary<string, List<Dictionary<string, string>>> t,
        Dictionary<string, Xyz> joints, Func<string, string> jointAt, List<string> notes)
    {
        // Diaphragms are read with the floors, unless they are not about the global Z; every other type is a constraint of its own.
        var upright = OwnDiaphragms(use);
        var typeOf = ConstraintTypeOf(use);
        var assigned = use("JOINT CONSTRAINT ASSIGNMENTS").Where(r => !typeOf(r).Equals("Diaphragm", StringComparison.OrdinalIgnoreCase) || upright.Contains(S(r, "Constraint"))).ToList();
        foreach (var type in ExtrasDefs.ConstraintTypes)
        {
            foreach (var r in use("CONSTRAINT DEFINITIONS - " + type.ToUpperInvariant()))
            {
                var name = S(r, "Name");
                if (type == "Diaphragm" && !upright.Contains(name)) continue;
                var dofs = (type == "Local" ? ExtrasDefs.LocalDofs : ExtrasDefs.GlobalDofs).Where(d => Yes(r, d)).ToList();
                try
                {
                    ExtrasDefs.SetConstraint(m, name, type, S(r, "Axis"), ExtrasDefs.HasDofs(type) && dofs.Count == 0 ? null : dofs, type == "Weld" ? Math.Max(D(r, "Tolerance"), 1e-9) : 0, "");
                    // The file's own system, whether its table of systems is read yet or not.
                    if (type != "Local" && S(r, "CoordSys") is { Length: > 0 } system && !system.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) m.Extras!.Constraints.Find(x => x.Name == name)!.CoordSys = system;
                    if (type == "Diaphragm" && m.Extras?.Constraints.Find(x => x.Name == name) is { } own) { own.SemiRigid = Yes(r, "SemiRigid"); own.MultiLevel = Yes(r, "MultiLevel"); }
                    var mine = assigned.Where(a => S(a, "Constraint") == name && joints.ContainsKey(S(a, "Joint"))).Select(a => jointAt(S(a, "Joint"))).ToList();
                    if (mine.Count > 0) ExtrasDefs.AssignConstraint(m, mine, name);
                }
                catch (ArgumentException ex) { notes.Add($"Constraint {name}: {ex.Message}"); }
            }
        }
    }

    private static void Springs(StructuralModel m, List<Dictionary<string, string>> rows, Dictionary<string, Xyz> joints, Func<string, string> jointAt, List<string> notes)
    {
        // SAP2000 keeps a joint's stiffness on the joint; the Modeler keeps a named point spring, one for each set of values.
        var byValues = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var r in rows)
        {
            var j = S(r, "Joint");
            if (!joints.ContainsKey(j)) continue;
            var values = new[] { ("UX", "U1"), ("UY", "U2"), ("UZ", "U3"), ("RX", "R1"), ("RY", "R2"), ("RZ", "R3") }.ToDictionary(x => x.Item1, x => D(r, x.Item2));
            if (!values.Values.Any(v => v > 0)) continue;
            var key = string.Join(",", values.Values.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
            if (!byValues.TryGetValue(key, out var name))
            {
                name = "PS" + (byValues.Count + 1).ToString(CultureInfo.InvariantCulture);
                try { PropertyDefs.SetSpring(m, "point", name, values); } catch (ArgumentException ex) { notes.Add($"Spring at joint {j}: {ex.Message}"); continue; }
                byValues[key] = name;
            }
            var at = jointAt(j).Split('@');
            var pa = m.PointOn(at[0], at[1]);
            if (pa is null) m.PointAssigns.Add(pa = new PointAssign { Point = at[0], Story = at[1] });
            PropertyDefs.Put(pa.Extra, "SPRINGPROP", Quote(name));
        }
    }

    private static void Links(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, Dictionary<string, List<Dictionary<string, string>>> t, List<string> notes)
    {
        var general = use("LINK PROPERTY DEFINITIONS 01 - GENERAL");
        if (general.Count == 0) return;
        // SAP2000's own link rows are kept as they are (every type's every field), for Link/Support Property Data.
        foreach (var table in DefineTables.SapHinges.Keys.Where(k => k.StartsWith("Link Property Definitions ", StringComparison.OrdinalIgnoreCase) && char.IsDigit(k["Link Property Definitions ".Length])))
        {
            var fields = DefineTables.SapHinges[table];
            var kept = use(table.ToUpperInvariant()).Select(r => r.Where(kv => kv.Value.Length > 0 && fields.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                .ToDictionary(kv => fields.First(f => f.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)), kv => kv.Value, StringComparer.Ordinal)).Where(r => r.Count > 0).ToList();
            if (kept.Count == 0) continue;
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            m.DefinitionTables[table] = kept;
        }
        // Each direction's effective stiffness and damping, from whichever of SAP2000's link tables holds it.
        var dofRows = t.Keys.Where(k => k.StartsWith("LINK PROPERTY DEFINITIONS", StringComparison.OrdinalIgnoreCase) && k != "LINK PROPERTY DEFINITIONS 01 - GENERAL")
            .SelectMany(k => use(k)).Where(r => S(r, "DOF").Length > 0).ToList();
        foreach (var r in general)
        {
            var name = S(r, "Link");
            var type = S(r, "LinkType");
            var dofs = new Dictionary<string, (double, double)>();
            foreach (var d in dofRows.Where(x => S(x, "Link") == name))
            {
                var dof = S(d, "DOF").ToUpperInvariant();
                if (!PropertyDefs.LinkDofs.Contains(dof) || dofs.ContainsKey(dof)) continue;
                // A fixed direction holds (EtabsLinkTables.FixedStiffness), as in SyncSapLink.
                dofs[dof] = S(d, "Fixed").Equals("Yes", StringComparison.OrdinalIgnoreCase) ? (EtabsLinkTables.FixedStiffness, 0)
                    : (Math.Max(0, D(d, "TransKE", D(d, "RotKE"))), Math.Max(0, D(d, "TransCE", D(d, "RotCE"))));
            }
            if (dofs.Count == 0) dofs["U1"] = (0, 0);
            try { PropertyDefs.SetLink(m, name, PropertyDefs.EngineLinkType(type), dofs); }
            catch (ArgumentException ex) { notes.Add($"Link property {name}: {ex.Message}"); }
        }
    }

    private static void Hinges(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, Dictionary<string, List<Dictionary<string, string>>> t,
        Dictionary<string, (string Label, string Story)> frameAt, List<string> notes)
    {
        var rows = t.Keys.Where(k => k.StartsWith("FRAME HINGE ASSIGNS", StringComparison.OrdinalIgnoreCase)).SelectMany(k => use(k))
            .Where(r => S(r, "DOF").Length > 0 && frameAt.ContainsKey(S(r, "Frame"))).ToList();
        foreach (var g in rows.GroupBy(r => S(r, "Frame")))
        {
            var (label, story) = frameAt[g.Key];
            var hinges = g.Select(r => new PropertyDefs.HingeDef(D(r, "RelDist"), PropertyDefs.HingeDofs.Concat(PropertyDefs.MoreSapHingeDofs).FirstOrDefault(h => h.Replace("-", "") == S(r, "DOF").Replace("-", "").ToUpperInvariant()) ?? S(r, "DOF")))
                .GroupBy(h => (Math.Round(h.At, 6), h.Dof)).Select(x => x.First()).ToList();
            try { PropertyDefs.SetHinges(m, label, story, hinges); }
            catch (ArgumentException ex) { notes.Add($"Hinges on frame {g.Key}: {ex.Message}"); }
        }
    }

    private static void Moving(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, Dictionary<string, (string Label, string Story)> frameAt, List<string> notes)
    {
        void Try(string what, Action a) { try { a(); } catch (ArgumentException ex) { notes.Add($"{what}: {ex.Message}"); } }
        foreach (var lane in use("LANE DEFINITION DATA").GroupBy(r => S(r, "Lane")))
        {
            var frames = lane.Where(r => frameAt.ContainsKey(S(r, "Frame"))).Select(r => frameAt[S(r, "Frame")]).Select(f => f.Label + "@" + f.Story).ToList();
            var first = lane.First();
            if (frames.Count > 0) Try("Lane " + lane.Key, () => ExtrasDefs.SetLane(m, lane.Key, frames, D(first, "Offset"), D(first, "Width"),
                S2kWriter.LaneFields.Where(k => S(first, k).Length > 0).ToDictionary(k => k, k => S(first, k))));
        }
        foreach (var r in use("VEHICLES 1 - STANDARD VEHICLES"))
            Try("Vehicle " + S(r, "VehName"), () => ExtrasDefs.SetVehicle(m, S(r, "VehName"), S(r, "Type"), D(r, "ScaleFactor", 1), [], 0, dynAllow: S(r, "DynAllow").Length > 0 ? D(r, "DynAllow") : null));
        var stays = use("VEHICLES 2 - GENERAL VEHICLES 1 - GENERAL").Where(r => S(r, "StayInLane").Equals("Yes", StringComparison.OrdinalIgnoreCase)).Select(r => S(r, "VehName")).ToHashSet(StringComparer.Ordinal);
        foreach (var v in use("VEHICLES 3 - GENERAL VEHICLES 2 - LOADS").GroupBy(r => S(r, "VehName")))
        {
            // Rows as SAP2000 exports them (S02 of 2026-12-22, P2, P17b) keep each load's own length type; only an .s2k from
            // here gives its empty trailing load an axle.
            if (!v.Any(r => S(r, "LoadType").StartsWith("Trailing", StringComparison.OrdinalIgnoreCase) && S(r, "InterAxle").Length > 0))
            {
                Try("Vehicle " + v.Key, () => ExtrasDefs.SetVehicle(m, v.Key, "", 1, v.Select(r => new Axle { Type = S(r, "LoadType"), Load = D(r, "InterAxle"), Spacing = D(r, "InterMinD"), Max = D(r, "InterMaxD"), Uniform = D(r, "InterUnif") }).ToList(), 0, stays.Contains(v.Key)));
                continue;
            }
            var axles = new List<Axle>();
            var uniform = 0.0;
            foreach (var r in v)
            {
                var kind = S(r, "LoadType");
                if (kind.StartsWith("Leading", StringComparison.OrdinalIgnoreCase)) axles.Add(new Axle { Load = D(r, "InterAxle"), Spacing = 0 });
                else if (kind.StartsWith("Trailing", StringComparison.OrdinalIgnoreCase)) continue;
                else { axles.Add(new Axle { Load = D(r, "InterAxle"), Spacing = D(r, "InterMinD", D(r, "InterMaxD")) }); uniform = Math.Max(uniform, D(r, "InterUnif")); }
            }
            Try("Vehicle " + v.Key, () => ExtrasDefs.SetVehicle(m, v.Key, "", 1, axles, uniform, stays.Contains(v.Key)));
        }
        foreach (var c in use("VEHICLES 4 - VEHICLE CLASSES").GroupBy(r => S(r, "VehClass")))
            Try("Vehicle class " + c.Key, () => ExtrasDefs.SetVehicleClass(m, c.Key, c.Select(r => new ClassVehicle { Vehicle = S(r, "VehName"), Scale = D(r, "ScaleFactor", 1) }).ToList()));
        var lanesLoaded = use("CASE - MOVING LOAD 2 - LANES LOADED").ToLookup(r => (S(r, "Case"), S(r, "AssignNum")));
        foreach (var c in use("CASE - MOVING LOAD 1 - LANE ASSIGNMENTS").GroupBy(r => S(r, "Case")))
        {
            var assigns = c.Select(r => new MovingAssign
            {
                Class = S(r, "VehClass"), Scale = D(r, "ScaleFactor", 1), MinLoaded = (int)D(r, "MinLoaded", 1), MaxLoaded = (int)D(r, "MaxLoaded"),
                Lanes = lanesLoaded[(c.Key, S(r, "AssignNum"))].Select(x => S(x, "Lane")).Where(x => x.Length > 0).ToList(),
            }).ToList();
            // MaxLoaded equal to the number of lanes is the default (0: all of them).
            foreach (var a in assigns) if (a.MaxLoaded == a.Lanes.Count) a.MaxLoaded = 0;
            Try("Moving load case " + c.Key, () => ExtrasDefs.SetMovingCase(m, c.Key, assigns, true));
        }
    }
}
