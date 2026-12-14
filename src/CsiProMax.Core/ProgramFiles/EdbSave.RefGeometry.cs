using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Developed elevations, dimension lines, reference points and planes and link objects in the .EDB (ETABS bugs 2, 3 and 4
/// of the 0.4.113 every-command report, Ehab 2026-12-07). Every .EDB of Ahmed's saves (504 files: the run copy, the small
/// sample and every one-change save) was searched for their records:
/// <list type="bullet">
/// <item>Developed elevations: DevelopedElevation@2 in A36 and its 23.2 saves (W2s, W2-run, edits4 a36). Added, moved and
/// deleted (EdbEdits.RefGeometry).</item>
/// <item>Dimension lines: DimensionLine@2, four in the small sample and its saves. Added and deleted
/// (EdbEdits.DimensionLines); the reader gives them back as DIMLINE lines.</item>
/// <item>Reference points and planes: ReferencePlane@2 and ReferencePoint@2 in their grid system (E4 of 2026-12-14).
/// Added and deleted (EdbEdits.Grids).</item>
/// <item>Link objects (LINK, LINKASSIGN): no save holds a record of them (no class name, no list), so nothing can be
/// derived; named, with the save that would teach each.</item>
/// </list>
/// </summary>
public static partial class EdbSave
{
    /// <summary>The text file's words this plan writes or names, so the general comparison does not name them twice.</summary>
    static readonly string[] RefGeometryWords = ["ELEVATION", "DIMLINE", "REFERENCEPLANE", "REFERENCEPOINT", "LINK", "LINKASSIGN"];

    /// <summary>The edits for these objects (Do) and the changes named (No), from the model as read to the Engine's.</summary>
    public static void RefGeometryPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        // Developed elevations, by name.
        var a = (was.DevelopedElevations ?? []).GroupBy(e => e.Name).ToDictionary(g => g.Key, g => g.First());
        var b = (now.DevelopedElevations ?? []).GroupBy(e => e.Name).ToDictionary(g => g.Key, g => g.First());
        static string Pts(DevelopedElevation e) => string.Join(" ", e.Points.Select(p => string.Join(",", p.Select(E2k.E2kText.Number))));
        foreach (var (name, e) in b)
        {
            if (a.TryGetValue(name, out var old) && Pts(old) == Pts(e) && old.Extra.SequenceEqual(e.Extra)) continue;
            if (e.Extra.Count > 0 || e.Points.Count < EdbDevelopedElevations.Points) { No($"developed elevation {name} of {e.Points.Count} points with {string.Join(" ", e.Extra)} (an elevation is two or more points in plan)"); continue; }
            var points = e.Points.Select(p => (double[])p.Clone()).ToList();
            if (old is null) Do($"add developed elevation {name}", x => x.AddDevelopedElevation(name, points));
            else Do($"move developed elevation {name}", x => x.SetDevelopedElevationPoints(name, points));
        }
        foreach (var name in a.Keys.Where(n => !b.ContainsKey(n)))
            Do($"delete developed elevation {name}", x => x.DeleteDevelopedElevation(name));

        // Dimension lines: ETABS's own (DIMLINE DEFAULTSYSTEM) are as read; a drawn one is added or deleted by its points.
        static List<double[]> Dims(StructuralModel m) => (m.DimensionLines ?? []).Where(d => d.DefaultSystem is null && d.Extra.Count == 0)
            .Select(d => new[] { d.X1, d.Y1, d.X2, d.Y2, d.DrawX1, d.DrawY1, d.DrawX2, d.DrawY2 }).ToList();
        static string Key(double[] d) => string.Join(" ", d.Select(E2k.E2kText.Number));
        static List<string> Odd(StructuralModel m) => (m.DimensionLines ?? []).Where(d => d.DefaultSystem is null && d.Extra.Count > 0).Select(d => string.Join(" ", d.Extra)).ToList();
        static List<string> Defaults(StructuralModel m) => (m.DimensionLines ?? []).Where(d => d.DefaultSystem is not null).Select(d => d.DefaultSystem!).ToList();
        var dimWas = Dims(was).Select(Key).ToList();
        var dimNow = Dims(now).Select(Key).ToList();
        var z = now.Stories.Count > 0 ? now.Elevation(now.Stories.Count - 1) : 0;
        foreach (var d in Dims(now).Where(d => !dimWas.Remove(Key(d))))
            Do($"add dimension line {Key(d)}", x => x.AddDimensionLine(d[..4], d[4..], z));
        foreach (var d in Dims(was).Where(d => !dimNow.Remove(Key(d))))
            Do($"delete dimension line {Key(d)}", x => x.DeleteDimensionLine(d));
        foreach (var o in Odd(now).Where(o => !Odd(was).Contains(o))) No($"dimension line words {o} (a line is DIMLINE GX1 .. GY1 .. GX2 .. GY2 .. PX1 .. PY1 .. PX2 .. PY2 ..)");
        if (!Defaults(was).SequenceEqual(Defaults(now))) No("the dimension lines' grid system (DIMLINE DEFAULTSYSTEM): no save shows the field that picks another; a save of a model with two grid systems, the second made the default, would teach it");

        // Reference points and planes (E4 of 2026-12-14: G1's plane CPM-PL at Z 5000 and point 1000,2000), each in its grid
        // system; one changed is deleted and added again. Those of a grid system this save deletes go with it.
        var systemsNow = new HashSet<string>([now.GridSystem, .. now.MoreGridSystems.Select(g => g.Name)]);
        static string PlaneKey(ReferencePlane r) => $"{r.System}|{E2k.E2kText.Number(r.Z)}|{r.Label}|{r.Visible}|{string.Join(" ", r.Extra)}";
        static string PointKey(ReferencePoint r) => $"{r.System}|{E2k.E2kText.Number(r.X)},{E2k.E2kText.Number(r.Y)}|{r.Visible}|{string.Join(" ", r.Extra)}";
        var planesWas = (was.ReferencePlanes ?? []).ToList();
        var planesNow = (now.ReferencePlanes ?? []).ToList();
        foreach (var r in planesWas.Where(r => planesNow.All(n => PlaneKey(n) != PlaneKey(r)) && systemsNow.Contains(r.System)))
            Do($"delete reference plane of {r.System} at {E2k.E2kText.Number(r.Z)}", x => x.DeleteReferencePlane(r.System, r.Z));
        foreach (var r in planesNow.Where(r => planesWas.All(w => PlaneKey(w) != PlaneKey(r))))
        {
            if (r.Extra.Count > 0) { No($"reference plane words {string.Join(" ", r.Extra)}"); continue; }
            Do($"add reference plane {r.Label} of {r.System} at {E2k.E2kText.Number(r.Z)}", x => x.AddReferencePlane(r.System, r.Z, r.Label, r.Visible));
        }
        var pointsWas = (was.ReferencePoints ?? []).ToList();
        var pointsNow = (now.ReferencePoints ?? []).ToList();
        foreach (var r in pointsWas.Where(r => pointsNow.All(n => PointKey(n) != PointKey(r)) && systemsNow.Contains(r.System)))
            Do($"delete reference point of {r.System} at {E2k.E2kText.Number(r.X)},{E2k.E2kText.Number(r.Y)}", x => x.DeleteReferencePoint(r.System, r.X, r.Y));
        foreach (var r in pointsNow.Where(r => pointsWas.All(w => PointKey(w) != PointKey(r))))
        {
            if (r.Extra.Count > 0) { No($"reference point words {string.Join(" ", r.Extra)}"); continue; }
            Do($"add reference point of {r.System} at {E2k.E2kText.Number(r.X)},{E2k.E2kText.Number(r.Y)}", x => x.AddReferencePoint(r.System, r.X, r.Y, r.Visible));
        }

        // Link objects: no save holds one (the link saves hold link properties only).
        static List<string> Links(StructuralModel m) => (m.Links ?? []).Select(k =>
            $"{k.Label} from {k.PointI} at {k.StoryI} to {k.PointJ} at {k.StoryJ}, property {k.Property ?? "none"}, angle {E2k.E2kText.Number(k.Angle)}"
            + string.Concat(k.Extra.Concat(k.AssignExtra.SelectMany(x => x)).Select(x => " " + x))).ToList();
        var (linkWas, linkNow) = (Links(was), Links(now));
        const string linkWhy = "no ETABS save holds a link object record (defs H01-H06, defs-I I01 and defs-K K03 hold link properties only); a save with one link drawn (Draw > Draw Links) and one changed would teach it";
        foreach (var k in linkNow.Where(k => !linkWas.Contains(k))) No($"link {k} ({linkWhy})");
        foreach (var k in linkWas.Where(k => !linkNow.Contains(k))) No($"deleting or changing link {k} ({linkWhy})");
    }
}
