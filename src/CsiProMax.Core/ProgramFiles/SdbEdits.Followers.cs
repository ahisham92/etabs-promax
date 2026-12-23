using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Local axes that point from one joint to another, which keep numbers worked out of joints the object is not on. A joint moved left them where
/// they were with no word (found 2026-12-23); SAP2000 turns them with it (AX2). They are worked out again once every change of a save is made.
/// A lane's centre line is not: SAP2000 leaves it in the file where it was when a joint of the lane's frame moves (LM1 and LM2, 2026-12-23).
/// </summary>
public sealed partial class SdbEdits
{
    /// <summary>Call before the changes; the action it gives, called after them, works out again what the changes moved.</summary>
    public Action Followers()
    {
        var axes = JointAxes().ToDictionary(x => (x.Kind, x.Record.Items![0].Text), x => JointAxesNow(x.Kind, x.Record));
        return () =>
        {
            foreach (var (kind, record) in JointAxes())
            {
                var name = record.Items![0].Text;
                if (!axes.TryGetValue((kind, name), out var had) || had is null || JointAxesNow(kind, record) is not { } now || had.Zip(now).All(x => x.First == x.Second)) continue;
                var at = AxesAt(kind);
                SetAxes(record.Items[at.Axes], now);
                SetAxes(record.Items[at.Axes2], now);
                if (kind == "Link") NotProven($"link {name}'s local axes, which follow two joints, turned with them");
            }
        };
    }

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
        var ends = JointAxes().SelectMany(x => new[] { (int?)AxesAt(x.Kind).InPlane, AxesAt(x.Kind).Axis }.Where(v => v is not null).Select(v => (Of: $"{x.Kind.ToLowerInvariant()} {x.Record.Items![0].Text}", Vector: x.Record.Items![v!.Value])))
            .Concat((root.Field("SectionCuts")?.Items ?? []).SelectMany(c => new[] { c.Field("Vector1"), c.Field("Vector2") }.Where(v => v?.Items is { Count: 8 }).Select(v => (Of: $"section cut {c.Field("Name")!.Text}", Vector: v!))))
            .Where(x => x.Vector.Items![0].Number == 2).ToList();
        foreach (var (of, v) in ends)
        {
            var (first, second) = VectorJoints(v);
            if (first == place || second == place) throw Refused($"deleting joint {joint}, which {of}'s local axes follow");
        }
        foreach (var (_, v) in ends)
        {
            var (first, second) = VectorJoints(v);
            PutVectorJoints(v, first > place ? first - 1 : first, second > place ? second - 1 : second);
        }
    }
}
