using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A frame's form rows written as ETABS writes them (every-button test on Ahmed's run copy, 2026-12-06):
/// - Frame Assignments - Output Stations with Min Stations: the .e2k's own MINNUMSTA on the frame's LINEASSIGN, as ETABS
///   23.2's save 136 of edits3 shows it (MAXSTASPC 500 became MINNUMSTA 5), written by SetMinimumStations and read back
///   with the frame's words.
/// - Concrete Beam Overwrites - (any code) with LLRF only: the frame's concrete design record, field 14 (edits3 184),
///   written by SetFrameLlrf and read back field by field.
/// Any other row of these tables (Max Spacing, another overwrite field) stays refused by name.
/// </summary>
public static partial class EdbSave
{
    const string StationsTable = "Frame Assignments - Output Stations";

    /// <summary>A Min Stations row becomes the frame's MINNUMSTA (in place of MAXSTASPC or the old count), as ETABS's .e2k says it.</summary>
    static void StationWords(StructuralModel target)
    {
        foreach (var a in target.LineAssigns)
        {
            if (a.Tables?.GetValueOrDefault(StationsTable) is not [var row]) continue;
            if (row.Any(kv => kv.Value.Length > 0 && kv.Key is not ("StationOpt" or "MinStations"))) continue;
            if (row.GetValueOrDefault("StationOpt") != "Min Stations" || !int.TryParse(row.GetValueOrDefault("MinStations"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) || n is < 2 or > 1000) continue;
            foreach (var l in a.Extra)
                for (var i = 0; i + 1 < l.Count; i++)
                    if (l[i] is "MAXSTASPC" or "MINNUMSTA") { l.RemoveRange(i, 2); i--; }
            if (a.Extra.Count == 0) a.Extra.Add([]);
            a.Extra[0].AddRange(["MINNUMSTA", n.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            a.Tables!.Remove(StationsTable);
            if (a.Tables.Count == 0) a.Tables = null;
        }
    }

    /// <summary>A beam overwrite table's rows that give only LLRF (0 to 1): written into the frame's design record.</summary>
    static bool LlrfRows(string table, List<Dictionary<string, string>> rows) =>
        table.StartsWith(EdbEdits.BeamOverwriteTable, StringComparison.OrdinalIgnoreCase) && rows is [var r]
        && r.All(kv => kv.Value.Length == 0 || kv.Key == "LLRF") && E2kText.TryNumber(r.GetValueOrDefault("LLRF") ?? "", out var f) && f is >= 0 and <= 1;

    /// <summary>Every frame's LLRF from its beam overwrite rows, by (label, story).</summary>
    static List<(string Label, string Story, double Llrf)> FrameLlrfs(StructuralModel m) =>
        m.LineAssigns.SelectMany(a => (a.Tables ?? []).Where(t => LlrfRows(t.Key, t.Value))
            .Select(t => (a.Label, a.Story, E2kText.TryNumber(t.Value[0]["LLRF"], out var f) ? f : 0))).ToList();

    /// <summary>The LLRF rows the file does not hold yet, as steps.</summary>
    static void FrameRowPlan(StructuralModel target, ProgramFile file, EdbModel.ObjectNames names, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits)
    {
        var llrfs = FrameLlrfs(target);
        if (llrfs.Count == 0) return;
        var opened = ProgramModel.Open(file);
        foreach (var (label, story, llrf) in llrfs)
        {
            if (!names.Frames.TryGetValue((label, story), out var unique)) continue;
            if ((EdbEdits.FrameLlrfOf(opened, unique) ?? 0) == llrf) continue;
            var what = $"frame {label} at {story}: concrete beam overwrite LLRF {N(llrf)}";
            plan.Add((what, e => e.SetFrameLlrf(unique, llrf)));
            edits.Add(what);
        }
    }

    /// <summary>The written LLRFs read back against the Engine's rows.</summary>
    static IEnumerable<string> FrameRowDifferences(StructuralModel target, EdbModel.ObjectNames names, byte[] written)
    {
        var llrfs = FrameLlrfs(target);
        if (llrfs.Count == 0) yield break;
        var file = ProgramModel.Open(ProgramFile.Read(written));
        foreach (var (label, story, llrf) in llrfs)
            if (names.Frames.TryGetValue((label, story), out var unique) && (EdbEdits.FrameLlrfOf(file, unique) ?? 0) != llrf)
                yield return $"frame {label} at {story}: the beam overwrite LLRF reads back {EdbEdits.FrameLlrfOf(file, unique)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}, the Engine has {N(llrf)}";
    }
}
