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

    // A shell's mesh (fields 96 to 100): ETABS's API-only saves kept the run copy's, the Engine's save clears it as ETABS
    // does when a model is unlocked, so ETABS meshes again on opening.
    static readonly System.Text.RegularExpressions.Regex Mesh = new(@"/Shell@30/(96|98|100|NumMeshPoints|NumMeshElements)(/|$)");

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");
        const string Beam = "\"B608@LVL 03-TOC\"", Floor = "\"F32@LVL 02-TOC\"";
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
            ("an area's material overwrite", [("assign_shell_data", "{\"objects\":[" + Floor + "],\"tables\":{\"Area Assignments - Material Overwrites\":[{\"Material\":\"C 50MPa\"}]}}")]),
            ("an area's local axis angle", [("assign_shell_data", "{\"objects\":[" + Floor + "],\"tables\":{\"Area Assignments - Local Axes\":[{\"Angle\":\"30\"}]}}")]),
            ("a joint's added mass", [("assign_joint_data", "{\"objects\":[\"546@Base\"],\"tables\":{\"Joint Assignments - Additional Mass\":[{\"MassXY\":\"1.5\",\"MassZ\":\"0\"}]}}")]),
            ("a joint panel zone (SAP2000's table)", [("assign_joint_data", "{\"objects\":[\"546@Tunnel ROOF\"],\"tables\":{\"Joint Panel Zone Assignments\":[{\"PZFrom\":\"Elastic\",\"DoublerPl\":\"0\",\"PZConnect\":\"Beams to Other Objects\",\"AxesFrom\":\"Column\"}]}}")]),
        };
        // The Engine's file against ETABS 23.2's own save of the same change (request 19, 2026-12-06: A09 area 2 = F32 None to
        // C 50MPa, A10 its local axis 60 to 30, each through the API on a fresh run copy): the objects and the project
        // information must come out as ETABS wrote them.
        var saves = Path.Combine(folder, "etabs-saves", "run-copy");
        foreach (var (save, table, row) in new[] { ("A09-area-material-overwrite", EdbModel.AreaMaterialTable, ("Material", "C 50MPa")), ("A10-area-local-axis-30", EdbModel.AreaAxesTable, ("Angle", "30")) })
            if (File.Exists(Path.Combine(saves, save + ".EDB")))
                yield return ($"edb assign rows: {table} on F32 is ETABS's save {save}", () =>
                {
                    var output = Path.Combine(Path.GetTempPath(), "cpm-area-rows-" + Guid.NewGuid().ToString("N") + ".EDB");
                    try
                    {
                        var target = EdbSave.Open(copy);
                        var a = target.AreaAssigns.First(x => x.Label == "F32" && x.Story == "LVL 02-TOC");
                        (a.Tables ??= new())[table] = [new() { [row.Item1] = row.Item2 }];
                        var r = EdbSave.Save(copy, target, output);
                        Check(r.Written, "not saved: " + string.Join("; ", r.Refused));
                        var diff = ProgramFileDiff.Of(ProgramModel.Open(ProgramFile.Read(output)), ProgramModel.Open(ProgramFile.Read(Path.Combine(saves, save + ".EDB"))))
                            .Where(d => d.Path.StartsWith("/2/", StringComparison.Ordinal) && !Mesh.IsMatch(d.Path)).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}").ToList();
                        Check(diff.Count == 0, "differs from ETABS's save: " + string.Join("; ", diff.Take(12)));
                        var back = EdbSave.Open(output).AreaAssigns.First(x => x.Label == "F32" && x.Story == "LVL 02-TOC");
                        Check(table == EdbModel.AreaAxesTable ? back.Extra.SelectMany(l => l).SkipWhile(w => w != "ANG").Skip(1).FirstOrDefault() == "30"
                            : AssignTables.Row(back, table).GetValueOrDefault("Material") == "C 50MPa", "read back: " + string.Join(" ", back.Extra.SelectMany(l => l)));
                    }
                    finally { File.Delete(output); }
                });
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
