using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Null lines (Draw > Draw Null Lines) written into ETABS 23.2's own file, as ETABS saved R26 on Ahmed's run
/// copy (FrameObj.AddByCoord with section "None", 2026-12-05).</summary>
public sealed partial class EdbEdits
{
    const int NullLineBayList = 4, NullLineKind2 = 4;

    /// <summary>Adds a null line between two joints on one level: a bay in section 3's fourth line list (labels L1, L2
    /// ...), and a frame after the last, copied from a plain beam, with no section and Kind2 4.</summary>
    /// <returns>The frame's name.</returns>
    public string AddNullLine(string jointI, string jointJ, string? name = null)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var i = Find(joints, JName, jointI, "joint", "Joint", 8);
        var j = Find(joints, JName, jointJ, "joint", "Joint", 8);
        if (i == j) throw Refused("a null line from a joint to itself");
        var (fi, fj) = (i.Items!, j.Items!);
        if (fi[JStory].Number != fj[JStory].Number || fi[JZ].Double != fj[JZ].Double)
            throw Refused("a null line between two levels; R26 proved one on a level");
        foreach (var joint in new[] { i, j })
            if (Connections(joint).Types.Items is null)
            {
                var like = joints.Select(Connections).FirstOrDefault(c => c.Types.Items is { Count: > 0 } && c.Numbers.Items is { Count: > 0 });
                if (like.Types is null) throw NoTemplate("a joint with something connected");
                var (types, numbers) = Connections(joint);
                types.Items = []; numbers.Items = [];
                lonely.Add((joint, like.Types.Items![0], like.Numbers.Items![0]));
                joint.Items![JUserJoint].Number = 0;
            }
        name ??= NextNumber(frames, FName);
        Unique(frames, FName, name, "frame");

        var template = frames.LastOrDefault(f => Is(f, "Frame", 17) && f.Field("Kind2")!.Number == NullLineKind2) ?? FrameTemplate(frames, 0);
        int pi = (int)fi[JNumber].Number, pj = (int)fj[JNumber].Number;
        // R00 has no null line yet: its list is empty (no items), so it starts here.
        var lists = Model.Section(BaysSection).Items;
        if (lists is null || lists.Count <= NullLineBayList || lists[NullLineBayList].Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("the null line bay list");
        var bays = lists[NullLineBayList].Items ??= [];
        var bay = bays.FindIndex(b => b.Items![4].Number == pi && b.Items[5].Number == pj && b.Items[6].Number == 0) + 1;
        if (bay == 0)
        {
            var bayTemplate = bays.LastOrDefault(b => Is(b, "LineBay", 1)) ?? Bays().LastOrDefault(b => Is(b, "LineBay", 1) && b.Items![6].Number == 0) ?? throw NoTemplate("a beam bay");
            var newBay = Fresh(bayTemplate);
            SetText(newBay.Items![1], BayLabel(bays, "L"));
            newBay.Items[4].Number = pi;
            newBay.Items[5].Number = pj;
            newBay.Items[6].Number = 0;
            if (newBay.Field("Selected") is { } selected) selected.Number = 1;
            bays.Add(newBay);
            bay = bays.Count;
        }

        var frame = Fresh(template);
        var f = frame.Items!;
        foreach (var k in new[] { FModifier, FOffset, FRebarRatio }) if (f[k].Class is not null) f[k] = new Value { Kind = f[k].Kind, Name = f[k].Name };
        foreach (var k in new[] { FPointLoads, FLoads, FLoads2 }) f[k].Items = null;
        SetText(f[FName], name);
        f[FBay].Number = bay;
        f[FStory].Number = fi[JStory].Number;
        SetInts(f[FJoints], joints.IndexOf(i) + 1, joints.IndexOf(j) + 1);
        double xi = fi[JX].Double, yi = fi[JY].Double, zi = fi[JZ].Double, xj = fj[JX].Double, yj = fj[JY].Double, zj = fj[JZ].Double;
        StraightCurve(f[FCurve], xi, yi, zi, xj, yj, zj);
        var length = Math.Sqrt((xj - xi) * (xj - xi) + (yj - yi) * (yj - yi) + (zj - zi) * (zj - zi));
        SetDouble(f[FLength], length);
        SetDouble(f[FAngle], 0);
        BeamAxes(f[FAxes], (xj - xi) / length, (yj - yi) / length);
        f[FSection].Number = 0;
        frame.Field("Kind2")!.Number = NullLineKind2;
        // R26: field 11 is 7, no insertion offsets (fields 31-46, the bytes of the I and J offsets), cardinal point 10.
        f[11].Number = 7;
        for (var k = 31; k <= 46; k++) f[k].Number = 0;
        frame.Field("CardinalPoint")!.Number = 10;
        if (f[FAutoMesh].Items?[11].Items?.ElementAtOrDefault(3)?.Field("Section") is { } meshSection) meshSection.Number = 0;
        if (f[FStationsByLength].Number == 1)
            f[FStations].Number = Math.Max((long)Math.Ceiling(length / f[FMaxStation].Double) + 2, f[FMinStations].Number);
        foreach (var k in new[] { 15, 128 }) Zero(f[k]);
        foreach (var n in new[] { "One", "Number" }) if (frame.Field(n) is { } v) Zero(v);
        frames.Add(frame);
        Connect(i, FrameObject, frames.Count);
        Connect(j, FrameObject, frames.Count);
        Changed();
        return name;
    }

    /// <summary>Sets a null line's slab line release, as ETABS saved R27 (table "Area Assignments - Slab Line Releases",
    /// shear and moment on the left, 2026-12-05): fields 129 and 130 each [left, right], 1 released. R27 released shear and
    /// moment together, so which of the two fields is shear is not proven: a side with only one of them is refused.</summary>
    public void SetSlabLineRelease(string frame, bool shearLeft, bool momentLeft, bool shearRight, bool momentRight)
    {
        var frames = List(ObjectsSection, FrameList, "frames");
        var f = Find(frames, FName, frame, "frame", "Frame", 17);
        if (f.Field("Kind2")!.Number != NullLineKind2) throw Refused($"a slab line release on frame {frame}, which is not a null line (R27 proved one on a null line)");
        if (shearLeft != momentLeft || shearRight != momentRight)
            throw Refused("a slab line release of shear without moment (or moment without shear) on one side; R27 released both, so which field is shear is not proven yet");
        if (f.Items![129].Items is not { Count: 2 } a || f.Items[130].Items is not { Count: 2 } b) throw NoTemplate("a frame's slab line release fields");
        a[0].Number = shearLeft ? 1 : 0; a[1].Number = shearRight ? 1 : 0;
        b[0].Number = momentLeft ? 1 : 0; b[1].Number = momentRight ? 1 : 0;
        Changed();
    }
}
