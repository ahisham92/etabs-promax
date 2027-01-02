namespace CsiProMax.Model;

/// <summary>
/// Whether two states of a model give the same analysis. A finished run's results stay on the model after a change of what the
/// analysis does not read (the load cases chosen to run, design preferences and overwrites, dimension lines), and go
/// after any other (Ahmed 2026-12-31). Cobalt, by Joey (cubicrootofi), has the rule: "Run settings leave finished analysis cases valid"
/// (its ModelHistory, where each edit says it; here the two models are compared, so an edit by anyone counts).
/// What is not known to be left out of the analysis counts as part of it.
/// </summary>
public static class AnalysisInput
{
    /// <param name="design">Whether the design's own input is the same too: its results are of the older settings when not.</param>
    public static bool Same(StructuralModel was, StructuralModel now, out bool design)
    {
        var (c, d) = (Chosen(was), Chosen(now));
        design = ModelPart.All.All(p => p.Same(c, d));
        var (a, b) = (Read(was), Read(now));
        return ModelPart.All.All(p => p.Name switch
        {
            nameof(StructuralModel.LineAssigns) => List(was.LineAssigns, now.LineAssigns, x => x.Tables),
            nameof(StructuralModel.AreaAssigns) => List(was.AreaAssigns, now.AreaAssigns, x => x.Tables),
            _ => p.Same(a, b),
        });
    }

    /// <summary>A table (or a section of the .e2k) of a design's own settings: "Steel Frame Design Preferences", "Overwrites - Concrete Design - ACI 318-19".
    /// Overwrites that are not of a design (a slab's thickness) are the analysis's.</summary>
    /// ETABS's concrete ones are without the word Design: "Concrete Beam Overwrites - ACI 318-19" (a design section took all results away, the PC's test, F21, 2027-01-02).
    public static bool IsDesign(string table) => (table.Contains("Design", StringComparison.OrdinalIgnoreCase)
            || (table.Contains(" Overwrites", StringComparison.OrdinalIgnoreCase) || table.Contains(" Preferences", StringComparison.OrdinalIgnoreCase))
                && new[] { "Concrete ", "Steel ", "Composite ", "Masonry " }.Any(k => table.StartsWith(k, StringComparison.OrdinalIgnoreCase)))
        && !table.StartsWith("Function", StringComparison.OrdinalIgnoreCase) && !table.StartsWith("Load", StringComparison.OrdinalIgnoreCase) && !table.StartsWith("Auto ", StringComparison.OrdinalIgnoreCase);

    // The model without the load cases chosen to run and what is only drawn beside it.
    private static StructuralModel Chosen(StructuralModel m)
    {
        var to = m.AsItStands();
        to.Kept = Without(m.Kept, k => k == RunCases.NotRunKept);
        to.DimensionLines = null; to.DevelopedElevations = null; to.TextChanges = null;
        return to;
    }

    // The model without what the analysis does not read.
    private static StructuralModel Read(StructuralModel m)
    {
        var to = Chosen(m);
        to.Kept = Without(to.Kept, IsDesign);
        to.DefinitionTables = Without(m.DefinitionTables, IsDesign);
        to.Passthrough = m.Passthrough.Exists(s => IsDesign(s.Heading)) ? m.Passthrough.Where(s => !IsDesign(s.Heading)).ToList() : m.Passthrough;
        return to;
    }

    private static Dictionary<string, List<Dictionary<string, string>>>? Without(Dictionary<string, List<Dictionary<string, string>>>? tables, Func<string, bool> leave)
    {
        if (tables is null) return null;
        var to = tables.Where(t => !leave(t.Key) && t.Value.Count > 0).ToDictionary(t => t.Key, t => t.Value, tables.Comparer);
        return to.Count == 0 ? null : to; // an empty list of tables says what none says
    }

    private static bool List<T>(List<T> was, List<T> now, Func<T, Dictionary<string, List<Dictionary<string, string>>>?> tables) where T : Assign
    {
        if (ReferenceEquals(was, now)) return true;
        if (was.Count != now.Count) return false;
        for (var i = 0; i < was.Count; i++)
        {
            T a = was[i], b = now[i];
            if (Part<T>.Same(a, b)) continue;
            if (tables(a) is null && tables(b) is null) return false;
            T x = Part<T>.Copy(a, default)!, y = Part<T>.Copy(b, default)!;
            x.Tables = Without(a.Tables, IsDesign); y.Tables = Without(b.Tables, IsDesign);
            if (!Part<T>.Same(x, y)) return false;
        }
        return true;
    }
}
