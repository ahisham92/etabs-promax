using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Set Analysis Options > Active Degrees of Freedom and Options > Tolerances' merge tolerance (set_program_form; 0.4.113
/// every-command test, bug 22, Ehab 2026-12-07). ETABS 23.2 kept the six degrees of freedom as the six whole numbers of
/// the run record's ActiveDOF list, 1 on and 0 off, in the order UX UY UZ RX RY RZ (edits3 101: UX UZ RY left on, the
/// others 0; 102: all six back to 1, nothing else changed), and the merge tolerance as field 1 of the DimensionData
/// record, in the file's own length unit (edits3 111: 0.001 m made 0.002 m in a file in mm, 1 to 2). The .e2k says them
/// as ACTIVEDOF and PREFERENCE MERGETOL, which the read-back compares.
/// </summary>
public sealed partial class EdbEdits
{
    public void SetActiveDof(IReadOnlyList<bool> on)
    {
        if (on.Count != 6 || !on.Any(x => x)) throw Refused("active degrees of freedom other than six with one on at least");
        var run = Model.Section(1).All("RunArray").ToList();
        if (run.Count != 1 || run[0].Field("ActiveDOF")?.Items is not { Count: 6 } flags) throw NoTemplate("the run record's six active degrees of freedom");
        for (var i = 0; i < 6; i++) flags[i].Number = on[i] ? 1 : 0;
        Changed();
    }

    public void SetMergeTolerance(double tolerance)
    {
        if (!(tolerance > 0)) throw Refused($"a merge tolerance of {N(tolerance)}");
        var dims = Model.Section(1).Items?.FirstOrDefault(v => v.Class == "DimensionData") ?? throw NoTemplate("the dimension record");
        if (dims.Items is not { Count: > 1 } f || f[1].Kind != Kind.Double) throw NoTemplate("the dimension record's merge tolerance");
        SetDouble(f[1], tolerance);
        Changed();
    }
}
