using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// More of Define > Load Cases in ETABS's own file (the every-option rerun of 2026-12-16: define_load_case min_modes, was,
/// loads[].accel=U2/U3, loads[].angle and geometric=P-Delta and Large Displacements were refused). Each is learnt from ETABS
/// 23.2 Ultimate's own one-change saves through its API on VD02-spandrel (FINALSAVES, 2026-12-16): FS02 a second Modal -
/// Eigen case CPM-MOD, FS03 a response spectrum case CPM-RSW1 on CPM-MOD, FS04 CPM-RSA on Modal at angle 30, FS06 a
/// nonlinear static case CPM-NLG2 with P-Delta plus large displacements.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Nonlinearity type 512 for P-Delta plus large displacements (FS06's CPM-NLG2; P-Delta alone is 256).</summary>
    const int LargeDisplacementNonlinearity = 512;

    /// <summary>ETABS's Modal of a new model (Seeds/records-etabs.txt) with this file's mass source: for a SAFE 22.7 file with no modal case.</summary>
    Value FirstEigen(List<Value> cases)
    {
        var record = Fresh(SeedRecord("LoadCase@13", "eigen"));
        if (cases.FirstOrDefault()?.Field("MassSourceGuid") is { } source) SetText(record.Field("MassSourceGuid")!, source.Text);
        return record;
    }

    /// <summary>A Modal - Eigen case in ETABS's own file, as ETABS 23.2 saved CPM-MOD (FS02, ModalEigen.SetCase and
    /// SetNumberModes 12 1): the file's own Modal - Eigen case (type 6) with a new name and GUID, no design name, field 7
    /// 0 and field 8 (initial conditions) 0 for NONE, fields 61 and 62 0, not run, and its place as the case index; the
    /// modes in its solution control's MaxModes and MinModes. PRESET keeps -1 in field 8, as the writer's new linear cases.</summary>
    void AddEtabsModalEigenCase(string name, int maxModes, int minModes, bool preset)
    {
        if (maxModes < 1 || minModes < 1 || minModes > maxModes) throw Refused($"a Modal - Eigen case of {maxModes} to {minModes} modes");
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        Unique(cases, 0, name, "load case");
        var template = cases.FirstOrDefault(c => Is(c, "LoadCase", 13) && c.Field("Type")!.Number == EigenType && !c.Items![0].Text.StartsWith('~')
                && c.Items.Count > 62 && c.Items[29].Class == "SolutionControl");
        // A model with Ritz modal cases only (Ahmed's run copy): the Eigen record made from the Ritz one (EdbEdits.EigenFromRitz.cs).
        // A SAFE 22.7 model with no modal case at all: ETABS's own Modal of a new model, with this file's mass source.
        var record = template is not null ? Fresh(template) : IsSafe227 && cases.All(c => c.Field("Type")!.Number != RitzType) ? FirstEigen(cases) : EigenFromRitz(cases);
        var c = record.Items!;
        SetText(c[0], name);
        SetText(c[4], "");
        c[7].Number = 0;
        c[8].Number = preset ? -1 : 0;
        c[61].Number = 0;
        c[62].Number = 0;
        // Fields 53 and 54 (after RunState) count what the template's last run made (W04's Ritz template 1 and 30, a
        // linear case 1 and 1); a new case has none, 0 and 0 as W04's CPM-MOD.
        c[53].Number = 0;
        c[54].Number = 0;
        var control = c[29];
        control.Field("MaxModes")!.Number = maxModes;
        control.Field("MinModes")!.Number = minModes;
        record.Field("RunState")!.Number = 0;
        if (record.Field("HasResults") is { } results) results.Number = 0;
        // Not in a run yet: RunOrder 0 as W04's CPM-MOD (a run copy's template keeps its place in the last run).
        if (record.Field("RunOrder") is { } order) order.Number = 0;
        record.Field("CaseIndex")!.Number = cases.Count;
        cases.Add(record);
        Changed();
    }

    /// <summary>A response spectrum case on a named modal case with each acceleration at its own angle: <see
    /// cref="AddSpectrumCase(string, IReadOnlyList{ValueTuple{string, string, double}}, double, double)"/>, then the modal
    /// case's place from 1 in field 9 (FS03: 4 for CPM-MOD, the fourth case) and each load's angle in degrees, a double
    /// from byte 3 of its field 13 to the end of field 17 (FS04: 30 gave 62 and 64 in fields 16 and 17, 0x403E...).</summary>
    public void AddSpectrumCase(string name, IReadOnlyList<(string Direction, string Function, double Scale, double Angle)> loads, double eccentricity, double damping, string modalCase)
    {
        var modal = ModalCaseIndex(modalCase);
        AddSpectrumCase(name, loads.Select(l => (l.Direction, l.Function, l.Scale)).ToList(), eccentricity, damping);
        var c = List(LoadsSection, LoadCaseList, "load cases").Find(x => x.Items![0].Text == name)!.Items!;
        c[CaseModal].Number = modal;
        var assigned = c[18].Items!;
        for (var i = 0; i < loads.Count; i++)
            if (loads[i].Angle != 0) Across(assigned[i].Items!, SpectrumAngle, 3, Doubles(loads[i].Angle));
        Changed();
    }

    const int SpectrumAngle = 13;

    /// <summary>A nonlinear static case with the Engine's geometric nonlinearity ("None", "P-Delta" or "P-Delta and Large
    /// Displacements"), from zero or from another nonlinear static case: as the P-Delta case, the nonlinearity type then
    /// 512 for large displacements (FS06's CPM-NLG2 differs from the writer's P-Delta case in that field alone).</summary>
    public void AddNonlinearStaticCase(string name, IReadOnlyList<(string Pattern, double Scale)> loads, string geometric, string? initialCase)
    {
        var large = geometric == "P-Delta and Large Displacements";
        if (!large && geometric is not ("None" or "P-Delta")) throw Refused($"a nonlinear static case with geometric nonlinearity {geometric}");
        var pDelta = geometric != "None";
        if (initialCase is null) AddNonlinearStaticCase(name, loads, pDelta);
        else AddNonlinearStaticCase(name, loads, pDelta, initialCase);
        if (!large) return;
        var c = List(LoadsSection, LoadCaseList, "load cases").Find(x => x.Items![0].Text == name)!.Items!;
        c[30].Field("Type")!.Number = LargeDisplacementNonlinearity;
        Changed();
    }

    /// <summary>The place from 1 of the named modal case (Eigen or Ritz), as a case on it keeps it in field 9.</summary>
    int ModalCaseIndex(string modalCase)
    {
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        var at = cases.FindIndex(c => c.Items![0].Text == modalCase);
        if (at < 0) throw new InvalidDataException($"The model has no load case {modalCase}.");
        if (cases[at].Field("Type")!.Number is not (EigenType or RitzType)) throw Refused($"a case on {modalCase}, which is not a modal case");
        return at + 1;
    }
}
