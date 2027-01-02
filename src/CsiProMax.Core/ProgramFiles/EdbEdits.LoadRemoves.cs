namespace CsiProMax.ProgramFiles;

/// <summary>
/// An object load taken off or changed (Assign > ... Loads with Delete Existing Loads or Replace Existing Loads; Edit >
/// Paste of loads onto an object that had some). Each object keeps its loads as a list of records of their own, one a
/// load, each with its pattern's place, values and its own Guid and nothing else pointing to it: Ahmed's run copy holds
/// joints with up to nine JointForceLoad records (joint 29: patterns 111 to 151, in that order) and frames with two
/// FrameDistributedLoad records, and an object with none keeps no list at all (4144 of its joints, 1155 of its frames).
/// So a load taken off is its record taken out of the list, and the last one taken out leaves no list, as the program's
/// own objects with no load have (0.4.115 every-command test 2026-12-13: paste_object_loads onto a loaded joint,
/// assign_object_loads how=delete and assign_sap_loads on a loaded joint were refused).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Takes a joint's force in a pattern off (the six values the reader gives for it).</summary>
    public void RemoveJointForce(string joint, string pattern, double[] values)
    {
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        var p = PatternIndex(pattern);
        RemoveLoad(record.Items![JForces], $"joint {joint}'s force in {pattern}",
            l => l.Class == "JointForceLoad" && l.Items![2].Number == p && l.Items[4].Items is { } v && v.Count == values.Length && v.Select((x, i) => Same(x.Double, values[i])).All(b => b));
    }

    /// <summary>Takes a joint's ground displacement in a pattern off, as a force is (the six values the reader gives for it).</summary>
    public void RemoveJointGroundDisplacement(string joint, string pattern, double[] values)
    {
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        var p = PatternIndex(pattern);
        RemoveLoad(record.Items![JDisplacements], $"joint {joint}'s ground displacement in {pattern}",
            l => l.Class == "JointGroundDisplacementLoad" && l.Items![2].Number == p && l.Items[4].Items is { } v && v.Count == values.Length && v.Select((x, i) => Same(x.Double, values[i])).All(b => b));
    }

    /// <summary>Takes a frame's temperature load in a pattern off.</summary>
    public void RemoveFrameTemperatureLoad(string frame, string pattern, double temperature, (double Top, double Bottom)? safe = null)
    {
        var record = FindFrame(frame);
        var p = PatternIndex(pattern);
        RemoveLoad(record.Field("TemperatureLoads") ?? throw NoTemplate("a frame's list of temperature loads"), $"frame {frame}'s temperature in {pattern}",
            l => l.Class == "TemperatureLoad" && l.Field("LoadPattern")!.Number == p && SameTemperature(l, temperature, safe));
    }

    /// <summary>Takes a frame's distributed load off: its pattern, force or moment, direction code (as
    /// <see cref="AddFrameDistributedLoad(string, string, bool, long, double, double, double, double, bool)"/>), uniform or
    /// not, and its values.</summary>
    public void RemoveFrameDistributedLoad(string frame, string pattern, bool moment, long dir, double rdStart, double rdEnd, double start, double end, bool uniform)
    {
        var record = FindFrame(frame);
        var p = PatternIndex(pattern);
        RemoveLoad(record.Items![IsSafe20 ? Safe20FrameLoads : FLoads], $"frame {frame}'s distributed load in {pattern}",
            l => l.Class == "FrameDistributedLoad" && l.Items![3].Number == p && l.Items[5].Number == (moment ? 2 : 1) && Direction(l.Items[6].Number) == dir
                 && (l.Items[7].Number != 0) == uniform && Same(l.Items[10].Double, start) && (uniform || Same(l.Items[11].Double, end) && Same(l.Items[8].Double, rdStart) && Same(l.Items[9].Double, rdEnd)));
        long Direction(long d) => IsSafe20 && d == 10 ? 6 : d;
    }

    /// <summary>Takes a frame's point force or moment off.</summary>
    public void RemoveFramePointLoad(string frame, string pattern, double relativeDistance, double value, bool moment, long dir)
    {
        var record = FindFrame(frame);
        var p = PatternIndex(pattern);
        RemoveLoad(record.Items![PointLoadsAt(record)], $"frame {frame}'s point load in {pattern}",
            l => l.Class == "FrameConcentratedLoad" && l.Field("LoadPattern")!.Number == p && l.Field("ForceOrMoment")!.Number == (moment ? 2 : 1)
                 && (l.Field("Dir")!.Number == dir || IsSafe20 && dir == 6 && l.Field("Dir")!.Number == 10) && Same(l.Field("RelDist")!.Double, relativeDistance) && Same(l.Field("Value")!.Double, value));
    }

    /// <summary>Takes an area's uniform load off (its value as the file keeps it, with its sign).</summary>
    public void RemoveAreaUniformLoad(string area, string pattern, long dir, double value)
    {
        var record = FindArea(area);
        var p = PatternIndex(pattern);
        RemoveLoad(record.Items![ShellField(record, SUniformLoads)], $"area {area}'s uniform load in {pattern}",
            // SAFE 20.1 keeps gravity as 10 in some of its files (F48, 2027-01-02), as it does on a frame.
            l => l.Class == "ShellUniformLoad" && l.Field("LoadPattern")!.Number == p && (l.Field("Dir")!.Number == dir || (IsSafe20 || IsSafe227) && dir == 6 && l.Field("Dir")!.Number == 10) && Same(l.Field("Load")!.Double, value));
    }

    /// <summary>Takes an area's temperature load off.</summary>
    public void RemoveAreaTemperatureLoad(string area, string pattern, double temperature, (double Top, double Bottom)? safe = null)
    {
        var record = FindArea(area);
        var p = PatternIndex(pattern);
        RemoveLoad(record.Items![ShellField(record, STemperatureLoads)], $"area {area}'s temperature in {pattern}",
            l => l.Class == "ShellTemperatureLoad" && l.Field("LoadPattern")!.Number == p && SameTemperature(l, temperature, safe));
    }

    // SAFE's file has the top and the bottom temperature (EdbSave.SafeTemperatures.cs), ETABS's the one temperature.
    bool SameTemperature(Value load, double temperature, (double Top, double Bottom)? safe) => (IsSafe20 || IsSafe227) && load.Format == 2 && safe is { } s
        ? EdbModel.SafeTopAndBottom(load) is var (top, bottom) && Same(top, s.Top) && Same(bottom, s.Bottom) : Same(load.Field("T")!.Double, temperature);

    void RemoveLoad(Value list, string what, Func<Value, bool> match)
    {
        if (list.Kind is not (RecordLayouts.Kind.List or RecordLayouts.Kind.ListNoFlag)) throw NoTemplate("an object's list of loads");
        var at = list.Items?.FindIndex(l => l.Items is not null && match(l)) ?? -1;
        if (at < 0) throw new InvalidDataException($"The file has no {what} to take off.");
        list.Items!.RemoveAt(at);
        if (list.Items.Count == 0) list.Items = null;
        Changed();
    }
}
