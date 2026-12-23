using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>
    /// A floor or wall the file has that the Engine kept under its label with other corners: reshaped (reshape_object on a
    /// floor's corner or a wall's end) or reversed (its corners the other way round). No save of the program's own shows
    /// either (the joint-moves saves M00-M03 and edits 06 move a beam's end and a lone joint, not an area's corner), so
    /// each is said by name instead of being called "nothing to save" (0.4.113 every-option test on 00-base, bugs 18 and
    /// 19, Ehab 2026-12-07).
    /// </summary>
    static List<string> AreaReshapes(StructuralModel was, StructuralModel now, EdbModel.ObjectNames names, bool safe20)
    {
        var said = new List<string>();
        foreach (var a in now.Areas)
        {
            if (was.Areas.Find(x => x.Label == a.Label) is not { } w || w.Kind != a.Kind) continue;
            var stories = now.AreaAssigns.Where(x => x.Label == a.Label && names.Areas.ContainsKey((a.Label, x.Story))).Select(x => x.Story).ToList();
            if (stories.Count == 0 || !Unreshapable(was, now, w, a, safe20)) continue;
            var on = string.Join(", ", stories);
            var reversed = SameCorners(w, a);
            said.Add(reversed
                ? $"reversing {(a.Kind == AreaKind.Wall ? "wall" : "area")} {a.Label} at {on} (its corners the other way round) is not written into the .EDB by the Engine yet: no save of the program's own shows an area reversed"
                : $"reshaping {(a.Kind == AreaKind.Wall ? "wall" : "area")} {a.Label} at {on} (its corners {string.Join(" ", w.PointNames)} now {string.Join(" ", a.PointNames)}) is not written into the .EDB by the Engine yet: {(a.Kind == AreaKind.Wall
                    ? "the program's own saves show a wall's top corner moved alone (G02b, FS15) and one end of a wall above the base, on one story, moved to a new place (X04)"
                    : "the program's own saves show a floor's corner moved to a new place when other objects keep the old one (G01r) or nothing else uses it (FS14), on one story")}");
        }
        return said;
    }

    /// <summary>True when an area's corners changed in a way ReshapePlan has no step for (G01r, FS14, X04 are its steps).</summary>
    static bool Unreshapable(StructuralModel was, StructuralModel now, AreaObject w, AreaObject a, bool safe) =>
        !(w.PointNames.SequenceEqual(a.PointNames) && w.StoriesBelow.SequenceEqual(a.StoriesBelow))
        && ReshapedCorner(was, now, a) is null && LoneCorner(was, now, a) is null && WallEnd(was, now, a) is null
        && !(safe && (FloorReversed(was, now, a) is not null || LoneCorners(was, now, a) is { Count: > 1 }));

    static bool SameCorners(AreaObject w, AreaObject a) =>
        w.PointNames.Count == a.PointNames.Count && w.PointNames.Order(StringComparer.Ordinal).SequenceEqual(a.PointNames.Order(StringComparer.Ordinal));

    /// <summary>A flat four-corner floor of one story whose one corner went to a new plan point that nothing else uses,
    /// while its old point is still used by another object: the reshape G01r shows (EdbEdits.ReshapeFloorCorner).</summary>
    static (string Story, int Corner, double X, double Y, string Name)? ReshapedCorner(StructuralModel was, StructuralModel now, AreaObject a)
    {
        if (a.Kind != AreaKind.Floor || a.PointNames.Count != 4 || a.StoriesBelow.Any(b => b != 0)) return null;
        if (was.Areas.Find(x => x.Label == a.Label) is not { Kind: AreaKind.Floor } w || w.PointNames.Count != 4 || w.StoriesBelow.Any(b => b != 0)) return null;
        var changed = Enumerable.Range(0, 4).Where(k => w.PointNames[k] != a.PointNames[k]).ToList();
        if (changed is not [var k]) return null;
        var stories = now.AreaAssigns.Where(x => x.Label == a.Label).Select(x => x.Story).ToList();
        if (stories is not [var story] || !was.AreaAssigns.Any(x => x.Label == a.Label && x.Story == story)) return null;
        var (oldName, newName) = (w.PointNames[k], a.PointNames[k]);
        if (was.Point(newName) is not null || now.Point(newName) is not { } p) return null;
        bool UsedElsewhere(string pn, string exceptLabel) => now.Areas.Any(o => o.Label != exceptLabel && o.PointNames.Contains(pn) && now.AreaAssigns.Any(x => x.Label == o.Label && x.Story == story))
            || now.Lines.Any(l => (l.PointI == pn || l.PointJ == pn) && now.LineAssigns.Any(x => x.Label == l.Label && x.Story == story));
        if (UsedElsewhere(newName, a.Label) || !UsedElsewhere(oldName, a.Label)) return null;
        return (story, k, p.X, p.Y, newName);
    }

    static void ReshapePlan(StructuralModel was, StructuralModel now, EdbModel.ObjectNames names, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var a in now.Areas)
            if (ReshapedCorner(was, now, a) is { } r && names.Areas.TryGetValue((a.Label, r.Story), out var unique))
                Do($"reshape floor {a.Label} at {r.Story}: corner {r.Corner + 1} to {r.Name}", e => e.ReshapeFloorCorner(unique, r.Corner, r.X, r.Y, r.Name));
            else if (LoneCorner(was, now, a) is { } c && names.Areas.TryGetValue((a.Label, c.Story), out var lone))
                Do($"move floor {a.Label}'s corner at {c.Story}: corner {c.Corner + 1} to {c.Name}", e => e.MoveLoneFloorCorner(lone, c.Corner, c.X, c.Y, c.Name));
            else if (WallEnd(was, now, a) is { } w && names.Areas.TryGetValue((a.Label, w.Story), out var wall))
                Do($"reshape wall {a.Label} at {w.Story}: its end to {w.Name}", e => { e.NewLabel = a.Label; e.ReshapeWallEnd(wall, w.End, w.X, w.Y, w.Name); e.NewLabel = null; });
            else if (now.Target == "safe" && FloorReversed(was, now, a) is { } turned && names.Areas.TryGetValue((a.Label, turned.Story), out var floor))
                Do($"reverse floor {a.Label} at {turned.Story} (its local 3 axis)", e => e.ReverseFloor(floor, turned.Order));
            else if (now.Target == "safe" && LoneCorners(was, now, a) is { Count: > 1 } several && names.Areas.TryGetValue((a.Label, several[0].Story), out var panel))
                foreach (var m in several) Do($"move floor {a.Label}'s corner at {m.Story}: corner {m.Corner + 1} to {m.Name}", e => e.MoveLoneFloorCorner(panel, m.Corner, m.X, m.Y, m.Name));
    }

    /// <summary>A flat four-corner floor of one story whose corners are the same ones the other way round, and which old
    /// corner each new one is (EdbEdits.ReverseFloor).</summary>
    static (string Story, int[] Order)? FloorReversed(StructuralModel was, StructuralModel now, AreaObject a)
    {
        if (a.Kind != AreaKind.Floor || a.PointNames.Count != 4 || a.StoriesBelow.Any(b => b != 0)) return null;
        if (was.Areas.Find(x => x.Label == a.Label) is not { Kind: AreaKind.Floor, PointNames.Count: 4 } w || w.StoriesBelow.Any(b => b != 0) || !Reversed(w, a)) return null;
        if (now.AreaAssigns.Where(x => x.Label == a.Label).Select(x => x.Story).ToList() is not [var story] || !was.AreaAssigns.Any(x => x.Label == a.Label && x.Story == story)) return null;
        return (story, a.PointNames.Select(p => w.PointNames.IndexOf(p)).ToArray());
    }

    /// <summary>An upright wall of one story whose one end, bottom and top, went to a new plan point: ETABS 23.2's X04
    /// (EdbEdits.ReshapeWallEnd). End 0 is the wall's first bottom corner. One standing on the base is not seen.</summary>
    static (string Story, int End, double X, double Y, string Name)? WallEnd(StructuralModel was, StructuralModel now, AreaObject a)
    {
        if (a.Kind != AreaKind.Wall || a.PointNames.Count != 4 || !a.StoriesBelow.SequenceEqual([1, 1, 0, 0])) return null;
        if (was.Areas.Find(x => x.Label == a.Label) is not { Kind: AreaKind.Wall } w || w.PointNames.Count != 4 || !w.StoriesBelow.SequenceEqual(a.StoriesBelow)) return null;
        if (w.PointNames[0] != w.PointNames[3] || w.PointNames[1] != w.PointNames[2] || a.PointNames[0] != a.PointNames[3] || a.PointNames[1] != a.PointNames[2]) return null;
        if (a.PointNames[0] == w.PointNames[0] == (a.PointNames[1] == w.PointNames[1])) return null;
        var end = a.PointNames[0] != w.PointNames[0] ? 0 : 1;
        if (now.AreaAssigns.Where(x => x.Label == a.Label).Select(x => x.Story).ToList() is not [var story] || was.AreaAssigns.Where(x => x.Label == a.Label).Select(x => x.Story).ToList() is not [var before] || before != story) return null;
        // The stories go from the base up: the wall's foot is on a story, not on the base.
        if (now.StoryIndex(story) < 2) return null;
        var name = a.PointNames[end];
        if (was.Point(name) is not null || now.Point(name) is not { Below: 0 } p) return null;
        // Nothing else of the Engine's on the new point: it would be drawn on joints of its own.
        if (now.Areas.Any(o => o.Label != a.Label && o.PointNames.Contains(name)) || now.Lines.Any(l => l.PointI == name || l.PointJ == name)) return null;
        return (story, end, p.X, p.Y, name);
    }

    /// <summary>A flat four-corner floor of one story whose one corner went to a new plan point while nothing else on that
    /// story uses its old one: the corner joint moved, as ETABS 23.2 saved FS14 (EdbEdits.MoveLoneFloorCorner).</summary>
    static (string Story, int Corner, double X, double Y, string Name)? LoneCorner(StructuralModel was, StructuralModel now, AreaObject a) =>
        LoneCorners(was, now, a) is [var one] && !UsedOn(was, a, was.Areas.Find(x => x.Label == a.Label)!.PointNames[one.Corner], one.Story) ? one : null;

    static bool UsedOn(StructuralModel m, AreaObject a, string pn, string story) =>
        m.Areas.Any(o => o.Label != a.Label && o.PointNames.Contains(pn) && m.AreaAssigns.Any(x => x.Label == o.Label && x.Story == story))
        || m.Lines.Any(l => (l.PointI == pn || l.PointJ == pn) && m.LineAssigns.Any(x => x.Label == l.Label && x.Story == story));

    /// <summary>Such corners when several moved (a floor split in two, then put back whole: SAFE 20.1 only, not proven in SAFE,
    /// Ahmed 2026-12-23). What else used an old corner is off the floor's story by now, deleted in the same save.</summary>
    static List<(string Story, int Corner, double X, double Y, string Name)>? LoneCorners(StructuralModel was, StructuralModel now, AreaObject a)
    {
        if (a.Kind != AreaKind.Floor || a.PointNames.Count != 4 || a.StoriesBelow.Any(b => b != 0)) return null;
        if (was.Areas.Find(x => x.Label == a.Label) is not { Kind: AreaKind.Floor } w || w.PointNames.Count != 4 || w.StoriesBelow.Any(b => b != 0)) return null;
        var changed = Enumerable.Range(0, 4).Where(k => w.PointNames[k] != a.PointNames[k]).ToList();
        if (changed.Count is 0 or 4) return null;
        var stories = now.AreaAssigns.Where(x => x.Label == a.Label).Select(x => x.Story).ToList();
        if (stories is not [var story] || was.AreaAssigns.Where(x => x.Label == a.Label).Select(x => x.Story).ToList() is not [var before] || before != story) return null;
        var moved = new List<(string Story, int Corner, double X, double Y, string Name)>();
        foreach (var k in changed)
        {
            var (oldName, newName) = (w.PointNames[k], a.PointNames[k]);
            if (was.Point(newName) is not null || now.Point(newName) is not { } p || UsedOn(now, a, newName, story) || UsedOn(now, a, oldName, story)) return null;
            moved.Add((story, k, p.X, p.Y, newName));
        }
        return moved;
    }
}
