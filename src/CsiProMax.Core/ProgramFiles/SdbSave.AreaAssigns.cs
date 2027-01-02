using System.Globalization;

namespace CsiProMax.ProgramFiles;

public static partial class SdbSave
{
    /// <summary>Assign > Area's small kinds: added mass, material temperature, joint offset and thickness overwrites, automatic
    /// mesh, edge constraint and the rebar ratio for creep (the every-command run on P01 refused them all; Ahmed 2026-12-23).
    /// An area of more than four corners has a row for every four, so an area's rows are taken together.</summary>
    static void AreaAssignSteps(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, HashSet<(string Key, string Name)> owned,
        Action<string, Action<SdbEdits>> step, Action<string, Dictionary<string, string>> handled)
    {
        foreach (var (table, what, key) in SdbEdits.AreaAssignTables.Select(x => (x.Table, x.What, "Area")).Concat(SdbEdits.FrameAssignTables.Select(x => (x.Table, x.What, "Frame"))).Concat(SdbEdits.SolidAssignTables.Select(x => (x.Table, x.What, "Solid"))))
        {
            Dictionary<string, List<Dictionary<string, string>>> By(Dictionary<string, List<Dictionary<string, string>>> t)
            {
                var rows = t.GetValueOrDefault(table) ?? [];
                foreach (var r in rows) handled(table, r);
                return rows.GroupBy(r => S(r, key), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
            }
            void Set(SdbEdits e, string name, List<Dictionary<string, string>> rows) { if (key == "Area") e.SetAreaAssign(table, name, rows); else if (key == "Solid") e.SetSolidAssign(table, name, rows.FirstOrDefault()); else if (SdbEdits.FrameRowTables.Contains(table)) e.SetFrameRows(table, name, rows); else e.SetFrameAssign(table, name, rows.FirstOrDefault()); }
            var (had, has) = (By(was), By(now));
            foreach (var (area, rows) in has)
                if (!had.TryGetValue(area, out var old) || !old.Select(Row).SequenceEqual(rows.Select(Row)))
                    step($"{key.ToLowerInvariant()} {area}: {what} {string.Join(", ", rows.SelectMany(r => r).Where(kv => !kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0).Select(kv => kv.Key + " " + kv.Value))}", e => Set(e, area, rows));
            foreach (var area in had.Keys.Where(a => !has.ContainsKey(a) && !owned.Contains((key, a))))
                step($"{key.ToLowerInvariant()} {area}: {what} taken off", e => Set(e, area, []));
        }
    }

    /// <summary>The Engine's rows of those tables as SAP2000 26.3 exports them (Q1h to Q1o): the columns a row leaves out filled with
    /// what the record gets for them, those its kind does not use left out, and a row that says only "none" gone.</summary>
    static void AreaAssignsAsExported(Dictionary<string, List<Dictionary<string, string>>> engine)
    {
        Dictionary<string, int>? corners = null;
        int Corners(string area) => (corners ??= (engine.GetValueOrDefault("CONNECTIVITY - AREA") ?? []).GroupBy(r => S(r, "Area"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Count(kv => kv.Key.StartsWith("Joint", StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0)), StringComparer.Ordinal)).GetValueOrDefault(area, 4);
        void Each(string table, Func<Dictionary<string, string>, bool> says, Action<Dictionary<string, string>> fill)
        {
            if (!engine.TryGetValue(table, out var rows)) return;
            engine[table] = rows.Where(says).Select(r => { var x = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase); fill(x); return x; }).ToList();
        }
        static void Fill(Dictionary<string, string> r, string key, string value) { if (S(r, key).Length == 0) r[key] = value; }
        static bool Zero(string v) => v.Length == 0 || double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d == 0;
        Each(SdbEdits.AreaMassTable, r => !Zero(S(r, "MassPerArea")), _ => { });
        Each(SdbEdits.AreaTemperatureTable, _ => true, r => { Fill(r, "Temp", "0"); Fill(r, "JtPattern", "None"); });
        Each(SdbEdits.FrameTemperatureTable, _ => true, r => { Fill(r, "Temp", "0"); Fill(r, "JtPattern", "None"); r.Remove("Cable"); r.Remove("Tendon"); });
        Each(SdbEdits.SolidTemperatureTable, _ => true, r => { Fill(r, "Temp", "0"); Fill(r, "JtPattern", "None"); });
        Each(SdbEdits.SolidMeshTable, r => !S(r, "AutoMesh").Equals("No", StringComparison.OrdinalIgnoreCase) && S(r, "MeshType") is not ("" or "None"), r =>
        {
            // SAP2000 26.3 turns any other word into its own "Number of Elements" (SR05).
            var size = S(r, "MeshType").Equals(SdbEdits.MeshTypes[1], StringComparison.OrdinalIgnoreCase);
            (r["AutoMesh"], r["MeshType"]) = ("Yes", SdbEdits.MeshTypes[size ? 1 : 0]);
            for (var k = 1; k <= 3; k++) { r.Remove((size ? "Number" : "Max") + k.ToString(CultureInfo.InvariantCulture)); if (!size) Fill(r, "Number" + k.ToString(CultureInfo.InvariantCulture), "2"); }
            Fill(r, "AddSupport", "Yes");
            Fill(r, "AddSuppSurf", "Yes");
        });
        // The words SAP2000 keeps: "X" is its X Proj, and every other one its Local 1 (SR08).
        Each(SdbEdits.FramePDeltaTable, _ => true, r =>
        {
            Fill(r, "CoordSys", "GLOBAL");
            Fill(r, "Force", "0");
            r["Direction"] = Array.Find(SdbEdits.PDeltaDirections, w => w[1] == ' ' && w[0] == char.ToUpperInvariant(S(r, "Direction").PadRight(1)[0]) && (S(r, "Direction").Length == 1 || S(r, "Direction").Equals(w, StringComparison.OrdinalIgnoreCase))) ?? SdbEdits.PDeltaDirections[0];
        });
        foreach (var (table, _) in SdbEdits.FrameAssignTables.Where(x => x.Table is SdbEdits.FrameWaveTable or SdbEdits.FrameWindTable))
            Each(table, _ => true, r =>
            {
                // A value left out is the program's own: -1, or 0 for the ice of a wind row (SR09, SR10).
                foreach (var (field, word, value) in SdbEdits.OverwriteFields(table)) Fill(r, field, word ? field == "Flooded" ? "No" : "Yes" : value);
                // A discretization length of 0 is the program's own too: SAP2000 saved the 0 of SR09's frame 214 as -1 (line 1084, 2027-01-02).
                if (table == SdbEdits.FrameWaveTable && double.TryParse(S(r, "LoadDisc"), NumberStyles.Float, CultureInfo.InvariantCulture, out var length) && length <= 0) r["LoadDisc"] = "-1";
                r.Remove("Cable");
            });
        Each(SdbEdits.FrameCreepTable, r => !S(r, "IsUser").Equals("No", StringComparison.OrdinalIgnoreCase), r => Fill(r, "IsUser", "Yes"));
        Each(SdbEdits.AreaEdgeTable, r => Yes(r, "Constrained"), r => r.Remove("Edge"));
        foreach (var (table, field) in new[] { (SdbEdits.AreaThickTable, "Thick"), (SdbEdits.AreaOffsetTable, "Offset") })
        {
            // An area of more than four corners goes on in rows of its own, as its joints do.
            var row = new Dictionary<string, int>(StringComparer.Ordinal);
            Each(table, r => S(r, field + "Over") is not ("" or "None"), r =>
            {
                var had = row.GetValueOrDefault(S(r, "Area"));
                row[S(r, "Area")] = had + 1;
                var pattern = S(r, field + "Over").Equals("Pattern", StringComparison.OrdinalIgnoreCase);
                if (pattern) Fill(r, field + "PatSF", "0"); else { r.Remove(field + "Pat"); r.Remove(field + "PatSF"); }
                for (var k = 1; k <= 4; k++)
                    if (!pattern && had * 4 + k <= Corners(S(r, "Area"))) Fill(r, field + k.ToString(CultureInfo.InvariantCulture), "0"); else r.Remove(field + k.ToString(CultureInfo.InvariantCulture));
            });
        }
        Each(SdbEdits.AreaMeshTable, r => S(r, "MeshType") is not ("" or "None"), r =>
        {
            // SAP2000 24 read "Number" as "Number of Elements" (Ehab, issue 802, 2026-12-15).
            if (S(r, "MeshType").Equals("Number", StringComparison.OrdinalIgnoreCase)) r["MeshType"] = SdbEdits.MeshTypes[0];
            Fill(r, "MeshGroup", "ALL");
            var type = Array.FindIndex(SdbEdits.MeshTypes, t => t.Equals(S(r, "MeshType"), StringComparison.OrdinalIgnoreCase)) + 1;
            foreach (var (of, keys, value) in new[] { (1, new[] { "Number1", "Number2" }, "2"), (2, ["Max1", "Max2"], ""), (3, ["PtsFromLine", "PtsFromPt"], "Yes"), (5, ["RotAngle"], "0"), (6, ["GenMaxSize"], "") })
                foreach (var k in keys) if (type != of) r.Remove(k); else if (value.Length > 0) Fill(r, k, value);
            foreach (var k in new[] { "LocalEdge", "LocalFace", "SuppEdge", "SuppFace", "SubMesh" }) Fill(r, k, "No");
            if (!Yes(r, "SubMesh")) r.Remove("SubMeshSize");
        });
    }
}
