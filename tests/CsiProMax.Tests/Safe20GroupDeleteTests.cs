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
            Check(EdbSave.Safe20Writes("rename group PunchingCheck to CPM-GR") && !EdbSave.SafeWrites("rename group PunchingCheck to CPM-GR"), "group renames are not a SAFE 20.1 step only");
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

        // A group renamed in the Engine is renamed in place, as SAFE 20.1's own Group Definitions form did it (Ehab's
        // window save group-rename-form.FDB, 2026-12-15): the Name field alone; its GUID, colour and members kept.
        var form = Path.Combine(folder, "group-rename-form.FDB");
        if (File.Exists(form))
            yield return ("safe20 group delete: PunchingCheck renamed CPM-GR in place, as SAFE 20.1's Group Definitions form saved it", () =>
            {
                var text = E2kWriter.Write(EdbSave.Open(start)).Replace("GROUP  \"PunchingCheck\"", "GROUP  \"CPM-GR\"");
                var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-group-rename.FDB");
                try
                {
                    var r = EdbSave.Save(start, E2kReader.Read(text), output);
                    Check(r.Written && r.Edits.Where(e => !e.StartsWith("results cleared", StringComparison.Ordinal)).SequenceEqual(["rename group PunchingCheck to CPM-GR"]), "not written as a rename: " + string.Join(" | ", r.Refused) + " / " + string.Join(" | ", r.Edits));
                    // His save also kept the 16 joints he had selected in the window (section 3's Selected flags) and redrew
                    // its views (sections 1, 6, 8 to 11): the rest must be the same.
                    var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(form), new HashSet<int> { 1, 6, 8, 9, 10, 11 })
                        .Where(d => !(d.Section == 3 && d.Path.EndsWith("/Selected", StringComparison.Ordinal))).ToList();
                    Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
                }
                finally { File.Delete(output); }
            });

        // The middle group renamed (Ehab's group-middle-base.FDB, groups All, PunchingCheck, CPM-G9; group-middle-rename.FDB,
        // PunchingCheck renamed CPM-GR in Define > Group Definitions, 2026-12-15): the Name field alone, CPM-G9 untouched.
        var middleBase = Path.Combine(folder, "group-middle-base.FDB");
        var middleRenamed = Path.Combine(folder, "group-middle-rename.FDB");
        if (File.Exists(middleBase) && File.Exists(middleRenamed))
            yield return ("safe20 group delete: the middle group PunchingCheck renamed CPM-GR in place, as SAFE 20.1's form saved it", () =>
            {
                var text = E2kWriter.Write(EdbSave.Open(middleBase)).Replace("GROUP  \"PunchingCheck\"", "GROUP  \"CPM-GR\"");
                var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-group-middle-rename.FDB");
                try
                {
                    var r = EdbSave.Save(middleBase, E2kReader.Read(text), output);
                    Check(r.Written && r.Edits.Where(e => !e.StartsWith("results cleared", StringComparison.Ordinal)).SequenceEqual(["rename group PunchingCheck to CPM-GR"]), "not written as a rename: " + string.Join(" | ", r.Refused) + " / " + string.Join(" | ", r.Edits));
                    var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(middleRenamed), new HashSet<int> { 1, 6, 8, 9, 10, 11 })
                        .Where(d => !(d.Section == 3 && d.Path.EndsWith("/Selected", StringComparison.Ordinal))).ToList();
                    Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
                }
                finally { File.Delete(output); }
            });

        // Members put into and taken out of a group SAFE 20.1's file has: its frames are of SAFE 20.1's own format (14),
        // not ETABS 23.2's 17, so the members are found as AddGroup finds them (SAFE every-command test, assign_group_data
        // on RC-PN refused "a Frame of format 14", Ahmed 2026-12-17).
        yield return ("safe20 group delete: a frame taken out of PunchingCheck and put back, in SAFE 20.1's own frames", () =>
        {
            var lines = E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
            var member = lines.First(l => l.TrimStart().StartsWith("GROUP  \"PunchingCheck\"  LINE", StringComparison.Ordinal));
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-group-members.FDB");
            var again = Path.Combine(Path.GetTempPath(), "cpm-safe20-group-members-2.FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", lines.Where(l => l != member))), output);
                Check(r.Written && r.Edits.Any(e => e.Contains("member(s) taken out", StringComparison.Ordinal)), "not taken out: " + string.Join(" | ", r.Refused));
                var back = CsiProMax.Model.GroupDefs.Groups(EdbSave.Open(output)).Single(g => g.Name == "PunchingCheck");
                Check(back.Members.Count(x => x.Type == "LINE") == 15, $"PunchingCheck holds {back.Members.Count(x => x.Type == "LINE")} lines, not 15");
                var r2 = EdbSave.Save(output, E2kReader.Read(string.Join("\n", lines)), again);
                Check(r2.Written && r2.Edits.Any(e => e.Contains("member(s) added", StringComparison.Ordinal)), "not put back: " + string.Join(" | ", r2.Refused));
                Check(CsiProMax.Model.GroupDefs.Groups(EdbSave.Open(again)).Single(g => g.Name == "PunchingCheck").Members.Count(x => x.Type == "LINE") == 16, "PunchingCheck did not get its 16 lines back");
            }
            finally { File.Delete(output); File.Delete(again); }
        });

        yield return ("safe20 group delete: renaming the group of everything, or to a name taken, is refused by name", () =>
        {
            var model = ProgramModel.Open(start);
            try { new EdbEdits(model).RenameGroup("All", "X"); throw new Exception("All was renamed"); }
            catch (Exception e) when (e.Message.Contains("group of everything", StringComparison.Ordinal)) { }
            try { new EdbEdits(model).RenameGroup("PunchingCheck", "all"); throw new Exception("renamed to a name taken"); }
            catch (Exception e) when (e.Message.Contains("another group has it", StringComparison.Ordinal)) { }
        });

        yield return ("safe20 group delete: the group of everything is refused by name", () =>
        {
            var model = ProgramModel.Open(start);
            try { new EdbEdits(model).DeleteGroup("All"); throw new Exception("All was deleted"); }
            catch (Exception e) when (e.Message.Contains("group of everything", StringComparison.Ordinal)) { }
        });
    }
}
