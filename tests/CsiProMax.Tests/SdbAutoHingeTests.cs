using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>SAP2000's automatic ASCE 41-17 concrete beam hinge as SAP2000 26.3 saved it in P20e on frame 213 (pc-captures/sap-forms/P20,
/// 2026-12-16): read as its export has it, taken off, and assigned again to the same record. CPM_SAP_P20=the P20 folder.</summary>
static class SdbAutoHingeTests
{
    const string Table = "FRAME HINGE ASSIGNS 17 - AUTO ASCE 41-17 - CONCRETE BEAM", Older = "FRAME HINGE ASSIGNS 10 - AUTO ASCE 41-13 - CONCRETE BEAM", Kinds = "FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE", Over = "FRAME HINGE ASSIGNS 09 - HINGE OVERWRITES";
    static Value Assign(ProgramModel m, string frame)
    {
        var br = m.Section(1).Field("BR")!;
        var all = br.Field("FrameHinges") ?? br.Items!.Select(v => v.Field("FrameHinges")).First(v => v is not null);
        return all!.Items![m.Section(1).Field("Frames")!.Items!.FindIndex(f => f.Field("Name")!.Text == frame)];
    }

    static string Text(Value v) => v.Items is { } items ? "(" + string.Join(",", items.Select(Text)) + ")" : v.Bytes is { Length: > 0 } b ? Convert.ToHexString(b) : v.Number.ToString();

    static string Differ(string a, string b) => a.Length != b.Length ? $"{a.Length} and {b.Length} long" : "differs at " + string.Join(",", a.Zip(b).Select((x, i) => (x, i)).Where(x => x.x.First != x.x.Second).Select(x => x.i).Take(12));

    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    static Dictionary<string, string> R(params string[] kv) => kv.Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1], StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_HA2") is { Length: > 0 } ha2)
            foreach (var save in new[] { "HA2a", "HA2b", "HA2c", "HA2d" }.Where(s => File.Exists(Path.Combine(ha2, s, s + ".sdb"))))
                yield return ($"sdb auto hinges: every hinge of {save} is read as SAP2000 exports it and written as SAP2000 saved it (CPM_SAP_HA2)", () => Same(Path.Combine(ha2, "base.sdb"), Path.Combine(ha2, save, save)));
        if (Environment.GetEnvironmentVariable("CPM_SAP_P20") is not { Length: > 0 } p20 || !File.Exists(Path.Combine(p20, "P20e", "P20e.sdb"))) yield break;
        var file = Path.Combine(p20, "P20e", "P20e.sdb");
        yield return ("sdb auto hinges: P20e's ASCE 41-17 concrete beam hinge is read, taken off, moved and put back as SAP2000 saved it (CPM_SAP_P20)", () =>
        {
            var was = SdbSave.Tables(SdbSave.Open(file));
            var row = was[Table].Single();
            var said = "Frame=213 DOF=M3 VFrom=Case VCase=DEAD Conforming=Yes RatioFrom=Design BeyondE=To Zero SaveFibResp=Yes DistType=RelDist RelDist=0 LenOWType=None";
            Check(string.Join(" ", row.Select(k => k.Key + "=" + k.Value)) == said, "the row: " + string.Join(" ", row.Select(k => k.Key + "=" + k.Value)));

            // Taken off and given again: the same record, but for the place of its generated hinge.
            var program = ProgramModel.Open(ProgramFile.Read(file));
            var before = Text(Assign(program, "213"));
            var e = new SdbEdits(program);
            e.SetAutoHinges("213", new SdbHingeSpread(1), []);
            Check(Text(Assign(program, "213")) != before, "taken off");
            e.SetAutoHinges("213", new SdbHingeSpread(5), [SdbAutoHinge.Read(Table, row, "", out _)!]);
            var after = Text(Assign(program, "213"));
            Check(before == after, Differ(before, after));
        });
        yield return ("sdb auto hinges: another concrete frame gets one, and one taken off or moved is saved and named not proven (CPM_SAP_P20)", () =>
        {
            void Save(string what, Action<CsiProMax.Model.StructuralModel> change, Func<List<Dictionary<string, string>>, bool> good)
            {
                var m = SdbSave.Open(file);
                change(m);
                var output = Path.Combine(Path.GetTempPath(), "cpm-auto-hinge-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                try
                {
                    var r = SdbSave.Save(file, m, output);
                    Check(r.Written, $"{what}: " + string.Join("; ", r.Refused));
                    Check(good(SdbSave.Tables(SdbSave.Open(output)).GetValueOrDefault(Table) ?? []), what + ": the rows read back");
                }
                finally { File.Delete(output); }
            }
            // As Assign > Frame > Hinges gives them: every hinge table of the frame, the ones it has none of empty.
            static void Assign(CsiProMax.Model.StructuralModel m, string frame, params object[] rows)
            {
                var link = new CsiProMax.Assistant.Etabs.OfflineEtabs(m);
                var a = m.LineAssigns.First(x => x.Label == frame);
                var tables = CsiProMax.Model.SapObjectTables.AutoHinges.Append("Frame Hinge Assigns 02 - User Defined Properties").ToDictionary(t => t, t => t.Contains(" 17 - ", StringComparison.Ordinal) ? rows : []);
                tables["Frame Hinge Assigns 00 - Hinge Distribution Type"] = [new { HgeDistrTyp = rows.Length > 0 ? "User Defined" : "Nonlinear Beam Column", IsHgeLenRel = "No", HgeLenRel = "0", HgeLenAbs = rows.Length > 0 ? "0" : "0.3" }];
                CsiProMax.Assistant.Tools.PropertyTools.All.Single(t => t.Name == "assign_frame_data").Invoke(System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(
                    new { objects = new[] { a.Label + "@" + a.Story }, tables, hinges = rows.Select((_, n) => new { at = n * 0.5, dof = "M3" }) })).RootElement, link);
            }
            static object Row(string at) => new { HgeDistrTyp = "User Defined", GenHinge = "", DOF = "M3", VFrom = "Case", VCase = "DEAD", VUser = "0", Conforming = "Yes", RatioFrom = "Design", RatioUser = "0", BeyondE = "Drops", SaveFibResp = "Yes", DistType = "RelDist",
                RelDist = at, AbsDist = "0", LenOWType = "None", LenOWRel = "0", LenOWAbs = "0" };
            var had = SdbSave.Open(file);
            var other = had.LineAssigns.First(a => a.Label != "213" && a.Section == had.LineAssigns.First(x => x.Label == "213").Section).Label;
            Save("moved, and one at the other end", m => Assign(m, "213", Row("0.25"), Row("1")), rows => string.Join(",", rows.Select(r => r["RelDist"])) == "0.25,1");
            Save("on another frame", m => Assign(m, other, Row("0"), Row("1")), rows => rows.Count == 3 && rows.Count(r => r["Frame"] == other) == 2);
            Save("taken off", m => Assign(m, "213"), rows => rows.Count == 0);
        });
        yield return ("sdb auto hinges: the Engine's M3 hinge on a concrete beam is saved as the ASCE 41-13 one SAP2000 makes of it (CPM_SAP_P20)", () =>
        {
            var was = SdbSave.Tables(SdbSave.Open(file));
            var now = was.ToDictionary(t => t.Key, t => t.Value.ToList(), StringComparer.OrdinalIgnoreCase);
            now["FRAME HINGE ASSIGNS 04 - AUTO FEMA 356 - CONCRETE BEAM"] = [R("Frame=214", "DOF=M3", "RelDist=0.5")];
            SdbSave.FollowedValues(was, now);
            Check(now[Older].Single()["Frame"] == "214" && now[Older][0]["RelDist"] == "0.5" && now[Older][0]["VCase"] == "DEAD" && now[Table].Count == 1, "the ASCE 41-13 row");
            Check(now[Kinds].Exists(r => r["Frame"] == "214" && r["HgeDistrTyp"] == "User Defined") && !now.ContainsKey("FRAME HINGE ASSIGNS 04 - AUTO FEMA 356 - CONCRETE BEAM"), "its kind, and no FEMA 356 row");
        });
    }

    /// <summary>SAP2000's own save of automatic hinges: its rows are its export's, and the same rows given to the model it started from make the same
    /// records, but for the numbers of choices not taken, which SAP2000's tables and its form leave differently.</summary>
    static void Same(string start, string save)
    {
        var theirs = SdbSave.Tables(SdbSave.Open(save + ".sdb"));
        var text = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(save + ".$2k"));
        static string Key(string table, Dictionary<string, string> r) => table + " " + string.Join(" ", r.Where(k => k.Value.Length > 0).OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => k.Key + "=" + (double.TryParse(k.Value, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v.ToString("G9") : k.Value)));
        List<string> Rows(Dictionary<string, List<Dictionary<string, string>>> t) => [.. t.Where(x => x.Key.StartsWith("FRAME HINGE ASSIGNS", StringComparison.OrdinalIgnoreCase)).Where(x => !x.Key.Contains(" 09 - ")).SelectMany(x => x.Value.Select(r => Key(x.Key.ToUpperInvariant(), r))).Order(StringComparer.Ordinal)];
        var (mine, export) = (Rows(theirs), Rows(text));
        Check(export.Count > 0 && mine.SequenceEqual(export), "read otherwise: " + string.Join("; ", mine.Except(export).Take(3)) + " | SAP2000: " + string.Join("; ", export.Except(mine).Take(3)));
        var m = SdbSave.Open(start);
        var was = SdbSave.Tables(m);
        var now = was.ToDictionary(t => t.Key, t => t.Value.Select(r => new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase)).ToList(), StringComparer.OrdinalIgnoreCase);
        foreach (var (t, rows) in theirs.Where(x => x.Key.StartsWith("FRAME HINGE ASSIGNS", StringComparison.OrdinalIgnoreCase))) now[t] = rows;
        var output = Path.Combine(Path.GetTempPath(), "cpm-auto-hinge-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        try
        {
            var r = SdbSave.Save(start, now, output);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused.Take(5)));
            var (a, b) = (ProgramModel.ReadOnly(ProgramFile.Read(save + ".sdb")), ProgramModel.ReadOnly(ProgramFile.Read(output)));
            var odd = new List<string>();
            foreach (var frame in SdbAutoHinge.Tables.Where(theirs.ContainsKey).SelectMany(t => theirs[t]).Select(x => x["Frame"]).Distinct())
            {
                var (x, y) = (Assign(a, frame), Assign(b, frame));
                var (hx, hy) = (x.Field("Hinges")!.Items!, y.Field("Hinges")!.Items!);
                if (hx.Count != hy.Count || x.Field("DistType")!.Number != y.Field("DistType")!.Number || x.Field("DistType")!.Number != 5 && !x.Items![^1].Bytes.AsSpan().SequenceEqual(y.Items![^1].Bytes)) { odd.Add($"{frame}: {hx.Count} hinges, not {hy.Count}, or spread otherwise: {Text(y.Items[^1])}, SAP2000 {Text(x.Items[^1])}"); continue; }
                for (var k = 0; k < hx.Count; k++)
                {
                    var cases = a.Section(1).Field("LoadCases")!.Items!.Select(c => c.Field("Name")!.Text).ToList();
                    var (mx, my) = (SdbAutoHinge.Read(hx[k], cases), SdbAutoHinge.Read(hy[k], cases));
                    if (mx is null || my is null || Key("", mx.Row(true).ToDictionary(c => c.Field, c => c.Value)) != Key("", my.Row(true).ToDictionary(c => c.Field, c => c.Value))) odd.Add($"{frame} hinge {k + 1}: {string.Join(" ", my?.Row(true) ?? [])}, SAP2000 {string.Join(" ", mx?.Row(true) ?? [])}");
                    // The bytes, for the places no row says anything of.
                    var (tx, ty) = (Text(hx[k]), Text(hy[k]));
                    if (Environment.GetEnvironmentVariable("CPM_SAP_HA2_BYTES") is { Length: > 0 }) Console.WriteLine($"  {frame} H{k + 1}: {Differ(tx, ty)}");
                }
            }
            Check(odd.Count == 0, string.Join("; ", odd.Take(4)));
            // CPM_SAP_HA2_KEEP = a folder: the Engine's file is kept there, for SAP2000 to open and work its generated hinges out.
            if (Environment.GetEnvironmentVariable("CPM_SAP_HA2_KEEP") is { Length: > 0 } keep) File.Copy(output, Path.Combine(keep, "ZA" + Path.GetFileName(save) + ".sdb"), true);
        }
        finally { File.Delete(output); }
    }
}
