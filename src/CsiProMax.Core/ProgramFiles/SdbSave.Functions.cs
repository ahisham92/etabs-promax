namespace CsiProMax.ProgramFiles;

public static partial class SdbSave
{
    /// <summary>The Engine's code spectra and generated histories as SAP2000 exports them: one row a function with its values
    /// alone (SapFunctionRecords.AsSaved; Q2, 2026-12-23). The Engine keeps the curve's points beside the values, for its
    /// graph and for the other programs; SAP2000 works them out again. A function the Engine left as the file has it stays.
    /// A value the Engine's row does not name is the file's own, and on reading back so is a column SAP2000 leaves out.</summary>
    static void CodedFunctionsAsExported(Dictionary<string, List<Dictionary<string, string>>> file, Dictionary<string, List<Dictionary<string, string>>> engine, bool readBack)
    {
        foreach (var table in engine.Keys.ToList())
        {
            if (SapFunctionRecords.Of(table) is not { } shape) continue;
            var fileRows = (file.GetValueOrDefault(table) ?? []).ToLookup(r => S(r, "Name"), StringComparer.Ordinal);
            engine[table] = [.. engine[table].GroupBy(r => S(r, "Name"), StringComparer.Ordinal).SelectMany(g =>
            {
                var rows = g.ToList();
                var had = fileRows[g.Key].ToList();
                if (had.Count == rows.Count && had.Zip(rows).All(p => Row(p.First) == Row(p.Second))) return rows;
                var one = SapFunctionRecords.AsSaved(shape, rows[0]);
                if (had.Count > 0)
                {
                    foreach (var (k, v) in had[0]) if (shape.Places.Any(p => p.Column.Equals(k, StringComparison.OrdinalIgnoreCase)) || k == "FuncDamp") one.TryAdd(k, v);
                    if (readBack) foreach (var k in one.Keys.Where(k => !had[0].ContainsKey(k)).ToList()) one.Remove(k);
                }
                if (!shape.HasPoints) return [one];
                foreach (var k in new[] { "Time", "Value" }) if (rows[0].TryGetValue(k, out var v)) one[k] = v;
                return [one, .. rows.Skip(1)];
            })];
        }
    }
}
