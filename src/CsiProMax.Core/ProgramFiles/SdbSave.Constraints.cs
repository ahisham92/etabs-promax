namespace CsiProMax.ProgramFiles;

/// <summary>Joint constraints added, changed and deleted (SdbEdits.Constraints.cs): bodies and diaphragms as SAP2000 26.3 saved them (P1, x055,
/// DD1), every other kind in the same record, not proven (Ahmed 2026-12-23).</summary>
public static partial class SdbSave
{
    static void ConstraintSteps(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, HashSet<(string Key, string Name)> owned,
        Action<string, Action<SdbEdits>> step, Action<string, Action<SdbEdits>> delete, Action<string> no, Action<string, Dictionary<string, string>> handled)
    {
        static string Table(string kind) => "CONSTRAINT DEFINITIONS - " + kind.ToUpperInvariant();
        static Dictionary<string, Dictionary<string, string>> By(Dictionary<string, List<Dictionary<string, string>>> t, string table) =>
            (t.GetValueOrDefault(table) ?? []).GroupBy(r => S(r, "Name"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        bool In(Dictionary<string, List<Dictionary<string, string>>> t, string name) => SdbEdits.ConstraintKinds.Any(k => By(t, Table(k.Name)).ContainsKey(name));
        foreach (var (kind, number, hasAxis, dofs) in SdbEdits.ConstraintKinds)
        {
            var (table, what) = (Table(kind), kind == "Diaphragm" ? "diaphragm" : kind.ToLowerInvariant() + " constraint");
            var (had, has) = (By(was, table), By(now, table));
            foreach (var (name, r) in has)
            {
                handled(table, r);
                if (had.TryGetValue(name, out var old)) { handled(table, old); if (Row(old) == Row(r)) continue; }
                var (axis, system, levels) = (hasAxis ? S(r, "Axis") is { Length: > 0 } a ? a : "Z" : "", S(r, "CoordSys"), Yes(r, "MultiLevel"));
                if (hasAxis && !SdbEdits.DiaphragmAxes.Contains(axis, StringComparer.OrdinalIgnoreCase)) { no($"{what} {name} about axis {axis}"); continue; }
                if (Yes(r, "SemiRigid")) { no($"{what} {name}, semi-rigid: no save shows where its record keeps that"); continue; }
                var on = dofs.Length == 0 ? new bool[6] : [.. dofs.Select(d => Yes(r, d))];
                var tolerance = kind == "Weld" && S(r, "Tolerance").Length > 0 ? D(r, "Tolerance") : 0;
                // One the file has under another kind is that one changed, its joints staying in it.
                var change = old is not null || In(was, name);
                if (!change) owned.Add(("Name", name));
                var says = $"{what} {name}{(axis is "" or "Z" ? "" : " about " + axis)}{(system is "" or "GLOBAL" ? "" : " in " + system)}{(levels ? ", one for each level" : "")}";
                step(change ? says + " changed" : "add " + says, e =>
                {
                    if (change || number > 2) e.SetConstraint(name, kind, axis, system, on, levels, tolerance);
                    else if (kind == "Body") e.AddBody(name, on, system);
                    else e.AddDiaphragm(name, axis, system, levels);
                });
            }
            foreach (var (name, r) in had.Where(kv => !has.ContainsKey(kv.Key)))
            {
                handled(table, r);
                if (In(now, name)) continue;
                owned.Add(("Constraint", name));
                delete($"delete {what} {name}", e => e.DeleteConstraint(name));
            }
        }
    }
}
