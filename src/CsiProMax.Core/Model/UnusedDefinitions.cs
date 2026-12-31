namespace CsiProMax.Model;

/// <summary>
/// The materials and sections nothing in the model uses, and their deletion in one step (Ahmed 2026-12-30). A use is any
/// place of the model that names the definition (<see cref="NamePlaces"/>): objects, auto select lists, nonprismatic and Section
/// Designer parts, bars, tendons, drop panels, overwrites, design preferences, stages. A place that is not known to name
/// something else keeps the definition too, so nothing in use is ever offered.
/// </summary>
public static class UnusedDefinitions
{
    // Not SAP2000's cable sections and solid properties: no save of its own shows one deleted, so the .SDB is not written without them.
    public const NameKind Kinds = NameKind.Material | NameKind.Frame | NameKind.Shell | NameKind.Tendon;

    /// <summary>One definition nothing uses. <paramref name="HeldBy"/>: the other unused definitions that name it; it goes only when they go.
    /// <paramref name="About"/>: its shape or type, for the list.</summary>
    public sealed record Item(NameKind Kind, string Name, string About, IReadOnlyList<(NameKind Kind, string Name)> HeldBy);

    /// <summary>What can go when the ones of <paramref name="keep"/> stay, sections first and what they are made of after them, and what was
    /// left because a model keeps one of its kind.</summary>
    public static (List<Item> Items, List<string> Left) Find(StructuralModel m, IReadOnlyCollection<(NameKind Kind, string Name)>? keep = null)
    {
        var kinds = Enum.GetValues<NameKind>().Where(k => k != NameKind.None && (Kinds & k) != 0).ToList();
        var names = kinds.ToDictionary(k => k, k => NameKinds.Names(m, k));
        var holders = new Dictionary<(NameKind, string), HashSet<(NameKind, string)>>();
        var free = kinds.SelectMany(k => names[k].Select(n => (Kind: k, Name: n))).ToHashSet();
        foreach (var x in free) holders[x] = [];
        if (keep is not null) free.ExceptWith(keep);
        foreach (var p in NamePlaces.Find(m, names.Values.SelectMany(n => n).ToHashSet(StringComparer.Ordinal)))
        {
            var at = NameKinds.At(p);
            if (at == NameKind.None) continue;
            foreach (var kind in kinds)
            {
                if (at is { } known && (known & kind) == 0 || !holders.TryGetValue((kind, p.Value), out var by) || at is not null && NameKinds.Own(p, kind)) continue;
                var user = NameKinds.User(p);
                if (user == (kind, p.Value)) continue; // its own rows
                if (user is { } u && holders.ContainsKey(u)) by.Add(u); else free.Remove((kind, p.Value));
            }
        }
        // What a used section is made of is used.
        for (var again = true; again;)
        {
            again = false;
            foreach (var x in free.ToList())
                if (holders[x].Any(h => !free.Contains(h))) { free.Remove(x); again = true; }
        }
        // Each program keeps one material and one section of a kind at least, as its own new model has.
        var left = new List<string>();
        foreach (var kind in new[] { NameKind.Frame, NameKind.Shell, NameKind.Material })
            if (names[kind] is { Count: > 0 } all && all.TrueForAll(n => free.Contains((kind, n))))
            {
                Keep(kind, all[0]);
                left.Add($"{all[0]} stays, as a model keeps one {NameKinds.Words[NameKinds.WordOf(kind)].One} at least");
            }
        void Keep(NameKind kind, string name)
        {
            free.Remove((kind, name));
            foreach (var x in free.Where(x => holders[x].Contains((kind, name))).ToList()) Keep(x.Kind, x.Name);
        }
        int Order(NameKind k) => k == NameKind.Material ? 1 : 0;
        // A section that others are made of comes after them.
        var items = new List<Item>();
        var done = new HashSet<(NameKind, string)>();
        void Add((NameKind Kind, string Name) x)
        {
            if (!done.Add(x)) return;
            foreach (var h in holders[x]) if (free.Contains(h)) Add(h);
            items.Add(new(x.Kind, x.Name, About(m, x.Kind, x.Name), holders[x].Select(h => (h.Item1, h.Item2)).ToList()));
        }
        foreach (var kind in kinds.OrderBy(Order)) foreach (var n in names[kind]) if (free.Contains((kind, n))) Add((kind, n));
        return (items, left);
    }

    /// <summary>Everything that names one definition, other than itself (Material Usage, 2026-12-31): a section made of it by its kind and
    /// name, any other place by the table or part of the model it is in, with how many times.</summary>
    public static List<(NameKind Kind, string Name, string Place, int Count)> Users(StructuralModel m, NameKind kind, string name) =>
        NamePlaces.Find(m, new HashSet<string>(StringComparer.Ordinal) { name })
            .Where(p => NameKinds.At(p) is var at && at != NameKind.None && (at is not { } known || (known & kind) != 0) && !(at is not null && NameKinds.Own(p, kind)))
            .Select(p => (User: NameKinds.User(p), p.Of)).Where(p => p.User != (kind, name))
            .GroupBy(p => p.User is { } u ? (u.Kind, u.Name, "") : (NameKind.None, "", p.Of))
            .Select(g => (g.Key.Item1, g.Key.Item2, g.Key.Item3, g.Count())).OrderBy(x => x.Item1 == NameKind.None).ToList();

    static string About(StructuralModel m, NameKind kind, string name) => kind switch
    {
        NameKind.Material => m.Materials.Find(x => x.Name == name)?.Type ?? "",
        NameKind.Frame => m.FrameSections.Find(x => x.Name == name) is { } f ? string.Join(", ", new[] { f.Shape == name ? "library size" : f.Shape, f.Material }.Where(x => x.Length > 0)) : "",
        NameKind.Shell => m.ShellSections.Find(x => x.Name == name) is { } s ? string.Join(", ", new[] { s.IsDeck ? "Deck" : s.IsWall ? "Wall" : "Slab", s.Material }.Where(x => x.Length > 0)) : "",
        NameKind.Tendon => SlabDefs.TendonSectionList(m).Find(x => x.Name == name)?.Material ?? "",
        _ => "",
    };

    /// <summary>Deletes the ones asked, all or none: one that is used, or that a definition staying uses, stops it by name.</summary>
    public static List<Item> Delete(StructuralModel m, IReadOnlyCollection<(NameKind Kind, string Name)> which)
    {
        var all = Find(m).Items;
        foreach (var w in which)
        {
            var item = all.Find(x => x.Kind == w.Kind && x.Name == w.Name)
                ?? throw new ArgumentException(NameKinds.Names(m, w.Kind).Contains(w.Name) ? $"The {One(w.Kind)} '{w.Name}' is used in the model, so nothing was deleted." : $"There is no {One(w.Kind)} '{w.Name}'.");
            foreach (var by in item.HeldBy.Where(h => !which.Contains(h)))
                throw new ArgumentException($"The {One(w.Kind)} '{w.Name}' is used by the {One(by.Kind)} '{by.Name}', which stays, so nothing was deleted.");
        }
        var gone = all.Where(x => which.Contains((x.Kind, x.Name))).ToList();
        foreach (var x in gone) Remove(m, x.Kind, x.Name);
        return gone;
    }

    static string One(NameKind kind) => NameKinds.Words[NameKinds.WordOf(kind)].One;

    /// <summary>Takes one definition out with the rows and lines that are its own. Whether something uses it was asked before.</summary>
    public static bool Remove(StructuralModel m, NameKind kind, string name)
    {
        switch (kind)
        {
            case NameKind.Material:
                if (m.Materials.RemoveAll(x => x.Name == name) == 0) return false;
                DropCarried(m, "MATERIAL PROPERTIES", "Material", name);
                return true;
            case NameKind.Frame:
                if (m.FrameSections.RemoveAll(x => x.Name == name) == 0) return false;
                SectionDesigner.Set(m, name, []);
                SafeKept.SectionNow(m, name, name);
                DropCarried(m, "FRAME SECTION", "SectionName", name);
                // An auto select list is a frame section with lines of its own: they go with it (A-LatCol of 00-base, 2026-12-23).
                foreach (var r in m.Passthrough.Where(r => r.Heading is "AUTO SELECT SECTION LISTS" or "NONPRISMATIC SECTIONS")) r.Lines.RemoveAll(l => E2k.E2kText.Tokenize(l) is { Count: > 1 } t && E2k.E2kText.Unquote(t[1]) == name);
                if (m.Passthrough.Find(s => s.Heading == "CONCRETE SECTIONS") is { } raw) raw.Lines.RemoveAll(l => l.Contains("CONCRETESECTION \"" + name + "\"", StringComparison.Ordinal) || l.Contains("CONCRETESECTION  \"" + name + "\"", StringComparison.Ordinal));
                return true;
            case NameKind.Shell:
                if (m.ShellSections.RemoveAll(x => x.Name == name) == 0) return false;
                DropCarried(m, "AREA SECTION", "Section", name);
                SafeKept.SlabNow(m, name, name);
                return true;
            case NameKind.Tendon:
                SlabDefs.DeleteTendonSection(m, name);
                SafeKept.TendonSectionNow(m, name, name);
                return true;
            default: return false;
        }
    }

    /// <summary>A deleted definition's rows in the program's own tables that the model keeps (its time-dependent, design
    /// and rebar rows: DefinitionTables, Kept, Carried) go with it; left behind, the save into the program's file finds
    /// rows for a definition it no longer has (SAP2000 every-command test, 2026-12-06: delete_definition of a shell and
    /// a frame section).</summary>
    public static void DropCarried(StructuralModel m, string tablePrefix, string field, string name)
    {
        static void Drop(Dictionary<string, List<Dictionary<string, string>>>? tables, string prefix, string field, string name)
        {
            if (tables is null) return;
            foreach (var table in tables.Keys.Where(t => t[(t.IndexOf('|') + 1)..].StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                var rows = tables[table];
                if (rows.RemoveAll(r => r.TryGetValue(field, out var v) && v == name) > 0 && rows.Count == 0) tables.Remove(table);
            }
        }
        Drop(m.DefinitionTables, tablePrefix, field, name);
        Drop(m.Kept, tablePrefix, field, name);
        Drop(m.Carried?.Rows, tablePrefix, field, name);
    }
}
