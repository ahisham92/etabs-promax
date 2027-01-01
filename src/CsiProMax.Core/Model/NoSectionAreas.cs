using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// ETABS's areas with no section (Property None): AREA "A1" AREA, with labels of their own. Assign > Shell > Slab Section > None
/// makes a slab one of them, and a slab section makes it a floor again with a floor's label, as ETABS 23.2 saved N3, N4 and N5
/// of refused-4 (2027-01-01). Its mesh word and Add Restraints come and go with it; where it stands, its insertion point and
/// its loads stay. ETABS's saves of a wall or a deck changed so have not been read, so those are refused by name.
/// </summary>
public static class NoSectionAreas
{
    /// <summary>A level area with no section that is no opening.</summary>
    public static bool IsLevel(StructuralModel m, AreaAssign a) => a.Section == "None" && !SlabDefs.IsOpening(a)
        && m.Areas.Find(x => x.Label == a.Label) is { Kind: AreaKind.Null } o && o.StoriesBelow.All(b => b == 0);

    /// <summary>Gives the areas (label and story) the section, or none, and says what each is called now.</summary>
    public static List<(string Label, string Story)> SetSection(StructuralModel m, IReadOnlyList<(string Label, string Story)> areas, string section)
    {
        var none = section == "None";
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var change = new List<(string, AreaObject, List<AreaAssign>)>();
        foreach (var label in areas.Select(a => a.Label).Distinct())
        {
            var area = m.Areas.Find(x => x.Label == label) ?? throw new ArgumentException($"There is no slab or wall {label}.");
            var on = m.AreaAssigns.Where(a => a.Label == label).ToList();
            if (on.Exists(SlabDefs.IsOpening)) throw new ArgumentException($"{label} is an opening: make it a slab again first.");
            if (none == (area.Kind == AreaKind.Null)) continue;
            var level = area.StoriesBelow.All(b => b == 0) && area.Kind is AreaKind.Floor or AreaKind.Null;
            var deck = on.Select(a => a.Section).Append(section).Any(s => m.ShellSections.Find(x => x.Name == s) is { } p && (p.IsDeck || p.IsWall));
            if (!level || deck) throw new ArgumentException($"{label}: only a slab is changed to no section and back. Delete this one and draw it again with the property you want.");
            if (on.Exists(a => !areas.Contains((label, a.Story)))) throw new ArgumentException($"{label} is on {on.Count} stories under one label: choose it on all of them.");
            change.Add((label, area, on));
        }
        foreach (var (label, area, on) in change)
        {
            map[label] = ModelEdit.NextName(m.Areas.Select(x => x.Label).Concat(SlabDefs.OpeningLineLabels(m)).Concat(map.Values), none ? "A" : "F");
            area.Kind = none ? AreaKind.Null : AreaKind.Floor;
            foreach (var a in on)
            {
                PropertyDefs.Put(a.Extra, "OBJMESHTYPE", null);
                PropertyDefs.Put(a.Extra, "ADDRESTRAINT", null);
                if (none) continue;
                if (a.Extra.Count == 0) a.Extra.Add([]);
                a.Extra[0].InsertRange(0, ["OBJMESHTYPE", "\"DEFAULT\"", "ADDRESTRAINT", "\"No\""]);
            }
        }
        foreach (var (label, story) in areas) (m.AreaOn(label, story) ?? throw new ArgumentException($"There is no area {label}@{story}.")).Section = section;
        if (map.Count > 0) ModelOps.RenameLabels(m, new Dictionary<string, string>(), map);
        return [.. areas.Select(a => (map.GetValueOrDefault(a.Label) ?? a.Label, a.Story))];
    }

    /// <summary>The areas one of two models has as a slab and the other as an area with no section, standing on the same points
    /// and stories: the first model's label by the second's.</summary>
    internal static Dictionary<string, string> Turned(StructuralModel was, StructuralModel now)
    {
        static string Key(StructuralModel m, AreaObject a) => string.Join(",", a.PointNames) + "|" + string.Join("|", m.AreaAssigns.Where(x => x.Label == a.Label).Select(x => x.Story).Order(StringComparer.Ordinal));
        static bool Level(StructuralModel m, AreaObject a) => a.StoriesBelow.All(b => b == 0) && (a.Kind == AreaKind.Floor || a.Kind == AreaKind.Null && m.AreaAssigns.Where(x => x.Label == a.Label).All(x => IsLevel(m, x)));
        var gone = was.Areas.Where(a => now.Areas.TrueForAll(x => x.Label != a.Label) && Level(was, a)).ToLookup(a => Key(was, a));
        return now.Areas.Where(a => was.Areas.TrueForAll(x => x.Label != a.Label) && Level(now, a)).GroupBy(a => Key(now, a))
            .Where(g => g.Count() == 1 && gone[g.Key].Count() == 1 && gone[g.Key].First().Kind != g.First().Kind)
            .ToDictionary(g => gone[g.Key].First().Label, g => g.First().Label);
    }
}
