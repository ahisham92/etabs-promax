using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>A beam's end taken off its joint onto another one (Edit > Reshape, EditFrame.ChangeConnectivity; the Engine's
/// reshape_object and align_joints), as ETABS 23.2 saved it (joint-moves M02 to M03, 2026-12-06).</summary>
public sealed partial class EdbEdits
{
    /// <summary>Puts end <paramref name="end"/> (0 = I, 1 = J) of level beam <paramref name="frame"/> on joint
    /// <paramref name="joint"/>, as ETABS 23.2 saved ChangeConnectivity of beam B1@Story1 from its column's joint to a new
    /// lone point (M03): the frame keeps its place, curve (moved in SAFE's file) and local axes along the same line; its end joint and length
    /// change; the old joint no longer lists it and the new one does; and it moves to a new bay at the end of the beam bay
    /// list, a copy of its old one with the plan point changed, left selected, under the lowest free B label (B13) or
    /// <see cref="NewLabel"/>. The old bay goes when no other frame uses it, as with a reverse (X01), and stays when one does (M03).</summary>
    public void ReconnectFrameEnd(string frame, int end, string joint)
    {
        var (record, bay, bays) = ReconnectTarget(frame);
        var frames = List(ObjectsSection, FrameList, "frames");
        var shared = frames.Any(o => o != record && o.Items![FKind].Number == BeamKind && o.Items[FBay].Number == bay);
        var old = bays[bay - 1];
        var point = SwapEnd(record, end, joint);
        if (!shared)
        {
            bays.RemoveAt(bay - 1);
            foreach (var o in frames) if (o.Items![FKind].Number == BeamKind && o.Items[FBay].Number > bay) o.Items[FBay].Number--;
        }
        var fresh = Fresh(old);
        SetText(fresh.Items![1], BayLabel(bays, "B"));
        fresh.Items[4 + end].Number = point;
        if (fresh.Field("Selected") is { } selected) selected.Number = 1;
        bays.Add(fresh);
        record.Items![FBay].Number = bays.Count;
        Changed();
    }

    /// <summary>Moves end <paramref name="end"/> of a beam bay (a plan line) to another plan point with every beam on it,
    /// each on the joint of <paramref name="jointOn"/>'s story: the Engine keeps the line's label when it reshapes a line all
    /// of whose beams move (reshape_object, align_joints), so the bay keeps its label and place and only its plan point
    /// changes; each beam changes as in <see cref="ReconnectFrameEnd"/> (M03).</summary>
    public void ReconnectBayEnd(IReadOnlyList<(string Frame, string Joint)> beams, int end)
    {
        if (beams.Count == 0) return;
        var (first, bay, bays) = ReconnectTarget(beams[0].Frame);
        var frames = List(ObjectsSection, FrameList, "frames");
        var moving = beams.Select(b => FindFrame(b.Frame)).ToList();
        if (frames.Any(o => !moving.Contains(o) && o.Items![FKind].Number == BeamKind && o.Items[FBay].Number == bay))
            throw Refused($"moving the end of plan line {bays[bay - 1].Items![1].Text} for some of its beams only");
        var point = 0L;
        foreach (var (f, j) in beams)
        {
            var (r, b, _) = ReconnectTarget(f);
            if (b != bay) throw Refused($"moving the ends of beams on different plan lines together ({f})");
            point = SwapEnd(r, end, j);
        }
        bays[bay - 1].Items![4 + end].Number = point;
        Changed();
    }

    (Value Record, int Bay, List<Value> Bays) ReconnectTarget(string frame)
    {
        NotProvenIn227($"the end of beam {frame} moved to another joint");
        var record = FindFrame(frame);
        var f = record.Items!;
        if (f[FKind].Number != BeamKind) throw Refused($"moving an end of frame {frame}, which is not a beam; ETABS's own save (M03) moved a level beam's end");
        if (f[FJoints].Items is not { Count: 2 }) throw NoTemplate("a frame's two joints");
        var bays = Bays();
        var bay = (int)f[FBay].Number;
        if (bay < 1 || bay > bays.Count || !Is(bays[bay - 1], "LineBay", 1)) throw NoTemplate($"beam {frame}'s bay");
        return (record, bay, bays);
    }

    /// <summary>The frame's end on the new joint: lists of connected objects, joint, length, and its local axes when its
    /// direction changes (M03 kept them along the same line). Returns the new joint's plan point.</summary>
    long SwapEnd(Value record, int end, string joint)
    {
        var f = record.Items!;
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var ends = f[FJoints].Items!;
        var to = Find(joints, JName, joint, "joint", "Joint", 8);
        var from = joints[(int)ends[end].Number - 1];
        var other = joints[(int)ends[1 - end].Number - 1];
        if (to == other || to == from) throw Refused($"a beam end moved onto its own joint {joint}");
        var (o, t) = (other.Items!, to.Items!);
        if (o[JZ].Double != t[JZ].Double) throw Refused($"a beam end moved off its level (joint {joint})");
        // The old joint's list may not name the frame by its place any more: a delete leaves the lists as they were, as ETABS
        // left them (R10), so the entry goes only where it is listed.
        var number = frames.IndexOf(record) + 1;
        // A joint with nothing connected yet (a plan point drawn alone, M02) has empty lists: the frame becomes its one entry,
        // typed as the old joint's (M03: 276 [2], 277 [frame number], NumConnected 1).
        var (types, numbers) = Connections(to);
        if (types.Items is null or { Count: 0 } && numbers.Items is null or { Count: 0 } && !lonely.Any(l => l.Joint == to))
        {
            var (ft, fn) = Connections(from);
            if (ft.Items is not { Count: > 0 } || fn.Items is not { Count: > 0 }) throw NoTemplate($"joint {joint}'s connected objects");
            types.Items = [Int(ft.Items[0], FrameObject)];
            numbers.Items = [Int(fn.Items[0], number)];
            t[JConnected].Number = 1;
            DisconnectIfListed(from, FrameObject, number);
        }
        else
        {
            DisconnectIfListed(from, FrameObject, number);
            Connect(to, FrameObject, number);
        }
        ends[end].Number = joints.IndexOf(to) + 1;
        double dx = t[JX].Double - o[JX].Double, dy = t[JY].Double - o[JY].Double;
        if (end == 0) (dx, dy) = (-dx, -dy);
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length == 0) throw Refused($"a beam of length 0 (joint {joint})");
        var axes = f[FAxes].Items!;
        if (Math.Abs(axes[0].Double - dx / length) > 1e-12 || Math.Abs(axes[3].Double - dy / length) > 1e-12) BeamAxes(f[FAxes], dx / length, dy / length);
        SetDouble(f[FLength], length);
        // SAFE's own save of a beam's end moved (safe20-edits5/01, Safe20MovePoint) has the curve on the new joint and its end
        // flags at 0. ETABS 23.2 kept the curve as it was (M03).
        if (IsSafe20 || IsSafe227)
        {
            var (a, b) = end == 0 ? (t, o) : (o, t);
            var curve = f[FCurve];
            StraightCurve(curve, a[JX].Double, a[JY].Double, a[JZ].Double, b[JX].Double, b[JY].Double, b[JZ].Double);
            if (curve.Items![8].Items is { Count: >= 1 } c8) SetDouble(c8[0], 0);
            if (curve.Items[9].Items is { Count: >= 2 } c9) SetDouble(c9[1], 0);
        }
        return t[JNumber].Number;
    }
}
