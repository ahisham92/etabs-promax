using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// An area's non-uniform loads and wind pressure coefficients (Assign > Shell Loads): the forms work with the rows of the program's own
/// tables, the model keeps the loads as its text file does, AREALOAD ... TYPE "NONUNIF" and "WINDPRESS". The rows stayed beside the
/// loads before, so a save had no place for them and the form did not show the file's own (the sweep of every menu line, 2027-01-02).
/// </summary>
public static class SurfaceLoads
{
    public const string NonUniform = "Area Load Assignments - Non-uniform", WindPressure = "Area Load Assignments - Wind Pressure Coefficients";

    // The table's words, those the form shows, and the text file's.
    static readonly (string Table, string Form, string Text)[] Directions =
        [("Local-1", "Local-1", "1"), ("Local-2", "Local-2", "2"), ("Local-3", "Local-3", "3"), ("X", "Global-X", "X"), ("Y", "Global-Y", "Y"), ("Gravity", "Gravity", "GRAV"),
         ("X Projected", "Global-X Proj", "XPROJ"), ("Y Projected", "Global-Y Proj", "YPROJ"), ("Gravity Projected", "Gravity Proj", "GRAVPROJ")];
    static readonly (string Table, string Text)[] Restrictions = [("Use All Values", "All"), ("Zero Negative Values", "Zero Negative"), ("Zero Positive Values", "Zero Positive")];

    static bool Is(ObjectLoad l, string type) => E2kText.Value(l.Tokens, "TYPE") == type;
    static string TypeOf(string table) => table.Equals(NonUniform, StringComparison.OrdinalIgnoreCase) ? "NONUNIF" : "WINDPRESS";

    /// <summary>The rows the two forms show for an area, from its loads.</summary>
    public static Dictionary<string, List<Dictionary<string, string>>> Rows(StructuralModel m, AreaAssign a)
    {
        var tables = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in m.AreaLoads.Where(l => l.Object == a.Label && l.Story == a.Story))
        {
            string V(string key) => E2kText.Value(l.Tokens, key) ?? "";
            if (Is(l, "NONUNIF"))
                Add(NonUniform, new() { ["LoadPattern"] = l.Pattern, ["Dir"] = Directions.FirstOrDefault(d => d.Text == V("DIR")).Form ?? V("DIR"), ["A"] = V("A"), ["B"] = V("B"), ["C"] = V("C"), ["D"] = V("D"),
                    ["Restriction"] = Restrictions.FirstOrDefault(r => r.Text == V("RESTRICTION")).Table ?? Restrictions[0].Table });
            else if (Is(l, "WINDPRESS"))
                Add(WindPressure, new() { ["LoadPattern"] = l.Pattern, ["Dir"] = V("WINDWARD") == "YES" ? "Windward" : "Leeward", ["Cp"] = V("CP") });
        }
        return tables;
        void Add(string table, Dictionary<string, string> row) { if (tables.TryGetValue(table, out var rows)) rows.Add(row); else tables[table] = [row]; }
    }

    /// <summary>The rows a form gives an area take the place of its loads of that kind; a coefficient or a load of 0 is none.</summary>
    /// <param name="given">The tables the form gave: one given with no rows takes the loads off.</param>
    public static void Take(StructuralModel m, AreaAssign a, IEnumerable<string> given)
    {
        var asked = given.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var table in new[] { NonUniform, WindPressure })
        {
            if (!asked.Contains(table)) continue;
            List<Dictionary<string, string>>? rows = null;
            if (a.Tables?.Remove(table, out rows) == true && a.Tables.Count == 0) a.Tables = null;
            rows ??= [];
            var made = new List<AreaLoad>();
            foreach (var r in rows)
            {
                string V(string key) => r.GetValueOrDefault(key) ?? "";
                double N(string key) => V(key).Length == 0 ? 0 : E2kText.TryNumber(V(key), out var v) ? v : throw new ArgumentException($"{key} is a number, not '{V(key)}'.");
                var pattern = m.LoadPatterns.Find(p => p.Name.Equals(V("LoadPattern"), StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"There is no load pattern '{V("LoadPattern")}'.");
                var lc = E2kText.Quote(pattern.Name);
                if (table == NonUniform)
                {
                    var dir = Directions.FirstOrDefault(d => d.Table == V("Dir") || d.Form == V("Dir")).Text ?? (V("Dir").Length == 0 ? "GRAV" : throw new ArgumentException($"There is no direction '{V("Dir")}'."));
                    var restriction = V("Restriction").Length == 0 ? "All" : Restrictions.FirstOrDefault(x => x.Table == V("Restriction")).Text ?? throw new ArgumentException($"There is no restriction '{V("Restriction")}'.");
                    var v = new[] { "A", "B", "C", "D" }.Select(N).ToArray();
                    if (v.All(x => x == 0)) continue;
                    made.Add(new() { Tokens = ["TYPE", "\"NONUNIF\"", "DIR", E2kText.Quote(dir), "LC", lc, "A", E2kText.Number(v[0]), "B", E2kText.Number(v[1]), "C", E2kText.Number(v[2]), "D", E2kText.Number(v[3]), "RESTRICTION", E2kText.Quote(restriction)] });
                }
                else if (N("Cp") is var cp && cp != 0)
                {
                    if (!pattern.Type.Contains("wind", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"{pattern.Name} is not a wind load pattern.");
                    made.Add(new() { Tokens = ["TYPE", "\"WINDPRESS\"", "WINDWARD", V("Dir").StartsWith("Lee", StringComparison.OrdinalIgnoreCase) ? "\"NO\"" : "\"YES\"", "LC", lc, "CP", E2kText.Number(cp)] });
                }
            }
            m.AreaLoads.RemoveAll(l => l.Object == a.Label && l.Story == a.Story && Is(l, TypeOf(table)));
            foreach (var l in made) { l.Object = a.Label; l.Story = a.Story; m.AreaLoads.Add(l); }
        }
    }
}
