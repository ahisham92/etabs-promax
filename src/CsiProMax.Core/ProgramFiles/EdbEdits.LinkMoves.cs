using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// One end of a link moved in plan, as ETABS 23.2 Ultimate saved G08a from F1 (Ahmed's PC, 2026-12-14: CPM-K5's J joint
/// alone selected, Edit > Move by +1000 in X). The joint keeps its place, name and everything else; it stands on a new
/// plan point added after the last (named as the program names one, "22" there), with its X and Y (fields 7, 8 and 10,
/// 11) the new place; its old plan point goes when nothing else stands on it (point 15, the later ones moving up one);
/// the link's length and local axes are worked out again; the link's bay is left as it was (G08a: unchanged). Proven
/// only for a joint nothing but this link stands on, moved to a plan place no point holds yet, on its own level.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Moves end <paramref name="end"/> (0 the I end, 1 the J end) of link <paramref name="name"/> to (x, y)
    /// on the same story.</summary>
    public void MoveLinkEnd(string name, int end, double x, double y)
    {
        var links = LinkObjects();
        var at = links.FindIndex(k => k.Items?[KName].Text == name);
        if (at < 0) throw new InvalidDataException($"The file has no link {name}.");
        var f = links[at].Items!;
        var ends = f[KJoints].Items!;
        if (end is not (0 or 1) || ends.Count < 2) throw Refused($"moving an end of link {name}, which has no two joints");
        var number = (int)ends[end].Number;
        if (number == ends[1 - end].Number) throw Refused($"moving an end of link {name}, whose two ends are one joint");
        var joints = List(ObjectsSection, JointList, "joints");
        var joint = joints[number - 1];
        var jf = joint.Items!;
        // Nothing else stands on the joint: no frame, area, strip or other link (G08a: CPM-K5's J joint alone).
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        var others = frames.SelectMany(o => o.Items![FJoints].Items ?? []).Concat(shells.SelectMany(s => s.Items![SJoints].Items ?? [])).Concat(StripJoints())
            .Concat(links.Where((_, i) => i != at).SelectMany(k => k.Items is { Count: > KJoints } kf ? kf[KJoints].Items ?? [] : []));
        if (others.Any(v => v.Number == number))
            throw Refused($"moving an end of link {name} whose joint {jf[JName].Text} other objects stand on; the save G08a moved a joint only the link has");
        var (types, _) = Connections(joint);
        if (types.Items is { } listed && listed.Any(t => t.Number != LinkObject))
            throw Refused($"moving an end of link {name} whose joint {jf[JName].Text} lists other objects");
        var points = List(BaysSection, PointNameList, "plan points");
        var dz = points[(int)jf[JNumber].Number - 1].Field("DZ")!.Double;
        if (dz != 0) throw Refused($"moving an end of link {name} whose joint is below its story; no save shows it");
        if (PointAt(points, x, y) is not null) throw Refused($"moving an end of link {name} onto a plan point the model has; the save G08a moved one to a new place");

        var old = (int)jf[JNumber].Number;
        var point = AppendPoint(points, x, y, PointName(points));
        jf[JNumber].Number = point;
        foreach (var (i, v) in new[] { (JX, x), (JY, y), (JX2, x), (JY2, y) }) SetDouble(jf[i], v);
        if (joints.All(j => j.Items![JNumber].Number != old)) orphanPoints.Add(old);
        DropOrphanPoints(joints);

        var (a, b) = (joints[(int)ends[0].Number - 1].Items!, joints[(int)ends[1].Number - 1].Items!);
        double dx = b[JX].Double - a[JX].Double, dy = b[JY].Double - a[JY].Double, dzz = b[JZ].Double - a[JZ].Double;
        var length = Math.Sqrt(dx * dx + dy * dy + dzz * dzz);
        if (length <= 0) throw Refused($"moving an end of link {name} onto its other end");
        SetDouble(f[KLength], length);
        var upright = Math.Sqrt(dx * dx + dy * dy) <= 1e-9 * Math.Max(1, length);
        f[KKind].Number = upright ? 1 : Math.Abs(dzz) <= 1e-9 * Math.Max(1, length) ? BeamKind : 2;
        SetAxes(f, dx / length, dy / length, dzz / length, f[KAngle].Double);
        Changed();
    }
}
