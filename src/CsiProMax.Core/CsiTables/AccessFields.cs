using System.Reflection;

namespace CsiProMax.CsiTables;

/// <summary>
/// What kind each field of a program's table is in an Access database. SAP2000's Import stopped with "Error 91" on a file whose numbers
/// were partly text (2026-12-31); SAP2000's own export has a double, a whole number or text by the field, whatever its values are.
/// </summary>
public static class AccessFields
{
    static readonly Lazy<Dictionary<string, Dictionary<string, JetType>>> sap = new(() => Load("access-fields-sap2000.txt")), etabs = new(() => Load("access-fields-etabs.txt"));

    static Dictionary<string, Dictionary<string, JetType>> Load(string seed)
    {
        var all = new Dictionary<string, Dictionary<string, JetType>>(StringComparer.OrdinalIgnoreCase);
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(seed)!;
        using var r = new StreamReader(s);
        while (r.ReadLine() is { } line)
        {
            if (line.StartsWith('#') || line.Split(" :: ") is not { Length: 3 } parts) continue;
            var fields = all[parts[0]] = new(StringComparer.OrdinalIgnoreCase);
            foreach (var (names, type) in new[] { (parts[1], JetType.Double), (parts[2], JetType.Long) })
                foreach (var name in names.Split('|', StringSplitOptions.RemoveEmptyEntries)) fields[name.Trim()] = type;
        }
        return all;
    }

    /// <summary>The table's name with the capitals SAP2000 gives it ("Preferences - Steel Design - AISC 360-16").</summary>
    public static string Name(string? program, string table) => program == "sap2000" ? names.Value.GetValueOrDefault(table) ?? table : table;

    static readonly Lazy<Dictionary<string, string>> names = new(() => sap.Value.Keys.ToDictionary(k => k, k => k, StringComparer.OrdinalIgnoreCase));

    /// <summary>The field's kind in the program's own export, or null for a table its list does not have (and for SAFE).</summary>
    public static JetType? Of(string? program, string table, string field)
    {
        var known = program switch { "sap2000" => sap.Value, "etabs" => etabs.Value, _ => null };
        if (known?.GetValueOrDefault(table) is not { } fields) return null;
        return fields.TryGetValue(field, out var type) ? type : program == "sap2000" ? JetType.Text : null;
    }
}
