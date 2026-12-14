using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Punching shear overwrites into the .EDB (set_punching_overwrite, tonight's checklist 2026-12-14): no save of ETABS 23.2
/// shows the joint's punching record with an overwrite set (ETABS 23.2 Plus cannot set Edge, User or Studs; Ehab's
/// ETABS 20.0.0 saves U2a-U2c hold PunchResult@1, not 23.2's PunchResult@3), so the save plan refuses the lines by name.
/// </summary>
static class EdbPunchingTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        // The exact line the Engine wrote on the run copy (CHECKLIST.tsv, 2026-12-14).
        yield return ("edb save punching: an overwrite line is refused by name, with its point and story", () =>
        {
            var r = EdbSave.PunchingRefusal("only in the Engine: PUNCHINGSHEAROVERWRITES \"91\" \"CPM-Roof\" CHECK \"Program Determined\" LOCTYPE \"Edge\" PERIMETER \"User Perimeter\" EFFDEPTH \"Auto\" REINFTYPE \"Stud Rails\" REINFPAT \"Radial\" REINFFY 420 REINFDIA 10 REINFSPCG 80");
            Check(r is not null && r.StartsWith("the punching shear overwrite at point 91 on CPM-Roof (CHECK", StringComparison.Ordinal) && r.Contains("LOCTYPE \"Edge\"") && r.Contains("ETABS 23.2"), r ?? "null");
            var p = EdbSave.PunchingRefusal("only in the Engine: PUNCHINGSHEARPERIMETER \"91\" \"CPM-Roof\" POINTNUM 1 X -300 Y -300 RADIUS 0");
            Check(p is not null && p.StartsWith("the user punching perimeter at point 91 on CPM-Roof", StringComparison.Ordinal), p ?? "null");
            Check(EdbSave.PunchingRefusal("only in the Engine: FRAMESECTION \"A\"") is null, "another line taken as punching");
            Check(EdbSave.PunchingRefusal("only in the file: PUNCHINGSHEAROVERWRITES \"91\" \"CPM-Roof\"") is null, "a file's line taken as the Engine's");
        });

        // On 00-base (the small model of tonight's captures), when it is on this machine: the save refuses with that reason.
        const string small = "/tmp/models/etabs-small-00-base.EDB";
        if (File.Exists(small))
            yield return ("edb save punching: set_punching_overwrite on 00-base is refused by name", () =>
            {
                var model = EdbSave.Open(small);
                var story = model.Stories[^1].Name;
                var point = model.Points[0].Name;
                SlabDefs.SetPunching(model, new SlabDefs.Punching(point, story, Location: "Edge", Perimeter: [[-300, -300], [300, -300], [300, 300], [-300, 300]], Reinforcement: "Stud Rails", Fy: 420, Diameter: 10, Spacing: 80));
                var output = Path.Combine(Path.GetTempPath(), "cpm-punching-refused.EDB");
                var r = EdbSave.Save(small, model, output);
                File.Delete(output);
                Check(!r.Written, "written");
                Check(r.Refused.Any(x => x.StartsWith($"the punching shear overwrite at point {point} on {story}", StringComparison.Ordinal))
                    && r.Refused.Any(x => x.StartsWith($"the user punching perimeter at point {point}", StringComparison.Ordinal))
                    && !r.Refused.Any(x => x.Contains("PUNCHING") && x.Contains("is not written into the .EDB yet")), string.Join(" | ", r.Refused));
            });
    }
}
