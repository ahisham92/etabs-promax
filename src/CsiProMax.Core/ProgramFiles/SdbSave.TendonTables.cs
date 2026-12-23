namespace CsiProMax.ProgramFiles;

/// <summary>SAP2000's own tables of a tendon's and a cable's loads, material temperature and force limits. In the .SDB a tendon and a cable
/// are frames (TQ1 to TQ5 of SAPSAVES26, 2026-12-23): each load is the record a frame has, with the tendon's place in the list of frames. So the
/// writer takes these rows as the frame tables' and one step writes both; only the text has them in tables of their own, named by Tendon or Cable.</summary>
public static partial class SdbSave
{
    internal const string TendonForces = "TENDON LOADS - TENSION FORCE OR STRESS", ForceLimits = "FRAME TENSION AND COMPRESSION LIMITS";

    /// <summary>The ends of the names of the tables that a frame, a cable and a tendon each have.</summary>
    internal static readonly string[] FrameKinds = [" LOADS - GRAVITY", " LOADS - DISTRIBUTED", " LOADS - TEMPERATURE", " LOADS - STRAIN", " LOADS - DEFORMATION", " LOADS - TARGET FORCE", " MATERIAL TEMPERATURES",
        " TENSION AND COMPRESSION LIMITS", " ADDED MASS ASSIGNMENTS", " PROPERTY MODIFIERS"];

    /// <summary>The tables whose rows <see cref="TendonTablesAsExported"/> has given every field they have.</summary>
    static bool OwnColumns(string table) => table.ToUpperInvariant() is var t && (t is TendonForces or ForceLimits || FrameKinds.Any(end => t == "TENDON" + end || t == "CABLE" + end && end is not (" ADDED MASS ASSIGNMENTS" or " PROPERTY MODIFIERS")));

    /// <summary>Rows named by Tendon or Cable. An older Engine file has them named by Frame, with Tendon or Cable = Yes.</summary>
    static string ObjectOf(Dictionary<string, string> r, string key) => S(r, "Frame") is { Length: > 0 } f ? f : S(r, key);

    /// <summary>The tables with the rows of cables and tendons in the frame tables, named by Frame, as the file keeps them. A cable's modifiers and
    /// added mass keep their tables (their steps ask what the object is), named by Frame too.</summary>
    static Dictionary<string, List<Dictionary<string, string>>> AsFrames(Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        var t = new Dictionary<string, List<Dictionary<string, string>>>(tables, tables.Comparer);
        foreach (var kind in new[] { "Tendon", "Cable" })
            foreach (var end in FrameKinds)
            {
                var own = kind.ToUpperInvariant() + end;
                if (!t.TryGetValue(own, out var rows)) continue;
                var moved = rows.Select(r =>
                {
                    var x = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Frame"] = ObjectOf(r, kind) };
                    foreach (var (k, v) in r) if (k is not ("Frame" or "Cable" or "Tendon")) x[k] = v;
                    if (end == " LOADS - DISTRIBUTED")
                        foreach (var of in new[] { "FOverL", "MOverL" })
                            if (x.Remove(of, out var v)) { x["DistType"] = "RelDist"; x["RelDistA"] = "0"; x["RelDistB"] = "1"; x[of + "A"] = v; x[of + "B"] = v; }
                    return x;
                }).ToList();
                if (end is " ADDED MASS ASSIGNMENTS" or " PROPERTY MODIFIERS") { t[own] = moved; continue; }
                t.Remove(own);
                var frames = "FRAME" + end;
                t[frames] = [.. t.GetValueOrDefault(frames) ?? [], .. moved];
            }
        return t;
    }

    /// <summary>The Engine's rows of these tables as SAP2000 exports them: every field it always says, none that does not apply.</summary>
    static void TendonTablesAsExported(Dictionary<string, List<Dictionary<string, string>>> engine)
    {
        static void Fill(Dictionary<string, string> r, params (string Field, string Value)[] defaults) { foreach (var (f, v) in defaults) if (S(r, f).Length == 0) r[f] = v; }
        static void Drop(Dictionary<string, string> r, params string[] fields) { foreach (var f in fields) r.Remove(f); }
        static bool Bridge(Dictionary<string, string> r) => Yes(r, "AutoBridge");
        foreach (var kind in new[] { "Tendon", "Cable", "Frame" })
            foreach (var end in FrameKinds)
            {
                var table = kind.ToUpperInvariant() + end;
                if (kind == "Frame" && end != " TENSION AND COMPRESSION LIMITS" || !engine.TryGetValue(table, out var rows)) continue;
                var all = new List<Dictionary<string, string>>();
                foreach (var row in rows)
                {
                    var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [kind] = ObjectOf(row, kind) };
                    foreach (var (k, v) in row) if (k is not ("Frame" or "Cable" or "Tendon") && v.Length > 0) r[k] = v;
                    switch (end)
                    {
                        case " LOADS - GRAVITY": Fill(r, ("CoordSys", "GLOBAL"), ("MultiplierX", "0"), ("MultiplierY", "0"), ("MultiplierZ", "0")); break;
                        case " LOADS - DISTRIBUTED": Fill(r, ("CoordSys", "GLOBAL"), ("Type", "Force"), ("Dir", "Gravity")); break;
                        case " LOADS - TEMPERATURE": Fill(r, ("Type", "Temperature"), ("Temp", "0"), ("JtPattern", "None")); if (!Bridge(r)) Drop(r, "AutoBridge", "BridgeObj"); break;
                        case " LOADS - STRAIN": Fill(r, ("Component", "Strain11"), ("Strain", "0"), ("JtPattern", "None")); break;
                        // A tendon and a cable take a load along them only.
                        case " LOADS - DEFORMATION": Fill(r, ("IncludeU1", "Yes"), ("U1", "0")); Drop(r, [.. SdbEdits.DeformationNames.Skip(1).Where(k => S(r, k).Length == 0 || !Yes(r, "Include" + k)).SelectMany(k => new[] { k, "Include" + k })]); break;
                        case " LOADS - TARGET FORCE": Fill(r, ("IncludeP", "Yes"), ("P", "0"), ("RelLocP", "0.5")); Drop(r, [.. SdbEdits.TargetForceNames.Skip(1).Where(k => S(r, k).Length == 0 || !Yes(r, "Include" + k)).SelectMany(k => new[] { k, "Include" + k, "RelLoc" + k })]); break;
                        case " MATERIAL TEMPERATURES": Fill(r, ("Temp", "0"), ("JtPattern", "None")); break;
                        case " TENSION AND COMPRESSION LIMITS":
                            if (!Yes(r, "TensLimit") && !Yes(r, "CompLimit")) continue; // TQ2D: no limit, no row
                            Fill(r, ("TensLimit", "No"), ("CompLimit", "No"));
                            if (Yes(r, "TensLimit")) Fill(r, ("Tension", "0")); else Drop(r, "Tension");
                            if (Yes(r, "CompLimit")) Fill(r, ("Compression", "0")); else Drop(r, "Compression");
                            break;
                    }
                    all.Add(r);
                }
                if (all.Count > 0) engine[table] = all; else engine.Remove(table);
            }
        if (engine.TryGetValue(TendonForces, out var forces))
            engine[TendonForces] = [.. forces.Select(row =>
            {
                var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Tendon"] = ObjectOf(row, "Tendon") };
                foreach (var (k, v) in row) if (k is not ("Frame" or "Cable" or "Tendon") && v.Length > 0) r[k] = v;
                Fill(r, ("LoadType", "Force"));
                var stress = S(r, "LoadType").Equals("Stress", StringComparison.OrdinalIgnoreCase);
                Fill(r, (stress ? "Stress" : "Force", "0"), ("JackFrom", "I-End"), ("Curvature", "0"), ("Wobble", "0"), ("LossAnchor", "0"), ("LossEShort", "0"), ("LossCreep", "0"), ("LossShrink", "0"), ("LossSRelax", "0"), ("AutoBridge", "No"));
                Drop(r, stress ? "Force" : "Stress");
                return r;
            })];
    }

    /// <summary>The steps of the prestress of tendons and of the force limits of tendons and frames. A changed prestress goes off and on again.</summary>
    static void TendonForceSteps(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, HashSet<(string Key, string Name)> owned,
        Action<string, Action<SdbEdits>> step, Action<string> refuse, Action<string, Dictionary<string, string>> handled)
    {
        var (gone, added) = Diff(was.GetValueOrDefault(TendonForces) ?? [], now.GetValueOrDefault(TendonForces) ?? []);
        foreach (var r in gone)
        {
            handled(TendonForces, r);
            var name = S(r, "Tendon"); var p = S(r, "LoadPat");
            if (owned.Contains(("Tendon", name))) continue;
            var values = PrestressOf(r);
            if (values is null) refuse($"a prestress of tendon {name} taken off: {Row(r)}");
            else step($"tendon {name}: prestress in {p} taken off", e => e.DeleteTendonForce(name, p, values));
        }
        foreach (var r in added)
        {
            handled(TendonForces, r);
            var name = S(r, "Tendon"); var p = S(r, "LoadPat");
            if (PrestressOf(r) is not { } values) refuse($"a prestress on tendon {name}: {Row(r)}");
            else step($"tendon {name}: {(values.Stress ? "stress" : "force")} {N(values.Value)} in {p}, jacked from {S(r, "JackFrom")}", e => e.AddTendonForce(name, p, values));
        }
        Dictionary<string, Dictionary<string, string>> Limits(Dictionary<string, List<Dictionary<string, string>>> t)
        {
            var rows = t.GetValueOrDefault(ForceLimits) ?? [];
            foreach (var r in rows) handled(ForceLimits, r);
            return rows.GroupBy(r => S(r, "Frame"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
        }
        var (had, has) = (Limits(was), Limits(now));
        foreach (var name in had.Keys.Union(has.Keys))
        {
            var (a, b) = (had.GetValueOrDefault(name), has.GetValueOrDefault(name));
            if (a is not null && b is not null && Row(a) == Row(b) || b is null && (owned.Contains(("Frame", name)) || owned.Contains(("Tendon", name)))) continue;
            double? Of(string on, string value) => b is not null && Yes(b, on) ? D(b, value) : null;
            var (tension, compression) = (Of("TensLimit", "Tension"), Of("CompLimit", "Compression"));
            step($"{name}: {(tension is { } t ? $"tension limit {N(t)}" : "no tension limit")}, {(compression is { } c ? $"compression limit {N(c)}" : "no compression limit")}", e => e.SetForceLimits(name, tension, compression));
        }
    }

    static SdbEdits.Prestress? PrestressOf(Dictionary<string, string> r)
    {
        var jack = Array.FindIndex(SdbEdits.JackedFrom, w => w.Equals(S(r, "JackFrom").Replace("Both Ends", "Both"), StringComparison.OrdinalIgnoreCase));
        var stress = S(r, "LoadType").Equals("Stress", StringComparison.OrdinalIgnoreCase);
        if (jack < 1 || Yes(r, "AutoBridge") || !stress && !S(r, "LoadType").Equals("Force", StringComparison.OrdinalIgnoreCase)) return null;
        double Of(string k) => S(r, k).Length > 0 ? D(r, k) : 0;
        return new(stress, Of(stress ? "Stress" : "Force"), jack, [.. SdbEdits.PrestressLosses.Select(Of)]);
    }
}
