using System.Globalization;

namespace CsiProMax.ProgramFiles;

public static partial class SdbSave
{
    const string StandardVehicleTable = "VEHICLES 1 - STANDARD VEHICLES", GeneralVehicleTable = "VEHICLES 2 - GENERAL VEHICLES 1 - GENERAL", VehicleLoadTable = "VEHICLES 3 - GENERAL VEHICLES 2 - LOADS";

    /// <summary>One of SAP2000's own vehicles the file cannot keep as such (any but an HL-93K at scale 1) as the general vehicle
    /// it is written as (SdbEdits.SetConvertedVehicle). What it was goes in Notes, which no comparison reads.</summary>
    static void VehiclesAsExported(Dictionary<string, List<Dictionary<string, string>>> file, Dictionary<string, List<Dictionary<string, string>>> engine)
    {
        if (!engine.TryGetValue(StandardVehicleTable, out var rows) || rows.Count == 0) return;
        var words = (file.GetValueOrDefault("PROGRAM CONTROL") ?? []).Select(r => S(r, "CurrUnits")).FirstOrDefault(u => u.Length > 0);
        var units = SdbModel.Units.FirstOrDefault(u => u.Value.Equals(words, StringComparison.OrdinalIgnoreCase)).Key;
        List<Dictionary<string, string>> kept = [], general = (engine.GetValueOrDefault(GeneralVehicleTable) ?? []).ToList(), all = (engine.GetValueOrDefault(VehicleLoadTable) ?? []).ToList();
        foreach (var r in rows)
        {
            var scale = S(r, "ScaleFactor").Length > 0 ? D(r, "ScaleFactor") : 1;
            // A vehicle the file has with this type and no scale it can tell stays the file's.
            var same = (file.GetValueOrDefault(StandardVehicleTable) ?? []).Exists(x => S(x, "VehName") == S(r, "VehName") && Row(x) == Row(r));
            // The allowance raises the axle loads and leaves the lane load, as SAP2000's own field list says it does (2026-12-30).
            var allowance = S(r, "DynAllow").Length > 0 ? D(r, "DynAllow") : 0;
            if (same || allowance == 0 && SdbEdits.KeptAsStandard(S(r, "Type"), scale) || SdbEdits.StandardVehicleLoads(S(r, "Type"), scale, units) is not { } loads) { if (allowance == 0) r.Remove("DynAllow"); kept.Add(r); continue; }
            if (allowance != 0) loads = loads.Select(l => l with { Axle = l.Axle * (1 + allowance / 100) }).ToList();
            Dictionary<string, string> Of(params (string Key, string Value)[] fields) => fields.Prepend(("VehName", S(r, "VehName"))).ToDictionary(f => f.Item1, f => f.Item2, StringComparer.OrdinalIgnoreCase);
            general.Add(Of(("StayInLane", "No"), ("Notes", $"{S(r, "Type")}|{scale.ToString("R", CultureInfo.InvariantCulture)}{(allowance == 0 ? "" : "|" + allowance.ToString("R", CultureInfo.InvariantCulture))}")));
            foreach (var l in loads)
            {
                var row = Of(("LoadType", l.Type), ("InterUnif", N(l.Uniform)));
                if (l.Type != "Trailing Load") row["InterAxle"] = N(l.Axle);
                if (l.Type is "Fixed Length" or "Variable Length") row["InterMinD"] = N(l.Min);
                if (l.Type == "Variable Length" && l.Max > 0) row["InterMaxD"] = N(l.Max);
                all.Add(row);
            }
        }
        if (kept.Count == rows.Count) return;
        engine[StandardVehicleTable] = kept; engine[GeneralVehicleTable] = general; engine[VehicleLoadTable] = all;
    }

    /// <summary>The type and scale a general vehicle's row was one of SAP2000's own with, null for any other.</summary>
    static (string Type, double Scale, double Allowance)? ConvertedFrom(Dictionary<string, string> row) => S(row, "Notes").Split('|') is [{ Length: > 0 } type, var scale, .. var more] && more.Length < 2 && double.TryParse(scale, NumberStyles.Float, CultureInfo.InvariantCulture, out var s)
        ? (type, s, more.Length == 1 && double.TryParse(more[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var a) ? a : 0) : null;
}
