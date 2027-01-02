using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Link objects (Draw > Draw Links) written into the .EDB as ETABS 23.2 saved them tonight (2026-12-14, Ahmed's PC,
/// pc-captures/tonight/results): E1 drew CPM-K1 by coordinates (1000,2000,6000)-(4000,2000,6000) with Link1; E2 drew
/// CPM-K3 from Story1 to Story2 at 30 degrees and CPM-K4, and gave CPM-K1 property CPM-LNK2 and angle 45; E3 deleted
/// CPM-K4. A link is three records:
/// - its bay in section 3's sixth list (a LineBay labelled N1, N2...: the lowest free N, flags 1 1, its two plan points
///   and the stories between its ends, as a brace's);
/// - two joints like a frame's, each listing it as connected object type 7;
/// - its Link record in section 4's fourth list: its name, its bay, the story of its J end, the joints, the property's
///   place, the length, the angle and the local axes by rows (axis 3 = axis 1 x Z, axis 2 = axis 3 x axis 1, then turned
///   by the angle about axis 1; ETABS keeps the -0 of an unturned axis 2), and a last number 5 for a level link and 2 for
///   a sloped one (the frame kinds of a beam and a brace).
/// Deleting the last link (E3) takes its record, its bay and the joints and plan points nothing else uses. What no save
/// shows is refused: a one-joint link.
/// </summary>
public sealed partial class EdbEdits
{
    public const int LinkList = 3, LinkBayList = 5, LinkObject = 7;
    public const int KName = 0, KBay = 1, KStory = 2, KJoints = 5, KProperty = 6, KLength = 8, KAngle = 13, KAxes = 17, KKind = 19;

    /// <summary>The place of the link bays in section 3, or -1 when the file has no such list (its last three lists are
    /// the area bays, so an ETABS file has nine).</summary>
    int LinkBaysAt => Model.Section(BaysSection).Items is { Count: > LinkBayList + 3 } lists && !lists[LinkBayList].Absent ? LinkBayList : -1; // ETABS 20 and 21 have no list of them

    List<Value> LinkObjects()
    {
        var items = Model.Section(ObjectsSection).Items;
        if (items is null || items.Count <= LinkList || items[LinkList].Kind is not (Kind.List or Kind.ListNoFlag))
            throw new InvalidDataException($"Section {ObjectsSection} has no list of links where the program keeps it.");
        return items[LinkList].Items ??= [];
    }

    /// <summary>The joint numbers the links and the strain gauges stand on, numbered as a frame's.</summary>
    List<Value> LinkJoints() => [.. JointsOfLinks(), .. GaugeJoints()];

    List<Value> JointsOfLinks() =>
        Model.Section(ObjectsSection).Items is { Count: > LinkList } items && items[LinkList].Items is { } links
            ? links.Where(k => k.Items is { Count: > KJoints }).SelectMany(k => k.Items![KJoints].Items ?? []).Where(v => v.Number > 0).ToList()
            : [];

    int LinkPropertyNumber(string property)
    {
        var props = Model.Section(PropertiesSection).Field("Links")?.Items ?? [];
        var at = props.FindIndex(p => p.Field("Name")?.Text == property);
        if (at < 0) throw new InvalidDataException($"The file has no link property {property}.");
        return at + 1;
    }

    /// <summary>A two-joint link from joint <paramref name="jointI"/> to <paramref name="jointJ"/> (unique names).</summary>
    public void AddLink(string name, string jointI, string jointJ, string property, double angle)
    {
        var links = LinkObjects();
        if (links.Any(k => k.Items?[KName].Text == name)) throw Refused($"a second link named {name}");
        var joints = List(ObjectsSection, JointList, "joints");
        var a = Find(joints, JName, jointI, "joint", "Joint", 8);
        var b = Find(joints, JName, jointJ, "joint", "Joint", 8);
        if (a == b) throw Refused("a link from a joint to itself (a one-joint link: no save shows one)");
        var (fa, fb) = (a.Items!, b.Items!);
        double dx = fb[JX].Double - fa[JX].Double, dy = fb[JY].Double - fa[JY].Double, dz = fb[JZ].Double - fa[JZ].Double;
        var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        // An upright link (F1 of 2026-12-14: CPM-K6 from Story1 to Story2 on one plan point) is ETABS's kind 1 with axis 1
        // along it, axis 2 along X and axis 3 = axis 1 x axis 2 (G08b: drawn downwards, axis 3 along -Y; G08c: turned by
        // 30 about axis 1 as a sloped link is).
        var upright = Math.Sqrt(dx * dx + dy * dy) <= 1e-9 * Math.Max(1, length);
        if (upright && dz == 0) throw Refused($"a link {name} of no length");
        // The bay counts the stories the I end is below the J end (K3: Story1 to Story2, 1) and the link keeps the story
        // of its upper end: an upright link drawn downwards (G08b: Story2 to Story1) has 0 and its I end's story. A
        // sloped link drawn downwards is the same (K01 of refused-5, 2027-01-01).
        var delta = Math.Max(0, fa[JStory].Number - fb[JStory].Number);

        if (LinkBaysAt < 0) throw Refused("a link in a file with no list of link bays");
        // A joint with nothing on it yet (one this save adds) gets its lists of connected objects as a brace's joint does,
        // and is no longer a user joint (E2: CPM-K3's and CPM-K4's new joints, connected 1, user 0).
        foreach (var joint in new[] { a, b })
            if (Connections(joint).Types.Items is null)
            {
                var like = joints.Concat(ShapesList(ObjectsSection, JointList)).Select(Connections).FirstOrDefault(c => c.Types.Items is { Count: > 0 } && c.Numbers.Items is { Count: > 0 });
                if (like.Types is null) throw NoTemplate("a joint with something connected");
                var (types, numbers) = Connections(joint);
                types.Items = []; numbers.Items = [];
                lonely.Add((joint, like.Types.Items![0], like.Numbers.Items![0]));
                joint.Items![JUserJoint].Number = 0;
                // The first of field 20's flags is 1 on every joint of the top story in E2 (CPM-K4's two new joints and
                // CPM-K3's top one) and 0 on the others (CPM-K3's joint on Story1).
                if (joint.Items[20].Items is not { Count: > 0 } flags) throw NoTemplate("a joint's flags");
                flags[0].Number = joint.Items[JStory].Number == 1 ? 1 : 0;
                // The other flags but the second are 0 on a link's new joint, whatever joint it copied (G08b and G08c: the
                // Story1 joint copied one with a column, whose flags 2 to 9 are 1).
                for (var k = 2; k < flags.Count; k++) flags[k].Number = 0;
            }
        var bays = Model.Section(BaysSection).Items![LinkBayList];
        bays.Items ??= [];
        var bay = Blank("LineBay", 1);
        var bf = bay.Items!;
        SetText(bf[0], Guid.NewGuid().ToString("D"));
        SetText(bf[1], NextLabel(bays.Items, "N"));
        bf[2].Number = 1;
        bay.Field("Selected")!.Number = 1;
        bay.Field("PointI")!.Number = fa[JNumber].Number;
        bay.Field("PointJ")!.Number = fb[JNumber].Number;
        bay.Field("JStoryDelta")!.Number = delta;
        var beamBay = List(BaysSection, BeamBayList, "beam bays").Concat(ShapesList(BaysSection, BeamBayList)).FirstOrDefault(x => Is(x, "LineBay", 1)) ?? throw NoTemplate("a beam bay's straight curve");
        bf[^1] = Fresh(beamBay.Items![^1]);
        bays.Items.Add(bay);

        var link = Blank("Link", 3);
        var f = link.Items!;
        SetText(f[KName], name);
        f[KBay].Number = bays.Items.Count;
        f[KStory].Number = Math.Min(fa[JStory].Number, fb[JStory].Number);
        f[3].Number = 1;
        SetText(f[4], Guid.NewGuid().ToString("D"));
        f[KJoints].Items = [Int(joints.IndexOf(a) + 1), Int(joints.IndexOf(b) + 1), Int(0)];
        f[KProperty].Number = LinkPropertyNumber(property);
        SetDouble(f[KLength], length);
        f[9].Number = 1;
        f[11].Items = Enumerable.Range(0, 10).Select(_ => new Value { Kind = Kind.Byte, Number = 1 }).ToList();
        f[12].Items = Enumerable.Range(0, 10).Select(i => new Value { Kind = Kind.Byte, Number = i < 2 ? 1 : 0 }).ToList();
        f[15] = Named(Blank("VectorSpecification", 1), f[15].Name);
        f[16] = Named(Blank("VectorSpecification", 1), f[16].Name);
        f[KKind].Number = upright ? 1 : Math.Abs(dz) <= 1e-9 * Math.Max(1, length) ? BeamKind : 2;
        SetAxes(f, dx / length, dy / length, dz / length, angle);
        links.Add(link);
        Connect(a, LinkObject, links.Count);
        Connect(b, LinkObject, links.Count);
        Changed();
    }

    /// <summary>The local axes table and the angle: axis 3 = axis 1 x Z, axis 2 = axis 3 x axis 1, turned by the angle
    /// about axis 1 when it is not 0 (E2: CPM-K1 at 45 and CPM-K3 at 30, to the last digit).</summary>
    void SetAxes(List<Value> f, double x1, double y1, double z1, double angle)
    {
        var axes = f[KAxes];
        axes.Rows = 3; axes.Columns = 3;
        axes.Items = LineAxes(x1, y1, z1, angle).Select(Dbl).ToList();
        SetDouble(f[KAngle], angle);
    }

    /// <summary>The nine numbers of a line's local axes table, by rows.</summary>
    static double[] LineAxes(double x1, double y1, double z1, double angle)
    {
        // axis 1 x Z; an upright link's axis 2 is X and axis 3 is axis 1 x X: Y going up (F1: CPM-K6's table 0 1 0 / 0 0 1 /
        // 1 0 0), -Y going down (G08b: CPM-K8B)
        double cx = y1 * 1 - z1 * 0, cy = z1 * 0 - x1 * 1, cz = x1 * 0 - y1 * 0;
        var n = Math.Sqrt(cx * cx + cy * cy + cz * cz);
        var up = n < 1e-9;
        double[] e3 = up ? [0, z1 > 0 ? 1 : -1, 0] : [cx / n, cy / n, cz / n];
        double[] e2 = up ? [1, 0, 0] : [e3[1] * z1 - e3[2] * y1, e3[2] * x1 - e3[0] * z1, e3[0] * y1 - e3[1] * x1];
        if (angle != 0)
        {
            var r = angle * Math.PI / 180;
            double c = Math.Cos(r), s = Math.Sin(r);
            double[] t2 = [c * e2[0] + s * e3[0], c * e2[1] + s * e3[1], c * e2[2] + s * e3[2]];
            double[] t3 = [-s * e2[0] + c * e3[0], -s * e2[1] + c * e3[1], -s * e2[2] + c * e3[2]];
            (e2, e3) = (t2, t3);
        }
        double[] e1 = [x1, y1, z1];
        return Enumerable.Range(0, 9).Select(k => (k % 3) switch { 0 => e1[k / 3], 1 => e2[k / 3], _ => e3[k / 3] }).ToArray();
    }

    /// <summary>A link's property and angle (E2: CPM-K1 to CPM-LNK2 at 45).</summary>
/// <summary>Edit > Edit Links > Reverse Link Connectivity, as ETABS 23.2 Ultimate saved F2 from F1 (2026-12-14, CPM-K5 at
    /// 30 degrees): the two joints swap and axes 1 and 2 turn round (their entries negated, zeros left as they are), axis 3
    /// and everything else (bay, angle, property) kept.</summary>
    public void ReverseLink(string name)
    {
        var link = LinkObjects().FirstOrDefault(k => k.Items?[KName].Text == name) ?? throw new InvalidDataException($"The file has no link {name}.");
        var f = link.Items!;
        var ends = f[KJoints].Items!;
        if (ends.Count < 2 || ends[0].Number == ends[1].Number) throw Refused($"reversing link {name}, which has no two joints");
        (ends[0].Number, ends[1].Number) = (ends[1].Number, ends[0].Number);
        var axes = f.Find(v => v.Name == "Axes") ?? throw NoTemplate("a link's local axes");
        if (axes.Items is not { Count: 9 } t) throw NoTemplate("a link's 3 x 3 local axes");
        for (var i = 0; i < 6; i++) if (t[i].Double != 0) SetDouble(t[i], -t[i].Double);
        Changed();
    }

    /// <summary>Gives links other unique names, as their Information form does: the record's name alone (a link's label
    /// reads N.A.), all at once, so two links may swap theirs.</summary>
    public void NameLinks(IReadOnlyDictionary<string, string> names)
    {
        var links = LinkObjects();
        var found = names.Select(n => (Link: links.FirstOrDefault(k => k.Items?[KName].Text == n.Key) ?? throw new InvalidDataException($"The file has no link {n.Key}."), n.Value)).ToList();
        foreach (var (link, name) in found) SetText(link.Items![KName], name);
        if (links.GroupBy(k => k.Items![KName].Text, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice) throw Refused($"unique name {twice.Key} on two links");
        Changed();
    }

    public void SetLinkAssign(string name, string property, double angle)
    {
        var link = LinkObjects().FirstOrDefault(k => k.Items?[KName].Text == name) ?? throw new InvalidDataException($"The file has no link {name}.");
        var f = link.Items!;
        f[KProperty].Number = LinkPropertyNumber(property);
        var joints = List(ObjectsSection, JointList, "joints");
        var ends = f[KJoints].Items!;
        var (a, b) = (joints[(int)ends[0].Number - 1].Items!, joints[(int)ends[1].Number - 1].Items!);
        double dx = b[JX].Double - a[JX].Double, dy = b[JY].Double - a[JY].Double, dz = b[JZ].Double - a[JZ].Double;
        var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        SetAxes(f, dx / length, dy / length, dz / length, angle);
        Changed();
    }

    /// <summary>Deletes a link (E3: CPM-K4, the last; K02 and K03 of refused-5: one before others): its record, its bay, and its joints and plan points when
    /// nothing else uses them.</summary>
    public void DeleteLink(string name)
    {
        var links = LinkObjects();
        var at = links.FindIndex(k => k.Items?[KName].Text == name);
        if (at < 0) throw new InvalidDataException($"The file has no link {name}.");
        var f = links[at].Items!;
        var bays = Model.Section(BaysSection).Items![LinkBayList];
        var bay = (int)f[KBay].Number;
        if (bay < 1 || bay > bays.Items!.Count) throw Refused($"deleting link {name}, whose bay {bay} the file does not have");
        var listed = ListedNumber(links[at], at + 1);
        KeepListedNumbers(links, at + 1);
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
        var ends = f[KJoints].Items!.Select(v => (int)v.Number).Where(n => n > 0).Distinct().ToList();
        links.RemoveAt(at);
        // The links after it move up one, and their bays with them, as beams do (K02 and K03 of refused-5: the first and the fourth deleted).
        if (!links.Any(k => k.Items![KBay].Number == bay))
        {
            bays.Items.RemoveAt(bay - 1);
            foreach (var k in links) if (k.Items![KBay].Number > bay) k.Items[KBay].Number--;
        }
        if (bays.Items.Count == 0) bays.Items = null;
        if (links.Count == 0) Model.Section(ObjectsSection).Items![LinkList].Items = null;
        var used = frames.SelectMany(o => o.Items![FJoints].Items ?? []).Concat(shells.SelectMany(s => s.Items![SJoints].Items ?? [])).Concat(StripJoints()).Concat(LinkJoints())
            .Select(v => (int)v.Number).ToHashSet();
        var orphans = ends.Where(e => !used.Contains(e)).ToList();
        foreach (var end in ends.Where(e => !orphans.Contains(e))) DisconnectIfListed(joints[end - 1], LinkObject, listed);
        foreach (var joint in orphans.OrderByDescending(n => n)) RemoveJoint(joint, joints, frames, shells, groups);
        DropOrphanPoints(joints);
        Changed();
    }
}
