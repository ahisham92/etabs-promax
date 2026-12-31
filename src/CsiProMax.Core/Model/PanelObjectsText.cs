using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// The strain gauges in ETABS's .e2k text, as ETABS 23.2 Plus wrote GA1.e2k (Ahmed's PC, 2026-12-23): the two property
/// sections after the other properties, the two connectivities (each corner a plan point and how many stories below the
/// gauge's own it is) and the two assigns. A gauge's plan points are the model's, so drawing one makes the points it needs.
/// </summary>
public static class PanelObjectsText
{
    const string LineProps = "LINE GAUGE PROPERTIES", AreaProps = "AREA GAUGE PROPERTIES", LineObjects = "LINE GAUGE CONNECTIVITIES",
        AreaObjects = "AREA GAUGE CONNECTIVITIES", LineAssigns = "LINE GAUGE ASSIGNS", AreaAssigns = "AREA GAUGE ASSIGNS";

    static readonly string[] Headings = [LineProps, AreaProps, LineObjects, AreaObjects, LineAssigns, AreaAssigns];

    /// <summary>ETABS's words of the six acceptance values, by the tables' field keys.</summary>
    static readonly (string Key, string Word)[] Values = [("IOPos", "IOPOS"), ("LSPos", "LSPOS"), ("CPPos", "CPPOS"), ("IONeg", "IONEG"), ("LSNeg", "LSNEG"), ("CPNeg", "CPNEG")];

    /// <summary>True for a line of one of these sections.</summary>
    public static bool IsLine(string line) => line.StartsWith("LINEGAUGE", StringComparison.Ordinal) || line.StartsWith("AREAGAUGE", StringComparison.Ordinal);

    /// <summary>The plan point under a place in space, made if the model has none there, and the story it belongs to: the
    /// one at its level, or the first above it with the point that much below.</summary>
    public static (PlanPoint Point, int Story)? PointOf(StructuralModel m, double[] at, bool make = true)
    {
        var level = Enumerable.Range(0, m.Stories.Count).Select(i => (Index: i, Z: m.Elevation(i))).Where(s => s.Z >= at[2] - ModelEdit.Tolerance).OrderBy(s => s.Z).FirstOrDefault((-1, 0));
        if (level.Item1 < 0) return null;
        var below = level.Item2 - at[2] is var d && d > ModelEdit.Tolerance ? d : 0;
        var point = m.Points.Find(p => Math.Abs(p.Below - below) <= ModelEdit.Tolerance && Math.Abs(p.X - at[0]) <= ModelEdit.Tolerance && Math.Abs(p.Y - at[1]) <= ModelEdit.Tolerance);
        if (point is null)
        {
            if (!make) return null;
            m.Points.Add(point = new PlanPoint { Name = ModelEdit.NextName(m.Points.Select(p => p.Name), ""), X = at[0], Y = at[1], Below = below });
        }
        return (point, level.Item1);
    }

    /// <summary>The sections for the .e2k, each with the section it follows; none in a model with no gauge or gauge property.</summary>
    public static List<RawSection> Sections(StructuralModel m)
    {
        var result = new List<RawSection>();
        void Add(string heading, string after, IEnumerable<string> lines)
        {
            if (lines.ToList() is { Count: > 0 } all) result.Add(new RawSection { Heading = heading, After = after, Lines = all });
        }
        string Property(string word, Dictionary<string, string> r, bool quad)
        {
            string Get(string key) => r.GetValueOrDefault(key, "");
            var line = $"  {word}  {E2kText.Quote(Get("Name"))}{(quad ? $"  TYPE  {E2kText.Quote(Get("Type"))}" : "")}{(quad && Get("Direction").Length == 0 ? "" : $"  DIRECTION  {E2kText.Quote(Get("Direction"))}")}  ENABLEACCEPTANCE  {(IsYes(Get("Enable")) ? "\"Yes\"" : "\"No\"")}";
            if (IsYes(Get("Enable"))) foreach (var (key, w) in Values) if (E2kText.TryNumber(Get(key), out var v)) line += $"  {w}  {E2kText.Number(v)}";
            if (Get("Notes").Length > 0) line += $"  NOTES {E2kText.Quote(Get("Notes"))}";
            return line;
        }
        IEnumerable<string> Objects(PanelObjects.Kind kind, string word)
        {
            foreach (var o in PanelObjects.All(m, kind))
            {
                var at = o.Points.Select(p => PointOf(m, p)).ToList();
                if (at.Any(p => p is null)) continue;
                var story = at.Max(p => p!.Value.Story);
                yield return $"  {word} {E2kText.Quote(o.Name)}  {E2kText.Quote(m.Stories[story].Name)}" + string.Concat(at.Select(p => $"  {E2kText.Quote(p!.Value.Point.Name)}  \"{story - p.Value.Story}\""));
            }
        }
        IEnumerable<string> Assigns(PanelObjects.Kind kind, string word) => PanelObjects.All(m, kind).Where(o => o.Property.Length > 0 || o.Angle != 0)
            .Select(o => $"  {word}  {E2kText.Quote(o.Name)}{(o.Property.Length > 0 ? $"  PROPERTY  {E2kText.Quote(o.Property)}" : "")}{(o.Angle != 0 ? $"  ANGLEFROMDEFAULT {E2kText.Number(o.Angle)}" : "")}");
        List<Dictionary<string, string>> Rows(string table) => m.DefinitionTables?.GetValueOrDefault(table) ?? [];

        var (line, quad) = (PanelObjects.Of("line_gauge"), PanelObjects.Of("quad_gauge"));
        Add(LineProps, E2kSections.WallProperties, Rows(PanelObjects.LineGaugeProperties).Select(r => Property("LINEGAUGEPROP", r, false)));
        Add(AreaProps, E2kSections.WallProperties, Rows(PanelObjects.QuadGaugeProperties).Select(r => Property("AREAGAUGEPROP", r, true)));
        Add(LineObjects, E2kSections.LinkConnectivities, Objects(line, "LINEGAUGEOBJECT"));
        Add(AreaObjects, E2kSections.LinkConnectivities, Objects(quad, "AREAGAUGEOBJECT"));
        Add(LineAssigns, E2kSections.LinkAssigns, Assigns(line, "LINEGAUGEASSIGN"));
        Add(AreaAssigns, E2kSections.LinkAssigns, Assigns(quad, "AREAGAUGEASSIGN"));
        return result;
    }

    /// <summary>Takes the gauges out of the sections an .e2k's reader kept as text and into the model's own rows. A line that
    /// does not read as ETABS writes it stays as the text it came as.</summary>
    public static void Take(StructuralModel m)
    {
        var sections = m.Passthrough.Where(s => Headings.Contains(s.Heading)).OrderBy(s => Array.IndexOf(Headings, s.Heading)).ToList();
        if (sections.Count == 0) return;
        var objects = new List<(PanelObjects.Kind Kind, string Name, string Story, List<double[]> Points, string Line, RawSection From)>();
        var assigns = new Dictionary<(string Word, string Name), List<string>>();
        foreach (var s in sections)
            foreach (var raw in s.Lines.ToList())
            {
                var t = E2kText.Tokenize(raw);
                if (t.Count < 3) continue;
                var name = E2kText.Unquote(t[1]);
                switch (t[0])
                {
                    case "LINEGAUGEPROP" or "AREAGAUGEPROP":
                        var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = name };
                        foreach (var (key, word) in new[] { ("Type", "TYPE"), ("Direction", "DIRECTION"), ("Enable", "ENABLEACCEPTANCE"), ("Notes", "NOTES") }.Concat(Values))
                            if (E2kText.Value(t, word) is { } v) row[key] = E2kText.Unquote(v);
                        var tables = m.DefinitionTables ??= new(StringComparer.Ordinal);
                        var table = t[0] == "LINEGAUGEPROP" ? PanelObjects.LineGaugeProperties : PanelObjects.QuadGaugeProperties;
                        if (!tables.TryGetValue(table, out var rows)) rows = tables[table] = [];
                        rows.RemoveAll(r => r.GetValueOrDefault("Name") == name);
                        rows.Add(row);
                        s.Lines.Remove(raw);
                        break;
                    case "LINEGAUGEOBJECT" or "AREAGAUGEOBJECT":
                        var kind = PanelObjects.Of(t[0] == "LINEGAUGEOBJECT" ? "line_gauge" : "quad_gauge");
                        var story = m.StoryIndex(E2kText.Unquote(t[2]));
                        var points = new List<double[]>();
                        for (var i = 3; i + 1 < t.Count; i += 2)
                            if (m.Point(E2kText.Unquote(t[i])) is { } p && E2kText.TryNumber(E2kText.Unquote(t[i + 1]), out var down) && story - (int)down is var on and >= 0 && on < m.Stories.Count)
                                points.Add([p.X, p.Y, m.Elevation(on) - p.Below]);
                        if (story >= 0 && points.Count == kind.Least) objects.Add((kind, name, m.Stories[story].Name, points, raw, s));
                        break;
                    case "LINEGAUGEASSIGN" or "AREAGAUGEASSIGN":
                        assigns[(t[0] == "LINEGAUGEASSIGN" ? "line_gauge" : "quad_gauge", name)] = t;
                        s.Lines.Remove(raw);
                        break;
                }
            }
        foreach (var o in objects)
        {
            var a = assigns.GetValueOrDefault((o.Kind.Key, o.Name));
            try
            {
                PanelObjects.Set(m, o.Kind, o.Name, o.Story, o.Points, a is not null && E2kText.Value(a, "PROPERTY") is { } p ? E2kText.Unquote(p) : "",
                    a is not null && E2kText.TryNumber(E2kText.Value(a, "ANGLEFROMDEFAULT"), out var angle) ? angle : 0);
                o.From.Lines.Remove(o.Line);
            }
            catch (ArgumentException) { } // kept as text
        }
        // A section kept as text that followed one of these follows what that one followed.
        foreach (var s in sections.Where(s => s.Lines.All(string.IsNullOrWhiteSpace)).Reverse())
            foreach (var next in m.Passthrough.Where(p => p.After == s.Heading)) next.After = s.After;
        m.Passthrough.RemoveAll(s => Headings.Contains(s.Heading) && s.Lines.All(string.IsNullOrWhiteSpace));
    }

    internal static bool IsYes(string word) => word.StartsWith("y", StringComparison.OrdinalIgnoreCase);
}
