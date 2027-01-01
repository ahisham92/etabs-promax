namespace CsiProMax.Model;

/// <summary>The colours of the model's own definitions, for View by Colors of (Set Display Options): each section, material, group, spring and
/// story, and the colours each device of Options > Graphics Colors > Display has (Screen, Printer, Color Printer). Read only: a save never compares them.
/// Asked for by Ahmed (2026-12-31, everything Cobalt's views show); the values are the program's own, from its file.</summary>
public static class ViewColours
{
    /// <summary>What was read from the program's own file, where the Engine's model has no place for it.</summary>
    public sealed class OfFile
    {
        public Dictionary<(string Kind, string Name), string> Names { get; } = [];
        public List<Dictionary<string, string>> Devices { get; } = [];
    }

    public const string Frames = "f", Shells = "a", Materials = "mat", Groups = "grp", Springs = "spr", Stories = "story";

    /// <summary>Every colour the model has, by kind and name, as the program says it: a word ("Red") or a number (red + green x 256 + blue x 65536).</summary>
    public static Dictionary<(string Kind, string Name), string> Names(StructuralModel m)
    {
        var all = new Dictionary<(string, string), string>(m.ColoursOfFile?.Names ?? []);
        void Rows(string kind, IEnumerable<Definition> list)
        {
            foreach (var d in list)
                if (d.Tables?.Values.SelectMany(rows => rows).Select(r => r.GetValueOrDefault("Color")).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c)) is { } c) all[(kind, d.Name)] = c;
        }
        Rows(Frames, m.FrameSections); Rows(Shells, m.ShellSections); Rows(Materials, m.Materials);
        foreach (var t in m.Passthrough.Where(r => r.Heading == GroupDefs.Heading).SelectMany(r => r.Lines).Select(E2k.E2kText.Tokenize))
            if (t.Count >= 4 && t[0] == "GROUP" && t[2] == "COLOR") all[(Groups, E2k.E2kText.Unquote(t[1]))] = E2k.E2kText.Unquote(t[3]);
        foreach (var s in m.Stories)
            if (StoryGridOptions.Splice(m, s.Name).Color is { Length: > 0 } c) all[(Stories, s.Name)] = c;
        return all;
    }

    /// <summary>What designs each frame section (by its material's type: "Steel" or "Concrete"; others have no design), and the frames whose
    /// design procedure the user chose (Overwrite Frame Design Procedure), for Frame Design Type.</summary>
    public static (Dictionary<string, string> Sections, Dictionary<string, string> Frames) DesignTypes(StructuralModel m)
    {
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var x in m.Materials) types[x.Name] = x.Type;
        var sections = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var s in m.FrameSections)
            if (types.GetValueOrDefault(s.Material) is { } t && (t.Equals("Steel", StringComparison.OrdinalIgnoreCase) ? "Steel" : t.Equals("Concrete", StringComparison.OrdinalIgnoreCase) ? "Concrete" : null) is { } type) sections[s.Name] = type;
        var frames = new Dictionary<string, string>(StringComparer.Ordinal);
        // The filled decks of each story, and the beams by name: looked up once, for a tower has tens of thousands.
        var decks = m.ShellSections.Where(s => s.IsDeck && s.Get("DECKTYPE")?.Trim('"').Equals("Filled", StringComparison.OrdinalIgnoreCase) == true).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var floors = decks.Count == 0 ? null : m.AreaAssigns.Where(f => f.Section is { } s && decks.Contains(s)).ToLookup(f => f.Story, f => f.Label, StringComparer.OrdinalIgnoreCase);
        var lines = floors is null ? null : m.Lines.GroupBy(l => l.Label).ToDictionary(g => g.Key, g => g.First());
        var areas = floors is null ? null : m.Areas.GroupBy(l => l.Label).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in m.LineAssigns)
            if (DesignSelections.ProcedureOf(m, a) is var own && own != "Program Determined") frames[a.Label + "@" + a.Story] = own;
            else if (m.Target == ProgramOptions.Etabs && sections.GetValueOrDefault(a.Section ?? "") == "Steel" && floors is not null && lines!.TryGetValue(a.Label, out var line) && OnDeck(m, a, line, floors[a.Story].Select(f => areas!.GetValueOrDefault(f)).OfType<AreaObject>())) frames[a.Label + "@" + a.Story] = "Composite Beam Design";
        return (sections, frames);
    }

    /// <summary>Whether ETABS 23.2 takes a steel beam with no procedure of its own for a composite one: both its ends are free to turn (M3) and it lies in or along
    /// a filled deck. Its picture of a floor (views-last 4, 2027-01-01) has the pinned beam along the deck's edge in the composite colour, and the beam with fixed ends across the same deck in the steel one.</summary>
    static bool OnDeck(StructuralModel m, LineAssign a, LineObject line, IEnumerable<AreaObject> decks)
    {
        var words = PropertyDefs.Value(a.Extra, "RELEASE") ?? "";
        var (i, j) = PropertyDefs.ReleasesOf(a);
        if (!words.Trim('"').Equals("PINNED", StringComparison.OrdinalIgnoreCase) && !(i.Contains("M3") && j.Contains("M3"))) return false;
        if (line.Kind != LineKind.Beam || m.Point(line.PointI) is not { } p || m.Point(line.PointJ) is not { } q) return false;
        double x = (p.X + q.X) / 2, y = (p.Y + q.Y) / 2, near = 1e-3 * Math.Max(1e-9, Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y)));
        foreach (var area in decks)
        {
            var c = area.PointNames.Select(m.Point).OfType<PlanPoint>().ToList();
            var inside = false;
            for (int k = 0, b = c.Count - 1; k < c.Count; b = k++)
            {
                double dx = c[k].X - c[b].X, dy = c[k].Y - c[b].Y, l2 = dx * dx + dy * dy, t = l2 > 0 ? Math.Clamp(((x - c[b].X) * dx + (y - c[b].Y) * dy) / l2, 0, 1) : 0;
                if (Math.Sqrt(Math.Pow(c[b].X + t * dx - x, 2) + Math.Pow(c[b].Y + t * dy - y, 2)) <= near) return true;
                if (c[k].Y > y != c[b].Y > y && x < (c[b].X - c[k].X) * (y - c[k].Y) / (c[b].Y - c[k].Y) + c[k].X) inside = !inside;
            }
            if (inside) return true;
        }
        return false;
    }

    /// <summary>The rows of "Options - Colors - Display", one per device: the model's own where it has them, else the file's.</summary>
    public static List<Dictionary<string, string>> Devices(StructuralModel m)
    {
        var rows = (m.ColoursOfFile?.Devices ?? []).Select(r => new Dictionary<string, string>(r)).ToList();
        foreach (var own in m.DefinitionTables?.GetValueOrDefault("Options - Colors - Display") ?? [])
        {
            var device = own.GetValueOrDefault("DeviceType") is { Length: > 0 } d ? d : "Screen";
            var at = rows.Find(r => r.GetValueOrDefault("DeviceType") == device);
            if (at is null) rows.Add(at = new() { ["DeviceType"] = device });
            foreach (var (k, v) in own) if (v.Length > 0) at[k] = v;
        }
        return rows;
    }
}
