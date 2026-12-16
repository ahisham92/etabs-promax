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

    /// <summary>Deletes a lane, as the Lane Definition Data import does when the lane's rows go (P16b: CPM-LANE, the model's
    /// only lane): the lane goes, and with the last lane every load case loses the lane factor record AddLane gave it. A
    /// lane deleted while others stay, or one a moving load case may name, was not in the saves and is refused.</summary>
    public void DeleteLane(string name)
    {
        Unlocked();
        var lanes = root.Field("BridgeMisc")?.Field("Lanes") ?? throw NoTemplate("the lanes' place");
        var lane = lanes.Items?.FirstOrDefault(l => l.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no lane {name}.");
        if (lanes.Items!.Count != 1) throw Refused($"deleting lane {name} while the model keeps other lanes (only the last lane's delete is in the saves, P16b)");
        var cases = List("LoadCases");
        foreach (var c in cases)
        {
            var factors = c.Field("LaneFactors");
            if (factors is null) continue;
            if (factors.Items is { Count: > 1 })
                throw Refused($"deleting lane {name}: load case {c.Field("Name")?.Text} has {factors.Items.Count} lane factors");
        }
        foreach (var c in cases)
        {
            var factors = c.Field("LaneFactors");
            if (factors is null || factors.Items is null) continue;
            factors.Items = null; factors.Rows = factors.Columns = 0;
            c.Field("NumLaneFactors")!.Number = 0;
        }
        lanes.Items = null; lanes.Rows = lanes.Columns = 0;
    }
}
