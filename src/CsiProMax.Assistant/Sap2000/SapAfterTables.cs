using System.Runtime.InteropServices;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Field;

namespace CsiProMax.Assistant.Sap2000;

/// <summary>
/// What SAP2000 24 needs once rows went in through its tables (issue #802, 2026-12-21 and 2026-12-22): a design type's automatic
/// combinations were gone after a run, so their flag goes in by its own API call too. The results that were lost the same way came from
/// putting "Frame Section Properties 01 - General" back, which is no longer done for a library path alone (TableCarry.Measure).
/// </summary>
internal static class SapAfterTables
{
    /// <summary>SAP2000's own API object for each design type's automatic combinations.</summary>
    static readonly (string Type, string Api)[] Designs = [("Steel", "DesignSteel"), ("Concrete", "DesignConcrete"), ("Aluminum", "DesignAluminum"), ("Cold Formed", "DesignColdFormed")];

    /// <summary>The rows of SAP2000's table of automatic combinations (DesignType, AutoGen) set by its API calls too: SAP2000 24 dropped the
    /// table when only the table was set (AA 2015 AFD Ex008). Says what it did not take; other tables and programs are left alone.</summary>
    internal static string? AutoCombinations(ICsiLink e, string table, IEnumerable<IReadOnlyDictionary<string, string>> rows)
    {
        if (e.Program.Key != CsiProgram.Sap2000.Key || !table.StartsWith("Auto Combination Option Data 01", StringComparison.OrdinalIgnoreCase)) return null;
        var refused = new List<string>();
        foreach (var r in rows)
        {
            var type = r.GetValueOrDefault("DesignType") ?? "";
            if (Designs.FirstOrDefault(d => d.Type.Replace(" ", "").Equals(type.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)).Api is not { } api || r.GetValueOrDefault("AutoGen") is not { Length: > 0 } auto) continue;
            try
            {
                e.Raw($"set the automatic combinations of {type} design", m =>
                {
                    var on = auto.Equals("Yes", StringComparison.OrdinalIgnoreCase);
                    int answer = Convert.ToInt32(api switch
                    {
                        "DesignSteel" => m.DesignSteel.SetComboAutoGenerate(on), "DesignConcrete" => m.DesignConcrete.SetComboAutoGenerate(on),
                        "DesignAluminum" => m.DesignAluminum.SetComboAutoGenerate(on), _ => m.DesignColdFormed.SetComboAutoGenerate(on),
                    });
                    if (answer != 0) throw new EtabsException($"SetComboAutoGenerate answered {answer}");
                    return null;
                });
            }
            catch (Exception ex) when (ex is EtabsException or MissingMethodException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { refused.Add($"{type}: {ex.Message}"); }
        }
        return refused.Count == 0 ? null : string.Join("; ", refused);
    }
}
