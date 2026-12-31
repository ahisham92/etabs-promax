namespace CsiProMax.ProgramFiles;

/// <summary>A joint's added mass, local axes, merge number and joint pattern values, from the Engine's tables into the .SDB
/// (SdbEdits.JointAssigns; Ahmed 2026-12-23).</summary>
public static partial class SdbSave
{
    /// <summary>These tables with only what says something: no row for axes not turned, a merge number of 0 or a mass of nothing (SAP2000's
    /// table lists every joint's 0, its export none), and no field left at No.</summary>
    static void PlainJointAssigns(Dictionary<string, List<Dictionary<string, string>>> t)
    {
        static double Of(Dictionary<string, string> r, string k) => S(r, k).Length > 0 ? D(r, k) : 0; // a field left out is 0
        void Each(string table, string[] numbers, Func<Dictionary<string, string>, bool> also)
        {
            if (!t.TryGetValue(table, out var rows)) return;
            var kept = rows.Where(r => numbers.Any(k => Of(r, k) != 0) || also(r)).Select(r =>
            {
                var c = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Joint"] = S(r, "Joint") };
                foreach (var k in numbers) c[k] = N(Of(r, k));
                if (table is SdbEdits.MassTable or SdbEdits.MassByWeightTable) c["CoordSys"] = S(r, "CoordSys") switch { "" => "GLOBAL", "Local" => SdbEdits.MassLocal, var system => system };
                foreach (var (k, v) in r) if (!c.ContainsKey(k) && k != "GUID" && v.Length > 0 && !v.Equals("No", StringComparison.OrdinalIgnoreCase)) c[k] = v;
                return c;
            }).ToList();
            if (kept.Count > 0) t[table] = kept; else t.Remove(table);
        }
        // A panel zone by the fields its choice uses, with SAP2000's own choices where the row has none.
        if (t.TryGetValue(SdbEdits.PanelZoneTable, out var zones))
            t[SdbEdits.PanelZoneTable] = zones.Select(r =>
            {
                string Or(string k, string own) => S(r, k).Length > 0 ? S(r, k) : own;
                var c = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    { ["Joint"] = S(r, "Joint"), ["PZFrom"] = Or("PZFrom", "Elastic"), ["PZConnect"] = Or("PZConnect", "Beams to Other Objects"), ["AxesFrom"] = Or("AxesFrom", "Column") };
                if (c["PZFrom"].Equals("Elastic", StringComparison.OrdinalIgnoreCase)) { if (Of(r, "DoublerPl") is var plate and not 0) c["DoublerPl"] = N(plate); }
                else if (c["PZFrom"].Equals("User", StringComparison.OrdinalIgnoreCase)) (c["MajorStiff"], c["MinorStiff"]) = (N(Of(r, "MajorStiff")), N(Of(r, "MinorStiff")));
                else c["PZLink"] = S(r, "PZLink");
                if (!c["AxesFrom"].Equals("Column", StringComparison.OrdinalIgnoreCase)) c["PZAxesAngle"] = N(Of(r, "PZAxesAngle"));
                return c;
            }).ToList();
        Each(SdbEdits.JointAxesTable, ["AngleA", "AngleB", "AngleC"], r => Yes(r, "AdvanceAxes"));
        Each(SdbEdits.MergeTable, ["MergeNumber"], _ => false);
        Each(SdbEdits.MassTable, SdbEdits.MassFields(false), _ => false);
        Each(SdbEdits.MassByWeightTable, SdbEdits.MassFields(true), _ => false);
    }

    /// <summary>A joint's rows that changed: its row now, null for one taken off. A joint deleted in the same save loses them first.</summary>
    static List<(string Joint, Dictionary<string, string>? Row)> JointChanges(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        string table, Action<string, Dictionary<string, string>> Handled)
    {
        Dictionary<string, Dictionary<string, string>> By(Dictionary<string, List<Dictionary<string, string>>> t)
        {
            var d = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            foreach (var r in t.GetValueOrDefault(table) ?? []) { Handled(table, r); d[S(r, "Joint")] = r; }
            return d;
        }
        var (a, b) = (By(was), By(now));
        return [.. a.Keys.Where(j => !b.ContainsKey(j)).Select(j => (j, (Dictionary<string, string>?)null)),
            .. b.Where(kv => !a.TryGetValue(kv.Key, out var old) || Row(old) != Row(kv.Value)).Select(kv => (kv.Key, (Dictionary<string, string>?)kv.Value))];
    }

    static void JointAssignSteps(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        Action<string, Action<SdbEdits>> Do, Action<string> No, Action<string, Dictionary<string, string>> Handled)
    {
        List<(string Joint, Dictionary<string, string>? Row)> Changes(string table) => JointChanges(was, now, table, Handled);
        // Both kinds of mass share a list, one record a joint: what is taken off goes first.
        var masses = new[] { SdbEdits.MassTable, SdbEdits.MassByWeightTable }.SelectMany(t => Changes(t).Select(c => (Weight: t == SdbEdits.MassByWeightTable, c.Joint, c.Row))).OrderBy(c => c.Row is not null).ToList();
        foreach (var (weight, joint, r) in masses)
        {
            var what = $"joint {joint}: added mass{(weight ? " by weight" : "")}";
            if (r is null) { Do($"{what} taken off", e => e.SetJointMass(joint, weight, false, null)); continue; }
            var local = S(r, "CoordSys").Equals("Local", StringComparison.OrdinalIgnoreCase) || S(r, "CoordSys").Equals(SdbEdits.MassLocal, StringComparison.OrdinalIgnoreCase);
            if (!local && !S(r, "CoordSys").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) { No($"{what} in coordinate system {S(r, "CoordSys")}"); continue; }
            if (Yes(r, "AutoBridge") || S(r, "BridgeObj") is not ("" or "None")) { No($"{what} of bridge object {S(r, "BridgeObj")}"); continue; }
            var six = SdbEdits.MassFields(weight).Select(k => D(r, k)).ToArray();
            Do($"{what} {string.Join(" ", six.Select(N))}", e => e.SetJointMass(joint, weight, local, six));
        }
        // Uncoupled and coupled springs share a list the same way.
        var springs = new[] { SdbEdits.SpringTable, SdbEdits.CoupledSpringTable }.SelectMany(Changes).OrderBy(c => c.Row is not null).ToList();
        foreach (var (joint, r) in springs)
        {
            if (r is null) { if (!springs.Exists(c => c.Joint == joint && c.Row is not null)) Do($"joint {joint}: springs taken off", e => e.SetJointSprings(joint, false, null)); continue; }
            var local = S(r, "CoordSys").Equals("Local", StringComparison.OrdinalIgnoreCase);
            if (!local && S(r, "CoordSys") is { Length: > 0 } system && !system.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) { No($"joint {joint}: springs in coordinate system {system}"); continue; }
            var all = SdbEdits.SpringFields.Select(k => S(r, k).Length == 0 ? 0 : D(r, k)).ToArray();
            Do($"joint {joint}: springs {string.Join(" ", SdbEdits.SpringFields.Zip(all).Where(x => x.Second != 0).Select(x => $"{x.First} {N(x.Second)}"))}", e => e.SetJointSprings(joint, local, all));
        }
        foreach (var (joint, r) in Changes(SdbEdits.JointAxesTable))
        {
            if (r is not null && Yes(r, "AdvanceAxes")) { No($"joint {joint}: advanced local axes"); continue; }
            var (a, b, c) = r is null ? (0, 0, 0) : (D(r, "AngleA"), D(r, "AngleB"), D(r, "AngleC"));
            Do($"joint {joint}: local axes at {N(a)}, {N(b)}, {N(c)} degrees", e => e.SetJointAxes(joint, a, b, c));
        }
        foreach (var (joint, r) in Changes(SdbEdits.MergeTable))
        {
            var number = r is null ? 0 : D(r, "MergeNumber");
            if (number != Math.Floor(number) || Math.Abs(number) > int.MaxValue) { No($"joint {joint}: merge number {N(number)}"); continue; }
            Do($"joint {joint}: merge number {N(number)}", e => e.SetMergeNumber(joint, (int)number));
        }
    }

    /// <summary>Panel zones, once the link properties they may name are there.</summary>
    static void PanelZoneSteps(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        Action<string, Action<SdbEdits>> Do, Action<string> No, Action<string, Dictionary<string, string>> Handled)
    {
        foreach (var (joint, r) in JointChanges(was, now, SdbEdits.PanelZoneTable, Handled))
        {
            if (r is null) { Do($"joint {joint}: panel zone taken off", e => e.DeletePanelZone(joint)); continue; }
            bool Says(string k, string v) => S(r, k).Equals(v, StringComparison.OrdinalIgnoreCase);
            double Of(string k) => S(r, k).Length > 0 ? D(r, k) : 0;
            var (springs, link, braces, own) = (Says("PZFrom", "User"), Says("PZFrom", "Link"), Says("PZConnect", "Braces to Other Objects"), Says("AxesFrom", "User"));
            if (!springs && !link && !Says("PZFrom", "Elastic")) { No($"joint {joint}: a panel zone from {S(r, "PZFrom")}"); continue; }
            if (link && S(r, "PZLink").Length == 0) { No($"joint {joint}: a panel zone from a link property with none named"); continue; }
            if (!own && !Says("AxesFrom", "Column")) { No($"joint {joint}: a panel zone whose axes are from {S(r, "AxesFrom")}"); continue; }
            if (!braces && !Says("PZConnect", "Beams to Other Objects")) { No($"joint {joint}: a panel zone that connects {S(r, "PZConnect")}"); continue; }
            // Q4p: SAP2000 put the axes of one that connects beams back to the column's without a word.
            if (own && !braces) { No($"joint {joint}: a panel zone that connects beams with axes of its own, which SAP2000 26.3 itself puts back to the column's"); continue; }
            var zone = new SdbEdits.PanelZone(link ? S(r, "PZLink") : null, springs ? (Of("MajorStiff"), Of("MinorStiff")) : null, Of("DoublerPl"), braces, own ? Of("PZAxesAngle") : null);
            Do($"joint {joint}: panel zone {(link ? $"from link property {zone.Link}" : springs ? $"of stiffness {N(Of("MajorStiff"))} and {N(Of("MinorStiff"))}" : zone.Doubler == 0 ? "from the column" : $"from the column and a {N(zone.Doubler)} doubler plate")}", e => e.SetPanelZone(joint, zone));
        }
    }

    /// <summary>A joint has a row for each joint pattern it has a value of.</summary>
    static void PatternValueSteps(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        Action<string, Action<SdbEdits>> Do, Action<string, Dictionary<string, string>> Handled)
    {
        const string table = SdbEdits.PatternValueTable;
        Dictionary<(string, string), double> By(Dictionary<string, List<Dictionary<string, string>>> t)
        {
            var d = new Dictionary<(string, string), double>();
            foreach (var r in t.GetValueOrDefault(table) ?? []) { Handled(table, r); d[(S(r, "Joint"), S(r, "Pattern"))] = D(r, "Value"); }
            return d;
        }
        var (a, b) = (By(was), By(now));
        foreach (var (joint, pattern) in a.Keys.Where(k => !b.ContainsKey(k))) Do($"joint {joint}: value of joint pattern {pattern} taken off", e => e.SetPatternValue(joint, pattern, null));
        foreach (var ((joint, pattern), value) in b)
            if (!a.TryGetValue((joint, pattern), out var old) || Value(N(old)) != Value(N(value))) Do($"joint {joint}: {N(value)} in joint pattern {pattern}", e => e.SetPatternValue(joint, pattern, value));
    }
}
