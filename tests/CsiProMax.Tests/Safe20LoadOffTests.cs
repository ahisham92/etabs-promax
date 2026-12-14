using CsiProMax.ProgramFiles;

/// <summary>
/// A load taken off a slab or a frame is written into SAFE 20.1's own file, proven by the save's read back as every derived
/// step is: set_loads, assign_object_loads (delete existing) and paste_object_loads on SAFE 20.1's RC-PN were refused for it
/// (every-option test, Ehab 2026-12-14).
/// </summary>
static class Safe20LoadOffTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.1 .FDB: a load taken off an area or a frame is a step its own file takes", () =>
        {
            Check(EdbSave.Safe20Derived("area F1 at Story1: load off (TYPE \"UNIFF\" DIR \"GRAV\" LC \"Dead\" FVAL 0.138888888888889)"), "an area's uniform load off");
            Check(EdbSave.Safe20Derived("frame B1 at Story1: load off (TYPE \"UNIFF\" DIR \"GRAV\" LC \"Dead\" FVAL 1)"), "a frame's load off");
            Check(!EdbSave.Safe20Derived("area F1 at Story1: load TYPE \"TEMP\" LC \"Dead\" T 0 TEMPGRAD 0.5"), "a temperature gradient on an area is not proven yet");
        });
    }
}
