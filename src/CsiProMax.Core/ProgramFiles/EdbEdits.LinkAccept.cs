namespace CsiProMax.ProgramFiles;

/// <summary>
/// The force acceptance criteria of a linear link the file has already, set from the Link Acceptance Criteria Definition
/// (Force) form's row (every-button test 2026-12-06: the Engine saved CPM-LLIN, then its criteria were refused). The
/// criteria's place is the one ETABS 23.2 saved CPM-LLIN with in I01 of batch I (AddLinearLinkFromRows): the direction's
/// flag in field 40, field 41 0 for unsymmetric, the six values in the direction's Acceptance record. Only F1 was shown,
/// so only F1 is set; a direction that is on stays on (what ETABS leaves when one is turned off is not known yet).
/// </summary>
public sealed partial class EdbEdits
{
    public void SetLinearLinkAcceptance(string name, IReadOnlyList<(int Dof, double[] Values)> accept)
    {
        if (accept.Any(a => a.Dof != 0 || a.Values.Length != 6 || a.Values.Any(v => !double.IsFinite(v))))
            throw Refused("force acceptance criteria other than F1's six values; ETABS's save (I01) showed F1 alone");
        var list = PropertyList("Links", "the link property list");
        var rec = list.FirstOrDefault(l => l.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no link property {name}.");
        if (!Is(rec, "LinkProperty", 8)) throw Refused($"link property {name}, a {rec.Class} of format {rec.Format} (proven on LinkProperty format 8)");
        var f = rec.Items!;
        if (f[3].Number != 1) throw Refused($"acceptance criteria of link {name}, which is not linear");
        var values = rec.Field("Acceptance")?.Items;
        if (f[40].Items is not { Count: 6 } flags || values is not { Count: 6 } || values.Any(a => a.Items is not { Count: 6 }))
            throw NoTemplate("a linear link of the proven format (I01) with its acceptance records");
        var on = accept.Select(a => a.Dof).ToHashSet();
        if (Enumerable.Range(0, 6).Any(d => flags[d].Number != 0 && !on.Contains(d)))
            throw Refused($"turning off force acceptance criteria of link {name} (ETABS's save showed them turned on only)");
        foreach (var (dof, v) in accept)
        {
            flags[dof].Number = 1;
            for (var i = 0; i < 6; i++) SetDouble(values[dof].Items![i], v[i]);
        }
        if (accept.Count > 0) f[41].Number = 0;
        Changed();
    }
}
