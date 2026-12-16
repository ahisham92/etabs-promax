using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Sap2000;
using CsiProMax.Model;

/// <summary>
/// The every-command test's own steps on a model saved into ETABS's .EDB after each change (rerun 2026-12-16 on 00-base
/// and the run copy): a step that looked at what an earlier, refused, save had left out failed for that refusal, not its
/// own. These run without the saves, so CI runs them.
/// </summary>
static class EdbFcmdTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        // The test saves after a tool that changes the model, and reads the file again before the next one when the save
        // was refused: a tool that only reads looks at the model the Engine holds, so the harness tells them apart.
        yield return ("edb fcmd: the field steps tell a tool that only reads from one that changes the model", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-fcmd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var ctx = new FieldContext(CsiProgram.Etabs, folder, new MemoryEtabs());
                ctx.Offer(CsiProMax.Assistant.Tools.PropertyTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.ExtraTools.All);
                Check(ctx.OnlyReads("property_definitions") && ctx.OnlyReads("extra_definitions"), "property_definitions and extra_definitions only read");
                Check(!ctx.OnlyReads("define_frame_shape") && !ctx.OnlyReads("set_punching_overwrite"), "define_frame_shape and set_punching_overwrite change the model");
                Check(!ctx.OnlyReads("no such tool"), "a tool not offered is not taken to only read");
            }
            finally { Directory.Delete(folder, true); }
        });

        // A nonprismatic section is the Engine's table rows until a save into the .EDB says it as ETABS's
        // NONPRISMATICSECTION lines (EdbSave.NonprismaticLines), as an .EDB read gives it too: its segments are counted in
        // either (00-base, 2026-12-16: the check counted the one placeholder row after the save and failed).
        yield return ("edb fcmd: a nonprismatic section's segments are counted as rows and as ETABS's lines", () =>
        {
            var rows = new StructuralModel();
            var section = new FrameSection { Name = "CPM-NP", Lines = [["SHAPE", "\"Nonprismatic\""]] };
            section.Tables = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Nonprismatic"] = [new() { ["StartSect"] = "A", ["EndSect"] = "A" }, new() { ["StartSect"] = "A", ["EndSect"] = "B" }],
            };
            rows.FrameSections.Add(section);
            Check(ModelerFieldSteps.NonprismaticSegments(rows, "CPM-NP") == 2, "the two rows");

            var lines = new StructuralModel();
            lines.FrameSections.Add(new FrameSection { Name = "CPM-NP", Lines = [["SHAPE", "\"Nonprismatic\""]] });
            lines.Passthrough.Add(new RawSection
            {
                Heading = "NONPRISMATIC SECTIONS",
                Lines =
                [
                    "  NONPRISMATICSECTION \"CPM-NP\"  STARTSEC \"A\"  ENDSEC \"A\"  VLENGTH  1 VARI3 \"PARABOLIC\"  VARI2 \"LINEAR\"",
                    "  NONPRISMATICSECTION \"CPM-NP\"  STARTSEC \"A\"  ENDSEC \"B\"  VLENGTH  1 VARI3 \"LINEAR\"  VARI2 \"LINEAR\"",
                    "  NONPRISMATICSECTION \"CPM-NP2\"  STARTSEC \"A\"  ENDSEC \"B\"  FLENGTH  2.5 VARI3 \"CUBIC\"  VARI2 \"LINEAR\"",
                ],
            });
            Check(ModelerFieldSteps.NonprismaticSegments(lines, "CPM-NP") == 2, "the two lines of CPM-NP, not CPM-NP2's");
            Check(ModelerFieldSteps.NonprismaticSegments(lines, "CPM-NONE") == 0, "no section, no segment");
        });

        // The SAP2000 objects' bay (a cable, tendon, links and a solid between two levels): on the run copy the joint next
        // along a row had nothing above it, and no bay was found (2026-12-16). The corners are joints of both levels.
        yield return ("edb fcmd: a bay of four joints with four above them is found past a joint with nothing above it", () =>
        {
            var points = new List<PointRow>();
            void Add(double x, double y, double z) => points.Add(new PointRow($"{points.Count + 1}", x, y, z));
            foreach (var (x, y) in new[] { (0.0, 0.0), (3, 0), (6, 0), (0, 5), (6, 5) }) Add(x, y, 0);
            foreach (var (x, y) in new[] { (0.0, 0.0), (6, 0), (0, 5), (6, 5) }) Add(x, y, 3);
            Add(2, 2, 1.5); // a joint between the levels, over no corner
            var zs = points.Select(p => Math.Round(p.Z, 6)).Distinct().OrderBy(z => z).ToList();
            var (bay, up) = SapObjectsRoundTrip.Bay(points, zs);
            Check(bay is not null, "no bay found");
            Check(up == 3, $"the bay's top is at {up}, not 3");
            var corners = bay!.Select(p => (p[0], p[1], p[2])).ToList();
            Check(corners.SequenceEqual([(0.0, 0.0, 0.0), (6.0, 0.0, 0.0), (0.0, 5.0, 0.0), (6.0, 5.0, 0.0)]), "not the bay 0-6 by 0-5: " + string.Join(" ", corners));

            // A model with no four joints over four others has none.
            var flat = points.Where(p => p.Z == 0).ToList();
            Check(SapObjectsRoundTrip.Bay(flat, [0.0]).Bay is null, "a bay on one level");
        });
    }
}
