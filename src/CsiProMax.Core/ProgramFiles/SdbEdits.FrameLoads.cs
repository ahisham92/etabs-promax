namespace CsiProMax.ProgramFiles;

/// <summary>Assign > Frame Loads > Strain, Deformation and Target Force in SAP2000's own file (Ahmed 2026-12-23: every ordinary kind
/// written; SAP2000 26.3's saves Q1b, Q1c and Q1d: frame 214 in Q-P and frame 215 in DEAD). Each kind has a list of its own beside the
/// temperature loads; deformations and target forces are the records a link has (C2f), with the frame's place where a link has the link's.</summary>
public sealed partial class SdbEdits
{
    /// <summary>The components of a frame strain load by their number from 1, in SAP2000's own words.</summary>
    internal static readonly string[] StrainComponents = ["Strain11", "Strain12", "Strain13", "Curvature1", "Curvature2", "Curvature3"];

    /// <summary>The names of a deformation's and a target force's six values, in SAP2000's order.</summary>
    internal static readonly string[] DeformationNames = ["U1", "U2", "U3", "R1", "R2", "R3"], TargetForceNames = ["P", "V2", "V3", "T", "M2", "M3"];

    /// <summary>The lists of the frames' strain, deformation and target force loads, with the field that names the frame by place.</summary>
    static readonly (string List, string Frame)[] FrameLoadLists = [("FrameStrainLoads", "Frame"), ("FrameDeformationLoads", "Link"), ("FrameTargetForceLoads", "Link")];

    /// <summary>A strain or a curvature on a frame, a joint pattern multiplying it or not.</summary>
    public void AddFrameStrain(string frame, string pattern, string component, double value, string? jointPattern)
    {
        Unlocked();
        var kind = Array.FindIndex(StrainComponents, c => c.Equals(component, StringComparison.OrdinalIgnoreCase)) + 1;
        if (kind == 0) throw Refused($"a strain load of component {component} on frame {frame}");
        var by = 0;
        if (jointPattern is { Length: > 0 } && !jointPattern.Equals("None", StringComparison.OrdinalIgnoreCase)
            && (by = List("JointPatterns").FindIndex(x => x.Field("Name")?.Text == jointPattern) + 1) == 0) throw new InvalidDataException($"The model has no joint pattern {jointPattern}.");
        var r = Blank("TYFSLoad", 1);
        r.Items![0].Number = 1;
        var place = FramePlace(frame);
        r.Field("Frame")!.Number = place;
        r.Field("Pattern")!.Number = PatternPlace1(pattern);
        r.Field("Component")!.Number = kind;
        SetDouble(r.Field("Value")!, value);
        r.Field("JtPattern")!.Number = by;
        Append("FrameStrainLoads", r, "Frame", place, "a frame strain load");
    }

    /// <summary>A deformation load or a target force on a frame: which of the six it has, their values and, for a target force, where along the
    /// frame each is.</summary>
    /// <param name="values">Six values, null for one the load does not have.</param>
    /// <param name="places">A target force's relative distances; null for a deformation.</param>
    public void AddFrameDeformation(string frame, string pattern, IReadOnlyList<double?> values, IReadOnlyList<double>? places = null)
    {
        Unlocked();
        var place = FramePlace(frame);
        Append(places is null ? "FrameDeformationLoads" : "FrameTargetForceLoads", SixPartLoad(place, pattern, values, places, 0.5), "Link", place, places is null ? "a frame deformation load" : "a frame target force");
    }

    /// <summary>A deformation or target force record for the object at a place (C2f's links, 2026-12-23).</summary>
    /// <param name="unused">The relative distance of a force the load does not have: 1 on a link (C2f), 0.5 on a frame (Q1d).</param>
    Value SixPartLoad(int place, string pattern, IReadOnlyList<double?> values, IReadOnlyList<double>? places, double unused)
    {
        if (values.Count != 6 || places is { Count: not 6 }) throw new ArgumentException("A deformation or target force load has six values.");
        var r = Blank(places is null ? "TYDefLoad" : "TYTFLoad", 1);
        r.Items![0].Number = 1;
        r.Field("Link")!.Number = place;
        r.Field("Pattern")!.Number = PatternPlace1(pattern);
        var include = r.Field("Include")!;
        include.Items = [.. values.Select(v => new Value { Kind = RecordLayouts.Kind.Byte, Number = v is null ? 0 : 1 })];
        Count(include);
        SetDoubles(r.Field("Values")!, [.. values.Select(v => v ?? 0)]);
        if (places is not null) SetDoubles(r.Field("RelLoc")!, [.. places.Select((p, i) => values[i] is null ? unused : p)]);
        return r;
    }

    /// <summary>After the frame at a place is deleted: its deformations and target forces go and the later frames' places move down one, as
    /// <see cref="DropAndShift"/> does for the lists that say Frame.</summary>
    void FrameLoadsAfter(long place)
    {
        foreach (var (name, field) in FrameLoadLists.Where(x => x.Frame != "Frame"))
            if (root.Field(name) is { Items: { Count: > 0 } loads } holder)
            {
                loads.RemoveAll(l => l.Field(field)?.Number == place);
                foreach (var l in loads) if (l.Field(field) is { } at && at.Number > place) at.Number--;
                if (loads.Count == 0) { holder.Items = null; holder.Rows = holder.Columns = 0; } else Count(holder);
            }
    }
}
