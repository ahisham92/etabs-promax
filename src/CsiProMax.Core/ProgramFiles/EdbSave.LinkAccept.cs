using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The force acceptance criteria of a linear link the file has already (every-button test 2026-12-06: CPM-LLIN saved,
/// then its Link Acceptance Criteria Definition (Force) row refused). Written into the link's record
/// (EdbEdits.SetLinearLinkAcceptance) when the link and its Linear row are unchanged, and proven on the written file
/// by reading the record back as the form's row.
/// </summary>
public static partial class EdbSave
{
    /// <summary>Linear links in the file and in the Engine's model alike whose force acceptance row alone changed, with
    /// the criteria the Engine's row gives (what LinearLinkFromRows takes: F1, unsymmetric).</summary>
    static Dictionary<string, IReadOnlyList<(int Dof, double[] Values)>> AcceptLinks(StructuralModel before, StructuralModel target)
    {
        var found = new Dictionary<string, IReadOnlyList<(int, double[])>>(StringComparer.Ordinal);
        List<Dictionary<string, string>> Rows(StructuralModel m, string t, string n) => m.DefinitionTables?.GetValueOrDefault(t)?.Where(r => r.GetValueOrDefault("Name") == n).ToList() ?? [];
        // Rows read from the file carry every field (zeros where the Engine's row is blank), so a row is the same when the
        // file's row holds each of the Engine's values.
        static bool Same(List<Dictionary<string, string>> file, List<Dictionary<string, string>> engine) => engine.All(r => file.Any(b => Holds(b, r)));
        var had = PropertyDefs.Links(before).Where(l => l.Type == "LINEAR").Select(l => l.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var name in PropertyDefs.Links(target).Where(l => l.Type == "LINEAR" && had.Contains(l.Name)).Select(l => l.Name))
        {
            if (Same(Rows(before, EtabsLinkTables.AcceptForce, name), Rows(target, EtabsLinkTables.AcceptForce, name))) continue;
            if (!Same(Rows(before, LinearTable, name), Rows(target, LinearTable, name))) continue;
            if (Rows(target, EtabsLinkTables.AcceptForce, name).Count == 0) continue;
            if (AcceptFromRows(Rows(target, EtabsLinkTables.AcceptForce, name)) is { Count: > 0 } accept) found[name] = accept;
        }
        return found;
    }

    /// <summary>The criteria of a link's one Acceptance Criteria - Force row, as I01 showed them (F1, unsymmetric), or
    /// null. The link's Linear row may be absent: a link read from the file has its values in its record only.</summary>
    static List<(int Dof, double[] Values)>? AcceptFromRows(List<Dictionary<string, string>> rows)
    {
        if (rows.Count != 1) return null;
        var a = rows[0];
        var known = new HashSet<string>(EtabsLinkTables.Tables[EtabsLinkTables.AcceptForce].Select(x => x.Key), StringComparer.OrdinalIgnoreCase);
        if (a.Any(kv => kv.Value.Length > 0 && !known.Contains(kv.Key))) return null;
        if ((a.GetValueOrDefault("Type") ?? "").Length > 0 || !(a.GetValueOrDefault("Symmetric") ?? "").Equals("No", StringComparison.OrdinalIgnoreCase)) return null;
        var accept = new List<(int, double[])>();
        for (var d = 0; d < 6; d++)
        {
            var on = (a.GetValueOrDefault(AcceptForces[d]) ?? "").Equals("Yes", StringComparison.OrdinalIgnoreCase);
            var text = AcceptLevels.Select(l => a.GetValueOrDefault(l + AcceptForces[d]) ?? "").ToList();
            if (!on) { if (text.Any(t => t.Length > 0)) return null; continue; }
            if (d != 0) return null;
            var values = text.Select(t => E2kText.TryNumber(t, out var v) ? v : double.NaN).ToArray();
            if (values.Any(double.IsNaN)) return null;
            accept.Add((d, values));
        }
        return accept;
    }

    /// <summary>The criteria written into each link, read back from the written file as the form's row.</summary>
    static IEnumerable<string> AcceptLinkDifferences(StructuralModel target, ICollection<string> links, byte[] written)
    {
        if (links.Count == 0) yield break;
        var file = ProgramModel.Open(ProgramFile.Read(written));
        foreach (var name in links.Order(StringComparer.Ordinal))
        {
            var got = LinearRowsOf(file, name)?.GetValueOrDefault(EtabsLinkTables.AcceptForce) ?? [];
            foreach (var row in target.DefinitionTables!.GetValueOrDefault(EtabsLinkTables.AcceptForce)?.Where(r => r.GetValueOrDefault("Name") == name) ?? [])
                if (!got.Any(b => Holds(b, row)))
                    yield return $"link property {name}: the {EtabsLinkTables.AcceptForce} row {string.Join(", ", row.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID").Select(kv => kv.Key + "=" + kv.Value))} is not in the file";
        }
    }
}
