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
        foreach (var a in m.LineAssigns)
            if (DesignSelections.ProcedureOf(m, a) is var own && own != "Program Determined") frames[a.Label + "@" + a.Story] = own;
        return (sections, frames);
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
