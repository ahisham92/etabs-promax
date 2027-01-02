namespace CsiProMax.ProgramFiles;

/// <summary>
/// The shear areas of a section as ETABS 23.2 works them out from its outline, for a steel I, a steel angle and a
/// concrete trapezoid (Ahmed 2026-12-22: "it should be matched"). Found only from the values ETABS gave for about 690
/// sections made in it that day (SWEEP5 to SWEEP9, pc-captures/tonight) and SWEEP2 and SWEEP3 of 2026-12-15 and 16.
/// The section is cut into 100 equal slices across the shear direction. Two slices make a strip: the first moment Q is
/// taken at the strip's middle, the width is the strip's area over its height, and the shear area is
/// I^2 / sum of Q^2 / width x height. What earlier fits missed (up to 5% on As3) is that ETABS cuts the outline into
/// triangles first and adds up the slices of each triangle. In the one slice that holds a triangle's middle corner, when
/// that corner lies on the top side for a cut across the width, or on the left side for a cut across the depth, its pieces
/// overlap: the slice counts slightly more than its true area. The Engine has to count it the same way.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The outline of a steel I, clockwise from the corner ETABS's triangles start at; the axis of symmetry at half the wider flange.</summary>
    public static (double X, double Y)[] IOutline(double d, double b, double tf, double tw, double bottomWidth, double bottomTf)
    {
        double c = Math.Max(b, bottomWidth) / 2, t = b / 2, w = tw / 2, bb = bottomWidth / 2, top = d - tf;
        return [(c + t, top), (c + w, top), (c + w, bottomTf), (c + bb, bottomTf), (c + bb, 0), (c - bb, 0), (c - bb, bottomTf), (c - w, bottomTf), (c - w, top), (c - t, top), (c - t, d), (c + t, d)];
    }

    /// <summary>The outline of an angle, clockwise from the top of its upright leg; the heel at the origin.</summary>
    public static (double X, double Y)[] AngleOutline(double d, double b, double tf, double tw) => [(0, d), (tw, d), (tw, tf), (b, tf), (b, 0), (0, 0)];

    /// <summary>The outline of a trapezoid, clockwise from the bottom left.</summary>
    public static (double X, double Y)[] TrapezoidOutline(double depth, double top, double bottom)
    {
        var w = Math.Max(top, bottom);
        return [((w - bottom) / 2, 0), ((w - top) / 2, depth), ((w + top) / 2, depth), ((w + bottom) / 2, 0)];
    }

    /// <summary>The triangles ETABS cuts an outline into: from the first corner on, the first three corners in a row that make
    /// a triangle with no other corner in or on it are cut off, and the search starts at the first corner again.</summary>
    internal static List<(double X, double Y)[]> OutlineTriangles((double X, double Y)[] clockwise)
    {
        static double Turn((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) => (b.Y - a.Y) * (c.X - a.X) - (b.X - a.X) * (c.Y - a.Y);
        var left = clockwise.ToList();
        var size = Math.Max(clockwise.Max(p => p.X) - clockwise.Min(p => p.X), clockwise.Max(p => p.Y) - clockwise.Min(p => p.Y));
        var none = 1e-12 * size * size;
        var triangles = new List<(double X, double Y)[]>();
        while (left.Count > 3)
        {
            var found = false;
            for (var i = 0; i < left.Count && !found; i++)
            {
                var (a, b, c) = (left[i], left[(i + 1) % left.Count], left[(i + 2) % left.Count]);
                if (Turn(a, b, c) <= none) continue;
                if (left.Any(p => p != a && p != b && p != c && Turn(a, b, p) >= -none && Turn(b, c, p) >= -none && Turn(c, a, p) >= -none)) continue;
                triangles.Add([a, b, c]);
                left.RemoveAt((i + 1) % left.Count);
                found = true;
            }
            if (!found) throw new InvalidOperationException("The outline does not cut into triangles.");
        }
        triangles.Add([.. left]);
        return triangles;
    }

    // The slice lines as ETABS sets them: a running sum of the slice's height (SWEEP10, 2026-12-22: which side of a line a corner
    // counts on follows the last digit of this sum on every one of 96 sections that had a corner on a line).
    internal static double[] SliceLines(double size)
    {
        var lines = new double[101];
        for (var k = 1; k <= 100; k++) lines[k] = lines[k - 1] + size / 100;
        return lines;
    }

    /// <summary>Whether a corner of the outline stands on one of the 100 slice lines in a way OutlineShearArea does not know:
    /// the running sum falls just short of the corner, or the corner itself is not the same measured from the other end.</summary>
    /// <param name="upTo">Lines above this one, counted from the bottom, do not matter: 50 for a steel I, whose top flange's line
    /// changed nothing on any section ETABS made.</param>
    static bool OutlineRounding((double X, double Y)[] clockwise, int upTo = 100)
    {
        bool Off(Func<(double X, double Y), double> at, int last)
        {
            double low = clockwise.Min(at), size = clockwise.Max(at) - low;
            var lines = SliceLines(size);
            return clockwise.Any(p =>
            {
                double s = at(p) - low, share = s / size * 100;
                var k = (int)Math.Round(share);
                return k > 0 && k < last && Math.Abs(share - k) < 1e-6 && (lines[k] < s || size - (size - s) != s);
            });
        }
        return Off(p => p.X, 100) || Off(p => p.Y, upTo);
    }

    /// <summary>Whether a corner between the outline's edges stands on one of the 100 slice lines either way.</summary>
    internal static bool CornerOnSlice((double X, double Y)[] outline)
    {
        bool On(Func<(double X, double Y), double> at) => outline.Min(at) is var low && outline.Max(at) - low is var size && outline.Any(p => (at(p) - low) / size * 100 is var share && share is > 1e-6 and < 100 - 1e-6 && Math.Abs(share - Math.Round(share)) < 1e-6);
        return On(p => p.X) || On(p => p.Y);
    }

    /// <summary>ETABS 23.2's shear area from an outline: across the depth (As2) or across the width (As3).</summary>
    /// <param name="inertia">The moment of inertia about the axis the shear bends about: I33 for As2, I22 for As3.</param>
    public static double OutlineShearArea((double X, double Y)[] clockwise, bool acrossWidth, double inertia) => OutlineShearArea([clockwise], acrossWidth, inertia);

    /// <param name="lost">A slice the program counts less of than there is, and how much area it loses there (SdbSave.LostSlice).</param>
    internal static double OutlineShearArea((double X, double Y)[] clockwise, bool acrossWidth, double inertia, (int Slice, double Area)? lost) => OutlineShearArea([clockwise], acrossWidth, inertia, lost);

    /// <summary>The same of a section in pieces, as a castellated one is at a hole: the slices of all its pieces are added up (NPZ9, 2026-12-31).</summary>
    public static double OutlineShearArea((double X, double Y)[][] pieces, bool acrossWidth, double inertia, (int Slice, double Area)? lost = null)
    {
        const int slices = 100;
        const double close = 1e-6;                                          // of a slice: a corner that stands on a slice line
        // s runs across the slices from the section's edge, in slices; t is the other direction, up from the triangle's long side.
        double At((double X, double Y) p) => acrossWidth ? p.X : p.Y;
        double low = pieces.Min(o => o.Min(At)), h = (pieces.Max(o => o.Max(At)) - low) / slices;
        (double S, double T) Turned((double X, double Y) p) => ((At(p) - low) / h, acrossWidth ? p.Y : -p.X);
        var lines = SliceLines(h * slices);
        var area = new double[slices];
        var moment = new double[slices];
        foreach (var outline in pieces.Select(o => o.Select(Turned).ToArray()))
        for (var side = 0; side < outline.Length; side++)
        {
            var (p, q) = (outline[side], outline[(side + 1) % outline.Length]);
            if (p.S == q.S) continue;
            double rise = (q.T - p.T) / (q.S - p.S), start = p.T - rise * p.S, sign = q.S > p.S ? 1 : -1, from = Math.Min(p.S, q.S), to = Math.Max(p.S, q.S);
            for (var k = Math.Max(0, (int)Math.Floor(from)); k < slices && k < to; k++)
            {
                double u = Math.Max(k, from), v = Math.Min(k + 1, to);
                if (v <= u) continue;
                area[k] += sign * (start * (v - u) + rise * (v * v - u * u) / 2);
                moment[k] += sign * (start * (v * v - u * u) / 2 + rise * (v * v * v - u * u * u) / 3);
            }
        }
        var centroid = moment.Sum() / area.Sum();
        double? firstWidth = null;
        foreach (var (clockwise, triangle) in pieces.SelectMany(o => OutlineTriangles(o).Select(t => (o, t))))
        {
            var corners = triangle.Select(Turned).OrderBy(c => c.S).ToArray();
            var (first, middle, last) = (corners[0], corners[1], corners[2]);
            double before = middle.S - first.S, after = last.S - middle.S, p = middle.S;
            if (before < close || after < close) continue;
            // The triangle's width at its middle corner, positive when the corner is on the side where the pieces overlap.
            var width = middle.T - (first.T + (last.T - first.T) * before / (before + after));
            if (width <= 0) continue;
            var m = (int)Math.Floor(p + close);
            double x = p - m, y = 1 - x;
            var under = lines[m] - (At(triangle.OrderBy(At).ElementAt(1)) - low);
            // The running sum just short of the corner: the corner is in the slice after the line, counted like any other corner
            // inside a slice (SWEEP13, 2026-12-22: 122 angles in mm, 60 x 60 x 6 among them, As2 and As3 equal to ETABS's).
            if (x < close && under < 0) (x, y) = (0, 1);
            else if (x < close)
            {
                // The corner stands on a slice line. When the running sum puts the line just past it, the corner is still in the
                // slice before, which then counts the full width.
                if (under > 0 && before >= 1 - close)
                {
                    area[m - 1] += width * 0.5 / before;
                    moment[m - 1] += width * (p - 1 / 3.0) - width * (p - 0.5 - (p / 2 - 1 / 3.0) / before);
                    continue;
                }
                // Else only where the triangle starts at that corner is its slice before the line counted wrong, as two pieces
                // of the slice's narrow end.
                if (Turned(triangle[0]).S != middle.S || before <= 1 + close) continue;
                var narrow = width * (1 - 1 / before);
                area[m - 1] += narrow - width * (1 - 0.5 / before);
                moment[m - 1] += narrow * (p - 2 / 3.0) - width * (p - 0.5 - (p / 2 - 1 / 3.0) / before);
                continue;
            }
            // A triangle that ends in the same slice is counted right.
            // But where the running sum's last line falls short of the edge, both end slices of a trapezoid whose top corners stand in them count the
            // overlap over the whole depth, and the first strip's width does not (T3 and T4, 2026-12-31: 25 trapezoids up to 3% wider at the bottom, 13
            // of them 5% lower on As3 for it; every one is ETABS's own to the last digit).
            if (first.S >= m - close || last.S <= m + 1 + close)
            {
                if (pieces is not [{ Length: 4 }] || m is not (0 or slices - 1) || lines[slices] >= h * slices) continue;
                width = clockwise.Max(q => Turned(q).T) - clockwise.Min(q => Turned(q).T);
                if (m == 0) firstWidth = area[0];
            }
            var counted = width * (1 + x * y * (1 / before + 1 / after) / 2);
            area[m] += counted - width * (1 - (x * x / before + y * y / after) / 2);
            moment[m] += counted * (p + (y - x) / 3)
                - width * (p * x - x * x / 2 - (p * x * x / 2 - x * x * x / 3) / before)
                - width * (p * y + y * y / 2 - (p * y * y / 2 + y * y * y / 3) / after);
        }
        if (lost is var (slice, gone)) { area[slice] -= gone / h; moment[slice] -= gone / h * (slice + 0.5); }
        var energy = 0.0;
        double areaBeyond = 0, momentBeyond = 0;
        for (var strip = slices / 2 - 1; strip >= 0; strip--)
        {
            areaBeyond += area[2 * strip + 1]; momentBeyond += moment[2 * strip + 1];
            var q = momentBeyond - centroid * areaBeyond;
            var w = ((strip == 0 && firstWidth is { } first ? first : area[2 * strip]) + area[2 * strip + 1]) / 2;
            if (Math.Abs(w) > 0) energy += q * q / Math.Abs(w) * 2;
            areaBeyond += area[2 * strip]; momentBeyond += moment[2 * strip];
        }
        // In slices: Q in t x h^2, the strip's width in t, its height in h.
        return inertia * inertia / (energy * h * h * h * h * h);
    }
}
