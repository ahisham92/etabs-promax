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
/// <item>Reference points and planes: no save holds a record of them (no class name, no list), so nothing can be
/// derived; named, with the save that would teach each.</item>
/// <item>Link objects (LINK, LINKASSIGN): Link@3 in tonight's E1-E3 (2026-12-14). Added, given a property and angle, and
/// the last one deleted (EdbEdits.LinkObjects).</item>
/// </list>
/// </summary>
public static partial class EdbSave
{
    /// <summary>The text file's words this plan writes or names, so the general comparison does not name them twice.</summary>
    static readonly string[] RefGeometryWords = ["ELEVATION", "DIMLINE", "REFERENCEPLANE", "REFERENCEPOINT", "LINK", "LINKASSIGN"];

    /// <summary>The edits for these objects (Do) and the changes named (No), from the model as read to the Engine's.</summary>
    public static void RefGeometryPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<string> No, Func<EdbEdits, string, string, string?>? jointOf = null)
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

        // Reference points and planes: no save holds one.
        static List<string> Refs(StructuralModel m) =>
            [.. (m.ReferencePoints ?? []).Select(r => $"point {r.System} {E2k.E2kText.Number(r.X)},{E2k.E2kText.Number(r.Y)}{(r.Visible ? "" : " hidden")}"),
             .. (m.ReferencePlanes ?? []).Select(r => $"plane {r.System} {(r.Label.Length > 0 ? r.Label + " " : "")}at {E2k.E2kText.Number(r.Z)}{(r.Visible ? "" : " hidden")}")];
        var (refWas, refNow) = (Refs(was), Refs(now));
        const string refWhy = "no ETABS save holds a reference point or plane record; a save with one drawn (Draw > Draw Reference Points / Planes) would teach it";
        foreach (var r in refNow.Where(r => !refWas.Contains(r))) No($"reference {r} ({refWhy})");
        foreach (var r in refWas.Where(r => !refNow.Contains(r))) No($"deleting reference {r} ({refWhy})");

        // Link objects, written as tonight's E1-E3 saves showed them (2026-12-14, EdbEdits.LinkObjects): a two-joint link
        // added, its property and angle changed, the last one deleted. What no save shows stays named: a link moved or
        // reversed, a one-joint link, words the writer does not know, a link deleted before others.
        static string Link(LinkObject k) =>
            $"{k.Label} from {k.PointI} at {k.StoryI} to {k.PointJ} at {k.StoryJ}, property {k.Property ?? "none"}, angle {E2k.E2kText.Number(k.Angle)}"
            + string.Concat(k.Extra.Concat(k.AssignExtra.SelectMany(x => x)).Select(x => " " + x));
        static bool OddLink(LinkObject k) => k.Extra.Count > 0 || k.AssignExtra.Count > 0;
        var linkWas = (was.Links ?? []).GroupBy(k => k.Label).ToDictionary(g => g.Key, g => g.First());
        var linkNow = (now.Links ?? []).GroupBy(k => k.Label).ToDictionary(g => g.Key, g => g.First());
        const string linkWhy = "no ETABS save shows it: tonight's E1-E3 show a link drawn (Draw > Draw Links), its property and angle changed, and the last one deleted";
        // Deleted: only from the end of the file's list, last first, as E3 did.
        var order = (was.Links ?? []).Select(k => k.Label).ToList();
        var gone = order.Where(l => !linkNow.ContainsKey(l)).ToList();
        foreach (var l in Enumerable.Reverse(gone))
        {
            if (order.Skip(order.LastIndexOf(l) + 1).Any(x => linkNow.ContainsKey(x))) { No($"deleting link {Link(linkWas[l])} before others ({linkWhy})"); continue; }
            Do($"delete link {l}", x => x.DeleteLink(l));
        }
        foreach (var (l, k) in linkNow)
        {
            if (linkWas.TryGetValue(l, out var old) && Link(old) == Link(k)) continue;
            if (OddLink(k) || k.Property is null) { No($"link {Link(k)} ({linkWhy})"); continue; }
            if (old is not null)
            {
                if ((old.PointI, old.StoryI, old.PointJ, old.StoryJ) != (k.PointI, k.StoryI, k.PointJ, k.StoryJ) || OddLink(old)) { No($"moving or reversing link {Link(old)} to {Link(k)} ({linkWhy})"); continue; }
                var (prop, ang) = (k.Property, k.Angle);
                Do($"link {l}: property {prop}, angle {E2k.E2kText.Number(ang)}", x => x.SetLinkAssign(l, prop, ang));
                continue;
            }
            if (jointOf is null) { No($"link {Link(k)} ({linkWhy})"); continue; }
            var (pi, si, pj, sj, lp, la) = (k.PointI, k.StoryI, k.PointJ, k.StoryJ, k.Property, k.Angle);
            Do($"add link {l} from {pi} at {si} to {pj} at {sj}", x => x.AddLink(l,
                jointOf(x, pi, si) ?? throw new InvalidDataException($"The model has no joint {pi} at {si}."),
                jointOf(x, pj, sj) ?? throw new InvalidDataException($"The model has no joint {pj} at {sj}."), lp, la));
        }
    }
}
