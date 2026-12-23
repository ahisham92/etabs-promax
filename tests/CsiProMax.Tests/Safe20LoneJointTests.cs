using CsiProMax.ProgramFiles;

/// <summary>
/// merge_joints on SAFE 20.1's own .FDB: the joint merged away, with nothing standing on it, is taken out with its plan
/// point, the exact undoing of a lone joint put in (every-option rerun on SAFE 20.1's RC-PN, Ahmed 2026-12-17: "joint 102
/// at Story1: taken out (nothing stands on it) is not written into SAFE 20.1's own file by the Engine yet").
/// </summary>
static class Safe20LoneJointTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.1 .FDB: a lone joint taken out is a step written into its own file, as one put in is", () =>
        {
            Check(EdbSave.Safe20Derived("joint 102 at Story1: taken out (nothing stands on it)"), "a lone joint taken out");
            Check(EdbSave.Safe20Derived("joint 102 at Story1"), "a lone joint put in, as before");
            Check(!EdbSave.Safe20Derived("joint 102 at Story1: taken out (a column stands on it)"), "only a joint nothing stands on");
            Check(EdbSave.Safe20Derived("group PunchingCheck: 1 new member(s) added"), "a joint made again by Undo goes back into its group (delete_objects frames, saved, then undone)");
        });
    }
}
