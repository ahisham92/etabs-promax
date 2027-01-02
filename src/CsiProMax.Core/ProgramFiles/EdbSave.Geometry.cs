using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Curved beams, walls and floor edges (set_curve: LINECURVEDATA, AREACURVEDATA) and user meshes (user_mesh merge,
/// explode, remove: AREAUSERMESH). None of the program's own saves has either (every .$et and .e2k text copy of the
/// ETABS saves was searched, Ehab 2026-12-07; the mesh saves edits3 104, 105, 123 and 125 are auto mesh only), so the
/// record of a curve (a frame's CurveData) or of a user mesh is not known. Each is named object by object with why,
/// never left as a list of lines (0.4.113 every-option test, bugs 5 and 6).
/// </summary>
public static partial class EdbSave
{
    /// <summary>The words a curve or user mesh line starts with: the plan's line comparison leaves them to
    /// GeometryRefusals.</summary>
    static readonly string[] GeometryWords = ["LINECURVEDATA", "AREACURVEDATA", "AREAUSERMESH"];

    /// <summary>A level beam made a curve (Edit > Edit Frames > Modify/Show Frame Type), as ETABS 23.2 Ultimate kept them:
    /// a circular arc through a third point (F1's CPM-CB1), a multilinear or spline curve (tension 0) through inner points
    /// (G06a, G06b, 2026-12-14; a spline's tension as W17 kept 0.5, FINALSAVES2 2026-12-17), or a Bezier curve of one span,
    /// its ends and two control points (G06c, type 3, no tension). Only the frame's CurveData changes
    /// (EdbEdits.SetFrameCurve). A longer Bezier is named.</summary>
    static bool WritableCurve(StructuralModel now, CurveData c)
    {
        if (c.Kind != "line" || !EdbEdits.CurveTypes.ContainsKey(c.Type) || c.Points.Count < 3) return false;
        if (c.Type == "Circular Curve" ? c.Points.Count != 3 || c.Extra.Count > 0 : c.Type == "Spline Curve" ? SplineTension(c) is null : c.Extra.Count > 0) return false;
        if (now.Lines.Find(l => l.Label == c.Label) is not { Kind: LineKind.Beam } line || now.Point(line.PointI) is not { } i || now.Point(line.PointJ) is not { } j) return false;
        static bool At(double[] p, double x, double y) => Math.Abs(p[0] - x) <= 1e-6 && Math.Abs(p[1] - y) <= 1e-6;
        var (first, last) = c.Type == "Circular Curve" ? (c.Points[0], c.Points[1]) : (c.Points[0], c.Points[^1]);
        return At(first, i.X, i.Y) && At(last, j.X, j.Y) && c.Points.All(p => Math.Abs(p[2] - c.Points[0][2]) <= 1e-6);
    }

    /// <summary>A floor's edge made a curve (Edit > Edit Shells > Modify/Show Slab Edge Type), as G05: the edge from corner
    /// k to k + 1, a circular arc (its ends then the arc's point) or a multilinear or spline curve (ends first and last).</summary>
    static bool WritableAreaCurve(StructuralModel now, CurveData c)
    {
        if (c.Kind != "area" || !EdbEdits.CurveTypes.ContainsKey(c.Type) || c.Points.Count < 3) return false;
        if (c.Type == "Circular Curve" ? c.Points.Count != 3 || c.Extra.Count > 0 : c.Type == "Spline Curve" ? SplineTension(c) is null : c.Extra.Count > 0) return false;
        if (now.Areas.Find(a => a.Label == c.Label) is { Kind: AreaKind.Wall }) return WritableWallCurve(now, c);
        if (now.Areas.Find(a => a.Label == c.Label) is not { Kind: AreaKind.Floor } area || c.Edge < 1 || c.Edge > area.PointNames.Count || area.StoriesBelow.Any(b => b != 0)) return false;
        if (now.Point(area.PointNames[c.Edge - 1]) is not { } i || now.Point(area.PointNames[c.Edge % area.PointNames.Count]) is not { } j) return false;
        static bool At(double[] p, double x, double y) => Math.Abs(p[0] - x) <= 1e-6 && Math.Abs(p[1] - y) <= 1e-6;
        var (first, last) = c.Type == "Circular Curve" ? (c.Points[0], c.Points[1]) : (c.Points[0], c.Points[^1]);
        return At(first, i.X, i.Y) && At(last, j.X, j.Y);
    }

    static void AreaCurvePlan(StructuralModel was, StructuralModel now, Func<string, string, string?> area, Action<string, Action<EdbEdits>> Do)
    {
        // An edge made straight; a floor drawn again with other corners has no curve to take away.
        foreach (var c in (was.Curves ?? []).Where(c => c.Kind == "area" && !(now.Curves ?? []).Exists(n => SameCurve(n, c)) && StraightenableCurve(now, c) && SameOutline(was, now, c.Label)))
        {
            var (label, story, edge) = (c.Label, c.Story, c.Edge);
            Do($"edge {edge} of {label} at {story}: Straight Line",
                e => e.SetAreaEdgeStraight(area(label, story) ?? throw new NotSupportedException($"straightening {label} at {story}, an area the file does not have"), edge));
        }
        foreach (var c in (now.Curves ?? []).Where(c => c.Kind == "area" && !CurveStands(was, now, c) && WritableAreaCurve(now, c)))
        {
            var (label, story, edge, type, pts) = (c.Label, c.Story, c.Edge, EdbEdits.CurveTypes[c.Type], c.Points.Select(p => p.ToArray()).ToList());
            var (tension, what) = (SplineTension(c) ?? 0, now.Areas.Find(a => a.Label == label) is { Kind: AreaKind.Wall } ? "wall" : "floor");
            Do($"edge {edge} of {what} {label} at {story}: {c.Type} through {pts.Count} points",
                e => e.SetAreaEdgeCurve(area(label, story) ?? throw new NotSupportedException($"a curve on {label} at {story}, an area the file does not have"), edge, type, pts, tension));
        }
    }

    static bool SameCurve(CurveData a, CurveData b) => (a.Kind, a.Label, a.Story, a.Edge) == (b.Kind, b.Label, b.Story, b.Edge);
    static string CurveText(CurveData c) => c.Type + "|" + string.Join(";", c.Points.Select(p => string.Join(",", p.Select(E2kText.Number)))) + "|" + string.Join(" ", c.Extra);

    /// <summary>An area with the corners the file has: one with others is drawn again, its edges straight.</summary>
    static bool SameOutline(StructuralModel was, StructuralModel now, string label) => was.Area(label) is { } a && now.Area(label) is { } b && a.PointNames.Count == b.PointNames.Count
        && a.PointNames.Zip(b.PointNames).All(x => was.Point(x.First) is { } p && now.Point(x.Second) is { } q && Math.Abs(p.X - q.X) <= 1e-6 && Math.Abs(p.Y - q.Y) <= 1e-6);

    /// <summary>A curve the file already holds as the model has it, so that no step writes it: the same one on the same object, or one that
    /// moved with its story or was turned with its beam, which their own steps write.</summary>
    static bool CurveStands(StructuralModel was, StructuralModel now, CurveData c)
    {
        if ((was.Curves ?? []).LastOrDefault(o => SameCurve(o, c)) is not { } old) return false;
        if (LevelMoved(was, c)) return true;
        if (CurveText(old) == CurveText(c)) return c.Kind == "line" || SameOutline(was, now, c.Label);
        return CurveTurned(was, now, old, c);
    }

    /// <summary>A curved beam reversed: the same curve from its other end, which the reverse writes (B24 of REV1, ETABS 23.2, 2027-01-01).</summary>
    static bool CurveTurned(StructuralModel was, StructuralModel now, CurveData? old, CurveData c)
    {
        if (c.Kind != "line" || old is null || was.Line(c.Label) is not { } o || now.Line(c.Label) is not { } n || o.PointI != n.PointJ || o.PointJ != n.PointI) return false;
        var turned = new CurveData { Type = old.Type, Points = [.. old.Points], Extra = [.. old.Extra] };
        EtabsObjects.Turn(turned);
        return CurveText(turned) == CurveText(c);
    }

    /// <summary>A curve the file has, its points only up or down with their story: the story's own step takes them along
    /// (EdbEdits.MoveStories; define_stories with curved beams on 00-base, every option in a row, 2026-12-23).</summary>
    static bool LevelMoved(StructuralModel was, CurveData c) =>
        (was.Curves ?? []).LastOrDefault(o => (o.Kind, o.Label, o.Story, o.Edge) == (c.Kind, c.Label, c.Story, c.Edge)) is { } o
        && o.Type == c.Type && o.Points.Count == c.Points.Count && o.Extra.SequenceEqual(c.Extra)
        && o.Points.Zip(c.Points).All(p => Math.Abs(p.First[0] - p.Second[0]) <= 1e-6 && Math.Abs(p.First[1] - p.Second[1]) <= 1e-6)
        && o.Points.Zip(c.Points).Any(p => Math.Abs(p.First[2] - p.Second[2]) > 1e-9);

    /// <summary>A beam's curve the Engine no longer has, the beam still there: made straight (EdbEdits.SetFrameStraight); a floor's or
    /// wall's edge the same way (EdbEdits.SetAreaEdgeStraight, 2027-01-02).</summary>
    static bool StraightenableCurve(StructuralModel now, CurveData c) =>
        c.Kind == "area" && EdbEdits.CurveTypes.ContainsKey(c.Type) && now.AreaOn(c.Label, c.Story) is not null || c.Kind == "line" && EdbEdits.CurveTypes.ContainsKey(c.Type) && now.Lines.Find(l => l.Label == c.Label) is { Kind: LineKind.Beam }
        && now.LineOn(c.Label, c.Story) is not null;

    static void CurvePlan(StructuralModel was, StructuralModel now, Func<string, string, string?> frame, Action<string, Action<EdbEdits>> Do)
    {
        var keeps = (now.Curves ?? []).Where(c => c.Kind == "line").Select(c => (c.Label, c.Story)).ToHashSet();
        foreach (var c in (was.Curves ?? []).Where(c => c.Kind == "line" && !keeps.Contains((c.Label, c.Story)) && StraightenableCurve(now, c)))
        {
            var (label, story) = (c.Label, c.Story);
            Do($"beam {label} at {story}: Straight Line",
                e => e.SetFrameStraight(frame(label, story) ?? throw new NotSupportedException($"straightening {label} at {story}, a frame the file does not have")));
        }
        CurveWrites(was, now, frame, Do, had: false);
    }

    /// <summary>The beams' curves: those new on their beam, or, after the steps that move a beam, those the file has otherwise.</summary>
    static void CurveWrites(StructuralModel was, StructuralModel now, Func<string, string, string?> frame, Action<string, Action<EdbEdits>> Do, bool had)
    {
        foreach (var c in (now.Curves ?? []).Where(c => c.Kind == "line" && (was.Curves ?? []).Exists(o => SameCurve(o, c)) == had && !CurveStands(was, now, c) && WritableCurve(now, c)))
        {
            var (label, story, type, pts, tension) = (c.Label, c.Story, EdbEdits.CurveTypes[c.Type], c.Points.Select(p => p.ToArray()).ToList(), SplineTension(c) ?? 0);
            Do($"beam {label} at {story}: {c.Type} through {pts.Count} points",
                e => e.SetFrameCurve(frame(label, story) ?? throw new NotSupportedException($"a curve on {label} at {story}, a frame the file does not have"), type, pts, tension));
        }
    }

    /// <summary>A user mesh on a floor, as G04 shows one (EdbEdits.SetUserMesh): one this save makes (merge shells), or one the file has
    /// (Convert Current Mesh to User Mesh, 2027-01-02). An element of three corners has its last one twice.</summary>
    static bool WritableMesh(StructuralModel was, StructuralModel now, UserMesh u) =>
        now.Areas.Find(a => a.Label == u.Label) is { Kind: AreaKind.Floor }
        && u.Quads.All(q => q.Length == 4 && q.Distinct().Count() >= 3) && u.Points.All(p => p.Length == 3);

    static void MeshPlan(StructuralModel was, StructuralModel now, Func<string, string, string?> area, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var u in (now.UserMeshes ?? []).Where(u => WritableMesh(was, now, u) && !(was.UserMeshes ?? []).Any(o => MeshKey(o) == MeshKey(u) && MeshText(o) == MeshText(u))))
        {
            var (label, story, pts, quads) = (u.Label, u.Story, u.Points, u.Quads);
            // Convert Current Mesh takes the floor's own mesh option away (M1 of the tools menu set, ETABS 23.2, 2026-12-31).
            var noOption = was.AreaOn(label, story) is not null && now.AreaAssigns.Where(a => a.Label == label && a.Story == story).All(a => Text(a.Extra, "OBJMESHTYPE") is null);
            Do($"floor {label} at {story}: user mesh of {pts.Count} points, {quads.Count} quads", e =>
            {
                var at = area(label, story) ?? throw new NotSupportedException($"a user mesh on {label} at {story}, an area the file does not have");
                e.SetUserMesh(at, pts, quads);
                if (noOption) e.SetFloorMeshType(at, null);
            });
        }
        // Remove User Mesh From Shell Object: the floor stays, ETABS meshes it by itself again.
        foreach (var u in (was.UserMeshes ?? []).Where(u => !(now.UserMeshes ?? []).Any(o => o.Label == u.Label && o.Story == u.Story)
                     && now.AreaOn(u.Label, u.Story) is not null && MeshTakenOff(was, now, u)))
        {
            var (label, story) = (u.Label, u.Story);
            Do($"floor {label} at {story}: user mesh taken off",
                e => e.RemoveUserMesh(area(label, story) ?? throw new NotSupportedException($"taking the user mesh off {label} at {story}, an area the file does not have")));
        }
    }

    /// <summary>A user mesh the Engine no longer has on a floor: gone with its floor (user_mesh explode), or taken off a
    /// floor that stays (user_mesh remove, EdbEdits.RemoveUserMesh).</summary>
    static bool MeshTakenOff(StructuralModel was, StructuralModel now, UserMesh u) =>
        now.AreaOn(u.Label, u.Story) is null
        || was.Areas.Find(a => a.Label == u.Label) is { Kind: AreaKind.Floor } && now.Areas.Find(a => a.Label == u.Label) is { Kind: AreaKind.Floor };

    static string MeshKey(UserMesh u) => u.Label + "|" + u.Story;
    static string MeshText(UserMesh u) => string.Join(";", u.Points.Select(p => string.Join(",", p.Select(E2kText.Number)))) + "|" + string.Join(";", u.Quads.Select(q => string.Join(",", q)));

    /// <summary>The Engine's model under the file's story names and labels, for what goes by them: a curved edge of F12 that Auto Relabel All
    /// made F24's was taken for one straightened, and the save refused (C-e1, full test of 0.5.3, 2027-01-02).</summary>
    static StructuralModel UnderFileNames(StructuralModel was, StructuralModel now)
    {
        if ((now.Curves ?? []).Count + (now.UserMeshes ?? []).Count + (was.Curves ?? []).Count + (was.UserMeshes ?? []).Count == 0) return now;
        var copy = now;
        StructuralModel Own() => ReferenceEquals(copy, now) ? copy = Clone(now) : copy;
        if (StoryRenames(was, now).ToDictionary(r => r.To, r => r.From) is { Count: > 0 } stories)
        {
            Own();
            string Story(string s) => stories.GetValueOrDefault(s, s);
            foreach (var s in copy.Stories) s.Name = Story(s.Name);
            foreach (var a in copy.LineAssigns) a.Story = Story(a.Story);
            foreach (var a in copy.AreaAssigns) a.Story = Story(a.Story);
            foreach (var c in copy.Curves ?? []) c.Story = Story(c.Story);
            foreach (var u in copy.UserMeshes ?? []) u.Story = Story(u.Story);
        }
        var (lines, areas) = LabelRenames(was, copy);
        if (lines.Count + areas.Count == 0) return copy;
        Own();
        // Another object under a label the file's own one goes back to steps aside first.
        static Dictionary<string, string> Back(Dictionary<string, string> map, IEnumerable<string> have)
        {
            var back = map.ToDictionary(x => x.Value, x => x.Key, StringComparer.Ordinal);
            foreach (var l in have.Distinct().Where(l => map.ContainsKey(l) && !back.ContainsKey(l)).ToList()) back[l] = "CPM~" + l;
            return back;
        }
        ModelOps.RenameLabels(copy, Back(lines, copy.Lines.Select(l => l.Label)), Back(areas, copy.Areas.Select(a => a.Label)));
        return copy;
    }

    public static List<string> GeometryRefusals(StructuralModel was, StructuralModel now)
    {
        var said = new List<string>();
        string Kind(string kind, string label)
        {
            if (kind == "line") return now.Lines.Find(l => l.Label == label)?.Kind switch { LineKind.Column => "column", LineKind.Brace => "brace", _ => "beam" };
            return now.Areas.Find(a => a.Label == label) is { Kind: AreaKind.Wall } ? "wall" : "floor";
        }
        static string Key(CurveData c) => $"{c.Kind}|{c.Label}|{c.Story}|{c.Edge}";
        var (a, b) = ((was.Curves ?? []).GroupBy(Key).ToDictionary(g => g.Key, g => g.Last()), (now.Curves ?? []).GroupBy(Key).ToDictionary(g => g.Key, g => g.Last()));
        const string noCurve = "no save of the program's own shows this curve (seen: a beam's circular, multilinear, spline and one-span Bezier curve, a floor edge's, a wall's circular edges, a curved beam made straight), so its record is not known";
        foreach (var (key, c) in b)
        {
            if (a.TryGetValue(key, out var old) && CurveText(old) == CurveText(c)) continue;
            if (LevelMoved(was, c)) continue;
            if (CurveTurned(was, now, old, c)) continue;
            if (WritableCurve(now, c) || WritableAreaCurve(now, c)) continue; // CurvePlan / AreaCurvePlan write it
            var what = c.Kind == "line" ? $"{Kind("line", c.Label)} {c.Label} at {c.Story}" : $"edge {c.Edge} of {Kind("area", c.Label)} {c.Label} at {c.Story}";
            said.Add($"{(a.ContainsKey(key) ? "changing the curve of" : "curving")} {what} ({c.Type} through {c.Points.Count} points) is not written into the .EDB by the Engine yet: {noCurve}");
        }
        // A curve goes with its beam, floor or wall, as the hinges of a deleted frame do.
        bool Stands(CurveData c) => c.Kind == "line" ? now.LineOn(c.Label, c.Story) is not null : now.AreaOn(c.Label, c.Story) is not null;
        foreach (var (key, c) in a.Where(x => !b.ContainsKey(x.Key) && Stands(x.Value) && !StraightenableCurve(now, x.Value)))
            said.Add($"straightening {(c.Kind == "line" ? $"{c.Label} at {c.Story}" : $"edge {c.Edge} of {c.Label} at {c.Story}")} is not written into the .EDB by the Engine yet: {noCurve}");

        var (ma, mb) = ((was.UserMeshes ?? []).GroupBy(MeshKey).ToDictionary(g => g.Key, g => g.Last()), (now.UserMeshes ?? []).GroupBy(MeshKey).ToDictionary(g => g.Key, g => g.Last()));
        const string noMesh = "no save of the program's own has a user mesh (edits3 104, 105, 123 and 125 show the automatic mesh only), so its record is not known";
        foreach (var (key, u) in mb)
        {
            if (ma.TryGetValue(key, out var old) && MeshText(old) == MeshText(u)) continue;
            if (WritableMesh(was, now, u)) continue; // MeshPlan writes it
            said.Add($"a user mesh on {Kind("area", u.Label)} {u.Label} at {u.Story} ({u.Points.Count} points, {u.Quads.Count} quads; Merge Shells to Create User Mesh) is not written into the .EDB by the Engine yet: {noMesh}");
        }
        // A mesh whose floor is gone went with it (explode: the floor deleted, its pieces new floors); one whose floor stays
        // is taken off by MeshPlan (remove).
        foreach (var (key, u) in ma.Where(x => !mb.ContainsKey(x.Key) && !MeshTakenOff(was, now, x.Value)))
            said.Add($"taking the user mesh off {u.Label} at {u.Story} (explode or remove) is not written into the .EDB by the Engine yet: {noMesh}");
        return said;
    }
}
