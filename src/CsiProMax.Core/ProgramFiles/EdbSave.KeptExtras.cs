using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// What the Engine keeps with the model as table rows of another program or of its own forms, and that no save of the
/// program's own shows in its file: SAP2000's own cables,
/// tendons, solids and links with their tables (draw_sap_object on a model kept for SAP2000 first). A change to either left the file as it was and
/// was said as "already holds the model", or went out with the other changes of the save as if written: a silent drop
/// (every-option rerun of 2026-12-15 on 00-base: draw_slab_rebar delete, draw_sap_object kind=link). Each is refused by
/// name instead.
/// </summary>
public static partial class EdbSave
{
    /// <summary>The refusals of changes to kept rows the .EDB has no record for, by name.</summary>
    public static List<string> KeptExtraRefusals(StructuralModel before, StructuralModel target)
    {
        var said = new List<string>();
        static List<Dictionary<string, string>> Rows(StructuralModel m, string key) => m.Kept?.GetValueOrDefault(key) ?? [];
        static string Text(List<Dictionary<string, string>> rows) => string.Join("\n", rows.Select(r => string.Join("|", r.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value))));
        static List<string> Names(List<Dictionary<string, string>> a, List<Dictionary<string, string>> b, params string[] keys)
        {
            var (x, y) = (a.Select(r => keys.Select(r.GetValueOrDefault).FirstOrDefault(v => v is { Length: > 0 }) ?? "").ToList(), b.Select(r => keys.Select(r.GetValueOrDefault).FirstOrDefault(v => v is { Length: > 0 }) ?? "").ToList());
            var changed = x.Except(y).Concat(y.Except(x)).Where(n => n.Length > 0).Distinct().ToList();
            return changed.Count > 0 ? changed : y.Concat(x).Where(n => n.Length > 0).Distinct().ToList();
        }
        static string List(List<string> names) => names.Count == 0 ? "" : " (" + string.Join(", ", names.Take(4)) + (names.Count > 4 ? $" and {names.Count - 4} more" : "") + ")";

        var sapKeys = (before.Kept?.Keys ?? Enumerable.Empty<string>()).Concat(target.Kept?.Keys ?? Enumerable.Empty<string>())
            .Where(k => k.StartsWith("sap2000|", StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
        foreach (var key in sapKeys)
        {
            var (a, b) = (Rows(before, key), Rows(target, key));
            if (Text(a) == Text(b)) continue;
            said.Add($"a change to SAP2000's own {key[8..]} rows{List(Names(a, b, "Link", "Cable", "Tendon", "Solid", "Frame", "Name"))} is not written into the .EDB: the program's file has no place for SAP2000's own objects and tables");
        }
        return said;
    }

    /// <summary>What the model holds that no file we have shows a place for in the program's own: strain gauges, slab panels
    /// and support lines, with the gauges' properties (PanelObjects, Ahmed 2026-12-23). They don't stop a save, which says
    /// each time that they are not in the file; "" with none.</summary>
    public static string EngineOnlySaid(StructuralModel m)
    {
        var said = PanelObjects.Kinds.Select(k => (k.Word, Names: PanelObjects.All(m, k).Select(o => o.Name).ToList())).Where(x => x.Names.Count > 0)
            .Select(x => $"{x.Word}{(x.Names.Count > 1 ? "s" : "")} {string.Join(", ", x.Names.Take(4))}{(x.Names.Count > 4 ? $" and {x.Names.Count - 4} more" : "")}")
            .Concat(PanelObjects.Tables.Keys.Where(t => m.DefinitionTables?.ContainsKey(t) == true)).ToList();
        return said.Count == 0 ? "" : $". Not in the file, only in the Engine while the model is open (no file shows where the program keeps them): {string.Join("; ", said)}";
    }
}
