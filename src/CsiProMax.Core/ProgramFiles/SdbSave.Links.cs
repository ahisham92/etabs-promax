namespace CsiProMax.ProgramFiles;

/// <summary>The Engine's link properties as SAP2000 exports them (SC1a, SC1b, SC1k, 2026-12-23), so that they compare with the file's.</summary>
public static partial class SdbSave
{
    /// <summary>Each link's rows made again from what they say: a row holds only the fields its type and direction use, a multilinear direction's
    /// values are in its first row alone, and what the Engine left out is SAP2000's own. The fields a file's table did not have yet stay (a
    /// link made nonlinear beside linear ones lost its yield values here). A link that cannot be written keeps its rows, to be refused by name.</summary>
    static void LinksAsExported(Dictionary<string, List<Dictionary<string, string>>> file, Dictionary<string, List<Dictionary<string, string>>> engine)
    {
        const string general = "LINK PROPERTY DEFINITIONS 01 - GENERAL";
        if (engine.GetValueOrDefault(general) is not { Count: > 0 } links) return;
        var tables = SdbEdits.LinkTypes.Select(t => t.Table).Concat(SdbEdits.LinkHysteresisTables.Select(t => t.Table)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A link the Engine made has no colour, stiffness factor or DJ of its own: SAP2000 gives it those (z004, z005), and
        // a rubber isolator's TransCE and a damper's FLDamper when the rows leave them out (a link changed in place, P15b).
        foreach (var table in tables.Append(general))
            if (engine.TryGetValue(table, out var rows) && file.TryGetValue(table, out var fileLinks))
                foreach (var r in rows)
                    if (fileLinks.Find(x => S(x, "Link") == S(r, "Link") && S(x, "DOF") == S(r, "DOF")) is { } had)
                        foreach (var k in new[] { "GUID", "Color", "StiffDFact", "DJ", "TransCE", "FLDamper", "FLDLength", "FLDModulus", "FLDArea" })
                            if (!r.ContainsKey(k) && had.TryGetValue(k, out var v)) r[k] = v;
        for (var i = 0; i < links.Count; i++)
        {
            var (row, name) = (links[i], S(links[i], "Link"));
            var own = tables.Where(engine.ContainsKey).SelectMany(t => engine[t].Where(r => S(r, "Link") == name).Select(r => (Table: t, Row: r))).ToList();
            if (SdbEdits.LinkOf(row, [.. own.Select(x => x.Row)], 0).Shape is not { } shape || own.Select(x => x.Table).Where(t => !t.StartsWith(SdbEdits.LinkHysteresisPrefix, StringComparison.OrdinalIgnoreCase)).Distinct().Count() > 1) continue;
            var again = SdbEdits.LinkRows(name, shape, S(row, "Color")).Select(x => (x.Table, Row: x.Fields.ToDictionary(f => f.Field, f => f.Value, StringComparer.OrdinalIgnoreCase))).ToList();
            foreach (var k in new[] { "GUID", "Notes" }) if (row.TryGetValue(k, out var v)) again[0].Row[k] = v;
            if (S(row, "Color").Length == 0) again[0].Row.Remove("Color");
            // A damper made by table has no length, modulus and area in its rows (P1): none are put there.
            if (!own.Exists(x => S(x.Row, "FLDLength").Length > 0)) foreach (var (_, r) in again) foreach (var k in new[] { "FLDLength", "FLDModulus", "FLDArea" }) r.Remove(k);
            links[i] = again[0].Row;
            foreach (var table in own.Select(x => x.Table).Concat(again.Skip(1).Select(x => x.Table)).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            {
                if (!engine.TryGetValue(table, out var list)) engine[table] = list = [];
                var at = Math.Max(0, list.FindIndex(r => S(r, "Link") == name));
                list.RemoveAll(r => S(r, "Link") == name);
                list.InsertRange(Math.Min(at, list.Count), again.Skip(1).Where(x => x.Table.Equals(table, StringComparison.OrdinalIgnoreCase)).Select(x => x.Row));
            }
        }
    }
}
