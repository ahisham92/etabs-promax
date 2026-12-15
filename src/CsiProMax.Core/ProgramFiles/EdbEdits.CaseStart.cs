namespace CsiProMax.ProgramFiles;

/// <summary>
/// A nonlinear static case that starts from another (Define > Load Cases > Initial Conditions "Continue from State at End
/// of Nonlinear Case"), as ETABS 23.2 saved NL2 starting from NL1 through its API (SetInitialCase, G5a-nl-chain of
/// edb-older-versions/samples/deletes, 2026-12-05): the record is NL1's in every field but its name, GUID, index and field
/// 8, which holds the place of the case it starts from (5 for NL1, from 1 in the list) where a case from zero has 0.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Adds a nonlinear static case of load patterns as <see cref="AddNonlinearStaticCase(string, IReadOnlyList{ValueTuple{string, double}}, bool)"/>
    /// does, starting from the nonlinear static case <paramref name="initialCase"/> the file has (or that this save added
    /// before it). Only a nonlinear static case to start from is learnt (G5a); a staged construction or other case is
    /// refused by name.</summary>
    public void AddNonlinearStaticCase(string name, IReadOnlyList<(string Pattern, double Scale)> loads, bool pDelta, string initialCase)
    {
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        var at = cases.FindIndex(c => c.Items?[0].Text == initialCase);
        if (at < 0) throw new InvalidDataException($"The model has no load case {initialCase}.");
        if (cases[at].Field("Type")?.Number != NonlinearStaticType)
            throw Refused($"a nonlinear static case starting from {initialCase}, which is not a nonlinear static case (only a start from a nonlinear static case is learnt from {Model.File.Program.Trim()}'s own saves)");
        AddNonlinearStaticCase(name, loads, pDelta);
        List(LoadsSection, LoadCaseList, "load cases")[^1].Items![CaseInitial].Number = at + 1;
        Changed();
    }
}
