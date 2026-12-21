using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A beam's Moment Frame Beam Connection Type written into ETABS 20.0's .EDB as Ehab's Ultimate save U1a shows it
/// (EdbEdits.MomentBeam.cs; Ahmed 2026-12-21 "proceed with what Ehab gave you"): the .e2k's own words SPECMOMENTBEAM
/// "RBS" RBSTYPE "PROGCALC" on the frame, or the table row Type Reduced Beam Section, ConnLoc I-End Only, RBSOption Program
/// Default (assign_frame_data tables), which becomes those words. Any other row or words stay refused by name.
/// </summary>
public static partial class EdbSave
{
    public const string MomentBeamTable = "Frame Assignments - Moment Frame Beam Connection Type";

    /// <summary>U1a's row: the only one whose record is learnt.</summary>
    static bool IsRbsRow(Dictionary<string, string> row) =>
        row.GetValueOrDefault("Type") is { } type && type.Equals("Reduced Beam Section", StringComparison.OrdinalIgnoreCase)
        && row.GetValueOrDefault("ConnLoc") is { } end && end.Equals("I-End Only", StringComparison.OrdinalIgnoreCase)
        && row.GetValueOrDefault("RBSOption") is { } option && option.Equals("Program Default", StringComparison.OrdinalIgnoreCase)
        && row.All(kv => kv.Value.Length == 0 || kv.Key is "Type" or "ConnLoc" or "RBSOption" or "UniqueName" or "Label" or "Story" or "GUID");

    /// <summary>A connection type row of U1a's becomes the frame's .e2k words, in place of any it had.</summary>
    static void MomentBeamToText(StructuralModel m)
    {
        foreach (var a in m.LineAssigns)
        {
            if (a.Tables?.FirstOrDefault(t => t.Key.Equals(MomentBeamTable, StringComparison.OrdinalIgnoreCase)) is not { Key: { } key, Value: [var row] } || !IsRbsRow(row)) continue;
            a.Extra.RemoveAll(l => l.Contains("SPECMOMENTBEAM"));
            a.Extra.Add(["SPECMOMENTBEAM", "\"RBS\"", "RBSTYPE", "\"PROGCALC\""]);
            a.Tables!.Remove(key);
            if (a.Tables.Count == 0) a.Tables = null;
        }
    }

    /// <summary>The frame's connection type words, or null when it has none.</summary>
    static string? MomentBeamWords(List<List<string>> extra) =>
        Text(extra, "SPECMOMENTBEAM") is { } type ? type + "|" + Text(extra, "RBSTYPE") : null;

    /// <summary>The step for a frame whose connection type words changed: U1a's record set or taken away, anything else
    /// refused by name.</summary>
    static void MomentBeamStep(string label, string unique, List<List<string>> was, List<List<string>> now, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var (before, after) = (MomentBeamWords(was), MomentBeamWords(now));
        if (before == after) return;
        if (after == "RBS|PROGCALC") Do($"{label}: moment frame beam connection type Reduced Beam Section, I-End Only, Program Default", e => e.SetMomentBeam(unique, true));
        else if (after is null) Do($"{label}: no moment frame beam connection type", e => e.SetMomentBeam(unique, false));
        else No($"{label}: moment frame beam connection type {after.Replace("|", " ")}; only Reduced Beam Section, I-End Only, Program Default is proven (ETABS 20.0's U1a)");
    }
}
