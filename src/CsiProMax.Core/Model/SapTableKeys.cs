using System.Reflection;

namespace CsiProMax.Model;

/// <summary>
/// SAP2000's database tables with their fields, for Options > Database > Write Table and Field Keys to XML File and Documentation
/// to Word: SAP2000 26.3's own list (Seeds/tables-sap2000.txt, 2026-12-23), then the other tables of its saves the Engine keeps.
/// </summary>
public static class SapTableKeys
{
    public sealed record Table(string Name, int Version, IReadOnlyList<(string Key, string Name)> Fields);

    private static readonly Lazy<IReadOnlyList<Table>> all = new(Load);

    public static IReadOnlyList<Table> All => all.Value;

    private static IReadOnlyList<Table> Load()
    {
        var list = new List<Table>();
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("tables-sap2000.txt")!;
        using var r = new StreamReader(s);
        while (r.ReadLine() is { } line)
        {
            if (line.StartsWith('#') || line.IndexOf(" :: ", StringComparison.Ordinal) is not (> 0 and var at)) continue;
            var (name, version) = (line[..at], 1);
            if (name.EndsWith(" v2", StringComparison.Ordinal)) (name, version) = (name[..^3], 2);
            list.Add(new(name, version, line[(at + 4)..].Split('|').Select(f => f.IndexOf('=') is > 0 and var eq ? (f[..eq], f[(eq + 1)..]) : (f, f)).ToList()));
        }
        var known = list.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, fields) in SapLoadTables.Fields.Concat(DefineTables.SapHinges))
            if (known.Add(name)) list.Add(new(name, 1, fields.Select(f => (f, f)).ToList()));
        return list.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
