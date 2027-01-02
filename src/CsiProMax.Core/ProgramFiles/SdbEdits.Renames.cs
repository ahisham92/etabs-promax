using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Renames and deletes as SAP2000 26.3 saved them in P16b from P16a (pc-captures/sap-forms/P16, 2026-12-16):
/// Func.ChangeName CPM-RSW1 to CPM-RSW2, LoadCases.ChangeName CPM-RSY to CPM-RSZ, FrameObj.DeleteLoadTemperature on
/// frame 213 in DEAD, and lane CPM-LANE taken out of the Lane Definition Data table.</summary>
public sealed partial class SdbEdits
{
    /// <summary>Renames a function, as Func.ChangeName does (P16b: CPM-RSW1, used by the RS cases CPM-RSX and CPM-RSY):
    /// only the function's own name changes, since load cases name functions by place.</summary>
    public void RenameFunction(string name, string newName)
    {
        Unlocked();
        var functions = List("Functions");
        var f = functions.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no function {name}.");
        if (functions.Any(x => x.Field("Name")?.Text == newName)) throw new InvalidDataException($"The model already has a function {newName}.");
        SetText(f.Field("Name")!, newName);
    }

    /// <summary>Renames a load case, as LoadCases.ChangeName does (P16b: the RS case CPM-RSY): only the case's own name
    /// changes, since combinations and other cases name cases by place.</summary>
    public void RenameLoadCase(string name, string newName)
    {
        Unlocked();
        var cases = List("LoadCases");
        var c = cases.FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        if (!Is(c, "ANALYSISCASEARRAY", 9)) throw Refused($"renaming case {name}, a {c.Class} of format {c.Format}");
        if (cases.Any(v => v.Field("Name")?.Text == newName)) throw new InvalidDataException($"The model already has a load case {newName}.");
        SetText(c.Field("Name")!, newName);
    }

    /// <summary>A joint, frame, area or section renamed in its place: everything else names it by place, as SAP2000
    /// kept every one it opened and saved (NP5, 2026-12-24); a solid is not in that proof.</summary>
    public void RenameInPlace(string kind, string list, string name, string newName)
    {
        Unlocked();
        static Value? NameOf(Value v) => v.Field("Name") ?? v.Items?[0];
        // Tendon and cable sections are kept a level down, as in SetNotes.
        var all = list is "TendonSections" or "CableSections" ? Nested(root, list)?.Items ?? [] : List(list);
        var one = all.Find(v => NameOf(v)?.Text == name) ?? throw new InvalidDataException($"The model has no {kind} {name}.");
        if (all.Exists(v => NameOf(v)?.Text == newName)) throw new InvalidDataException($"The model already has a {kind} {newName}.");
        SetText(NameOf(one)!, newName);
    }

    /// <summary>Several of one kind given new names at once, as Auto Relabel does: two may swap names.</summary>
    public void RenameAllInPlace(string kind, string list, IReadOnlyDictionary<string, string> names)
    {
        Unlocked();
        static Value? NameOf(Value v) => v.Field("Name") ?? v.Items?[0];
        var all = (list is "TendonSections" or "CableSections" ? Nested(root, list)?.Items ?? [] : List(list)).Select(NameOf).OfType<Value>().ToList();
        var here = all.Where(v => names.ContainsKey(v.Text)).ToList();
        if (here.Count != names.Count) throw new InvalidDataException($"The model does not have every {kind} to rename.");
        if (all.Select(v => names.GetValueOrDefault(v.Text) ?? v.Text).GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new InvalidDataException($"The model would have two {kind}s named {twice.Key}.");
        foreach (var (v, name) in here.Select(v => (v, names[v.Text])).ToList()) SetText(v, name);
    }

    /// <summary>The notes of a material, section, link property, load pattern or load case: a text of its own in the record, as
    /// SAP2000 kept all 80 it opened and saved (NP5, 2026-12-24).</summary>
    public void SetNotes(string list, string what, string name, string note)
    {
        Unlocked();
        // Tendon and cable sections are kept a level down (Model-B's 6T22(BEAM), 2026-12-23).
        var all = list is "TendonSections" or "CableSections" ? Nested(root, list)?.Items ?? [] : List(list);
        var one = all.Find(v => (v.Field("Name") ?? v.Items?[0])?.Text == name) ?? throw new InvalidDataException($"The model has no {what} {name}.");
        var at = one.Field("Notes") ?? throw Refused($"{what} {name}'s notes: their place in the file is not known");
        if (at.Text == note) return;
        SetText(at, note);
    }

    /// <summary>A material renamed in its place: sections, objects and tendons name it by place, as SAP2000 renamed
    /// one a section uses (SC1i, 2026-12-23).</summary>
    public void RenameMaterial(string name, string newName)
    {
        Unlocked();
        var m = MaterialNamed(name);
        if (List("Materials").Any(v => v.Field("Name")?.Text == newName)) throw new InvalidDataException($"The model already has a material {newName}.");
        SetText(m.Field("Name")!, newName);
    }

    /// <summary>Renames a load pattern: its own name only, since loads, cases and mass sources name patterns by place and its load case keeps
    /// its own name, as SAP2000 renamed one (SC1i, 2026-12-23).</summary>
    public void RenameLoadPattern(string name, string newName)
    {
        Unlocked();
        var patterns = List("LoadPatterns");
        var p = patterns.FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load pattern {name}.");
        if (patterns.Any(v => v.Field("Name")?.Text == newName)) throw new InvalidDataException($"The model already has a load pattern {newName}.");
        SetText(p.Field("Name")!, newName);
    }

    /// <summary>Takes a frame's temperature load out, as FrameObj.DeleteLoadTemperature does (P16b: frame 213 in DEAD, the
    /// only one): the record goes, and the list with it when it was the last.</summary>
    public void DeleteFrameTemperature(string frame, string pattern) => DeleteFrameTemperature(frame, pattern, null, null);

    /// <summary>The same for one of several on a frame in one pattern, by its type and value; which record goes first when two are the same does not matter.</summary>
    public void DeleteFrameTemperature(string frame, string pattern, string? type, double? value)
    {
        Unlocked();
        var place = FramePlace(frame);
        var pat = PatternPlace1(pattern);
        var holder = root.Field("FrameTemperatureLoads") ?? throw NoTemplate("the frame temperature loads' place");
        var loads = holder.Items ?? [];
        var mine = loads.Where(r => Is(r, "TYTLoad", 1) && r.Field("Frame")?.Number == place && r.Items![2].Number == pat
            && (type is null || TemperatureTypes.ElementAtOrDefault((int)r.Items[4].Number - 1) is { } t && t.Equals(type, StringComparison.OrdinalIgnoreCase))
            && (value is not { } v || Math.Abs(r.Items[5].Double - v) <= 1e-9 * Math.Max(1, Math.Abs(v)))).ToList();
        if (mine.Count == 0) throw new InvalidDataException($"Frame {frame} has no temperature load in {pattern}.");
        // No save took one of several out; the record is its own, so it goes as the only one did.
        if (mine.Count > 1 && value is null) throw Refused($"frame {frame}'s {mine.Count} temperature loads in {pattern}");
        loads.Remove(mine[0]);
        if (loads.Count == 0) { holder.Items = null; holder.Rows = holder.Columns = 0; } else Count(holder);
    }

    /// <summary>Takes one load off a frame, area or joint as a temperature load goes (P16b): its record out of its list, which nothing else
    /// refers to. No save has shown the other kinds but a frame strain (Q4e), so each is not proven. The record is found by its object, pattern, direction and values.</summary>
    public void DeleteLoad(string kind, string obj, string pattern, long? direction, IReadOnlyList<double> values)
    {
        Unlocked();
        var (list, field, place) = kind switch
        {
            "FRAME LOADS - DISTRIBUTED" => ("FrameDistributedLoads", "Frame", FramePlace(obj)),
            "FRAME LOADS - POINT" => ("FramePointLoads", "Frame", FramePlace(obj)),
            "FRAME LOADS - GRAVITY" => ("FrameGravityLoads", "Frame", FramePlace(obj)),
            "FRAME LOADS - TEMPERATURE" => ("FrameTemperatureLoads", "Frame", FramePlace(obj)),
            "FRAME LOADS - STRAIN" => ("FrameStrainLoads", "Frame", FramePlace(obj)),
            "FRAME LOADS - DEFORMATION" => ("FrameDeformationLoads", "Link", FramePlace(obj)),
            "FRAME LOADS - TARGET FORCE" => ("FrameTargetForceLoads", "Link", FramePlace(obj)),
            "JOINT LOADS - FORCE" => ("JointForceLoads", "Point", PointPlace(obj)),
            "JOINT LOADS - GROUND DISPLACEMENT" => ("JointGroundDisplacements", "Point", PointPlace(obj)),
            "AREA LOADS - UNIFORM" => ("AreaUniformLoads", "Area", (long)(List("Areas").FindIndex(a => a.Items![AName].Text == obj) + 1)),
            _ => throw Refused($"deleting a load of {kind}"),
        };
        var pat = PatternPlace1(pattern);
        var holder = root.Field(list) ?? throw NoTemplate($"the place of {kind}");
        long Pattern(Value l) => (l.Field("LoadPattern") ?? l.Field("Pattern") ?? l.Items![2]).Number;
        long? Way(Value l) => (l.Field("Direction") ?? l.Field("Component"))?.Number;
        static IEnumerable<double> Doubles(Value v) => v.Kind == Kind.Double ? [v.Double] : v.Items is null ? [] : v.Items.SelectMany(Doubles);
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1e-9, Math.Max(Math.Abs(a), Math.Abs(b)));
        var mine = (holder.Items ?? []).FirstOrDefault(l => l.Field(field)?.Number == place && Pattern(l) == pat && (direction is null || Way(l) is not { } w || w == direction)
                && Doubles(l).ToList() is var d && values.All(v => d.Any(x => Near(x, v))))
            ?? throw new InvalidDataException($"{obj} has no such load in {pattern} ({kind}).");
        holder.Items!.Remove(mine);
        if (holder.Items.Count == 0) { holder.Items = null; holder.Rows = holder.Columns = 0; } else Count(holder);
        // A distributed load taken off a frame: SAP2000 opened the file and saved the same records (NP4 M01, 2026-12-23).
        // A strain load taken off is as SAP2000 saved it (Q4e, 2026-12-23).
        // Frame and tendon loads of other kinds came back from SAP2000 without the one taken off too (2026-12-31).
        if (!kind.StartsWith("FRAME", StringComparison.Ordinal) && !kind.StartsWith("TENDON", StringComparison.Ordinal)) NotProven($"a load taken off {field.Replace("Point", "joint").ToLowerInvariant()} {obj} in {pattern}");
    }

    /// <summary>Deletes a lane, as the Lane Definition Data import does when the lane's rows go. P16b: CPM-LANE, the model's
    /// only lane: the lane goes, and every load case loses the lane factor record AddLane gave it. P17b (2026-12-16):
    /// CPM-LANE1 of two, CPM-LANE2 staying with its colour: every load case lost its last lane factor record (0, 2, 1.0),
    /// the multi-lane factor for two lanes loaded. X8f (2026-12-22) did the same with
    /// the second of three. Load cases whose lane factors are not those defaults were not in the saves and are refused.</summary>
    public void DeleteLane(string name)
    {
        Unlocked();
        var lanes = root.Field("BridgeMisc")?.Field("Lanes") ?? throw NoTemplate("the lanes' place");
        var lane = lanes.Items?.FirstOrDefault(l => l.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no lane {name}.");
        var n = lanes.Items!.Count;
        if (!LaneFactorsAsSaved(n)) throw Refused($"deleting lane {name}: a load case's lane factors are not the defaults the saves show");
        // A moving load case names its lanes by place (S_AD): this one goes out of it, and the later places move down one. A case left with no lane loads one at
        // most, as SAP2000's own new model from a file has it (13-new, 2026-12-31; a lane that went with its frame, full test of 0.5.3, 2027-01-02).
        var place = lanes.Items!.IndexOf(lane) + 1;
        foreach (var c in List("LoadCases").Where(IsMovingCase))
            foreach (var a in c.Field("MovingAssignments")?.Items ?? [])
            {
                if (a.Field("Lanes") is not { Items: { } its } used || its.RemoveAll(l => l.Number == place) == 0) continue;
                a.Field("NumLanes")!.Number = its.Count;
                a.Field("MinLoaded")!.Number = Math.Min(a.Field("MinLoaded")!.Number, its.Count);
                a.Field("MaxLoaded")!.Number = Math.Max(1, Math.Min(a.Field("MaxLoaded")!.Number, its.Count));
                if (its.Count == 0) { used.Items = null; used.Rows = used.Columns = 0; } else Count(used);
            }
        foreach (var l in List("LoadCases").Where(IsMovingCase).SelectMany(c => c.Field("MovingAssignments")?.Items ?? []).SelectMany(a => a.Field("Lanes")?.Items ?? [])) if (l.Number > place) l.Number--;
        foreach (var c in List("LoadCases"))
        {
            var factors = c.Field("LaneFactors");
            if (factors?.Items is null) continue;
            if (n == 1) { factors.Items = null; factors.Rows = factors.Columns = 0; c.Field("NumLaneFactors")!.Number = 0; continue; }
            factors.Items.RemoveAt(factors.Items.Count - 1);
            Count(factors);
            c.Field("NumLaneFactors")!.Number = n - 1;
        }
        lanes.Items.Remove(lane);
        // The lanes after it are numbered again (P17b: CPM-LANE2's own number, two fields from its end, went from 2 to 1).
        for (var k = 0; k < lanes.Items.Count; k++) lanes.Items[k].Items![^2].Number = k + 1;
        if (lanes.Items.Count == 0) { lanes.Items = null; lanes.Rows = lanes.Columns = 0; } else Count(lanes);
    }

    /// <summary>A moving load case: case type 9 (LinMoving), its lane assignments before its lane factors (P17c, P17e, P17f,
    /// 2026-12-16: LoadCases.Moving.SetCase CPM-MOVE, CPM-MV3, CPM-MV1; layouts-sap2000.txt S_AD); every other case has
    /// none there.</summary>
    internal static bool IsMovingCase(Value c) => c.Field("Type")?.Number == 9 || c.Field("NumMovingAssignments")?.Number > 0 || c.Field("MovingAssignments")?.Items is { Count: > 0 };
}
