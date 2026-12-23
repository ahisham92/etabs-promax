using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// What keeps numbers worked out of joints it does not name in any table: a lane's centre line (its frames' joints, L01 and L02) and the
/// local axes that point from one joint to another. A joint moved, or a frame put on other joints, left them where they were with no word
/// (found 2026-12-23). They are worked out again once every change of a save is made.
/// </summary>
public sealed partial class SdbEdits
{
    /// <summary>Call before the changes; the action it gives, called after them, works out again what the changes moved.</summary>
    public Action Followers()
    {
        var lanes = Lanes().ToDictionary(l => l.Field("Name")!.Text, l => (Ends: LaneEnds(l), Own: LaneAsMade(l)), StringComparer.Ordinal);
        var axes = JointAxes().ToDictionary(x => (x.Kind, x.Record.Items![0].Text), x => JointAxesNow(x.Kind, x.Record));
        return () =>
        {
            foreach (var lane in Lanes())
            {
                var name = lane.Field("Name")!.Text;
                if (!lanes.TryGetValue(name, out var had) || had.Ends.SequenceEqual(LaneEnds(lane))) continue;
                var points = LanePoints(lane);
                // Its frames were changed too, and SetLaneFrames has worked it out already, or its joints moved and it is where they were.
                if (LaneAsMade(lane) is { } now && Near(now, points)) continue;
                if (had.Own is null || !Near(had.Own, points)) throw Refused($"moving a frame of lane {name}, whose centre line is not the one SAP2000 makes of its frames");
                SetLaneFrames(name, LaneFrames(lane));
                NotProven($"lane {name} moved with its frames");
            }
            foreach (var (kind, record) in JointAxes())
            {
                var name = record.Items![0].Text;
                if (!axes.TryGetValue((kind, name), out var had) || had is null || JointAxesNow(kind, record) is not { } now || had.Zip(now).All(x => x.First == x.Second)) continue;
                var at = AxesAt(kind);
                SetAxes(record.Items[at.Axes], now);
                SetAxes(record.Items[at.Axes2], now);
                NotProven($"{kind.ToLowerInvariant()} {name}'s local axes, which follow two joints, turned with them");
            }
        };
    }

    List<Value> Lanes() => root.Field("BridgeMisc")?.Field("Lanes")?.Items ?? [];

    List<(string Frame, double Offset, double Width)> LaneFrames(Value lane) => [.. (lane.Field("Frames")?.Items ?? [])
        .Select(f => (Item(List("Frames"), (int)f.Field("Frame")!.Number, "frame").Items![FName].Text, f.Field("Offset")!.Double, f.Field("Width")!.Double))];

    /// <summary>Where the ends of a lane's frames are, in order.</summary>
    List<double> LaneEnds(Value lane) => [.. (lane.Field("Frames")?.Items ?? []).SelectMany(f => PlacesOf("Frame", Item(List("Frames"), (int)f.Field("Frame")!.Number, "frame"))).SelectMany(p => p)];

    static List<double> LanePoints(Value lane) => [.. (lane.Field("Points")?.Items ?? []).SelectMany(p => new[] { p.Field("X")!.Double, p.Field("Y")!.Double, p.Field("Z")!.Double, p.Field("Width")!.Double })];

    /// <summary>The centre line SAP2000 makes of a lane's frames where they are now; null when it is one <see cref="LaneOn"/> refuses.</summary>
    List<double>? LaneAsMade(Value lane)
    {
        // LaneOn names what is not proven of a lane it makes; this one is only looked at.
        var said = unproven.ToList();
        try { return LanePoints(LaneOn(lane.Field("Name")!.Text, LaneFrames(lane))); }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or NotSupportedException) { return null; }
        finally { unproven.Clear(); unproven.AddRange(said); }
    }

    static bool Near(List<double> a, List<double> b) => a.Count == b.Count && a.Zip(b).All(x => Math.Abs(x.First - x.Second) <= 1e-6 * Math.Max(1, Math.Abs(x.First)));

    /// <summary>The frames, areas and links whose advanced axes follow a line between two joints.</summary>
    IEnumerable<(string Kind, Value Record)> JointAxes()
    {
        foreach (var (kind, list) in new[] { ("Frame", "Frames"), ("Area", "Areas"), ("Link", "Links") })
            foreach (var r in root.Field(list)?.Items ?? [])
            {
                var at = AxesAt(kind);
                if (r.Items is { } f && f.Count > at.Axes2 && f[at.Angle].Bytes is { Length: 9 } b && b[8] != 0
                    && (f[at.InPlane].Items?[0].Number == 2 || at.Axis is { } axis && f[axis].Items?[0].Number == 2)) yield return (kind, r);
            }
    }

    double[]? JointAxesNow(string kind, Value record)
    {
        try { return AxesAtPlaces(kind, record, PlacesOf(kind, record)); }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or NotSupportedException) { return null; }
    }

    /// <summary>Before a joint goes: refused when an object's axes follow it, the later joints' places one lower in the others.</summary>
    void AxesJointGoes(int place, string joint)
    {
        var ends = JointAxes().SelectMany(x => new[] { (int?)AxesAt(x.Kind).InPlane, AxesAt(x.Kind).Axis }.Where(v => v is not null).Select(v => (x.Kind, x.Record, Vector: x.Record.Items![v!.Value])))
            .Where(x => x.Vector.Items![0].Number == 2).ToList();
        if (ends.Find(x => x.Vector.Items![2].Number == place || x.Vector.Items[3].Number == place) is { Record: { } used } found)
            throw Refused($"deleting joint {joint}, which {found.Kind.ToLowerInvariant()} {used.Items![0].Text}'s local axes follow");
        foreach (var (_, _, v) in ends)
            foreach (var k in new[] { 2, 3 }) if (v.Items![k].Number > place) v.Items[k].Number--;
    }
}
