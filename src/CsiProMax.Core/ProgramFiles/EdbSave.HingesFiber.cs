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
        double? length = null;
        var (absolute, section) = (false, false);
        if (dof == 12)
        {
            if (new[] { "FiberOpt", "LengthType", "SSAbsLen", "SSRelLen", "Coord3" }.FirstOrDefault(k => V(k).Length > 0) is { } k12) { why = $"{k12} on a P-M3 fiber hinge (its table has none)"; return null; }
        }
        else
        {
            var opt = V("FiberOpt");
            section = DefaultFibers(opt);
            if (!section && !UserFibers(opt)) { why = $"fiber option {(opt.Length == 0 ? "not said" : opt)} (the form has User Defined and Default From Frame Section)"; return null; }
            absolute = V("LengthType").Equals("Absolute", StringComparison.OrdinalIgnoreCase);
            if (!absolute && !V("LengthType").Equals("Relative", StringComparison.OrdinalIgnoreCase)) { why = $"hinge length type {V("LengthType")} (Relative or Absolute)"; return null; }
            if (!E2kText.TryNumber(V(absolute ? "SSAbsLen" : "SSRelLen"), out var l) || !(l > 0)) { why = $"{(absolute ? "SSAbsLen" : "SSRelLen")}, the hinge length, not given as a number above 0"; return null; }
            length = l;
            // The fibers of the frame's own section: the hinge has none to give.
            if (section)
            {
                if (new[] { "Area", "Coord2", "Coord3", "Material" }.FirstOrDefault(k => V(k).Length > 0) is { } own2) { why = $"{own2} on a hinge that takes its fibers from the frame section"; return null; }
                return new EdbEdits.FiberHinge(dof, length, [], absolute, true);
            }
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
        return new EdbEdits.FiberHinge(dof, length, fibers.OrderBy(f => f.At).Select(f => f.Fiber).ToList(), absolute);
    }

    static bool UserFibers(string v) => v.Equals("User", StringComparison.OrdinalIgnoreCase) || v.Equals("User Defined", StringComparison.OrdinalIgnoreCase);
    static bool DefaultFibers(string v) => v.Equals("Default", StringComparison.OrdinalIgnoreCase) || v.Equals("Default From Frame Section", StringComparison.OrdinalIgnoreCase);

    /// <summary>A fiber's SSCurve that ETABS 23.2 keeps as no curve of its own: blank, or SSC1 (I02, K02).</summary>
    static bool DefaultCurve(string? v) => (v ?? "").Trim() is var t && (t.Length == 0 || t.Equals("SSC1", StringComparison.OrdinalIgnoreCase));

    static IEnumerable<string> FiberHingeNames(StructuralModel m) => FiberHingeTables.Keys.SelectMany(t => m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0);

    /// <summary>The fiber hinges a save writes from their rows: names only the Engine's model has rows of, that parse.</summary>
    static HashSet<string> RowFiberHinges(StructuralModel before, StructuralModel target)
    {
        var had = FiberHingeNames(before).ToHashSet(StringComparer.Ordinal);
        return FiberHingeNames(target).Where(n => !had.Contains(n) || HingeChanged(before, target, FiberHingeTables.Keys, n)).Distinct().Where(n => FiberHingeFromRows(target, n, out _) is not null).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The P-M3 fiber hinges the file has, for the plan of what the Engine changed of them (GeneratedHinges).</summary>
    static void TakeMadeHinges(StructuralModel before, StructuralModel target, ProgramModel own)
    {
        if (target.GeneratedHinges?.Exists(h => h.User) == true) before.GeneratedHinges = FiberHingesOf(own);
    }

    static List<GeneratedHinge> FiberHingesOf(ProgramModel file) => [.. (file.Section(6).Items?.ElementAtOrDefault(11)?.Items ?? []).Where(EdbEdits.OwnFibers)
        .Select(h => new GeneratedHinge(h.Field("Name")!.Text!, "", "", "", "", 0, 0, [.. h.Field("FiberHinge")!.Field("Fibers")!.Items!.Select(f =>
            new GeneratedFiber(f.Field("Area")!.Double, f.Field("Coord2")!.Double, EdbEdits.MaterialNameAt(file, f.Field("Material")!.Number) ?? "?", 0))]) { User = !EdbEdits.GeneratedHinge(h) })];

    static bool SameFibers(GeneratedHinge a, GeneratedHinge b) => a.Fibers.Count == b.Fibers.Count && a.Fibers.Zip(b.Fibers).All(x => x.First.Material == x.Second.Material
        && Math.Abs(x.First.Area - x.Second.Area) <= 1e-9 * Math.Abs(x.Second.Area) && Math.Abs(x.First.Coord2 - x.Second.Coord2) <= 1e-9 * Math.Max(1, Math.Abs(x.Second.Coord2)));

    /// <summary>What the Engine did to the user's fiber hinges, in ETABS's own way for each: Convert Auto To User Prop, a copy, another name,
    /// other fibers. A hinge is found in the file by its name, else by the last of its earlier ones the file has. Copies come first, while the
    /// hinge they are of has its name and fibers.</summary>
    static void UserHingePlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        if (was.GeneratedHinges is not { } old || now.GeneratedHinges is not { } all) return;
        var users = all.Where(h => h.User && !h.Deleted).ToList();
        var later = new List<Action>();
        foreach (var h in users)
        {
            var file = old.Find(x => x.Name == h.Name);
            if (file is null && h.CopyOf?.LastOrDefault(n => old.Exists(x => x.Name == n)) is { } from)
            {
                Do($"copy hinge {from} as {h.Name}", e => e.CopyFiberHinge(from, h.Name));
                file = old.Find(x => x.Name == from)!;
            }
            else
            {
                if (file is null && h.Names?.LastOrDefault(n => old.Exists(x => x.Name == n)) is { } earlier)
                {
                    file = old.Find(x => x.Name == earlier)!;
                    if (!file.User) later.Add(() => Do($"make hinge {earlier} the user's", e => e.ConvertHingeToUser(earlier)));
                    later.Add(() => Do($"rename hinge {earlier} to {h.Name}", e => e.RenameFiberHinge(earlier, h.Name)));
                }
                else if (file is { User: false }) later.Add(() => Do($"make hinge {h.Name} the user's", e => e.ConvertHingeToUser(h.Name)));
            }
            if (file is not null && !SameFibers(h, file)) later.Add(() => Do($"change the fibers of hinge {h.Name}", e => e.SetHingeFibers(h.Name, [.. h.Fibers.Select(f => (f.Material, f.Area, f.Coord2))])));
        }
        foreach (var h in all.Where(h => h.Deleted && !users.Exists(x => x.Name == h.Name)))
            if (((string[])[.. h.Names ?? [], h.Name]).LastOrDefault(n => old.Exists(x => x.Name == n)) is { } gone) later.Add(() => Do($"delete hinge {gone}", e => e.DeleteFiberHinge(gone)));
        foreach (var step in later) step();
    }

    static IEnumerable<string> UserHingeDifferences(StructuralModel before, StructuralModel target, Lazy<ProgramModel> opened)
    {
        if (before.GeneratedHinges is null || target.GeneratedHinges is not { } all) yield break;
        var file = FiberHingesOf(opened.Value);
        foreach (var h in all.Where(h => h.Deleted && file.Exists(x => x.Name == h.Name) && !all.Exists(x => x.Name == h.Name && !x.Deleted))) yield return $"hinge {h.Name} is in the file still";
        foreach (var h in all.Where(h => h.User && !h.Deleted))
            if (file.Find(x => x.Name == h.Name) is not { User: true } its) yield return $"hinge {h.Name} is not the user's in the file";
            else if (!SameFibers(h, its)) yield return $"the fibers of hinge {h.Name} are not in the file";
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
            || a == "User" && UserFibers(b) || a == "Default" && DefaultFibers(b) || a.Length == 0 && DefaultCurve(b);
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
                    Head(row);
                }
                return row;
            }).ToList();
            var rows = target.DefinitionTables![table.Key].Where(r => r.GetValueOrDefault("Name") == name).ToList();
            // A length that does not apply, which the form shows beside the one that does, is not in the file.
            var other = rows.Any(r => (r.GetValueOrDefault("LengthType") ?? "").Equals("Absolute", StringComparison.OrdinalIgnoreCase)) ? "SSRelLen" : "SSAbsLen";
            rows = rows.Select(r => r.Where(kv => kv.Key != other).ToDictionary(kv => kv.Key, kv => kv.Value)).ToList();
            if (table.Value == 11 && rec.Field("FiberHinge")!.Items![0].Number == 1)
            {
                back = [Head(new() { ["Name"] = name })];
                rows = rows.Where(r => r.Any(kv => kv.Value.Length > 0 && kv.Key is not ("Name" or "GUID" or "FiberNum" or "SSCurve"))).ToList();
            }

            Dictionary<string, string> Head(Dictionary<string, string> row)
            {
                var n = rec.Field("Nonlinear")!.Items!;
                var absolute = n[11].Number == 0;
                row["FiberOpt"] = rec.Field("FiberHinge")!.Items![0].Number == 1 ? "Default" : "User";
                row["LengthType"] = absolute ? "Absolute" : "Relative";
                row[absolute ? "SSAbsLen" : "SSRelLen"] = N(n[10].Double);
                return row;
            }
            if (rows.Count != back.Count) { yield return $"hinge definition {name}: {back.Count} fibers in the file, {rows.Count} rows in the Engine"; continue; }
            foreach (var row in rows)
                if (!back.Any(b => row.All(kv => kv.Value.Length == 0 || kv.Key.Equals("GUID", StringComparison.OrdinalIgnoreCase) || b.TryGetValue(kv.Key, out var v) && Same(v, kv.Value))))
                    yield return $"hinge definition {name}: the row {string.Join(", ", row.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID").Select(kv => kv.Key + "=" + kv.Value))} is not in the file";
        }
    }
}
