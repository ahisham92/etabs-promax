using System.Text.Json;

namespace CsiProMax.Model;

/// <summary>
/// The Modeler's Edit menu on the model itself: Replicate (linear, or to other stories), Move and Divide Frames, as
/// ETABS's Edit menu does them. A copy keeps everything the original has on its story: section, assignments (releases,
/// modifiers, springs, groups, pier labels, ...), loads and hinges. Pure, so the tests run it.
/// </summary>
public static partial class ModelOps
{
    static double Hyp(double a, double b) => Math.Sqrt(a * a + b * b);
    /// <summary>An object of the model on one story: a frame (line) or a slab or wall (area).</summary>
    public sealed record Obj(bool Line, string Label, string Story)
    {
        public override string ToString() => Label + "@" + Story;
    }

    /// <summary>Finds label@story among the frames, then the slabs and walls.</summary>
    /// <param name="areasFirst">A label both a frame and an area have on the story is the area's: SAP2000 numbers frames
    /// and areas apart, so frame 62 and area 62 are both on P01 (replace_floors picked the frame, 0.4.113 SAP2000 report
    /// bug 14, Ehab 2026-12-07). A command that works on areas only says so.</param>
    /// <remarks>A name may say its kind, area:1@Story1 or frame:1@Story1: a frame 1 and an area 1 on one story are two objects,
    /// and every command that took both kinds by label@story took the frame (found with the numbers new objects get, 2027-01-02).</remarks>
    public static Obj Find(StructuralModel m, string name, bool areasFirst = false)
    {
        var at = name.LastIndexOf('@');
        if (at <= 0) throw new ArgumentException($"'{name}' is not label@story.");
        var (kind, plain) = KindOf(m, name);
        if (kind.Length > 0) at = plain.LastIndexOf('@');
        var (label, story) = (plain[..at], plain[(at + 1)..]);
        if (kind.Length > 0) return (kind == "frame" ? m.LineOn(label, story) is not null : m.AreaOn(label, story) is not null) ? new Obj(kind == "frame", label, story) : throw new ArgumentException($"There is no {(kind == "frame" ? "frame" : "slab or wall")} {plain}.");
        if (areasFirst && m.AreaOn(label, story) is not null) return new Obj(false, label, story);
        if (m.LineOn(label, story) is not null) return new Obj(true, label, story);
        if (m.AreaOn(label, story) is not null) return new Obj(false, label, story);
        throw new ArgumentException($"There is no frame, slab or wall {name}.");
    }

    /// <summary>The kind a name says before its label ("frame", "area"; none is ""), and the name without it. A label the model has
    /// as it is written stays whole.</summary>
    public static (string Kind, string Name) KindOf(StructuralModel m, string name)
    {
        foreach (var kind in new[] { "area", "frame" })
            if (name.StartsWith(kind + ":", StringComparison.OrdinalIgnoreCase) && name.LastIndexOf('@') is var at && at > kind.Length + 1
                && m.LineOn(name[..at], name[(at + 1)..]) is null && m.AreaOn(name[..at], name[(at + 1)..]) is null) return (kind, name[(kind.Length + 1)..]);
        return ("", name);
    }

    /// <summary>An object's name as an answer gives it: with its kind where a frame has the same one on that story.</summary>
    public static string NameOf(StructuralModel m, Obj o) => !o.Line && m.LineOn(o.Label, o.Story) is not null ? "area:" + o : o.ToString();

    private static T Clone<T>(T x) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(x))!;

    /// <summary>
    /// Copies an object by (dx, dy) in plan onto <paramref name="toStory"/> (its own story when null), with its
    /// assignments, loads and hinges. Says no where the copy would land on the object itself or on one already there.
    /// </summary>
    public static Obj Copy(StructuralModel m, Obj o, double dx, double dy, string? toStory = null)
    {
        var story = toStory ?? o.Story;
        if (m.StoryIndex(story) < 0) throw new ArgumentException($"There is no story '{story}'.");
        var same = Math.Abs(dx) < ModelEdit.Tolerance && Math.Abs(dy) < ModelEdit.Tolerance;
        if (same && story == o.Story) throw new ArgumentException($"{o} would be copied onto itself: give dx, dy or another story.");
        return CopyMapped(m, o, story, same, (p, below) =>
        {
            if (p.Below != 0 && m.Target is ProgramOptions.Etabs or ProgramOptions.Safe) KeepsHeight(m, o, p, m.Stories[m.StoryIndex(story) - below].Name, "move");
            if (same) return p;
            KeepsHeight(m, o, p, story, "move");
            return m.PointAt(p.X + dx, p.Y + dy, p.Below);
        });
    }

    /// <summary>SAP2000 has no stories: its joints stand at any height, so what is moved, copied or reshaped there keeps its own height
    /// under the level it is read on (Ahmed 2026-12-31: every tool in SAP2000 too; an object between two levels was refused).</summary>
    private static bool AnyHeight(StructuralModel m) => m.Target == ProgramOptions.Sap2000;

    /// <summary>ETABS keeps a point set below its story as far below the story it goes to (Ahmed 2026-12-31: "fix the etabs edits
    /// refused"); one that would then stand at or under the level below is refused. SAFE is taken to do the same (not proven, 2027-01-01).</summary>
    private static void KeepsHeight(StructuralModel m, Obj o, PlanPoint p, string story, string what)
    {
        if (p.Below == 0 || AnyHeight(m)) return;
        var i = m.StoryIndex(story);
        if (story != o.Story && !m.IsBase(i) && p.Below >= m.Elevation(i) - m.Elevation(i - 1) - ModelEdit.Tolerance || story != o.Story && m.IsBase(i))
            throw new ArgumentException($"{o} has a point {p.Below} below its story ({p.Name}), which is under the bottom of {story}: {what} it to a taller story.");
    }

    /// <summary>The programs with stories whose joints may stand between two levels: ETABS, and SAFE taken to do as ETABS does (not proven,
    /// Ahmed 2027-01-01: "for safe assume and we will check later").</summary>
    private static bool BetweenLevels(StructuralModel m) => m.Target is "" or ProgramOptions.Etabs or ProgramOptions.Safe;

    /// <summary>The ETABS beams whose joints go to a height of their own when moved up by dz: those off their story's level, or put off
    /// every level by it. The rest go from level to level, as before.</summary>
    private static bool OffLevel(StructuralModel m, Obj o, double dz)
    {
        if (m.Target != ProgramOptions.Etabs || !o.Line || m.Line(o.Label) is not { Kind: LineKind.Beam, StoriesBelowI: 0 } l) return false;
        if (m.Point(l.PointI)!.Below != 0 || m.Point(l.PointJ)!.Below != 0) return true;
        var z = m.Elevation(m.StoryIndex(o.Story)) + dz;
        return !m.Levels(o.Story).Any(k => Math.Abs(m.Elevation(k) - z) <= ModelEdit.Tolerance * 10);
    }

    /// <summary>A copy of a beam (dx, dy) on in plan and dz up in ETABS: it is on the lowest story of its tower at or above both its
    /// joints, each joint as far below that level as it stands, both within the one story.</summary>
    private static Obj CopyBeamUp(StructuralModel m, Obj o, double dx, double dy, double dz, IReadOnlyList<Obj>? moved)
    {
        var l = m.Line(o.Label)!;
        var from = m.Elevation(m.StoryIndex(o.Story)) + dz;
        double zi = from - m.Point(l.PointI)!.Below, zj = from - m.Point(l.PointJ)!.Below, top = Math.Max(zi, zj), t = ModelEdit.Tolerance * 10;
        var levels = m.Levels(o.Story).OrderBy(m.Elevation).ToList();
        var to = levels.FindIndex(k => m.Elevation(k) >= top - t);
        if (to < 0 && Etabs(m)) return CopyAnyUp(m, o, dx, dy, dz);
        if (to < 0) throw new ArgumentException($"{o} moved up by {dz} would stand at Z = {top}, above the top story: add a story there first.");
        if (Math.Min(zi, zj) < (to == 0 ? m.Elevation(levels[0]) - t : m.Elevation(levels[to - 1]) + t) && Math.Abs(zi - zj) > t || Math.Min(zi, zj) < m.Elevation(levels[0]) - t)
            return Etabs(m) ? CopyAnyUp(m, o, dx, dy, dz) : throw new ArgumentException($"{o} moved up by {dz} would run from Z = {Math.Min(zi, zj)} to {top}, over more than one story or under the base: move it in the program.");
        var (level, story) = (m.Elevation(levels[to]), m.Stories[levels[to]].Name);
        PlanPoint To(PlanPoint p) { var below = level - (from - p.Below); return m.PointAt(p.X + dx, p.Y + dy, Math.Abs(below) <= t ? 0 : below); }
        if (moved is not null && Meets(m, o, To(m.Point(l.PointI)!).Name, To(m.Point(l.PointJ)!).Name, story, moved) is { } stays) return stays;
        return CopyMapped(m, o, story, false, (p, _) => To(p));
    }

    /// <summary>A beam moved onto another becomes one with it in ETABS, under the label of the one there; the other goes with all it had
    /// (M1 to M8 of refused-3, 2026-12-31). A beam that brings its own two points along: the one made later stays whole, with its
    /// section, loads and assignments. One whose points other members keep: the one there stays. With one point of each kind no save
    /// shows it. Gives the one there when it stays. One that is moved in the same step is no such beam.</summary>
    private static Obj? Meets(StructuralModel m, Obj o, string i, string j, string story, IReadOnlyList<Obj> moved)
    {
        if (m.Lines.Find(x => x.Kind == LineKind.Beam && x.StoriesBelowI == 0 && x.PointI == i && x.PointJ == j && m.LineOn(x.Label, story) is not null) is not { } there) return null;
        if (moved.Any(k => k.Line && k.Label == there.Label && k.Story == story)) return null;
        // Onto a beam of another story ETABS 23.2 leaves both as they were and says nothing (M9): said here.
        if (story != o.Story) throw new ArgumentException($"There is already a frame {there.Label}@{story} where {o} would be moved to: nothing is moved.");
        int Made(string label, string at) => m.LineAssigns.FindIndex(a => a.Label == label && a.Story == at);
        var it = new Obj(true, there.Label, story);
        var (own, on) = (m.Line(o.Label)!, m.StoryIndex(o.Story));
        bool Kept(string point) => m.LineAssigns.Any(a => (a.Label, a.Story) != (o.Label, o.Story) && m.Line(a.Label) is { } x && m.StoryIndex(a.Story) is var k && (x.PointJ == point && k - x.BelowJ == on || x.PointI == point && k - x.BelowI == on))
            || m.AreaAssigns.Any(a => m.Area(a.Label) is { } x && m.StoryIndex(a.Story) is var k && x.PointNames.Select((n, c) => n == point && k - x.StoriesBelow[c] == on).Any(y => y));
        var (keptI, keptJ) = (Kept(own.PointI), Kept(own.PointJ));
        if (keptI != keptJ) throw new ArgumentException($"{o} would land on {it}, and only one of its ends is shared with other members: which of the two beams stays is not known. Take one of them off first.");
        if (keptI || Made(there.Label, story) > Made(o.Label, o.Story)) return it;
        var place = m.Lines.IndexOf(there);
        Remove(m, it);
        if (m.Line(there.Label) is null) m.Lines.Insert(place, there);
        return null;
    }

    /// <summary>A copy of an object moved within its level or from level to level, in the place of a beam it lands on in ETABS.</summary>
    private static Obj CopyMoved(StructuralModel m, Obj o, double dx, double dy, string? toStory, IReadOnlyList<Obj> moved)
    {
        if (m.Target == ProgramOptions.Etabs && o.Line && m.Line(o.Label) is { Kind: LineKind.Beam, StoriesBelowI: 0 } l && m.StoryIndex(toStory ?? o.Story) >= 0)
        {
            PlanPoint? To(string n) { var p = m.Point(n)!; return m.Points.Find(q => Math.Abs(q.X - p.X - dx) <= ModelEdit.Tolerance && Math.Abs(q.Y - p.Y - dy) <= ModelEdit.Tolerance && Math.Abs(q.Below - p.Below) <= ModelEdit.Tolerance); }
            if (To(l.PointI) is { } i && To(l.PointJ) is { } j && (i.Name != l.PointI || j.Name != l.PointJ || (toStory ?? o.Story) != o.Story) && Meets(m, o, i.Name, j.Name, toStory ?? o.Story, moved) is { } stays) return stays;
        }
        return Copy(m, o, dx, dy, toStory);
    }

    /// <summary>Takes the object moved away off, and in ETABS the plan points below a story it leaves with nothing on them (B1, B2 and
    /// B7 of refused-3; a floor's or beam's points on the story stay as before).</summary>
    private static void RemoveMoved(StructuralModel m, Obj o)
    {
        List<string> names = m.Target != ProgramOptions.Etabs ? [] : o.Line ? m.Line(o.Label) is { } l ? [l.PointI, l.PointJ] : [] : m.Area(o.Label)?.PointNames.ToList() ?? [];
        Remove(m, o);
        names.RemoveAll(n => m.Point(n) is not { Below: not 0 });
        if (names.Count > 0) StorySpans.DropPoints(m, names);
    }

    /// <summary>A copy (dx, dy) on in plan and dz up, each joint at its own new height, whatever levels the model has.</summary>
    private static Obj CopyUp(StructuralModel m, Obj o, double dx, double dy, double dz)
    {
        var deepest = o.Line ? Math.Abs(m.Line(o.Label)!.StoriesBelowI) : m.Area(o.Label)!.StoriesBelow.DefaultIfEmpty(0).Max();
        var (from, to) = (m.StoryIndex(o.Story), Math.Max(deepest, m.PlacesOf([m.Elevation(m.StoryIndex(o.Story)) + dz])[0].Level));
        return CopyMapped(m, o, m.Stories[to].Name, false, (p, below) => m.PointAt(p.X + dx, p.Y + dy, m.Elevation(to - below) - (m.Elevation(from - below) - p.Below + dz)));
    }

    /// <summary>Whether an end or corner of the object stands at (x, y) in plan.</summary>
    public static bool HasCorner(StructuralModel m, Obj o, double x, double y) =>
        (o.Line ? [m.Line(o.Label)!.PointI, m.Line(o.Label)!.PointJ] : (IEnumerable<string>)m.Area(o.Label)!.PointNames)
        .Any(n => m.Point(n) is { } p && Math.Abs(p.X - x) <= ModelEdit.Tolerance * 10 && Math.Abs(p.Y - y) <= ModelEdit.Tolerance * 10);

    /// <summary>
    /// Draw > Reshape Object: moves the corners or ends of one object that stand at (fromX, fromY) in plan to
    /// (toX, toY), on its own story only, keeping its section, assignments, loads and hinges. A column moves whole
    /// (both its ends are at the one plan point).
    /// </summary>
    public static Obj Reshape(StructuralModel m, Obj o, double fromX, double fromY, double toX, double toY)
    {
        if (Math.Abs(fromX - toX) < ModelEdit.Tolerance && Math.Abs(fromY - toY) < ModelEdit.Tolerance) throw new ArgumentException("Give a new place for the point: it is where it was.");
        var names = o.Line ? new List<string> { m.Line(o.Label)!.PointI, m.Line(o.Label)!.PointJ } : m.Area(o.Label)!.PointNames;
        bool At(PlanPoint p) => Math.Abs(p.X - fromX) <= ModelEdit.Tolerance * 10 && Math.Abs(p.Y - fromY) <= ModelEdit.Tolerance * 10;
        if (!HasCorner(m, o, fromX, fromY)) throw new ArgumentException($"{o} has no end or corner at ({fromX}, {fromY}).");
        // An object on its own story only (every SAP2000 frame and area is) keeps its label: its end or corner goes to the
        // new place, as SAP2000's Align Points and Move keep the object's name (S00 align_joints, button test qc-1715,
        // 2026-12-06: the beams were drawn again as B3_Story1 ... and their one-end releases could not go into the .SDB).
        var alone = o.Line ? m.LineAssigns.Count(a => a.Label == o.Label) == 1 : m.AreaAssigns.Count(a => a.Label == o.Label) == 1;
        var curved = (m.Curves ?? []).Any(c => c.Label == o.Label && c.Story == o.Story) || (!o.Line && (m.UserMeshes ?? []).Any(u => u.Label == o.Label && u.Story == o.Story));
        // ETABS draws a floor or wall whose corner moved again under the next label, and the joint left behind takes its support along
        // (23.2's own C01b: F2 became F3 on a joint that was there; C02b: W1 became W2 and the base support moved, 2027-01-01).
        var again = Etabs(m) && !o.Line;
        if (alone && !again && !curved && names.Select(n => m.Point(n)).All(p => p is not null && (!At(p) || p.Below == 0 || AnyHeight(m))))
        {
            // A column's foot is on the story below: only its top, on this story, moves (the column leans).
            var foot = o.Line && (m.Line(o.Label)!.StoriesBelowI > 0 || m.Line(o.Label)!.Kind == LineKind.Column && m.Point(names[0])!.Below > m.Point(names[1])!.Below + ModelEdit.Tolerance);
            var to = names.Select((n, k) => (!foot || k == 1) && At(m.Point(n)!) ? m.PointAt(toX, toY, m.Point(n)!.Below).Name : n).ToList();
            if (o.Line)
            {
                var l = m.Line(o.Label)!;
                if (l.Kind != LineKind.Column && to[0] == to[1] && l.StoriesBelowI == 0) throw new ArgumentException($"{o} would have both its ends at one point.");
                (l.PointI, l.PointJ) = (to[0], to[1]);
                // SAFE makes a column whose top is moved in plan a brace under the next brace label (safe20-edits4/12), and its
                // file has no leaning column: the label goes with it where the model names it (its groups).
                if (m.Target == ProgramOptions.Safe && l.Kind == LineKind.Column && to[0] != to[1])
                {
                    var (was, now) = (l.Label, ModelEdit.NextName(m.Lines.Select(x => x.Label), "D"));
                    RenameLabels(m, new Dictionary<string, string> { [was] = now }, new Dictionary<string, string>());
                    foreach (var p in m.Passthrough)
                        p.Lines = p.Lines.Select(x => System.Text.RegularExpressions.Regex.Replace(x, @"(\bLINE\s+)""" + System.Text.RegularExpressions.Regex.Escape(was) + @"""", g => g.Groups[1].Value + "\"" + now + "\"")).ToList();
                    l.Kind = LineKind.Brace;
                    o = new Obj(true, now, o.Story);
                    // Its top joint moves with what it has (support, loads, groups), unless something else ends there.
                    var (top, dest) = (names[1], to[1]);
                    if (!m.LineAssigns.Exists(a => a.Story == o.Story && a.Label != now && m.Line(a.Label) is { } x && (x.PointI == top && x.StoriesBelowI == 0 || x.PointJ == top))
                        && !m.AreaAssigns.Exists(a => a.Story == o.Story && m.Area(a.Label) is { } x && x.PointNames.Contains(top)))
                    {
                        foreach (var g in m.PointAssigns.Where(a => a.Point == top && a.Story == o.Story)) g.Point = dest;
                        foreach (var x in m.PointLoads.Where(x => x.Object == top && x.Story == o.Story)) x.Object = dest;
                        foreach (var p in m.Passthrough)
                            p.Lines = p.Lines.Select(x => System.Text.RegularExpressions.Regex.Replace(x, @"(\bPOINT\s+)""" + System.Text.RegularExpressions.Regex.Escape(top) + @"""(\s+""" + System.Text.RegularExpressions.Regex.Escape(o.Story) + @""")", g => g.Groups[1].Value + "\"" + dest + "\"" + g.Groups[2].Value)).ToList();
                    }
                }
            }
            else
            {
                var a = m.Area(o.Label)!;
                if (to.Zip(a.StoriesBelow).Distinct().Count() < 3) throw new ArgumentException($"{o} would have fewer than three corners.");
                a.PointNames = to;
            }
            // The plan point left behind goes when nothing else is there, as SAFE 20.1 took it out when it saved our file
            // again (safe20-not-proven-saved.FDB, a beam's end moved onto another beam's, Ehab 2026-12-23). A floor's corner takes
            // its joint along, so nothing is left there.
            // A wall's end takes its joints along with their supports and loads, where nothing else stands on them (2027-01-01).
            if (m.Target == ProgramOptions.Safe && !o.Line && m.Area(o.Label)!.Kind == AreaKind.Wall)
            {
                foreach (var (old, at) in names.Zip(to).Where(p => p.First != p.Second).Distinct().ToList())
                {
                    if (m.Lines.Exists(l => l.PointI == old || l.PointJ == old) || m.Areas.Exists(a => a.PointNames.Contains(old))) continue;
                    foreach (var g in m.PointAssigns.Where(g => g.Point == old && !m.PointAssigns.Exists(x => x.Point == at && x.Story == g.Story)).ToList()) g.Point = at;
                    foreach (var l in m.PointLoads.Where(l => l.Object == old)) l.Object = at;
                }
                StorySpans.DropPoints(m, names.Except(to));
            }
            if (m.Target == ProgramOptions.Safe && o.Line) StorySpans.DropPoints(m, names.Except(to));
            return o;
        }
        var made = CopyMapped(m, o, o.Story, false, (p, _) =>
        {
            if (!At(p)) return p;
            KeepsHeight(m, o, p, o.Story, "reshape");
            return m.PointAt(toX, toY, p.Below);
        });
        if (made.Line) { var l = m.Line(made.Label)!; if (l.Kind != LineKind.Column && l.PointI == l.PointJ && l.StoriesBelowI == 0) { Remove(m, made); throw new ArgumentException($"{o} would have both its ends at one point."); } }
        else { var a = m.Area(made.Label)!; if (a.PointNames.Zip(a.StoriesBelow).Distinct().Count() < 3) { Remove(m, made); throw new ArgumentException($"{o} would have fewer than three corners."); } }
        var left = again ? JointsOf(m, o).Where(j => At(m.Point(j.Point)!)).Distinct().ToList() : [];
        RemoveMoved(m, o);
        if (left.Count > 0) JointsGoAlong(m, left, toX - fromX, toY - fromY, 0);
        return made;
    }

    private static Obj CopyMapped(StructuralModel m, Obj o, string story, bool same, Func<PlanPoint, int, PlanPoint> map)
    {
        PlanPoint Moved(string name, int below) => map(m.Point(name) ?? throw new ArgumentException($"{o} has a point {name} the model does not have."), below);
        if (o.Line)
        {
            var line = m.Line(o.Label)!;
            if (m.StoryIndex(story) < Math.Abs(line.StoriesBelowI)) throw new ArgumentException($"{o} runs from the story below; {story} has none below it.");
            var (i, j) = (Moved(line.PointI, line.BelowI), Moved(line.PointJ, line.BelowJ));
            var target = same ? line : m.Lines.Find(l => l.Kind == line.Kind && l.StoriesBelowI == line.StoriesBelowI && l.PointI == i.Name && l.PointJ == j.Name);
            if (target is null)
            {
                target = new LineObject { Label = ModelEdit.NextName(m.Lines.Select(l => l.Label), Prefix(line.Label, line.Kind == LineKind.Beam ? "B" : line.Kind == LineKind.Column ? "C" : "D")), Kind = line.Kind, PointI = i.Name, PointJ = j.Name, StoriesBelowI = line.StoriesBelowI };
                m.Lines.Add(target);
            }
            if (m.LineOn(target.Label, story) is not null) throw new ArgumentException($"There is already a frame {target.Label}@{story} where {o} would be copied to.");
            var assign = Clone(m.LineAssigns.First(a => a.Label == o.Label && a.Story == o.Story));
            assign.Label = target.Label; assign.Story = story;
            m.LineAssigns.Add(assign);
            foreach (var l in m.LineLoads.Where(l => l.Object == o.Label && l.Story == o.Story).ToList()) { var c = Clone(l); c.Object = target.Label; c.Story = story; m.LineLoads.Add(c); }
            var hinges = PropertyDefs.HingesOf(m, o.Label, o.Story);
            if (hinges.Count > 0) PropertyDefs.SetHinges(m, target.Label, story, hinges);
            CarryCurves(m, "line", o, target.Label, story, [line.PointI, line.PointJ], [i.Name, j.Name]);
            return new Obj(true, target.Label, story);
        }
        var area = m.Area(o.Label)!;
        if (area.StoriesBelow.Any(b => b > 0) && m.StoryIndex(story) < area.StoriesBelow.Max()) throw new ArgumentException($"{o} runs from the story below; {story} has none below it.");
        var names = area.PointNames.Select((p, k) => Moved(p, area.StoriesBelow[k]).Name).ToList();
        var a2 = same ? area : m.Areas.Find(a => a.Kind == area.Kind && a.PointNames.SequenceEqual(names) && a.StoriesBelow.SequenceEqual(area.StoriesBelow));
        if (a2 is null)
        {
            a2 = new AreaObject { Label = ModelEdit.NextName(m.Areas.Select(a => a.Label), Prefix(area.Label, area.Kind == AreaKind.Wall ? "W" : "F")), Kind = area.Kind, PointNames = names, StoriesBelow = [.. area.StoriesBelow] };
            m.Areas.Add(a2);
        }
        if (m.AreaOn(a2.Label, story) is not null) throw new ArgumentException($"There is already a slab or wall {a2.Label}@{story} where {o} would be copied to.");
        var aa = Clone(m.AreaAssigns.First(a => a.Label == o.Label && a.Story == o.Story));
        aa.Label = a2.Label; aa.Story = story;
        m.AreaAssigns.Add(aa);
        foreach (var l in m.AreaLoads.Where(l => l.Object == o.Label && l.Story == o.Story).ToList()) { var c = Clone(l); c.Object = a2.Label; c.Story = story; m.AreaLoads.Add(c); }
        CarryCurves(m, "area", o, a2.Label, story, area.PointNames, names);
        return new Obj(false, a2.Label, story);
    }

    /// <summary>A copied, moved or reshaped object keeps its curves (and a shell its user mesh): moved with it where every
    /// point moved alike, else with the ends put where the object's ends now are and the points between kept.</summary>
    private static void CarryCurves(StructuralModel m, string kind, Obj o, string label, string story, IReadOnlyList<string> was, IReadOnlyList<string> now)
    {
        var curves = (m.Curves ?? []).Where(c => c.Kind == kind && c.Label == o.Label && c.Story == o.Story).ToList();
        var meshes = kind == "area" ? (m.UserMeshes ?? []).Where(u => u.Label == o.Label && u.Story == o.Story).ToList() : [];
        if (curves.Count == 0 && meshes.Count == 0) return;
        var dz = m.Elevation(m.StoryIndex(story)) - m.Elevation(m.StoryIndex(o.Story));
        var shifts = was.Zip(now, (a, b) => (A: m.Point(a)!, B: m.Point(b)!)).Select(x => (X: x.B.X - x.A.X, Y: x.B.Y - x.A.Y)).ToList();
        var uniform = shifts.All(d => Math.Abs(d.X - shifts[0].X) <= ModelEdit.Tolerance && Math.Abs(d.Y - shifts[0].Y) <= ModelEdit.Tolerance);
        if (label == o.Label && story == o.Story && uniform && Math.Abs(shifts[0].X) <= ModelEdit.Tolerance && Math.Abs(shifts[0].Y) <= ModelEdit.Tolerance) return;
        foreach (var c in curves)
        {
            CurveData made;
            if (uniform) made = EtabsObjects.Moved(c, label, story, shifts[0].X, shifts[0].Y, dz);
            else
            {
                made = EtabsObjects.Moved(c, label, story, 0, 0, dz);
                var (si, sj) = kind == "line" ? (shifts[0], shifts[1]) : (shifts[c.Edge - 1], shifts[c.Edge % shifts.Count]);
                var jAt = c.Type == "Circular Curve" ? 1 : made.Points.Count - 1;
                made.Points[0] = [made.Points[0][0] + si.X, made.Points[0][1] + si.Y, made.Points[0][2]];
                made.Points[jAt] = [made.Points[jAt][0] + sj.X, made.Points[jAt][1] + sj.Y, made.Points[jAt][2]];
            }
            m.Curves!.Add(made);
        }
        foreach (var u in meshes)
            if (uniform) m.UserMeshes!.Add(new UserMesh { Label = label, Story = story, Extra = [.. u.Extra], Quads = u.Quads.Select(q => q.ToArray()).ToList(),
                Points = u.Points.Select(p => new[] { p[0] + shifts[0].X, p[1] + shifts[0].Y, p[2] + dz }).ToList() });
        // A shell reshaped loses its user mesh, which no longer fits it; ETABS meshes it again by itself.
    }

    /// <summary>The letters a label starts with (B12 gives B), or the kind's own when it has none.</summary>
    private static string Prefix(string label, string fallback)
    {
        var p = new string(label.TakeWhile(char.IsLetter).ToArray());
        return p.Length > 0 ? p : fallback;
    }

    /// <summary>Takes an object off its story: its assignment, loads and hinges; the object itself when no story has it any more.</summary>
    public static void Remove(StructuralModel m, Obj o)
    {
        m.Curves?.RemoveAll(c => c.Kind == (o.Line ? "line" : "area") && c.Label == o.Label && c.Story == o.Story);
        if (m.Curves is { Count: 0 }) m.Curves = null;
        if (!o.Line) { m.UserMeshes?.RemoveAll(u => u.Label == o.Label && u.Story == o.Story); if (m.UserMeshes is { Count: 0 }) m.UserMeshes = null; }
        if (o.Line)
        {
            PropertyDefs.SetHinges(m, o.Label, o.Story, []);
            m.LineAssigns.RemoveAll(a => a.Label == o.Label && a.Story == o.Story);
            m.LineLoads.RemoveAll(l => l.Object == o.Label && l.Story == o.Story);
            if (!m.LineAssigns.Exists(a => a.Label == o.Label)) m.Lines.RemoveAll(l => l.Label == o.Label);
        }
        else
        {
            m.AreaAssigns.RemoveAll(a => a.Label == o.Label && a.Story == o.Story);
            m.AreaLoads.RemoveAll(l => l.Object == o.Label && l.Story == o.Story);
            if (!m.AreaAssigns.Exists(a => a.Label == o.Label)) m.Areas.RemoveAll(a => a.Label == o.Label);
        }
        // A group no longer holds the object, as ETABS takes a deleted object out of its groups: a line left behind would
        // put the next object given the same label into the group (replace_floors took F57 off LVL 02-TOC, Auto Relabel
        // gave F57 to a new floor, and it joined group Drop: every-button rerun 2026-12-06).
        var (type, label, story) = (o.Line ? "LINE" : "AREA", o.Label, o.Story);
        foreach (var raw in m.Passthrough.Where(r => r.Heading == GroupDefs.Heading))
            raw.Lines.RemoveAll(l => E2k.E2kText.Tokenize(l) is { Count: 5 } t && t[0] == "GROUP" && t[2] == type
                && E2k.E2kText.Unquote(t[3]) == label && E2k.E2kText.Unquote(t[4]) == story);
    }

    /// <summary>Edit > Replicate, Linear: <paramref name="number"/> copies of each object, each (dx, dy) on from the last.</summary>
    public static List<Obj> ReplicateLinear(StructuralModel m, IReadOnlyList<Obj> objects, double dx, double dy, int number)
    {
        if (number is < 1 or > 100) throw new ArgumentException("The number of copies is from 1 to 100.");
        if (Math.Abs(dx) < ModelEdit.Tolerance && Math.Abs(dy) < ModelEdit.Tolerance) throw new ArgumentException("Give dx or dy: copies in the same place would lie on the objects.");
        var made = new List<Obj>();
        for (var n = 1; n <= number; n++)
            foreach (var o in objects) made.Add(Copy(m, o, dx * n, dy * n));
        return made;
    }

    /// <summary>Edit > Replicate, Story: each object onto each story given, in the same place in plan.</summary>
    public static List<Obj> ReplicateStories(StructuralModel m, IReadOnlyList<Obj> objects, IReadOnlyList<string> stories)
    {
        if (stories.Count == 0) throw new ArgumentException("Give the stories to replicate to.");
        var made = new List<Obj>();
        foreach (var s in stories)
            foreach (var o in objects.Where(o => o.Story != s))
            {
                made.Add(Copy(m, o, 0, 0, s));
                // ETABS 23.2 writes insertion point 8 on such a copy of a beam between two levels that had none said (B4 of refused-3).
                if (m.Target == ProgramOptions.Etabs && o.Line && m.Line(o.Label) is { Kind: LineKind.Beam } l && m.Point(l.PointI)!.Below != 0
                    && m.LineAssigns.First(a => a.Label == l.Label && a.Story == s) is var copy && PropertyDefs.Value(copy.Extra, "CARDINALPT") is null)
                    PropertyDefs.Put(copy.Extra, "CARDINALPT", "8");
            }
        if (made.Count == 0) throw new ArgumentException("Each object is already on the stories given: name other stories to replicate to.");
        return made;
    }

    /// <summary>Edit > Move: each object (dx, dy) in plan, keeping what it has.</summary>
    public static List<Obj> Move(StructuralModel m, IReadOnlyList<Obj> objects, double dx, double dy)
    {
        if (Math.Abs(dx) < ModelEdit.Tolerance && Math.Abs(dy) < ModelEdit.Tolerance) throw new ArgumentException("Give dx or dy to move by.");
        var made = objects.Select(o => CopyMoved(m, o, dx, dy, null, objects)).ToList();
        foreach (var o in objects) RemoveMoved(m, o);
        return made;
    }

    /// <summary>The second frames of a part of a cut frame keep their releases and offsets only at the frame's own ends, as the first does.</summary>
    private static void SecondEnds(LineAssign part, bool first, bool last)
    {
        foreach (var s in part.Seconds ?? [])
        {
            var x = new LineAssign { Extra = s.Extra };
            var (i, j) = PropertyDefs.ReleasesOf(x);
            PropertyDefs.SetReleases(x, first ? i : [], last ? j : []);
            PartOffsets(x.Extra, first, last);
        }
    }

    /// <summary>A part of a cut frame keeps an end offset only at the frame's own end. The programs give both ends or neither, so
    /// the new end of the first and last part is 0 where the frame had lengths of its own: B1 of Model-A cut in two read back
    /// LENGTHOFFI 0 LENGTHOFFJ 0 where the Engine had one of them (2026-12-24).</summary>
    private static void PartOffsets(List<List<string>> extra, bool first, bool last)
    {
        var both = PropertyDefs.Value(extra, "LENGTHOFFI") is not null && PropertyDefs.Value(extra, "LENGTHOFFJ") is not null;
        foreach (var (word, own, other) in new[] { ("LENGTHOFFI", first, last), ("LENGTHOFFJ", last, first) })
            if (!own) { if (both && other) PropertyDefs.Put(extra, word, "0"); else PropertyDefs.Remove(extra, word); }
    }

    /// <summary>
    /// Edit > Edit Frames > Divide Frames: a beam into <paramref name="parts"/> equal beams, each keeping the section and
    /// assignments; uniform loads go on every part. A load at a place along the beam (a point or trapezoidal load) cannot
    /// be shared out, so a beam with one is left whole and said.
    /// </summary>
    public static List<Obj> Divide(StructuralModel m, Obj o, int parts)
    {
        if (parts is < 2 or > 20) throw new ArgumentException("A frame is divided into 2 to 20 parts.");
        return DivideAt(m, o, Enumerable.Range(1, parts - 1).Select(k => (double)k / parts).ToList());
    }

    /// <summary>
    /// Edit > Edit Frames > Divide Frames at places along a beam, each a fraction of its length from its I end (0 to 1,
    /// ends left out): Break at Intersections with Selected Frames and Joints, or with Visible Grid Lines.
    /// </summary>
    public static List<Obj> DivideAt(StructuralModel m, Obj o, IReadOnlyList<double> at)
    {
        var cuts = at.Where(t => t > 1e-6 && t < 1 - 1e-6).OrderBy(t => t).Aggregate(new List<double>(), (l, t) => { if (l.Count == 0 || t - l[^1] > 1e-6) l.Add(t); return l; });
        if (cuts.Count == 0) throw new ArgumentException($"Nothing crosses {o} between its ends: it stays whole.");
        var parts = cuts.Count + 1;
        if (!o.Line) throw new ArgumentException($"{o} is a slab or wall; Divide Frames divides frames.");
        var line = m.Line(o.Label)!;
        // ETABS divides columns and braces as well, and shares out what lies along the frame (DIV1 of refused-5, 2027-01-01).
        var etabs = Shares(m);
        if (line.Kind != LineKind.Beam && !etabs) throw new ArgumentException($"{o} is a {line.Kind.ToString().ToLowerInvariant()}; the Modeler divides beams (a column or brace is divided at its stories).");
        var loads = m.LineLoads.Where(l => l.Object == o.Label && l.Story == o.Story).ToList();
        if (loads.FirstOrDefault(l => etabs ? !Placed(l) : !WholeLength(l)) is { } placed)
            throw new ArgumentException($"{o} has a {E2k.E2kText.Unquote(E2k.E2kText.Value(placed.Tokens, "TYPE") ?? "")} load at a place along it, which cannot be shared out between the parts: take it off first, or divide it in the program.");
        if (!etabs && PropertyDefs.HingesOf(m, o.Label, o.Story).Count > 0) throw new ArgumentException($"{o} has hinges at places along it: take them off first.");
        var (i, j) = (m.Point(line.PointI)!, m.Point(line.PointJ)!);
        var assign = m.LineAssigns.First(a => a.Label == o.Label && a.Story == o.Story);
        // A curved beam is divided along its curve, each part a curve of the same kind (ETABS's Divide Frames on a curved beam).
        var curve = EtabsObjects.Curve(m, "line", o.Label, o.Story);
        var arc = curve is not null && curve.Type is SapCurve.CircularArc3rdPoint or SapCurve.PlanarRadius; // SAP2000's own
        // A spline or a Bezier curve becomes a multilinear curve, cut where ETABS cuts it.
        var bents = curve is { Type: "Spline Curve" or "Bezier Curve", Points.Count: > 1 } ? EtabsObjects.Cut(curve, cuts, m.FromMetres(OwnM(m)), 0.3048 / OwnM(m)) : null;
        if (curve is not null && !arc && bents is null && curve.Type != "Circular Curve" && curve.Type != "Multilinear Curve")
            throw new ArgumentException($"{o} is a {curve.Type.ToLowerInvariant()}: change it to a circular or multilinear curve to divide it (Modify/Show Frame Type).");
        double[] Along(double t) => bents is not null ? bents[cuts.IndexOf(t)].Points[^1] : curve is null ? [i.X + (j.X - i.X) * t, i.Y + (j.Y - i.Y) * t] : EtabsObjects.At(curve, t);
        CurveData Bent(int k, string label) { if (bents is null) return EtabsObjects.Part(curve!, label, k == 0 ? 0 : cuts[k - 1], k == cuts.Count ? 1 : cuts[k]); bents[k].Label = label; return bents[k]; }
        // The new joints lie on the frame: one below its level (any SAP2000 frame between two levels) was cut at the level itself (2026-12-31).
        var onStory = m.StoryIndex(o.Story);
        var (levelI, levelJ) = (onStory - line.BelowI, onStory - line.BelowJ);
        // Each joint of the parts, with its story: one between two levels hangs under the level above it.
        List<(PlanPoint Point, int Level)> places = [];
        if (arc)
        {
            var spots = cuts.Select(t => SapCurve.At(curve!, t)).ToList();
            var held = m.PlacesOf([.. spots.Select(q => q[2])]);
            places = [(i, levelI), .. spots.Select((q, k) => (m.PointAt(q[0], q[1], held[k].Below), held[k].Level)), (j, levelJ)];
        }
        else if (etabs && line.Kind != LineKind.Beam || levelI != levelJ)
        {
            var (zi, zj) = (m.Elevation(levelI) - i.Below, m.Elevation(levelJ) - j.Below);
            var own = m.PlacesOf([.. cuts.Select(t => zi + (zj - zi) * t)]);
            places = [(i, levelI), .. cuts.Select((t, k) => Along(t) is var q ? (m.PointAt(q[0], q[1], own[k].Below), own[k].Level) : default), (j, levelJ)];
        }
        var points = places.Count > 0 ? places.Select(p => p.Point).ToList() : Enumerable.Range(0, parts + 1).Select(k => k == 0 ? i : k == parts ? j : Along(cuts[k - 1]) is var q ? m.PointAt(q[0], q[1], i.Below + (j.Below - i.Below) * cuts[k - 1]) : null!).ToList();
        var bounds = new[] { 0.0 }.Concat(cuts).Append(1.0).ToList();
        var (ri, rj) = PropertyDefs.ReleasesOf(assign);
        var made = new List<Obj>();
        for (var k = 0; k < parts; k++)
        {
            if (etabs)
            {
                (string, int) At(int n) => places.Count > 0 ? (places[n].Point.Name, places[n].Level) : (points[n].Name, onStory);
                var (on, story) = LineBetween(m, line, At(k), At(k + 1));
                var piece = Clone(assign); (piece.Label, piece.Story) = (on.Label, story);
                PropertyDefs.SetReleases(piece, k == 0 ? ri : [], k == parts - 1 ? rj : []);
                PartOffsets(piece.Extra, k == 0, k == parts - 1);
                RowOffsets(piece, k == 0, k == parts - 1);
                SecondEnds(piece, k == 0, k == parts - 1);
                m.LineAssigns.Add(piece);
                var (from, to) = (bounds[k], bounds[k + 1]);
                foreach (var l in loads) if (Between(l, from, to) is { } share) { (share.Object, share.Story) = (on.Label, story); m.LineLoads.Add(share); }
                if (curve is not null) { var bent = arc ? SapCurve.Part(curve, on.Label, story, from, to) : Bent(k, on.Label); bent.Story = story; m.Curves!.Add(bent); }
                var it = new Obj(true, on.Label, story);
                // SAP2000's own divide takes a frame's hinges off every part (N1 of refusals-sap; the owner chose the same, 2027-01-01). ETABS keeps each at its place.
                Func<double, double?> where = m.Target == ProgramOptions.Sap2000 ? _ => null : d => d <= to + 1e-9 && (d > from + 1e-9 || from == 0) ? Math.Min(1, (d - from) / (to - from)) : null;
                PutHinges(m, it, HingesAt(m, o, where));
                PlaceRows(piece, (assign, where));
                made.Add(it);
                continue;
            }
            var part = new LineObject { Label = ModelEdit.NextName(m.Lines.Select(l => l.Label), Prefix(line.Label, "B")), Kind = LineKind.Beam, PointI = points[k].Name, PointJ = points[k + 1].Name };
            m.Lines.Add(part);
            var a = Clone(assign); a.Label = part.Label;
            // The end releases stay at the beam's own ends.
            PropertyDefs.SetReleases(a, k == 0 ? ri : [], k == parts - 1 ? rj : []);
            PartOffsets(a.Extra, k == 0, k == parts - 1);
            SecondEnds(a, k == 0, k == parts - 1);
            m.LineAssigns.Add(a);
            foreach (var l in loads) { var c = Clone(l); c.Object = part.Label; m.LineLoads.Add(c); }
            if (curve is not null) m.Curves!.Add(Bent(k, part.Label));
            made.Add(new Obj(true, part.Label, o.Story));
        }
        Remove(m, o);
        return made;
    }

    /// <summary>The metres in the length unit the model is kept in, also while the Engine shows it in another: ETABS draws a curve in its model's own.</summary>
    static double OwnM(StructuralModel m) => ModelUnits.LengthM(m.OwnLength ?? m.Units.Length) is { } l && l > 0 ? l : 1;

    /// <summary>A load that lies on the whole length, so each part of a divided frame takes it as it is: a uniform one, or a
    /// temperature, which the program's text calls TEMP (Model-A's beam B1 could not be divided for it, 2026-12-24).</summary>
    static bool WholeLength(ObjectLoad l) => E2k.E2kText.Unquote(E2k.E2kText.Value(l.Tokens, "TYPE") ?? "").ToUpperInvariant() is "UNIFF" or "TEMP" or "TEMPERATURE" || EvenTrapezoid(l);

    /// <summary>A trapezoidal load of one value from end to end, as ETABS keeps a distributed load given through its API: each part of the
    /// divided beam has it whole (B5 of refused-3, 2026-12-31).</summary>
    static bool EvenTrapezoid(ObjectLoad l)
    {
        double? N(string word) => E2k.E2kText.Value(l.Tokens, word) is { } v && E2k.E2kText.TryNumber(v, out var n) ? n : null;
        return E2k.E2kText.Unquote(E2k.E2kText.Value(l.Tokens, "TYPE") ?? "").Equals("TRAPF", StringComparison.OrdinalIgnoreCase)
            && N("FSTART") is { } a && N("FEND") == a && N("RDSTART") == 0 && N("RDEND") == 1 && l.Tokens.Count(t => t.Equals("FSTART", StringComparison.OrdinalIgnoreCase)) == 1;
    }

    /// <summary>
    /// Edit > Edit Frames > Divide Frames, Break at Intersections with Story Levels: a column or brace that spans more
    /// than one story becomes one per story, each from a level to the next, keeping the section and assignments;
    /// uniform loads go on every part, end releases and offsets stay at the frame's own ends. A part takes the object
    /// already standing on its story with the same ends and kind, as ETABS keeps one object over many stories.
    /// </summary>
    public static List<Obj> DivideAtLevels(StructuralModel m, Obj o)
    {
        if (!o.Line) throw new ArgumentException($"{o} is a slab or wall; Divide Frames divides frames.");
        var line = m.Line(o.Label)!;
        var n = Math.Abs(line.StoriesBelowI);
        if (n < 2) throw new ArgumentException($"{o} spans one story: no story level lies between its ends.");
        if (Shares(m))
        {
            var at = m.StoryIndex(o.Story);
            double zi = m.Elevation(at - line.BelowI) - m.Point(line.PointI)!.Below, zj = m.Elevation(at - line.BelowJ) - m.Point(line.PointJ)!.Below;
            return DivideAt(m, o, Enumerable.Range(1, n - 1).Select(k => (m.Elevation(at - k) - zi) / (zj - zi)).ToList());
        }
        var loads = m.LineLoads.Where(l => l.Object == o.Label && l.Story == o.Story).ToList();
        if (loads.FirstOrDefault(l => !WholeLength(l)) is { } placed)
            throw new ArgumentException($"{o} has a {E2k.E2kText.Unquote(E2k.E2kText.Value(placed.Tokens, "TYPE") ?? "")} load at a place along it, which cannot be shared out between the parts: take it off first, or divide it in the program.");
        if (PropertyDefs.HingesOf(m, o.Label, o.Story).Count > 0) throw new ArgumentException($"{o} has hinges at places along it: take them off first.");
        var top = m.StoryIndex(o.Story);
        var (i, j) = (m.Point(line.PointI)!, m.Point(line.PointJ)!);
        double zb = m.Elevation(top - n) - i.Below, zt = m.Elevation(top) - j.Below; // each end where it stands, also one set below its level
        PlanPoint At(int level)
        {
            if (level == top - n) return i;
            if (level == top) return j;
            var t = (m.Elevation(level) - zb) / (zt - zb);
            return m.PointAt(i.X + (j.X - i.X) * t, i.Y + (j.Y - i.Y) * t);
        }
        var assign = m.LineAssigns.First(a => a.Label == o.Label && a.Story == o.Story);
        var (ri, rj) = PropertyDefs.ReleasesOf(assign);
        var made = new List<Obj>();
        for (var k = 0; k < n; k++)
        {
            var (pi, pj, story) = (At(top - n + k), At(top - n + k + 1), m.Stories[top - n + k + 1].Name);
            var part = m.Lines.Find(l => l.Kind == line.Kind && l.StoriesBelowI == 1 && l.PointI == pi.Name && l.PointJ == pj.Name);
            if (part is null)
            {
                part = new LineObject { Label = ModelEdit.NextName(m.Lines.Select(l => l.Label), Prefix(line.Label, line.Kind == LineKind.Column ? "C" : "D")), Kind = line.Kind, PointI = pi.Name, PointJ = pj.Name, StoriesBelowI = 1, Extra = [.. line.Extra] };
                m.Lines.Add(part);
            }
            if (m.LineOn(part.Label, story) is not null) throw new ArgumentException($"{part.Label}@{story} already stands where a part of {o} would go.");
            var a = Clone(assign); a.Label = part.Label; a.Story = story;
            // The end releases and offsets stay at the frame's own ends.
            PropertyDefs.SetReleases(a, k == 0 ? ri : [], k == n - 1 ? rj : []);
            PartOffsets(a.Extra, k == 0, k == n - 1);
            SecondEnds(a, k == 0, k == n - 1);
            m.LineAssigns.Add(a);
            foreach (var l in loads) { var c = Clone(l); c.Object = part.Label; c.Story = story; m.LineLoads.Add(c); }
            made.Add(new Obj(true, part.Label, story));
        }
        Remove(m, o);
        return made;
    }

    /// <summary>
    /// Edit > Edit Shells > Divide Shells, Walls and Ramps at Story Levels: a wall or ramp that spans more than one
    /// story becomes one per story, the part of it between each level and the next (its corners on the levels),
    /// keeping the section, assignments and loads. A part takes the object already standing on its story with the
    /// same corners, as ETABS keeps one object over many stories.
    /// </summary>
    public static List<Obj> DivideAreaAtLevels(StructuralModel m, Obj o)
    {
        if (o.Line) throw new ArgumentException($"{o} is a frame; Divide Shells divides walls and ramps at the levels.");
        var area = m.Area(o.Label)!;
        var top = m.StoryIndex(o.Story);
        var levels = area.StoriesBelow.Select(b => top - b).ToList();
        int lo = levels.Min(), hi = levels.Max();
        if (hi - lo < 2) throw new ArgumentException($"{o} spans one story: no story level lies between its corners.");
        var corners = area.PointNames.Select((n, k) => { var p = m.Point(n)!; return (p.X, p.Y, Z: m.Elevation(levels[k]) - p.Below); }).ToList();
        var assign = m.AreaAssigns.First(a => a.Label == o.Label && a.Story == o.Story);
        var loads = m.AreaLoads.Where(l => l.Object == o.Label && l.Story == o.Story).ToList();
        // The outline's part on one side of a level (Sutherland-Hodgman), a new corner where an edge crosses it.
        static List<(double X, double Y, double Z)> Side(List<(double X, double Y, double Z)> poly, double z, bool above)
        {
            var kept = new List<(double X, double Y, double Z)>();
            for (var i = 0; i < poly.Count; i++)
            {
                var (a, b) = (poly[i], poly[(i + 1) % poly.Count]);
                bool ina = above ? a.Z >= z - 1e-6 : a.Z <= z + 1e-6, inb = above ? b.Z >= z - 1e-6 : b.Z <= z + 1e-6;
                if (ina) kept.Add(a);
                if (ina != inb) { var t = (z - a.Z) / (b.Z - a.Z); kept.Add((a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, z)); }
            }
            return kept.Where((c, i) => { var n = kept[(i + 1) % kept.Count]; return Math.Abs(c.X - n.X) + Math.Abs(c.Y - n.Y) + Math.Abs(c.Z - n.Z) > 1e-6; }).ToList();
        }
        var made = new List<Obj>();
        for (var k = lo; k < hi; k++)
        {
            var (z0, z1) = (m.Elevation(k), m.Elevation(k + 1));
            // A corner set below or above the outline's last level stays with the part next to it.
            var part = corners;
            if (k > lo) part = Side(part, z0, true);
            if (k < hi - 1) part = Side(part, z1, false);
            if (part.Count < 3) continue;
            // Each part starts at the first corner of its bottom edge, as a wall's outline does (i j j i, 1 1 0 0).
            bool Low(int i) { var z = part[(i + part.Count) % part.Count].Z; return z1 - z > z - z0; }
            var first = Enumerable.Range(0, part.Count).FirstOrDefault(i => Low(i) && !Low(i - 1));
            part = [.. part.Skip(first), .. part.Take(first)];
            var below = part.Select((_, i) => Low(i) ? 1 : 0).ToList();
            var names = part.Select((c, i) => m.PointAt(c.X, c.Y, (Low(i) ? z0 : z1) - c.Z).Name).ToList();
            var story = m.Stories[k + 1].Name;
            var obj = m.Areas.Find(a => a.Kind == area.Kind && a.PointNames.SequenceEqual(names) && a.StoriesBelow.SequenceEqual(below));
            if (obj is null)
            {
                obj = new AreaObject { Label = ModelEdit.NextName(m.Areas.Select(a => a.Label), Prefix(area.Label, area.Kind == AreaKind.Wall ? "W" : "F")), Kind = area.Kind, PointNames = names, StoriesBelow = below, Extra = [.. area.Extra] };
                m.Areas.Add(obj);
            }
            if (m.AreaOn(obj.Label, story) is not null) throw new ArgumentException($"{obj.Label}@{story} already stands where a part of {o} would go.");
            var aa = Clone(assign); aa.Label = obj.Label; aa.Story = story;
            m.AreaAssigns.Add(aa);
            foreach (var l in loads) { var c = Clone(l); c.Object = obj.Label; c.Story = story; m.AreaLoads.Add(c); }
            made.Add(new Obj(false, obj.Label, story));
        }
        if (made.Count < 2) throw new ArgumentException($"{o} has no part on more than one story: it stays whole.");
        Remove(m, o);
        return made;
    }

    /// <summary>A copy of an object with each plan point put where <paramref name="f"/> says, onto <paramref name="story"/>.</summary>
    public static Obj CopyTo(StructuralModel m, Obj o, Func<double, double, (double X, double Y)> f, string story)
    {
        if (m.StoryIndex(story) < 0) throw new ArgumentException($"There is no story '{story}'.");
        return CopyMapped(m, o, story, false, (p, _) =>
        {
            KeepsHeight(m, o, p, story, "copy");
            var (x, y) = f(p.X, p.Y);
            return m.PointAt(x, y, p.Below);
        });
    }

    /// <summary>Edit > Replicate, Radial: <paramref name="number"/> copies turned about (cx, cy), each <paramref name="angle"/> degrees on from the last.</summary>
    public static List<Obj> ReplicateRadial(StructuralModel m, IReadOnlyList<Obj> objects, double cx, double cy, double angle, int number)
    {
        if (number is < 1 or > 100) throw new ArgumentException("The number of copies is from 1 to 100.");
        if (Math.Abs(angle % 360) < 1e-9) throw new ArgumentException("Give an angle that is not a whole turn: copies in the same place would lie on the objects.");
        var made = new List<Obj>();
        for (var n = 1; n <= number; n++)
        {
            var t = angle * n * Math.PI / 180; var (c, s) = (Math.Cos(t), Math.Sin(t));
            foreach (var o in objects) made.Add(CopyTo(m, o, (x, y) => (cx + (x - cx) * c - (y - cy) * s, cy + (x - cx) * s + (y - cy) * c), o.Story));
        }
        return made;
    }

    /// <summary>Edit > Replicate, Mirror: a copy of each object mirrored about the plan line through (x1, y1) and (x2, y2).</summary>
    public static List<Obj> ReplicateMirror(StructuralModel m, IReadOnlyList<Obj> objects, double x1, double y1, double x2, double y2)
    {
        var (dx, dy) = (x2 - x1, y2 - y1); var l2 = dx * dx + dy * dy;
        if (l2 < ModelEdit.Tolerance * ModelEdit.Tolerance) throw new ArgumentException("The mirror line needs two points apart.");
        (double, double) F(double x, double y) { var t = ((x - x1) * dx + (y - y1) * dy) / l2; var (px, py) = (x1 + t * dx, y1 + t * dy); return (2 * px - x, 2 * py - y); }
        var made = objects.Select(o => CopyTo(m, o, F, o.Story)).ToList();
        // A slab or wall mirrored runs its corners the other way round; turn them back so its local 3 axis keeps its side.
        foreach (var o in made.Where(o => !o.Line)) { var a = m.Area(o.Label)!; if (m.AreaAssigns.Count(x => x.Label == o.Label) == 1) 
            {
                a.PointNames.Reverse(); a.StoriesBelow.Reverse();
                var n = a.PointNames.Count;
                foreach (var x in m.AreaAssigns.Where(x => x.Label == o.Label)) AssignTables.RenumberEdges(x, e => e == n ? n : n - e); // the edge keeps its release
            } }
        return made;
    }

    /// <summary>
    /// Edit > Move Joints/Frames/Shells: each object (dx, dy) in plan and dz up, keeping what it has. The model's objects
    /// stand on stories, so dz must take each object to another story's level; an ETABS beam may stop between two.
    /// </summary>
    public static List<Obj> Move(StructuralModel m, IReadOnlyList<Obj> objects, double dx, double dy, double dz)
    {
        if (Math.Abs(dz) < ModelEdit.Tolerance) return Move(m, objects, dx, dy);
        string To(Obj o)
        {
            var z = m.Elevation(m.StoryIndex(o.Story)) + dz;
            var i = m.Levels(o.Story).FirstOrDefault(k => Math.Abs(m.Elevation(k) - z) <= ModelEdit.Tolerance * 10, -1);
            // ETABS moves anything by any height: each joint then hangs under the level above it (M01 to M06 of refused-5, 2027-01-01).
            if (i < 0 && BetweenLevels(m)) return "";
            if (i < 0) throw new ArgumentException($"{o} moved up by {dz} would stand at Z = {z}, where the model has no story: add a story there first.");
            return m.Stories[i].Name;
        }
        var targets = AnyHeight(m) ? [] : objects.Select(o => OffLevel(m, o, dz) ? "" : To(o)).ToList();
        var made = objects.Select((o, k) => AnyHeight(m) ? CopyUp(m, o, dx, dy, dz) : targets[k].Length == 0 ? OffLevel(m, o, dz) ? CopyBeamUp(m, o, dx, dy, dz, objects) : CopyAnyUp(m, o, dx, dy, dz) : CopyMoved(m, o, dx, dy, targets[k], objects)).ToList();
        var joints = BetweenLevels(m) ? objects.Where((o, k) => targets[k].Length == 0).SelectMany(o => JointsOf(m, o)).Distinct().ToList() : [];
        foreach (var o in objects) RemoveMoved(m, o);
        if (joints.Count > 0) JointsGoAlong(m, joints, dx, dy, dz);
        return made;
    }

    /// <summary>The plan point of a joint named with its story, as the page names a selected one (1@Story2): Merge Joints was
    /// refused for every joint picked in the view until the every-button run (Ahmed 2026-12-30).</summary>
    static PlanPoint? PlanPoint(StructuralModel m, string joint) =>
        joint.LastIndexOf('@') is > 0 and var at && m.StoryIndex(joint[(at + 1)..]) >= 0 ? m.Point(joint[..at]) : null;

    /// <summary>
    /// Edit > Merge Joints: plan points of <paramref name="names"/> within <paramref name="tolerance"/> of each other become
    /// one (the first named); frames, slabs, walls, joint assignments and joint loads follow it. A frame left with both
    /// ends at one point is taken off, as the program does.
    /// </summary>
    public static (int Merged, List<Obj> Removed) MergePoints(StructuralModel m, IReadOnlyList<string> names, double tolerance)
    {
        if (!(tolerance > 0)) throw new ArgumentException("The merge tolerance is more than zero.");
        var pts = names.Select(n => m.Point(n) ?? PlanPoint(m, n) ?? throw new ArgumentException($"There is no joint {n}.")).Distinct().Where(p => p.Below == 0).ToList();
        var map = new Dictionary<string, string>();
        for (var i = 0; i < pts.Count; i++)
        {
            if (map.ContainsKey(pts[i].Name)) continue;
            for (var j = i + 1; j < pts.Count; j++)
                if (!map.ContainsKey(pts[j].Name) && Hyp(pts[i].X - pts[j].X, pts[i].Y - pts[j].Y) <= tolerance) map[pts[j].Name] = pts[i].Name;
        }
        if (map.Count == 0) return (0, []);
        string To(string n) => map.TryGetValue(n, out var t) ? t : n;
        foreach (var l in m.Lines) { l.PointI = To(l.PointI); l.PointJ = To(l.PointJ); }
        foreach (var a in m.Areas)
        {
            a.PointNames = a.PointNames.Select(To).ToList();
            // Two corners of one area merged are one corner: the area keeps the others (a quad becomes a triangle), as an
            // area never names a joint twice (S00 merge_joints in SAP2000, button test qc-1715, 2026-12-06).
            if (a.StoriesBelow.Count == a.PointNames.Count && a.PointNames.Zip(a.StoriesBelow).Distinct().Count() is var d and >= 3 && d < a.PointNames.Count)
            {
                var keep = a.PointNames.Zip(a.StoriesBelow).Select((c, i) => (c, i)).GroupBy(x => x.c).Select(g => g.First().i).OrderBy(i => i).ToList();
                a.PointNames = keep.Select(i => a.PointNames[i]).ToList();
                a.StoriesBelow = keep.Select(i => a.StoriesBelow[i]).ToList();
            }
        }
        foreach (var g in m.PointAssigns.Where(x => map.ContainsKey(x.Point)).ToList())
        {
            if (m.PointAssigns.Exists(x => x.Point == map[g.Point] && x.Story == g.Story)) m.PointAssigns.Remove(g); else g.Point = map[g.Point];
        }
        foreach (var l in m.PointLoads) if (map.TryGetValue(l.Object, out var t)) l.Object = t;
        EtabsObjects.PointsMerged(m, map);
        var removed = new List<Obj>();
        foreach (var l in m.Lines.Where(l => l.PointI == l.PointJ && l.StoriesBelowI == 0).ToList())
            foreach (var a in m.LineAssigns.Where(a => a.Label == l.Label).ToList()) { var o = new Obj(true, l.Label, a.Story); Remove(m, o); removed.Add(o); }
        foreach (var a in m.Areas.Where(a => a.PointNames.Zip(a.StoriesBelow).Distinct().Count() < 3).ToList())
            foreach (var g in m.AreaAssigns.Where(g => g.Label == a.Label).ToList()) { var o = new Obj(false, a.Label, g.Story); Remove(m, o); removed.Add(o); }
        m.Points.RemoveAll(p => map.ContainsKey(p.Name));
        return (map.Count, removed);
    }

    /// <summary>
    /// Edit > Replicate > Modify/Show Replicate Options for Assigns: what a copy leaves behind, by "Frames:item" or
    /// "Shells:item" as the form names them. The assignment words each item takes off are those ETABS writes in the
    /// .e2k (a guess for some until the PC round trip reads them back).
    /// </summary>
    public static readonly Dictionary<string, string[]> CopyItemKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Frames:Property Modifiers"] = ["PROPMOD"], ["Frames:Releases and Partial Fixity"] = ["RELEASE", "PARTIALFIX"], ["Frames:End Length Offsets"] = ["LENGTHOFF", "RIGIDZONE"],
        ["Frames:Insertion Point"] = ["CARDINALPT", "MIRROR2", "MIRROR3", "NODESTIFF", "OFFSETX", "OFFSETY", "OFFSETZ"], ["Frames:Local Axes"] = ["ANG"], ["Frames:OutputStations"] = ["MAXSTASPC", "MINNUMSTA"],
        ["Frames:Tension and Compression Limits"] = ["TCLIMIT", "TENSIONLIMIT", "COMPLIMIT"], ["Frames:Line Springs"] = ["LINESPRING"], ["Frames:Additional Mass"] = ["MASS", "LINEMASS"],
        ["Frames:Pier Labels"] = ["PIER"], ["Frames:Spandrel Labels"] = ["SPANDREL"], ["Frames:Automatic Frame Subdivide"] = ["AUTOMESH", "AUTOMESHATBEAMS", "AUTOMESHATSTORIES", "AUTOMESHATINTERSECTIONS", "MESH"],
        ["Frames:Floor Meshing Options"] = ["MESHATINTERSECTIONS", "FLOORMESH"], ["Frames:Moment Frame Beam Types"] = ["MOMENTFRAMEBEAMTYPE", "RBS"], ["Frames:Column Splice Overwrites"] = ["SPLICE"], ["Frames:Material Overwrites"] = ["MATOVERWRITE"],
        ["Shells:Stiffness Modifiers"] = ["PROPMOD", "F11MOD", "F22MOD", "F12MOD", "M11MOD", "M22MOD", "M12MOD", "V13MOD", "V23MOD", "MMOD", "WMOD"], ["Shells:Local Axes"] = ["ANG"],
        ["Shells:Area Springs"] = ["SPRINGPROP"], ["Shells:Additional Mass"] = ["MASS", "MASSPERAREA"], ["Shells:Pier Labels"] = ["PIER"], ["Shells:Spandrel Labels"] = ["SPANDREL"],
        ["Shells:Floor Auto Mesh Options"] = ["MESHTYPE", "MAXMESHSIZE", "FLOORMESH", "AUTOMESH"], ["Shells:Wall Auto Mesh Options"] = ["WALLMESH", "AUTOMESH"], ["Shells:Wall Openings"] = ["OPENING"],
        ["Shells:Auto Edge Constraints"] = ["EDGECONSTRAINT"], ["Shells:Material Overwrites"] = ["MATOVERWRITE"], ["Shells:Edge Releases"] = ["EDGERELEASE"],
    };

    private static readonly Dictionary<string, string[]> CopyLoadTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Frames:Point"] = ["POINTF", "POINT"], ["Frames:Distributed"] = ["UNIFF", "TRAPF", "UNIFMOMENT", "TRAPMOMENT"], ["Frames:Temperature"] = ["TEMPERATURE"], ["Frames:Open Structure Wind"] = ["OPENSTRUCTUREWIND", "WIND"],
        ["Shells:Uniform Load Sets"] = ["UNIFLOADSET", "UNIFORMLOADSET"], ["Shells:Uniform"] = ["UNIFF"], ["Shells:Non-Uniform"] = ["NONUNIFF", "NONUNIF"], ["Shells:Temperature"] = ["TEMPERATURE"], ["Shells:Wind Pressure Coefficients"] = ["WINDPRESSURE", "WINDCOEFF"],
    };

    /// <summary>Takes off a copy what the Replicate Assigns options leave behind (<paramref name="skip"/>: "Frames:Hinges", "Shells:Diaphragms", ...).</summary>
    public static void StripCopy(StructuralModel m, Obj o, IReadOnlyCollection<string> skip)
    {
        if (skip.Count == 0) return;
        var kind = o.Line ? "Frames:" : "Shells:";
        Assign assign = o.Line ? m.LineAssigns.First(a => a.Label == o.Label && a.Story == o.Story) : m.AreaAssigns.First(a => a.Label == o.Label && a.Story == o.Story);
        var keys = skip.Where(x => x.StartsWith(kind, StringComparison.OrdinalIgnoreCase)).SelectMany(x => CopyItemKeys.GetValueOrDefault(x) ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (keys.Count > 0)
        {
            foreach (var l in assign.Extra)
                for (var i = 0; i + 1 < l.Count;)
                    if (keys.Any(k => l[i].StartsWith(k, StringComparison.OrdinalIgnoreCase))) l.RemoveRange(i, 2); else i += 2;
            assign.Extra.RemoveAll(l => l.Count == 0);
        }
        if (o.Line && skip.Contains("Frames:Hinges", StringComparer.OrdinalIgnoreCase)) PropertyDefs.SetHinges(m, o.Label, o.Story, []);
        if (!o.Line && skip.Contains("Shells:Diaphragms", StringComparer.OrdinalIgnoreCase)) ((AreaAssign)assign).Diaphragm = null;
        var types = skip.Where(x => x.StartsWith(kind, StringComparison.OrdinalIgnoreCase)).SelectMany(x => CopyLoadTypes.GetValueOrDefault(x) ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Off(ObjectLoad l) => l.Object == o.Label && l.Story == o.Story && types.Contains(E2k.E2kText.Unquote(E2k.E2kText.Value(l.Tokens, "TYPE") ?? ""));
        if (types.Count > 0) { if (o.Line) m.LineLoads.RemoveAll(Off); else m.AreaLoads.RemoveAll(Off); }
    }

    /// <summary>
    /// Edit > Edit Frames > Reverse Frame Connectivity: the frame runs from its J end to its I end; its end releases,
    /// end offsets and hinges change ends with it. A frame object other stories share gets a new label on this story.
    /// A load at a place along it (not uniform) is refused, as Divide does, except a point force where
    /// <paramref name="pointForcesStay"/>: ETABS 23.2 keeps a point force's record as it was, so it stays at the same
    /// distance from the new I end (W16a/W16 of FINALSAVES2, 2026-12-17: B1@Story2's Dead point force at relative 0.25,
    /// absolute 1.5 m, read back at 0.25 / 1.5 after Reverse Frame Connectivity), and the line keeps it unchanged too.
    /// </summary>
    /// <param name="local">SAP2000's "Keep Assigns in Same Local Orientation": only the two joints change places; everything on the frame keeps its
    /// words, so it goes to the other end with them (REV2 of gaps-053, 2027-01-01).</param>
    public static Obj Reverse(StructuralModel m, Obj o, bool pointForcesStay = false, bool local = false)
    {
        if (!o.Line) throw new ArgumentException($"{o} is a slab or wall; Reverse Frame Connectivity reverses frames.");
        var line = m.Line(o.Label)!;
        if (Shares(m) && (line.StoriesBelowI != 0 || line.Kind == LineKind.Column)) return ReverseUpright(m, o, local);
        if (line.StoriesBelowI != 0 || line.Kind == LineKind.Column) throw new ArgumentException($"{o} is a {(line.Kind == LineKind.Column ? "column" : "frame from the story below")}; the Modeler keeps it running upward.");
        // A force of one size along the whole beam is the same from either end, also where its line gives it as a
        // trapezoid: ETABS 23.2 kept its record (X06 of FINALSAVES3, 2026-12-22: B1@Story2's Dead 12 to 12, 0 to 1).
        static bool Even(ObjectLoad l) => E2k.E2kText.Unquote(E2k.E2kText.Value(l.Tokens, "TYPE") ?? "") == "TRAPF"
            && E2k.E2kText.TryNumber(E2k.E2kText.Value(l.Tokens, "FSTART"), out var a) && E2k.E2kText.TryNumber(E2k.E2kText.Value(l.Tokens, "FEND"), out var b) && a == b
            && E2k.E2kText.TryNumber(E2k.E2kText.Value(l.Tokens, "RDSTART"), out var from) && from == 0 && E2k.E2kText.TryNumber(E2k.E2kText.Value(l.Tokens, "RDEND"), out var to) && to == 1;
        // A uniform moment keeps its direction and value as well, even about axis 1, which turns round with the frame
        // (Y03a/Y03b of FINALSAVES4, 2026-12-22: B412@LVL 04-TOC's Facade 43 in direction 1 on the run copy).
        // The load's TYPE that is not kept as it is names the refusal.
        // Since REV1 of refused-5 (2027-01-01): every load of an ETABS frame stays at the relative distance it had.
        var held = m.LineLoads.Where(l => l.Object == o.Label && l.Story == o.Story && !Shares(m) && !(pointForcesStay && Even(l))).Select(l => E2k.E2kText.Unquote(E2k.E2kText.Value(l.Tokens, "TYPE") ?? ""))
            .FirstOrDefault(t => !(t.Equals("UNIFF", StringComparison.OrdinalIgnoreCase) || (pointForcesStay && (t.Equals("POINTF", StringComparison.OrdinalIgnoreCase) || t.Equals("UNIFM", StringComparison.OrdinalIgnoreCase))) || t.Equals("TEMPERATURE", StringComparison.OrdinalIgnoreCase) || t.Equals("TEMP", StringComparison.OrdinalIgnoreCase)));
        if (held is not null)
            throw new ArgumentException($"{o} has a load ({held}) that no save shows reversed: take it off first, or reverse it in the program.");
        var assign = m.LineAssigns.First(a => a.Label == o.Label && a.Story == o.Story);
        // ETABS's own hinge lines hold more than the plain hinge does: they go over whole.
        var tails = Shares(m) ? HingesAt(m, o, d => local ? d : 1 - d) : [];
        var hinges = PropertyDefs.HingesOf(m, o.Label, o.Story).Select(h => local ? h : h with { At = 1 - h.At }).ToList();
        var shared = m.LineAssigns.Count(a => a.Label == o.Label) > 1;
        var target = line;
        // In an ETABS model the same beam of several stories, reversed, keeps one label for them all (B19 to B26 of REV1, 2027-01-01).
        var other = Etabs(m) ? m.Lines.Find(l => l != line && l.Kind == line.Kind && l.StoriesBelowI == 0 && l.PointI == line.PointJ && l.PointJ == line.PointI && m.LineOn(l.Label, o.Story) is null) : null;
        if (shared || other is not null)
        {
            target = other ?? new LineObject { Label = ModelEdit.NextName(m.Lines.Select(l => l.Label), Prefix(line.Label, "B")), Kind = line.Kind, PointI = line.PointJ, PointJ = line.PointI };
            if (other is null) m.Lines.Add(target);
            if (!shared) m.Lines.Remove(line);
            PropertyDefs.SetHinges(m, o.Label, o.Story, []);
            assign.Label = target.Label;
            foreach (var l in m.LineLoads.Where(l => l.Object == o.Label && l.Story == o.Story)) l.Object = target.Label;
            TakeGroups(m, o, new Obj(true, target.Label, o.Story));
        }
        else (line.PointI, line.PointJ) = (line.PointJ, line.PointI);
        foreach (var c in (m.Curves ?? []).Where(c => c.Kind == "line" && c.Label == o.Label && c.Story == o.Story)) { c.Label = target.Label; EtabsObjects.Turn(c); }
        if (!local) TurnEnds(assign);
        if (!local && m.Target == ProgramOptions.Sap2000) TurnAngle(assign);
        if (!local && m.Target == ProgramOptions.Sap2000) foreach (var l in m.LineLoads.Where(l => l.Object == target.Label && l.Story == o.Story)) TurnPlace(l);
        PropertyDefs.SetHinges(m, target.Label, o.Story, tails.Count > 0 ? [] : hinges);
        PutHinges(m, new Obj(true, target.Label, o.Story), tails);
        return new Obj(true, target.Label, o.Story);
    }

    /// <summary>
    /// Edit > Edit Frames > Join Frames: beams on one story that run on in a straight line, end to end, become one beam
    /// from the first's far end to the last's, keeping the first's section and assignments and their uniform loads.
    /// </summary>
    public static List<Obj> Join(StructuralModel m, IReadOnlyList<Obj> objects)
    {
        if (Shares(m)) return JoinEtabs(m, objects);
        var beams = objects.Where(o => o.Line && m.Line(o.Label)!.Kind == LineKind.Beam).ToList();
        var made = new List<Obj>();
        foreach (var story in beams.Select(b => b.Story).Distinct().ToList())
        {
            var left = beams.Where(b => b.Story == story).ToList();
            var changed = true;
            while (changed && left.Count > 1)
            {
                changed = false;
                for (var x = 0; x < left.Count && !changed; x++)
                    for (var y = 0; y < left.Count && !changed; y++)
                    {
                        if (x == y) continue;
                        var (a, b) = (m.Line(left[x].Label)!, m.Line(left[y].Label)!);
                        var shared = new[] { a.PointI, a.PointJ }.Intersect(new[] { b.PointI, b.PointJ }).ToList();
                        if (shared.Count != 1 || a.StoriesBelowI != 0 || b.StoriesBelowI != 0) continue;
                        var far1 = a.PointI == shared[0] ? a.PointJ : a.PointI; var far2 = b.PointI == shared[0] ? b.PointJ : b.PointI;
                        var (p1, p0, p2) = (m.Point(far1)!, m.Point(shared[0])!, m.Point(far2)!);
                        var cross = (p0.X - p1.X) * (p2.Y - p1.Y) - (p0.Y - p1.Y) * (p2.X - p1.X);
                        var len = Hyp(p2.X - p1.X, p2.Y - p1.Y);
                        if (len <= 0 || Math.Abs(cross) / len > ModelEdit.Tolerance * 10) continue;
                        if (((p0.X - p1.X) * (p2.X - p0.X) + (p0.Y - p1.Y) * (p2.Y - p0.Y)) <= 0) continue;
                        // Another frame or a slab ending at the shared joint on this story keeps it: ETABS would not lose that connection.
                        bool Uses(string n) => m.LineAssigns.Any(g => g.Story == story && g.Label != a.Label && g.Label != b.Label && m.Line(g.Label) is { } l && (l.PointI == n || l.PointJ == n));
                        if (Uses(shared[0])) continue;
                        foreach (var l in m.LineLoads.Where(l => (l.Object == a.Label || l.Object == b.Label) && l.Story == story))
                            if (!(E2k.E2kText.Unquote(E2k.E2kText.Value(l.Tokens, "TYPE") ?? "") is var t && (t.Equals("UNIFF", StringComparison.OrdinalIgnoreCase) || t.Equals("TEMPERATURE", StringComparison.OrdinalIgnoreCase) || t.Equals("TEMP", StringComparison.OrdinalIgnoreCase))))
                                throw new ArgumentException($"{(l.Object == a.Label ? left[x] : left[y])} has a load at a place along it: take it off first, or join them in the program.");
                        string Loads(string label) => string.Join("|", m.LineLoads.Where(l => l.Object == label && l.Story == story).Select(l => string.Join(" ", l.Tokens)).OrderBy(z => z, StringComparer.Ordinal));
                        if (Loads(a.Label) != Loads(b.Label)) throw new ArgumentException($"{left[x]} and {left[y]} carry different loads: one beam cannot keep both. Make their loads the same first.");
                        if (PropertyDefs.HingesOf(m, a.Label, story).Count + PropertyDefs.HingesOf(m, b.Label, story).Count > 0) throw new ArgumentException($"{left[x]} or {left[y]} has hinges at places along it: take them off first.");
                        var ga0 = m.LineAssigns.First(g => g.Label == a.Label && g.Story == story); var gb = m.LineAssigns.First(g => g.Label == b.Label && g.Story == story);
                        if (ga0.Seconds is { Count: > 0 } || gb.Seconds is { Count: > 0 }) throw new ArgumentException($"{(ga0.Seconds is { Count: > 0 } ? left[x] : left[y])} has a second frame on its line, which one beam cannot keep: join them in the program.");
                        var (ri, rj) = PropertyDefs.ReleasesOf(ga0); var (bi, bj) = PropertyDefs.ReleasesOf(gb);
                        var farB = b.PointI == far2 ? bi : bj;
                        var nl = new LineObject { Label = ModelEdit.NextName(m.Lines.Select(l => l.Label), Prefix(a.Label, "B")), Kind = LineKind.Beam, PointI = a.PointJ == shared[0] ? a.PointI : far2, PointJ = a.PointJ == shared[0] ? far2 : a.PointJ };
                        m.Lines.Add(nl);
                        var ga = Clone(ga0); ga.Label = nl.Label; m.LineAssigns.Add(ga);
                        if (nl.PointJ == far2) { PropertyDefs.SetReleases(ga, ri, farB); PropertyDefs.Remove(ga.Extra, "LENGTHOFFJ"); } else { PropertyDefs.SetReleases(ga, farB, rj); PropertyDefs.Remove(ga.Extra, "LENGTHOFFI"); }
                        foreach (var l in m.LineLoads.Where(l => l.Object == a.Label && l.Story == story).ToList()) { var c = Clone(l); c.Object = nl.Label; m.LineLoads.Add(c); }
                        var copy = new Obj(true, nl.Label, story);
                        var (lx, ly) = (left[x], left[y]);
                        Remove(m, lx); Remove(m, ly);
                        left.Remove(lx); left.Remove(ly); left.Add(copy);
                        changed = true;
                    }
            }
            made.AddRange(left);
        }
        return made;
    }

    /// <summary>Edit > Paste (and Replicate, Linear, with dz): copies each (dx, dy) on in plan and dz up, onto the story at that level.</summary>
    public static List<Obj> ReplicateLinear(StructuralModel m, IReadOnlyList<Obj> objects, double dx, double dy, double dz, int number)
    {
        if (number is < 1 or > 100) throw new ArgumentException("The number of copies is from 1 to 100.");
        var made = new List<Obj>();
        for (var n = 1; n <= number; n++)
            foreach (var o in objects)
            {
                if (AnyHeight(m)) { made.Add(CopyUp(m, o, dx * n, dy * n, dz * n)); continue; }
                if (OffLevel(m, o, dz * n)) { made.Add(CopyBeamUp(m, o, dx * n, dy * n, dz * n, null)); continue; }
                var z = m.Elevation(m.StoryIndex(o.Story)) + dz * n;
                var i = m.Levels(o.Story).FirstOrDefault(k => Math.Abs(m.Elevation(k) - z) <= ModelEdit.Tolerance * 10, -1);
                if (i < 0 && m.Target == ProgramOptions.Safe) { made.Add(CopyAnyUp(m, o, dx * n, dy * n, dz * n)); continue; }
                if (i < 0) throw new ArgumentException($"{o} copied up by {dz * n} would stand at Z = {z}, where the model has no story: add a story there first.");
                made.Add(Copy(m, o, dx * n, dy * n, m.Stories[i].Name));
            }
        return made;
    }

    /// <summary>The objects on <paramref name="story"/> with an end or corner at plan point (x, y).</summary>
    public static List<Obj> At(StructuralModel m, string story, double x, double y)
    {
        bool Here(string n) => m.Point(n) is { } p && p.Below == 0 && Math.Abs(p.X - x) <= ModelEdit.Tolerance * 10 && Math.Abs(p.Y - y) <= ModelEdit.Tolerance * 10;
        var list = m.LineAssigns.Where(a => a.Story == story && m.Line(a.Label) is { } l && (Here(l.PointI) || Here(l.PointJ))).Select(a => new Obj(true, a.Label, story)).ToList();
        list.AddRange(m.AreaAssigns.Where(a => a.Story == story && m.Area(a.Label) is { } r && r.PointNames.Any(Here)).Select(a => new Obj(false, a.Label, story)));
        return list;
    }

    /// <summary>
    /// Edit > Align Joints/Frames/Edges, to an X or Y ordinate: each joint (x, y on a story) goes to the ordinate, and the
    /// frames, slabs and walls on that story ending there follow it (Draw > Reshape Object for each).
    /// </summary>
    public static int AlignJoints(StructuralModel m, IReadOnlyList<(double X, double Y, string Story)> joints, double? toX, double? toY)
    {
        var n = 0;
        foreach (var (x, y, story) in joints)
        {
            var (nx, ny) = (toX ?? x, toY ?? y);
            if (Math.Abs(nx - x) <= ModelEdit.Tolerance && Math.Abs(ny - y) <= ModelEdit.Tolerance) continue;
            var objs = At(m, story, x, y);
            // A place with no object: only a joint the model has there moves. The plan point is looked for, not made: a
            // point made at a place with no joint was a change to the model that SAP2000's file has no place for (0.4.115
            // every-command test, align_joints on P01 and Model-B: silent drop).
            if (objs.Count == 0)
            {
                var p = m.Points.Find(pp => pp.Below == 0 && Math.Abs(pp.X - x) <= ModelEdit.Tolerance && Math.Abs(pp.Y - y) <= ModelEdit.Tolerance);
                var g = p is null ? null : m.PointOn(p.Name, story);
                if (g is null) continue;
                var q = m.PointAt(nx, ny); g.Point = q.Name; n++;
                // Its loads go with it, and its old plan point goes when nothing else is there: left behind, the saved .FDB
                // held the joint at both places (align_joints on SAFE 20.1's RC-PN opened again, 2026-12-23).
                foreach (var l in m.PointLoads.Where(l => l.Object == p!.Name && l.Story == story)) l.Object = q.Name;
                if (m.Target != ProgramOptions.Sap2000) StorySpans.DropPoints(m, [p!.Name]);
                continue;
            }
            foreach (var o in objs) Reshape(m, o, x, y, nx, ny);
            // The joint's own assignments on that story (a support, a load, a spring) go with it.
            var from = m.PointAt(x, y).Name; var dest = m.PointAt(nx, ny).Name;
            // So do the feet of the columns, braces and walls of the story above that stand on the joint: it is one joint
            // (SAP2000's Align Points moves it with every object on it; S00 align_joints, qc-1715, 2026-12-06: column 55
            // above kept its foot at the old place, so the joint was split in two). Only an object on its own story only.
            var si = m.StoryIndex(story);
            if (si >= 0 && si + 1 < m.Stories.Count && !m.IsBase(si + 1))
            {
                var above = m.Stories[si + 1].Name;
                foreach (var g in m.LineAssigns.Where(a => a.Story == above).ToList())
                    if (m.Line(g.Label) is { StoriesBelowI: 1 } l && l.PointI == from && m.LineAssigns.Count(a => a.Label == g.Label) == 1 && !(m.Curves ?? []).Any(c => c.Label == g.Label)) l.PointI = dest;
                foreach (var g in m.AreaAssigns.Where(a => a.Story == above).ToList())
                    if (m.Area(g.Label) is { } ar && m.AreaAssigns.Count(a => a.Label == g.Label) == 1 && ar.PointNames.Count == ar.StoriesBelow.Count)
                        ar.PointNames = ar.PointNames.Select((pn, k) => pn == from && ar.StoriesBelow[k] == 1 ? dest : pn).ToList();
            }
            foreach (var g in m.PointAssigns.Where(a => a.Point == from && a.Story == story).ToList())
                if (m.PointOn(dest, story) is null) g.Point = dest;
            foreach (var l in m.PointLoads.Where(l => l.Object == from && l.Story == story)) l.Object = dest;
            n++;
        }
        return n;
    }

    /// <summary>
    /// Edit > Align Joints/Frames/Edges, Trim or Extend: the end of each beam nearest the boundary beam goes to where the
    /// beam's line crosses the boundary's line (trim only shortens, extend only lengthens).
    /// </summary>
    public static int TrimExtend(StructuralModel m, IReadOnlyList<Obj> beams, Obj boundary, bool extend)
    {
        // The boundary is a beam: a floor or wall named there is refused in words (seed 391899 in core CI, 2026-12-04:
        // align_joints trim with a floor as the boundary threw a NullReferenceException).
        var b = boundary.Line ? m.Line(boundary.Label) : null;
        if (b is null) throw new ArgumentException($"{boundary} is not a beam: the boundary of a trim or an extend is a beam.");
        var (b1, b2) = (m.Point(b.PointI)!, m.Point(b.PointJ)!);
        var n = 0;
        foreach (var o in beams.Where(o => o.Line && o != boundary))
        {
            var l = m.Line(o.Label)!; if (l.Kind == LineKind.Column) continue;
            var (p, q) = (m.Point(l.PointI)!, m.Point(l.PointJ)!);
            var (rx, ry, sx, sy) = (q.X - p.X, q.Y - p.Y, b2.X - b1.X, b2.Y - b1.Y); var den = rx * sy - ry * sx;
            if (Math.Abs(den) < 1e-12) continue;
            var t = ((b1.X - p.X) * sy - (b1.Y - p.Y) * sx) / den;
            var (ix, iy) = (p.X + rx * t, p.Y + ry * t);
            var nearI = Math.Abs(t) < Math.Abs(t - 1);
            if (extend ? (t > 0 && t < 1) : !(t > 1e-6 && t < 1 - 1e-6)) continue;
            var end = nearI ? p : q;
            if (Math.Abs(end.X - ix) <= ModelEdit.Tolerance && Math.Abs(end.Y - iy) <= ModelEdit.Tolerance) continue;
            Reshape(m, o, end.X, end.Y, ix, iy); n++;
        }
        return n;
    }

    /// <summary>
    /// Edit > Edit Shells (Divide, Merge, Expand/Shrink, Split Edges, Remove Joints, Chamfer, Slab Edge Type): floors on
    /// one story become the new outlines, each keeping the first floor's section, assignments and loads. Walls keep their
    /// own shape (they stand between stories).
    /// </summary>
    public static List<Obj> ReplaceFloors(StructuralModel m, IReadOnlyList<Obj> objects, IReadOnlyList<IReadOnlyList<(double X, double Y)>> outlines)
    {
        if (objects.Count == 0) throw new ArgumentException("Select the floors first.");
        if (outlines.Count == 0) throw new ArgumentException("Nothing to make: give the new outlines.");
        var story = objects[0].Story;
        foreach (var o in objects)
        {
            if (o.Line) throw new ArgumentException($"{o} is a frame; this works on floors.");
            var a = m.Area(o.Label)!;
            if (a.Kind == AreaKind.Wall) throw new ArgumentException($"{o} is a wall; this works on floors.");
            if (a.StoriesBelow.Any(b => b != 0)) throw new ArgumentException($"{o} has corners on another story; reshape it in the program.");
            if (o.Story != story) throw new ArgumentException("The floors are on different stories: work on one story at a time.");
        }
        foreach (var ol in outlines)
        {
            if (ol.Count < 3) throw new ArgumentException("Each new floor has three corners or more.");
            double area = 0; for (var i = 0; i < ol.Count; i++) { var (p, q) = (ol[i], ol[(i + 1) % ol.Count]); area += p.X * q.Y - q.X * p.Y; }
            if (Math.Abs(area) / 2 <= ModelEdit.Tolerance * ModelEdit.Tolerance) throw new ArgumentException("A new floor would have no area.");
        }
        // The new floors lie where the old ones do: one below its level (a SAP2000 area between two levels, an ETABS floor with
        // corners set below) was made again at the level itself (2026-12-31).
        var old = objects.SelectMany(o => m.Area(o.Label)!.PointNames).Select(n => m.Point(n)!).ToList();
        var (o0, o1) = (old[0], old.MaxBy(p => Math.Pow(p.X - old[0].X, 2) + Math.Pow(p.Y - old[0].Y, 2))!);
        double Turn(PlanPoint p) => (o1.X - o0.X) * (p.Y - o0.Y) - (o1.Y - o0.Y) * (p.X - o0.X);
        var o2 = old.MaxBy(p => Math.Abs(Turn(p)))!;
        double Below(double x, double y)
        {
            var det = Turn(o2);
            if (Math.Abs(det) <= ModelEdit.Tolerance * ModelEdit.Tolerance) return o0.Below;
            var u = ((x - o0.X) * (o2.Y - o0.Y) - (y - o0.Y) * (o2.X - o0.X)) / det;
            var v = ((o1.X - o0.X) * (y - o0.Y) - (o1.Y - o0.Y) * (x - o0.X)) / det;
            return o0.Below + u * (o1.Below - o0.Below) + v * (o2.Below - o0.Below);
        }
        if (old.Find(p => Math.Abs(Below(p.X, p.Y) - p.Below) > ModelEdit.Tolerance * 10) is not null)
            throw new ArgumentException("The floors' corners do not lie in one plane, so the height of the new corners is not known: work on one floor of one plane at a time.");
        var first = m.Area(objects[0].Label)!;
        var assign = m.AreaAssigns.First(a => a.Label == objects[0].Label && a.Story == story);
        var loads = m.AreaLoads.Where(l => l.Object == objects[0].Label && l.Story == story).ToList();
        var made = new List<Obj>();
        // The curved edges of the floors, each with its two ends in plan.
        var curved = objects.SelectMany(o => (m.Curves ?? []).Where(c => c.Kind == "area" && c.Label == o.Label && c.Story == o.Story && c.Points.Count >= 3 && c.Edge >= 1 && c.Edge <= m.Area(o.Label)!.PointNames.Count)
            .Select(c => (Curve: c, A: m.Point(m.Area(o.Label)!.PointNames[c.Edge - 1])!, B: m.Point(m.Area(o.Label)!.PointNames[c.Edge % m.Area(o.Label)!.PointNames.Count])!))).ToList();
        foreach (var outline in outlines)
        {
            var (ol, bent) = EdgesKept(outline, curved);
            var names = ol.Select(p => m.PointAt(p.X, p.Y, Below(p.X, p.Y)).Name).ToList();
            var had = m.Areas.Count;
            var na = m.AreaShape(first.Kind, names, [.. names.Select(_ => 0)], story, Prefix(first.Label, "F"));
            if (m.Areas.Count > had) na.Extra = [.. first.Extra];
            var g = Clone(assign); g.Label = na.Label; m.AreaAssigns.Add(g);
            foreach (var l in loads) { var c = Clone(l); c.Object = na.Label; m.AreaLoads.Add(c); }
            if (bent.Count > 0) { m.Curves!.RemoveAll(c => c.Kind == "area" && c.Label == na.Label && c.Story == story); foreach (var c in bent) { c.Label = na.Label; c.Story = story; m.Curves.Add(c); } }
            made.Add(new Obj(false, na.Label, story));
        }
        foreach (var o in objects) Remove(m, o);
        return made;
    }

    /// <summary>An edge that stays an edge of the new outline keeps its curve, and one split in its middle (Split Shell Edges) has its new corner
    /// on the curve, each half a curve of its own: until 2027-01-02 the floor lost its curve (the two refused saves Ahmed wanted closed in 0.5.4).</summary>
    private static (List<(double X, double Y)> Outline, List<CurveData> Curves) EdgesKept(IReadOnlyList<(double X, double Y)> outline, List<(CurveData Curve, PlanPoint A, PlanPoint B)> curved)
    {
        var (ol, kept, n) = (outline.ToList(), new List<CurveData>(), outline.Count);
        static bool At((double X, double Y) p, double x, double y) => Math.Abs(p.X - x) <= ModelEdit.Tolerance && Math.Abs(p.Y - y) <= ModelEdit.Tolerance;
        static CurveData Of(CurveData c, int edge, string type, List<double[]> points) => new() { Kind = "area", Edge = edge, Type = type, Points = points, Extra = type == c.Type ? [.. c.Extra] : [] };
        foreach (var (c, a, b) in curved)
            for (var i = 0; i < n; i++)
            {
                var (p, q, s) = (outline[i], outline[(i + 1) % n], outline[(i + 2) % n]);
                var back = At(p, b.X, b.Y);
                if (!back && !At(p, a.X, a.Y)) continue;
                var (x, y) = back ? (a.X, a.Y) : (b.X, b.Y);
                var turned = Of(c, i + 1, c.Type, [.. c.Points.Select(v => v.ToArray())]);
                if (back) EtabsObjects.Turn(turned);
                if (At(q, x, y)) { kept.Add(turned); break; }
                if (n < 4 || !At(s, x, y) || !At(q, (a.X + b.X) / 2, (a.Y + b.Y) / 2)) continue;
                var (one, two) = Halves(turned);
                ol[(i + 1) % n] = (one[^1][0], one[^1][1]);
                var type = c.Type == "Circular Curve" ? c.Type : "Multilinear Curve";
                // A circular curve keeps its two ends first, then its third point.
                if (c.Type == "Circular Curve") (one, two) = ([one[0], one[2], one[1]], [two[0], two[2], two[1]]);
                kept.Add(Of(c, i + 1, type, one)); kept.Add(Of(c, (i + 1) % n + 1, type, two));
                break;
            }
        return (ol, kept);
    }

    /// <summary>A curve cut at the middle of its length, each half from its start to its end: three points of a circular one, the run of the others.</summary>
    private static (List<double[]>, List<double[]>) Halves(CurveData c)
    {
        var run = EtabsObjects.Polyline(c);
        double[] Along(double part)
        {
            double Len(int k) => Math.Sqrt(Enumerable.Range(0, 3).Sum(d => Math.Pow(run[k + 1][d] - run[k][d], 2)));
            var left = Enumerable.Range(0, run.Count - 1).Sum(Len) * part;
            for (var k = 0; k < run.Count - 1; k++)
            {
                if (Len(k) is var l && left <= l * (1 + 1e-9)) return [.. Enumerable.Range(0, 3).Select(d => run[k][d] + (l > 0 ? left / l : 0) * (run[k + 1][d] - run[k][d]))];
                left -= l;
            }
            return [.. run[^1]];
        }
        if (c.Type == "Circular Curve")
        {
            // On the arc itself, not on the chords that draw it.
            double[] On(double part)
            {
                var (p, q, t) = (c.Points[0], c.Points[1], c.Points[2]);
                double ax = q[0] - p[0], ay = q[1] - p[1], bx = t[0] - p[0], by = t[1] - p[1], det = 2 * (ax * by - ay * bx);
                if (Math.Abs(det) < 1e-12) return Along(part);
                double ux = (by * (ax * ax + ay * ay) - ay * (bx * bx + by * by)) / det, uy = (ax * (bx * bx + by * by) - bx * (ax * ax + ay * ay)) / det, r = Math.Sqrt(ux * ux + uy * uy);
                var (cx, cy, at) = (p[0] + ux, p[1] + uy, Along(part));
                var d = Math.Sqrt(Math.Pow(at[0] - cx, 2) + Math.Pow(at[1] - cy, 2));
                return d > 0 ? [cx + (at[0] - cx) * r / d, cy + (at[1] - cy) * r / d, at[2]] : at;
            }
            var mid = On(0.5);
            return ([c.Points[0], On(0.25), mid], [[.. mid], On(0.75), c.Points[1]]);
        }
        var (total, one, two, gone, m) = (Enumerable.Range(0, run.Count - 1).Sum(k => Math.Sqrt(Enumerable.Range(0, 3).Sum(d => Math.Pow(run[k + 1][d] - run[k][d], 2)))), new List<double[]>(), new List<double[]>(), 0.0, Along(0.5));
        for (var k = 0; k < run.Count; k++)
        {
            if (k > 0) gone += Math.Sqrt(Enumerable.Range(0, 3).Sum(d => Math.Pow(run[k][d] - run[k - 1][d], 2)));
            if (Math.Abs(gone - total / 2) <= total * 1e-9) continue;
            (gone < total / 2 ? one : two).Add([.. run[k]]);
        }
        one.Add(m); two.Insert(0, [.. m]);
        // A half that is one straight length has a point in its middle, as a multilinear curve has three or more.
        foreach (var half in new[] { one, two }) if (half.Count == 2) half.Insert(1, [.. half[0].Zip(half[1], (u, w) => (u + w) / 2)]);
        return (one, two);
    }

    /// <summary>
    /// Edit > Auto Relabel All: frames and areas get the program's labels again (B, C, D, F, W and the rest by kind, numbered
    /// from the lowest plan point up, then left to right). What names an object by its label (a group, a design overwrite, a table
    /// row) takes the new one (StoryKeep.FollowLabels, 2026-12-24). Only on a SAP2000 model does an object that something but a
    /// group names keep its label: SAP2000's rows name objects in ways of their own. The count is returned.
    /// </summary>
    public static (int Relabelled, List<string> Kept) Relabel(StructuralModel m)
    {
        string Other() => JsonSerializer.Serialize(new object?[] { m.Passthrough.Where(r => r.Heading != PropertyDefs.HingeHeading && r.Heading != GroupDefs.Heading).ToList(), m.DefinitionTables, m.Carried, m.Kept, m.Source, m.Extras,
            m.LineAssigns.Select(a => a.Tables), m.AreaAssigns.Select(a => a.Tables), m.PointAssigns, m.PointLoads }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var other = m.Target == ProgramOptions.Sap2000 ? Other() : "";
        bool Named(string label) => other.Contains("\\\"" + label + "\\\"", StringComparison.Ordinal) || other.Contains("\"" + label + "\"", StringComparison.Ordinal);
        var kept = new List<string>();
        (double, double) Key(string p) { var q = m.Point(p); return q is null ? (0, 0) : (q.Y, q.X); }
        var lineMap = new Dictionary<string, string>(); var areaMap = new Dictionary<string, string>();
        foreach (var g in m.Lines.GroupBy(l => l.Kind))
        {
            var prefix = g.Key == LineKind.Beam ? "B" : g.Key == LineKind.Column ? "C" : "D";
            var n = 0;
            kept.AddRange(g.Where(l => Named(l.Label)).Select(l => l.Label));
            foreach (var l in g.OrderBy(l => Key(l.PointI)).ThenBy(l => Key(l.PointJ)))
            {
                if (kept.Contains(l.Label)) continue;
                string next; do next = prefix + ++n; while (m.Lines.Any(x => x.Label == next && !g.Contains(x)) || kept.Contains(next));
                lineMap[l.Label] = next;
            }
        }
        // Openings kept as their own AREA lines keep their labels, and no area takes one of them (every-command test
        // 2026-12-06: a new wall opening relabelled onto such a label lost its area: "new area A1 at CPM-Roof").
        var openingLabels = SlabDefs.OpeningLineLabels(m);
        kept.AddRange(openingLabels);
        foreach (var g in m.Areas.GroupBy(a => a.Kind))
        {
            // A null area (a wall opening) keeps ETABS's A (R35, 2026-12-06), not a floor's F.
            var prefix = g.Key switch { AreaKind.Wall => "W", AreaKind.Null => "A", _ => "F" };
            var n = 0;
            kept.AddRange(g.Where(a => Named(a.Label)).Select(a => a.Label));
            foreach (var a in g.OrderBy(a => a.PointNames.Select(Key).Min()))
            {
                if (kept.Contains(a.Label)) continue;
                string next; do next = prefix + ++n; while (m.Areas.Any(x => x.Label == next && !g.Contains(x)) || kept.Contains(next));
                areaMap[a.Label] = next;
            }
        }
        RenameLabels(m, lineMap, areaMap);
        return (lineMap.Count(x => x.Key != x.Value) + areaMap.Count(x => x.Key != x.Value), kept);
    }

    /// <summary>
    /// SAP2000's Edit > Change Labels: the frames and areas named get the names given, and so does everything that names
    /// them (a group, an overwrite, a table row). A name another object has is refused, and nothing changes; so is, on a SAP2000
    /// model, a new name for an object that something but a group names.
    /// </summary>
    public static int ChangeLabels(StructuralModel m, IReadOnlyDictionary<string, string> frames, IReadOnlyDictionary<string, string> areas)
    {
        var other = m.Target != ProgramOptions.Sap2000 ? "" : JsonSerializer.Serialize(new object?[] { m.Passthrough.Where(r => r.Heading != PropertyDefs.HingeHeading && r.Heading != GroupDefs.Heading).ToList(), m.DefinitionTables, m.Carried, m.Kept, m.Extras,
            m.LineAssigns.Select(a => a.Tables), m.AreaAssigns.Select(a => a.Tables) }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        void Look(IReadOnlyDictionary<string, string> map, IReadOnlyCollection<string> have, string word)
        {
            foreach (var (was, now) in map)
            {
                if (!have.Contains(was)) throw new ArgumentException($"There is no {word} {was}.");
                if (string.IsNullOrWhiteSpace(now)) throw new ArgumentException($"Give {word} {was} a name.");
                if (other.Contains("\\\"" + was + "\\\"", StringComparison.Ordinal) || other.Contains("\"" + was + "\"", StringComparison.Ordinal))
                    throw new ArgumentException($"{was} is named by something else in the model (an overwrite or a table row), so it keeps its name. Nothing was changed.");
            }
            var after = have.Select(n => map.GetValueOrDefault(n) ?? n).GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (after is not null) throw new ArgumentException($"Two {word}s would be named {after.Key}. Nothing was changed.");
        }
        Look(frames, m.Lines.Select(l => l.Label).Distinct().ToList(), "frame");
        Look(areas, m.Areas.Select(a => a.Label).Distinct().ToList(), "area");
        if (areas.Values.Intersect(SlabDefs.OpeningLineLabels(m), StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } opening) throw new ArgumentException($"An opening is named {opening}. Nothing was changed.");
        RenameLabels(m, frames, areas);
        return frames.Count + areas.Count;
    }

    /// <summary>Gives frames (<paramref name="lineMap"/>) and areas (<paramref name="areaMap"/>) new labels, all at once,
    /// with their assignments, loads and hinges.</summary>
    public static void RenameLabels(StructuralModel m, IReadOnlyDictionary<string, string> lineMap, IReadOnlyDictionary<string, string> areaMap)
    {
        // Hinges go by label: read them all first, put them back under the new labels.
        var hinges = m.LineAssigns.Select(a => (a.Label, a.Story, H: PropertyDefs.HingesOf(m, a.Label, a.Story))).Where(x => x.H.Count > 0).ToList();
        foreach (var (l, st, _) in hinges) PropertyDefs.SetHinges(m, l, st, []);
        string L(string x) => lineMap.TryGetValue(x, out var v) ? v : x; string A(string x) => areaMap.TryGetValue(x, out var v) ? v : x;
        foreach (var l in m.Lines) l.Label = L(l.Label);
        foreach (var a in m.Areas) a.Label = A(a.Label);
        StoryKeep.FollowLabels(m, lineMap, areaMap);
        foreach (var (l, st, h) in hinges) PropertyDefs.SetHinges(m, L(l), st, h);
    }
}
