namespace CsiProMax.ProgramFiles;

/// <summary>A link object drawn between two joints (Draw > Draw 2 Joint Link), written as SAP2000 26.3 saved it in P19a
/// (pc-captures/sap-forms/P19, 2026-12-16): P15b with LinkObj.AddByPoint CPM-L1 from joint 52 to joint 932, the two
/// joints of frame 213, property CPM-SLLIN. The only differences from P15b were the new record at the end of the link
/// list (0 before), and the link (kind 7, its 1-based place) added to each joint's list of connected objects. No group
/// changed: a new link is in no group of its own.</summary>
public sealed partial class SdbEdits
{
    // A joint's connected object kind for a link (P19a: field 35 holds 7).
    const int LinkObject = 7;

    /// <summary>CPM-L1 of P19a byte for byte (SAP2000 26.3): its name, GUID, joints (I, J and a 0), property place, length
    /// and two local axes tables are set for each new link; the rest (a 1.0 before the length, the display flags, the
    /// default axis vectors, the 12 every frame of the file keeps too) stays as SAP2000 wrote it.</summary>
    const string LinkRecordP19a = "010F535F4E4C4C494E4B4F424A45435453030000000643504D2D4C312462663936663539332D366537632D343332642D396130662D61333030313465636436383001030000001500000085030000000000000100000000000000000000000000F03F40030E92239ADE3F0100010A00000001010101010101010101010A000000010101010101010101010000000000000000000C00000001155459566563746F7253706563696669636174696F6E0100000001000000010000000300000001000000000000000000000000000000000000000000000000000000000000000000F03F01155459566563746F7253706563696669636174696F6E01000000010000000100000003000000010000000000000000000000000000000000F03F0000000000000000000000000000000001030000000300000000000000000000000000000000000000000000000000F0BF000000000000F0BF5EEFE5A01ABB003D00000000000000005EEFE5A01ABB003D000000000000F03F000000000000000001030000000300000000000000000000000000000000000000000000000000F0BF000000000000F0BF5EEFE5A01ABB003D00000000000000005EEFE5A01ABB003D000000000000F03F00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000";

    /// <summary>Adds a link between two joints the model has, with a link property by name, as LinkObj.AddByPoint does (P19a).
    /// Its length is the distance from joint I to joint J, and its local axes are a frame's (axis 1 from I to J, axis 2 up),
    /// which gave SAP2000's two tables to the bit on P19a, the 7.43e-15 of a joint's Z included.</summary>
    /// <returns>The link's name.</returns>
    public string AddLink(string name, string jointI, string jointJ, string property)
    {
        Unlocked();
        var points = List("Points");
        var i = Find(points, JName, jointI, "joint", "S_POINTOBJECTS", 3);
        var j = Find(points, JName, jointJ, "joint", "S_POINTOBJECTS", 3);
        if (i == j) throw Refused($"link {name} from a joint to itself (a one-joint link): P19a showed a link between two joints only");
        var prop = List("LinkProperties").FindIndex(x => x.Field("Name")?.Text == property);
        if (prop < 0) throw new InvalidDataException($"The model has no link property {property}.");
        var list = List("Links", create: true);
        Unique(list, 0, name, "link");
        if (list.Any(l => !Is(l, "S_NLLINKOBJECTS", 3))) throw Refused($"link {name} in a model whose links are of a record not seen");
        var link = Model.Layouts.ReadRecord(Convert.FromHexString(LinkRecordP19a), Model.Version);
        if (!Is(link, "S_NLLINKOBJECTS", 3)) throw NoTemplate("a link");
        var f = link.Items!;
        SetText(f[0], name);
        SetText(f[1], Guid.NewGuid().ToString("D"));
        SetIntList(f[2], [points.IndexOf(i) + 1, points.IndexOf(j) + 1, 0]);
        f[3].Number = prop + 1;
        var (a, b) = (i.Items!, j.Items!);
        double dx = b[JX].Double - a[JX].Double, dy = b[JY].Double - a[JY].Double, dz = b[JZ].Double - a[JZ].Double;
        SetDouble(f[6], Math.Sqrt(dx * dx + dy * dy + dz * dz));
        var axes = FrameAxes(dx, dy, dz);
        SetAxes(f[15], axes);
        SetAxes(f[16], axes);
        list.Add(link);
        Recount("Links");
        Connect(i, LinkObject, list.Count);
        Connect(j, LinkObject, list.Count);
        return name;
    }

<<<<<<< HEAD
    /// <summary>Gives a link the model has another link property by name, as LinkObj.SetProperty does. SAP2000 26.3 saved it
    /// in P20a (pc-captures/sap-forms/P20, 2026-12-16: P19a with CPM-L1 CPM-SLLIN -> CPM-SLRUB): the link's property place
    /// (1-based in the link property list) was the only change of the model; the link's length, axes, joints and groups
    /// stayed as they were. P20a also has the per-frame flag at 0 where P19a had 1, the open-and-save state P18a showed
    /// (see DeleteLoadCase), which is not the change's.</summary>
    public void SetLinkProperty(string name, string property)
    {
        Unlocked();
        var link = List("Links").FirstOrDefault(l => l.Items is { Count: > 0 } f && f[0].Text == name) ?? throw new InvalidDataException($"The model has no link {name}.");
        if (!Is(link, "S_NLLINKOBJECTS", 3)) throw Refused($"link {name}'s property, a {link.Class} of format {link.Format}: P20a showed format 3 only");
        var prop = List("LinkProperties").FindIndex(x => x.Field("Name")?.Text == property);
        if (prop < 0) throw new InvalidDataException($"The model has no link property {property}.");
        link.Items![3].Number = prop + 1;
    }

=======
>>>>>>> origin/main
    /// <summary>True for a link that is, but for its name, GUID, two joints, property, length and local axes, P19a's CPM-L1:
    /// a link between two joints with SAP2000's defaults, the one kind the .SDB writer adds (AddLink) and SdbModel reads
    /// as table rows.</summary>
    public static bool IsPlainLink(Value link)
    {
        if (link.Class != "S_NLLINKOBJECTS" || link.Format != 3 || link.Items is not { Count: > 16 } f) return false;
        if (f[2].Items is not [{ Number: > 0 }, { Number: > 0 }, { Number: 0 }]) return false;
        var copy = Clone(link);
        var seed = RecordReaderSeed();
        foreach (var k in new[] { 0, 1, 2, 3, 6, 15, 16 }) copy.Items![k] = seed.Items![k];
        using var a = new MemoryStream();
        using var b = new MemoryStream();
        RecordReader.Write(copy, a);
        RecordReader.Write(seed, b);
        return a.ToArray().AsSpan().SequenceEqual(b.ToArray());
    }

    static Value RecordReaderSeed() => (seedLayouts ??= RecordLayouts.Shipped("SAP2000")).ReadRecord(Convert.FromHexString(LinkRecordP19a), ProvenVersion);
    static RecordLayouts? seedLayouts;
}
