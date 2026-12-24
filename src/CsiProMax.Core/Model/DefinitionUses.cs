using static CsiProMax.E2k.E2kText;

namespace CsiProMax.Model;

/// <summary>
/// What holds a diaphragm, a pier or spandrel label or a group is let go of it before it is deleted (Ahmed 2026-12-24: "fix
/// the gaps close them, as long as they do it means it can be done"). In the programs the engineer frees the objects first
/// and then deletes: ETABS 23.2 refused a label a wall had, and took it once the wall was at None (GP10b, 2026-12-23). The
/// Engine does those steps in one go. Each method returns what else it changed, in words for the user.
/// </summary>
public static class DefinitionUses
{
    static string Count(int n, string one) => n == 1 ? "1 " + one : $"{n} {one}s";

    /// <summary>Floors and joints are left with no diaphragm, and its rows of the user seismic and wind loads go. A pattern
    /// whose loads were all on it is left with no automatic load.</summary>
    public static List<string> FreeDiaphragm(StructuralModel m, string name)
    {
        var said = new List<string>();
        var floors = m.AreaAssigns.Where(a => a.Diaphragm == name).ToList();
        var joints = m.PointAssigns.Where(a => a.Diaphragm == name).ToList();
        foreach (var a in floors) a.Diaphragm = null;
        foreach (var a in joints) a.Diaphragm = null;
        if (floors.Count > 0) said.Add($"{Count(floors.Count, "floor")} left with no diaphragm ({Some(floors.Select(a => a.Label + "@" + a.Story))})");
        if (joints.Count > 0) said.Add($"{Count(joints.Count, "joint")} left with no diaphragm of {(joints.Count == 1 ? "its" : "their")} own ({Some(joints.Select(a => a.Point + "@" + a.Story))})");

        // SEISMIC "pattern" USERLOAD SET 1 "story" "diaphragm" FX 10 ...
        static bool Row(List<string> t) => t.Count > 6 && t[0] is "SEISMIC" or "WIND" && t.Count > 6 && Unquote(t[2]) == "USERLOAD";
        var patterns = new List<string>();
        foreach (var lines in m.UnparsedLines.Values)
        {
            patterns.AddRange(lines.Select(Tokenize).Where(t => Row(t) && Unquote(t[6]) == name).Select(t => Unquote(t[1])));
            lines.RemoveAll(l => Tokenize(l) is var t && Row(t) && Unquote(t[6]) == name);
        }
        foreach (var (table, rows) in (m.DefinitionTables ?? []).Where(t => t.Key.EndsWith("User Loads", StringComparison.OrdinalIgnoreCase) || t.Key.EndsWith("Auto Wind - User", StringComparison.OrdinalIgnoreCase)))
        {
            bool On(Dictionary<string, string> r) => r.GetValueOrDefault("Diaphragm") == name;
            patterns.AddRange(rows.Where(On).Select(r => r.GetValueOrDefault("Name") ?? r.GetValueOrDefault("LoadPat") ?? "").Where(p => p.Length > 0));
            rows.RemoveAll(On);
        }
        foreach (var pattern in patterns.Distinct())
        {
            var left = m.UnparsedLines.Values.SelectMany(l => l).Select(Tokenize).Any(t => Row(t) && Unquote(t[1]) == pattern)
                || (m.DefinitionTables ?? []).Any(t => t.Key.Contains("User", StringComparison.OrdinalIgnoreCase) && t.Value.Exists(r => (r.GetValueOrDefault("Name") ?? r.GetValueOrDefault("LoadPat")) == pattern && r.GetValueOrDefault("Diaphragm") is { Length: > 0 }));
            if (!left) EtabsLoadTables.ClearCode(m, pattern);
            said.Add(left ? $"the user loads of {pattern} on it taken out" : $"{pattern} left with no automatic load, as all its user loads were on it");
        }
        return said;
    }

    /// <summary>The walls and frames with a pier or spandrel label are left with none, and the label's own design overwrites go.</summary>
    public static List<string> FreeLabel(StructuralModel m, string kind, string name)
    {
        var said = new List<string>();
        var (word, column) = kind == "pier" ? ("PIER", "Pier") : ("SPANDREL", "Spandrel");
        var held = new List<string>();
        foreach (var (at, extra) in m.AreaAssigns.Select(a => (a.Label + "@" + a.Story, a.Extra)).Concat(m.LineAssigns.Select(a => (a.Label + "@" + a.Story, a.Extra))))
            if (PropertyDefs.Value(extra, word) == name) { PropertyDefs.Put(extra, word, null); held.Add(at); }
        if (held.Count > 0) said.Add($"{Count(held.Count, "object")} left with no {kind} label ({Some(held)})");
        var overwrites = 0;
        foreach (var (_, rows) in (m.DefinitionTables ?? []).Where(t => t.Key.StartsWith($"Shear Wall {column} Design Overwrites", StringComparison.OrdinalIgnoreCase)))
            overwrites += rows.RemoveAll(r => r.GetValueOrDefault(column) == name);
        if (overwrites > 0) said.Add($"its design overwrites taken out ({Count(overwrites, "row")})");
        return said;
    }

    /// <summary>What is made of a group goes with it: its section cuts, its performance checks and the stage operations on it.
    /// ETABS 23.2 shows such a cut with GROUP " " and then saves an empty place for it, so the cut is lost without a word
    /// (IU1, 2026-12-24); here it is deleted and said.
    /// A stage with nothing else to do goes too. A staged case with nothing else at all is refused by name, as
    /// a case is not something to lose without a word.</summary>
    public static List<string> FreeGroup(StructuralModel m, string name)
    {
        static bool OnGroup(List<string> l, string group) => l.Count > 0 && l[0] == "STAGE" && Value(l, "OBJECTTYPE") is { } type && Unquote(type) == "Group" && Value(l, "OBJECTNAME") is { } on && Unquote(on) == group;
        static bool Operation(List<string> l) => l.Count > 0 && l[0] == "STAGE" && Value(l, "OPERATION") is not null;
        var staged = m.LoadCases.Where(c => c.Lines.Exists(l => OnGroup(l, name))).ToList();
        if (staged.Find(c => c.Lines.Where(Operation).All(l => OnGroup(l, name))) is { } only)
            throw new ArgumentException($"The staged construction case {only.Name} builds nothing but the group {name}: give its stages another group, or delete the case.");
        var said = new List<string>();
        var cuts = new List<string>();
        foreach (var raw in m.Passthrough.Where(r => r.Heading == "SECTION CUTS"))
            cuts.AddRange(raw.Lines.Select(Tokenize).Where(t => t.Count > 2 && t[0] == "SECTIONCUT" && Value(t, "GROUP") is { } g && Unquote(g) == name).Select(t => Unquote(t[1])));
        foreach (var raw in m.Passthrough.Where(r => r.Heading == "SECTION CUTS"))
            raw.Lines.RemoveAll(l => Tokenize(l) is { Count: > 1 } t && t[0] == "SECTIONCUT" && cuts.Contains(Unquote(t[1])));
        foreach (var cut in cuts) StructureExtras.Remove(m, StructureExtras.CutTable, cut);
        if (cuts.Count > 0) said.Add($"{Count(cuts.Count, "section cut")} deleted with it ({Some(cuts)})");

        var checks = ProgramFiles.EdbPerformanceChecks.Of(m).Where(c => c.Group == name).Select(c => c.Name).ToList();
        foreach (var raw in m.Passthrough.Where(r => r.Heading == ProgramFiles.EdbPerformanceChecks.Heading))
            raw.Lines.RemoveAll(l => Tokenize(l) is { Count: > 1 } t && checks.Contains(Unquote(t[1])));
        if (checks.Count > 0) said.Add($"{Count(checks.Count, "performance check")} deleted with it ({Some(checks)})");
        m.Passthrough.RemoveAll(r => r.Heading is "SECTION CUTS" or ProgramFiles.EdbPerformanceChecks.Heading && r.Lines.Count == 0);

        foreach (var c in staged)
        {
            var n = c.Lines.RemoveAll(l => OnGroup(l, name));
            var empty = c.Lines.Where(l => l.Count > 1 && l[0] == "STAGE").GroupBy(l => l[1]).Where(g => !g.Any(Operation)).Select(g => g.Key).ToList();
            c.Lines.RemoveAll(l => l.Count > 1 && l[0] == "STAGE" && empty.Contains(l[1]));
            said.Add($"{Count(n, "stage operation")} on it taken out of the case {c.Name}" + (empty.Count > 0 ? $", with the stage {string.Join(", ", empty.Select(Unquote))} that did nothing else" : ""));
        }
        return said;
    }

    /// <summary>What names a group by its name goes on by the new one: its performance checks and the stages that take it, as
    /// its section cuts do (the programs keep all of them by the group's place in the list).</summary>
    public static void GroupRenamed(StructuralModel m, string was, string name)
    {
        foreach (var raw in m.Passthrough.Where(r => r.Heading == ProgramFiles.EdbPerformanceChecks.Heading))
            for (var i = 0; i < raw.Lines.Count; i++)
                if (Tokenize(raw.Lines[i]) is { Count: > 3 } t && t[0] == ProgramFiles.EdbPerformanceChecks.Key && t.IndexOf("GROUP") is > 1 and var g && g + 1 < t.Count && Unquote(t[g + 1]) == was) { t[g + 1] = Quote(name); raw.Lines[i] = "  " + string.Join("  ", t); }
        foreach (var l in m.LoadCases.SelectMany(c => c.Lines).Where(l => l.Count > 0 && l[0] == "STAGE" && Value(l, "OBJECTTYPE") is { } type && Unquote(type) == "Group"))
            if (l.IndexOf("OBJECTNAME") is > 0 and var at && at + 1 < l.Count && Unquote(l[at + 1]) == was) l[at + 1] = Quote(name);
    }

    static string Some(IEnumerable<string> names)
    {
        var all = names.ToList();
        return string.Join(", ", all.Take(5)) + (all.Count > 5 ? $" and {all.Count - 5} more" : "");
    }
}
