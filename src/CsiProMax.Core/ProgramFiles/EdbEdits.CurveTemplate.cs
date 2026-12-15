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
}
