using System.Text.Json.Serialization;

namespace CsiProMax.Model;

// ETABS 23.2's objects beyond frames and shells, as ETABS itself writes them in its .e2k (read from ETABS's own export of
// a scratch model and from 388 of the engineers' .e2k files on Ahmed's PC, 2026-12-04; project memory
// csi-promax-etabs-object-syntax): link objects, curved beams and floor edges, reference points and planes, dimension
// lines and developed elevations. Each is read, kept, changed by the Engine's Draw, Assign and Edit menus and written
// back in ETABS's own words, so it reaches ETABS whether the .e2k is imported by hand or by CSI ProMax.

/// <summary>A two-joint link object: $ LINK CONNECTIVITIES (LINK "K1" POINT1 "Story1" "1" POINT2 "Story1" "2") and
/// $ LINK ASSIGNS (LINKASSIGN "K1" PROPERTY "LinCap" ANG 30). Each end is a plan point on a story, so a link may join
/// two stories. ETABS 23.2 has no one-joint (grounded) link object: its API and its table both refuse one (2026-12-04),
/// and no engineer's file has one; a support at one joint is a point spring (Assign > Joint > Springs).</summary>
public sealed class LinkObject
{
    public string Label { get; set; } = "";
    /// <summary>The name the file has it under, when its Information form gave it another since; null when it has not.</summary>
    public string? NameInFile { get; set; }
    public string StoryI { get; set; } = "";
    public string PointI { get; set; } = "";
    public string StoryJ { get; set; } = "";
    public string PointJ { get; set; } = "";
    /// <summary>What follows the J end on the LINK line, as read.</summary>
    public List<string> Extra { get; set; } = [];
    /// <summary>The link property (Define > Link/Support Properties); null when the file gives none.</summary>
    public string? Property { get; set; }
    /// <summary>Assign > Link > Local Axes: the angle in degrees (ETABS writes ANG only when it is not 0).</summary>
    public double Angle { get; set; }
    /// <summary>The rest of each LINKASSIGN line, as read.</summary>
    public List<List<string>> AssignExtra { get; set; } = [];
}

/// <summary>A curved beam (or wall) or a curved floor edge: $ LINE CURVE DATA (LINECURVEDATA "B1" "Story2" CURVETYPE
/// "Circular Curve" NUMCURVEPTS 3, then POINT k GLOBALX x GLOBALY y GLOBALZ z) and $ AREA CURVE DATA (AREACURVEDATA
/// "F1" "2ND" EDGENUM 2 ...). The object's own LINE or AREA line stays as for a straight one. Points in global
/// coordinates: for a circular curve the I end, the J end, then a point on the arc; for a multilinear or spline curve
/// every point in order from I to J.</summary>
public sealed class CurveData
{
    /// <summary>"line" for a beam's curve, "area" for a floor edge's.</summary>
    public string Kind { get; set; } = "line";
    public string Label { get; set; } = "";
    public string Story { get; set; } = "";
    /// <summary>For a floor edge: ETABS's EDGENUM. 0 for a line.</summary>
    public int Edge { get; set; }
    /// <summary>ETABS's words: "Circular Curve", "Multilinear Curve", "Spline Curve" (or "Bezier Curve").</summary>
    public string Type { get; set; } = "Circular Curve";
    /// <summary>[x, y, z] in the model's units.</summary>
    public List<double[]> Points { get; set; } = [];
    /// <summary>What follows NUMCURVEPTS on the curve's first line (TENSION for a spline), as read.</summary>
    public List<string> Extra { get; set; } = [];

    /// <summary>The curve types ETABS 23.2 has (Beam Object Curve Data's CurveType: Circular, Multilinear, Bezier, Spline).</summary>
    public static readonly string[] Types = ["Circular Curve", "Multilinear Curve", "Bezier Curve", "Spline Curve"];
}

/// <summary>Draw > Draw Reference Points: REFERENCEPOINT "G1" X 3000 Y 3000 VISIBLE "Yes" in $ GRIDS.</summary>
public sealed class ReferencePoint
{
    public string System { get; set; } = "G1";
    public double X { get; set; }
    public double Y { get; set; }
    public bool Visible { get; set; } = true;
    public List<string> Extra { get; set; } = [];
}

/// <summary>A general grid line of a grid system (Grid System Data's General Grids, a line at any angle from X1, Y1 to
/// X2, Y2 in the system's own axes): GENGRID "G2" LABEL "GG1" X1 0 Y1 0 X2 12000 Y2 12000 VISIBLE "Yes" BUBBLELOC "End"
/// in $ GRIDS, after the system's X and Y lines (ETABS 23.2's save E7, 2026-12-14; written for Ahmed 2026-12-23).</summary>
public sealed class GeneralGridLine
{
    public string System { get; set; } = "G1";
    public string Label { get; set; } = "";
    public double X1 { get; set; }
    public double Y1 { get; set; }
    public double X2 { get; set; }
    public double Y2 { get; set; }
    public bool Visible { get; set; } = true;
    public bool BubbleAtEnd { get; set; } = true;
    public List<string> Extra { get; set; } = [];

    /// <summary>The line in another system, everything else the same (a grid system's copy).</summary>
    public GeneralGridLine In(string system) => new() { System = system, Label = Label, X1 = X1, Y1 = Y1, X2 = X2, Y2 = Y2, Visible = Visible, BubbleAtEnd = BubbleAtEnd, Extra = [.. Extra] };
}

/// <summary>Draw > Draw Reference Planes: REFERENCEPLANE "G1" Z 4500 VISIBLE "Yes" LABEL "RP1" in $ GRIDS.</summary>
public sealed class ReferencePlane
{
    public string System { get; set; } = "G1";
    public double Z { get; set; }
    public string Label { get; set; } = "";
    public bool Visible { get; set; } = true;
    public List<string> Extra { get; set; } = [];
}

/// <summary>Draw > Draw Dimension Lines: DIMLINE GX1 .. GY1 .. GX2 .. GY2 .. PX1 .. PY1 .. PX2 .. PY2 .. in
/// $ DIMENSION LINES (G: the two points measured, P: where the line is drawn). ETABS's own dimensioning of a grid
/// system is DIMLINE DEFAULTSYSTEM G1: <see cref="DefaultSystem"/>.</summary>
public sealed class DimensionLine
{
    /// <summary>The grid system of an ETABS default line (DIMLINE DEFAULTSYSTEM G1); null for a line drawn by the user.</summary>
    public string? DefaultSystem { get; set; }
    public double X1 { get; set; }
    public double Y1 { get; set; }
    public double X2 { get; set; }
    public double Y2 { get; set; }
    public double DrawX1 { get; set; }
    public double DrawY1 { get; set; }
    public double DrawX2 { get; set; }
    public double DrawY2 { get; set; }
    public List<string> Extra { get; set; } = [];
}

/// <summary>Draw > Draw Developed Elevation Definition: ELEVATION "Elev1" PTCOORDS "x1 y1    x2 y2 ..." in
/// $ DEVELOPED ELEVATIONS, a line in plan the elevation unfolds along.</summary>
public sealed class DevelopedElevation
{
    public string Name { get; set; } = "";
    /// <summary>[x, y] in plan, in order.</summary>
    public List<double[]> Points { get; set; } = [];
    public List<string> Extra { get; set; } = [];
}

/// <summary>The Engine's edits on these objects. Pure, so the tests run it.</summary>
public static class EtabsObjects
{
    /// <summary>A link's two ends in space ([x, y, z]); null when a point or story is missing.</summary>
    public static (double[] I, double[] J)? Ends(StructuralModel m, LinkObject k)
    {
        double[]? At(string story, string point)
        {
            var s = m.StoryIndex(story);
            var p = m.Point(point);
            return s < 0 || p is null ? null : [p.X, p.Y, m.Elevation(s) - p.Below];
        }
        return At(k.StoryI, k.PointI) is { } i && At(k.StoryJ, k.PointJ) is { } j ? (i, j) : null;
    }

    /// <summary>The model's links, never null.</summary>
    public static List<LinkObject> Links(StructuralModel m) => m.Links ?? [];

    public static LinkObject? Link(StructuralModel m, string label) => m.Links?.Find(k => k.Label == label);

    /// <summary>Draw > Draw Links: a link from (x1, y1) on <paramref name="storyI"/> to (x2, y2) on <paramref name="storyJ"/>.
    /// Its ends are joints where nothing else is, as ETABS makes them.</summary>
    public static LinkObject Add(StructuralModel m, double x1, double y1, string storyI, double x2, double y2, string storyJ, string? property, double angle = 0)
    {
        foreach (var s in new[] { storyI, storyJ })
            if (m.StoryIndex(s) < 0) throw new ArgumentException($"There is no story '{s}'.");
        if (Math.Abs(x1 - x2) <= ModelEdit.Tolerance && Math.Abs(y1 - y2) <= ModelEdit.Tolerance && m.StoryIndex(storyI) == m.StoryIndex(storyJ))
            throw new ArgumentException("A link joins two joints: its two ends are at one place. (ETABS has no one-joint link object; a support at one joint is a point spring.)");
        var pi = m.PointAt(x1, y1);
        var pj = m.PointAt(x2, y2);
        return AddAt(m, pi.Name, m.Stories[m.StoryIndex(storyI)].Name, pj.Name, m.Stories[m.StoryIndex(storyJ)].Name, property, angle);
    }

    private static LinkObject AddAt(StructuralModel m, string pointI, string storyI, string pointJ, string storyJ, string? property, double angle)
    {
        if (property is not null && !PropertyExists(m, property)) throw new ArgumentException($"There is no link property '{property}'.");
        var k = new LinkObject
        {
            Label = ModelEdit.NextName(Links(m).Select(x => x.Label), "K"),
            PointI = pointI, StoryI = storyI, PointJ = pointJ, StoryJ = storyJ, Property = property, Angle = angle,
        };
        (m.Links ??= []).Add(k);
        return k;
    }

    /// <summary>The Information form's Unique Name of a link, which is the link's own name (its Label reads N.A.).</summary>
    public static void Rename(StructuralModel m, string label, string name)
    {
        name = name.Trim();
        var k = Link(m, label) ?? throw new ArgumentException($"There is no link '{label}'.");
        if (name.Length == 0) throw new ArgumentException("The unique name cannot be empty.");
        if (name.Contains('"')) throw new ArgumentException("The unique name cannot hold a quote mark.");
        if (name == label) return;
        if (Links(m).Any(x => x != k && x.Label.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException($"There is a link '{name}' already.");
        k.NameInFile ??= label;
        k.Label = name;
    }

    /// <summary>Whether a link property of that name is defined (the .e2k's LINK PROPERTIES or ETABS's link tables).</summary>
    public static bool PropertyExists(StructuralModel m, string name) =>
        PropertyDefs.Links(m).Any(l => l.Name == name) || EtabsLinkTables.Tables.Keys.Any(t => m.DefinitionTables?.GetValueOrDefault(t)?.Exists(r => r.GetValueOrDefault("Name") == name) == true);

    /// <summary>Takes links out; their joints stay, as ETABS leaves them.</summary>
    public static int Delete(StructuralModel m, IEnumerable<string> labels)
    {
        var set = labels.ToHashSet();
        var n = m.Links?.RemoveAll(k => set.Contains(k.Label)) ?? 0;
        if (m.Links is { Count: 0 }) m.Links = null;
        return n;
    }

    /// <summary>Edit > Edit Links > Reverse Link Connectivity: end I becomes end J.</summary>
    public static void Reverse(LinkObject k)
    {
        (k.PointI, k.PointJ) = (k.PointJ, k.PointI);
        (k.StoryI, k.StoryJ) = (k.StoryJ, k.StoryI);
    }

    /// <summary>Edit > Edit Links > Divide Links: a link into <paramref name="parts"/> equal links in a row, each with its
    /// property and local axis. A joint between two stories' levels is a plan point that far below the story above
    /// (the .e2k's third POINT number), as ETABS writes such a joint.</summary>
    public static List<LinkObject> Divide(StructuralModel m, LinkObject k, int parts)
    {
        if (parts < 2) throw new ArgumentException("Divide into 2 parts or more.");
        var ends = Ends(m, k) ?? throw new ArgumentException($"Link {k.Label}'s ends are not in the model.");
        var made = new List<LinkObject> { k };
        var (lastPoint, lastStory) = (k.PointI, k.StoryI);
        var (endPoint, endStory) = (k.PointJ, k.StoryJ);
        var list = Links(m);
        var at = list.IndexOf(k);
        for (var n = 1; n <= parts; n++)
        {
            string point, story;
            if (n == parts) (point, story) = (endPoint, endStory);
            else
            {
                var f = (double)n / parts;
                double x = ends.I[0] + f * (ends.J[0] - ends.I[0]), y = ends.I[1] + f * (ends.J[1] - ends.I[1]), z = ends.I[2] + f * (ends.J[2] - ends.I[2]);
                (point, story) = JointAt(m, x, y, z);
            }
            if (n == 1) { k.PointJ = point; k.StoryJ = story; }
            else
            {
                var part = new LinkObject
                {
                    Label = ModelEdit.NextName(list.Select(x => x.Label), "K"), PointI = lastPoint, StoryI = lastStory, PointJ = point, StoryJ = story,
                    Property = k.Property, Angle = k.Angle, Extra = [.. k.Extra], AssignExtra = k.AssignExtra.Select(l => l.ToList()).ToList(),
                };
                list.Insert(++at, part);
                made.Add(part);
            }
            (lastPoint, lastStory) = (point, story);
        }
        return made;
    }

    /// <summary>A joint at (x, y, z): on the lowest story level at or above z, that far below it.</summary>
    public static (string Point, string Story) JointAt(StructuralModel m, double x, double y, double z, string? near = null)
    {
        var tol = ModelEdit.Tolerance * 10;
        var i = m.Levels(near).FirstOrDefault(s => m.Elevation(s) >= z - tol, -1);
        if (i < 0) throw new ArgumentException($"Z = {z} is above the top story.");
        var below = Math.Abs(m.Elevation(i) - z) <= tol ? 0 : m.Elevation(i) - z;
        if (below == 0) return (m.PointAt(x, y).Name, m.Stories[i].Name);
        var p = m.Points.Find(q => Math.Abs(q.X - x) <= ModelEdit.Tolerance && Math.Abs(q.Y - y) <= ModelEdit.Tolerance && Math.Abs(q.Below - below) <= ModelEdit.Tolerance);
        if (p is null) m.Points.Add(p = new PlanPoint { Name = ModelEdit.NextName(m.Points.Select(q => q.Name), ""), X = x, Y = y, Below = below });
        return (p.Name, m.Stories[i].Name);
    }

    /// <summary>Copies a link by (dx, dy) in plan and <paramref name="levels"/> stories up (Edit > Replicate and Move).</summary>
    public static LinkObject Copy(StructuralModel m, LinkObject k, double dx, double dy, int levels = 0)
    {
        var ends = Ends(m, k) ?? throw new ArgumentException($"Link {k.Label}'s ends are not in the model.");
        string Up(string story)
        {
            var i = m.StoryIndex(story) + levels;
            return i >= 0 && i < m.Stories.Count && m.Stories[i].Tower == m.Stories[m.StoryIndex(story)].Tower ? m.Stories[i].Name : throw new ArgumentException($"Link {k.Label} would go past the model's stories.");
        }
        var pi = m.Point(k.PointI)!; var pj = m.Point(k.PointJ)!;
        string P(PlanPoint p)
        {
            if (p.Below == 0) return m.PointAt(p.X + dx, p.Y + dy).Name;
            var q = m.Points.Find(o => Math.Abs(o.X - p.X - dx) <= ModelEdit.Tolerance && Math.Abs(o.Y - p.Y - dy) <= ModelEdit.Tolerance && Math.Abs(o.Below - p.Below) <= ModelEdit.Tolerance);
            if (q is null) m.Points.Add(q = new PlanPoint { Name = ModelEdit.NextName(m.Points.Select(o => o.Name), ""), X = p.X + dx, Y = p.Y + dy, Below = p.Below });
            return q.Name;
        }
        var made = AddAt(m, P(pi), Up(k.StoryI), P(pj), Up(k.StoryJ), k.Property, k.Angle);
        made.Extra = [.. k.Extra]; made.AssignExtra = k.AssignExtra.Select(l => l.ToList()).ToList();
        return made;
    }

    /// <summary>
    /// Edit > Copy and Paste, Replicate and Move of a link: a copy whose ends are the link's own, moved in plan by
    /// <paramref name="to"/> and up by <paramref name="dz"/>, with its property, local axis and what else it carries. An
    /// end that lands between two stories is a joint that far below the story above. Cut and Copy are on in ETABS 23.2 with
    /// only a link selected (Edit/edit-links-reverse.jpg, Ahmed 2026-12-22: the forms that still differed).
    /// </summary>
    public static LinkObject CopyTo(StructuralModel m, LinkObject k, Func<double, double, (double X, double Y)> to, double dz)
    {
        var ends = Ends(m, k) ?? throw new ArgumentException($"Link {k.Label}'s ends are not in the model.");
        var (xi, yi) = to(ends.I[0], ends.I[1]);
        var (xj, yj) = to(ends.J[0], ends.J[1]);
        double zi = ends.I[2] + dz, zj = ends.J[2] + dz, tol = ModelEdit.Tolerance * 10;
        bool Same(double x, double y, double z, double[] p) => Math.Abs(x - p[0]) <= ModelEdit.Tolerance && Math.Abs(y - p[1]) <= ModelEdit.Tolerance && Math.Abs(z - p[2]) <= tol;
        if (Same(xi, yi, zi, ends.I) && Same(xj, yj, zj, ends.J)) throw new ArgumentException($"Link {k.Label} would be copied onto itself: give an offset or another story.");
        if (Math.Min(zi, zj) < m.Elevation(m.BaseOf(m.StoryIndex(k.StoryI))) - tol) throw new ArgumentException($"Link {k.Label} would go below the model's base.");
        var (pi, si) = JointAt(m, xi, yi, zi, k.StoryI);
        var (pj, sj) = JointAt(m, xj, yj, zj, k.StoryJ);
        var made = AddAt(m, pi, si, pj, sj, k.Property, k.Angle);
        made.Extra = [.. k.Extra]; made.AssignExtra = k.AssignExtra.Select(l => l.ToList()).ToList();
        return made;
    }

    /// <summary>After Story Data changes: links on a story taken away go, a renamed story's links follow it; so do curves.</summary>
    public static void StoriesChanged(StructuralModel m, IReadOnlyDictionary<string, string> renamed, IReadOnlySet<string> gone)
    {
        string R(string s) => renamed.TryGetValue(s, out var n) ? n : s;
        if (m.Links is not null)
        {
            m.Links.RemoveAll(k => gone.Contains(k.StoryI) || gone.Contains(k.StoryJ));
            foreach (var k in m.Links) { k.StoryI = R(k.StoryI); k.StoryJ = R(k.StoryJ); }
            if (m.Links.Count == 0) m.Links = null;
        }
        if (m.Curves is not null)
        {
            m.Curves.RemoveAll(c => gone.Contains(c.Story));
            foreach (var c in m.Curves) c.Story = R(c.Story);
            if (m.Curves.Count == 0) m.Curves = null;
        }
        if (m.UserMeshes is not null)
        {
            m.UserMeshes.RemoveAll(u => gone.Contains(u.Story));
            foreach (var u in m.UserMeshes) u.Story = R(u.Story);
            if (m.UserMeshes.Count == 0) m.UserMeshes = null;
        }
        SlabObjectsFollow(m, renamed, gone);
        // A group keeps its objects through a story's rename (GROUP "G" LINE "B1" "Story2" names the story): a member
        // left under the old name was on no story, and the save's read-back refused the rename (0.4.113 every-option test
        // on 00-base, define_stories rename after a section cut's group, Ehab 2026-12-07).
        // A design overwrite of an object on a story (PIERDATA "C4" "ROOF-TOC" ..., CONCRETEDATA "D7" "ROOF-TOC" ...) names
        // the story the same way: the run copy's ROOF-TOC renamed left 26 PIERDATA and 61 CONCRETEDATA lines behind.
        if (renamed.Count == 0) return;
        static bool Groups(string heading) => heading.Trim() == GroupDefs.Heading;
        static bool Overwrites(string heading) => heading.Trim().EndsWith("OVERWRITES", StringComparison.OrdinalIgnoreCase);
        void Follow(List<string> lines, bool groups)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                var t = E2k.E2kText.Tokenize(lines[i]);
                var at = groups ? (t.Count == 5 && t[0] == "GROUP" ? 4 : -1) : (t.Count >= 3 && t[0].EndsWith("DATA", StringComparison.Ordinal) ? 2 : -1);
                if (at < 0 || !renamed.TryGetValue(E2k.E2kText.Unquote(t[at]), out var to)) continue;
                t[at] = E2k.E2kText.Quote(to);
                lines[i] = "  " + E2k.E2kText.Line(t);
            }
        }
        foreach (var raw in m.Passthrough.Where(r => Groups(r.Heading) || Overwrites(r.Heading))) Follow(raw.Lines, Groups(raw.Heading));
        foreach (var (heading, lines) in m.UnparsedLines.Where(kv => Groups(kv.Key) || Overwrites(kv.Key))) Follow(lines, Groups(heading));
    }

    /// <summary>
    /// The slab's own objects that name their story, each with where the name stands: on a story taken away they go with it, on
    /// a renamed one they follow. A design strip (STRIP "CSA5" STORY "Story1" NUMSEGS 1 POINT ...: on SAFE 20.1's RC-PN the
    /// strips kept the old name and the save's read back refused the rename, every-option test, Ehab 2026-12-14); a slab design
    /// overwrite (SLABSTRIPDESIGNOVERWRITES "CSA5" "Story1" LAYER "A" ..., SLABFEMDESIGNOVERWRITES, PUNCHINGSHEAROVERWRITES
    /// and PUNCHINGSHEARPERIMETER "point" "story": the twelve strip overwrites of RC-PN, Ahmed 2026-12-17); a tendon's rows and
    /// slab rebar. Before 2026-12-23 those on a deleted story stayed in the model, so 00-base's top story with a design strip
    /// on it could not be deleted (every option on the merged code).
    /// </summary>
    static void SlabObjectsFollow(StructuralModel m, IReadOnlyDictionary<string, string> renamed, IReadOnlySet<string> gone)
    {
        static int StoryAt(string heading, List<string> t) => heading.Trim() switch
        {
            SlabDefs.StripGeometry => t.Count > 0 && t[0] == "STRIP" && t.IndexOf("STORY") is > 0 and var at && at + 1 < t.Count ? at + 1 : -1,
            SlabDefs.StripOverwrites or SlabDefs.FemOverwrites or SlabDefs.PunchingOverwrites or SlabDefs.PunchingPerimeter or SlabDefs.PunchingOpenings =>
                t.Count > 2 && t[0] is "SLABSTRIPDESIGNOVERWRITES" or "SLABFEMDESIGNOVERWRITES" or "PUNCHINGSHEAROVERWRITES" or "PUNCHINGSHEARPERIMETER" or "PUNCHINGSHEAROPENINGS" ? 2 : -1,
            SlabDefs.TendonConnect or SlabDefs.TendonLayout or SlabDefs.TendonProfile or SlabDefs.TendonSupports or SlabDefs.TendonAssigns or SlabDefs.TendonLoads =>
                t.Count > 2 && t[0].StartsWith("TENDON", StringComparison.Ordinal) ? 2 : -1,
            _ => -1,
        };
        void Follow(string heading, List<string> lines)
        {
            for (var i = lines.Count - 1; i >= 0; i--)
            {
                var t = E2k.E2kText.Tokenize(lines[i]);
                var at = StoryAt(heading, t);
                if (at < 0) continue;
                var story = E2k.E2kText.Unquote(t[at]);
                if (gone.Contains(story)) lines.RemoveAt(i);
                else if (renamed.TryGetValue(story, out var to)) { t[at] = E2k.E2kText.Quote(to); lines[i] = "  " + E2k.E2kText.Line(t); }
            }
        }
        foreach (var raw in m.Passthrough) Follow(raw.Heading, raw.Lines);
        foreach (var (heading, lines) in m.UnparsedLines) Follow(heading, lines);
        if (m.Kept?.GetValueOrDefault(SlabDefs.SlabRebarKept) is not { } bars) return;
        bars.RemoveAll(r => gone.Contains(r.GetValueOrDefault("Story", "")));
        foreach (var r in bars) if (renamed.TryGetValue(r.GetValueOrDefault("Story", ""), out var to)) r["Story"] = to;
        if (bars.Count == 0) m.Kept.Remove(SlabDefs.SlabRebarKept);
    }

    /// <summary>After story heights change: a curve's points (in global coordinates, as ETABS keeps them) go to its story's
    /// new level, and a user mesh moves up or down with its story (its top at the level).</summary>
    /// <paramref name="before"/>, each story's elevation before the change under its name after it, keeps a point on
    /// another level on that level: a wall's bottom edge stays at the story below (every-option recount 2026-12-21 on
    /// 00-base: define_stories after set_curve wall put wall W2's bottom edge at its top, and every later save refused it).
    public static void FollowLevels(StructuralModel m, IReadOnlyDictionary<string, double>? before = null)
    {
        const double tol = 1e-6;
        var now = Enumerable.Range(0, m.Stories.Count).ToDictionary(i => m.Stories[i].Name, m.Elevation, StringComparer.Ordinal);
        foreach (var c in m.Curves ?? [])
        {
            var s = m.StoryIndex(c.Story); if (s < 0) continue;
            var z = m.Elevation(s);
            if (before is null || !before.TryGetValue(c.Story, out var was)) { c.Points = c.Points.Select(p => new[] { p[0], p[1], z }).ToList(); continue; }
            double Moved(double pz)
            {
                foreach (var (name, e) in before)
                    if (Math.Abs(e - pz) <= tol * Math.Max(1, Math.Abs(e)) && now.TryGetValue(name, out var to)) return to;
                return pz + (z - was);
            }
            c.Points = c.Points.Select(p => new[] { p[0], p[1], Moved(p[2]) }).ToList();
        }
        foreach (var u in m.UserMeshes ?? [])
        {
            var s = m.StoryIndex(u.Story); if (s < 0 || u.Points.Count == 0) continue;
            var dz = m.Elevation(s) - u.Points.Max(p => p[2]);
            if (Math.Abs(dz) > 1e-12) u.Points = u.Points.Select(p => new[] { p[0], p[1], p[2] + dz }).ToList();
        }
    }

    /// <summary>After Edit > Merge Joints: a link's ends follow their joints; a link left with both ends at one joint goes.</summary>
    public static void PointsMerged(StructuralModel m, IReadOnlyDictionary<string, string> map)
    {
        if (m.Links is null) return;
        foreach (var k in m.Links)
        {
            if (map.TryGetValue(k.PointI, out var i)) k.PointI = i;
            if (map.TryGetValue(k.PointJ, out var j)) k.PointJ = j;
        }
        m.Links.RemoveAll(k => k.PointI == k.PointJ && k.StoryI == k.StoryJ);
        if (m.Links.Count == 0) m.Links = null;
    }

    // ---- curves ----

    /// <summary>A frame's or floor edge's curve; null when it is straight.</summary>
    public static CurveData? Curve(StructuralModel m, string kind, string label, string story, int edge = 0) =>
        m.Curves?.Find(c => c.Kind == kind && c.Label == label && c.Story == story && c.Edge == edge);

    /// <summary>Draw > Line Drawing Type, Assign > Frame > Modify/Show Frame Type, Modify/Show Slab Edge Type: the
    /// beam's (or floor edge's) curve, through <paramref name="through"/> ([x, y] points in plan between its ends, at its
    /// level). Straight (no points, or the type "Straight Line") takes the curve away. A circular curve takes one point
    /// on the arc; multilinear and spline curves take one point or more, in order from I to J.</summary>
    public static CurveData? SetCurve(StructuralModel m, string kind, string label, string story, int edge, string type, IReadOnlyList<double[]> through, string? tension = null)
    {
        // A wall (Wall Object Curve Data): ETABS 23.2 takes its plan curve once and writes it twice, EDGENUM 1 along the
        // bottom at the level below and EDGENUM 3 along the top, J to I (captured on Ahmed's PC 2026-12-04).
        if (kind == "wall")
        {
            var w = Physical.Areas(m).FirstOrDefault(x => x.Label == label && x.Story == story) ?? throw new ArgumentException($"There is no wall {label}@{story}.");
            if (w.Kind != AreaKind.Wall || w.Corners.Count != 4) throw new ArgumentException($"{label}@{story} is not a wall of one bay.");
            double[] P(Xyz v) => [v.X, v.Y, v.Z];
            var bottom = Make(m, "area", label, story, 1, P(w.Corners[0]), P(w.Corners[1]), type, through, tension);
            var top = Make(m, "area", label, story, 3, P(w.Corners[2]), P(w.Corners[3]), type, through.Reverse().ToList(), tension);
            m.Curves?.RemoveAll(c => c.Kind == "area" && c.Label == label && c.Story == story && c.Edge is 1 or 3);
            if (bottom is null || top is null) { if (m.Curves is { Count: 0 }) m.Curves = null; return null; }
            (m.Curves ??= []).AddRange([bottom, top]);
            return bottom;
        }
        var (i, j) = CurveEnds(m, kind, label, story, edge);
        var made = Make(m, kind, label, story, edge, i, j, type, through, tension);
        m.Curves?.RemoveAll(c => c.Kind == kind && c.Label == label && c.Story == story && c.Edge == edge);
        if (made is not null) (m.Curves ??= []).Add(made);
        if (m.Curves is { Count: 0 }) m.Curves = null;
        return made;
    }

    /// <summary>The curve from i to j of the type through the points, checked; null for a straight line.</summary>
    private static CurveData? Make(StructuralModel m, string kind, string label, string story, int edge, double[] i, double[] j, string type, IReadOnlyList<double[]> through, string? tension)
    {
        if (type.StartsWith("Straight", StringComparison.OrdinalIgnoreCase) || through.Count == 0) return null;
        var word = CurveData.Types.FirstOrDefault(t => t.StartsWith(type.Split(' ')[0], StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"There is no curve type '{type}'. ETABS has: Straight Line, {string.Join(", ", CurveData.Types)}.");
        if (word == "Circular Curve" && through.Count != 1) throw new ArgumentException("A circular curve goes through one point between its ends.");
        if (word == "Circular Curve" && Collinear(i, j, through[0])) throw new ArgumentException("The arc's point is on the straight line between the ends: that is a straight line.");
        var z = i[2];
        var mid = through.Select(p => new[] { p[0], p[1], z }).ToList();
        return new CurveData
        {
            Kind = kind, Label = label, Story = story, Edge = edge, Type = word,
            Points = word == "Circular Curve" ? [i, j, mid[0]] : [i, .. mid, j],
            Extra = word == "Spline Curve" ? ["TENSION", tension ?? "0"] : [],
        };
    }

    private static bool Collinear(double[] a, double[] b, double[] c)
    {
        var (ux, uy) = (b[0] - a[0], b[1] - a[1]);
        var (vx, vy) = (c[0] - a[0], c[1] - a[1]);
        return Math.Abs(ux * vy - uy * vx) <= 1e-9 * (ux * ux + uy * uy + vx * vx + vy * vy);
    }

    /// <summary>The two ends ([x, y, z]) of a beam or of a floor's edge (edge n runs from corner n to corner n + 1, from 1).</summary>
    public static (double[] I, double[] J) CurveEnds(StructuralModel m, string kind, string label, string story, int edge)
    {
        if (kind == "line")
        {
            var f = Physical.Frames(m).FirstOrDefault(x => x.Label == label && x.Story == story) ?? throw new ArgumentException($"There is no frame {label}@{story}.");
            if (f.Kind != LineKind.Beam) throw new ArgumentException($"{label}@{story} is a {f.Kind.ToString().ToLowerInvariant()}: ETABS curves beams (Draw Beam/Column/Brace, Line Drawing Type).");
            return ([f.I.X, f.I.Y, f.I.Z], [f.J.X, f.J.Y, f.J.Z]);
        }
        var a = Physical.Areas(m).FirstOrDefault(x => x.Label == label && x.Story == story) ?? throw new ArgumentException($"There is no floor {label}@{story}.");
        if (a.Kind != AreaKind.Floor) throw new ArgumentException($"{label}@{story} is not a floor: ETABS curves a floor's edges (Modify/Show Slab Edge Type).");
        if (edge < 1 || edge > a.Corners.Count) throw new ArgumentException($"Floor {label}@{story} has edges 1 to {a.Corners.Count}.");
        var p = a.Corners[edge - 1]; var q = a.Corners[edge % a.Corners.Count];
        return ([p.X, p.Y, p.Z], [q.X, q.Y, q.Z]);
    }

    /// <summary>Points along a curve for drawing it ([x, y, z]), its ends included: an arc as 24 chords, a spline as a
    /// Catmull-Rom curve through its points, a Bezier curve on its control points, a multilinear curve as its points.</summary>
    public static List<double[]> Polyline(CurveData c)
    {
        if (c.Points.Count < 2) return c.Points;
        if (c.Type == "Circular Curve" && c.Points.Count >= 3) return Arc(c.Points[0], c.Points[1], c.Points[2]);
        // A SAP2000 curved frame as SAP2000 keeps it: its own segments in space ([I, J, third point]; sap-kinds-am V01).
        if (SapCurve.Type(c.Type) is not null && c.Points.Count >= 3) return SapCurve.Points(c);
        if (c.Type == "Bezier Curve" && c.Points.Count >= 3)
        {
            // A Bezier curve on its control points (de Casteljau): it starts at I, ends at J and passes near the others.
            var outb = new List<double[]>();
            for (var k = 0; k <= 24; k++)
            {
                var u = k / 24.0;
                var q = c.Points.Select(p => (double[])p.Clone()).ToList();
                for (var r = q.Count - 1; r > 0; r--)
                    for (var a = 0; a < r; a++) q[a] = [.. Enumerable.Range(0, 3).Select(d => q[a][d] + u * (q[a + 1][d] - q[a][d]))];
                outb.Add(q[0]);
            }
            outb[0] = c.Points[0]; outb[^1] = c.Points[^1];
            return outb;
        }
        if (c.Type == "Spline Curve" && c.Points.Count >= 3)
        {
            var pts = c.Points; var outp = new List<double[]>();
            for (var s = 0; s + 1 < pts.Count; s++)
            {
                var p0 = pts[Math.Max(0, s - 1)]; var p1 = pts[s]; var p2 = pts[s + 1]; var p3 = pts[Math.Min(pts.Count - 1, s + 2)];
                for (var t = 0; t < 8; t++)
                {
                    var u = t / 8.0;
                    outp.Add(Enumerable.Range(0, 3).Select(d => 0.5 * (2 * p1[d] + (-p0[d] + p2[d]) * u + (2 * p0[d] - 5 * p1[d] + 4 * p2[d] - p3[d]) * u * u + (-p0[d] + 3 * p1[d] - 3 * p2[d] + p3[d]) * u * u * u)).ToArray());
                }
            }
            outp.Add(pts[^1]);
            return outp;
        }
        return c.Points;
    }

    /// <summary>The arc from a to b through c (in the level plane), as 24 chords.</summary>
    public static List<double[]> Arc(double[] a, double[] b, double[] c, int n = 24)
    {
        double ax = a[0], ay = a[1], bx = b[0], by = b[1], cx = c[0], cy = c[1];
        var d = 2 * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
        if (Math.Abs(d) < 1e-12) return [a, b];
        var ux = ((ax * ax + ay * ay) * (by - cy) + (bx * bx + by * by) * (cy - ay) + (cx * cx + cy * cy) * (ay - by)) / d;
        var uy = ((ax * ax + ay * ay) * (cx - bx) + (bx * bx + by * by) * (ax - cx) + (cx * cx + cy * cy) * (bx - ax)) / d;
        var r = Math.Sqrt((ax - ux) * (ax - ux) + (ay - uy) * (ay - uy));
        double A(double x, double y) => Math.Atan2(y - uy, x - ux);
        double ta = A(ax, ay), tb = A(bx, by), tc = A(cx, cy);
        double Norm(double t) { while (t < 0) t += 2 * Math.PI; while (t >= 2 * Math.PI) t -= 2 * Math.PI; return t; }
        // Go from a to b the way that passes c.
        var sweep = Norm(tb - ta);
        if (Norm(tc - ta) > sweep) sweep -= 2 * Math.PI;
        var outp = new List<double[]>();
        for (var k = 0; k <= n; k++)
        {
            var t = ta + sweep * k / n;
            outp.Add([ux + r * Math.Cos(t), uy + r * Math.Sin(t), a[2] + (b[2] - a[2]) * k / n]);
        }
        outp[0] = a; outp[^1] = b;
        return outp;
    }

    /// <summary>The point a fraction <paramref name="t"/> (0 to 1) of the way along a circular or multilinear curve, by length.</summary>
    public static double[] At(CurveData c, double t)
    {
        var p = c.Type == "Circular Curve" && c.Points.Count >= 3 ? Arc(c.Points[0], c.Points[1], c.Points[2], 720) : c.Points;
        var lens = new List<double> { 0 };
        for (var i = 1; i < p.Count; i++) lens.Add(lens[^1] + Math.Sqrt(Enumerable.Range(0, 3).Sum(d => (p[i][d] - p[i - 1][d]) * (p[i][d] - p[i - 1][d]))));
        var want = t * lens[^1];
        for (var i = 1; i < p.Count; i++)
            if (lens[i] >= want - 1e-12)
            {
                var f = lens[i] - lens[i - 1] <= 0 ? 0 : (want - lens[i - 1]) / (lens[i] - lens[i - 1]);
                return [.. Enumerable.Range(0, 3).Select(d => p[i - 1][d] + f * (p[i][d] - p[i - 1][d]))];
            }
        return p[^1];
    }

    /// <summary>The piece of a circular or multilinear curve from fraction <paramref name="t0"/> to <paramref name="t1"/> of its length.</summary>
    public static CurveData Part(CurveData c, string label, double t0, double t1)
    {
        var a = At(c, t0); var b = At(c, t1);
        List<double[]> pts;
        if (c.Type == "Circular Curve") pts = [a, b, At(c, (t0 + t1) / 2)];
        else
        {
            // The multilinear curve's own points that fall inside the piece, in order.
            var lens = new List<double> { 0 };
            for (var i = 1; i < c.Points.Count; i++) lens.Add(lens[^1] + Math.Sqrt(Enumerable.Range(0, 3).Sum(d => (c.Points[i][d] - c.Points[i - 1][d]) * (c.Points[i][d] - c.Points[i - 1][d]))));
            pts = [a, .. c.Points.Where((_, i) => lens[i] > t0 * lens[^1] + 1e-9 && lens[i] < t1 * lens[^1] - 1e-9), b];
        }
        return new CurveData { Kind = c.Kind, Label = label, Story = c.Story, Edge = c.Edge, Type = c.Type, Points = pts, Extra = [.. c.Extra] };
    }

    /// <summary>
    /// A spline or Bezier curve cut at shares of its length (0 to 1, ends left out), as ETABS 23.2 makes it when its frame is divided: a multilinear curve
    /// for each part. ETABS draws the curve as Windows draws one (each span in even steps, halved or doubled as it bends, every point on a sixteenth of a
    /// mm) and keeps of those points the ones 1 ft or more from the one before, with the curve's own. Each cut lies on a rougher drawing of the same curve,
    /// and ETABS measures it from the wrong end of the step it falls in: its halves of a 4.3 m curve meet 140 mm past the middle, and the second may start by
    /// going back to a point it has passed. Copied as it is, so that the model is the one ETABS would make (B17 of DIV1 and of CUR-T5, CUR-3 and CUR-BEZ:
    /// every point within 0.03 mm; of CUR-UNEVEN the cut within 0.2 mm, and 2 of its 15 points half a step further along the curve; 2027-01-01).
    /// </summary>
    /// <remarks>ETABS draws in the model's own length unit: in a model of kip and ft every point lies on a sixteenth of a foot, and a curve of a few units is
    /// drawn and cut on one and the same drawing, finer than a large one's (CURFT1 and CURFT2, 13 ft long, 2027-01-02: every point of both). Where small ends is taken as
    /// Windows's own 1,024 units, not seen in ETABS.</remarks>
    /// <param name="unit">The model's own length unit, in the unit the curve is given in.</param>
    /// <param name="foot">A foot in the model's own unit.</param>
    public static List<CurveData> Cut(CurveData c, IReadOnlyList<double> at, double unit, double foot)
    {
        static double Far(double[] a, double[] b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(d => (a[d] - b[d]) * (a[d] - b[d])));
        static List<double> Lengths(List<double[]> p) { var l = new List<double> { 0 }; for (var i = 1; i < p.Count; i++) l.Add(l[^1] + Far(p[i], p[i - 1])); return l; }
        var spans = Spans(c).Select(s => s.Select(p => p.Select(v => Math.Ceiling(v / unit * 16 - 1e-6) / 16).ToArray()).ToArray()).ToList();
        var small = Enumerable.Range(0, 2).All(d => spans.Max(s => s.Max(p => p[d])) - spans.Min(s => s.Min(p => p[d])) < 1024);
        var (fine, rough, own) = (small ? Drawn(spans, 2, 2) : Drawn(spans, 3.8, 3.8), small ? Drawn(spans, 2, 2) : Drawn(spans, 12, 11), c.Points.Select(p => p.Select(v => v / unit).ToArray()).ToList());
        var kept = new List<double[]> { own[0] };
        foreach (var (p, last, span) in fine.Skip(1))
            if (last && span < spans.Count - 1 && Far(p, own[span + 1]) < 0.1 && own[span + 1].All(v => Math.Abs(v * 16 - Math.Round(v * 16)) < 1e-6)) kept.Add(own[span + 1]);
            else if (last) kept.Add(span == spans.Count - 1 ? own[^1] : p);
            else if (Far(p, kept[^1]) >= foot * (1 - 1e-9)) kept.Add(p);
        var line = rough.Select(r => r.At).ToList();
        (line[0], line[^1]) = (own[0], own[^1]);
        var (along, far) = (Lengths(kept), Lengths(line));
        var ends = at.Select(t =>
        {
            var want = t * far[^1]; var k = Math.Min(far.FindLastIndex(l => l <= want), line.Count - 2);
            var f = 1 - (want - far[k]) / (far[k + 1] - far[k]);
            return Enumerable.Range(0, 3).Select(d => line[k][d] + f * (line[k + 1][d] - line[k][d])).ToArray();
        }).ToList();
        var made = new List<CurveData>();
        for (var k = 0; k <= at.Count; k++)
        {
            var (t0, t1) = (k == 0 ? 0 : at[k - 1], k == at.Count ? 1 : at[k]);
            List<double[]> pts = [k == 0 ? kept[0] : ends[k - 1], .. kept.Where((_, i) => i > 0 && i < kept.Count - 1 && along[i] >= t0 * along[^1] && along[i] < t1 * along[^1]), k == at.Count ? kept[^1] : ends[k]];
            made.Add(new CurveData { Kind = c.Kind, Label = c.Label, Story = c.Story, Edge = c.Edge, Type = "Multilinear Curve", Points = [.. pts.Select(p => p.Select(v => v * unit).ToArray())] });
        }
        return made;
    }

    /// <summary>The spans of a spline (through its points) or a Bezier curve, each as the four points of a Bezier span.</summary>
    private static List<double[][]> Spans(CurveData c)
    {
        var p = c.Points;
        if (c.Type == "Bezier Curve") return [[.. p]];
        double[] Near(int i, int from, int to, double by) => [.. Enumerable.Range(0, 3).Select(d => p[i][d] + by * (p[Math.Min(p.Count - 1, to)][d] - p[Math.Max(0, from)][d]) / 6)];
        return [.. Enumerable.Range(0, p.Count - 1).Select(s => new[] { p[s], Near(s, s - 1, s + 1, 1), Near(s + 1, s, s + 2, -1), p[s + 1] })];
    }

    /// <summary>
    /// The points Windows draws a curve of Bezier spans through (its stepping by differences, which halves the step where the curve bends by more than
    /// <paramref name="most"/> and doubles it where twice the step still bends by no more than <paramref name="least"/>), each on a sixteenth, with whether it ends a span, and which.
    /// </summary>
    private static List<(double[] At, bool Last, int Span)> Drawn(List<double[][]> spans, double most, double least)
    {
        var made = new List<(double[], bool, int)> { (spans[0][0], false, 0) };
        for (var s = 0; s < spans.Count; s++)
        {
            var q = spans[s];
            // the place, its step, and how the step changes at the step's far and near end, for x, y and z
            var e = Enumerable.Range(0, 3).Select(d => new[] { q[0][d], q[3][d] - q[0][d], 6 * (q[1][d] - 2 * q[2][d] + q[3][d]), 6 * (q[0][d] - 2 * q[1][d] + q[2][d]) }).ToArray();
            double Bend() => e.Max(x => Math.Max(Math.Abs(x[2]), Math.Abs(x[3])));
            double Twice() => 4 * e.Max(x => Math.Max(Math.Abs(x[3]), Math.Abs(2 * x[2] - x[3])));
            var left = 1;
            void Halve() { foreach (var x in e) { var far = (x[2] + x[3]) / 8; x[3] /= 4; x[1] = (x[1] - far) / 2; x[2] = far; } left *= 2; }
            void Step() { foreach (var x in e) { x[0] += x[1]; var far = x[2]; x[1] += far; x[2] += far - x[3]; x[3] = far; } left--; }
            while (Bend() > most && left < 4096) Halve();
            while (true)
            {
                Step();
                made.Add(([.. e.Select(x => Math.Floor(x[0] * 16 + 0.5) / 16)], left == 0, s));
                if (left == 0) break;
                if (Bend() > most && left < 4096) Halve();
                while (left % 2 == 0 && Twice() <= least) { foreach (var x in e) { x[1] += x[1] + x[2]; x[3] *= 4; x[2] = x[2] * 8 - x[3]; } left /= 2; }
            }
        }
        return made;
    }

    /// <summary>The curve's length, along its drawn polyline.</summary>
    public static double Length(CurveData c)
    {
        var p = Polyline(c); var len = 0.0;
        for (var i = 1; i < p.Count; i++) len += Math.Sqrt(Enumerable.Range(0, 3).Sum(d => (p[i][d] - p[i - 1][d]) * (p[i][d] - p[i - 1][d])));
        return len;
    }

    /// <summary>A curve run from its other end, as its frame is when it is reversed: a circular curve's two ends change places and the
    /// point it goes through stays third (B24 of REV1, ETABS 23.2, 2027-01-01); the points of any other kind run the other way.</summary>
    public static void Turn(CurveData c)
    {
        if (c.Points.Count < 2) return;
        // SAP2000's own curves hold the two ends first as well, then the third point.
        if (c.Type == "Circular Curve" || SapCurve.Types.Any(t => t.Name == c.Type)) (c.Points[0], c.Points[1]) = (c.Points[1], c.Points[0]);
        else c.Points.Reverse();
    }

    /// <summary>A curve's points moved with its object (Edit > Move, Replicate): by (dx, dy, dz).</summary>
    public static CurveData Moved(CurveData c, string label, string story, double dx, double dy, double dz) => new()
    {
        Kind = c.Kind, Label = label, Story = story, Edge = c.Edge, Type = c.Type, Extra = [.. c.Extra],
        Points = c.Points.Select(p => new[] { p[0] + dx, p[1] + dy, p[2] + dz }).ToList(),
    };

    // ---- reference points and planes, dimension lines, developed elevations ----

    public static ReferencePoint AddReferencePoint(StructuralModel m, double x, double y, string? system = null)
    {
        var p = new ReferencePoint { System = system ?? Sys(m), X = x, Y = y };
        (m.ReferencePoints ??= []).Add(p);
        return p;
    }

    public static ReferencePlane AddReferencePlane(StructuralModel m, double z, string? label = null, string? system = null)
    {
        var used = (m.ReferencePlanes ?? []).Select(p => p.Label).ToList();
        if (label is { Length: > 0 } && used.Contains(label)) throw new ArgumentException($"There is a reference plane '{label}' already.");
        var p = new ReferencePlane { System = system ?? Sys(m), Z = z, Label = label is { Length: > 0 } ? label : ModelEdit.NextName(used, "RP") };
        (m.ReferencePlanes ??= []).Add(p);
        return p;
    }

    /// <summary>A dimension line measuring from (x1, y1) to (x2, y2), drawn <paramref name="offset"/> to the left of that line
    /// (Draw Dimension Lines' Plan Offset Normal).</summary>
    public static DimensionLine AddDimensionLine(StructuralModel m, double x1, double y1, double x2, double y2, double offset)
    {
        var len = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        if (len <= ModelEdit.Tolerance) throw new ArgumentException("A dimension line's two points are apart.");
        var (nx, ny) = (-(y2 - y1) / len * offset, (x2 - x1) / len * offset);
        var d = new DimensionLine { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, DrawX1 = x1 + nx, DrawY1 = y1 + ny, DrawX2 = x2 + nx, DrawY2 = y2 + ny };
        (m.DimensionLines ??= []).Add(d);
        return d;
    }

    public static DevelopedElevation SetDevelopedElevation(StructuralModel m, string name, IReadOnlyList<double[]> plan)
    {
        if (name.Trim().Length == 0) throw new ArgumentException("Give the developed elevation a name.");
        if (plan.Count < 2) throw new ArgumentException("A developed elevation runs along two plan points or more.");
        var list = m.DevelopedElevations ??= [];
        var e = list.Find(x => x.Name == name);
        if (e is null) list.Add(e = new DevelopedElevation { Name = name });
        e.Points = plan.Select(p => new[] { p[0], p[1] }).ToList();
        return e;
    }

    private static string Sys(StructuralModel m) => m.GridSystem.Length > 0 ? m.GridSystem : "G1";
}

/// <summary>A shell meshed by the user (Edit > Edit Shells > Merge Shells to Create User Mesh, File > Import > User Mesh
/// as Shell Object): AREAUSERMESH "F31" "Base" NUMPOINTS 1592 NUMQUADS 1403, then POINT n x y z and QUAD n p1 p2 p3 p4
/// lines (a triangle repeats its third point), right under the area's own AREAASSIGN line in $ AREA ASSIGNS. The area
/// keeps its own outline (AREA line); the mesh is the analysis mesh ETABS uses for it.</summary>
public sealed class UserMesh
{
    public string Label { get; set; } = "";
    public string Story { get; set; } = "";
    /// <summary>[x, y, z] in the model's units, numbered from 1 in order.</summary>
    public List<double[]> Points { get; set; } = [];
    /// <summary>Four point numbers (from 1) per quad; a triangle repeats its third.</summary>
    public List<int[]> Quads { get; set; } = [];
    /// <summary>What follows NUMQUADS on the header line, as read.</summary>
    public List<string> Extra { get; set; } = [];
}
