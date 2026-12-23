using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>The frequencies a steady state or power spectral density case is solved at beside the even ones (Set Additional Frequencies). Every save has them
/// off: three bytes and a number, a list, a number, a list, in the order of SAP2000's own tables (AddMFreq, AddMDev, AddSpFreq; the deviations; the
/// frequencies), so what is written is named as not proven (2026-12-23).</summary>
public sealed partial class SdbEdits
{
    /// <summary>Whether the modes' frequencies, fractions of them either side, and given frequencies are added, with the last two's numbers.</summary>
    public sealed record MoreFrequencies(bool Modes, bool Deviations, bool Specified, List<double> Deviation, List<double> Frequency);

    /// <summary>What a case's record says of them, null when it has another shape.</summary>
    internal static MoreFrequencies? AddedFrequencies(Value loadCase)
    {
        if (loadCase.Field("AdditionalFrequencies")?.Items is not [{ Kind: Kind.Raw, Bytes.Length: 7 } head, { } deviations, { Kind: Kind.Raw, Bytes.Length: 4 } count, { } given]) return null;
        // V5's cases have a list of one 0 there with a count of 0: only as many as the count are the case's.
        static List<double> Of(Value list, int n) => (list.Items ?? []).Take(n).Select(x => x.Double).ToList();
        return new(head.Bytes[0] != 0, head.Bytes[1] != 0, head.Bytes[2] != 0, Of(deviations, BitConverter.ToInt32(head.Bytes, 3)), Of(given, BitConverter.ToInt32(count.Bytes, 0)));
    }

    public void SetAddedFrequencies(string name, MoreFrequencies more)
    {
        Unlocked();
        var c = List("LoadCases").Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        if (c.Field("Type")!.Number is not (11 or 12)) throw Refused($"added frequencies in load case {name}, which is no steady state or power spectral density case");
        if (AddedFrequencies(c) is null) throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        if (more.Deviation.Concat(more.Frequency).Any(v => !double.IsFinite(v))) throw new ArgumentException("An added frequency is a number.");
        var items = c.Field("AdditionalFrequencies")!.Items!;
        var head = new byte[7];
        (head[0], head[1], head[2]) = ((byte)(more.Modes ? 1 : 0), (byte)(more.Deviations ? 1 : 0), (byte)(more.Specified ? 1 : 0));
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(3), more.Deviation.Count);
        items[0].Bytes = head;
        items[2].Bytes = BitConverter.GetBytes(more.Frequency.Count);
        foreach (var (list, values) in new[] { (items[1], more.Deviation), (items[3], more.Frequency) })
        {
            if (values.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; continue; }
            list.Items = values.Select(v => { var x = new Value { Kind = Kind.Double }; SetDouble(x, v); return x; }).ToList();
            Count(list);
        }
        // Given frequencies: SAP2000 opened such a case and saved the same record (NP4 A10, 2026-12-23).
        if (more.Modes || more.Deviations) NotProven($"load case {name} with the modes' frequencies or fractions of them added to its even ones");
    }
}
