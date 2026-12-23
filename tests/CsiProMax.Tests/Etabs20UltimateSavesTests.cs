using CsiProMax.ProgramFiles;

/// <summary>
/// The four edits of Ehab's ETABS 20.0 Ultimate saves (branch ehab/ultimate-saves, etabs/saves/ultimate, issue 802,
/// 2026-12-14; Ahmed 2026-12-21 "proceed with what Ehab gave you"), each a fresh import of 00-base with one change through
/// ETABS's own table: U1a a beam's connection type, U2a punching Edge 1, U2b a user perimeter, U2c stud rails. The saves
/// differ from each other only in those records (and colours, the save log and the table's own flags on every joint, which
/// U2a-U2c share), so each edit is proven by applying it to one save and getting the other save's records. Needs
/// CPM_ETABS20_ULT = the saves folder (not in the repository).
/// </summary>
static class Etabs20UltimateSavesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>The objects section's differences between a written file and ETABS's own save, under a path.</summary>
    static List<string> Differences(byte[] ours, string theirs, string under) =>
        ProgramFileDiff.Of(ProgramModel.Open(ProgramFile.Read(ours)), ProgramModel.Open(theirs))
            .Where(d => d.Section == 4 && d.Path.StartsWith(under, StringComparison.Ordinal)).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}").ToList();

    /// <summary>One save with one record edit applied, written.</summary>
    static byte[] Edited(string path, Action<EdbEdits> edit)
    {
        var model = ProgramModel.Open(path);
        edit(new EdbEdits(model));
        return model.Write();
    }

    // Point 23 is label 5 at Story2 (README); frame 10 is B1 at Story1.
    const string Joint = "23", Frame = "10", Point = "5", Story = "Story2";
    static readonly EdbEdits.Punching Studs = new(0, 0, null, 2, 0, 345, 10, 100);
    static readonly EdbEdits.Punching Edge1 = new(0, 2, null, 0, 0, 0, 0, 0);
    static readonly EdbEdits.Punching UserPerimeter = new(0, 0, [new(-400, -400), new(400, -400), new(400, 400), new(-400, 400)], 0, 0, 0, 0, 0);

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_ETABS20_ULT") is not { Length: > 0 } folder) yield break;
        string U(string name) => Path.Combine(folder, name + ".EDB");
        var (u1a, u2a, u2b, u2c) = (U("U1a-connection-type"), U("U2a-punching-edge"), U("U2b-punching-user"), U("U2c-punching-studs"));
        if (!new[] { u1a, u2a, u2b, u2c }.All(File.Exists)) yield break;

        // Record by record: one save, the edit, the other save's records.
        yield return ("etabs20 ultimate: U2a set to stud rails is U2c's objects", () =>
        {
            var d = Differences(Edited(u2a, e => e.SetPunching(Joint, Studs)), u2c, "/");
            Check(d.Count == 0, string.Join("; ", d.Take(8)));
        });
        yield return ("etabs20 ultimate: U2a set to a user perimeter is U2b's objects", () =>
        {
            var d = Differences(Edited(u2a, e => e.SetPunching(Joint, UserPerimeter)), u2b, "/");
            Check(d.Count == 0, string.Join("; ", d.Take(8)));
        });
        yield return ("etabs20 ultimate: U2b set to Edge 1 (perimeter taken away) is U2a's objects", () =>
        {
            var d = Differences(Edited(u2b, e => e.SetPunching(Joint, Edge1)), u2a, "/");
            Check(d.Count == 0, string.Join("; ", d.Take(8)));
        });
        yield return ("etabs20 ultimate: U2b set to stud rails is U2c's objects", () =>
        {
            var d = Differences(Edited(u2b, e => e.SetPunching(Joint, Studs)), u2c, "/");
            Check(d.Count == 0, string.Join("; ", d.Take(8)));
        });
        yield return ("etabs20 ultimate: U1a set to Edge 1 is U2a's punching record at point 23", () =>
        {
            // U1a was saved without the punching table, so the table's flags on every joint (field 50, Index) stay U1a's.
            var d = Differences(Edited(u1a, e => e.SetPunching(Joint, Edge1)), u2a, "/0/22/Joint@8/51/PunchResults@2/34/");
            Check(d.Count == 0, string.Join("; ", d.Take(8)));
        });
        yield return ("etabs20 ultimate: U2a given B1's connection type is U1a's frames, and U1a without it is U2a's", () =>
        {
            var d = Differences(Edited(u2a, e => e.SetMomentBeam(Frame, true)), u1a, "/1/");
            Check(d.Count == 0, string.Join("; ", d.Take(8)));
            d = Differences(Edited(u1a, e => e.SetMomentBeam(Frame, false)), u2a, "/1/");
            Check(d.Count == 0, string.Join("; ", d.Take(8)));
        });
        yield return ("etabs20 ultimate: what the saves do not show is refused by name on ETABS 20.0's file", () =>
        {
            foreach (var (p, word) in new[] { (Studs with { Check = 1 }, "CHECK"), (Edge1 with { Location = 6 }, "Corner 1"), (Studs with { Reinforcement = 1 }, "Rebar Ties"), (Studs with { Pattern = 1 }, "Radial") })
            {
                var model = ProgramModel.Open(u2a);
                try { new EdbEdits(model).SetPunching(Joint, p); throw new Exception(word + " was written"); }
                catch (InvalidDataException e) { Check(e.Message.Contains(word) && e.Message.Contains("ETABS 20.0"), e.Message); }
            }
        });

        // Through the Engine's plan, where ETABS 23.2's punching save P0 is on this machine: the connection type row becomes
        // SPECMOMENTBEAM words and goes to SetMomentBeam, which refuses ETABS 23.2's frame by name (no save of 23.2 shows it).
        // ETABS 20.0's own .EDB is not yet read into the Engine's model (EdbModel reads 23.2's section 1 by place, and
        // 20.0's differs from record 7 on), so the plan cannot be run on U1a-U2c themselves until it is.
        const string p0 = "/mnt/project-files/pc-captures/tonight/punching-ultimate/P0.EDB";
        if (File.Exists(p0))
            yield return ("etabs20 ultimate: a connection type row on ETABS 23.2's file is refused by name through EdbSave", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-etabs23-rbs.EDB");
                try
                {
                    var model = EdbSave.Open(p0);
                    var frame = model.LineAssigns.First();
                    frame.Tables = new(StringComparer.OrdinalIgnoreCase) { [EdbSave.MomentBeamTable] = [new() { ["Type"] = "Reduced Beam Section", ["ConnLoc"] = "I-End Only", ["RBSOption"] = "Program Default" }] };
                    var r = EdbSave.Save(p0, model, output);
                    Check(!r.Written && r.Refused.Any(x => x.Contains("moment frame beam connection type") && x.Contains("ETABS 20.0")), string.Join(" | ", r.Refused));
                }
                finally { File.Delete(output); }
            });
    }
}
