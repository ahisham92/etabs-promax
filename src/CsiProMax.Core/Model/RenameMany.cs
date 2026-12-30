using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// Gives many definitions of one kind new names in one step (Ahmed 2026-12-30): find and replace, a prefix, a suffix, or a
/// list of names. The new names are worked out and checked first (<see cref="Plan"/>), and then each goes to everything that
/// uses it (<see cref="NamePlaces"/>). A definition keeps its place in the list, as the programs keep it.
/// </summary>
public static class RenameMany
{
    /// <summary>What the user asks: the text to find (empty: none) and what goes in its place, what goes before and after.
    /// <paramref name="Only"/>: the names to look at; none, all of the kind. <paramref name="To"/>: new names given one by one.</summary>
    public sealed record Ask(NameKind Kind, string Find = "", string Replace = "", string Prefix = "", string Suffix = "", bool MatchCase = false,
        IReadOnlyList<string>? Only = null, IReadOnlyDictionary<string, string>? To = null);

    /// <summary>One new name; <paramref name="Problem"/> says why it can't be given, "" when it can.</summary>
    public sealed record Row(string Was, string Name, string Problem);

    // Words the programs read as a choice, not as a name, where a definition is named.
    static readonly string[] Taken = ["None", "N.A.", "NA", "Default", "All", "Median", "Program Determined"];

    /// <summary>The definitions whose names change, in the model's order, each with its new name.</summary>
    public static List<Row> Plan(StructuralModel m, Ask ask)
    {
        var (one, many) = (NameKinds.Words[NameKinds.WordOf(ask.Kind)].One, NameKinds.Words[NameKinds.WordOf(ask.Kind)].Many);
        var names = NameKinds.Names(m, ask.Kind);
        foreach (var x in (ask.Only ?? []).Concat(ask.To?.Keys ?? []))
            if (!names.Contains(x)) throw new ArgumentException($"There is no {one} '{x}'.");
        if (ask.To is null && ask.Find.Length == 0 && ask.Prefix.Length == 0 && ask.Suffix.Length == 0) throw new ArgumentException("Give the text to find, a prefix or a suffix.");
        var only = ask.Only is { } o ? o.ToHashSet(StringComparer.Ordinal) : null;
        var rows = new List<(string Was, string Name)>();
        foreach (var was in names)
        {
            string name;
            if (ask.To is { } to) { if (!to.TryGetValue(was, out name!)) continue; }
            else
            {
                if (only?.Contains(was) == false) continue;
                // With a text to find, the ones without it stay as they are, prefix and suffix too.
                if (ask.Find.Length > 0 && !was.Contains(ask.Find, ask.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)) continue;
                name = ask.Find.Length > 0 ? was.Replace(ask.Find, ask.Replace, ask.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) : was;
                name = ask.Prefix + name + ask.Suffix;
            }
            name = name.Trim();
            if (name != was) rows.Add((was, name));
        }
        // The names in use: the kind's own, and those of the kinds that share one list with it (a load pattern has a case of its name).
        var others = ask.Kind switch
        {
            NameKind.Pattern => new[] { (NameKind.Pattern, one), (NameKind.Case, "load case"), (NameKind.Combo, "load combination") },
            NameKind.Case or NameKind.Combo => [(NameKind.Case, "load case"), (NameKind.Combo, "load combination")],
            _ => [(ask.Kind, one)],
        };
        var used = new Dictionary<string, (string Name, string What)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (kind, what) in others) foreach (var n in NameKinds.Names(m, kind)) used.TryAdd(n, (n, what));
        var twice = rows.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Problem((string Was, string Name) r)
        {
            if (ask.Kind == NameKind.Group && r.Was.Equals("All", StringComparison.OrdinalIgnoreCase)) return "the group All keeps its name";
            if (ask.Kind == NameKind.Combo && m.Combos.Find(c => c.Name == r.Was) is { Auto: true }) return "the program makes this combination itself (Auto Combination)";
            if (r.Name.Length == 0) return "the name would be empty";
            if (r.Name.Contains('"')) return "a name cannot have a double quote in it";
            if (r.Name.Any(char.IsControl)) return "a name is one line of text";
            if (Taken.Contains(r.Name, StringComparer.OrdinalIgnoreCase)) return $"the programs read '{r.Name}' as a choice, not as a name";
            if (twice.Contains(r.Name)) return $"more than one of the {many} would be '{r.Name}'";
            // A name another one has now is not taken even when that one changes too: a save tells a renamed definition from a new one by it.
            if (used.TryGetValue(r.Name, out var have) && !have.Name.Equals(r.Was, StringComparison.OrdinalIgnoreCase)) return $"there is a {have.What} '{have.Name}' already";
            return "";
        }
        return rows.Select(r => new Row(r.Was, r.Name, Problem(r))).ToList();
    }

    /// <summary>What a rename changed: how many places named the old names, and the places that hold one of them and are not known to be it.</summary>
    public sealed record Done(IReadOnlyList<Row> Rows, int Places, IReadOnlyList<string> AlsoCases, IReadOnlyList<string> Left);

    /// <summary>Renames all of the plan, or nothing: one name that cannot be given stops it.</summary>
    public static Done Apply(StructuralModel m, Ask ask)
    {
        var rows = Plan(m, ask);
        if (rows.Count == 0) throw new ArgumentException($"No {NameKinds.Words[NameKinds.WordOf(ask.Kind)].One} changes its name.");
        if (rows.Where(r => r.Problem.Length > 0).ToList() is { Count: > 0 } bad)
            throw new ArgumentException($"Nothing was renamed. {string.Join("; ", bad.Take(5).Select(r => $"{r.Was}: {r.Problem}"))}{(bad.Count > 5 ? $"; and {bad.Count - 5} more" : "")}.");
        var map = new Dictionary<NameKind, Dictionary<string, string>> { [ask.Kind] = rows.ToDictionary(r => r.Was, r => r.Name, StringComparer.Ordinal) };
        List<string> cases = [];
        if (ask.Kind == NameKind.Pattern)
        {
            // The load case of a pattern's name goes with it, as when one pattern is renamed in its form.
            cases = m.LoadCases.Select(c => c.Name).Where(map[ask.Kind].ContainsKey).ToList();
            map[NameKind.Case] = cases.ToDictionary(c => c, c => map[ask.Kind][c], StringComparer.Ordinal);
        }
        if (ask.Kind == NameKind.Material) CsiProMax.ProgramFiles.EdbSave.ConnectionRenamed(m, map[ask.Kind]);
        var (places, left) = Give(m, map);
        return new(rows, places, cases, left.Distinct().ToList());
    }
    /// <summary>Puts new names in every place of the model that names the old ones; the places not known to name them are given back.</summary>
    internal static (int Places, List<string> Left) Give(StructuralModel m, IReadOnlyDictionary<NameKind, Dictionary<string, string>> map)
    {
        var (places, left) = (0, new List<string>());
        foreach (var p in NamePlaces.Find(m, map.Values.SelectMany(x => x.Keys).ToHashSet(StringComparer.Ordinal)))
        {
            var at = NameKinds.At(p);
            // A material's own GRADE is its name where the Engine made it; it follows then, as in the material's form.
            if (map.ContainsKey(NameKind.Material) && p.Of == "Material.Lines" && p.Word == "GRADE" && p.Owner == p.Value) at = NameKind.Material;
            if (at is null) { left.Add($"{p.Of}, {p.Word}: {p.Value}"); continue; }
            foreach (var (kind, names) in map)
                if ((at.Value & kind) != 0 && names.TryGetValue(p.Value, out var name)) { p.Put(name); places++; break; }
        }
        return (places, left);
    }
}
