using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// What a frame carries at places along it (point and trapezoidal loads, hinges), shared out when the frame is divided, joined or reversed in
/// an ETABS model, by the rules of ETABS 23.2's own saves DIV1, REV1 and JOI1 of refused-5 (2027-01-01; Ahmed: everything ETABS does, we do).
/// A load keeps its place on the member: a part of a divided frame has what lies on it at its new relative distance, a point load at the
/// cut going to the part before it, and a trapezoid cut in two at the value it has there. A uniform load over a part of a joined frame
/// becomes a trapezoid of one value.
/// </summary>
public static partial class ModelOps
{
    static bool Etabs(StructuralModel m) => m.Target is "" or ProgramOptions.Etabs;

    /// <summary>The programs whose frames share out what lies along them when divided, joined or reversed: all three. SAP2000 and SAFE follow
    /// the rules ETABS's saves showed until their own saves say otherwise (Ahmed 2027-01-01).</summary>
    static bool Shares(StructuralModel m) => Etabs(m) || m.Target is ProgramOptions.Sap2000 or ProgramOptions.Safe;

    static double? Word(List<string> tokens, string word) => E2kText.Value(tokens, word) is { } v && E2kText.TryNumber(v, out var n) ? n : null;

    static void SetWord(List<string> tokens, string word, double value)
    {
        var text = E2kText.Number(Math.Round(value, 12));
        var at = tokens.FindIndex(t => t.Equals(word, StringComparison.OrdinalIgnoreCase));
        if (at >= 0 && at + 1 < tokens.Count) tokens[at + 1] = text; else tokens.AddRange([word, text]);
    }

    static string TypeOf(LineLoad l) => E2kText.Unquote(E2kText.Value(l.Tokens, "TYPE") ?? "").ToUpperInvariant();

    /// <summary>Whether a load's place along its frame is known: one on the whole length, a point load, or a trapezoid of two values.</summary>
    static bool Placed(LineLoad l) => WholeLength(l) || TypeOf(l) is "UNIFM" || TypeOf(l) is "POINTF" or "POINTM" && Word(l.Tokens, "RDIST") is not null
        || TypeOf(l) is "TRAPF" or "TRAPM" && Word(l.Tokens, "FSTART") is not null && Word(l.Tokens, "FEND") is not null && Word(l.Tokens, "RDSTART") is not null && Word(l.Tokens, "RDEND") is not null
            && l.Tokens.Count(t => t.Equals("FSTART", StringComparison.OrdinalIgnoreCase)) == 1;

    /// <summary>The part of a load between two places along its frame (0 to 1), or null where none of it lies there.</summary>
    static LineLoad? Between(LineLoad l, double from, double to)
    {
        var c = Clone(l);
        if (WholeLength(l) || TypeOf(l) is "UNIFM") return c;
        if (TypeOf(l) is "POINTF" or "POINTM")
        {
            var at = Word(l.Tokens, "RDIST")!.Value;
            if (at > to + 1e-9 || at <= from + 1e-9 && !(from == 0 && at >= 0)) return null;
            SetWord(c.Tokens, "RDIST", Math.Min(1, (at - from) / (to - from)));
            return c;
        }
        double a = Word(l.Tokens, "RDSTART")!.Value, b = Word(l.Tokens, "RDEND")!.Value, v = Word(l.Tokens, "FSTART")!.Value, w = Word(l.Tokens, "FEND")!.Value;
        double s = Math.Max(a, from), e = Math.Min(b, to);
        if (e - s <= 1e-9) return null;
        double Value(double t) => v + (w - v) * (t - a) / (b - a);
        SetWord(c.Tokens, "FSTART", Value(s)); SetWord(c.Tokens, "FEND", Value(e));
        SetWord(c.Tokens, "RDSTART", (s - from) / (to - from)); SetWord(c.Tokens, "RDEND", (e - from) / (to - from));
        return c;
    }

    /// <summary>A load of a frame that becomes the part from <paramref name="from"/> to <paramref name="to"/> of a longer one; from above to
    /// when it ran the other way (B26 of JOI1: a point load at 0.25 went to 0.875).</summary>
    static LineLoad OnPart(LineLoad l, double from, double to)
    {
        var c = Clone(l);
        double On(double t) => from + (to - from) * t;
        if (TypeOf(l) is "POINTF" or "POINTM") { SetWord(c.Tokens, "RDIST", On(Word(l.Tokens, "RDIST")!.Value)); return c; }
        double a = 0, b = 1, v, w;
        if (TypeOf(l) is "UNIFF" or "UNIFM")
        {
            v = w = Word(l.Tokens, "FVAL") ?? 0;
            var type = c.Tokens.FindIndex(t => t.Equals("TYPE", StringComparison.OrdinalIgnoreCase));
            c.Tokens[type + 1] = E2kText.Quote(TypeOf(l) == "UNIFF" ? "TRAPF" : "TRAPM");
            var at = c.Tokens.FindIndex(t => t.Equals("FVAL", StringComparison.OrdinalIgnoreCase));
            if (at >= 0) c.Tokens.RemoveRange(at, 2);
        }
        else (a, b, v, w) = (Word(l.Tokens, "RDSTART")!.Value, Word(l.Tokens, "RDEND")!.Value, Word(l.Tokens, "FSTART")!.Value, Word(l.Tokens, "FEND")!.Value);
        if (to < from) (a, b, v, w) = (b, a, w, v);
        SetWord(c.Tokens, "FSTART", v); SetWord(c.Tokens, "FEND", w); SetWord(c.Tokens, "RDSTART", On(a)); SetWord(c.Tokens, "RDEND", On(b));
        return c;
    }

    /// <summary>A frame's hinges, each line as it is but for its relative distance, which <paramref name="where"/> gives (null: not on this frame).</summary>
    static List<(double At, string Tail)> HingesAt(StructuralModel m, Obj o, Func<double, double?> where)
    {
        var list = new List<(double, string)>();
        var head = new List<(double, string)>();
        double? now = null;
        var any = false;
        foreach (var line in PropertyDefs.HingeLinesOf(m, o.Label, o.Story))
        {
            var t = E2kText.Tokenize(line);
            var at = t.FindIndex(w => w is "RELDIST" or "RDISTANCE");
            if (at >= 0 && at + 1 < t.Count && E2kText.TryNumber(t[at + 1], out var d))
            {
                (any, now) = (true, where(d) is { } to ? Math.Round(to, 12) : null);
                if (now is { } put) { t[at + 1] = E2kText.Number(put); list.Add((put, string.Join("  ", t))); }
            }
            else if (t.Contains("LOCATIONTYPE")) throw new ArgumentException($"{o} has a hinge whose place along it is not a relative distance: take it off first.");
            // Before the first hinge: how the frame's hinges are given. After one: more of that hinge (HYSTYPE), which goes where it goes.
            else if (!any) head.Add((double.NegativeInfinity, string.Join("  ", t)));
            else if (now is { } with) list.Add((with, string.Join("  ", t)));
        }
        return list.Count == 0 ? [] : [.. head, .. list];
    }

    /// <summary>The hinges in their order along the frame, each with its own lines, under one heading line (DIV1, REV1 and JOI1 of ETABS 23.2).</summary>
    static void PutHinges(StructuralModel m, Obj o, List<(double At, string Tail)> hinges)
    {
        if (hinges.Count == 0) return;
        var raw = m.Passthrough.Find(r => r.Heading == PropertyDefs.HingeHeading);
        if (raw is null) m.Passthrough.Add(raw = new RawSection { Heading = PropertyDefs.HingeHeading, After = "LINE ASSIGNS" });
        var heads = hinges.Where(h => double.IsNegativeInfinity(h.At)).Select(h => h.Tail).Distinct();
        var rest = hinges.Where(h => !double.IsNegativeInfinity(h.At)).OrderBy(h => h.At).Select(h => h.Tail);
        raw.Lines.AddRange(heads.Concat(rest).Select(t => $"  HINGEASSIGN  {E2kText.Quote(o.Label)}  {E2kText.Quote(o.Story)}  {t}"));
    }

    /// <summary>A frame of ETABS's between two joints (each a plan point and its story's number), under the label of one of the same kind and
    /// points that stands on other stories, as ETABS has one label for them, or a label of its own.</summary>
    static (LineObject Line, string Story) LineBetween(StructuralModel m, LineObject like, (string Point, int Level) i, (string Point, int Level) j)
    {
        var story = m.Stories[Math.Max(i.Level, j.Level)].Name;
        // Each SAP2000 frame is an object of its own: no label stands on two stories there.
        var line = m.Target == ProgramOptions.Sap2000 ? null : m.Lines.Find(l => l.Kind == like.Kind && l.Label != like.Label && l.StoriesBelowI == j.Level - i.Level && l.PointI == i.Point && l.PointJ == j.Point);
        if (line is not null && m.LineOn(line.Label, story) is not null) throw new ArgumentException($"{line.Label}@{story} already stands where a frame of {like.Label} would go.");
        if (line is null)
            m.Lines.Add(line = new LineObject
            {
                Label = ModelEdit.NextName(m.Lines.Select(l => l.Label), Prefix(like.Label, like.Kind == LineKind.Beam ? "B" : like.Kind == LineKind.Column ? "C" : "D")),
                Kind = like.Kind, PointI = i.Point, PointJ = j.Point, StoriesBelowI = j.Level - i.Level, Extra = [.. like.Extra],
            });
        return (line, story);
    }

    /// <summary>The joints of an object, each a plan point and its story's number.</summary>
    static List<(string Point, int Level)> JointsOf(StructuralModel m, Obj o)
    {
        var s = m.StoryIndex(o.Story);
        if (o.Line) return m.Line(o.Label) is { } l ? [(l.PointI, s - l.BelowI), (l.PointJ, s - l.BelowJ)] : [];
        return m.Area(o.Label) is { } a ? [.. a.PointNames.Select((p, k) => (p, s - a.StoriesBelow[k]))] : [];
    }

    /// <summary>A copy of any object of an ETABS model (dx, dy) on in plan and dz up, under a label of its own: each joint hangs under the
    /// lowest level above it, over the top story or under the base as far as it stands there (M01 to M06 of refused-5, ETABS 23.2,
    /// 2027-01-01).</summary>
    static Obj CopyAnyUp(StructuralModel m, Obj o, double dx, double dy, double dz)
    {
        var old = JointsOf(m, o);
        var places = m.PlacesOf([.. old.Select(j => m.Elevation(j.Level) - m.Point(j.Point)!.Below + dz)]);
        var now = old.Select((j, k) => (Point: m.PointAt(m.Point(j.Point)!.X + dx, m.Point(j.Point)!.Y + dy, places[k].Below).Name, places[k].Level)).ToList();
        if (o.Line)
        {
            if (EtabsObjects.Curve(m, "line", o.Label, o.Story) is not null) throw new ArgumentException($"{o} is curved: a curved beam goes from one story's level to another's.");
            var (line, story) = LineBetween(m, m.Line(o.Label)!, now[0], now[1]);
            var assign = Clone(m.LineAssigns.First(a => a.Label == o.Label && a.Story == o.Story));
            (assign.Label, assign.Story) = (line.Label, story);
            m.LineAssigns.Add(assign);
            foreach (var l in m.LineLoads.Where(l => l.Object == o.Label && l.Story == o.Story).ToList()) { var c = Clone(l); (c.Object, c.Story) = (line.Label, story); m.LineLoads.Add(c); }
            PutHinges(m, new Obj(true, line.Label, story), HingesAt(m, o, d => d));
            return new Obj(true, line.Label, story);
        }
        if ((m.Curves ?? []).Any(c => c.Kind == "area" && c.Label == o.Label && c.Story == o.Story) || (m.UserMeshes ?? []).Any(u => u.Label == o.Label && u.Story == o.Story))
            throw new ArgumentException($"{o} has curved edges or a mesh of its own: it goes from one story's level to another's.");
        var area = m.Area(o.Label)!;
        var top = now.Max(n => n.Level);
        var (names, below, on) = (now.Select(n => n.Point).ToList(), now.Select(n => top - n.Level).ToList(), m.Stories[top].Name);
        var made = m.Areas.Find(a => a.Kind == area.Kind && a.Label != area.Label && a.PointNames.SequenceEqual(names) && a.StoriesBelow.SequenceEqual(below));
        if (made is not null && m.AreaOn(made.Label, on) is not null) throw new ArgumentException($"There is already a slab or wall {made.Label}@{on} where {o} would be moved to.");
        if (made is null)
            m.Areas.Add(made = new AreaObject { Label = ModelEdit.NextName(m.Areas.Select(a => a.Label), Prefix(area.Label, area.Kind == AreaKind.Wall ? "W" : "F")), Kind = area.Kind, PointNames = names, StoriesBelow = below, Extra = [.. area.Extra] });
        var aa = Clone(m.AreaAssigns.First(a => a.Label == o.Label && a.Story == o.Story));
        (aa.Label, aa.Story) = (made.Label, on);
        m.AreaAssigns.Add(aa);
        foreach (var l in m.AreaLoads.Where(l => l.Object == o.Label && l.Story == o.Story).ToList()) { var c = Clone(l); (c.Object, c.Story) = (made.Label, on); m.AreaLoads.Add(c); }
        return new Obj(false, made.Label, on);
    }

    /// <summary>A joint whose objects have all moved away goes with them, its support and loads with it (the column's foot of M01), and its
    /// plan point goes when nothing else stands on it.</summary>
    static void JointsGoAlong(StructuralModel m, List<(string Point, int Level)> joints, double dx, double dy, double dz)
    {
        var used = m.LineAssigns.Select(a => new Obj(true, a.Label, a.Story)).Concat(m.AreaAssigns.Select(a => new Obj(false, a.Label, a.Story))).SelectMany(o => JointsOf(m, o)).ToHashSet();
        var gone = new List<string>();
        foreach (var j in joints.Where(j => !used.Contains(j)))
        {
            var p = m.Point(j.Point);
            if (p is null) continue;
            var (level, below) = m.PlacesOf([m.Elevation(j.Level) - p.Below + dz])[0];
            var (was, story, to) = (m.Stories[j.Level].Name, m.Stories[level].Name, m.PointAt(p.X + dx, p.Y + dy, below).Name);
            foreach (var a in m.PointAssigns.Where(a => a.Point == j.Point && a.Story == was).ToList())
                if (m.PointOn(to, story) is null) (a.Point, a.Story) = (to, story); else m.PointAssigns.Remove(a);
            foreach (var l in m.PointLoads.Where(l => l.Object == j.Point && l.Story == was)) (l.Object, l.Story) = (to, story);
            gone.Add(j.Point);
        }
        StorySpans.DropPoints(m, gone.Distinct());
    }

    /// <summary>A column or brace turned end for end (Reverse Frame Connectivity), as ETABS 23.2 leaves it in REV1: a new label whose first
    /// point is the upper one, on the same story, its loads at the relative distances they had.</summary>
    static Obj ReverseUpright(StructuralModel m, Obj o, bool local = false)
    {
        var line = m.Line(o.Label)!;
        var s = m.StoryIndex(o.Story);
        var (made, story) = LineBetween(m, line, (line.PointJ, s - line.BelowJ), (line.PointI, s - line.BelowI));
        var now = new Obj(true, made.Label, story);
        var assign = Clone(m.LineAssigns.First(a => a.Label == o.Label && a.Story == o.Story));
        assign.Label = made.Label; assign.Story = story;
        if (!local) TurnEnds(assign);
        if (!local && m.Target == ProgramOptions.Sap2000) TurnAngle(assign);
        var (loads, hinges) = (m.LineLoads.Where(l => l.Object == o.Label && l.Story == o.Story).Select(Clone).ToList(), HingesAt(m, o, d => local ? d : 1 - d));
        foreach (var l in loads) (l.Object, l.Story) = (made.Label, story);
        if (!local && m.Target == ProgramOptions.Sap2000) loads.ForEach(TurnPlace);
        TakeGroups(m, o, now);
        Remove(m, o);
        m.LineAssigns.Add(assign);
        m.LineLoads.AddRange(loads);
        PutHinges(m, now, hinges);
        return now;
    }

    /// <summary>A SAP2000 frame's load stays where it stands when the frame is turned end for end: its distances count from the new I end, a trapezoid's two
    /// sizes change places. SAP2000 26.3's own Assign > Frame > Reverse Connectivity, its choice "Keep Assigns in Same Global Orientation", made 2 to 8 from 0.2 to 0.9 into 8 to 2 from 0.1 to 0.8 (R1, 2027-01-01);
    /// ETABS keeps the relative distances instead (REV1).</summary>
    /// <remarks>Its local axes 1 and 3 point the other way after the turn and axis 2 stays, so a load given in axis 1 or 3, force or moment, point or along the
    /// frame, changes its sign and one in axis 2 or a global direction does not (REV0 to REV1 of gaps-053, every kind on a beam, a column and a brace, 2027-01-01).</remarks>
    static void TurnPlace(LineLoad l)
    {
        if (TypeOf(l) is "UNIFF" or "UNIFM" or "TRAPF" or "TRAPM" or "POINTF" or "POINTM" && E2kText.Unquote(E2kText.Value(l.Tokens, "DIR") ?? "") is "1" or "3")
            for (var k = 0; k + 1 < l.Tokens.Count; k++)
                if (l.Tokens[k].ToUpperInvariant() is "FVAL" or "MVAL" or "FSTART" or "FEND" or "MSTART" or "MEND" && E2kText.TryNumber(l.Tokens[k + 1], out var n) && n != 0)
                    l.Tokens[k + 1] = E2kText.Number(-n);
        if (!Placed(l) || WholeLength(l)) return;
        if (Word(l.Tokens, "RDIST") is { } at) SetWord(l.Tokens, "RDIST", 1 - at);
        if (Word(l.Tokens, "RDSTART") is not { } a || Word(l.Tokens, "RDEND") is not { } b || Word(l.Tokens, "FSTART") is not { } v || Word(l.Tokens, "FEND") is not { } w) return;
        SetWord(l.Tokens, "RDSTART", 1 - b); SetWord(l.Tokens, "RDEND", 1 - a); SetWord(l.Tokens, "FSTART", w); SetWord(l.Tokens, "FEND", v);
    }

    /// <summary>The angle of a SAP2000 frame's local axes changes its sign when the frame is turned end for end, so the section stands as it stood (REV1, 30 to -30).</summary>
    static void TurnAngle(LineAssign assign)
    {
        if (PropertyDefs.Value(assign.Extra, "ANG") is { } v && E2kText.TryNumber(v, out var n) && n != 0) PropertyDefs.Put(assign.Extra, "ANG", E2kText.Number(-n));
    }

    /// <summary>A frame's releases and end offsets change ends, those of a second frame on its line too.</summary>
    static void TurnEnds(LineAssign assign)
    {
        var (ri, rj) = PropertyDefs.ReleasesOf(assign);
        PropertyDefs.SetReleases(assign, rj, ri);
        TurnRows(assign);
        foreach (var s in assign.Seconds ?? []) { var x = new LineAssign { Extra = s.Extra }; var (i2, j2) = PropertyDefs.ReleasesOf(x); PropertyDefs.SetReleases(x, j2, i2); }
        foreach (var l in assign.Extra.Concat((assign.Seconds ?? []).SelectMany(s => s.Extra)))
            for (var k = 0; k + 1 < l.Count; k += 2)
                l[k] = l[k] switch { "LENGTHOFFI" => "LENGTHOFFJ", "LENGTHOFFJ" => "LENGTHOFFI", _ => l[k] };
    }

    /// <summary>A frame's groups go with it under its new label: the program keeps the object (its unique name) in its groups, and a line left on
    /// the old label named a frame no longer on that story (every-option test on 00-base, Ehab 2026-12-07: a beam put in a group in the
    /// same session, then reversed, was refused on the save).</summary>
    static void TakeGroups(StructuralModel m, Obj from, Obj to)
    {
        foreach (var raw in m.Passthrough.Where(r => r.Heading == GroupDefs.Heading))
            for (var i = 0; i < raw.Lines.Count; i++)
                if (E2kText.Tokenize(raw.Lines[i]) is { Count: 5 } t && t[0] == "GROUP" && t[2] == "LINE" && E2kText.Unquote(t[3]) == from.Label && E2kText.Unquote(t[4]) == from.Story)
                {
                    var at = raw.Lines[i].IndexOf(t[3], raw.Lines[i].IndexOf("LINE", StringComparison.Ordinal), StringComparison.Ordinal);
                    raw.Lines[i] = raw.Lines[i][..at] + E2kText.Quote(to.Label) + raw.Lines[i][(at + t[3].Length)..];
                }
    }

    /// <summary>Edit > Edit Frames > Join Frames in an ETABS model (JOI1): beams, columns or braces that run on in a straight line, end to end,
    /// become one frame from the first's far end to the last's, over as many stories as they stood on, with the first's section and
    /// assignments and the loads of both where they were.</summary>
    static List<Obj> JoinEtabs(StructuralModel m, IReadOnlyList<Obj> objects)
    {
        var left = objects.Where(o => o.Line).ToList();
        (string Point, int Level) End(Obj o, bool i) { var l = m.Line(o.Label)!; var s = m.StoryIndex(o.Story); return i ? (l.PointI, s - l.BelowI) : (l.PointJ, s - l.BelowJ); }
        double[] Place((string Point, int Level) e) { var p = m.Point(e.Point)!; return [p.X, p.Y, m.Elevation(e.Level) - p.Below]; }
        // Another frame ending at the joint between keeps it: the program would not lose that connection.
        bool Used((string Point, int Level) e, Obj a, Obj b) => m.LineAssigns.Any(g => m.StoryIndex(g.Story) >= e.Level && new Obj(true, g.Label, g.Story) is var o && o != a && o != b && m.Line(g.Label) is not null && (End(o, true) == e || End(o, false) == e));
        for (var changed = true; changed && left.Count > 1;)
        {
            changed = false;
            for (var x = 0; x < left.Count && !changed; x++)
                for (var y = 0; y < left.Count && !changed; y++)
                {
                    var (a, b) = (left[x], left[y]);
                    if (x == y || m.Line(a.Label)!.Kind != m.Line(b.Label)!.Kind) continue;
                    var (ai, aj, bi, bj) = (End(a, true), End(a, false), End(b, true), End(b, false));
                    var shared = new[] { ai, aj }.Intersect(new[] { bi, bj }).ToList();
                    if (shared.Count != 1 || Used(shared[0], a, b)) continue;
                    var at = shared[0];
                    var (farA, farB) = (ai == at ? aj : ai, bi == at ? bj : bi);
                    var (p, q, r) = (Place(farA), Place(at), Place(farB));
                    double[] u = [q[0] - p[0], q[1] - p[1], q[2] - p[2]], v = [r[0] - q[0], r[1] - q[1], r[2] - q[2]];
                    double la = Math.Sqrt(u.Sum(c => c * c)), lb = Math.Sqrt(v.Sum(c => c * c));
                    if (la <= 0 || lb <= 0 || u[0] * v[0] + u[1] * v[1] + u[2] * v[2] <= 0) continue;
                    double[] w = [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]];
                    if (Math.Sqrt(w.Sum(c => c * c)) / (la + lb) > ModelEdit.Tolerance * 10) continue;

                    var (aOn, bOn) = (m.LineAssigns.First(g => g.Label == a.Label && g.Story == a.Story), m.LineAssigns.First(g => g.Label == b.Label && g.Story == b.Story));
                    if (aOn.Seconds is { Count: > 0 } || bOn.Seconds is { Count: > 0 }) throw new ArgumentException($"{(aOn.Seconds is { Count: > 0 } ? a : b)} has a second frame on its line, which one frame cannot keep.");
                    if ((m.Curves ?? []).Any(c => c.Kind == "line" && (c.Label == a.Label && c.Story == a.Story || c.Label == b.Label && c.Story == b.Story))) continue;
                    var (aLoads, bLoads) = (m.LineLoads.Where(l => l.Object == a.Label && l.Story == a.Story).ToList(), m.LineLoads.Where(l => l.Object == b.Label && l.Story == b.Story).ToList());
                    foreach (var l in aLoads.Concat(bLoads)) if (!Placed(l)) throw new ArgumentException($"{new Obj(true, l.Object, l.Story)} has a {TypeOf(l)} load whose place along it is not known: take it off first.");
                    static List<string> Words(IEnumerable<LineLoad> loads) => [.. loads.Select(l => string.Join(" ", l.Tokens)).OrderBy(z => z, StringComparer.Ordinal)];
                    List<LineLoad> Warm(List<LineLoad> loads) => loads.Where(l => TypeOf(l) is "TEMP" or "TEMPERATURE").ToList();
                    if (!Words(Warm(aLoads)).SequenceEqual(Words(Warm(bLoads)))) throw new ArgumentException($"{a} and {b} have different temperatures: one frame cannot keep both. Make them the same first.");

                    // The first one's way round. The cut is at t; each of the two keeps its own way along its part.
                    var same = aj == at;
                    var t = same ? la / (la + lb) : lb / (la + lb);
                    var (line, story) = same ? LineBetween(m, m.Line(a.Label)!, farA, farB) : LineBetween(m, m.Line(a.Label)!, farB, farA);
                    var now = new Obj(true, line.Label, story);
                    var (aFrom, aTo) = same ? (0.0, t) : (t, 1.0);
                    var (bFrom, bTo) = same ? bi == at ? (t, 1.0) : (1.0, t) : bj == at ? (0.0, t) : (t, 0.0);
                    List<LineLoad> loads;
                    if (aLoads.Concat(bLoads).All(l => WholeLength(l) || TypeOf(l) == "UNIFM") && Words(aLoads).SequenceEqual(Words(bLoads))) loads = aLoads.Select(Clone).ToList();
                    else loads = [.. Warm(aLoads).Select(Clone), .. aLoads.Except(Warm(aLoads)).Select(l => OnPart(l, aFrom, aTo)), .. bLoads.Except(Warm(bLoads)).Select(l => OnPart(l, bFrom, bTo))];
                    foreach (var l in loads) (l.Object, l.Story) = (now.Label, now.Story);
                    List<(double At, string Tail)> hinges = [.. HingesAt(m, a, d => aFrom + (aTo - aFrom) * d), .. HingesAt(m, b, d => bFrom + (bTo - bFrom) * d)];

                    var (ri, rj) = PropertyDefs.ReleasesOf(aOn); var (si, sj) = PropertyDefs.ReleasesOf(bOn);
                    var endB = bi == farB ? si : sj;
                    var assign = Clone(aOn); (assign.Label, assign.Story) = (now.Label, now.Story);
                    if (same) { PropertyDefs.SetReleases(assign, ri, endB); PropertyDefs.Remove(assign.Extra, "LENGTHOFFJ"); }
                    else { PropertyDefs.SetReleases(assign, endB, rj); PropertyDefs.Remove(assign.Extra, "LENGTHOFFI"); }
                    RowOffsets(assign, same, !same);
                    PlaceRows(assign, (aOn, d => aFrom + (aTo - aFrom) * d), (bOn, d => bFrom + (bTo - bFrom) * d));
                    Remove(m, a); Remove(m, b);
                    m.LineAssigns.Add(assign);
                    m.LineLoads.AddRange(loads);
                    PutHinges(m, now, hinges);
                    left.Remove(a); left.Remove(b); left.Add(now);
                    changed = true;
                }
        }
        return left;
    }
}
