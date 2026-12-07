using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Developed elevations, dimension lines, reference points and planes and link objects in the .EDB (ETABS bugs 2, 3 and 4
/// of the 0.4.113 every-command report, Ehab 2026-12-07). Every .EDB of Ahmed's saves (504 files: the run copy, the small
/// sample and every one-change save) was searched for their records:
/// <list type="bullet">
/// <item>Developed elevations: DevelopedElevation@2 in A36 and its 23.2 saves (W2s, W2-run, edits4 a36), two points each.
/// A new elevation of two points, new points for one of two, and a delete are written (EdbEdits.RefGeometry); any other
/// number of points is named.</item>
/// <item>Dimension lines: the only DimensionLine@2 records are four in the small sample and its saves, the grid's own
/// dimensions, and its .$et lists none of them (only DIMLINE DEFAULTSYSTEM G1, which the run copy says too with no record
/// at all). Which field tells a drawn line from those is not shown, so a drawn line is named.</item>
/// <item>Reference points and planes, link objects (LINK, LINKASSIGN): no save holds a record of them; link saves (defs H01-H06,
/// defs-I I01, defs-K K03) hold the link properties only. Named.</item>
/// </list>
/// Each refusal says which save would teach it.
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
        const string fromA36 = "ETABS's saves (A36, W2s) show developed elevations of two points only; a save with a three-point elevation drawn would show the rest";
        foreach (var (name, e) in b)
        {
            if (a.TryGetValue(name, out var old) && Pts(old) == Pts(e) && old.Extra.SequenceEqual(e.Extra)) continue;
            if (e.Extra.Count > 0 || e.Points.Count != EdbDevelopedElevations.Points) { No($"developed elevation {name} of {e.Points.Count} points ({fromA36})"); continue; }
            var points = e.Points.Select(p => (double[])p.Clone()).ToList();
            if (old is null) Do($"add developed elevation {name}", x => x.AddDevelopedElevation(name, points));
            else Do($"move developed elevation {name}", x => x.SetDevelopedElevationPoints(name, points));
        }
        foreach (var name in a.Keys.Where(n => !b.ContainsKey(n)))
            Do($"delete developed elevation {name}", x => x.DeleteDevelopedElevation(name));

        // Dimension lines: ETABS's own (DIMLINE DEFAULTSYSTEM) are as read; a drawn one is named.
        static List<string> Dims(StructuralModel m) => (m.DimensionLines ?? []).Where(d => d.DefaultSystem is null)
            .Select(d => string.Join(" ", new[] { d.X1, d.Y1, d.X2, d.Y2, d.DrawX1, d.DrawY1, d.DrawX2, d.DrawY2 }.Select(E2k.E2kText.Number))).ToList();
        static List<string> Defaults(StructuralModel m) => (m.DimensionLines ?? []).Where(d => d.DefaultSystem is not null).Select(d => d.DefaultSystem!).ToList();
        var (dimWas, dimNow) = (Dims(was), Dims(now));
        const string dimWhy = "the only DimensionLine records in ETABS's saves are the small sample's four grid dimensions, which its .$et does not list, so the field that marks a drawn line is not shown; a save with one dimension line drawn (Draw > Draw Dimension Lines) would teach it";
        foreach (var d in dimNow.Where(d => !dimWas.Contains(d))) No($"dimension line {d} ({dimWhy})");
        foreach (var d in dimWas.Where(d => !dimNow.Contains(d))) No($"deleting dimension line {d} ({dimWhy})");
        if (!Defaults(was).SequenceEqual(Defaults(now))) No($"the dimension lines' grid system ({dimWhy})");

        // Reference points and planes: no save holds one.
        static List<string> Refs(StructuralModel m) =>
            [.. (m.ReferencePoints ?? []).Select(r => $"point {r.System} {E2k.E2kText.Number(r.X)},{E2k.E2kText.Number(r.Y)}{(r.Visible ? "" : " hidden")}"),
             .. (m.ReferencePlanes ?? []).Select(r => $"plane {r.System} {(r.Label.Length > 0 ? r.Label + " " : "")}at {E2k.E2kText.Number(r.Z)}{(r.Visible ? "" : " hidden")}")];
        var (refWas, refNow) = (Refs(was), Refs(now));
        const string refWhy = "no ETABS save holds a reference point or plane record; a save with one drawn (Draw > Draw Reference Points / Planes) would teach it";
        foreach (var r in refNow.Where(r => !refWas.Contains(r))) No($"reference {r} ({refWhy})");
        foreach (var r in refWas.Where(r => !refNow.Contains(r))) No($"deleting reference {r} ({refWhy})");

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
