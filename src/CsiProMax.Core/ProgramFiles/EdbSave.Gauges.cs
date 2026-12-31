using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Strain gauges (draw_panel_object, PanelObjects) in ETABS's own .EDB (EdbEdits.Gauges.cs, GA1.EDB and GA3.EDB of 2026-12-23): read into
/// the model the Engine opens, written as steps, and read back from the written file against the Engine's.
/// </summary>
public static partial class EdbSave
{
    static readonly (bool Quad, string Key, string Table)[] GaugeKinds = [(false, "line_gauge", PanelObjects.LineGaugeProperties), (true, "quad_gauge", PanelObjects.QuadGaugeProperties)];

    /// <summary>True when the file holds a strain gauge or a property of one, looked up in its bytes as HoldsSlabRebar does.</summary>
    static bool HoldsGauges(ProgramFile file) => file.Data.AsSpan() is var data && (data.IndexOf("\u0005Gauge"u8) >= 0 || data.IndexOf("LineStrinGauge"u8) >= 0 || data.IndexOf("QuadStrainGauge"u8) >= 0);

    /// <summary>Puts the file's strain gauges and their properties into the model read from it.</summary>
    public static void TakeGauges(StructuralModel model, ProgramModel records)
    {
        if (!EdbEdits.HasGaugeLists(records)) return;
        foreach (var (quad, key, table) in GaugeKinds)
        {
            var kind = PanelObjects.Of(key);
            if (EdbEdits.GaugePropertyRows(records, quad) is { Count: > 0 } rows) (model.DefinitionTables ??= new(StringComparer.Ordinal))[table] = rows;
            foreach (var g in EdbEdits.Gauges(records, quad))
                try { PanelObjects.Set(model, kind, g.Name, g.Story, g.Points, g.Property, g.Angle); }
                catch (ArgumentException) { } // a record the Engine can't keep is left in the file as it is
        }
    }

    static string GaugeKey(PanelObjects.Item g) => $"{g.Name}: {string.Join("; ", g.Points.Select(p => string.Join(",", p.Select(v => E2kText.Number(Math.Round(v, 5) + 0.0)))))} property {(g.Property.Length > 0 ? g.Property : "none")} angle {E2kText.Number(Math.Round(g.Angle, 9))}";

    /// <summary>A property's values as they are compared: only what the file keeps, the switch and numbers in one form.</summary>
    static string GaugePropertyKey(bool quad, Dictionary<string, string> row)
    {
        var on = PanelObjectsText.IsYes(row.GetValueOrDefault("Enable") ?? "");
        return string.Join("|", PanelObjects.Tables[quad ? PanelObjects.QuadGaugeProperties : PanelObjects.LineGaugeProperties].Select(c => c.Key).Select(k => k + "=" + (row.GetValueOrDefault(k) ?? "") switch
        {
            _ when k == "Enable" => on ? "Yes" : "No",
            _ when k == "Color" => EdbEdits.GaugeColour(quad, row.GetValueOrDefault(k)).ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ when !on && (k.EndsWith("Pos", StringComparison.Ordinal) || k.EndsWith("Neg", StringComparison.Ordinal)) => "0",
            var v when E2kText.TryNumber(v, out var d) && k is not ("Name" or "Notes") => d == 0 ? "0" : E2kText.Number(d),
            "" when k.EndsWith("Pos", StringComparison.Ordinal) || k.EndsWith("Neg", StringComparison.Ordinal) => "0",
            var v => v,
        }));
    }

    static List<Dictionary<string, string>> GaugeRows(StructuralModel m, string table) => m.DefinitionTables?.GetValueOrDefault(table) ?? [];

    /// <summary>The gauges and their properties drawn, changed or deleted in the Engine, as steps on the file. What a gauge
    /// leaves goes first and a property's delete last, so a gauge never points at a property that is not there.</summary>
    static void GaugePlan(StructuralModel before, StructuralModel target, ProgramFile file, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits, List<string> refused)
    {
        if (GaugeKinds.All(k => GaugeRows(before, k.Table).Count + GaugeRows(target, k.Table).Count + PanelObjects.All(before, PanelObjects.Of(k.Key)).Count + PanelObjects.All(target, PanelObjects.Of(k.Key)).Count == 0)) return;
        var lists = EdbEdits.HasGaugeLists(ProgramModel.Open(file));
        void Step(string what, Action<EdbEdits> step) { plan.Add((what, step)); edits.Add(what); }
        // A gauge deleted goes before the save's other steps: what stands on its joints takes them with it when it goes, as it does with no gauge there.
        void First(string what, Action<EdbEdits> step) { plan.Insert(0, (what, step)); edits.Add(what); }
        foreach (var (quad, key, table) in GaugeKinds)
        {
            var kind = PanelObjects.Of(key);
            var (was, now) = (PanelObjects.All(before, kind), PanelObjects.All(target, kind));
            var (hadRows, rows) = (GaugeRows(before, table), GaugeRows(target, table));
            if (!lists && now.Count + rows.Count > 0) { refused.Add($"the {kind.Word}s and their properties: the file has no list of them (ETABS 23.2's has)"); continue; } // ETABS itself
            foreach (var g in was.Where(g => !now.Exists(n => n.Name == g.Name))) First($"{kind.Word} {g.Name} deleted", e => e.DeleteGauge(quad, g.Name));
            foreach (var row in rows)
            {
                var name = row.GetValueOrDefault("Name") ?? "";
                var had = hadRows.Find(r => r.GetValueOrDefault("Name") == name);
                if (had is not null && GaugePropertyKey(quad, had) == GaugePropertyKey(quad, row)) continue;
                var what = $"{kind.Word} property {name} {(had is null ? "defined" : "changed")}";
                if (EdbEdits.GaugePropertyRefusal(quad, row) is { } why) { refused.Add($"{what}: {why}"); continue; }
                Step(what, e => e.SetGaugeProperty(quad, name, row));
            }
            foreach (var g in now)
            {
                var had = was.Find(w => w.Name == g.Name);
                if (had is not null && GaugeKey(had) == GaugeKey(g)) continue;
                var what = $"{kind.Word} {g.Name} {(had is null ? "drawn" : "changed")}";
                var at = g.Points.Select(p => PanelObjectsText.PointOf(target, p)).ToList();
                if (at.Exists(p => p is null)) { refused.Add($"{what}: a point above the top story"); continue; }
                if (Towers.Several(target)) { refused.Add($"{what}: a gauge in a model with several towers"); continue; }
                // A quad gauge with no property is in no save of ETABS's yet; a line gauge is (F13-0, 2026-12-31).
                Step(what + (g.Property.Length > 0 || !quad ? "" : NotProvenMark), e =>
                {
                    var joints = at.Select(p =>
                    {
                        var (point, story) = p!.Value;
                        var z = target.Elevation(story);
                        if (e.JointAt(point.X, point.Y, z, point.Below) is { } there) return there;
                        e.NewPointName = before.Point(point.Name) is null ? point.Name : null;
                        var made = e.AddJoint(point.X, point.Y, z, dz: point.Below);
                        e.NewPointName = null;
                        // The writer gives a new base joint the pinned support a drawn one gets; this one has the model's, if any.
                        if (story == 0 && !target.PointAssigns.Exists(a => a.Point == point.Name && a.Story == target.Stories[0].Name && a.Restraint is { Length: > 0 })) e.RemoveRestraint(made);
                        return made;
                    }).ToList();
                    e.SetGauge(quad, g.Name, joints, g.Property, g.Angle);
                });
            }
            foreach (var row in hadRows.Where(r => !rows.Exists(n => n.GetValueOrDefault("Name") == r.GetValueOrDefault("Name")))) Step($"{kind.Word} property {row.GetValueOrDefault("Name")} deleted", e => e.DeleteGaugeProperty(quad, row.GetValueOrDefault("Name") ?? ""));
        }
    }

    /// <summary>The written file's gauges and gauge properties against the Engine's.</summary>
    static IEnumerable<string> GaugeDifferences(StructuralModel target, byte[] written)
    {
        var file = ProgramFile.Read(written);
        var records = HoldsGauges(file) ? ProgramModel.Open(file) : null;
        foreach (var (quad, key, table) in GaugeKinds)
        {
            var kind = PanelObjects.Of(key);
            var back = records is null ? [] : EdbEdits.Gauges(records, quad).Select(GaugeKey).Concat(EdbEdits.GaugePropertyRows(records, quad).Select(r => GaugePropertyKey(quad, r))).Order(StringComparer.Ordinal).ToList();
            var want = PanelObjects.All(target, kind).Select(GaugeKey).Concat(GaugeRows(target, table).Select(r => GaugePropertyKey(quad, r))).Order(StringComparer.Ordinal).ToList();
            if (!back.SequenceEqual(want)) yield return $"{kind.Word}s: the file reads back {string.Join(" / ", back)}, the Engine has {string.Join(" / ", want)}";
        }
    }
}
