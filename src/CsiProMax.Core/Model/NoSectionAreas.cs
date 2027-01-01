namespace CsiProMax.Model;

/// <summary>
/// ETABS's areas with no section (Property None): AREA "A1" AREA, with labels of their own. Assign > Shell > Slab, Deck or Wall
/// Section > None makes a slab, deck or wall one of them, and a section makes it a floor or a wall again with that kind's label,
/// as ETABS 23.2 saved N3 to N5 and M1 to M14 of refused-4 (Ahmed 2027-01-01). Its mesh word and Add Restraints come and go with
/// it; its loads, pier, diaphragm, insertion point and place stay, and so do other stories under its old label.
/// </summary>
public static class NoSectionAreas
{
    /// <summary>Gives the areas (label and story) the section, or none, and says what each is called now.</summary>
    public static List<(string Label, string Story)> SetSection(StructuralModel m, IReadOnlyList<(string Label, string Story)> areas, string section)
    {
        foreach (var (label, story) in areas)
        {
            if (m.AreaOn(label, story) is not { } on || m.Areas.Find(x => x.Label == label) is null) throw new ArgumentException($"There is no slab or wall {label}@{story}.");
            if (SlabDefs.IsOpening(on)) throw new ArgumentException($"{label}@{story} is an opening: choose Not an Opening first.");
        }
        var none = section == "None";
        var now = new Dictionary<(string, string), string>();
        foreach (var g in areas.Distinct().GroupBy(a => a.Label).ToList())
        {
            var area = m.Areas.Find(x => x.Label == g.Key)!;
            var stories = g.Select(a => a.Story).ToList();
            var to = g.Key;
            if (none != (area.Kind == AreaKind.Null))
            {
                // Level corners make a floor, others a wall, whatever section it is given (M13, M14).
                var kind = none ? AreaKind.Null : area.StoriesBelow.Distinct().Count() == 1 && area.PointNames.Select(p => m.Point(p)?.Below ?? 0).Distinct().Count() == 1 ? AreaKind.Floor : AreaKind.Wall;
                var like = new AreaObject { Kind = kind, PointNames = [.. area.PointNames], StoriesBelow = [.. area.StoriesBelow], Extra = [.. area.Extra] };
                // One that stands where another of its kind does on other stories shares its label, as a stack of walls does.
                to = m.Areas.Find(x => x.Kind == kind && x.PointNames.SequenceEqual(like.PointNames) && x.StoriesBelow.SequenceEqual(like.StoriesBelow) && !stories.Exists(s => m.AreaOn(x.Label, s) is not null)
                        && !m.AreaAssigns.Exists(a => a.Label == x.Label && SlabDefs.IsOpening(a)))?.Label
                    ?? ModelEdit.NextName(m.Areas.Select(x => x.Label).Concat(SlabDefs.OpeningLineLabels(m)), kind switch { AreaKind.Null => "A", AreaKind.Wall => "W", _ => "F" });
                Relabel(m, g.Key, stories, to, like);
                foreach (var a in m.AreaAssigns.Where(a => a.Label == to && stories.Contains(a.Story)))
                {
                    PropertyDefs.Put(a.Extra, "OBJMESHTYPE", null);
                    PropertyDefs.Put(a.Extra, "ADDRESTRAINT", null);
                    if (none) continue;
                    if (a.Extra.Count == 0) a.Extra.Add([]);
                    a.Extra[0].InsertRange(0, ["OBJMESHTYPE", "\"DEFAULT\"", "ADDRESTRAINT", kind == AreaKind.Wall ? "\"Yes\"" : "\"No\""]);
                }
            }
            foreach (var s in stories) { m.AreaOn(to, s)!.Section = section; now[(g.Key, s)] = to; }
        }
        return [.. areas.Select(a => (now[a], a.Story))];
    }

    /// <summary>Gives an area's object on some stories another label, and all that names it there (loads, groups, table rows); the
    /// label it had stays with the stories left, or goes.</summary>
    internal static void Relabel(StructuralModel m, string from, IReadOnlyCollection<string> stories, string to, AreaObject like)
    {
        StoryKeep.Follow(m, _ => null, (_, _) => null, (_, _) => null, (name, story) => name == from && stories.Contains(story) ? (to, story) : null);
        var at = m.Areas.FindIndex(x => x.Label == from);
        var left = m.AreaAssigns.Exists(a => a.Label == from);
        if (!m.Areas.Exists(x => x.Label == to))
            m.Areas.Insert(left ? at + 1 : at, new AreaObject { Label = to, Kind = like.Kind, PointNames = [.. like.PointNames], StoriesBelow = [.. like.StoriesBelow], Extra = [.. like.Extra] });
        if (!left) m.Areas.RemoveAll(x => x.Label == from);
    }
}
