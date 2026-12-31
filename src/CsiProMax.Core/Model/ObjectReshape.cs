using static CsiProMax.E2k.E2kText;

namespace CsiProMax.Model;

/// <summary>
/// Draw > Reshape Object on the objects that are neither a frame nor a floor or wall (those are <see cref="ModelOps.Reshape"/>):
/// links, tendons, design strips, slab rebar, openings, gauges, slab panels, support lines, dimension lines, developed elevations
/// and SAP2000's cables, tendons, links, solids and reference lines. The one point of the object that stands at a place moves to
/// another; everything else the object has stays (Ahmed 2026-12-31: Reshape for every drawn object). Pure, so the tests run it.
/// </summary>
public static class ObjectReshape
{
    public static readonly string[] Kinds = ["link", "tendon", "strip", "slab_rebar", "opening", "line_gauge", "quad_gauge", "slab_panel", "support_line", "dimension", "developed", "cable", "solid", "reference_line"];

    private const double Near = ModelEdit.Tolerance * 10;

    private static bool At(double x, double y, double[] p) => Math.Abs(x - p[0]) <= Near && Math.Abs(y - p[1]) <= Near;

    /// <summary>Moves the object's point at <paramref name="from"/> ([x, y], or [x, y, z] where two of its points share a place
    /// in plan) to <paramref name="to"/> ([x, y]), at the height it has.</summary>
    public static void Move(StructuralModel m, string kind, string name, double[] from, double[] to)
    {
        if (!Kinds.Contains(kind)) throw new ArgumentException($"There is no object kind '{kind}'. The kinds: {string.Join(", ", Kinds)}.");
        if (At(from[0], from[1], to)) throw new ArgumentException("Give a new place for the point: it is where it was.");
        var word = kind.Replace('_', ' ');
        ArgumentException None() => new($"The {word} {name} has no point at ({Number(from[0])}, {Number(from[1])}).");
        // The one point at the place moves; the others stay. More than one there (upright objects) is told apart by the height.
        List<double[]> Moved(IReadOnlyList<double[]> pts)
        {
            var hit = Enumerable.Range(0, pts.Count).Where(i => At(pts[i][0], pts[i][1], from) && (from.Length < 3 || pts[i].Length < 3 || Math.Abs(pts[i][2] - from[2]) <= Near)).ToList();
            if (hit.Count == 0) throw None();
            // A line that closes on itself has its first and last point at one place: both go.
            return pts.Select((p, i) => hit.Contains(i) ? [to[0], to[1], .. p.Skip(2)] : p).ToList();
        }
        switch (kind)
        {
            case "link" when m.Links?.Find(k => k.Label == name) is { } k:
            {
                var (i, j) = (m.Point(k.PointI), m.Point(k.PointJ));
                var ends = EtabsObjects.Ends(m, k);
                bool Hit(PlanPoint? p, double[]? at) => p is not null && At(p.X, p.Y, from) && (from.Length < 3 || at is null || Math.Abs(at[2] - from[2]) <= Near);
                var (hi, hj) = (Hit(i, ends?.I), Hit(j, ends?.J));
                if (!hi && !hj) throw None();
                if (hi) hj = false; // an upright link: its I end, unless the height given is the J end's
                var other = hi ? j : i;
                if (k.StoryI == k.StoryJ && other is not null && At(other.X, other.Y, to)) throw new ArgumentException($"The link {name} would have both its ends at one joint.");
                var at2 = m.PointAt(to[0], to[1], (hi ? i : j)!.Below).Name; // at the height it had
                if (hi) k.PointI = at2; else k.PointJ = at2;
                return;
            }
            case "link" or "cable" or "tendon" or "solid" when m.Target == ProgramOptions.Sap2000:
                SapOtherObjects.MoveJoint(m, kind, name, from, to);
                return;
            case "tendon": SlabDefs.MoveTendonPoint(m, name, from, to); return;
            case "strip": SlabDefs.MoveStripPoint(m, name, from, to); return;
            case "slab_rebar":
            {
                var b = SlabDefs.SlabRebars(m).Find(x => x.Name == name) ?? throw new ArgumentException($"There is no slab rebar '{name}'.");
                var p = Moved([b.From, b.To]);
                SlabDefs.SetSlabRebar(m, b with { From = p[0], To = p[1] });
                return;
            }
            case "opening":
            {
                var o = SlabDefs.Openings(m).Where(x => x.Name == name).ToList();
                if (o.Count == 0) throw new ArgumentException($"There is no opening '{name}'.");
                if (o.Count > 1) throw new ArgumentException($"The opening {name} is on {o.Count} stories: draw it again on the one you want changed.");
                SlabDefs.SetOpening(m, name, o[0].Story, Moved(o[0].Plan));
                return;
            }
            case "line_gauge" or "quad_gauge" or "slab_panel" or "support_line":
            {
                var k = PanelObjects.Of(kind);
                var o = PanelObjects.All(m, k).Find(x => x.Name == name) ?? throw new ArgumentException($"There is no {k.Word} '{name}'.");
                PanelObjects.Set(m, k, name, o.Story, Moved(o.Points), o.Property, o.Angle, kind == "support_line" ? o.Layer : null);
                return;
            }
            case "dimension":
            {
                // A dimension line goes by its place in the list of the user's own ones, from 1. Its drawn line keeps its distance.
                var own = (m.DimensionLines ?? []).Where(d => d.DefaultSystem is null).ToList();
                if (!int.TryParse(name, out var n) || n < 1 || n > own.Count) throw new ArgumentException($"There is no dimension line {name}.");
                var d = own[n - 1];
                var p = Moved([[d.X1, d.Y1], [d.X2, d.Y2]]);
                if (At(p[0][0], p[0][1], p[1])) throw new ArgumentException("The dimension line would have both its ends at one point.");
                var (dx, dy) = (d.X2 - d.X1, d.Y2 - d.Y1);
                var len = Math.Sqrt(dx * dx + dy * dy);
                var off = len <= 0 ? 0 : ((d.DrawX1 - d.X1) * -dy + (d.DrawY1 - d.Y1) * dx) / len;
                (d.X1, d.Y1, d.X2, d.Y2) = (p[0][0], p[0][1], p[1][0], p[1][1]);
                (dx, dy) = (d.X2 - d.X1, d.Y2 - d.Y1);
                len = Math.Sqrt(dx * dx + dy * dy);
                (d.DrawX1, d.DrawY1, d.DrawX2, d.DrawY2) = (d.X1 - dy / len * off, d.Y1 + dx / len * off, d.X2 - dy / len * off, d.Y2 + dx / len * off);
                return;
            }
            case "developed":
            {
                var e = m.DevelopedElevations?.Find(x => x.Name == name) ?? throw new ArgumentException($"There is no developed elevation '{name}'.");
                e.Points = Moved(e.Points);
                return;
            }
            case "reference_line":
            {
                var rows = SapOtherObjects.ReferenceRows(m, SapOtherObjects.ReferenceLineTables[1], name);
                double V(Dictionary<string, string> r, string k) => TryNumber(r.GetValueOrDefault(k), out var v) ? v : 0;
                var hit = rows.Where(r => At(V(r, "X"), V(r, "Y"), from)).ToList();
                if (hit.Count == 0) throw None();
                foreach (var r in hit) (r["X"], r["Y"]) = (Number(to[0]), Number(to[1]));
                return;
            }
        }
        throw new ArgumentException($"There is no {word} '{name}'.");
    }
}
