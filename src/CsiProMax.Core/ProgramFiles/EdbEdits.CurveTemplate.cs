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
        if (c[4].Items is not { Count: >= 2 } || c[5].Items is not { Count: >= 2 } || c[6].Items is not { Count: >= 2 }) return;
        // A frame ETABS straightened keeps type 0 with its count and points (W19: 3, I J J), so a copy is cut to two.
        if (c[0].Number == 0 && c[3].Number == 2 && c[4].Items!.Count == 2 && c[5].Items!.Count == 2 && c[6].Items!.Count == 2) return;
        c[0].Number = 0;
        c[1].Number = 0;
        c[2].Number = 0;
        c[3].Number = 2;
        for (var axis = 4; axis <= 6; axis++) c[axis].Items!.RemoveRange(2, c[axis].Items!.Count - 2);
    }

    /// <summary>A curved frame made straight again (Edit > Edit Frames > Curve, Straight Line), as ETABS 23.2 Plus saved
    /// FINALSAVES2 W19 (2026-12-17: B1, a Circular Curve through (3000, 1000), back to Straight): type 0, the point count
    /// and the X, Y and Z lists as they were, every point after I now the J end ([0, 6000, 3000] -> [0, 6000, 6000]).
    /// The J end is where the curve kept it (a circular arc second, the others last); a spline's tension goes to 0.</summary>
    public void SetFrameStraight(string frame)
    {
        var f = Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", FrameFormat).Items!;
        var curve = f[FCurve];
        Straighten(curve, $"frame {frame}");
        Changed();
    }

    /// <summary>A floor's or wall's curved edge made straight again, its record as a frame's (2027-01-02; no save of the program's own shows one).</summary>
    public void SetAreaEdgeStraight(string area, int edge)
    {
        var f = FindArea(area).Items!;
        if (f[SCurves].Items is not { } edges || edge < 1 || edge > Math.Min(edges.Count, f[SNumPoints].Number)) throw Refused($"edge {edge} of area {area}");
        Straighten(edges[edge - 1], $"edge {edge} of area {area}");
        NotProven($"edge {edge} of area {area} made straight again");
        Changed();
    }

    static void Straighten(Value curve, string what)
    {
        if (!Is(curve, "CurveData", 1) || curve.Items![0].Number is not (1 or 2 or 3 or 4)) throw Refused($"straightening {what}, which holds no curve the Engine knows");
        var c = curve.Items!;
        int n = c[4].Items!.Count, last = c[0].Number == 1 ? 1 : n - 1;
        if (n < 3 || c[5].Items!.Count != n || c[6].Items!.Count != n) throw Refused($"straightening {what}: its curve's points");
        for (var axis = 4; axis <= 6; axis++)
        {
            var list = c[axis].Items!;
            var end = list[last].Clone();
            for (var k = 1; k < n; k++) list[k] = end.Clone();
        }
        c[0].Number = 0;
        PutTension(curve, 0);
    }
}
