namespace CsiProMax.ProgramFiles;

/// <summary>The plastic neutral axis as ETABS 23.2 finds it, found from 330 sections made in ETABS (SWEEP5 and SWEEP6,
/// 2026-12-22; Ahmed the same day: steel I, angle, pipe and trapezoid sections must match ETABS exactly).</summary>
public sealed partial class EdbEdits
{
    /// <summary>
    /// The height of the plastic neutral axis above the section's bottom. ETABS does not solve for it: it searches from the
    /// centroid until the areas above and below agree to 1 part in 10,000, and keeps the value it stopped at, so the exact
    /// axis is up to 0.013 mm away from ETABS's. The search: with g(y) = area above / area below - 1, stop when |g| is under
    /// 1e-4; the first step is centroid x half the area / area below the centroid, kept under 0.95 of the depth; each later
    /// step is the secant through the last two, and one that leaves the section goes half way from the last point to the
    /// side it left by.
    /// </summary>
    /// <param name="below">The area below a height, 0 at the bottom.</param>
    public static double PlasticAxis(Func<double, double> below, double area, double depth, double centroid)
    {
        const double tolerance = 1e-4;
        double Difference(double y) { var b = below(Math.Min(y, depth)); return (area - b) / b - 1; }
        double last = centroid, gLast = Difference(last);
        if (Math.Abs(gLast) < tolerance) return last;
        var next = Math.Min(last * (area / 2) / below(last), 0.95 * depth);
        for (var step = 0; step < 200; step++)
        {
            if (step > 0 && next <= 0) next = last / 2;
            if (step > 0 && next >= depth) next = (last + depth) / 2;
            var g = Difference(next);
            if (Math.Abs(g) < tolerance) return next;
            (last, gLast, next) = (next, g, next - g * (next - last) / (g - gLast));
        }
        // It goes round and round where the area jumps beside a stretch with none (two unlike chords of a joist, NPZ16): halved to the height itself.
        var (low, high) = (0.0, depth);
        for (var k = 0; k < 100; k++) if (below((low + high) / 2) < area / 2) low = (low + high) / 2; else high = (low + high) / 2;
        return (low + high) / 2;
    }
}
