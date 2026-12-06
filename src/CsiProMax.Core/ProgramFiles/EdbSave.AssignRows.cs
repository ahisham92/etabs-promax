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
/// - a beam overwrite's LLRF is written into the frame's design record (FrameRowPlan) and compared there;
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
    /// ETABS's default auto edge constraint, other programs' tables and the LLRF rows FrameRowPlan writes.</summary>
    static Dictionary<string, List<Dictionary<string, string>>>? AssignRowsView(Dictionary<string, List<Dictionary<string, string>>>? tables)
    {
        if (tables is null) return null;
        var view = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (table, rows) in tables)
        {
            if (!IsEtabsAssignTable(table) || EdbModel.RecordTables.Contains(table, StringComparer.OrdinalIgnoreCase) || table.Equals(EdbModel.OutputStationsTable, StringComparison.OrdinalIgnoreCase)) continue;
            if (table.Equals(EdbModel.AutoEdgeTable, StringComparison.OrdinalIgnoreCase) && rows.All(r => (r.GetValueOrDefault("Constraint") ?? "Yes").Equals("Yes", StringComparison.OrdinalIgnoreCase))) continue;
            if (LlrfRows(table, rows)) continue;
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

    /// <summary>An area's Local Axes row becomes its .e2k word ANG (the angle the text model says and the shell record
    /// holds, written by SetFloorAngle as ETABS 23.2 saved A10 of request 19), in place of the old; 0 takes the word off.</summary>
    static void AreaAxesToText(StructuralModel m)
    {
        foreach (var a in m.AreaAssigns)
        {
            if (a.Tables?.FirstOrDefault(t => t.Key.Equals(EdbModel.AreaAxesTable, StringComparison.OrdinalIgnoreCase)) is not { Key: { } key, Value: [var row] }) continue;
            if (row.Keys.Any(k => !k.Equals("Angle", StringComparison.OrdinalIgnoreCase) && !k.Equals("UniqueName", StringComparison.OrdinalIgnoreCase))
                || !E2kText.TryNumber(row.FirstOrDefault(kv => kv.Key.Equals("Angle", StringComparison.OrdinalIgnoreCase)).Value ?? "", out var angle)) continue;
            var placed = false;
            foreach (var line in a.Extra)
                for (var i = 0; i + 1 < line.Count; i++)
                    if (line[i] == "ANG")
                    {
                        if (!placed && angle != 0) { line[i + 1] = E2kText.Number(angle); placed = true; }
                        else { line.RemoveRange(i, 2); i--; }
                    }
            a.Extra.RemoveAll(l => l.Count == 0);
            if (!placed && angle != 0) a.Extra.Add(["ANG", E2kText.Number(angle)]);
            a.Tables!.Remove(key);
            if (a.Tables.Count == 0) a.Tables = null;
        }
    }

    /// <summary>The writer's steps for the rows the records hold, where the Engine's differ from the file's by meaning.</summary>
    static void AssignRowSteps(StructuralModel before, StructuralModel now, EdbModel.ObjectNames names, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits, List<string> refused)
    {
        void Do(string what, Action<EdbEdits> step) { plan.Add((what, step)); edits.Add(what); }
        void No(string what) => refused.Add(what + " is not written into the .EDB by the Engine yet");
        Dictionary<string, string> M(Assign? a, string table) => a is null ? [] : EdbModel.MeaningOf(a, table);
        var wasLines = before.LineAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.LineAssigns)
        {
            var old = wasLines.GetValueOrDefault((a.Label, a.Story));
            var label = $"frame {a.Label} at {a.Story}";
            var changed = EdbModel.RecordTables.Where(t => t != EdbModel.AreaMassTable && t != EdbModel.JointMassTable && t != EdbModel.AreaMaterialTable && !EdbModel.SameMeaning(M(old, t), M(a, t))).ToList();
            if (changed.Count == 0) continue;
            if (!names.Frames.TryGetValue((a.Label, a.Story), out var unique)) { No($"{label}: {string.Join(", ", changed)} (a frame the file has not got yet)"); continue; }
            foreach (var table in changed)
            {
                var row = M(a, table);
                if (table == EdbModel.FrameMassTable)
                {
                    if (row.Keys.Any(k => k != "AddedMass") || !Value(row, "AddedMass", out var mass)) { No($"{label}: added mass {string.Join(" ", row)}"); continue; }
                    Do($"{label}: added mass {EdbModel.N(mass)}", e => e.SetFrameMass(unique, mass));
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
                    Do($"{label}: partial fixity {string.Join(" ", row.Select(kv => kv.Key + " " + kv.Value))}", e => e.SetFramePartialFixity(unique, springs));
                }
                else if (table == AssignTables.Insertion)
                {
                    var other = row.Keys.Except(["Mirror2", "OffsetCSys", "ZI", "ZJ"]).ToList();
                    if (other.Count > 0 || row.TryGetValue("OffsetCSys", out var sys) && !sys.Equals("Global", StringComparison.OrdinalIgnoreCase))
                    { No($"{label}: insertion point {string.Join(" ", row)} (ETABS's save A02 showed mirror about 2 and Global Z offsets)"); continue; }
                    var mirror = row.ContainsKey("Mirror2");
                    Value(row, "ZI", out var zi); Value(row, "ZJ", out var zj);
                    Do($"{label}: insertion point{(mirror ? " mirror 2" : "")} Z offsets {EdbModel.N(zi)} {EdbModel.N(zj)}", e => e.SetFrameInsertion(unique, mirror, zi, zj));
                }
            }
        }
        var wasAreas = before.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.AreaAssigns)
        {
            var label = $"area {a.Label} at {a.Story}";
            // A material overwrite (A09 of request 19): one put on an area that had none.
            var (matWas, matNow) = (M(wasAreas.GetValueOrDefault((a.Label, a.Story)), EdbModel.AreaMaterialTable), M(a, EdbModel.AreaMaterialTable));
            if (!EdbModel.SameMeaning(matWas, matNow))
            {
                if (!names.Areas.TryGetValue((a.Label, a.Story), out var area)) No($"{label}: material overwrite (an area the file has not got yet)");
                else if (matWas.Count > 0 || matNow.Keys.Any(k => k != "Material") || !matNow.TryGetValue("Material", out var material))
                    No($"{label}: material overwrite {string.Join(" ", matNow)} (was {string.Join(" ", matWas)}); ETABS's save A09 showed one put on an area that had none");
                else Do($"{label}: material overwrite {material}", e => e.SetAreaMaterialOverwrite(area, material));
            }
            var (was, row) = (M(wasAreas.GetValueOrDefault((a.Label, a.Story)), EdbModel.AreaMassTable), M(a, EdbModel.AreaMassTable));
            if (EdbModel.SameMeaning(was, row)) continue;
            if (!names.Areas.TryGetValue((a.Label, a.Story), out var unique)) { No($"{label}: added mass (an area the file has not got yet)"); continue; }
            if (row.Keys.Any(k => k != "AddedMass")) { No($"{label}: added mass {string.Join(" ", row)}"); continue; }
            Value(row, "AddedMass", out var mass);
            Do($"{label}: added mass {EdbModel.N(mass)}", e => e.SetAreaMass(unique, mass));
        }
        var wasJoints = before.PointAssigns.GroupBy(a => (a.Point, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.PointAssigns)
        {
            var (was, row) = (M(wasJoints.GetValueOrDefault((a.Point, a.Story)), EdbModel.JointMassTable), M(a, EdbModel.JointMassTable));
            if (EdbModel.SameMeaning(was, row)) continue;
            var label = $"joint {a.Point} at {a.Story}";
            if (!names.Joints.TryGetValue((a.Point, a.Story), out var unique)) { No($"{label}: added mass (a joint the file has not got yet)"); continue; }
            var masses = new double[6];
            var keys = new[] { "MassXY", "MassXY", "MassZ", "MMIX", "MMIY", "MMIZ" };
            if (row.Keys.Except(keys).Any()) { No($"{label}: added mass {string.Join(" ", row)}"); continue; }
            for (var k = 0; k < 6; k++) Value(row, keys[k], out masses[k]);
            Do($"{label}: added mass {string.Join(" ", masses.Select(EdbModel.N))}", e => e.SetJointMass(unique, masses));
        }
    }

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
            [EdbModel.FrameMassTable, AssignTables.PartialFixity, AssignTables.Insertion]);
        Check(target.AreaAssigns, back.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => (Assign)g.First()), a => (((AreaAssign)a).Label, a.Story), "area", [EdbModel.AreaMassTable]);
        Check(target.PointAssigns, back.PointAssigns.GroupBy(a => (a.Point, a.Story)).ToDictionary(g => g.Key, g => (Assign)g.First()), a => (((PointAssign)a).Point, a.Story), "joint", [EdbModel.JointMassTable]);
        return said.Take(10);
    }
}
