using System.Globalization;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>A spline's tension and a wall's curved edges in the save plan (FINALSAVES2 W17 and W18, ETABS 23.2 Plus,
/// 2026-12-17). The records are EdbEdits.CurveTension's and SetAreaEdgeCurve's.</summary>
public static partial class EdbSave
{
    /// <summary>The tension a spline's TENSION word gives (W17: 0.5), or null when it has none or not a number.</summary>
    static double? SplineTension(CurveData c) =>
        c.Extra is ["TENSION", var t] && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

    /// <summary>A wall's bottom (edge 1) or top (edge 3) made a circular arc (Modify/Show Wall Curve Type), as W18 kept W1:
    /// the edge's CurveData type 1 with I, J and the arc's point, each at the edge's level (bottom 3000, top 6000, the top
    /// J to I); nothing else in the wall changes. Only a circular wall curve is seen in a save, so the other types are named.</summary>
    static bool WritableWallCurve(StructuralModel now, CurveData c)
    {
        if (c.Edge is not (1 or 3)) return false;
        if (Physical.Areas(now).FirstOrDefault(a => a.Label == c.Label && a.Story == c.Story) is not { Kind: AreaKind.Wall, Corners.Count: 4 } w) return false;
        var (i, j) = (w.Corners[c.Edge - 1], w.Corners[c.Edge % 4]);
        static bool At(double[] p, Xyz q) => Math.Abs(p[0] - q.X) <= 1e-6 && Math.Abs(p[1] - q.Y) <= 1e-6 && Math.Abs(p[2] - q.Z) <= 1e-6;
        return At(c.Points[0], i) && At(c.Type == "Circular Curve" ? c.Points[1] : c.Points[^1], j) && c.Points.All(p => Math.Abs(p[2] - i.Z) <= 1e-6) && Math.Abs(i.Z - j.Z) <= 1e-6;
    }
}
