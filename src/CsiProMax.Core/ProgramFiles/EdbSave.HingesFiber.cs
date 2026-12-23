using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Fiber hinge definitions in the .EDB (batch K, K02-hinges-interacting, 2026-12-05). A new one is written from the form's
/// rows (EdbEdits.AddFiberHinge) and the written record, read back as rows, must hold every value the Engine's give.
/// FiberNum is not in ETABS 23.2's editing header (K02 dropped it), so it only orders the fibers; a stress-strain curve
/// of a fiber's own (SSCurve) is refused, but for SSC1, which ETABS 23.2 took as its default and stored none (I02, K02).
/// </summary>
public static partial class EdbSave
{
    /// <summary>The fiber hinge tables and the degree of freedom K02 shows for each.</summary>
    public static readonly IReadOnlyDictionary<string, int> FiberHingeTables = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["Hinge Definitions - Fiber PM3"] = 12, ["Hinge Definitions - Fiber PM2M3"] = 11,
    };

    static readonly HashSet<string> FiberHingeKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Name", "GUID", "FiberNum", "Area", "Coord2", "Coord3", "Material", "SSCurve", "FiberOpt", "LengthType", "SSAbsLen", "SSRelLen",
    };

    /// <summary>A fiber hinge the Engine holds as rows: what AddFiberHinge takes, or why not.</summary>
    public static EdbEdits.FiberHinge? FiberHingeFromRows(StructuralModel m, string name, out string? why)
    {
        why = null;
        var found = FiberHingeTables.Select(t => (t.Key, Dof: t.Value, Rows: m.DefinitionTables?.GetValueOrDefault(t.Key)?.Where(r => r.GetValueOrDefault("Name") == name).ToList() ?? []))
            .Where(t => t.Rows.Count > 0).ToList();
        if (found.Count != 1) { why = found.Count == 0 ? "no rows of a fiber hinge table" : "rows in more than one fiber hinge table"; return null; }
        var (_, dof, rows) = found[0];
        foreach (var r in rows)
            if (r.FirstOrDefault(kv => kv.Value.Length > 0 && !FiberHingeKeys.Contains(kv.Key)) is { Key: { } extra }) { why = $"a value the writer does not know yet ({extra})"; return null; }
        string V(string k) => rows.Select(r => r.GetValueOrDefault(k) ?? "").FirstOrDefault(v => v.Length > 0) ?? "";
        // SSC1, the name the form shows for the material's own curve, ETABS 23.2 did not recognise and took as its default,
        // no curve of the fiber's own (I02 and K02: "Item SSC1 not recognized; default value assumed", read back blank):
        // it is written as that default (Ahmed 2026-12-06). Any other curve name is still refused: no save shows one taken.
        if (rows.FirstOrDefault(r => !DefaultCurve(r.GetValueOrDefault("SSCurve"))) is { } own) { why = $"a fiber's own stress-strain curve (SSCurve {own["SSCurve"]}; ETABS 23.2 took only SSC1, as its default, in I02 and K02)"; return null; }
        double? rel = null;
        if (dof == 12)
        {
            if (new[] { "FiberOpt", "LengthType", "SSAbsLen", "SSRelLen", "Coord3" }.FirstOrDefault(k => V(k).Length > 0) is { } k12) { why = $"{k12} on a P-M3 fiber hinge (its table has none)"; return null; }
        }
        else
        {
            var opt = V("FiberOpt");
            if (!(opt.Equals("User", StringComparison.OrdinalIgnoreCase) || opt.Equals("User Defined", StringComparison.OrdinalIgnoreCase))) { why = $"fiber option {(opt.Length == 0 ? "not said" : opt)} (K02 showed only user fibers)"; return null; }
            if (!V("LengthType").Equals("Relative", StringComparison.OrdinalIgnoreCase) || V("SSAbsLen").Length > 0) { why = "a hinge length that is not relative (K02 showed only a relative one)"; return null; }
            if (!E2kText.TryNumber(V("SSRelLen"), out var l)) { why = "the relative length not given"; return null; }
            rel = l;
        }
        var fibers = new List<(int At, (string, double, double, double) Fiber)>();
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            string G(string k) => r.GetValueOrDefault(k) ?? "";
            if (!E2kText.TryNumber(G("Area"), out var area) || !E2kText.TryNumber(G("Coord2"), out var c2) || G("Material").Length == 0) { why = $"fiber {i + 1} without its area, coordinate 2 or material"; return null; }
            var c3 = 0.0;
            if (dof == 11 && !E2kText.TryNumber(G("Coord3"), out c3)) { why = $"fiber {i + 1} without its coordinate 3"; return null; }
            var at = i + 1;
            if (G("FiberNum").Length > 0 && !int.TryParse(G("FiberNum"), out at)) { why = $"fiber number {G("FiberNum")}"; return null; }
            fibers.Add((at, (G("Material"), area, c2, c3)));
        }
        if (fibers.Select(f => f.At).Distinct().Count() != fibers.Count) { why = "two fibers with one number"; return null; }
        if (m.Materials.Count > 0 && fibers.Select(f => f.Fiber.Item1).FirstOrDefault(n => !m.Materials.Exists(x => x.Name == n)) is { } missing) { why = $"a fiber in material {missing}, which the model does not have"; return null; }
        return new EdbEdits.FiberHinge(dof, rel, fibers.OrderBy(f => f.At).Select(f => f.Fiber).ToList());
    }

    /// <summary>A fiber's SSCurve that ETABS 23.2 keeps as no curve of its own: blank, or SSC1 (I02, K02).</summary>
    static bool DefaultCurve(string? v) => (v ?? "").Trim() is var t && (t.Length == 0 || t.Equals("SSC1", StringComparison.OrdinalIgnoreCase));

    static IEnumerable<string> FiberHingeNames(StructuralModel m) => FiberHingeTables.Keys.SelectMany(t => m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0);

    /// <summary>The fiber hinges a save writes from their rows: names only the Engine's model has rows of, that parse.</summary>
    static HashSet<string> RowFiberHinges(StructuralModel before, StructuralModel target)
    {
        var had = FiberHingeNames(before).ToHashSet(StringComparer.Ordinal);
        return FiberHingeNames(target).Where(n => !had.Contains(n) || HingeChanged(before, target, FiberHingeTables.Keys, n)).Distinct().Where(n => FiberHingeFromRows(target, n, out _) is not null).ToHashSet(StringComparer.Ordinal);
    }

    static void FiberHingePlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var name in RowFiberHinges(was, now).Order(StringComparer.Ordinal))
        {
            var h = FiberHingeFromRows(now, name, out _)!;
            HingeStep(was, FiberHingeTables.Keys, name, "fiber hinge definition", Do, (e, name) => e.AddFiberHinge(name, h));
        }
    }

    /// <summary>The written fiber hinge read back as the form's rows (the record's own values), against the Engine's rows.</summary>
    static IEnumerable<string> FiberHingeRowDifferences(StructuralModel target, ICollection<string> hinges, Lazy<ProgramModel> opened)
    {
        if (hinges.Count == 0) yield break;
        var file = opened.Value;
        var list = file.Section(6).Items?.ElementAtOrDefault(11)?.Items ?? [];
        static string N(double x) => E2kText.Number(x);
        static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase) || E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y))
            || a == "User" && b.Equals("User Defined", StringComparison.OrdinalIgnoreCase) || a.Length == 0 && DefaultCurve(b);
        foreach (var name in hinges.Order(StringComparer.Ordinal))
        {
            var rec = list.FirstOrDefault(h => h.Field("Name")?.Text == name);
            var table = FiberHingeTables.First(t => target.DefinitionTables?.GetValueOrDefault(t.Key)?.Exists(r => r.GetValueOrDefault("Name") == name) == true);
            if (rec is null || rec.Items![2].Number != table.Value) { yield return $"hinge definition {name} is not in the file as {table.Key[20..]}"; continue; }
            var fibers = rec.Field("FiberHinge")?.Field("Fibers")?.Items ?? [];
            var back = fibers.Select((f, i) =>
            {
                var row = new Dictionary<string, string>
                {
                    ["Name"] = name, ["FiberNum"] = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), ["SSCurve"] = "",
                    ["Material"] = EdbEdits.MaterialNameAt(file, f.Field("Material")!.Number) ?? "?",
                    ["Area"] = N(f.Field("Area")!.Double), ["Coord2"] = N(f.Field("Coord2")!.Double),
                };
                if (table.Value == 11)
                {
                    row["Coord3"] = N(f.Field("Coord3")!.Double);
                    (row["FiberOpt"], row["LengthType"], row["SSRelLen"]) = ("User", "Relative", N(rec.Field("Nonlinear")!.Items![10].Double));
                }
                return row;
            }).ToList();
            var rows = target.DefinitionTables![table.Key].Where(r => r.GetValueOrDefault("Name") == name).ToList();
            if (rows.Count != back.Count) { yield return $"hinge definition {name}: {back.Count} fibers in the file, {rows.Count} rows in the Engine"; continue; }
            foreach (var row in rows)
                if (!back.Any(b => row.All(kv => kv.Value.Length == 0 || kv.Key.Equals("GUID", StringComparison.OrdinalIgnoreCase) || b.TryGetValue(kv.Key, out var v) && Same(v, kv.Value))))
                    yield return $"hinge definition {name}: the row {string.Join(", ", row.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID").Select(kv => kv.Key + "=" + kv.Value))} is not in the file";
        }
    }
}
