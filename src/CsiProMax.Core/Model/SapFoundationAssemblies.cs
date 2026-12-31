using CsiProMax.CsiTables;
using CsiProMax.S2k;

namespace CsiProMax.Model;

/// <summary>
/// SAP2000's foundation assemblies (Define > Foundation Assemblies): each footing drawn, with its property, the joints it was
/// drawn at and the objects it is made of. SAP2000's text file writes no rows of them (CK-found, SAP2000 26.3, 2026-12-31),
/// so the Engine keeps them in a table of its own, read from the .SDB's records and saved into them (SdbEdits.Foundations).
/// A footing the Engine draws with a property of Define > Foundation Properties is one too, named FNASM and the next number.
/// </summary>
public static class SapFoundationAssemblies
{
    /// <summary>Name, Property, Type, Rotation, Points (the joints clicked) and the objects: Joints, Frames, Areas, Links, names with a tab between.</summary>
    public const string Table = "Engine - SAP2000 Foundation Assemblies";

    /// <summary>The kinds of object an assembly's record lists, with SAP2000's numbers for them.</summary>
    internal static readonly (long Number, string Field, string List)[] Kinds = [(1, "Joints", "Points"), (2, "Frames", "Frames"), (3, "Areas", "Areas"), (7, "Links", "Links")];

    public static List<Dictionary<string, string>> Of(StructuralModel m) => m.DefinitionTables?.GetValueOrDefault(Table) ?? [];

    public static string[] Names(IReadOnlyDictionary<string, string> row, string field) => (row.GetValueOrDefault(field) ?? "").Split('\t', StringSplitOptions.RemoveEmptyEntries);

    static string Name(Dictionary<string, string> r) => r.GetValueOrDefault("Name") ?? "";

    static Dictionary<string, string> Find(StructuralModel m, string name) => Of(m).Find(r => Name(r) == name) ?? throw new ArgumentException($"There is no foundation assembly {name}.");

    /// <summary>The assemblies of footings just drawn, after the ones the model had.</summary>
    internal static void Drawn(StructuralModel was, StructuralModel now, IEnumerable<Dictionary<string, string>> made)
    {
        var rows = Of(was).Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal)).ToList();
        foreach (var row in made)
        {
            var n = 1;
            while (rows.Exists(r => Name(r) == "FNASM" + n)) n++;
            var named = new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = "FNASM" + n };
            foreach (var (k, v) in row) named[k] = v;
            rows.Add(named);
        }
        (now.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[Table] = rows;
    }

    public static void Rename(StructuralModel m, string name, string to)
    {
        var row = Find(m, name);
        if (string.IsNullOrWhiteSpace(to)) throw new ArgumentException("Give the foundation assembly a name.");
        if (to != name && Of(m).Exists(r => Name(r).Equals(to, StringComparison.OrdinalIgnoreCase) && Name(r) != name)) throw new ArgumentException($"There is already a foundation assembly {to}.");
        row["Name"] = to;
    }

    /// <summary>Unlink: the objects stay and are ordinary ones from now on.</summary>
    public static void Unlink(StructuralModel m, string name) => Of(m).Remove(Find(m, name));

    /// <summary>The model without an assembly and the objects it is made of. A joint something else uses stays.</summary>
    public static StructuralModel Delete(StructuralModel m, string name)
    {
        var row = Find(m, name);
        var gone = Kinds.ToDictionary(k => k.Field[..^1], k => Names(row, k.Field).ToHashSet(StringComparer.Ordinal), StringComparer.OrdinalIgnoreCase);
        var text = S2kWriter.Write(m).Text;
        // The joints another object stands on, or that hold a support or a load of their own, stay.
        foreach (var (table, rows) in CsiTableText.Parse(text))
            foreach (var r in rows)
            {
                var first = r.Keys.FirstOrDefault() ?? "";
                if (table.StartsWith("CONNECTIVITY - ", StringComparison.OrdinalIgnoreCase) && !Gone(first, r))
                    foreach (var (k, v) in r) if (k.StartsWith("Joint", StringComparison.OrdinalIgnoreCase)) gone["Joint"].Remove(v);
                if (table.StartsWith("JOINT ", StringComparison.OrdinalIgnoreCase) && (table.Contains("RESTRAINT", StringComparison.OrdinalIgnoreCase) || table.Contains("LOADS", StringComparison.OrdinalIgnoreCase)) && r.TryGetValue("Joint", out var j)) gone["Joint"].Remove(j);
            }
        bool Gone(string key, Dictionary<string, string> r) => gone.TryGetValue(key, out var set) && set.Contains(r[key]);
        var made = SapFoundations.Read(m, SapLabels.Text(text, (table, r) =>
            Gone(r.Keys.FirstOrDefault() ?? "", r) || table.Equals("GROUPS 2 - ASSIGNMENTS", StringComparison.OrdinalIgnoreCase) && gone.TryGetValue(r.GetValueOrDefault("ObjectType") ?? "", out var of) && of.Contains(r.GetValueOrDefault("ObjectLabel") ?? "") ? [] : null));
        (made.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[Table] = Of(m).Where(r => Name(r) != name).ToList();
        if (m.DefinitionTables?.GetValueOrDefault(SapFoundations.PropertyTable) is { } properties) made.DefinitionTables[SapFoundations.PropertyTable] = properties;
        return made;
    }

    /// <summary>Where an assembly's joints were clicked.</summary>
    public static List<double[]> At(StructuralModel m, string name)
    {
        var s = new SapSheet(S2kWriter.Write(m).Text);
        return Names(Find(m, name), "Points").Select(p => s.Joints.GetValueOrDefault(p) ?? throw new ArgumentException($"Joint {p}, which {name} was drawn at, is no longer in the model.")).ToList();
    }

    /// <summary>The assembly drawn again takes its old name and place in the list.</summary>
    public static void TakesPlace(StructuralModel m, string name, int place)
    {
        var rows = Of(m);
        var row = rows[^1];
        rows.RemoveAt(rows.Count - 1);
        row["Name"] = name;
        rows.Insert(Math.Clamp(place, 0, rows.Count), row);
    }
}
