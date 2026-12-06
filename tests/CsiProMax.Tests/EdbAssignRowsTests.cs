using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Assign > Frame, Shell and Joint rows of ETABS's own assignment tables (the .e2k has no word for them), saved by the
/// Engine straight into Ahmed's run copy's .EDB (every-button test 2026-12-06 08:15 UTC refused them on frame B608, area
/// F32 and joint 546). Each case is the every-button test's own tool call, on a fresh copy of the run copy, then a save:
/// it must be written and read back as the Engine's model. Needs CPM_BIG_TEST.
/// </summary>
static class EdbAssignRowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");
        const string Beam = "\"B608@LVL 03-TOC\"", Floor = "\"F32@LVL 02-TOC\"";
        // Request 19 (2026-12-06): ETABS 23.2's own saves of the run copy with one change on F32; the Engine's save of the same
        // change, made on ETABS's resave of the run copy (R00), must be that file field by field (mesh and the save counter aside).
        var saves = Path.Combine(folder, "etabs-saves", "run-copy");
        foreach (var (file, json) in new[]
        {
            ("A09-area-material-overwrite", "{\"objects\":[" + Floor + "],\"tables\":{\"Area Assignments - Material Overwrites\":[{\"Material\":\"C 50MPa\"}]}}"),
            ("A10-area-local-axis-30", "{\"objects\":[" + Floor + "],\"tables\":{\"Area Assignments - Local Axes\":[{\"Angle\":\"30\"}]}}"),
            ("A11-auto-edge-constraint-no-api", "{\"objects\":[" + Floor + "],\"tables\":{\"Area Assignments - Auto Edge Constraints\":[{\"Constraint\":\"No\"}]}}"),
        })
            if (File.Exists(Path.Combine(saves, file + ".EDB")))
                yield return ($"edb assign rows: {file} written as ETABS saved it", () =>
                {
                    var work = Path.Combine(Path.GetTempPath(), "cpm-assign-rows-" + Guid.NewGuid().ToString("N") + ".EDB");
                    File.Copy(Path.Combine(saves, "R00-resave-unchanged.EDB"), work, overwrite: true);
                    var run = Path.Combine(Path.GetTempPath(), "cpm-assign-rows-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(run);
                    try
                    {
                        var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                        engine.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                        var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, run, engine);
                        ctx.Offer(CsiProMax.Assistant.Tools.PropertyTools.All);
                        ctx.Call("assign_shell_data", json);
                        Check(engine.SaveIntoOpenedFile() is not null, "nothing saved");
                        var mesh = new[] { "/Shell@30/96", "/Shell@30/98", "/Shell@30/100", "/NumMeshPoints", "/NumMeshElements", "/S_FrameAutoMesh@1/" };
                        var left = ProgramFileDiff.Of(ProgramModel.Open(work), ProgramModel.Open(Path.Combine(saves, file + ".EDB")), new HashSet<int> { 9, 10, 11 })
                            .Where(d => !(d.Section == 1 && d.Path.EndsWith("/ProjectInformation@6/14")) && !mesh.Any(d.Path.Contains))
                            // The same 557 shear wall design records R23, R24 and R32 carry: ETABS's own from a PC session, not the edit.
                            .Where(d => !(d.Section == 8 && d.Path.Contains("/WallSection/")))
                            .Where(d => !(double.TryParse(d.Ours, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var o)
                                && double.TryParse(d.Theirs, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)
                                && Math.Abs(o - t) <= 4e-16 * Math.Max(1, Math.Max(Math.Abs(o), Math.Abs(t))))).ToList();
                        Check(left.Count == 0, $"{left.Count} differences, first {string.Join("; ", left.Take(5).Select(d => $"{d.Section}{d.Path}: {d.Ours} | {d.Theirs}"))}");
                    }
                    finally { File.Delete(work); Directory.Delete(run, true); }
                });
        var cases = new (string Name, (string Tool, string Json)[] Calls)[]
        {
            ("partial fixity springs on a pinned beam", [("assign_frame_data", "{\"objects\":[" + Beam + "],\"release_i\":[\"M3\"],\"release_j\":[\"M3\"]}"),
                ("assign_frame_data", "{\"objects\":[" + Beam + "],\"partial_fixity\":{\"M3I\":5000,\"M3J\":5000}}")]),
            ("insertion point mirror and joint offsets", [("assign_frame_data", "{\"objects\":[" + Beam + "],\"cardinal\":8}"),
                ("assign_frame_data", "{\"objects\":[" + Beam + "],\"tables\":{\"Frame Assignments - Insertion Point\":[{\"Mirror2\":\"Yes\",\"OffsetCSys\":\"Global\",\"ZI\":\"0.05\",\"ZJ\":\"0.05\"}]}}")]),
            ("a concrete beam's ACI 318-08 overwrite", [("assign_frame_data", "{\"objects\":[" + Beam + "],\"tables\":{\"Concrete Beam Overwrites - ACI 318-08\":[{\"LLRF\":\"0.8\"}]}}")]),
            ("a frame's added mass and output stations", [("assign_frame_data", "{\"objects\":[" + Beam + "],\"tables\":{\"Frame Assignments - Additional Mass\":[{\"AddedMass\":\"0.05\"}],\"Frame Assignments - Output Stations\":[{\"StationOpt\":\"Min Stations\",\"MinStations\":\"7\"}]}}")]),
            ("an area's added mass", [("assign_shell_data", "{\"objects\":[" + Floor + "],\"tables\":{\"Area Assignments - Additional Mass\":[{\"AddedMass\":\"0.02\"}]}}")]),
            ("an area's edge release (SAP2000's table) and auto edge constraint", [("assign_shell_data", "{\"objects\":[" + Floor + "],\"tables\":{\"Area Edge Release Assignments\":[{\"Edge\":\"1\",\"ReleasedDOF\":\"Moment\",\"StiffRot\":\"0\"}],\"Area Assignments - Auto Edge Constraints\":[{\"Constraint\":\"Yes\"}]}}")]),
            ("an area's local axes row (SAP2000's form) as the area's angle", [("assign_shell_data", "{\"objects\":[" + Floor + "],\"tables\":{\"Area Assignments - Local Axes\":[{\"Angle\":\"30\"}]}}")]),
            ("a joint's added mass", [("assign_joint_data", "{\"objects\":[\"546@Base\"],\"tables\":{\"Joint Assignments - Additional Mass\":[{\"MassXY\":\"1.5\",\"MassZ\":\"0\"}]}}")]),
            ("a joint panel zone (SAP2000's table)", [("assign_joint_data", "{\"objects\":[\"546@Tunnel ROOF\"],\"tables\":{\"Joint Panel Zone Assignments\":[{\"PZFrom\":\"Elastic\",\"DoublerPl\":\"0\",\"PZConnect\":\"Beams to Other Objects\",\"AxesFrom\":\"Column\"}]}}")]),
        };
        foreach (var (name, calls) in cases)
            yield return ($"edb assign rows: {name} on the run copy is written into the .EDB", () =>
            {
                var work = Path.Combine(Path.GetTempPath(), "cpm-assign-rows-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(copy, work, overwrite: true);
                var run = Path.Combine(Path.GetTempPath(), "cpm-assign-rows-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(run);
                try
                {
                    var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                    engine.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                    var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, run, engine);
                    ctx.Offer(CsiProMax.Assistant.Tools.EtabsTools.All); ctx.Offer(CsiProMax.Assistant.Tools.ModelerTools.All); ctx.Offer(CsiProMax.Assistant.Tools.ProgramTools.Modeler); ctx.Offer(CsiProMax.Assistant.Tools.PropertyTools.All);
                    foreach (var (tool, json) in calls) ctx.Call(tool, json);
                    var said = engine.SaveIntoOpenedFile();
                    Check(said is not null, "nothing saved");
                    // A second save has nothing left to write: the file holds the Engine's rows.
                    var again = engine.SaveIntoOpenedFile();
                    Check(again is null || again.Contains("already holds", StringComparison.Ordinal), "the next save wrote again: " + again);
                }
                finally { File.Delete(work); Directory.Delete(run, true); }
            });
    }
}
