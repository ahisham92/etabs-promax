using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Nonlinear links in the .EDB (batch I, 2026-12-05). The Engine keeps a link's nonlinear values only in the form's rows
/// (EtabsLinkTables) and its text lines say the type, directions and effective stiffness; ETABS keeps them all in the
/// link record. So a new gap, hook, plastic (Wen), rubber or friction isolator or multilinear elastic link is written from
/// its rows (EdbEdits.AddNonlinearLink), and the written record, read back as rows, must hold every value the Engine's give.
/// </summary>
public static partial class EdbSave
{
    static readonly string[] LinkDirections = ["U1", "U2", "U3", "R1", "R2", "R3"];

    /// <summary>The values each type's direction rows carry, in the order AddNonlinearLink takes them.</summary>
    static readonly Dictionary<int, string[]> LinkValueKeys = new()
    {
        [2] = ["TransC", "TransCExp"], [3] = ["TransOpen"], [4] = ["TransOpen"], [5] = ["TransYield", "TransRatio", "TransExp"], [6] = ["TransYield", "TransRatio"],
        [7] = ["Slow", "Fast", "Rate", "Radius"], [8] = [],
    };

    static readonly string[] DamperLengthKeys = ["FLDamper", "FLDLength", "FDLModulus", "FDLArea"];

    /// <summary>A link the Engine holds as rows of one nonlinear type's table: what AddNonlinearLink takes, or why not.</summary>
    public static (int Type, EdbEdits.LinkCommon Common, List<EdbEdits.LinkDirection> Dirs)? LinkFromRows(StructuralModel m, string name, out string? why)
    {
        why = null;
        var found = EdbEdits.NonlinearLinkTypes.Select(t => (t.Value, Rows: m.DefinitionTables?.GetValueOrDefault(EtabsLinkTables.Prefix + t.Key)?.Where(r => r.GetValueOrDefault("Name") == name).ToList() ?? []))
            .Where(t => t.Rows.Count > 0).ToList();
        if (found.Count != 1) { why = found.Count == 0 ? "no rows of a type the writer knows (gap, hook, plastic Wen, rubber or friction isolator, multilinear elastic)" : "rows in more than one type's table"; return null; }
        var (type, rows) = found[0];
        string[] common = ["Name", "Direction", "Fixed", "TransKE", "TransCE", "TransK", "DJ", "Mass", "Weight", "RotInert1", "RotInert2", "RotInert3", "DefLength", "DefArea",
            "PDM2I", "PDM2J", "PDM3I", "PDM3J", "StiffLOpt", "StiffDOpt", "StiffDFact", "GUID", "Notes", "TransPoint"];
        var known = common.Concat(LinkValueKeys[type]).Concat(type == 8 ? ["Displ", "Force"] : type == 7 ? ["TransC"] : type == 2 ? DamperLengthKeys : []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        static bool Blank(Dictionary<string, string> r, string k) => (r.GetValueOrDefault(k) ?? "").Length == 0;
        static double? Num(Dictionary<string, string> r, string k) => E2kText.TryNumber(r.GetValueOrDefault(k) ?? "", out var x) ? x : null;
        bool ZeroOrBlank(Dictionary<string, string> r, string k) => Blank(r, k) || Num(r, k) == 0;
        foreach (var r in rows)
            if (r.FirstOrDefault(kv => kv.Value.Length > 0 && !known.Contains(kv.Key)) is { Key: { } extra }) { why = $"a value the writer does not know yet ({extra})"; return null; }
        var first = rows[0];
        if (new[] { "RotInert1", "RotInert2", "RotInert3", "PDM3I", "PDM3J" }.Any(k => !ZeroOrBlank(first, k))
            || !(Blank(first, "StiffLOpt") || first["StiffLOpt"] == "Effective from Zero") || !(Blank(first, "StiffDOpt") || first["StiffDOpt"] == "Initial")
            || !(Blank(first, "StiffDFact") || Num(first, "StiffDFact") == 1))
        { why = "rotational inertia, P-Delta M3 or stiffness options other than ETABS's defaults"; return null; }
        var c = new EdbEdits.LinkCommon(first.GetValueOrDefault("Notes") ?? "", Num(first, "Mass") ?? 0, Num(first, "Weight") ?? 0, Num(first, "PDM2I") ?? 0, Num(first, "PDM2J") ?? 0,
            Num(first, "DefLength") ?? double.NaN, Num(first, "DefArea") ?? double.NaN);
        var dirs = new List<EdbEdits.LinkDirection>();
        foreach (var g in rows.GroupBy(r => r.GetValueOrDefault("Direction") ?? ""))
        {
            var dof = Array.FindIndex(LinkDirections, d => d.Equals(g.Key, StringComparison.OrdinalIgnoreCase));
            var r = g.First();
            if (dof is < 0 or > 2) { why = $"direction {g.Key} (the proven ones are U1 to U3)"; return null; }
            if (!(Blank(r, "Fixed") || r["Fixed"].Equals("No", StringComparison.OrdinalIgnoreCase)) || !ZeroOrBlank(r, "DJ") || type == 7 && !ZeroOrBlank(r, "TransC"))
            { why = $"{g.Key} fixed, with a shear distance or friction damping"; return null; }
            var keys = LinkValueKeys[type];
            var k = Num(r, "TransK");
            var values = keys.Select(x => Num(r, x)).ToList();
            if (k is null && values.Any(v => v is not null) || k is not null && values.Any(v => v is null) && !(type == 7 && dof == 0 && values.All(v => v is null)))
            { why = $"{g.Key}: a nonlinear stiffness without the type's values"; return null; }
            var points = type == 8 ? g.Select(p => (Num(p, "Displ"), Num(p, "Force"))).ToList() : [];
            if (points.Any(p => p.Item1 is null || p.Item2 is null)) { why = $"{g.Key}: a point without its deformation and force"; return null; }
            var given = k is null ? [] : values.Where(v => v is not null).Select(v => v!.Value).ToList();
            // A damper's fixed length damper (FLDamper, its length, extender modulus and area) is the link's own: ETABS's
            // defaults when it is off (I11: 2000 mm, 200000 MPa, 650 mm²), so it goes with each nonlinear direction.
            if (type == 2 && k is not null)
            {
                var on = (r.GetValueOrDefault("FLDamper") ?? first.GetValueOrDefault("FLDamper") ?? "No").Equals("Yes", StringComparison.OrdinalIgnoreCase);
                double Fl(string key, double off) => Num(r, key) ?? Num(first, key) ?? (on ? double.NaN : off);
                given.AddRange([on ? 2 : 1, Fl("FLDLength", 2000), Fl("FDLModulus", 200000), Fl("FDLArea", 650)]);
                if (given.Any(double.IsNaN)) { why = $"{g.Key}: a fixed length damper without its length, modulus and area"; return null; }
            }
            dirs.Add(new(dof, Num(r, "TransKE") ?? 0, Num(r, "TransCE") ?? 0, k, given,
                points.Select(p => (p.Item1!.Value, p.Item2!.Value)).ToList()));
        }
        return (type, c, dirs);
    }

    /// <summary>The links a save writes from their rows: new in the Engine's model, of a nonlinear type, rows that parse.</summary>
    static HashSet<string> RowLinks(StructuralModel before, StructuralModel target)
    {
        var had = PropertyDefs.Links(before).Select(l => l.Name).ToHashSet(StringComparer.Ordinal);
        var names = EdbEdits.NonlinearLinkTypes.Keys.SelectMany(t => target.DefinitionTables?.GetValueOrDefault(EtabsLinkTables.Prefix + t) ?? [])
            .Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0 && !had.Contains(n) && PropertyDefs.Links(target).Any(l => l.Name == n)).Distinct();
        return names.Where(n => LinkFromRows(target, n, out _) is not null).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The written link record read back as its form's rows (the inverse of AddNonlinearLink), for the proof.</summary>
    static List<Dictionary<string, string>>? LinkRowsOf(ProgramModel file, string name, int type)
    {
        var rec = file.Section(2).Field("Links")?.Items?.FirstOrDefault(l => l.Field("Name")?.Text == name);
        if (rec?.Items is not { } f || f[3].Number != type) return null;
        static string N(double d) => E2kText.Number(d);
        var rows = new List<Dictionary<string, string>>();
        var p = f[15].Items!;
        for (var d = 0; d < 6; d++)
        {
            if (f[17].Items![d].Number == 0) continue;
            // Fixed, shear distance and friction damping are the linear link's own (0, AddNonlinearLink takes no other).
            var r = new Dictionary<string, string> { ["Name"] = name, ["Direction"] = LinkDirections[d], ["Fixed"] = "No", ["DJ"] = "0", ["TransKE"] = N(f[9].Items![d].Double), ["TransCE"] = N(f[10].Items![d].Double) };
            if (type == 7 && d == 0 && f[18].Items![d].Number != 0) r["TransC"] = "0";
            if (f[18].Items![d].Number != 0 && type == 2)
            {
                var on = p[12].Double == 2;
                r["FLDamper"] = on ? "Yes" : "No";
                if (on) (r["FLDLength"], r["FDLModulus"], r["FDLArea"]) = (N(p[13].Double), N(p[14].Double), N(p[15].Double));
            }
            if (f[18].Items![d].Number != 0 && type != 8)
            {
                r["TransK"] = N(f[11].Items![d].Double);
                var keys = LinkValueKeys[type];
                for (var v = 0; v < keys.Length; v++)
                    if (type is 2 or 3 or 4 or 5) r[keys[v]] = N(p[v * 6 + d].Double);
                    else if (d == 1) r[keys[v]] = N(p[v * 2].Double);
            }
            if (rows.Count == 0)
            {
                r["Notes"] = f[2].Text; r["Mass"] = N(f[4].Double); r["Weight"] = N(f[6].Double);
                r["PDM2I"] = N(f[16].Items![0].Double); r["PDM2J"] = N(f[16].Items![1].Double); r["DefLength"] = N(f[34].Double); r["DefArea"] = N(f[35].Double);
                foreach (var k in new[] { "RotInert1", "RotInert2", "RotInert3", "PDM3I", "PDM3J" }) r[k] = "0";
                (r["StiffLOpt"], r["StiffDOpt"], r["StiffDFact"]) = ("Effective from Zero", "Initial", "1");
            }
            if (type == 8)
                foreach (var pt in f[29].Items!.Where(x => x.Items is not null))
                    rows.Add(new Dictionary<string, string>(rows.Count == 0 ? r : new Dictionary<string, string> { ["Name"] = name, ["Direction"] = LinkDirections[d] })
                    { ["Displ"] = N(pt.Items![3].Double), ["Force"] = N(pt.Items[2].Double), ["TransPoint"] = (rows.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) });
            else rows.Add(r);
        }
        return rows;
    }

    /// <summary>What the written links read back as, against the Engine's rows: each row's values found in a row read back.</summary>
    static IEnumerable<string> LinkRowDifferences(StructuralModel target, ICollection<string> links, byte[] written)
    {
        if (links.Count == 0) yield break;
        var file = ProgramModel.Open(ProgramFile.Read(written));
        foreach (var name in links.Order(StringComparer.Ordinal))
        {
            var spec = LinkFromRows(target, name, out _)!.Value;
            var back = LinkRowsOf(file, name, spec.Type);
            var table = EtabsLinkTables.Prefix + EdbEdits.NonlinearLinkTypes.First(t => t.Value == spec.Type).Key;
            if (back is null) { yield return $"link property {name} is not in the file as its type"; continue; }
            foreach (var row in target.DefinitionTables![table].Where(r => r.GetValueOrDefault("Name") == name))
                if (!back.Any(b => row.All(kv => kv.Value.Length == 0 || kv.Key.Equals("GUID", StringComparison.OrdinalIgnoreCase)
                    || b.TryGetValue(kv.Key, out var v) && (v == kv.Value || E2kText.TryNumber(v, out var x) && E2kText.TryNumber(kv.Value, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y))))))
                    yield return $"link property {name}: the {table} row {string.Join(", ", row.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID").Select(kv => kv.Key + "=" + kv.Value))} is not in the file";
        }
    }
}
