using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Notional load patterns from the forms' table rows (Define > Load Patterns > Notional > Modify Lateral Load, ETABS's
/// "Load Pattern Definitions - Auto Notional Loads"). ETABS 23.2's own save of the row CPM-NOTX, Dead, 0.002, X (J02 of
/// batch J, 2026-12-05, the same as L08 of the run copy) put the base pattern, ratio and direction in fields 12-14 of the
/// pattern, and its .e2k says NOTIONALLOAD "Dead" NOTIONALFACTOR 0.002 NOTIONALDIR "X" on the pattern's line. The row is
/// turned into those words, so the pattern's line is what is written and read back.
/// </summary>
public static partial class EdbSave
{
    public const string NotionalTable = "Load Pattern Definitions - Auto Notional Loads";

    /// <summary>The direction word of the .e2k for the row's LoadDir: ETABS's table gives X (J02), the form Global X.</summary>
    static string? NotionalDir(string? dir) => dir switch { "X" or "Global X" => "X", "Y" or "Global Y" => "Y", _ => null };

    /// <summary>The pattern words a notional row says, or null when the row is not one whole row of a notional pattern
    /// on a base pattern the model has.</summary>
    static List<string>? NotionalWords(StructuralModel m, Dictionary<string, string> row)
    {
        var name = row.GetValueOrDefault("LoadPattern") ?? "";
        if (m.LoadPatterns.Find(p => p.Name == name) is not { } p || !p.Type.Equals("Notional", StringComparison.OrdinalIgnoreCase)) return null;
        var b = row.GetValueOrDefault("BasePattern") ?? "";
        if (b == name || m.LoadPatterns.All(x => x.Name != b)) return null;
        if (!E2kText.TryNumber(row.GetValueOrDefault("LoadRatio"), out var ratio) || NotionalDir(row.GetValueOrDefault("LoadDir")) is not { } dir) return null;
        if (row.Keys.Any(k => k is not ("LoadPattern" or "BasePattern" or "LoadRatio" or "LoadDir" or "GUID") && row[k].Length > 0)) return null;
        return ["NOTIONALLOAD", E2kText.Quote(b), "NOTIONALFACTOR", E2kText.Number(ratio), "NOTIONALDIR", E2kText.Quote(dir)];
    }

    /// <summary>Each notional pattern's row put on the pattern's line in ETABS's words (one row per pattern only).</summary>
    static void NotionalWords(StructuralModel m)
    {
        var rows = m.DefinitionTables?.FirstOrDefault(kv => kv.Key.Equals(NotionalTable, StringComparison.OrdinalIgnoreCase)).Value;
        if (rows is null) return;
        foreach (var g in rows.GroupBy(r => r.GetValueOrDefault("LoadPattern") ?? "").Where(g => g.Count() == 1))
            if (NotionalWords(m, g.Single()) is { } words) m.LoadPatterns.Find(p => p.Name == g.Key)!.Extra = words;
    }

    /// <summary>The row is said by its pattern's line (NotionalWords put it there).</summary>
    static bool NotionalRowSaid(StructuralModel target, Dictionary<string, string> row) =>
        NotionalWords(target, row) is { } words && target.LoadPatterns.Find(p => p.Name == row.GetValueOrDefault("LoadPattern"))?.Extra.SequenceEqual(words) == true;

    /// <summary>A notional pattern's words as base, ratio and direction, or null when the pattern says something else too.</summary>
    static (string Base, double Ratio, string Dir)? Notional(LoadPattern p) =>
        p.Extra.Count == 6 && E2kText.Value(p.Extra, "NOTIONALLOAD") is { } nb && Number(p.Extra, "NOTIONALFACTOR") is { } nr
            && E2kText.Value(p.Extra, "NOTIONALDIR") is { } nd ? (E2kText.Unquote(nb), nr, E2kText.Unquote(nd)) : null;
}
