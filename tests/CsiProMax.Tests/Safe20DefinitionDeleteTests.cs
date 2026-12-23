using CsiProMax.ProgramFiles;

/// <summary>
/// define_spring delete and define_section_cut delete on SAFE 20.1's own .FDB (the point spring or section cut taken out
/// of its list, the exact undoing of one put in), and a material's damping and notes and the merge tolerance, fields of
/// SAFE 20.1's own records (every-option rerun on SAFE 20.1's RC-PN, Ahmed 2026-12-17: "delete
/// point spring CPM-PS is not written into SAFE 20.1's own file by the Engine yet").
/// </summary>
static class Safe20DefinitionDeleteTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.1 .FDB: a point spring or section cut deleted, a material's damping and notes and the merge tolerance are steps written into its own file", () =>
        {
            Check(EdbSave.Safe20Derived("delete point spring CPM-PS"), "a point spring deleted");
            Check(EdbSave.Safe20Derived("delete section cut CPM-SC"), "a section cut deleted");
            Check(EdbSave.Safe20Writes("add point spring CPM-PS") && EdbSave.Safe20Derived("add section cut CPM-SC on group G"), "adding them, as before");
            Check(EdbSave.Safe20Derived("material CPM-S355: modal damping 0.02") && EdbSave.Safe20Derived("material CPM-S355: notes \"CPM field test steel\""), "a material's damping and notes");
            Check(EdbSave.Safe20Derived("merge tolerance 0.0013"), "the merge tolerance");
            // A frame section's notes too, since Ehab's sec-steel-i-2.FDB shows them (2026-12-23).
            Check(EdbSave.Safe20Derived("frame section CPM-W: notes \"field check\"") && !EdbSave.Safe20Derived("rebar size CPM16: notes \"x\""), "a material's and a frame section's notes only");
            Check(!EdbSave.Safe20Derived("delete line spring CPM-LS") && !EdbSave.Safe20Writes("delete line spring CPM-LS"), "only the point spring and section cut");
        });
    }
}
