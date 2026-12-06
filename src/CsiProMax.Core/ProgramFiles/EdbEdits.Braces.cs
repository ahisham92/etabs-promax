using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Braces written into ETABS 23.2's own file (every-button test on Ahmed's run copy, 2026-12-05).</summary>
public sealed partial class EdbEdits
{
    const int BraceKind = 2, BraceBayList = 3;

    /// <summary>Adds a brace from a joint on one story level to a joint on the level above, as the run copy's 444 braces
    /// are kept: a brace bay in section 3's third line list (I end one story below), the frame after the last on the
    /// upper story, copied from a brace with nothing assigned, its local axes as ETABS works them for a sloping member
    /// (axis 1 along it, axis 2 in its vertical plane pointing up, axis 3 = 1 x 2: matches the run copy's braces to the
    /// 16th digit), and both joints' connected objects.</summary>
    /// <returns>The frame's name.</returns>
    public string AddBrace(string jointBelow, string jointAbove, string section, string? name = null)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var i = Find(joints, JName, jointBelow, "joint", "Joint", 8);
        var j = Find(joints, JName, jointAbove, "joint", "Joint", 8);
        var (fi, fj) = (i.Items!, j.Items!);
        var stories = Stories();
        // A brace spans one story (I end on the level below), or stays on one story between points below its level (DZ),
        // as the run copy's 8 roof braces D432, D444-D450 do (bay JStoryDelta 0), or spans several stories as one object:
        // the bay's story delta is then the number of stories, as the run copy's columns C3-C8 keep 2 (field test
        // 2026-12-06: a brace from the base to the top drawn by points).
        var delta = fi[JStory].Number - fj[JStory].Number;
        if (delta < 0) throw Refused("a brace whose first joint is above its second");
        double xi = fi[JX].Double, yi = fi[JY].Double, zi = fi[JZ].Double, xj = fj[JX].Double, yj = fj[JY].Double, zj = fj[JZ].Double;
        var h = Math.Sqrt((xj - xi) * (xj - xi) + (yj - yi) * (yj - yi));
        // ETABS makes a vertical member drawn with a brace section a column (R32 on Ahmed's run copy, 2026-12-05).
        // Kept as a column: a column bay labelled C, frame kind column, axis 1 up, 2 along X, 3 along Y, the curve's end
        // flags of a column and the top joint's column mark (R32, D900 from z = 29.7 to 31.2 at (990, 990) on ROOF-TOC).
        var vertical = h == 0;
        if (vertical && zj <= zi) throw Refused("a vertical brace drawn downwards");
        var fresh = new List<Value>();
        foreach (var joint in new[] { i, j })
            if (Connections(joint).Types.Items is null)
            {
                fresh.Add(joint);
                var like = joints.Select(Connections).FirstOrDefault(c => c.Types.Items is { Count: > 0 } && c.Numbers.Items is { Count: > 0 });
                if (like.Types is null) throw NoTemplate("a joint with something connected");
                var (types, numbers) = Connections(joint);
                types.Items = []; numbers.Items = [];
                lonely.Add((joint, like.Types.Items![0], like.Numbers.Items![0]));
                joint.Items![JUserJoint].Number = 0;
            }
        var sectionIndex = SectionIndex(section);
        name ??= NextNumber(frames, FName);
        Unique(frames, FName, name, "frame");

        bool Plain(Value f) => Is(f, "Frame", 17) && f.Items![FKind].Number == BraceKind && f.Items[FModifier].Class is null && f.Items[FOffset].Class is null
            && f.Items[FPointLoads].Items is null && f.Items[FLoads].Items is null && f.Items[FLoads2].Items is null
            && f.Items[FJoints].Items?.Count == 2 && f.Items[FCurve].Class == "CurveData";
        bool Loose(Value f) => Is(f, "Frame", 17) && f.Items![FKind].Number == BraceKind && f.Items[FJoints].Items?.Count == 2 && f.Items[FCurve].Class == "CurveData";
        var template = frames.LastOrDefault(f => Plain(f) && f.Items![FSection].Number == sectionIndex) ?? frames.LastOrDefault(Plain) ?? frames.LastOrDefault(Loose)
            ?? throw NoTemplate("a brace");
        var braceBays = List(BaysSection, vertical ? ColumnBayList : BraceBayList, vertical ? "column bays" : "brace bays");
        int pi = (int)fi[JNumber].Number, pj = (int)fj[JNumber].Number;
        var bay = braceBays.FindIndex(b => Is(b, "LineBay", 1) && b.Items![4].Number == pi && b.Items[5].Number == pj && b.Items[6].Number == delta) + 1;
        if (bay == 0)
        {
            var bayTemplate = braceBays.LastOrDefault(b => Is(b, "LineBay", 1) && b.Items![6].Number == delta) ?? braceBays.LastOrDefault(b => Is(b, "LineBay", 1)) ?? throw NoTemplate("a brace bay");
            var newBay = Fresh(bayTemplate);
            SetText(newBay.Items![1], BayLabel(braceBays, vertical ? "C" : "D"));
            newBay.Items[4].Number = pi;
            newBay.Items[5].Number = pj;
            newBay.Items[6].Number = delta;
            newBay.Field("Selected")!.Number = 1; // ETABS leaves the new bay selected (R23)
            braceBays.Add(newBay);
            bay = braceBays.Count;
        }

        var frame = Fresh(template);
        NoReleaseOrPier(frame);
        var f = frame.Items!;
        // A new brace has no creep/rebar ratio record, 0 in field 128 and no frame numbering yet, as ETABS saved R23
        // (FrameObj.AddByCoord on Ahmed's run copy, 2026-12-05).
        foreach (var k in new[] { FModifier, FOffset, FRebarRatio }) if (f[k].Class is not null) f[k] = new Value { Kind = f[k].Kind, Name = f[k].Name };
        foreach (var k in new[] { FPointLoads, FLoads, FLoads2 }) f[k].Items = null;
        SetText(f[FName], name);
        f[FBay].Number = bay;
        f[FStory].Number = fj[JStory].Number;
        SetInts(f[FJoints], joints.IndexOf(i) + 1, joints.IndexOf(j) + 1);
        StraightCurve(f[FCurve], xi, yi, zi, xj, yj, zj);
        var length = Math.Sqrt(h * h + (zj - zi) * (zj - zi));
        SetDouble(f[FLength], length);
        SetDouble(f[FAngle], 0);
        if (f[FAxes].Items is not { Count: 9 } ax) throw NoTemplate("a brace's local axes");
        var a = new[] { (xj - xi) / length, (yj - yi) / length, (zj - zi) / length };
        var hn = Math.Sqrt(a[0] * a[0] + a[1] * a[1]);
        var b = vertical ? new[] { 1.0, 0, 0 } : new[] { -a[0] * a[2] / hn, -a[1] * a[2] / hn, hn };
        var c = new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        // + 0.0 keeps a zero positive, as ETABS writes it (R23).
        for (var r = 0; r < 3; r++) { SetDouble(ax[3 * r], a[r] + 0.0); SetDouble(ax[3 * r + 1], b[r] + 0.0); SetDouble(ax[3 * r + 2], c[r] + 0.0); }
        if (f[128].Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64) f[128].Number = 0;
        frame.Field("One")!.Number = 0;
        frame.Field("Number")!.Number = 0;
        f[FSection].Number = sectionIndex;
        if (f[FAutoMesh].Items?[11].Items?.ElementAtOrDefault(3)?.Field("Section") is { } meshSection) meshSection.Number = sectionIndex;
        if (f[FStationsByLength].Number == 1)
            f[FStations].Number = Math.Max((long)Math.Ceiling(length / f[FMaxStation].Double) + 2, f[FMinStations].Number);
        if (vertical)
        {
            f[FKind].Number = ColumnKind;
            frame.Field("Kind2")!.Number = 1;
            if (f[127].Items is { Count: > 1 } ends) { ends[0].Number = 1; ends[1].Number = 1; } else throw NoTemplate("a frame's curve end flags");
            if (fj[20].Items is { Count: > 0 } mark) mark[0].Number = 1; else throw NoTemplate("a joint's column mark");
        }
        // A brace ETABS draws onto the top story (story 1) gets the top story's flags: field 127's first, and the first of
        // field 20 on its new top joint as every joint of the top story has (R40, D21 from the base to ROOF-TOC, 2026-12-06:
        // the base joint keeps 0; R23, a brace on a story below the top, has neither).
        else if (fj[JStory].Number == 1)
        {
            if (f[127].Items is { Count: > 0 } ends) ends[0].Number = 1; else throw NoTemplate("a frame's curve end flags");
            if (fresh.Contains(j)) { if (fj[20].Items is { Count: > 0 } mark) mark[0].Number = 1; else throw NoTemplate("a joint's flags"); }
        }
        frames.Add(frame);
        Connect(i, FrameObject, frames.Count);
        Connect(j, FrameObject, frames.Count);
        Changed();
        return name;
    }
}
