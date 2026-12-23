namespace CsiProMax.ProgramFiles;

public static partial class SdbSave
{
    /// <summary>Assign > Area's small kinds: added mass, material temperature, joint offset and thickness overwrites, automatic
    /// mesh, edge constraint and the rebar ratio for creep (the every-command run on P01 refused them all; Ahmed 2026-12-23).
    /// An area of more than four corners has a row for every four, so an area's rows are taken together.</summary>
    static void AreaAssignSteps(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, HashSet<(string Key, string Name)> owned,
        Action<string, Action<SdbEdits>> step, Action<string, Dictionary<string, string>> handled)
    {
        foreach (var (table, what) in SdbEdits.AreaAssignTables)
        {
            Dictionary<string, List<Dictionary<string, string>>> By(Dictionary<string, List<Dictionary<string, string>>> t)
            {
                var rows = t.GetValueOrDefault(table) ?? [];
                foreach (var r in rows) handled(table, r);
                return rows.GroupBy(r => S(r, "Area"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
            }
            var (had, has) = (By(was), By(now));
            foreach (var (area, rows) in has)
                if (!had.TryGetValue(area, out var old) || !old.Select(Row).SequenceEqual(rows.Select(Row)))
                    step($"area {area}: {what} {string.Join(", ", rows.SelectMany(r => r).Where(kv => !kv.Key.Equals("Area", StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0).Select(kv => kv.Key + " " + kv.Value))}", e => e.SetAreaAssign(table, area, rows));
            foreach (var area in had.Keys.Where(a => !has.ContainsKey(a) && !owned.Contains(("Area", a))))
                step($"area {area}: {what} taken off", e => e.SetAreaAssign(table, area, []));
        }
    }
}
