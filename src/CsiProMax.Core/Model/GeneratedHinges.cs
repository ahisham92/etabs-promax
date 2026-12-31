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
    /// <summary>ETABS's own table of them.</summary>
    public const string Table = "Generated Hinges - Fiber PM3";
}

public static class GeneratedHinges
{
    const string Vertical = "Area Assignments - Wall Hinge - Auto Fiber PM3", General = "Area Assignments - Wall Hinges", Rebar = "Area Assignments - Wall Hinge Reinforcement";

    /// <summary>The hinges whose wall is still as ETABS made them for: the same wall, length, section and thickness (the fibers fill
    /// it, to 1 in 1000: a file saved before ETABS made them again is found by this too), with no hinge
    /// or bars given in the Engine since. One that is not is left out, so no fibers of an older wall are shown.</summary>
    public static List<GeneratedHinge> Current(StructuralModel m) => [.. (m.GeneratedHinges ?? []).Where(h => h.User ||
        m.AreaAssigns.Find(a => a.Label == h.Area && a.Story == h.Story) is { } a && a.Section == h.Section && !HasRows(a)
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

    /// <summary>The walls with an Auto Fiber hinge whose fibers no file of ETABS's has yet: "W1 at Story1".</summary>
    public static List<string> Waiting(StructuralModel m)
    {
        var now = Current(m);
        return [.. m.AreaAssigns.Where(a => !now.Exists(h => h.Area == a.Label && h.Story == a.Story)
            && (AssignTables.Rows(a, Vertical).Count > 0 || AssignTables.Rows(a, General).Count > 0 || m.GeneratedHinges?.Exists(h => h.Area == a.Label && h.Story == a.Story) == true))
            .Select(a => $"{a.Label} at {a.Story}")];
    }

    static bool HasRows(Assign a) => AssignTables.Rows(a, Vertical).Count + AssignTables.Rows(a, General).Count + AssignTables.Rows(a, Rebar).Count > 0;
    static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));

    /// <summary>A wall's length on plan.</summary>
    public static double? Length(StructuralModel m, string area)
    {
        var at = m.Areas.Find(a => a.Label == area)?.PointNames.Distinct().Select(m.Point).OfType<PlanPoint>().ToList();
        if (at is not { Count: > 1 }) return null;
        return at.SelectMany(p => at.Select(q => Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y)))).Max();
    }
}
