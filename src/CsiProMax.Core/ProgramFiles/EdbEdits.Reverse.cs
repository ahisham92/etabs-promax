using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Edit > Edit Frames > Reverse Frame Connectivity in ETABS 23.2's own file (request X, 2026-12-06).</summary>
public sealed partial class EdbEdits
{
    /// <summary>Reverses a level beam, as ETABS 23.2 saved EditFrame.ChangeConnectivity(frame, J, I) on Ahmed's run copy
    /// (X01: beam B612 alone on its bay; X02: B1 on LVL 02-TOC, whose bay B1 two other stories use too). The frame keeps
    /// its place in the list, its curve, length, section, loads and the rest; only these change: its two joints swap,
    /// its hinges stay where they are along it (relative distance x to 1 - x), its local axes are worked from J to I (axes 1 and 3 turn round, axis 2 stays up, BeamAxes gives ETABS's numbers
    /// to the last digit with the zeros' signs), its auto mesh record's field 95 goes from 1 to 0, and it moves to a new
    /// bay at the end of the beam bay list, a copy of its old one with the plan points swapped, left selected, under the
    /// lowest free B label (B172 in both saves) or <see cref="NewLabel"/>. The old bay goes when no other frame uses it
    /// (X01: the beams after it moved down one), and stays when one does (X02).</summary>
    /// <param name="seconds">The further frames on the same line (a DXF line imported over the beam), turned with it onto
    /// the same new bay, so that the line stays one. No save of ETABS shows this one.</param>
    public void ReverseFrame(string frame, IReadOnlyList<string>? seconds = null)
    {
        var frames = List(ObjectsSection, FrameList, "frames");
        var record = FindFrame(frame);
        var more = (seconds ?? []).Select(FindFrame).ToList();
        var f = record.Items!;
        var bays = Bays();
        var bay = (int)f[FBay].Number;
        if (bay < 1 || bay > bays.Count || !Is(bays[bay - 1], "LineBay", 1)) throw NoTemplate($"beam {frame}'s bay");
        var old = bays[bay - 1];
        var shared = frames.Any(o => o != record && !more.Contains(o) && OnBeamBays(o) && o.Items![FBay].Number == bay);

        TurnRound(frame, record);
        foreach (var o in more) TurnRound(o.Field("Name")?.Text ?? frame, o);

        // The same beam of another story, reversed before it, has left its bay there: one label for both (B26 of REV1, 2027-01-01).
        var there = NewLabel is { } to ? bays.FindIndex(b => Is(b, "LineBay", 1) && b.Items![1].Text == to && b.Items[4].Number == old.Items![5].Number && b.Items[5].Number == old.Items[4].Number) : -1;
        var mine = there < 0 ? null : bays[there];
        if (!shared)
        {
            bays.RemoveAt(bay - 1);
            foreach (var o in frames) if (OnBeamBays(o) && o.Items![FBay].Number > bay) o.Items[FBay].Number--;
        }
        if (mine is not null)
        {
            NewLabel = null;
            there = bays.IndexOf(mine) + 1;
            f[FBay].Number = there;
            foreach (var o in more) o.Items![FBay].Number = there;
            Changed();
            return;
        }
        var fresh = Fresh(old);
        SetText(fresh.Items![1], BayLabel(bays, "B"));
        (fresh.Items[4].Number, fresh.Items[5].Number) = (old.Items![5].Number, old.Items[4].Number);
        if (fresh.Field("Selected") is { } selected) selected.Number = 1;
        bays.Add(fresh);
        f[FBay].Number = bays.Count;
        foreach (var o in more) o.Items![FBay].Number = bays.Count;
        Changed();
    }

    /// <summary>A frame whose bay number counts in the beam bay list. A null line's record is a beam's too, but its bay is in the
    /// null lines' own list: Model-A's null line 22 on null line 1 was taken for a second beam on plan line B1, so B1 could not be
    /// reversed or reshaped, and a beam bay taken away would have moved the null lines' numbers with the beams' (2026-12-24).</summary>
    static bool OnBeamBays(Value frame) => frame.Items![FKind].Number == BeamKind && frame.Field("Kind2")?.Number != NullLineKind2;

    /// <summary>The frame's own record turned round: joints, axes, hinges and mesh, not its bay.</summary>
    void TurnRound(string frame, Value record)
    {
        var f = record.Items!;
        if (!OnBeamBays(record)) throw Refused($"reversing frame {frame}, which is not a beam; ETABS's own saves (X01, X02) reversed level beams");
        // One turned about its axis keeps its angle, its axes worked out again from the other end (B18 of REV1, 30 degrees, 2027-01-01).
        var angle = f[FAngle].Double;
        if (angle != 0 && !IsEtabsFile) throw Refused($"reversing beam {frame}, turned about its axis; ETABS's own saves (X01, X02) reversed beams at 0");
        if (angle != 0) SetFrameAngle(frame, 0);
        var curve = f[FCurve].Items!;
        var level = curve[6].Items![0].Double == curve[6].Items![1].Double;
        if (!level && !IsEtabsFile) throw Refused($"reversing beam {frame}, which is not level");
        if (f[FJoints].Items is not { Count: 2 } ends) throw NoTemplate("a frame's two joints");
        var axes = f[FAxes].Items;
        if (axes is not { Count: 9 } || level && (axes[6].Double != 0 || axes[8].Double != 0)) throw Refused($"reversing beam {frame}, whose axis 1 is not level");

        (ends[0].Number, ends[1].Number) = (ends[1].Number, ends[0].Number);
        // Axes 1 and 3 as they were, turned round to the last digit (X02: 0.9450865082782979 and ...78 stay apart); axis 2's
        // zeros take the signs BeamAxes gives (X01: -0 to 0).
        if (level)
        {
            var turned = new[] { 0, 2, 3, 5 }.Select(k => -axes[k].Double).ToArray();
            BeamAxes(f[FAxes], turned[0], turned[2]);
            for (var k = 0; k < 4; k++) SetDouble(axes[new[] { 0, 2, 3, 5 }[k]], turned[k]);
        }
        // One between two heights: axis 2 stays up its slope, axes 1 and 3 turn (as D1 of REV1, a brace).
        else foreach (var k in new[] { 0, 2, 3, 5, 6, 8 }) SetDouble(axes[k], 0.0 - axes[k].Double);
        if (angle != 0) SetFrameAngle(frame, angle);
        // A curved one's points run the other way (B24 of REV1, a circular curve: its two ends change places).
        if (curve[0].Number != 0)
            for (var k = 4; k <= 6; k++)
                if (curve[k].Items is { Count: > 2 } points)
                    if (curve[0].Number == 1) (points[0], points[1]) = (points[1], points[0]); else points.Reverse();
        // Its hinges, of any kind, stay where they are along it (as the Engine's reverse keeps them): each one's relative
        // distance (field 2 of the hinge, as AddFrameHinge writes it) becomes 1 - x, and the list runs the other way so it
        // stays in order along the frame.
        // SAFE 20.1's Frame@14 keeps the same Hinge and AutoMesh records 8 fields earlier (136 and 142, by their names in
        // RC-PN's own frames), so a beam reversed there changes the same records (SAFE command test, Ahmed 2026-12-17).
        var (hingeAt, meshAt) = IsSafe20 ? (Safe20FHinge, Safe20FAutoMesh) : (FHinge, FAutoMesh);
        if (f[hingeAt].Field("Hinges") is { Items: { Count: > 0 } held } hinges)
        {
            foreach (var h in held)
            {
                if (h.Items is not { Count: > 2 } p) throw NoTemplate($"beam {frame}'s hinge with its relative distance");
                SetDouble(p[2], 1 - p[2].Double);
            }
            hinges.Items = Enumerable.Reverse(held).ToList();
        }
        if (f[meshAt].Items?.ElementAtOrDefault(11)?.Items?.ElementAtOrDefault(3)?.Items is { Count: > 94 } mesh)
        {
            // The same "to be meshed" flag a new column gets: place 95 in ETABS 23's record, 94 in the older one.
            if (mesh.Count > 95 && mesh[95].Kind == Kind.Byte) mesh[95].Number = 0;
            else if (mesh[94].Number == 256) mesh[94].Number = 0;
        }
    }

    const int Safe20FHinge = 136, Safe20FAutoMesh = 142;
}
