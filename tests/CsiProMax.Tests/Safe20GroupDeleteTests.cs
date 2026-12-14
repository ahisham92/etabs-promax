using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>A group deleted from SAFE 20.1's own file as SAFE 20.1 deleted PunchingCheck (Ehab's one-change save
/// group-delete.FDB of SAFE 20's RC-PN example, branch ehab/safe20-own-saves, 2026-12-14; he handed group deletes to us
/// on issue 784). Needs CPM_SAFE20_OWN = the saves folder (not in the repository).</summary>
static class Safe20GroupDeleteTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe20 group delete: deleting a group is a SAFE 20.1 step only", () =>
        {
            Check(EdbSave.Safe20Writes("delete group PunchingCheck"), "group deletes are not a SAFE 20.1 step");
            Check(!EdbSave.SafeWrites("delete group PunchingCheck"), "group deletes were taken as proven on SAFE 23's files");
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        var theirs = Path.Combine(folder, "group-delete.FDB");
        if (!File.Exists(start) || !File.Exists(theirs)) yield break;

        yield return ("safe20 group delete: PunchingCheck deleted from SAFE 20.1's RC-PN as SAFE 20.1 deleted it", () =>
        {
            var text = E2kWriter.Write(EdbSave.Open(start)).Split('\n').Where(l => !l.TrimStart().StartsWith("GROUP  \"PunchingCheck\"", StringComparison.Ordinal)).ToList();
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-group-delete.FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", text)), output);
                Check(r.Written && r.Edits.Contains("delete group PunchingCheck"), "not written: " + string.Join(" | ", r.Refused));
                // SAFE's own save cleared the base's results and redrew its views (sections 1, 6, 8 to 11): the groups are what count.
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 1, 6, 8, 9, 10, 11 });
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(output); }
        });

        // A group renamed in the Engine reaches the file as the old group taken off and the new one made with the same
        // members, as SAFE 20.1's own Group Definitions table import did it (group-rename.FDB: "Group PunchingCheck was
        // deleted", the new record in its place); here its members are kept, as the Engine's rename keeps them.
        yield return ("safe20 group delete: PunchingCheck renamed CPM-GR (deleted, then made again with its 16 joints and 16 frames)", () =>
        {
            var text = E2kWriter.Write(EdbSave.Open(start)).Replace("GROUP  \"PunchingCheck\"", "GROUP  \"CPM-GR\"");
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-group-rename.FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(text), output);
                Check(r.Written && r.Edits.Contains("delete group PunchingCheck") && r.Edits.Any(e => e.StartsWith("add group CPM-GR", StringComparison.Ordinal)), "not written: " + string.Join(" | ", r.Refused) + " / " + string.Join(" | ", r.Edits));
                var groups = ProgramModel.Open(output).Section(7).Items![0].Items!;
                Check(groups.Count == 2 && groups[1].Field("Name")!.Text == "CPM-GR" && groups[1].Field("NPoints")!.Number == 16 && groups[1].Field("NLines")!.Number == 16 && groups.All(g => g.Items![45].Number == 2),
                    "the groups are not All and CPM-GR with 16 joints and 16 frames");
            }
            finally { File.Delete(output); }
        });

        yield return ("safe20 group delete: the group of everything is refused by name", () =>
        {
            var model = ProgramModel.Open(start);
            try { new EdbEdits(model).DeleteGroup("All"); throw new Exception("All was deleted"); }
            catch (Exception e) when (e.Message.Contains("group of everything", StringComparison.Ordinal)) { }
        });
    }
}
