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

/// <summary>Scratch: CPM_EDB_DIFF="a.EDB|b.EDB;..." prints the record differences of each pair (learning layouts).</summary>
static class EdbDiffScratch
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_DIFF") is not { Length: > 0 } pairs) yield break;
        yield return ("edb diff scratch", () =>
        {
            foreach (var pair in pairs.Split(';'))
            {
                var (a, b) = (pair.Split('|')[0], pair.Split('|')[1]);
                Console.WriteLine($"=== {Path.GetFileName(a)} -> {Path.GetFileName(b)}");
                try {
                foreach (var d in ProgramFileDiff.Of(ProgramModel.Open(ProgramFile.Read(a)), ProgramModel.Open(ProgramFile.Read(b)), new HashSet<int> { 11 }).Where(d => !d.Path.EndsWith("/Color") && !d.Path.EndsWith("/J") && !d.Path.Contains("AutoMesh") && !d.Path.Contains("/Tower@3/") && !d.Path.Contains("/Curve/") && !d.Path.EndsWith("/127/1") && !System.Text.RegularExpressions.Regex.IsMatch(d.Path, "Shell@30/58$")).Take(300))
                    Console.WriteLine($"  s{d.Section} {d.Path}: {d.Ours} | {d.Theirs}");
                } catch (Exception ex) { Console.WriteLine("  ERROR " + ex.Message); }
            }
        });
    }
}

static class EdbBlobScratch
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_BLOB") is not { Length: > 0 } pair) yield break;
        yield return ("edb blob scratch", () =>
        {
            var (a, b) = (pair.Split('|')[0], pair.Split('|')[1]);
            Value? Find(Value v, string path) { foreach (var s in path.Split('/', StringSplitOptions.RemoveEmptyEntries)) { v = v.Items!.First(x => (x.Name ?? "") == s || x.Class + "@" + x.Format == s || false) ; } return v; }
            var (ma, mb) = (ProgramModel.Open(ProgramFile.Read(a)), ProgramModel.Open(ProgramFile.Read(b)));
            var va = ma.Section(10).Field("AutoDB")!.Field("Model")!.Items![878]; var vb = mb.Section(10).Field("AutoDB")!.Field("Model")!.Items![878];
            Console.WriteLine($"{va.Kind} {va.Bytes?.Length} {va.Text?.Length} | {vb.Kind} {vb.Bytes?.Length} {vb.Text?.Length}");
            var (ba, bb) = (va.Bytes ?? System.Text.Encoding.UTF8.GetBytes(va.Text ?? ""), vb.Bytes ?? System.Text.Encoding.UTF8.GetBytes(vb.Text ?? ""));
            File.WriteAllBytes("/tmp/blobA.bin", ba); File.WriteAllBytes("/tmp/blobB.bin", bb);
        });
    }
}

static class EdbRawScratch
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_RAW") is not { Length: > 0 } pair) yield break;
        yield return ("edb raw scratch", () =>
        {
            var (a, b) = (ProgramFile.Read(pair.Split('|')[0]), ProgramFile.Read(pair.Split('|')[1]));
            var n = Math.Min(a.Sections!.Length, b.Sections!.Length);
            for (var i = 0; i < n; i++)
            {
                var (x, y) = (a.Section(i).ToArray(), b.Section(i).ToArray());
                var same = x.AsSpan().SequenceEqual(y);
                Console.WriteLine($"section {i}: {x.Length} | {y.Length} {(same ? "same" : "DIFF")}");
                File.WriteAllBytes($"/tmp/rawA{i}.bin", x); File.WriteAllBytes($"/tmp/rawB{i}.bin", y);
            }
        });
    }
}

static class EdbDumpScratch
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_DUMP") is not { Length: > 0 } spec) yield break;
        yield return ("edb dump scratch", () =>
        {
            var p = spec.Split('|');
            foreach (var l in ProgramFileDiff.Dump(ProgramModel.Open(ProgramFile.Read(p[0])), int.Parse(p[1]), p[2])) Console.WriteLine(l);
        });
    }
}
