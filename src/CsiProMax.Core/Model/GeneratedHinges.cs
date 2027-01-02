namespace CsiProMax.Model;

/// <summary>One fiber of a hinge the program made: its area, its place along the wall from the middle, its material and the
/// colour that material had in the file (a whole number, red in the lowest byte).</summary>
public sealed record GeneratedFiber(double Area, double Coord2, string Material, long Color);

/// <summary>
/// A hinge ETABS made for a wall with Auto Fiber P-M3 (Assign > Shell > Wall Hinge), as its .EDB keeps it: W1H1 with its
/// fibers, in the model's units (Ahmed's PC, WALLHINGE of 2026-12-31). The Engine shows them (Define > Frame/Wall Nonlinear
/// Hinges > Show Generated Props) and never makes them: how ETABS divides a wall is ETABS's own.
/// </summary>
public sealed record GeneratedHinge(string Name, string Area, string AreaName, string Story, string Section, double Length, double Thickness, List<GeneratedFiber> Fibers)
{
    /// <summary>Made the user's own by Convert Auto To User Prop: it stays as it is when its wall changes (WH3, 2026-12-31).</summary>
    public bool User { get; init; }
    /// <summary>The names it had before, oldest first (a hinge of the user's renamed here), and the one it was copied from, with that one's names.</summary>
    public List<string>? Names { get; init; }
    public List<string>? CopyOf { get; init; }
    /// <summary>Taken out by Delete Property: kept only so that a save takes it out of the file.</summary>
    public bool Deleted { get; init; }
    /// <summary>The wall's own bars (Wall Hinge Reinforcement) ETABS made it with; empty for From Current Design.</summary>
    public string Bars { get; init; } = "";
    /// <summary>The hinge length as ETABS's text says it.</summary>
    public string LengthText { get; init; } = "HINGERELLENGTH 1";
    /// <summary>ETABS's own table of them.</summary>
    public const string Table = "Generated Hinges - Fiber PM3";
}

public static class GeneratedHinges
{
    const string Vertical = "Area Assignments - Wall Hinge - Auto Fiber PM3", General = "Area Assignments - Wall Hinges", Rebar = "Area Assignments - Wall Hinge Reinforcement";

    /// <summary>The hinges whose wall is still as ETABS made them for: the same wall, length, section and thickness (the fibers fill
    /// it, to 1 in 1000: a file saved before ETABS made them again is found by this too), with no hinge
    /// or bars given in the Engine since. One that is not is left out, so no fibers of an older wall are shown.</summary>
    public static List<GeneratedHinge> Current(StructuralModel m) => [.. (m.GeneratedHinges ?? []).Where(h => h.User ? !h.Deleted :
        m.AreaAssigns.Find(a => a.Label == h.Area && a.Story == h.Story) is { } a && a.Section == h.Section && !HasRows(a) && BarsOf(a) == h.Bars
        && Length(m, h.Area) is { } l && Same(l, h.Length)
        && m.ShellSections.Find(s => s.Name == h.Section)?.Thickness is { } t && Same(t, h.Thickness)
        && Math.Abs(h.Fibers.Sum(f => f.Area) - l * t) <= 1e-3 * l * t)];

    /// <summary>Convert Auto To User Prop: the hinge is the user's from now on, with the fibers ETABS gave it. False when it is
    /// not one ETABS made for its wall as the wall is now.</summary>
    public static bool Convert(StructuralModel m, string name)
    {
        if (Current(m).Find(h => h.Name == name && !h.User) is not { } made) return false;
        m.GeneratedHinges = [.. m.GeneratedHinges!.Select(h => h == made ? h with { User = true } : h)];
        return true;
    }

    /// <summary>Add Copy of Property: a user's hinge with the same fibers, on no wall (WH5 of a user's, WH8 of one ETABS made).</summary>
    public static void Copy(StructuralModel m, string name, string to)
    {
        var from = Current(m).Find(h => h.Name == name) ?? throw new ArgumentException($"The model has no hinge {name} with fibers of its own.");
        Free(m, to);
        m.GeneratedHinges = [.. m.GeneratedHinges!, new(to, "", "", "", "", 0, 0, [.. from.Fibers]) { User = true, CopyOf = from.CopyOf is { } first && from.Area.Length == 0 ? [.. first, from.Name] : [.. from.Names ?? [], from.Name], LengthText = from.LengthText }];
    }

    /// <summary>A user's hinge under another name; its wall goes on using it (WH7).</summary>
    public static void Rename(StructuralModel m, string name, string to)
    {
        var h = Users(m, name);
        if (to == name) return;
        Free(m, to);
        Put(m, h, h with { Name = to, Names = [.. h.Names ?? [], name] });
    }

    /// <summary>A user's hinge with its fibers changed (WH4).</summary>
    public static void SetFibers(StructuralModel m, string name, IReadOnlyList<GeneratedFiber> fibers)
    {
        var h = Users(m, name);
        if (fibers.Count == 0) throw new ArgumentException("A fiber hinge needs a fiber.");
        if (m.Materials.Count > 0 && fibers.FirstOrDefault(f => !m.Materials.Exists(x => x.Name == f.Material)) is { } lost) throw new ArgumentException($"The model has no material {lost.Material}.");
        Put(m, h, h with { Fibers = [.. fibers] });
    }

    /// <summary>Delete Property on a user's hinge, refused in ETABS's words while a wall uses it (WH6, WH11).</summary>
    public static void Delete(StructuralModel m, string name)
    {
        var h = Users(m, name);
        if (h.Area.Length > 0) throw new ArgumentException($"This hinge property can not be deleted! It is assigned to 1 hinges, including one on the area object named {h.Area}!");
        Put(m, h, h with { Deleted = true });
    }

    static GeneratedHinge Users(StructuralModel m, string name) => m.GeneratedHinges?.Find(h => h.Name == name && h.User && !h.Deleted) ?? throw new ArgumentException($"The model has no fiber hinge {name} of the user's.");
    static void Put(StructuralModel m, GeneratedHinge was, GeneratedHinge now) => m.GeneratedHinges = [.. m.GeneratedHinges!.Select(h => ReferenceEquals(h, was) ? now : h)];
    static void Free(StructuralModel m, string name)
    {
        if (name.Length == 0) throw new ArgumentException("Give the hinge a name.");
        if (m.GeneratedHinges!.Exists(h => h.Name == name) || m.HingesOfFile?.Properties.Exists(h => h.Name == name) == true
            || m.DefinitionTables?.Any(t => t.Key.StartsWith("Hinge Definitions - ", StringComparison.OrdinalIgnoreCase) && t.Value.Exists(r => r.GetValueOrDefault("Name") == name)) == true)
            throw new ArgumentException($"There is a hinge property named {name} already.");
    }

    /// <summary>The lines ETABS's text has of a user's fiber hinge.</summary>
    public static IEnumerable<string> Lines(GeneratedHinge h)
    {
        var name = E2k.E2kText.Quote(h.Name);
        yield return $"  HINGE {name}  DOF \"FiberPM3\"  FROMSECTION \"No\"  {h.LengthText} ";
        foreach (var f in h.Fibers) yield return $"  HINGE {name}  FIBERDATA AREA {E2k.E2kText.Number(f.Area)} COORD2 {E2k.E2kText.Number(f.Coord2)} MATERIAL {E2k.E2kText.Quote(f.Material)}  SSCURVE \" \"  ";
    }

    /// <summary>The walls with an Auto Fiber hinge whose fibers no file of ETABS's has yet: "W1 at Story1".</summary>
    public static List<string> Waiting(StructuralModel m)
    {
        var now = Current(m);
        return [.. m.AreaAssigns.Where(a => !now.Exists(h => h.Area == a.Label && h.Story == a.Story)
            && (AssignTables.Rows(a, Vertical).Count > 0 || AssignTables.Rows(a, General).Count > 0 || m.GeneratedHinges?.Exists(h => h.Area == a.Label && h.Story == a.Story) == true))
            .Select(a => $"{a.Label} at {a.Story}")];
    }

    static bool HasRows(Assign a) => AssignTables.Rows(a, Vertical).Count + AssignTables.Rows(a, General).Count > 0;

    /// <summary>A wall's own bars as one text. The file's rows are read too, so a hinge is an older wall's only when these differ from what it was made with.</summary>
    static string BarsOf(Assign? a) => a is null ? "" : string.Join("|", AssignTables.Rows(a, Rebar).SelectMany(r => r.Where(v => v.Value.Length > 0).OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => v.Key + "=" + v.Value)));

    /// <summary>The hinges with the bars their walls have in the model just read; or, given the same model before its units changed, those that still had them.</summary>
    internal static List<GeneratedHinge>? WithBars(StructuralModel m, List<GeneratedHinge>? hinges, StructuralModel? was = null)
    {
        static AreaAssign? Wall(StructuralModel of, GeneratedHinge h) => of.AreaAssigns.Find(a => a.Label == h.Area && a.Story == h.Story);
        return hinges?.Select(h => was is not null && BarsOf(Wall(was, h)) != h.Bars ? h : h with { Bars = BarsOf(Wall(m, h)) }).ToList();
    }
    static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));

    /// <summary>A wall's length on plan.</summary>
    public static double? Length(StructuralModel m, string area)
    {
        var at = m.Areas.Find(a => a.Label == area)?.PointNames.Distinct().Select(m.Point).OfType<PlanPoint>().ToList();
        if (at is not { Count: > 1 }) return null;
        return at.SelectMany(p => at.Select(q => Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y)))).Max();
    }
}
