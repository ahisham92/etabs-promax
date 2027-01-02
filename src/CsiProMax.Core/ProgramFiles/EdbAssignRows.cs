using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The rows of ETABS's own assignment tables that an .EDB holds in its object records and the .e2k has no keyword for
/// (Assign > Frame, Shell and Joint: added mass, partial fixity, insertion point mirror and joint offsets), read into
/// each object's <see cref="Assign.Tables"/> as the Engine keeps them, and the same rows of the Engine's model seen the
/// way the file can hold them (every-button test on Ahmed's run copy 2026-12-06: frame B608, area F32, joint 546). The
/// layouts are ETABS 23.2's own saves of request 18 (see <see cref="EdbEdits"/>'s AssignRows part).
/// </summary>
public static partial class EdbModel
{
    public const string FrameMassTable = "Frame Assignments - Additional Mass", AreaMassTable = "Area Assignments - Additional Mass",
        JointMassTable = "Joint Assignments - Additional Mass", OutputStationsTable = "Frame Assignments - Output Stations",
        AutoEdgeTable = "Area Assignments - Auto Edge Constraints", AreaMaterialTable = "Area Assignments - Material Overwrites", AreaRibTable = SafeKept.RibTable;

    /// <summary>The tables the file's records hold and the Engine writes: the rows are compared by what they mean.</summary>
    public static readonly string[] RecordTables = [FrameMassTable, AreaMassTable, JointMassTable, AssignTables.PartialFixity, AssignTables.Insertion, AreaMaterialTable, AutoEdgeTable, FrameMeshTable, FloorMeshTable,
        FrameLimitsTable, FrameMaterialTable, FrameCrackingTable, AreaCrackingTable, AreaThicknessTable, AreaInsertionTable, AreaRibTable, OpenWindTable, AssignTables.EndOffsets, MomentBeam.Table, WallHingeBars.Table];

    /// <summary>A frame's open structure wind: whether the wind loads it, its ice thickness and a net force coefficient of the user's
    /// (138 of series 3). Its LINELOAD line says the last two.</summary>
    public const string OpenWindTable = "Frame Loads Assignments - Open Structure Wind Parameters";

    /// <summary>The tables ETABS showed the places of in AS1a to AS1c (2026-12-23, EdbEdits.AssignKinds.cs). An area's insertion point itself is
    /// in the .e2k's words (CARDINALPOINT, TRANSFORMSTIFFNESSFOROFFSETS): its rows here are the joint offsets.</summary>
    public const string FrameLimitsTable = "Frame Assignments - Tension and Compression Limits", FrameMaterialTable = "Frame Assignments - Material Overwrites",
        FrameCrackingTable = "Frame Assignments - Floor Cracking", AreaCrackingTable = "Area Assignments - Floor Cracking",
        AreaThicknessTable = "Area Assignments - Thickness Overwrites", AreaInsertionTable = "Area Assignments - Insertion Point";

    /// <summary>A frame's auto mesh: the .e2k's words say on or off and the least number of segments, its record the rest (meshed at
    /// joints or not, at crossings or not, a longest length).</summary>
    public const string FrameMeshTable = "Frame Assignments - Frame Auto Mesh Options";

    /// <summary>A floor's auto mesh: the .e2k has words for every option but one, Rigid Diaphragm and Mass Only, which stays a row.</summary>
    public const string FloorMeshTable = "Area Assignments - Floor Auto Mesh Options", RigidMesh = "Rigid Diaphragm and Mass Only";
    public static bool IsRigidMesh(Assign a) => MeaningOf(a, FloorMeshTable).GetValueOrDefault("MeshOption") == RigidMesh;

    /// <summary>The area tables of <see cref="RecordTables"/>.</summary>
    public static readonly string[] AreaRecordTables = [AreaMassTable, AreaMaterialTable, AutoEdgeTable, FloorMeshTable, AreaCrackingTable, AreaThicknessTable, AreaInsertionTable, AreaRibTable, WallHingeBars.Table];

    /// <summary>The assignment rows the file's records hold, put on the model's objects (after the text is read).</summary>
    public static void PutAssignRows(ProgramFile file, StructuralModel model)
    {
        var writer = MakeWriter(file);
        writer.Write();
        // The slab line releases too: without them the model a save compares with had none, and each save wrote them again.
        writer.PutSlabLineReleases(model);
        writer.PutAssignRows(model);
        writer.PutDisplayColours(model);
        writer.PutSafeShapes(model); // a tee whose web tapers and a General section, or each save wrote them again
        writer.PutRigidZones(model);
    }

    internal sealed partial class Writer
    {
        /// <summary>Each object's rows of <see cref="RecordTables"/> from its record. Call after <see cref="Write"/>.</summary>
        public void PutAssignRows(StructuralModel model)
        {
            PutSpandrelRows(model);
            void Put(Assign? a, string table, Dictionary<string, string>? row)
            {
                if (a is null || row is null || row.Count == 0) return;
                AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [row] });
            }
            var lines = model.LineAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
            foreach (var f in frames)
            {
                if (f.Class != "Frame") continue;
                var a = lines.GetValueOrDefault((LineName(f), Story(f.Field("Story")!.Number)));
                if (a is null) continue;
                PutFrameOverwrites(model, a, f); // DesignOverwrites.cs
                WorkedOutKeep(f, a.Section, true, f.Field("Section") is { Number: > 0 } used ? Name(frameSections, used.Number) : null);
                PutBracing(a, f);
                if (f.Field("Mass") is { Class: "FrameMass", Items: { Count: 3 } m }) Put(a, FrameMassTable, new() { ["AddedMass"] = N(m[2].Double) });
                if (f.Field("Fixity") is { Class: "FrameFixity", Items: { Count: 3 } fx } && fx[2].Items is { Count: 12 } springs)
                {
                    var row = new Dictionary<string, string>();
                    for (var d = 0; d < 6; d++)
                        for (var e = 0; e < 2; e++)
                            if (springs[2 * d + e].Double != 0) row[EdbEdits.FixityDofs[d] + (e == 0 ? "I" : "J") + "Spring"] = N(springs[2 * d + e].Double);
                    Put(a, AssignTables.PartialFixity, row);
                }
                // The auto mesh record: 1 at joints, 2 at crossings, 4 a longest length given at 6.
                if (Child(f, "S_FrameAutoMesh") is { Items: { Count: > 6 } mesh } && mesh[0].Number != 0)
                {
                    var row = new Dictionary<string, string>();
                    if (mesh[1].Number == 0) row["AtIntJoints"] = "No";
                    if (mesh[2].Number == 0) row["AtIntersect"] = "No";
                    if (mesh[4].Number == 1) { row["MaxLength"] = "Yes"; row["SegLength"] = N(mesh[6].Double); }
                    if (row.Count > 0)
                    {
                        row["AutoMesh"] = "Yes";
                        // The least number too, which the .e2k's words also say: a row without it means none (frames 45 and 49 of AS1a lost it).
                        if (mesh[3].Number == 1) { row["MinNumber"] = "Yes"; row["NumSegments"] = N(mesh[5].Number); }
                        Put(a, FrameMeshTable, row);
                    }
                }
                if (f.Items is { Count: > EdbEdits.FMirror2 } items)
                {
                    var row = new Dictionary<string, string>();
                    if (items[EdbEdits.MirrorAt(f)].Number == 1) row["Mirror2"] = "Yes";
                    if (items[EdbEdits.MirrorAt(f) + 1].Number == 1) row["Mirror3"] = "Yes";
                    if (EdbEdits.FrameOffsetsOf(f) is var (offsets, local))
                    {
                        row["OffsetCSys"] = local ? "Local" : "Global";
                        for (var k = 0; k < 6; k++) if (offsets[k] != 0) row[EdbEdits.OffsetNames[k]] = N(offsets[k]);
                    }
                    Put(a, AssignTables.Insertion, row);
                }
                if (EdbEdits.LimitsOf(f) is var (tension, compression) && (tension ?? compression) is not null)
                {
                    var row = new Dictionary<string, string> { ["IncludeTens"] = tension is null ? "No" : "Yes" };
                    if (tension is { } t) row["TensLimit"] = N(t);
                    row["IncludeComp"] = compression is null ? "No" : "Yes";
                    if (compression is { } c) row["CompLimit"] = N(c);
                    Put(a, FrameLimitsTable, row);
                }
                if (EdbEdits.FrameMaterialOf(f) is var over and > 0) Put(a, FrameMaterialTable, new() { ["Material"] = Material(over) });
                if (EdbEdits.OpenWindOf(f) is var (loaded, ice, coefficient) && (!loaded || ice != 0 || coefficient is not null))
                    Put(a, OpenWindTable, new() { ["IsLoaded"] = loaded ? "Yes" : "No", ["IceThick"] = N(ice), ["CoeffType"] = coefficient is null ? "Program Calculated" : "User", ["UserCoeff"] = coefficient is { } own ? N(own) : "" });
                // The words hold the offsets themselves; the row's option is left out of Set's reading of them by giving none.
                if (EdbEdits.SelfWeightOf(f) is var weight and > 0) Put(a, AssignTables.EndOffsets, new() { ["SelfWtOpt"] = AssignTables.SelfWeightOptions[weight] });
                if (EdbEdits.MomentBeamOf(f) is { } connection) Put(a, MomentBeam.Table, connection.Row());
                if (EdbEdits.CrackingOf(f)) Put(a, FrameCrackingTable, new() { ["Consider"] = "Yes" });
            }
            var areas = model.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
            foreach (var s in shells4)
            {
                var area = areas.GetValueOrDefault((AreaName(s), Story(s.Field("Story")!.Number)));
                // Where a ribbed or waffle slab's ribs start (R1 to R5, 2026-12-31); 0 and 0 is what every floor has.
                if (s.Field("RibX") is { } ribX && s.Field("RibY") is { } ribY && (ribX.Double != 0 || ribY.Double != 0)) Put(area, AreaRibTable, new() { ["X"] = N(ribX.Double), ["Y"] = N(ribY.Double) });
                Put(area, WallHingeBars.Table, EdbEdits.WallHingeBarsOf(s, Material, n => n > 0 && n <= rebars.Count ? rebars[(int)n - 1] : ""));
                if (EdbEdits.CrackingOf(s)) Put(area, AreaCrackingTable, new() { ["Consider"] = "Yes" });
                void Rows(string table, IEnumerable<Dictionary<string, string>> rows)
                {
                    if (area is not null && rows.ToList() is { Count: > 0 } all) AssignTables.Set(area, new Dictionary<string, List<Dictionary<string, string>>> { [table] = all });
                }
                string Corner(int k) => k.ToString(CultureInfo.InvariantCulture);
                Rows(AreaThicknessTable, EdbEdits.ThicknessesOf(s).Select(t => new Dictionary<string, string> { ["PointNumber"] = Corner(t.Key), ["Thickness"] = N(t.Value) }));
                var (moved, own) = EdbEdits.AreaOffsetsOf(s);
                Rows(AreaInsertionTable, moved.Select(o => new Dictionary<string, string> { ["CoordSys"] = own ? "Local" : "Global", ["PointNumber"] = Corner(o.Key), ["Offset1"] = N(o.Value[0]), ["Offset2"] = N(o.Value[1]), ["Offset3"] = N(o.Value[2]) }));
                if (area is not null) { WorkedOutKeep(s, area.Section, false); PutSlabOverwrites(area, s); PutShellOverwrites(model, area, s); }
                if (s.Field("Mass") is { Class: "ShellMass", Items: { Count: 4 } m })
                    Put(area, AreaMassTable, new() { ["AddedMass"] = N(m[3].Double) });
                // Edge releases (E1, AS1a), in the table of ETABS's and SAFE's own form. Without them a floor deleted and put
                // back by Undo came back with no release and no word of it (SAFE fault hunt, 2026-12-23).
                if (area is not null && EdbEdits.EdgesReleased(s) is { Count: > 0 } released)
                    AssignTables.Set(area, new Dictionary<string, List<Dictionary<string, string>>> { [AssignTables.EdgeReleases] = [.. released.Select(e => EdgeRow(e.Key, e.Value))] });
                // Material overwrite: field 31, the material from 1 (A09); auto edge constraint off: field 58 = 0 (A11).
                if (s.Items is { Count: > EdbEdits.SEdgeConstraint } si)
                {
                    if (si[EdbEdits.SMaterialOverwrite].Number > 0) Put(area, AreaMaterialTable, new() { ["Material"] = Material(si[EdbEdits.SMaterialOverwrite].Number) });
                    if (si[EdbEdits.SFloorMesh].Number == EdbEdits.RigidFloorMesh && s.Field("WallMesh")?.Number != -2 && s.Field("Kind")?.Number == 3) Put(area, FloorMeshTable, new() { ["MeshOption"] = RigidMesh });
                    if (si[EdbEdits.SEdgeConstraint].Number == 0) Put(area, AutoEdgeTable, new() { ["Constraint"] = "No" });
                }
            }
            var points = model.PointAssigns.GroupBy(a => (a.Point, a.Story)).ToDictionary(g => g.Key, g => g.First());
            foreach (var j in joints)
            {
                // The size of each force for punching shear: fields 7 and 8 (EdbEdits.SetJointForceSize).
                var sizes = (j.Items![EdbEdits.JForces].Items ?? []).Where(l => l is { Class: "JointForceLoad", Items: { Count: 10 } i } && (i[7].Double != 0 || i[8].Double != 0) && i[2].Number > 0 && i[2].Number <= patterns.Count)
                    .Select(l => new Dictionary<string, string> { ["LoadPattern"] = patterns[(int)l.Items![2].Number - 1], ["XDim"] = N(l.Items[7].Double), ["YDim"] = N(l.Items[8].Double) }).ToList();
                if (sizes.Count > 0)
                {
                    if (!points.TryGetValue(Where(j), out var held))
                    {
                        var (point, story) = Where(j);
                        model.PointAssigns.Add(points[(point, story)] = held = new PointAssign { Point = point, Story = story });
                    }
                    AssignTables.Set(held, new Dictionary<string, List<Dictionary<string, string>>> { [AssignTables.JointForceSize] = sizes });
                }
                if (j.Field("Mass") is not { Class: "JointMass", Items: { Count: 5 } m } || m[2].Items is not { Count: 6 } v) continue;
                // A joint the text says nothing of gets an assignment to hold the row, as for the force sizes: without it a mass
                // written on such a joint read back as none, and the save was refused (single changes on 00-base, 2026-12-23).
                if (!points.TryGetValue(Where(j), out var massed))
                {
                    var (point, story) = Where(j);
                    model.PointAssigns.Add(points[(point, story)] = massed = new PointAssign { Point = point, Story = story });
                }
                Put(massed, JointMassTable, JointMassRow(v.Select(x => x.Double).ToList()));
            }
        }
    }

    /// <summary>An edge's releases as the table's row: Yes for each direction let go, with the stiffness of its spring when it has one.</summary>
    static Dictionary<string, string> EdgeRow(int edge, double?[] release)
    {
        var row = new Dictionary<string, string> { ["EdgeNumber"] = edge.ToString(CultureInfo.InvariantCulture) };
        for (var k = 0; k < EdbEdits.EdgeDofs.Length; k++)
            if (release[k] is { } spring)
            {
                row["R" + EdbEdits.EdgeDofs[k]] = "Yes";
                if (spring != 0) row["S" + EdbEdits.EdgeDofs[k]] = N(spring);
            }
        return row;
    }

    /// <summary>A joint's six masses as the table's row: one X and Y mass (ETABS's table has one), Z and the three moments.</summary>
    static Dictionary<string, string> JointMassRow(IReadOnlyList<double> m)
    {
        var row = new Dictionary<string, string>();
        if (m[0] != 0 || m[1] != 0) row["MassXY"] = N(m[0]);
        if (m[2] != 0) row["MassZ"] = N(m[2]);
        if (m[3] != 0) row["MMIX"] = N(m[3]);
        if (m[4] != 0) row["MMIY"] = N(m[4]);
        if (m[5] != 0) row["MMIZ"] = N(m[5]);
        return row;
    }

    /// <summary>The sizes of a joint's forces by load pattern, 0 by 0 left out, and so is a size in a pattern the joint has
    /// no force in: it is part of the force (EdbEdits.SetJointForceSize).</summary>
    public static Dictionary<string, (double X, double Y)> ForceSizes(PointAssign? a, ILookup<(string, string), string> forces)
    {
        var sizes = new Dictionary<string, (double, double)>(StringComparer.Ordinal);
        if (a?.Tables is null || !a.Tables.TryGetValue(AssignTables.JointForceSize, out var rows)) return sizes;
        foreach (var r in rows)
        {
            var pattern = r.GetValueOrDefault("LoadPattern") ?? "";
            Num(r.GetValueOrDefault("XDim"), out var x);
            Num(r.GetValueOrDefault("YDim"), out var y);
            if ((x != 0 || y != 0) && forces[(a.Point, a.Story)].Contains(pattern)) sizes[pattern] = (x, y);
        }
        return sizes;
    }

    /// <summary>The load patterns each joint has a force in.</summary>
    public static ILookup<(string, string), string> ForcePatterns(StructuralModel m) =>
        m.PointLoads.Where(l => E2kText.Value(l.Tokens, "TYPE") == "FORCE").ToLookup(l => (l.Object, l.Story), l => l.Pattern);

    static bool Num(string? text, out double value) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// A row of <see cref="RecordTables"/> as the file can hold it: values with what they mean (numbers as numbers, 0, No
    /// and blanks left out, as ETABS shows no row for an object with none). An empty result is "none".
    /// </summary>
    public static Dictionary<string, string> MeaningOf(string table, IReadOnlyDictionary<string, string>? row)
    {
        var o = new Dictionary<string, string>(StringComparer.Ordinal);
        if (row is null) return o;
        if (table.Equals(WallHingeBars.Table, StringComparison.OrdinalIgnoreCase)) return WallHingeBars.Meaning(row);
        // A frame's mesh: only what its words leave out, at joints and at crossings both Yes unless the row says No.
        if (table.Equals(FrameMeshTable, StringComparison.OrdinalIgnoreCase))
        {
            string V(string k) => (row.GetValueOrDefault(k) ?? "").Trim();
            if (V("AutoMesh").Equals("No", StringComparison.OrdinalIgnoreCase)) return o;
            foreach (var k in new[] { "AtIntJoints", "AtIntersect" }) if (V(k).Equals("No", StringComparison.OrdinalIgnoreCase)) o[k] = "No";
            if (V("MaxLength").Equals("Yes", StringComparison.OrdinalIgnoreCase) && Num(V("SegLength"), out var longest) && longest > 0) o["SegLength"] = N(longest);
            return o;
        }
        // The words say the options a floor's row has words for, and its Add Restraints.
        if (table.Equals(FloorMeshTable, StringComparison.OrdinalIgnoreCase) && (row.GetValueOrDefault("MeshOption") ?? "").Trim().StartsWith("Rigid", StringComparison.OrdinalIgnoreCase))
        {
            o["MeshOption"] = RigidMesh;
            return o;
        }
        // Auto edge constraint: Yes is every area's default, so only No means something (A11).
        if (table.Equals(AutoEdgeTable, StringComparison.OrdinalIgnoreCase))
        {
            if ((row.GetValueOrDefault("Constraint") ?? "").Trim().Equals("No", StringComparison.OrdinalIgnoreCase)) o["Constraint"] = "No";
            return o;
        }
        // Loaded, with no ice and the program's own coefficient is what every frame has.
        if (table.Equals(OpenWindTable, StringComparison.OrdinalIgnoreCase))
        {
            if ((row.GetValueOrDefault("IsLoaded") ?? "").Trim().Equals("No", StringComparison.OrdinalIgnoreCase)) o["IsLoaded"] = "No";
            if (Num(row.GetValueOrDefault("IceThick"), out var ice) && ice != 0) o["IceThick"] = N(ice);
            if ((row.GetValueOrDefault("CoeffType") ?? "").Trim().StartsWith("User", StringComparison.OrdinalIgnoreCase)) o["UserCoeff"] = Num(row.GetValueOrDefault("UserCoeff"), out var own) ? N(own) : "0";
            return o;
        }
        if (table.Equals(AssignTables.EndOffsets, StringComparison.OrdinalIgnoreCase))
        {
            if (row.GetValueOrDefault("SelfWtOpt") is { Length: > 0 } weight && weight != "Auto") o["SelfWtOpt"] = weight;
            return o;
        }
        if (table.Equals(FrameLimitsTable, StringComparison.OrdinalIgnoreCase))
        {
            // A limit counts when it is included, one of 0 too (a brace that takes no tension).
            foreach (var (include, limit) in new[] { ("IncludeTens", "TensLimit"), ("IncludeComp", "CompLimit") })
                if ((row.GetValueOrDefault(include) ?? "").Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase)) o[limit] = Num(row.GetValueOrDefault(limit), out var force) ? N(force) : "0";
            return o;
        }
        if (table.Equals(AreaMaterialTable, StringComparison.OrdinalIgnoreCase) || table.Equals(FrameMaterialTable, StringComparison.OrdinalIgnoreCase))
        {
            if ((row.GetValueOrDefault("Material") ?? "").Trim() is { Length: > 0 } mat && !mat.Equals("None", StringComparison.OrdinalIgnoreCase) && !mat.Equals("Default", StringComparison.OrdinalIgnoreCase)) o["Material"] = mat;
            return o;
        }
        foreach (var (k, v) in row)
        {
            var t = (v ?? "").Trim();
            if (t.Length == 0 || t.Equals("No", StringComparison.OrdinalIgnoreCase)) continue;
            if (Num(t, out var d)) { if (d != 0) o[k] = N(d); continue; }
            o[k] = t;
        }
        if (table.Equals(AssignTables.PartialFixity, StringComparison.OrdinalIgnoreCase))
            foreach (var k in o.Keys.Where(k => !k.EndsWith("Spring", StringComparison.Ordinal)).ToList()) o.Remove(k);
        if (table.Equals(AssignTables.Insertion, StringComparison.OrdinalIgnoreCase))
        {
            // The stiffness transform is the .e2k's TRANSFORMSTIFF (field 61), said in the text; Yes (no transform) is the default.
            o.Remove("NoTransform");
            if (!new[] { "XI", "YI", "ZI", "XJ", "YJ", "ZJ" }.Any(o.ContainsKey)) o.Remove("OffsetCSys");
            o.Remove("CardinalPt"); // the .e2k's CARDINALPT
        }
        return o;
    }

    /// <summary>The meaning of an object's row of a table, or none. A table with a row a corner (an area's thickness overwrites and joint
    /// offsets) gives each number under its corner: "2.Offset1".</summary>
    public static Dictionary<string, string> MeaningOf(Assign a, string table)
    {
        var rows = a.Tables?.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value;
        // The words of a file that has no row say a type too; a row that is none of ETABS's own stays as it is, to be named.
        if (table == MomentBeam.Table) return MomentBeam.Of(a)?.Row() ?? MeaningOf(table, rows?.FirstOrDefault());
        var offsets = table.Equals(AreaInsertionTable, StringComparison.OrdinalIgnoreCase);
        if (!offsets && !table.Equals(AreaThicknessTable, StringComparison.OrdinalIgnoreCase)) return MeaningOf(table, rows?.FirstOrDefault());
        var o = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in rows ?? [])
            foreach (var key in offsets ? OffsetKeys : ["Thickness"])
                if (Num(row.GetValueOrDefault(key), out var v) && v != 0)
                {
                    o[(row.GetValueOrDefault("PointNumber") ?? "?").Trim() + "." + key] = N(v);
                    if (offsets) o["CoordSys"] = (row.GetValueOrDefault("CoordSys") ?? "").Trim().Equals("Global", StringComparison.OrdinalIgnoreCase) ? "Global" : "Local";
                }
        return o;
    }

    internal static readonly string[] OffsetKeys = ["Offset1", "Offset2", "Offset3"];

    public static bool SameMeaning(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var w) && w == kv.Value);
}
