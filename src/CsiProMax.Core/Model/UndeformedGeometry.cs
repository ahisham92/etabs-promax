using System.Text.RegularExpressions;

namespace CsiProMax.Model;

/// <summary>
/// What ETABS's Analyze > Modify Undeformed Geometry made of the model, as its .EDB keeps it (UndeformedGeometryData and the
/// two places of each joint; ETABS 23.2's own saves, forms-054 MG0 to MG3, 2027-01-02): what was asked, and each joint moved
/// with its place before and now. Target Displacement takes the case's displacements times the factor off the original
/// places; Scaled Mode Shape adds the mode, its largest displacement made the one asked. The .e2k has no word for it: there
/// the joints simply stand where they were moved to.
/// </summary>
public sealed class UndeformedGeometry
{
    /// <summary>0 none, 1 Target Displacement, 2 Scaled Mode Shape.</summary>
    public int Kind { get; set; }
    public string Case { get; set; } = "";
    public double Factor { get; set; } = 1;
    public string ModeCase { get; set; } = "";
    public int Mode { get; set; } = 1;
    public double Largest { get; set; } = 1;
    /// <summary>The direction of the largest displacement: 1 X, 2 Y, 3 Z, 4 resultant.</summary>
    public int Direction { get; set; } = 4;
    public List<MovedJoint> Joints { get; set; } = [];

    public sealed class MovedJoint
    {
        public string Point { get; set; } = "";
        public string Story { get; set; } = "";
        public double[] Original { get; set; } = [];
        public double[] Now { get; set; } = [];
    }

    public static string State(StructuralModel m) => m.Undeformed?.Kind switch { 1 => "Target Displacement", 2 => "Scaled Mode Shape", _ => "None" };

    public sealed record Done(int Joints, double Largest);

    /// <summary>A joint less than a tenth of a millimetre off keeps its plan point and its objects their labels; one further off
    /// stands on a point of its own and what meets there is drawn again under the next free label, story by story. ETABS 23.2 kept
    /// the points at 0.045 mm (MG1) and made new ones at 0.37 mm (MG2); where between them it changes is not known.</summary>
    public static double Near(StructuralModel m) => 1e-4 / (ModelUnits.LengthM(m.Units.Length) ?? 1);

    public static Done ToTarget(StructuralModel m, string loadCase, double factor, IReadOnlyDictionary<(string Point, string Story), double[]> u)
    {
        if (!RunCases.List(m).Any(c => c.Name == loadCase)) throw new ArgumentException($"There is no load case '{loadCase}'.");
        if (!double.IsFinite(factor) || factor == 0) throw new ArgumentException("The scale factor for displacements is a number other than 0.");
        if (m.Undeformed is { Kind: 2 }) throw new ArgumentException("The geometry was changed by a mode shape. Reinstate the original geometry first.");
        var was = m.Undeformed;
        return Change(m, new() { Kind = 1, Case = loadCase, Factor = factor, ModeCase = was?.ModeCase is { Length: > 0 } modal ? modal : First(m, true), Mode = was?.Mode ?? 1, Largest = was?.Largest ?? 1, Direction = was?.Direction ?? 4 },
            u, d => [-factor * d[0], -factor * d[1], -factor * d[2]]);
    }

    /// <summary>Scaled Mode Shape. ETABS 23.2 takes the deflected shape of the case in the form's other list (<paramref name="shapeCase"/>, Dead in its own
    /// saves MG2 and UG1), not the mode's, and makes its largest displacement the one asked: <paramref name="u"/> is that case's. Ahmed 2027-01-02: "Do
    /// exactly as ETABS".</summary>
    public static Done ToMode(StructuralModel m, string loadCase, int mode, double largest, string direction, IReadOnlyDictionary<(string Point, string Story), double[]> u, string? shapeCase = null)
    {
        if (!RunCases.List(m).Any(c => c.Name == loadCase)) throw new ArgumentException($"There is no load case '{loadCase}'.");
        if (mode < 1) throw new ArgumentException("The mode is a number from 1.");
        if (!double.IsFinite(largest) || largest == 0) throw new ArgumentException("The maximum displacement is a number other than 0.");
        var way = Array.FindIndex(["X", "Y", "Z", "RESULTANT"], d => d.Equals(direction, StringComparison.OrdinalIgnoreCase));
        if (way < 0) throw new ArgumentException("The direction is X, Y, Z or Resultant.");
        if (m.Undeformed is { Kind: 1 }) throw new ArgumentException("The geometry was changed to a target displacement. Reinstate the original geometry first.");
        var most = u.Values.Select(d => way == 3 ? Length(d) : Math.Abs(d[way])).DefaultIfEmpty(0).Max();
        if (most <= 0) throw new ArgumentException($"{(shapeCase is { Length: > 0 } ? shapeCase : $"Mode {mode} of {loadCase}")} has no displacement {(way == 3 ? "" : $"along {direction} ")}in the results.");
        if (shapeCase is { Length: > 0 } && !RunCases.List(m).Any(c => c.Name == shapeCase)) throw new ArgumentException($"There is no load case '{shapeCase}'.");
        var was = m.Undeformed;
        return Change(m, new() { Kind = 2, Case = shapeCase is { Length: > 0 } ? shapeCase : was?.Case is { Length: > 0 } other ? other : First(m, false), Factor = was?.Factor ?? 1, ModeCase = loadCase, Mode = mode, Largest = largest, Direction = way + 1 },
            // Along X, Y or Z ETABS moves the joints that way alone (UG1, mode 1 along X: 0 in Y, where the mode is largest, 2027-01-02).
            u, d => [.. Enumerable.Range(0, 3).Select(i => way == 3 || way == i ? d[i] * largest / most : 0)]);
    }

    public static Done Reinstate(StructuralModel m)
    {
        if (m.Undeformed is not { Kind: not 0 } was) throw new ArgumentException("The geometry is the original one: Modify Undeformed Geometry has not changed it.");
        return Change(m, new() { Kind = 0, Case = was.Case, Factor = was.Factor, ModeCase = was.ModeCase, Mode = was.Mode, Largest = was.Largest, Direction = was.Direction }, new Dictionary<(string, string), double[]>(), d => d);
    }

    /// <summary>The case the form's other list stands on, which ETABS keeps too: the first modal one (MG1), the first other one (MG2).</summary>
    static string First(StructuralModel m, bool modal) => m.LoadCases.Find(c => AnalysisDefs.CaseType(c).StartsWith("Modal", StringComparison.Ordinal) == modal)?.Name ?? "";

    static double Length(double[] d) => Math.Sqrt(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]);

    static double[] Place(StructuralModel m, string point, int story) => m.Point(point) is { } p ? [p.X, p.Y, m.Elevation(story) - p.Below] : throw new ArgumentException($"The model has no point {point}.");

    static Done Change(StructuralModel m, UndeformedGeometry state, IReadOnlyDictionary<(string Point, string Story), double[]> u, Func<double[], double[]> by)
    {
        SlabDefs.OpeningsAsAreas(m);
        try { return Move(m, state, u, by); }
        finally { SlabDefs.OpeningsAsLines(m); }
    }

    static Done Move(StructuralModel m, UndeformedGeometry state, IReadOnlyDictionary<(string Point, string Story), double[]> u, Func<double[], double[]> by)
    {
        var near = Near(m);
        var was = (m.Undeformed?.Joints ?? []).ToDictionary(j => (j.Point, j.Story), j => j);
        // Every joint: the ends and corners of the objects, and what is assigned to a joint alone.
        var joints = new HashSet<(string Point, int Story)>();
        foreach (var a in m.LineAssigns) if (m.Line(a.Label) is { } l && m.StoryIndex(a.Story) is >= 0 and var s) { joints.Add((l.PointI, s - l.BelowI)); joints.Add((l.PointJ, s - l.BelowJ)); }
        foreach (var a in m.AreaAssigns) if (m.Area(a.Label) is { } f && m.StoryIndex(a.Story) is >= 0 and var s) for (var k = 0; k < f.PointNames.Count; k++) joints.Add((f.PointNames[k], s - f.StoriesBelow.ElementAtOrDefault(k)));
        foreach (var a in m.PointAssigns) if (m.StoryIndex(a.Story) is >= 0 and var s) joints.Add((a.Point, s));
        foreach (var k in m.Links ?? []) { if (m.StoryIndex(k.StoryI) is >= 0 and var i) joints.Add((k.PointI, i)); if (m.StoryIndex(k.StoryJ) is >= 0 and var j) joints.Add((k.PointJ, j)); }
        joints.RemoveWhere(j => j.Story < 0 || m.Point(j.Point) is null);
        if (state.Kind != 0 && !joints.Any(j => u.ContainsKey((j.Point, m.Stories[j.Story].Name)))) throw new ArgumentException("The results have no displacement for a joint of this model.");

        var order = m.Points.Select((p, i) => (p.Name, i)).ToDictionary(p => p.Name, p => p.i);
        var moved = new Dictionary<(string, string), string>();
        var (count, largest) = (0, 0.0);
        var shifts = new Dictionary<(string, int), double[]>();
        foreach (var (point, story) in joints.OrderBy(j => j.Story).ThenBy(j => order[j.Point]).ToList())
        {
            var name = m.Stories[story].Name;
            var at = Place(m, point, story);
            var kept = was.GetValueOrDefault((point, name)) is { } k && Length([k.Now[0] - at[0], k.Now[1] - at[1], k.Now[2] - at[2]]) <= near ? k : null;
            var original = kept?.Original ?? at;
            var d = state.Kind != 0 && u.GetValueOrDefault((point, name)) is { } v ? by(v) : [0, 0, 0];
            if (d.Any(x => !double.IsFinite(x))) throw new ArgumentException($"Joint {point} at {name} has a displacement that is not a number.");
            double[] to = [original[0] + d[0], original[1] + d[1], original[2] + d[2]], from = kept?.Now ?? at;
            var step = Length([to[0] - from[0], to[1] - from[1], to[2] - from[2]]);
            if (step > 1e-12) { count++; largest = Math.Max(largest, step); }
            var stands = point;
            shifts[(point, story)] = [to[0] - from[0], to[1] - from[1], to[2] - from[2]];
            if (Enumerable.Range(0, 3).Any(i => Math.Abs(to[i] - at[i]) > near))
            {
                var below = m.Elevation(story) - to[2];
                if (Math.Abs(below) <= near) below = 0;
                stands = (m.Points.Find(p => Math.Abs(p.Below - below) <= near && Math.Abs(p.X - to[0]) <= near && Math.Abs(p.Y - to[1]) <= near) ?? New(to[0], to[1], below)).Name;
                moved[(point, name)] = stands;
            }
            if (state.Kind != 0 && Length(d) > 0) state.Joints.Add(new() { Point = stands, Story = name, Original = original, Now = to });
        }
        PlanPoint New(double x, double y, double below)
        {
            var p = new PlanPoint { Name = ModelEdit.NextName(m.Points.Select(p => p.Name), ""), X = x, Y = y, Below = below };
            m.Points.Add(p);
            return p;
        }
        foreach (var c in m.Curves ?? [])
        {
            if (m.StoryIndex(c.Story) is not (>= 0 and var s) || c.Points.Count < 2) continue;
            var ends = c.Kind == "line" ? m.Line(c.Label) is { } l ? [(l.PointI, s - l.BelowI), (l.PointJ, s - l.BelowJ)] : Array.Empty<(string, int)>()
                : m.Area(c.Label) is { } f && c.Edge >= 1 && c.Edge <= f.PointNames.Count ? [.. new[] { c.Edge - 1, c.Edge % f.PointNames.Count }.Select(k => (f.PointNames[k], s - f.StoriesBelow.ElementAtOrDefault(k)))] : [];
            if (ends.Length != 2 || !shifts.TryGetValue(ends[0], out var i) || !shifts.TryGetValue(ends[1], out var j)) continue;
            Shift(c.Type == "Circular Curve", c.Points.Count, i, j, (k, d) => c.Points[k] = [.. c.Points[k].Select((v, x) => v + d[x])]);
        }
        if (moved.Count > 0) Redraw(m, moved);
        m.Undeformed = state;
        return new(count, largest);
    }

    /// <summary>A curve's points as its two ends move: a circular one is kept as its ends and a point between them, the others in order.</summary>
    internal static void Shift(bool circular, int count, double[] atI, double[] atJ, Action<int, double[]> by)
    {
        for (var k = 0; k < count; k++)
        {
            var t = circular ? k == 0 ? 0 : k == 1 ? 1 : 0.5 : k / (double)(count - 1);
            by(k, [.. atI.Zip(atJ, (i, j) => (1 - t) * i + t * j)]);
        }
    }

    /// <summary>Each object with a joint that now stands on another plan point, drawn between the new ones under the next free label of its letter.</summary>
    static void Redraw(StructuralModel m, IReadOnlyDictionary<(string Point, string Story), string> moved)
    {
        string At(string point, int story) => story >= 0 && moved.TryGetValue((point, m.Stories[story].Name), out var to) ? to : point;
        static string Letter(string label) => Regex.Match(label, @"^[^\d]*").Value;
        var (lines, areas) = (new Dictionary<(string, string), string>(), new Dictionary<(string, string), string>());
        // Stories whose objects stand on the same points again share one label, as before a mode shape parted them; two on one story do not.
        var lineMade = new Dictionary<(string, string, string, int), string>();
        var taken = new HashSet<(string, string)>();
        foreach (var a in m.LineAssigns.OrderBy(a => m.StoryIndex(a.Story)).ToList())
        {
            if (m.Line(a.Label) is not { } l || m.StoryIndex(a.Story) is not (>= 0 and var s)) continue;
            var (i, j) = (At(l.PointI, s - l.BelowI), At(l.PointJ, s - l.BelowJ));
            if (i == l.PointI && j == l.PointJ) continue;
            if (!lineMade.TryGetValue((Letter(l.Label), i, j, l.StoriesBelowI), out var label) || taken.Contains((label, a.Story)))
            {
                lineMade[(Letter(l.Label), i, j, l.StoriesBelowI)] = label = ModelEdit.NextName(m.Lines.Select(x => x.Label), Letter(l.Label));
                m.Lines.Add(new() { Label = label, Kind = l.Kind, PointI = i, PointJ = j, StoriesBelowI = l.StoriesBelowI, Extra = [.. l.Extra] });
            }
            taken.Add((label, a.Story));
            lines[(l.Label, a.Story)] = label;
        }
        var areaMade = new Dictionary<(string, string), string>();
        foreach (var a in m.AreaAssigns.OrderBy(a => m.StoryIndex(a.Story)).ToList())
        {
            if (m.Area(a.Label) is not { } f || m.StoryIndex(a.Story) is not (>= 0 and var s)) continue;
            var to = f.PointNames.Select((p, k) => At(p, s - f.StoriesBelow.ElementAtOrDefault(k))).ToList();
            if (to.SequenceEqual(f.PointNames)) continue;
            if (!areaMade.TryGetValue((Letter(f.Label), string.Join("|", to.Zip(f.StoriesBelow))), out var label) || taken.Contains((label, a.Story)))
            {
                areaMade[(Letter(f.Label), string.Join("|", to.Zip(f.StoriesBelow)))] = label = ModelEdit.NextName(m.Areas.Select(x => x.Label), Letter(f.Label));
                m.Areas.Add(new() { Label = label, Kind = f.Kind, PointNames = to, StoriesBelow = [.. f.StoriesBelow], Extra = [.. f.Extra] });
            }
            taken.Add((label, a.Story));
            areas[(f.Label, a.Story)] = label;
        }
        foreach (var a in m.LineAssigns) a.Label = lines.GetValueOrDefault((a.Label, a.Story), a.Label);
        foreach (var a in m.AreaAssigns) a.Label = areas.GetValueOrDefault((a.Label, a.Story), a.Label);
        foreach (var a in m.PointAssigns) a.Point = moved.GetValueOrDefault((a.Point, a.Story), a.Point);
        foreach (var x in m.LineLoads) x.Object = lines.GetValueOrDefault((x.Object, x.Story), x.Object);
        foreach (var x in m.AreaLoads) x.Object = areas.GetValueOrDefault((x.Object, x.Story), x.Object);
        foreach (var x in m.PointLoads) x.Object = moved.GetValueOrDefault((x.Object, x.Story), x.Object);
        foreach (var c in m.Curves ?? []) c.Label = (c.Kind == "line" ? lines : areas).GetValueOrDefault((c.Label, c.Story), c.Label);
        foreach (var x in m.UserMeshes ?? []) x.Label = areas.GetValueOrDefault((x.Label, x.Story), x.Label);
        foreach (var k in m.Links ?? []) { k.PointI = moved.GetValueOrDefault((k.PointI, k.StoryI), k.PointI); k.PointJ = moved.GetValueOrDefault((k.PointJ, k.StoryJ), k.PointJ); }
        // What the model keeps as the program's own lines: groups, hinges.
        foreach (var part in m.Passthrough)
            part.Lines = [.. part.Lines.Select(x => Regex.Replace(x, @"\b((POINT|LINE|AREA|HINGE)\w*\s+)""([^""]*)""(\s+)""([^""]*)""", g =>
            {
                var map = g.Groups[2].Value switch { "POINT" => moved, "AREA" => areas, _ => lines };
                return map.TryGetValue((g.Groups[3].Value, g.Groups[5].Value), out var to) ? $"{g.Groups[1].Value}\"{to}\"{g.Groups[4].Value}\"{g.Groups[5].Value}\"" : g.Value;
            }))];
        // Rows by label and story (the design overwrites): the labels' letters tell a frame from an area.
        foreach (var (table, rows) in m.DefinitionTables ?? [])
            foreach (var r in rows)
                if (r.GetValueOrDefault("Label") is { Length: > 0 } label && r.GetValueOrDefault("Story") is { Length: > 0 } story)
                    r["Label"] = (table.Contains("Joint", StringComparison.OrdinalIgnoreCase) || table.Contains("Point", StringComparison.OrdinalIgnoreCase) ? moved.GetValueOrDefault((label, story))
                        : lines.GetValueOrDefault((label, story)) ?? areas.GetValueOrDefault((label, story))) ?? label;
        // A line or area with no story left goes; the plan points stay for what stands on them.
        m.Lines.RemoveAll(l => lines.Keys.Any(k => k.Item1 == l.Label) && !m.LineAssigns.Exists(a => a.Label == l.Label));
        m.Areas.RemoveAll(f => areas.Keys.Any(k => k.Item1 == f.Label) && !m.AreaAssigns.Exists(a => a.Label == f.Label));
        var used = m.Lines.SelectMany(l => new[] { l.PointI, l.PointJ }).Concat(m.Areas.SelectMany(a => a.PointNames)).Concat(m.PointAssigns.Select(a => a.Point))
            .Concat(m.PointLoads.Select(x => x.Object)).Concat((m.Links ?? []).SelectMany(k => new[] { k.PointI, k.PointJ }))
            .Concat(m.Passthrough.SelectMany(p => p.Lines).Where(x => Regex.IsMatch(x, @"^\s*(STRIP|TENDON|DIMENSION)")).SelectMany(x => Regex.Matches(x, "\"([^\"]*)\"").Select(g => g.Groups[1].Value))).ToHashSet(StringComparer.Ordinal); // these stay where they are
        var left = moved.Keys.Select(k => k.Point).ToHashSet(StringComparer.Ordinal);
        m.Points.RemoveAll(p => left.Contains(p.Name) && !used.Contains(p.Name));
    }
}
