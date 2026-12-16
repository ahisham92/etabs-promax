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

    /// <summary>Takes a frame's temperature load out, as FrameObj.DeleteLoadTemperature does (P16b: frame 213 in DEAD, the
    /// only one): the record goes, and the list with it when it was the last.</summary>
    public void DeleteFrameTemperature(string frame, string pattern)
    {
        Unlocked();
        var place = FramePlace(frame);
        var pat = PatternPlace1(pattern);
        var holder = root.Field("FrameTemperatureLoads") ?? throw NoTemplate("the frame temperature loads' place");
        var loads = holder.Items ?? [];
        var mine = loads.Where(r => Is(r, "TYTLoad", 1) && r.Field("Frame")?.Number == place && r.Items![2].Number == pat).ToList();
        if (mine.Count == 0) throw new InvalidDataException($"Frame {frame} has no temperature load in {pattern}.");
        if (mine.Count > 1) throw Refused($"frame {frame}'s {mine.Count} temperature loads in {pattern}");
        loads.Remove(mine[0]);
        if (loads.Count == 0) { holder.Items = null; holder.Rows = holder.Columns = 0; } else Count(holder);
    }

    /// <summary>Deletes a lane, as the Lane Definition Data import does when the lane's rows go. P16b: CPM-LANE, the model's
    /// only lane: the lane goes, and every load case loses the lane factor record AddLane gave it. P17b (2026-12-16):
    /// CPM-LANE1 of two, CPM-LANE2 staying with its colour: every load case lost its last lane factor record (0, 2, 1.0),
    /// the multi-lane factor for two lanes loaded. Load cases whose lane factors are not those defaults, or a moving load
    /// case (which names lanes by place), were not in the saves and are refused.</summary>
    public void DeleteLane(string name)
    {
        Unlocked();
        var lanes = root.Field("BridgeMisc")?.Field("Lanes") ?? throw NoTemplate("the lanes' place");
        var lane = lanes.Items?.FirstOrDefault(l => l.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no lane {name}.");
        var n = lanes.Items!.Count;
        if (n > 2) throw Refused($"deleting lane {name} while the model keeps {n - 1} other lanes (the saves show one or two lanes, P16b and P17b)");
        if (!LaneFactorsAreDefault(n)) throw Refused($"deleting lane {name}: a load case's lane factors are not the defaults the saves show");
        if (List("LoadCases").FirstOrDefault(IsMovingCase) is { } moving) throw Refused($"deleting lane {name} while moving load case {moving.Field("Name")?.Text} may name lanes by place");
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

    /// <summary>Whether every load case that keeps lane factors has SAP2000's defaults for a model of n lanes: (0, k, 1.0)
    /// for k from 1 to n (L01, P16a, P17a).</summary>
    bool LaneFactorsAreDefault(int n) => List("LoadCases").All(c => c.Field("LaneFactors") is not { } f || f.Items is null
        || f.Items is { } items && items.Count == n && c.Field("NumLaneFactors")?.Number == n
            && items.Select((r, k) => r.Items![0].Number == 0 && r.Items[1].Number == k + 1 && r.Items[2].Double == 1).All(x => x));

    /// <summary>A moving load case: case type 9 (LinMoving), its lane assignments before its lane factors (P17c, P17e, P17f,
    /// 2026-12-16: LoadCases.Moving.SetCase CPM-MOVE, CPM-MV3, CPM-MV1; layouts-sap2000.txt S_AD); every other case has
    /// none there.</summary>
    internal static bool IsMovingCase(Value c) => c.Field("Type")?.Number == 9 || c.Field("NumMovingAssignments")?.Number > 0 || c.Field("MovingAssignments")?.Items is { Count: > 0 };
}
