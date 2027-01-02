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
    public const string LinkRecordP19a = "010F535F4E4C4C494E4B4F424A45435453030000000643504D2D4C312462663936663539332D366537632D343332642D396130662D61333030313465636436383001030000001500000085030000000000000100000000000000000000000000F03F40030E92239ADE3F0100010A00000001010101010101010101010A000000010101010101010101010000000000000000000C00000001155459566563746F7253706563696669636174696F6E0100000001000000010000000300000001000000000000000000000000000000000000000000000000000000000000000000F03F01155459566563746F7253706563696669636174696F6E01000000010000000100000003000000010000000000000000000000000000000000F03F0000000000000000000000000000000001030000000300000000000000000000000000000000000000000000000000F0BF000000000000F0BF5EEFE5A01ABB003D00000000000000005EEFE5A01ABB003D000000000000F03F000000000000000001030000000300000000000000000000000000000000000000000000000000F0BF000000000000F0BF5EEFE5A01ABB003D00000000000000005EEFE5A01ABB003D000000000000F03F00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000";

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
        // A one-joint link, joined to the ground: its joint twice, no length and SAP2000's default axes for it, axis 1 along Z (Ahmed
        // 2026-12-23: try what has no save; P19a showed a link between two joints).
        var prop = List("LinkProperties").FindIndex(x => x.Field("Name")?.Text == property);
        if (prop < 0) throw new InvalidDataException($"The model has no link property {property}.");
        var list = List("Links", create: true);
        Unique(list, 0, name, "link");
        if (list.Any(l => !Is(l, "S_NLLINKOBJECTS", 3))) throw Refused($"link {name} in a model whose links are of a record not seen");
        var link = Model.Layouts.ReadRecord(Convert.FromHexString(LinkRecordP19a), ProvenVersion);
        if (!Is(link, "S_NLLINKOBJECTS", 3)) throw NoTemplate("a link");
        var f = link.Items!;
        SetText(f[0], name);
        SetText(f[1], Guid.NewGuid().ToString("D"));
        SetIntList(f[2], [points.IndexOf(i) + 1, points.IndexOf(j) + 1, 0]);
        f[3].Number = prop + 1;
        var (a, b) = (i.Items!, j.Items!);
        double dx = b[JX].Double - a[JX].Double, dy = b[JY].Double - a[JY].Double, dz = b[JZ].Double - a[JZ].Double;
        SetDouble(f[6], Math.Sqrt(dx * dx + dy * dy + dz * dz));
        var axes = i == j ? FrameAxes(0, 0, 1) : FrameAxes(dx, dy, dz);
        SetAxes(f[15], axes);
        SetAxes(f[16], axes);
        list.Add(link);
        Recount("Links");
        Connect(i, LinkObject, list.Count);
        Connect(j, LinkObject, list.Count); // a one-joint link is listed twice at its joint (C2f LS)
        return name;
    }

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

    /// <summary>Puts a link on other joints: its joints, length and axes as a new link's there (AddLink), and each joint's list of what is on
    /// it. No save moved one (single changes test, 2026-12-23).</summary>
    public void SetLinkJoints(string name, string jointI, string jointJ, double angle, IReadOnlyDictionary<string, string>? advanced)
    {
        Unlocked();
        var links = List("Links");
        var link = Find(links, 0, name, "link", "S_NLLINKOBJECTS", 3);
        var points = List("Points");
        var i = Find(points, JName, jointI, "joint", "S_POINTOBJECTS", 3);
        var j = Find(points, JName, jointJ, "joint", "S_POINTOBJECTS", 3);
        var f = link.Items!;
        var had = f[2].Items!.Where(x => x.Number > 0).Select(x => (int)x.Number).ToList();
        var number = links.IndexOf(link) + 1;
        foreach (var place in had) Disconnect(Item(points, place, "joint"), LinkObject, number);
        SetIntList(f[2], [points.IndexOf(i) + 1, points.IndexOf(j) + 1, 0]);
        Connect(i, LinkObject, number);
        Connect(j, LinkObject, number);
        var (a, b) = (i.Items!, j.Items!);
        double dx = b[JX].Double - a[JX].Double, dy = b[JY].Double - a[JY].Double, dz = b[JZ].Double - a[JZ].Double;
        SetDouble(f[6], Math.Sqrt(dx * dx + dy * dy + dz * dz));
        var axes = i == j ? FrameAxes(0, 0, 1) : FrameAxes(dx, dy, dz);
        SetAxes(f[15], axes);
        SetAxes(f[16], axes);
        if (angle != 0 || advanced is not null) SetLocalAxes("Link", name, angle, advanced);
    }

    /// <summary>Turns a link round (Assign > Link/Support > Reverse Connectivity): its two joints change places and its axes are worked out
    /// again, as SAP2000 saved a frame turned round (ReverseFrame); each joint keeps the link in its list, and the link its property and
    /// loads. SAP2000 opened and kept one (2026-12-31).</summary>
    public void ReverseLink(string name, double angle, IReadOnlyDictionary<string, string>? advanced)
    {
        Unlocked();
        var link = Find(List("Links"), 0, name, "link", "S_NLLINKOBJECTS", 3);
        var joints = link.Items![2].Items!;
        (joints[0].Number, joints[1].Number) = (joints[1].Number, joints[0].Number);
        SetLocalAxes("Link", name, angle, advanced);
    }

    /// <summary>Gives a link a frequency dependent property by name, or none (null): its 1-based place in that list in field 4,
    /// 0 for none (X4c of X4a, 2026-12-22: FD1 given to L1, nothing else changed).</summary>
    public void SetLinkFdProperty(string name, string? property)
    {
        Unlocked();
        var link = List("Links").FirstOrDefault(l => l.Items is { Count: > 0 } f && f[0].Text == name) ?? throw new InvalidDataException($"The model has no link {name}.");
        if (!Is(link, "S_NLLINKOBJECTS", 3)) throw Refused($"link {name}'s frequency dependent property, a {link.Class} of format {link.Format}: X4c showed format 3 only");
        var place = 0;
        if (property is not null && (place = (root.Field("FDLinkProperties")?.Items ?? []).FindIndex(x => x.Field("Name")?.Text == property) + 1) == 0) throw new InvalidDataException($"The model has no frequency dependent link property {property}.");
        link.Items![4].Number = place;
    }

    /// <summary>Gives a link's property a stiffness modifier of its own, the number in field 5 (Y3c of X4a, 2026-12-23: 2 on L1).</summary>
    public void SetLinkModifier(string name, double modifier)
    {
        Unlocked();
        var link = List("Links").FirstOrDefault(l => l.Items is { Count: > 0 } f && f[0].Text == name) ?? throw new InvalidDataException($"The model has no link {name}.");
        if (!Is(link, "S_NLLINKOBJECTS", 3)) throw Refused($"link {name}'s property modifier, a {link.Class} of format {link.Format}: Y3c showed format 3 only");
        SetDouble(link.Items![5], modifier);
    }

    /// <summary>The lists of the links' loads with the field that names the link by place (C2f, 2026-12-23).</summary>
    static readonly (string List, string Link)[] LinkLoadLists = [("LinkGravityLoads", "Frame"), ("LinkDeformationLoads", "Link"), ("LinkTargetForceLoads", "Link")];

    int LinkPlace(string name) => List("Links").FindIndex(l => l.Items is { Count: > 0 } f && f[0].Text == name) is >= 0 and var at ? at + 1 : throw new InvalidDataException($"The model has no link {name}.");

    /// <summary>Takes a link's loads of one kind out, as every other load goes: its records from their list.</summary>
    public void ClearLinkLoads(string name, string kind)
    {
        Unlocked();
        var (list, field) = LinkLoadLists.First(x => x.List == kind);
        var place = LinkPlace(name);
        if (root.Field(list) is not { Items: { } loads } holder || loads.RemoveAll(l => l.Field(field)?.Number == place) == 0) return;
        if (loads.Count == 0) { holder.Items = null; holder.Rows = holder.Columns = 0; } else Count(holder);
    }

    /// <summary>A link's gravity load, as LinkObj.SetLoadGravity gives it (C2f: LB in DEAD, 0.1, 0.2 and -1.3): a frame's gravity record with
    /// the link's place, in a list of its own.</summary>
    public void AddLinkGravity(string link, string pattern, double x, double y, double z, string system = "GLOBAL")
    {
        Unlocked();
        var r = Blank("TYGLoad", 1);
        r.Items![0].Number = 1;
        var place = LinkPlace(link);
        r.Field("Frame")!.Number = place;
        r.Field("Pattern")!.Number = PatternPlace1(pattern);
        r.Field("CoordSys")!.Number = LoadSystem(4, system);
        SetDouble(r.Field("X")!, x);
        SetDouble(r.Field("Y")!, y);
        SetDouble(r.Field("Z")!, z);
        Append("LinkGravityLoads", r, "Frame", place, "a link gravity load", atEnd: true);
    }

    /// <summary>A link's deformation load (C2f: LA in DEAD, U1 0.011, U3 0.013, R3 0.016) or target force (LB, P 5.1, V3 0, M3 0.6 at half its
    /// length): which of the six it has, their values and, for a target force, where along the link each is.</summary>
    /// <param name="values">Six values, null for one the load does not have.</param>
    /// <param name="places">A target force's relative distances; null for a deformation load.</param>
    public void AddLinkDeformation(string link, string pattern, IReadOnlyList<double?> values, IReadOnlyList<double>? places = null)
    {
        Unlocked();
        var place = LinkPlace(link);
        var r = SixPartLoad(place, pattern, values, places, 1);
        Append(places is null ? "LinkDeformationLoads" : "LinkTargetForceLoads", r, "Link", place, "a link load", atEnd: true);
    }

    /// <summary>Deletes a link between two joints, as LinkObj.Delete does (Y3a of X4a, 2026-12-23: L1, the first of two): its joints
    /// no longer list it, a joint made with it and left with nothing connected goes too, as with a solid (X8d), and the later links' places
    /// in their joints move down one.</summary>
    public void DeleteLink(string name)
    {
        Unlocked();
        var points = List("Points");
        var links = List("Links");
        var l = Find(links, 0, name, "link", "S_NLLINKOBJECTS", 3);
        var place = links.IndexOf(l) + 1;
        StagedObjectGoes(6, place, $"link {name}");
        var joints = l.Items![2].Items!.Select(j => j.Number).Where(j => j > 0).Distinct().ToList();
        // A one-joint link is listed twice at its joint, once in a file of an Engine before 2026-12-23.
        int Listed(long j) { var p = Item(points, (int)j, "joint").Items!; return (p[JTypes].Items ?? []).Where((t, k) => t.Number == LinkObject && p[JObjects].Items![k].Number == place).Count(); }
        var orphans = joints.Where(j => Item(points, (int)j, "joint").Items![JTypes].Items?.Count == Listed(j)
            && Item(points, (int)j, "joint").Items![JFree].Number == 0
            && !(root.Field("JointForceLoads")?.Items ?? []).Any(r => r.Field("Point")?.Number == j)).ToList();
        foreach (var j in joints) for (var n = Listed(j); n > 0; n--) Disconnect(Item(points, (int)j, "joint"), LinkObject, place);
        foreach (var (loads, field) in LinkLoadLists)
        {
            ClearLinkLoads(name, loads);
            foreach (var r in root.Field(loads)?.Items ?? []) if (r.Field(field) is { } n && n.Number > place) n.Number--;
        }
        links.RemoveAt(place - 1);
        GroupsAfter(LinkObject, place);
        FoundationsAfter(LinkObject, place);
        foreach (var p in points)
            for (var k = 0; k < (p.Items![JTypes].Items?.Count ?? 0); k++)
                if (p.Items[JTypes].Items![k].Number == LinkObject && p.Items[JObjects].Items![k].Number > place) p.Items[JObjects].Items![k].Number--;
        var list = root.Field("Links")!;
        if (links.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; }
        else Recount("Links");
        foreach (var j in orphans.OrderDescending()) RemoveJoint((int)j);
    }

    /// <summary>A property at a 1-based place is going: the links' later places (field 3 the property, 4 the frequency
    /// dependent one) move down one, and one that has it is refused.</summary>
    void LinkPropertyGoes(int field, int place, string what)
    {
        var links = root.Field("Links")?.Items ?? [];
        if (links.Any(l => !Is(l, "S_NLLINKOBJECTS", 3))) throw Refused($"deleting {what} in a model whose links are of a record not seen");
        if (links.FirstOrDefault(l => l.Items![field].Number == place) is { } user) throw Refused($"deleting {what}, which link {user.Items![0].Text} has");
        // A spring on a face of an area or solid names a link property by its place too.
        var springs = field == 3 ? new[] { "AreaSprings", "SolidSprings" }.SelectMany(k => root.Field(k)?.Items ?? []).Where(ByLink).Select(r => r.Items![SpringLink]).Concat((root.Field("FrameSprings")?.Items ?? []).Where(ByLink).Select(r => r.Field("LinkProp")!)).ToList() : [];
        if (springs.Any(p => p.Number == place)) throw Refused($"deleting {what}, which a spring on a frame, an area or a solid has");
        if (field == 3) PanelZonesAfterLink(place, what);
        foreach (var p in springs) if (p.Number > place) p.Number--;
        foreach (var l in links) if (l.Items![field].Number > place) l.Items[field].Number--;
    }

    /// <summary>Where a link's last block keeps the mark of an analysis.</summary>
    const int LinkAnalysed = 41;

    /// <summary>True for a link that is, but for its name, GUID, two joints, properties, modifier, length and local axes, P19a's CPM-L1:
    /// a link between two joints with SAP2000's defaults, the one kind the .SDB writer adds (AddLink) and SdbModel reads
    /// as table rows.</summary>
    public static bool IsPlainLink(Value link)
    {
        var format = link.FileFormat ?? link.Format;
        if (link.Class != "S_NLLINKOBJECTS" || format is not (2 or 3) || link.Items is not { Count: > 16 } f) return false;
        if (f[2].Items is not [{ Number: > 0 }, { Number: > 0 }, { Number: 0 }]) return false;
        var copy = Clone(link);
        var seed = RecordReaderSeed();
        foreach (var k in new[] { 0, 1, 2, 3, 4, 5, 6, 11, 12, 13, 14, 15, 16 }) copy.Items![k] = seed.Items![k];
        // Up to SAP2000 25.1.0 a link has 4 of these marks, not 10, so a real 20.1 file's link was left out of the tables (2027-01-02).
        foreach (var k in new[] { 9, 10 })
            if (copy.Items![k].Items is { Count: 4 } four && four.Skip(1).All(m => m.Number == 1) && four[0].Number is 0 or 1) copy.Items[k] = seed.Items![k];
        // Of the 4 in field 10 a CSI example of 20 to 22 has one or two set, the rest 0 (56 links, 2027-01-02): no table shows them.
        if (copy.Items![10].Items is { Count: 4 } few && few.All(m => m.Number is 0 or 1)) copy.Items[10] = seed.Items![10];
        // The first of field 10's marks is 1 as drawn and 0 once SAP2000 has saved the opened file again (X4b and X4d of X4a, 2026-12-22): the same link.
        if (copy.Items![10].Items is [{ Number: 0 or 1 }, ..] marks && seed.Items![10].Items is [var mark, ..]) marks[0] = mark;
        // The link a drawn foundation made keeps a 2 and the foundation's place at the end (sap2000-objects part 3 02-04); SAP2000's
        // export shows it as any other link.
        if (copy.Items[^1] is { Kind: RecordLayouts.Kind.Raw, Bytes.Length: 53 } tail && BitConverter.ToInt32(tail.Bytes, FoundationOfLink - 4) == 2) tail.Bytes.AsSpan(FoundationOfLink - 4).Clear();
        // The analysis leaves each link its number there, 1, 2, 3, ... (CK-run of CK-all, 2026-12-31; J3 of refusals-sap, 2027-01-01): the same link,
        // and no reason to leave it out of the tables. Only the 1 was known before, so a model that had run lost its second link and the rest.
        if (copy.Items[^1] is { Kind: RecordLayouts.Kind.Raw, Bytes.Length: 53 } run) run.Bytes.AsSpan(LinkAnalysed, 4).Clear();
        // SAP2000 up to 26.2 writes format 2, without the last 8 bytes.
        if (format == 2 && copy.Items![^1] is { Kind: RecordLayouts.Kind.Raw, Bytes.Length: 53 } older)
        {
            var bytes = (byte[])older.Bytes.Clone();
            seed.Items![^1].Bytes.AsSpan(45).CopyTo(bytes.AsSpan(45));
            copy.Items[^1] = new Value { Kind = older.Kind, Name = older.Name, Bytes = bytes };
            copy = new Value { Kind = copy.Kind, Name = copy.Name, Class = copy.Class, Format = 3, Items = copy.Items };
        }
        using var a = new MemoryStream();
        using var b = new MemoryStream();
        RecordReader.Write(copy, a);
        RecordReader.Write(seed, b);
        return a.ToArray().AsSpan().SequenceEqual(b.ToArray());
    }

    static Value RecordReaderSeed() => (seedLayouts ??= RecordLayouts.Shipped("SAP2000")).ReadRecord(Convert.FromHexString(LinkRecordP19a), ProvenVersion);
    static RecordLayouts? seedLayouts;
}
