using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Rows of ETABS's own assignment tables on frames, areas and joints (assign_frame_data, assign_shell_data and
/// assign_joint_data "tables"), saved into the .EDB (every-button test on Ahmed's run copy 2026-12-06 08:15 UTC refused
/// them on frame B608, area F32 and joint 546):
/// - added mass (frame, area, joint), partial fixity springs and the insertion point's mirror and Global Z joint offsets
///   are written into the object's record (EdbEdits AssignRows, from ETABS 23.2's saves A01-A07 of request 18) and read
///   back from it;
/// - output stations are the .e2k's MINNUMSTA / MAXSTASPC words, so the row becomes those words;
/// - an auto edge constraint of Yes is what ETABS gives every slab and wall (its table lists all 1,073 of the run copy);
///   No is shell field 58 = 0, and a material overwrite field 31 (request 19's A09, A11);
/// - tension and compression limits, a frame's material overwrite, floor cracking, thickness overwrites and joint offsets are in the
///   places AS1a to AS1c showed (2026-12-23, EdbEdits.AssignKinds.cs);
/// - a concrete frame's and a slab's design overwrites are written into their records and compared there (DesignOverwrites.cs);
/// - rows of SAP2000's own tables (kept while the model was made for SAP2000, set_model_program; edge releases and panel
///   zones by SAP2000's forms) are no ETABS input, as Ahmed decided for definition tables (2026-12-05).
/// </summary>
public static partial class EdbSave
{
    /// <summary>SAP2000's own object tables that the ETABS catalogue of AssignTables also lists by their SAP2000 names.</summary>
    static readonly HashSet<string> SapOnlyAssignTables = new(StringComparer.OrdinalIgnoreCase) { "Area Edge Release Assignments", "Joint Panel Zone Assignments" };

    /// <summary>Whether an object table is ETABS input (not SAP2000's own).</summary>
    static bool IsEtabsAssignTable(string table) =>
        !SapObjectTables.Tables.ContainsKey(table) && !SapOnlyAssignTables.Contains(table)
        && !(ProgramForms.OverwriteCatalog(ProgramOptions.Sap2000).ContainsKey(table) && !ProgramForms.OverwriteCatalog(ProgramOptions.Etabs).ContainsKey(table));


    /// <summary>An object's rows as compared for the text file's "no place": without the tables written from records,
    /// ETABS's default auto edge constraint, other programs' tables and the design overwrites written from the records.</summary>
    static Dictionary<string, List<Dictionary<string, string>>>? AssignRowsView(Dictionary<string, List<Dictionary<string, string>>>? tables)
    {
        if (tables is null) return null;
        var view = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (table, rows) in tables)
        {
            if (!IsEtabsAssignTable(table) || AssignTables.IsDesignRows(table) || table.Equals(AssignTables.EdgeReleases, StringComparison.OrdinalIgnoreCase) || EdbModel.RecordTables.Contains(table, StringComparer.OrdinalIgnoreCase) || table.Equals(AssignTables.JointForceSize, StringComparison.OrdinalIgnoreCase) || table.Equals(EdbModel.OutputStationsTable, StringComparison.OrdinalIgnoreCase)) continue;
            // A design overwrite the record holds is written and read back there (DesignOverwrites.cs); any other is refused by its name.
            if (EdbModel.OverwritesOf(table).Length > 0) { if (OverwritesNotWritten(table, rows) is { } left) view[$"{table} ({string.Join(", ", left.Keys)})"] = [left]; continue; }
            // A wind pressure coefficient of 0, the form's own to start with, is no load.
            if (table.Equals("Area Load Assignments - Wind Pressure Coefficients", StringComparison.OrdinalIgnoreCase) && rows.TrueForAll(r => !E2kText.TryNumber(r.GetValueOrDefault("Cp") ?? "0", out var cp) || cp == 0)) continue;
            view[table] = rows;
        }
        return view.Count > 0 ? view : null;
    }

    /// <summary>An Output Stations row becomes the frame's .e2k words (MINNUMSTA n, or MAXSTASPC s), in place of the old.</summary>
    static void OutputStationsToText(StructuralModel m)
    {
        foreach (var a in m.LineAssigns)
        {
            if (a.Tables?.FirstOrDefault(t => t.Key.Equals(EdbModel.OutputStationsTable, StringComparison.OrdinalIgnoreCase)) is not { Key: { } key, Value: [var row, ..] }) continue;
            var option = row.GetValueOrDefault("StationOpt") ?? "";
            var (word, value) = option.StartsWith("Min", StringComparison.OrdinalIgnoreCase) ? ("MINNUMSTA", row.GetValueOrDefault("MinStations"))
                : option.StartsWith("Max", StringComparison.OrdinalIgnoreCase) ? ("MAXSTASPC", row.GetValueOrDefault("MaxSpacing")) : ("", null);
            if (word.Length == 0 || !E2kText.TryNumber(value ?? "", out var number)) continue;
            var placed = false;
            foreach (var line in a.Extra)
                for (var i = 0; i + 1 < line.Count; i += 1)
                    if (line[i] is "MINNUMSTA" or "MAXSTASPC")
                    {
                        if (!placed) { line[i] = word; line[i + 1] = E2kText.Number(number); placed = true; }
                        else { line.RemoveRange(i, 2); i--; }
                    }
            if (!placed) a.Extra.Add([word, E2kText.Number(number)]);
            a.Tables!.Remove(key);
            if (a.Tables.Count == 0) a.Tables = null;
        }
    }

    const string OpenWind = "OPENSTRUCTWIND";

    /// <summary>A frame's open structure wind row said on its LINELOAD line too, in place of the one it had.</summary>
    static void OpenWindToText(StructuralModel m)
    {
        foreach (var a in m.LineAssigns)
        {
            if (a.Tables?.Keys.Any(k => k.Equals(EdbModel.OpenWindTable, StringComparison.OrdinalIgnoreCase)) != true) continue;
            var row = EdbModel.MeaningOf(a, EdbModel.OpenWindTable);
            m.LineLoads.RemoveAll(l => l.Object == a.Label && l.Story == a.Story && E2kText.Value(l.Tokens, "TYPE") == OpenWind);
            if (row.Count == 0) continue;
            List<string> words = ["TYPE", E2kText.Quote(OpenWind)];
            if (row.ContainsKey("IsLoaded")) words.AddRange(["ELMLOADEDBYWIND", E2kText.Quote("NO")]);
            if (row.TryGetValue("IceThick", out var ice)) words.AddRange(["ICETHICKNESS", ice]);
            if (row.TryGetValue("UserCoeff", out var own)) words.AddRange(["CF", own]);
            m.LineLoads.Add(new LineLoad { Object = a.Label, Story = a.Story, Tokens = words });
        }
    }

    /// <summary>An area's Local Axes row (Angle only, as SAP2000's form gives it; every-button test 2026-12-06 on F695)
    /// becomes the area's ANG word, which the writer turns as it does any area angle.</summary>
    static void AreaLocalAxesToText(StructuralModel m)
    {
        const string table = "Area Assignments - Local Axes";
        foreach (var a in m.AreaAssigns)
        {
            if (a.Tables?.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)) is not { Key: { } key, Value: [var row] }) continue;
            if (row.Any(kv => kv.Value.Length > 0 && kv.Key is not ("Angle" or "UniqueName" or "Label" or "Story" or "GUID"))) continue;
            if (!E2kText.TryNumber(row.GetValueOrDefault("Angle") ?? "", out var angle)) continue;
            var placed = false;
            foreach (var line in a.Extra)
                for (var i = 0; i + 1 < line.Count; i++)
                    if (line[i] == "ANG")
                    {
                        if (!placed) { line[i + 1] = E2kText.Number(angle); placed = true; }
                        else { line.RemoveRange(i, 2); i--; }
                    }
            if (!placed && angle != 0) a.Extra.Add(["ANG", E2kText.Number(angle)]);
            a.Tables!.Remove(key);
            if (a.Tables.Count == 0) a.Tables = null;
        }
    }

    /// <summary>The writer's steps for the rows the records hold, where the Engine's differ from the file's by meaning.</summary>
    static void AssignRowSteps(StructuralModel before, StructuralModel now, EdbModel.ObjectNames names, MadeInSave made, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits, List<string> refused)
    {
        void Do(string what, Action<EdbEdits> step) { plan.Add((what, step)); edits.Add(what); }
        void No(string what) => refused.Add(what + " is not written into the .EDB by the Engine yet");
        Dictionary<string, string> M(Assign? a, string table) => a is null ? [] : EdbModel.MeaningOf(a, table);
        var wasLines = before.LineAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.LineAssigns)
        {
            var old = wasLines.GetValueOrDefault((a.Label, a.Story));
            var label = $"frame {a.Label} at {a.Story}";
            var changed = EdbModel.RecordTables.Where(t => !EdbModel.AreaRecordTables.Contains(t) && t != EdbModel.JointMassTable && !EdbModel.SameMeaning(M(old, t), M(a, t))).ToList();
            if (changed.Count == 0) continue;
            // A frame drawn in the same save has its name once its own step has run.
            string U() => names.Frames.GetValueOrDefault((a.Label, a.Story)) ?? made.Frames.GetValueOrDefault((a.Label, a.Story)) ?? throw new NotSupportedException($"{label}: the frame was not made in this save");
            foreach (var table in changed)
            {
                var row = M(a, table);
                if (table == EdbModel.FrameMassTable)
                {
                    if (row.Keys.Any(k => k != "AddedMass")) { No($"{label}: added mass {string.Join(" ", row)}"); continue; }
                    Value(row, "AddedMass", out var mass); // 0 when it is taken off
                    Do($"{label}: added mass {EdbModel.N(mass)}", e => e.SetFrameMass(U(), mass));
                }
                else if (table == AssignTables.PartialFixity)
                {
                    var springs = new double[6, 2];
                    var (i, j) = PropertyDefs.ReleasesOf(a);
                    var bad = new List<string>();
                    foreach (var (k, v) in row)
                    {
                        var dof = Array.IndexOf(EdbEdits.FixityDofs, k.Length > 7 ? k[..^7] : "");
                        var end = k.Length > 7 ? k[^7] : ' ';
                        if (dof < 0 || end is not ('I' or 'J') || !E2kText.TryNumber(v, out var stiff) || !(end == 'I' ? i : j).Contains(EdbEdits.FixityDofs[dof])) { bad.Add($"{k} {v}"); continue; }
                        springs[dof, end == 'I' ? 0 : 1] = stiff;
                    }
                    if (bad.Count > 0) { No($"{label}: partial fixity {string.Join(", ", bad)} (a spring needs its release)"); continue; }
                    Do($"{label}: partial fixity {string.Join(" ", row.Select(kv => kv.Key + " " + kv.Value))}", e => e.SetFramePartialFixity(U(), springs));
                }
                else if (table == EdbModel.FrameMeshTable)
                {
                    var (joints, crossings) = (!row.ContainsKey("AtIntJoints"), !row.ContainsKey("AtIntersect"));
                    double? longest = Value(row, "SegLength", out var length) ? length : null;
                    Do($"{label}: auto mesh at joints {(joints ? "Yes" : "No")}, at crossings {(crossings ? "Yes" : "No")}, {(longest is { } l ? $"no longer than {EdbModel.N(l)}" : "any length")}", e => e.SetFrameMeshAt(U(), joints, crossings, longest));
                }
                else if (table == AssignTables.Insertion)
                {
                    if (row.Keys.Except(["Mirror2", "Mirror3", "OffsetCSys", .. EdbEdits.OffsetNames]).ToList() is { Count: > 0 } other) { No($"{label}: insertion point {string.Join(" ", row)} ({string.Join(" ", other)})"); continue; }
                    var (mirror2, mirror3) = (row.ContainsKey("Mirror2"), row.ContainsKey("Mirror3"));
                    var local = !(row.GetValueOrDefault("OffsetCSys") ?? "Global").Equals("Global", StringComparison.OrdinalIgnoreCase);
                    var offsets = EdbEdits.OffsetNames.Select(k => Value(row, k, out var o) ? o : 0).ToArray();
                    Do($"{label}: insertion point{(mirror2 ? " mirror 2" : "")}{(mirror3 ? " mirror 3" : "")} {(local ? "local" : "global")} offsets {string.Join(" ", offsets.Select(EdbModel.N))}", e => e.SetFrameInsertion(U(), mirror2, mirror3, offsets, local));
                }
                else if (table == EdbModel.FrameLimitsTable)
                {
                    double? tension = Value(row, "TensLimit", out var most) ? most : null, compression = Value(row, "CompLimit", out var least) ? least : null;
                    Do($"{label}: tension limit {(tension is { } t ? EdbModel.N(t) : "none")}, compression limit {(compression is { } c ? EdbModel.N(c) : "none")}", e => e.SetFrameLimits(U(), tension, compression));
                }
                else if (table == EdbModel.FrameMaterialTable)
                {
                    var material = row.GetValueOrDefault("Material");
                    if (material is not null && !now.Materials.Any(m => m.Name == material)) { No($"{label}: material overwrite {material} (no such material)"); continue; }
                    Do($"{label}: material overwrite {material ?? "None"}", e => e.SetFrameMaterialOverwrite(U(), material));
                }
                else if (table == EdbModel.FrameCrackingTable)
                {
                    var on = row.ContainsKey("Consider");
                    Do($"{label}: considered for floor cracking {(on ? "Yes" : "No")}", e => e.SetFloorCracking(U(), true, on));
                }
                else if (table == AssignTables.EndOffsets)
                    Do($"{label}: self weight option {AssignTables.SelfWeightOptions[AssignTables.SelfWeightOf(a)]}", e => e.SetSelfWeightOption(U(), AssignTables.SelfWeightOf(a)));
                else if (table == MomentBeam.Table)
                {
                    if (row.Count > 0 && MomentBeam.Of(a) is null) { No($"{label}: moment frame beam connection type {string.Join(" ", row.Values)}, which is none of the program's"); continue; }
                    Do($"{label}: moment frame beam connection type {(row.Count == 0 ? "Standard" : string.Join(" ", row.Values))}", e => e.SetMomentBeam(U(), MomentBeam.Of(a)));
                }
                else if (table == EdbModel.OpenWindTable)
                {
                    var loaded = !row.ContainsKey("IsLoaded");
                    Value(row, "IceThick", out var ice);
                    double? own = Value(row, "UserCoeff", out var c) ? c : null;
                    if (ice < 0 || own is <= 0) { No($"{label}: open structure wind {string.Join(" ", row)}"); continue; }
                    Do($"{label}: open structure wind {(loaded ? "Yes" : "No")}, ice {EdbModel.N(ice)}, coefficient {(own is { } k ? EdbModel.N(k) : "Program Calculated")}", e => e.SetOpenStructureWind(U(), loaded, ice, own));
                }
            }
        }
        var wasAreas = before.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.AreaAssigns)
        {
            var old = wasAreas.GetValueOrDefault((a.Label, a.Story));
            var changed = EdbModel.AreaRecordTables.Where(t => !EdbModel.SameMeaning(M(old, t), M(a, t))).ToList();
            if (changed.Count == 0) continue;
            var label = $"area {a.Label} at {a.Story}";
            string U() => names.Areas.GetValueOrDefault((a.Label, a.Story)) ?? made.Areas.GetValueOrDefault((a.Label, a.Story)) ?? throw new NotSupportedException($"{label}: the area was not made in this save");
            foreach (var table in changed)
            {
                var row = M(a, table);
                if (table == EdbModel.AreaMassTable)
                {
                    if (row.Keys.Any(k => k != "AddedMass")) { No($"{label}: added mass {string.Join(" ", row)}"); continue; }
                    Value(row, "AddedMass", out var mass);
                    Do($"{label}: added mass {EdbModel.N(mass)}", e => e.SetAreaMass(U(), mass));
                }
                else if (table == EdbModel.AreaMaterialTable)
                {
                    var material = row.GetValueOrDefault("Material");
                    if (material is not null && !now.Materials.Any(m => m.Name == material)) { No($"{label}: material overwrite {material} (no such material)"); continue; }
                    Do($"{label}: material overwrite {material ?? "None"}", e => e.SetAreaMaterialOverwrite(U(), material));
                }
                else if (table == EdbModel.AutoEdgeTable)
                {
                    var on = !row.ContainsKey("Constraint");
                    Do($"{label}: auto edge constraint {(on ? "Yes" : "No")}", e => e.SetAreaEdgeConstraint(U(), on));
                }
                else if (table == WallHingeBars.Table)
                {
                    if (now.Areas.Find(x => x.Label == a.Label)?.Kind != AreaKind.Wall) { No($"{label}: wall hinge reinforcement (it is not a wall)"); continue; }
                    if (row.GetValueOrDefault("WallDesignType") == "Spandrel") { No($"{label}: wall hinge reinforcement as a spandrel's layout"); continue; }
                    Do($"{label}: wall hinge reinforcement {row.GetValueOrDefault("ReinfOption") ?? "From Current Design"}", e => e.SetWallHingeBars(U(), row));
                }
                else if (table == EdbModel.AreaRibTable)
                {
                    Value(row, "X", out var x); Value(row, "Y", out var y);
                    Do($"{label}: rib location {EdbModel.N(x)}, {EdbModel.N(y)}", e => e.SetAreaRibLocation(U(), x, y));
                }
                else if (table == EdbModel.FloorMeshTable)
                {
                    if (!row.ContainsKey("MeshOption")) continue; // another option now: its words say it (AreaWordSteps)
                    if (row.Count != 1 || row["MeshOption"] != EdbModel.RigidMesh) { No($"{label}: floor mesh {string.Join(" ", row)}"); continue; }
                    Do($"{label}: floor mesh {EdbModel.RigidMesh}", e => e.SetRigidFloorMesh(U()));
                }
                else if (table == EdbModel.AreaCrackingTable)
                {
                    var on = row.ContainsKey("Consider");
                    Do($"{label}: considered for floor cracking {(on ? "Yes" : "No")}", e => e.SetFloorCracking(U(), false, on));
                }
                else if (table is EdbModel.AreaThicknessTable or EdbModel.AreaInsertionTable)
                {
                    // A number a corner, by its place from 1 (EdbModel.MeaningOf).
                    var corners = row.Where(kv => kv.Key != "CoordSys").Select(kv => (At: kv.Key.Split('.')[0], Item: kv.Key.Split('.')[^1], Value: kv.Value)).ToList();
                    if (corners.FirstOrDefault(c => !int.TryParse(c.At, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _)) is { At: not null } odd) { No($"{label}: {table} at corner {odd.At} (its row names no corner)"); continue; }
                    double At(int corner, string item) => corners.Find(c => int.Parse(c.At, System.Globalization.CultureInfo.InvariantCulture) == corner && c.Item == item) is { Value: { } text } && E2kText.TryNumber(text, out var d) ? d : 0;
                    var places = corners.Select(c => int.Parse(c.At, System.Globalization.CultureInfo.InvariantCulture)).Distinct().Order().ToList();
                    var said = places.Count == 0 ? "none" : string.Join(" ", row.Select(kv => kv.Key + " " + kv.Value));
                    if (table == EdbModel.AreaThicknessTable) Do($"{label}: thickness overwrites {said}", e => e.SetAreaThicknesses(U(), places.ToDictionary(k => k, k => At(k, "Thickness"))));
                    else Do($"{label}: joint offsets {said}", e => e.SetAreaOffsets(U(), places.ToDictionary(k => k, k => EdbModel.OffsetKeys.Select(o => At(k, o)).ToArray()), row.GetValueOrDefault("CoordSys") == "Local"));
                }
            }
        }
        var wasJoints = before.PointAssigns.GroupBy(a => (a.Point, a.Story)).ToDictionary(g => g.Key, g => g.First());
        var goneJoints = JointsThatGo(before, now);
        // Joint Assignments - Floor Meshing Option (INCLUDEINANALYSISMESH, joint field 48 as ETABS saved joint 31 in 141 of
        // series 3): every-command test 2026-12-06, define_table_rows set it on LVL 02-TOC joints and nothing wrote it.
        foreach (var key in now.PointAssigns.Select(a => (a.Point, a.Story)).Union(wasJoints.Keys).Distinct().ToList())
        {
            var (inWas, inNow) = (InMesh(wasJoints.GetValueOrDefault(key)), InMesh(now.PointOn(key.Point, key.Story)));
            if (inWas == inNow) continue;
            // A joint of a story that is deleted goes with it (S04, S05): asked of it as a step, the joint was gone and the whole save
            // was refused (fault hunt of 2026-12-23, the run copy's own ROOF-TOC and LVL 02-TOC).
            if (!inNow && now.Stories.All(s => s.Name != key.Story) || goneJoints.Contains(key)) continue;
            var label = $"joint {key.Point} at {key.Story}";
            if (!names.Joints.TryGetValue(key, out var unique))
            {
                // A joint the plan draws (a floor put back with its corners, every-command rerun on the run copy 2026-12-15:
                // joints 723-726 at LVL 02-TOC): set once it is there, as on a joint the file has.
                if (inNow && NewJointInMesh(now, key.Point, key.Story) is { } step) { Do($"{label}: include in analysis mesh Yes", step); continue; }
                No($"{label}: floor meshing option (a joint the file has not got yet)"); continue;
            }
            Do($"{label}: include in analysis mesh {(inNow ? "Yes" : "No")}", e => e.SetJointInFloorMesh(unique, inNow));
        }
        // The size of a joint's force for punching shear, one per load pattern; again where the save writes the force anew.
        var (forcesWas, forcesNow) = (EdbModel.ForcePatterns(before), EdbModel.ForcePatterns(now));
        foreach (var a in now.PointAssigns)
        {
            var (sizesWas, sizesNow) = (EdbModel.ForceSizes(wasJoints.GetValueOrDefault((a.Point, a.Story)), forcesWas), EdbModel.ForceSizes(a, forcesNow));
            foreach (var pattern in sizesWas.Keys.Union(sizesNow.Keys).Where(forcesNow[(a.Point, a.Story)].Contains))
            {
                var (x, y) = sizesNow.GetValueOrDefault(pattern);
                var label = $"joint {a.Point} at {a.Story}";
                if (sizesWas.GetValueOrDefault(pattern) == (x, y) && !edits.Contains($"{label}: force in {pattern}")) continue;
                var (key, known) = ((a.Point, a.Story), names.Joints.GetValueOrDefault((a.Point, a.Story)));
                Do($"{label}: load size {EdbModel.N(x)} by {EdbModel.N(y)} in {pattern}", e => e.SetJointForceSize(known ?? DrawnJoint(e, now, key.Point, key.Story), pattern, x, y));
            }
        }
        // A joint whose only assignment was its mass has none left once the mass is taken off.
        var massGone = wasJoints.Where(kv => M(kv.Value, EdbModel.JointMassTable).Count > 0 && !goneJoints.Contains(kv.Key) && now.Stories.Any(s => s.Name == kv.Key.Story) && now.PointOn(kv.Key.Point, kv.Key.Story) is null)
            .Select(kv => new PointAssign { Point = kv.Key.Point, Story = kv.Key.Story }).ToList();
        foreach (var a in now.PointAssigns.Concat(massGone))
        {
            var (was, row) = (M(wasJoints.GetValueOrDefault((a.Point, a.Story)), EdbModel.JointMassTable), M(a, EdbModel.JointMassTable));
            if (EdbModel.SameMeaning(was, row)) continue;
            var label = $"joint {a.Point} at {a.Story}";
            var known = names.Joints.GetValueOrDefault((a.Point, a.Story));
            var masses = new double[6];
            var keys = new[] { "MassXY", "MassXY", "MassZ", "MMIX", "MMIY", "MMIZ" };
            if (row.Keys.Except(keys).Any()) { No($"{label}: added mass {string.Join(" ", row)}"); continue; }
            for (var k = 0; k < 6; k++) Value(row, keys[k], out masses[k]);
            Do($"{label}: added mass {string.Join(" ", masses.Select(EdbModel.N))}", e => e.SetJointMass(known ?? DrawnJoint(e, now, a.Point, a.Story, "added mass"), masses));
        }
    }

    /// <summary>The frames and areas this save draws, by label and story: each has the name the writer gave it once its step has run.</summary>
    sealed class MadeInSave
    {
        public readonly Dictionary<(string, string), string> Frames = [], Areas = [];
    }

    /// <summary>The joint this save has drawn at a point and story, by where it is.</summary>
    static string DrawnJoint(EdbEdits e, StructuralModel now, string point, string story, string what = "load size") =>
        now.Point(point) is { } at && now.StoryIndex(story) is >= 0 and var index && e.JointAt(at.X, at.Y, now.Elevation(index), at.Below) is { } joint ? joint
            : throw new InvalidDataException($"Not changed without the program: the {what} of joint {point} at {story}, a joint the save did not draw");

    static bool Value(Dictionary<string, string> row, string key, out double value)
    {
        value = 0;
        return row.TryGetValue(key, out var text) && E2kText.TryNumber(text, out value);
    }

    /// <summary>The written file read back holds each object's rows of the record tables as the Engine has them.</summary>
    static IEnumerable<string> AssignRowsReadBack(StructuralModel back, StructuralModel target)
    {
        var said = new List<string>();
        void Check(IEnumerable<Assign> mine, Dictionary<(string, string), Assign> theirs, Func<Assign, (string, string)> key, string kind, string[] tables)
        {
            foreach (var a in mine)
                foreach (var t in tables)
                {
                    var (ours, file) = (EdbModel.MeaningOf(a, t), theirs.TryGetValue(key(a), out var b) ? EdbModel.MeaningOf(b, t) : []);
                    if (!EdbModel.SameMeaning(ours, file))
                        said.Add($"read back: {kind} {key(a).Item1} at {key(a).Item2} {t} is {string.Join(" ", file)}, the Engine's {string.Join(" ", ours)}");
                }
        }
        Check(target.LineAssigns, back.LineAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => (Assign)g.First()), a => (((LineAssign)a).Label, a.Story), "frame",
            [EdbModel.FrameMassTable, AssignTables.PartialFixity, AssignTables.Insertion, EdbModel.FrameMeshTable, EdbModel.FrameLimitsTable, EdbModel.FrameMaterialTable, EdbModel.FrameCrackingTable, EdbModel.OpenWindTable, AssignTables.EndOffsets, MomentBeam.Table]);
        Check(target.AreaAssigns, back.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => (Assign)g.First()), a => (((AreaAssign)a).Label, a.Story), "area", EdbModel.AreaRecordTables);
        Check(target.PointAssigns, back.PointAssigns.GroupBy(a => (a.Point, a.Story)).ToDictionary(g => g.Key, g => (Assign)g.First()), a => (((PointAssign)a).Point, a.Story), "joint", [EdbModel.JointMassTable]);
        var theirSizes = back.PointAssigns.GroupBy(a => (a.Point, a.Story)).ToDictionary(g => g.Key, g => g.First());
        var (forcesBack, forcesOurs) = (EdbModel.ForcePatterns(back), EdbModel.ForcePatterns(target));
        foreach (var a in target.PointAssigns)
        {
            var (ours, file) = (EdbModel.ForceSizes(a, forcesOurs), EdbModel.ForceSizes(theirSizes.GetValueOrDefault((a.Point, a.Story)), forcesBack));
            if (ours.Count != file.Count || ours.Any(o => !file.TryGetValue(o.Key, out var f) || !Near(f.X, o.Value.X) || !Near(f.Y, o.Value.Y)))
                said.Add($"read back: joint {a.Point} at {a.Story} load sizes are {string.Join(" ", file)}, the Engine's {string.Join(" ", ours)}");
        }
        static bool Near(double x, double y) => Math.Abs(x - y) <= 1e-9 * Math.Max(Math.Abs(x), Math.Abs(y));
        return said.Take(10);
    }
}
