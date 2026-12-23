using System.Runtime.InteropServices;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Field;

namespace CsiProMax.Assistant.Sap2000;

/// <summary>
/// What SAP2000 24 needs once rows went in through its tables (issue #802, 2026-12-21 and 2026-12-22): a design type's automatic
/// combinations were gone after a run, so their flag goes in by its own API call. The results that were lost the same way came from
/// putting "Frame Section Properties 01 - General" back, which is no longer done for a library path alone (TableCarry.Measure).
/// </summary>
internal static class SapAfterTables
{
    /// <summary>SAP2000's own API object for each design type's automatic combinations.</summary>
    static readonly (string Type, string Api)[] Designs = [("Steel", "DesignSteel"), ("Concrete", "DesignConcrete"), ("Aluminum", "DesignAluminum"), ("Cold Formed", "DesignColdFormed")];

    /// <summary>
    /// The rows of SAP2000's table of automatic combinations (DesignType, AutoGen) set by its API calls: how many went in and what it
    /// refused; null for any other table or program. The table itself is not used. SAP2000 24 lost every result and still lacked the row
    /// after a carry of this table and the load cases' (AA 2015 AFD Ex008, which came back from the text file without it: issue #802,
    /// 2026-12-23), and an import that was refused stopped the API call that followed it. The calls alone set it there both ways (Ehab's probe, part C).
    /// </summary>
    internal static (int Set, string Refused)? AutoCombinations(ICsiLink e, string table, IEnumerable<IReadOnlyDictionary<string, string>> rows)
    {
        if (e.Program.Key != CsiProgram.Sap2000.Key || !table.StartsWith("Auto Combination Option Data 01", StringComparison.OrdinalIgnoreCase)) return null;
        var set = 0;
        var refused = new List<string>();
        foreach (var r in rows)
        {
            var type = r.GetValueOrDefault("DesignType") ?? "";
            if (Designs.FirstOrDefault(d => d.Type.Replace(" ", "").Equals(type.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)).Api is not { } api || r.GetValueOrDefault("AutoGen") is not { Length: > 0 } auto)
            {
                refused.Add($"{(type.Length > 0 ? type : "a row with no design type")}: SAP2000 has no call that sets it");
                continue;
            }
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
                set++;
            }
            catch (Exception ex) when (ex is EtabsException or MissingMethodException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { refused.Add($"{type}: {ex.Message}"); }
        }
        return (set, string.Join("; ", refused));
    }
}
