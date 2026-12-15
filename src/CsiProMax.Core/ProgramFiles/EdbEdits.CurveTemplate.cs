namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>A copied CurveData made straight again before a new object's two ends go in. A template frame or edge
    /// may be one set_curve made curved (the night rerun 2026-12-15: after a circular beam every later new beam or wall
    /// was refused, "nothing to copy for a straight curve with two ends"). Making a curve changes only its type, point
    /// count and the X, Y and Z lists (F1 circular, G06a multilinear, G06b spline, G06c Bezier, G05 floor edge: nothing
    /// else in the record), so the copy goes back to type 0 with the first two points of each list.</summary>
    static void StraightenTemplate(Value curve)
    {
        if (!Is(curve, "CurveData", 1)) return;
        var c = curve.Items!;
        if (c[0].Number == 0 && c[3].Number == 2) return;
        if (c[4].Items is not { Count: >= 2 } || c[5].Items is not { Count: >= 2 } || c[6].Items is not { Count: >= 2 }) return;
        c[0].Number = 0;
        c[3].Number = 2;
        for (var axis = 4; axis <= 6; axis++) c[axis].Items!.RemoveRange(2, c[axis].Items!.Count - 2);
    }

    /// <summary>A curved frame made straight again (Edit > Edit Frames > Curve, Straight Line): its CurveData back to the
    /// record every straight frame holds (type 0, its two ends), the ends kept as the curve held them (a circular arc keeps
    /// I, J then its point; the others I first and J last). The straight record is the one of every frame of ETABS 23.2's
    /// saves; a save of a frame straightened is not there yet (every-option rerun 2026-12-15).</summary>
    public void SetFrameStraight(string frame)
    {
        var f = Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", 17).Items!;
        var curve = f[FCurve];
        if (!Is(curve, "CurveData", 1) || curve.Items![0].Number is not (1 or 2 or 3 or 4)) throw Refused($"straightening frame {frame}, which holds no curve the Engine knows");
        var c = curve.Items!;
        int n = c[4].Items!.Count, last = c[0].Number == 1 ? 1 : n - 1;
        if (n < 3 || c[5].Items!.Count != n || c[6].Items!.Count != n) throw Refused($"straightening frame {frame}: its curve's points");
        for (var axis = 4; axis <= 6; axis++)
        {
            var list = c[axis].Items!;
            var (first, end) = (list[0], list[last]);
            list.Clear(); list.Add(first); list.Add(end);
        }
        c[0].Number = 0;
        c[3].Number = 2;
        Changed();
    }
}
