using System.Runtime.InteropServices;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Field;

namespace CsiProMax.Assistant.Sap2000;

/// <summary>
/// What SAP2000 24 needs once rows went in through its tables (Ehab's field tests, issue #802, 2026-12-21 and 2026-12-22): three CSI
/// examples gave no result after an analysis that was complete, because its table list then lacked the load cases and every result, and a
/// design type's automatic combinations were gone. Nothing of it was seen on SAP2000 26. Ahmed 2026-12-23: try the fix without waiting
/// for the probe, so each likely cause is covered: the saved model is opened again before it is analysed, the flag of the automatic
/// combinations goes in by its own API call, and a table list that comes back short is filled (<see cref="Fill"/>).
/// </summary>
internal static class SapAfterTables
{
    /// <summary>The tables a run's results are read from, by SAP2000's own keys. Asked for when the list has no load case and no load pattern.</summary>
    internal static readonly string[] Results =
    [
        "Base Reactions", "Joint Displacements", "Joint Reactions", "Element Forces - Frames", "Element Joint Forces - Frames", "Element Stresses - Frames",
        "Element Forces - Area Shells", "Element Stresses - Area Shells", "Element Joint Forces - Areas", "Element Forces - Links", "Modal Participating Mass Ratios",
        "Modal Periods And Frequencies", "Modal Participation Factors", "Modal Load Participation Ratios", "Section Cut Forces - Analysis", "Assembled Joint Masses",
    ];
    static readonly string[] Definitions = ["Load Case Definitions", "Load Pattern Definitions"];

    /// <summary>True for a list with no load case and no load pattern that has rows: no SAP2000 model is without both, so the list is not whole.</summary>
    internal static bool Short(IReadOnlyList<TableName> list) =>
        list.Count > 0 && !list.Any(t => !t.Empty && Definitions.Any(d => d.Equals(t.Name, StringComparison.OrdinalIgnoreCase) || d.Equals(t.Key, StringComparison.OrdinalIgnoreCase)));

    /// <summary>A short list with the load cases, patterns and result tables SAP2000 itself has fields for: each then says itself, when it is
    /// read, whether it has rows. Any other list is given back as it is.</summary>
    internal static List<TableName> Fill(dynamic tables, List<TableName> list)
    {
        if (!Short(list)) return list;
        var filled = new List<TableName>(list);
        foreach (var name in Definitions.Concat(Results))
        {
            var at = filled.FindIndex(t => name.Equals(t.Key, StringComparison.OrdinalIgnoreCase) || name.Equals(t.Name, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) { filled[at] = filled[at] with { Empty = false }; continue; }
            try
            {
                int version = 0, n = 0; string[] keys = [], names = [], about = [], units = []; bool[] importable = [];
                if (Convert.ToInt32(tables.GetAllFieldsInTable(name, ref version, ref n, ref keys, ref names, ref about, ref units, ref importable)) != 0 || keys is not { Length: > 0 }) continue;
            }
            catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException or COMException or InvalidCastException) { continue; }
            filled.Add(new TableName(name, name, false, Definitions.Contains(name) ? 2 : 0));
        }
        return filled;
    }

    /// <summary>Whether the saved model is opened again before it is analysed: a SAP2000 older than the version the tables were proven on.</summary>
    internal static bool OpensAgain(CsiProgram program, string version) => program.Key == CsiProgram.Sap2000.Key && OlderProgram.IsOlder(version, OlderProgram.FormsFromOf(program));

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
