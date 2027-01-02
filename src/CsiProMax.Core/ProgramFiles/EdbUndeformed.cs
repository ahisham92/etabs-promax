using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// ETABS's Modify Undeformed Geometry in its own .EDB (23.2's saves forms-054 MG0 to MG3, 2027-01-02): section 6 keeps what
/// was asked (UndeformedGeometryData), and each joint its place now (fields 7 to 9) beside its original one (10 to 12). The
/// Engine's model says the same in <see cref="UndeformedGeometry"/>.
/// </summary>
public static class EdbUndeformed
{
    internal static Value? Record(ProgramModel file) => file.Section(6).Items?.Find(v => v is { Class: "UndeformedGeometryData", Format: 2 });

    public static UndeformedGeometry? Read(ProgramModel file)
    {
        if (Record(file) is not { } r || (r.Field("Kind")!.Number == 0 && r.Field("Case")!.Text.Length == 0 && r.Field("ModeCase")!.Text.Length == 0)) return null;
        var g = new UndeformedGeometry
        {
            Kind = (int)r.Field("Kind")!.Number, Case = r.Field("Case")!.Text, Factor = r.Field("ScaleFactor")!.Double, ModeCase = r.Field("ModeCase")!.Text,
            Mode = (int)r.Field("Mode")!.Number, Largest = r.Field("MaxDisplacement")!.Double, Direction = (int)r.Field("Direction")!.Number,
        };
        if (g.Kind != 0) g.Joints = new EdbEdits(file).MovedJoints();
        return g;
    }

    public static void Take(StructuralModel m, ProgramModel file)
    {
        if (m.Target == ProgramOptions.Etabs && Read(file) is { } g) m.Undeformed = g;
    }

    static string Asked(UndeformedGeometry? g) => g is null ? "" : string.Join("|", g.Kind, g.Case, E2k.E2kText.Number(g.Factor), g.ModeCase, g.Mode, E2k.E2kText.Number(Math.Round(g.Largest, 9)), g.Direction);

    internal static bool Same(UndeformedGeometry? a, UndeformedGeometry? b)
    {
        if (Asked(a) != Asked(b)) return false;
        var was = (a?.Joints ?? []).ToDictionary(j => (j.Point, j.Story), j => j.Now);
        return (b?.Joints ?? []).TrueForAll(j => was.TryGetValue((j.Point, j.Story), out var at) && at.Zip(j.Now).All(v => Math.Abs(v.First - v.Second) <= 1e-9 * Math.Max(1, Math.Abs(v.First)))) && was.Count == (b?.Joints.Count ?? 0);
    }

    /// <summary>What the joints moved first in a file do not say yet: set on the joints as they stand at the end (objects drawn
    /// or taken away in the same save as the form's OK).</summary>
    public static IEnumerable<(string What, Action<EdbEdits> Step)> Plan(StructuralModel target, ProgramModel file)
    {
        if (target.Target != ProgramOptions.Etabs || target.Undeformed is not { } g || Record(file) is null || Same(Read(file), g)) yield break;
        yield return ("modify undeformed geometry: " + UndeformedGeometry.State(target), e => e.SetUndeformed(g, UndeformedGeometry.Near(target)));
    }

    public static IEnumerable<string> ReadBack(StructuralModel target, ProgramModel back)
    {
        if (target.Target == ProgramOptions.Etabs && target.Undeformed is { } g && Asked(Read(back)) != Asked(g)) yield return "read back: the modified undeformed geometry is not in the file as the Engine has it";
    }
}

public static partial class EdbSave
{
    /// <summary>The joints moved by Modify Undeformed Geometry go first, all at once with what stands on them, each keeping its
    /// own record as in ETABS; the rest of the save then sees a file that has them (as SaveRenamed does for names).</summary>
    static Result? SaveUndeformed(ProgramFile file, string source, StructuralModel before, StructuralModel target, string output, byte[]? shapes)
    {
        if (target.Target != ProgramOptions.Etabs || source.Length == 0) return null;
        var model = ProgramModel.Open(file);
        if (EdbUndeformed.Record(model) is null || EdbUndeformed.Same(EdbUndeformed.Read(model), target.Undeformed)) return null;
        AnalysisResults.Clear(model);
        AnalysisResults.ModelChanged(model);
        var writer = new EdbEdits(model, shapes is null ? null : ProgramModel.Open(ProgramFile.Read(shapes)));
        var what = "modify undeformed geometry: " + UndeformedGeometry.State(target);
        try { if (!writer.MoveUndeformed(target)) return null; } // nothing of it is a joint of this file: the Plan above says the rest
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or NotSupportedException) { return new Result(false, [what], [$"{what}: {e.Message}"]); }
        writer.Whole();
        var bytes = model.Write();
        var named = Path.Combine(Path.GetTempPath(), "cpm-moved-" + Guid.NewGuid().ToString("N") + Path.GetExtension(source));
        try
        {
            File.WriteAllBytes(named, bytes);
            var rest = Save(named, target, output, shapes);
            if (rest.Refused.Count > 0) return rest with { Edits = [what, .. rest.Edits] };
            if (!rest.Written)
            {
                var temp = output + ".writing";
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, output, overwrite: true);
                rest = rest with { Written = true, Saved = EdbModel.Read(ProgramFile.Read(bytes)) };
                TakeColumnBars(rest.Saved, ColumnBarNames(ProgramModel.Open(ProgramFile.Read(bytes)).Section(2)));
            }
            return rest with { Edits = [what, .. rest.Edits.Where(e => e != what)], Unproven = [.. writer.Unproven, .. (rest.Unproven ?? []).Except(writer.Unproven)] };
        }
        finally { File.Delete(named); }
    }
}

public sealed partial class EdbEdits
{
    string StoryOf(Value joint) => Stories()[(int)joint.Items![JStory].Number - 1].Field("Name")!.Text;
    static double[] NowOf(Value joint) => [joint.Items![JX].Double, joint.Items[JY].Double, joint.Items[JZ].Double];
    static double[] OriginalOf(Value joint) => [joint.Items![JX2].Double, joint.Items[JY2].Double, joint.Items[JZ2].Double];
    static double Apart(double[] a, double[] b) => a.Zip(b, (x, y) => Math.Abs(x - y)).Max();

    internal List<UndeformedGeometry.MovedJoint> MovedJoints()
    {
        var points = List(BaysSection, PointNameList, "plan points");
        return [.. List(ObjectsSection, JointList, "joints").Where(j => Is(j, "Joint", 8) && Apart(NowOf(j), OriginalOf(j)) > 1e-9 && j.Items![JStory].Number >= 1 && j.Items[JStory].Number <= Stories().Count)
            .Select(j => new UndeformedGeometry.MovedJoint { Point = points[(int)j.Items![JNumber].Number - 1].Items![1].Text, Story = StoryOf(j), Original = OriginalOf(j), Now = NowOf(j) })];
    }

    void PutUndeformed(UndeformedGeometry? g)
    {
        var r = EdbUndeformed.Record(Model) ?? throw NoTemplate("the undeformed geometry's record");
        g ??= new();
        r.Field("Kind")!.Number = g.Kind;
        SetText(r.Field("Case")!, g.Case);
        SetDouble(r.Field("ScaleFactor")!, g.Factor);
        SetText(r.Field("ModeCase")!, g.ModeCase);
        r.Field("Mode")!.Number = g.Mode;
        SetDouble(r.Field("MaxDisplacement")!, g.Largest);
        r.Field("Direction")!.Number = g.Direction;
        if (g.Kind == 2 && g.Direction is not (1 or 4)) NotProvenInEtabs("a mode shape's largest displacement along Y or Z alone (the direction's number)");
    }

    /// <summary>What was asked, and the two places of each joint that stands where the Engine has it.</summary>
    internal void SetUndeformed(UndeformedGeometry g, double near)
    {
        PutUndeformed(g);
        var moved = g.Joints.ToDictionary(j => (j.Point, j.Story));
        var points = List(BaysSection, PointNameList, "plan points");
        foreach (var j in List(ObjectsSection, JointList, "joints"))
            if (Is(j, "Joint", 8) && moved.TryGetValue((points[(int)j.Items![JNumber].Number - 1].Items![1].Text, StoryOf(j)), out var to) && Apart(NowOf(j), to.Now) <= 2 * near)
                for (var i = 0; i < 3; i++) { SetDouble(j.Items![JX + i], to.Now[i]); SetDouble(j.Items[JX2 + i], to.Original[i]); }
        Changed();
    }

    /// <summary>Every joint the form moved goes to its new place with the ends, edges, lengths, axes and areas of what stands
    /// on it. One that leaves its plan point gets a point of its own, and each bay with such a joint is a bay under the label
    /// the Engine gave: ETABS 23.2 gave C1 to C4 and B1 to B4 of two stories the labels C5 to C12 and B5 to B12 (MG2), and the joints
    /// and frames kept their names. False when no joint of this file is moved.</summary>
    internal bool MoveUndeformed(StructuralModel target)
    {
        var g = target.Undeformed;
        var near = UndeformedGeometry.Near(target);
        var joints = List(ObjectsSection, JointList, "joints");
        var points = List(BaysSection, PointNameList, "plan points");
        var stories = Stories();
        var changed = (Record: EdbUndeformed.Record(Model)!, Was: EdbUndeformed.Record(Model)!.Field("Kind")!.Number != 0);
        string NameOf(int point) => points[point - 1].Items![1].Text;

        // Where each joint goes: its row of the Engine's, found by its original place on its story, or back to that place.
        var rows = (g?.Joints ?? []).GroupBy(j => j.Story).ToDictionary(s => s.Key, s => s.ToList(), StringComparer.Ordinal);
        var from = joints.Select(NowOf).ToList();
        var (to, leaves) = (new double[]?[joints.Count], new bool[joints.Count]);
        for (var i = 0; i < joints.Count; i++)
        {
            var j = joints[i];
            if (!Is(j, "Joint", 8) || j.Items![JStory].Number is not (>= 1 and var s) || s > stories.Count) continue;
            var original = changed.Was ? OriginalOf(j) : from[i];
            var row = rows.GetValueOrDefault(StoryOf(j))?.Where(r => Apart(r.Original, original) <= near).OrderBy(r => Apart(r.Original, original)).FirstOrDefault();
            if (row is null && !changed.Was) continue;
            var (place, name) = (row?.Now ?? original, row?.Point);
            if (row is null && Apart(place, from[i]) <= 1e-9) continue;
            to[i] = place;
            if (row is not null) for (var k = 0; k < 3; k++) SetDouble(j.Items[JX2 + k], row.Original[k]);
            for (var k = 0; k < 3; k++) SetDouble(j.Items[JX + k], place[k]);
            // Its plan point: the same while it is there to a tenth of a millimetre.
            var under = stories[(int)s - 1].Field("Elevation")!.Double - place[2];
            if (Math.Abs(under) <= near) under = 0;
            bool There(Value p) => Apart([p.Field("X")!.Double, p.Field("Y")!.Double, p.Field("DZ")!.Double], [place[0], place[1], under]) <= near;
            var old = (int)j.Items[JNumber].Number;
            if (There(points[old - 1])) continue;
            name ??= target.Points.Find(p => Apart([p.X, p.Y, p.Below], [place[0], place[1], under]) <= near)?.Name;
            var at = points.FindIndex(p => There(p) && (name is null || p.Items![1].Text == name)) + 1;
            if (at == 0) at = points.FindIndex(There) + 1;
            if (at == 0) at = AppendPoint(points, place[0], place[1], name is { Length: > 0 } && !points.Exists(p => p.Items![1].Text == name) ? name : PointName(points), under);
            j.Items[JNumber].Number = at;
            orphanPoints.Add(old);
            leaves[i] = true;
        }
        if (to.All(t => t is null)) return false;

        bool Moved(Value v) => v.Number >= 1 && v.Number <= to.Length && to[v.Number - 1] is not null;
        bool Leaves(Value v) => v.Number >= 1 && v.Number <= to.Length && leaves[v.Number - 1];
        double[] By(Value v) => to[v.Number - 1] is { } t ? [.. t.Zip(from[(int)v.Number - 1], (a, b) => a - b)] : [0, 0, 0];
        double[] Place(Value v) => NowOf(joints[(int)v.Number - 1]);
        void Curve(Value curve, Value i, Value j, bool edge = false)
        {
            if (!Is(curve, "CurveData", 1) || curve.Items![4].Items is not { Count: >= 2 } xs) return;
            // A reversed member's points keep the order they were drawn in, from its end to its start (BASE's frames 31 and 138).
            if (i.Number >= 1 && j.Number >= 1 && curve.Items[5].Items is { Count: >= 1 } ys)
            {
                double Off(Value v) => Math.Abs(from[(int)v.Number - 1][0] - xs[0].Double) + Math.Abs(from[(int)v.Number - 1][1] - ys[0].Double) + (curve.Items[6].Items is { Count: >= 1 } zs ? Math.Abs(from[(int)v.Number - 1][2] - zs[0].Double) : 0);
                if (Off(j) < Off(i)) (i, j) = (j, i);
            }
            if (curve.Items[0].Number == 0) { var (a, b) = (Place(i), Place(j)); StraightCurve(curve, a[0], a[1], a[2], b[0], b[1], b[2]); }
            else UndeformedGeometry.Shift(curve.Items[0].Number == 1, xs.Count, By(i), By(j), (k, d) => { for (var x = 0; x < 3; x++) if (curve.Items[4 + x].Items!.ElementAtOrDefault(k) is { } v) SetDouble(v, v.Double + d[x]); });
            if (edge) return; // an area's edges keep these (UG1)
            if (curve.Items.ElementAtOrDefault(8)?.Items is { Count: 3 } p8) SetDouble(p8[0], 0);
            if (curve.Items.ElementAtOrDefault(9)?.Items is { Count: 3 } p9) SetDouble(p9[1], 0);
        }

        var lists = Model.Section(BaysSection).Items!;
        // A bay under the Engine's label for what now stands on other points: the old one turned into it when nothing else has it.
        var made = new Dictionary<(int List, string Bay, string Points), int>();
        var touched = new HashSet<(int List, int Bay)>();
        int Bay(int list, int bay, bool lastUser, IReadOnlyList<int> on, IReadOnlyList<(int Field, int Slot)> where, string? label)
        {
            touched.Add((list, bay));
            var key = (list, label ?? "#" + bay, string.Join("|", on));
            if (made.TryGetValue(key, out var there)) return there;
            var bays = lists[list].Items!;
            var old = bays[bay - 1];
            var letter = new string([.. old.Items![1].Text.TakeWhile(c => !char.IsAsciiDigit(c))]);
            if (label is null || bays.Exists(b => b != old && b.Items![1].Text == label)) label = NextLabel(bays, letter);
            var mine = Fresh(old);
            SetText(mine.Items![1], label);
            for (var k = 0; k < on.Count; k++) (where[k].Slot < 0 ? mine.Items[where[k].Field] : mine.Items[where[k].Field].Items![where[k].Slot]).Number = on[k];
            if (lastUser) { bays[bay - 1] = mine; there = bay; } else { bays.Add(mine); there = bays.Count; }
            made[key] = there;
            return there;
        }

        var frames = List(ObjectsSection, FrameList, "frames");
        var labels = target.LineAssigns.Select(a => (Line: target.Line(a.Label), a.Story)).Where(a => a.Line is not null).GroupBy(a => (a.Line!.PointI, a.Line.PointJ, a.Story)).ToDictionary(a => a.Key, a => a.Select(x => x.Line!.Label).Distinct().ToList());
        var going = frames.Where(f => f.Items![FJoints].Items?.Any(Leaves) == true).ToHashSet();
        var stay = frames.Where(f => !going.Contains(f)).Select(f => ((int)f.Items![8].Number, (int)f.Items[FBay].Number)).ToHashSet();
        var given = new HashSet<(int, int)>();
        foreach (var f in frames)
        {
            var t = f.Items!;
            if (t[FJoints].Items is not { Count: 2 } ends || !ends.Exists(Moved)) continue;
            Curve(t[FCurve], ends[0], ends[1]);
            var (a, b) = (Place(ends[0]), Place(ends[1]));
            var (dx, dy, dz) = (b[0] - a[0], b[1] - a[1], b[2] - a[2]);
            if (t[FCurve].Items is { } cv && cv[0].Number != 0) NotProvenInEtabs($"curved frame {t[FName].Text} with its undeformed geometry modified");
            else
            {
                SetDouble(t[FLength], Math.Sqrt(dx * dx + dy * dy + dz * dz));
                StretchedAxes(t[FAxes], dx, dy, dz, t[FAngle].Double);
            }
            // A column leaning 1.5 mm is a sloping frame to ETABS, on its column's line still; one leaning 0.6 mm is not (MG2). The 1 mm between them is ours.
            if (t[8].Number == ColumnBayList && t[FKind].Number is ColumnKind or BraceKind) t[FKind].Number = Math.Sqrt(dx * dx + dy * dy) > 10 * near ? BraceKind : ColumnKind;
            if (!going.Contains(f)) continue;
            var (list, bay) = ((int)t[8].Number, (int)t[FBay].Number);
            if (lists.ElementAtOrDefault(list)?.Items?.ElementAtOrDefault(bay - 1) is not { } old || !Is(old, "LineBay", 1)) throw NoTemplate($"the line of frame {t[FName].Text}");
            int[] on = [.. ends.Select(e => (int)joints[(int)e.Number - 1].Items![JNumber].Number)];
            var letter = old.Items![1].Text[..1];
            var label = labels.GetValueOrDefault((NameOf(on[0]), NameOf(on[1]), stories[(int)t[FStory].Number - 1].Field("Name")!.Text))?.Find(l => l.StartsWith(letter, StringComparison.Ordinal));
            t[FBay].Number = Bay(list, bay, !stay.Contains((list, bay)) && given.Add((list, bay)), on, [(4, -1), (5, -1)], label);
        }

        var shells = List(ObjectsSection, ShellList, "areas");
        int AreaListOf(Value sh) => sh.Items![SBayList].Number == NullAreaBayKind ? NullAreaBayList : sh.Items[SOpening].Number != 0 ? OpeningBayList : sh.Items[SBayList].Number == WallBayKind ? WallBayList : FloorBayList;
        var holes = SlabDefs.OpeningAreas(target).GroupBy(o => o.Area.Label).ToDictionary(o => o.Key, o => o.First().Area);
        var areaLabels = target.AreaAssigns.Select(a => (Area: target.Area(a.Label) ?? holes.GetValueOrDefault(a.Label), a.Story)).Where(a => a.Area is not null).GroupBy(a => (string.Join("|", a.Area!.PointNames), a.Story)).ToDictionary(a => a.Key, a => a.First().Area!.Label);
        var goingAreas = shells.Where(s => s.Items![SJoints].Items?.Any(Leaves) == true).ToHashSet();
        var stayAreas = shells.Where(s => !goingAreas.Contains(s)).Select(s => (AreaListOf(s), (int)s.Items![SBay].Number)).ToHashSet();
        foreach (var s in shells)
        {
            var t = s.Items!;
            if (t[SJoints].Items is not { Count: >= 3 } corners || !corners.Exists(Moved)) continue;
            if (t[SCurves].Items is { } edges && edges.Count == corners.Count)
                for (var e = 0; e < edges.Count; e++) Curve(edges[e], corners[e], corners[(e + 1) % corners.Count], edge: true);
            Shape(t, [.. corners.Select(Place)]);
            // A floor in plan and a wall along itself are as ETABS's (UG1, 2027-01-02).
            if (t[SOpening].Number != 0 || corners.Exists(c => Math.Abs(By(c)[2]) > near)) NotProvenInEtabs("openings, and areas moved up or down, with their undeformed geometry modified");
            else if (t[SKind].Number == WallKind && corners.Select(Place).ToList() is var q && q.Exists(p => q.Exists(s => Math.Abs((p[0] - q[0][0]) * (s[1] - q[0][1]) - (p[1] - q[0][1]) * (s[0] - q[0][0])) > near * Math.Max(1, Math.Abs(s[0] - q[0][0]) + Math.Abs(s[1] - q[0][1])))))
                NotProvenInEtabs("walls leaning out of their plane with their undeformed geometry modified");
            if (!goingAreas.Contains(s)) continue;
            var (list, bay) = (AreaListOf(s), (int)t[SBay].Number);
            if (lists.ElementAtOrDefault(list)?.Items?.ElementAtOrDefault(bay - 1) is not { } old || !Is(old, "AreaBay", 1) || old.Items![5].Items?.Count != corners.Count) throw NoTemplate($"the corners of area {t[SName].Text}");
            int[] on = [.. corners.Select(c => (int)joints[(int)c.Number - 1].Items![JNumber].Number)];
            var label = areaLabels.GetValueOrDefault((string.Join("|", on.Select(NameOf)), stories[(int)t[SStory].Number - 1].Field("Name")!.Text));
            t[SBay].Number = Bay(list, bay, !stayAreas.Contains((list, bay)) && given.Add((list, bay)), on, [.. on.Select((_, k) => (5, k))], label);
        }

        if (Model.Section(ObjectsSection).Items!.Count > 0)
            foreach (var k in LinkObjects())
                if (k.Items is { Count: > KJoints } f && f[KJoints].Items is { Count: >= 2 } ends && ends.Exists(Moved) && ends[0].Number != ends[1].Number)
                {
                    var (a, b) = (Place(ends[0]), Place(ends[1]));
                    var (dx, dy, dz) = (b[0] - a[0], b[1] - a[1], b[2] - a[2]);
                    var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (length <= 0) continue;
                    SetDouble(f[KLength], length);
                    SetAxes(f, dx / length, dy / length, dz / length, f[KAngle].Double);
                }
        // A bay whose objects all went onto another one's goes, the ones after it moving up.
        foreach (var (list, bay) in touched.OrderByDescending(b => b.Bay))
        {
            var on = (list is WallBayList or FloorBayList or OpeningBayList ? shells.Where(s => AreaListOf(s) == list).Select(s => s.Items![SBay]) : frames.Where(f => f.Items![8].Number == list).Select(f => f.Items![FBay])).ToList();
            if (on.Exists(v => v.Number == bay)) continue;
            lists[list].Items!.RemoveAt(bay - 1);
            foreach (var v in on) if (v.Number > bay) v.Number--;
        }
        PutUndeformed(g);
        DropOrphanPoints(joints);
        Changed();
        return true;
    }

    /// <summary>An area's sizes from its corners: a wall in its own upright plane, anything else in plan.</summary>
    void Shape(List<Value> t, double[][] at)
    {
        var (ux, uy) = (1.0, 0.0);
        var wall = t[SKind].Number == WallKind;
        if (wall)
        {
            var far = at.OrderByDescending(p => Math.Abs(p[0] - at[0][0]) + Math.Abs(p[1] - at[0][1])).First();
            // Along its bottom edge as the record's own axis 1 has it.
            var run = Math.Sqrt(Math.Pow(far[0] - at[0][0], 2) + Math.Pow(far[1] - at[0][1], 2));
            if (run <= 0) return;
            (ux, uy) = ((far[0] - at[0][0]) / run, (far[1] - at[0][1]) / run);
        }
        var plane = at.Select(p => wall ? (X: (p[0] - at[0][0]) * ux + (p[1] - at[0][1]) * uy, Y: p[2] - at[0][2]) : (X: p[0] - at[0][0], Y: p[1] - at[0][1])).ToArray();
        var shape = Polygon(plane);
        if (Math.Abs(shape.Area) <= 0) return;
        if (t[STributary].Items is { Count: 4 } tributary && plane.Length == 4)
        {
            var each = Tributary(plane);
            for (var k = 0; k < 4; k++) SetDouble(tributary[k], Math.Abs(each[k]));
        }
        SetDouble(t[SArea], Math.Abs(shape.Area));
        SetDouble(t[SPerimeter], shape.Perimeter);
        SetDouble(t[SCentreX], at[0][0] + (wall ? shape.X * ux : shape.X));
        SetDouble(t[SCentreY], at[0][1] + (wall ? shape.X * uy : shape.Y));
        SetDouble(t[SPolar], Math.Abs(shape.Polar));
        if (wall && t[SAxes].Items is { Count: 9 } ax && ax[6].Double == 0)
        {
            var side = ax[0].Double * ux + ax[3].Double * uy < 0 ? -1 : 1;
            SetDouble(ax[0], side * ux); SetDouble(ax[3], side * uy);
            var (nx, ny) = (ax[2].Double * uy - ax[5].Double * ux < 0 ? -1 : 1) is var turn ? (turn * side * uy * side, -turn * side * ux * side) : (0, 0);
            SetDouble(ax[2], nx); SetDouble(ax[5], ny);
        }
    }
}
