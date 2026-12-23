using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A Modal - Eigen case on a model whose only modal cases are Ritz (the every-option rerun of 2026-12-16 on Ahmed's run
/// copy: define_load_case was, loads[].accel=U2/U3, loads[].angle and min_modes were refused, "the model has nothing to
/// copy for a Modal - Eigen case"). Learnt from ETABS 23.2's own save W04 (FINALSAVES2, 2026-12-17): the run copy with
/// Define > Load Cases > Add, Modal, Eigen, CPM-MOD, 12 to 1 modes. Its record differs from the run copy's Ritz case
/// "Modal" only in the type (7 to 6), initial conditions (field 8, NONE 0), no load vectors (NLoads 0, field 18 none),
/// the modes, fields 53 and 54, the run state and the case index; the solution control's eigen values (field 2,
/// tolerance, shift, cutoff, field 6) are the Eigen defaults W04 shows, written here so a Ritz case's own never pass on.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>A new Modal - Eigen case record made from the file's first Ritz case (not yet in the list; name, modes,
    /// initial conditions and place are the caller's, <see cref="AddEtabsModalEigenCase"/>).</summary>
    public static Value EigenFromRitz(IReadOnlyList<Value> cases)
    {
        var ritz = cases.FirstOrDefault(c => Is(c, "LoadCase", 13) && c.Field("Type")!.Number == RitzType && !c.Items![0].Text.StartsWith('~')
                && c.Items.Count > 62 && c.Items[29].Class == "SolutionControl" && c.Items[29].Items is { Count: > 6 }) ?? throw NoTemplate("a Modal - Eigen case");
        var record = Fresh(ritz);
        var c = record.Items!;
        record.Field("Type")!.Number = EigenType;
        record.Field("NLoads")!.Number = 0;
        c[18].Items = null;
        var control = c[29].Items!;
        control[2].Number = 0;
        SetDouble(control[3], 1E-09);
        SetDouble(control[4], 0);
        SetDouble(control[5], 0);
        control[6].Number = 1;
        if (c[46].Field("CaseKind") is { } kind) kind.Number = EigenCaseKind;
        return record;
    }

    /// <summary>The case kind (field 46) of a modal case, as W04's CPM-MOD and the run copy's Ritz case keep it.</summary>
    const int EigenCaseKind = 8;
}
