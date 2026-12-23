using System.Buffers.Binary;
namespace CsiProMax.ProgramFiles;

/// <summary>Assign > Tendon in SAP2000's own file: the group a tendon loads, its prestress, and the force limits of tendons and frames (SAP2000 26.3's
/// saves TQ1 to TQ3 of TQ0, SAPSAVES26, 2026-12-23). A tendon's other loads and its material temperature are a frame's (TQ4, TQ5).</summary>
public sealed partial class SdbEdits
{
    /// <summary>Where a tendon is jacked from, by its number in the file, and the friction and losses of a prestress in the record's order.</summary>
    internal static readonly string[] JackedFrom = ["", "I-End", "J-End", "Both"],
        PrestressLosses = ["Curvature", "Wobble", "LossAnchor", "LossEShort", "LossCreep", "LossShrink", "LossSRelax"];

    /// <summary>A tendon's prestress: a force or a stress, the end or ends it is jacked from, and its seven losses.</summary>
    public sealed record Prestress(bool Stress, double Value, int Jack, IReadOnlyList<double> Losses);

    internal static Prestress PrestressIn(Value load) => new(load.Field("Kind")!.Number == 1, load.Field("Value")!.Double, (int)load.Field("JackFrom")!.Number, [.. PrestressLosses.Select(k => load.Field(k)!.Double)]);

    public void AddTendonForce(string tendon, string pattern, Prestress p)
    {
        Unlocked();
        var r = Blank("TYPTLoad", 1);
        r.Items![0].Number = 1;
        var place = TendonPlace(tendon);
        r.Field("Frame")!.Number = place;
        r.Field("Pattern")!.Number = PatternPlace1(pattern);
        r.Field("Kind")!.Number = p.Stress ? 1 : 0;
        SetDouble(r.Field("Value")!, p.Value);
        r.Field("JackFrom")!.Number = p.Jack;
        for (var i = 0; i < PrestressLosses.Length; i++) SetDouble(r.Field(PrestressLosses[i])!, p.Losses[i]);
        Append("TendonForceLoads", r, "Frame", place, "a tendon's prestress");
    }

    public void DeleteTendonForce(string tendon, string pattern, Prestress p)
    {
        Unlocked();
        var (place, at) = (TendonPlace(tendon), PatternPlace1(pattern));
        var holder = root.Field("TendonForceLoads") ?? throw NoTemplate("the tendons' prestress");
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1e-9, Math.Abs(a));
        bool Same(Prestress q) => q.Stress == p.Stress && q.Jack == p.Jack && Near(q.Value, p.Value) && q.Losses.Zip(p.Losses).All(x => Near(x.First, x.Second));
        var mine = holder.Items?.FirstOrDefault(l => l.Field("Frame")!.Number == place && l.Field("Pattern")!.Number == at && Same(PrestressIn(l))) ?? throw new InvalidDataException($"Tendon {tendon} has no such prestress in {pattern}.");
        holder.Items!.Remove(mine);
        if (holder.Items.Count == 0) { holder.Items = null; holder.Rows = holder.Columns = 0; } else Count(holder);
        NotProven($"the prestress of tendon {tendon} in {pattern} taken off, as SAP2000 takes a frame's load off");
    }

    int TendonPlace(string tendon)
    {
        var place = FramePlace(tendon);
        return List("Frames")[place - 1].Field("PTTendon")?.Field("Segments")?.Items is { Count: > 0 } ? place : throw new InvalidDataException($"The model has no tendon {tendon}.");
    }

    /// <summary>The group a tendon loads, by its place in the model's groups: 1 is ALL (TQ1).</summary>
    public void SetTendonLoadGroup(string tendon, string group)
    {
        Unlocked();
        var at = List("Groups").FindIndex(g => g.Field("Name")?.Text.Equals(group, StringComparison.OrdinalIgnoreCase) == true) + 1;
        if (at == 0) throw new InvalidDataException($"The model has no group {group}.");
        // The place is one byte in the record.
        if (at > 255) throw Refused($"tendon {tendon} loading group {group}, the {at}th of the model's groups");
        List("Frames")[TendonPlace(tendon) - 1].Field("PTTendon")!.Field("LoadGroup")!.Number = at;
    }

    /// <summary>A group goes: a tendon that loads it loads ALL again, and the later groups' places are one lower (TQ1D of TQ1: CPM-GL, before CPM-G2).</summary>
    void TendonGroupGone(int place)
    {
        foreach (var f in List("Frames"))
            if (f.Field("PTTendon")?.Field("LoadGroup") is { } of)
                if (of.Number == place) of.Number = 1;
                else if (of.Number > place) of.Number--;
    }

    /// <summary>The place, in a frame's record, of its 18 bytes of force limits: two marks (tension, compression), then the two forces.</summary>
    internal const int FLimits = 41;

    /// <summary>A tendon's or a frame's force limits; null for none. One taken off keeps its number, unread (TQ2D of TQ2).</summary>
    public void SetForceLimits(string frame, double? tension, double? compression)
    {
        Unlocked();
        var b = List("Frames")[FramePlace(frame) - 1].Items![FLimits];
        if (b.Bytes is not { Length: 18 }) throw NoTemplate("a frame's force limits");
        b.Bytes = (byte[])b.Bytes.Clone();
        (b.Bytes[0], b.Bytes[1]) = ((byte)(tension is null ? 0 : 1), (byte)(compression is null ? 0 : 1));
        if (tension is { } t) BinaryPrimitives.WriteDoubleLittleEndian(b.Bytes.AsSpan(2), t);
        if (compression is { } c) BinaryPrimitives.WriteDoubleLittleEndian(b.Bytes.AsSpan(10), c);
    }

    /// <summary>Deletes a tendon: a frame of the file's own list, so its loads, prestress and places go as a frame's do.</summary>
    public void DeleteTendon(string name)
    {
        DeleteFrame(name);
        NotProven($"tendon {name} deleted, as a frame is");
    }
}
