using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>
/// Assign > Frame > Hinges (User Defined, relative distance) written into a SAP2000 .SDB as SAP2000 26.3 saved it in P12
/// (pc-captures/sap-forms, 2026-12-14): P01 with the Moment M3 hinge CPM-H10 (SAP2000's Steel defaults) at 0.05 on nine steel
/// I frames CPM-F1 to CPM-F9 (CPM-I1 0.3/0.15/0.01/0.006, CPM-I2 0.5/0.2/0.016/0.01, CPM-I3 0.7/0.3/0.02/0.012, each 3, 5
/// and 8 m long, A992Fy50). The same is built on P01 by the writer and each frame's hinge record and generated hinge are
/// compared with P12's bytes. CPM_SAP_P12 = P12.sdb (not read whole here: its AASHTO winds are not learnt), CPM_SAP_P01 = P01.
/// </summary>
static class SdbHingeAssignTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P12") is { Length: > 0 } p12 && File.Exists(p12)
            && Environment.GetEnvironmentVariable("CPM_SAP_P01") is { Length: > 0 } p01 && File.Exists(p01))
            yield return ("sdb hinges: CPM-H10 at 0.05 on nine steel I frames is P12's hinge records and generated hinges, byte for byte (CPM_SAP_P12)", () => P12(p01, p12));
        if (Environment.GetEnvironmentVariable("CPM_SAP_P01") is { Length: > 0 } p01b && File.Exists(p01b))
            yield return ("sdb hinges: the Engine's Assign > Frame > Hinges rows on a steel I frame and on a concrete one are saved and read back (CPM_SAP_P01)", () => Rows(p01b));
        // Every-command rerun 2026-12-15: define_table_rows gives CPM-FH1 one table at a time; SAP2000 makes the rest at its
        // Steel defaults, and the Engine's model now holds them too, so the read-back and the next save agree.
        if (Environment.GetEnvironmentVariable("CPM_SAP_P01") is { Length: > 0 } p01c && File.Exists(p01c))
            foreach (var table in new[] { "Hinges Def 01 - Overview", "Hinges Def 02 - Noninteracting - Deform Control - General" })
                yield return ($"sdb hinges: a default Moment M3 hinge given only in {table} is written whole and read back (CPM_SAP_P01)", () => OneTable(p01c, table));
    }

    static void OneTable(string p01, string table)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-hinge1-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        File.Copy(p01, work);
        try
        {
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
            var rows = CsiProMax.Assistant.Sap2000.SapFormRoundTrip.Forms.First(x => x.Table == table && x.Name == "CPM-FH1").Rows;
            CsiProMax.Assistant.Tools.HandModel.Tools["define_table_rows"].Invoke(System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { table, name = "CPM-FH1", rows })).RootElement, engine);
            var r = SdbSave.Save(work, engine.Model, work);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused));
            var back = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text);
            Check(back.GetValueOrDefault("HINGES DEF 03 - NONINTERACTING - DEFORM CONTROL - FORCE-DEFORM", []).Count(x => x.GetValueOrDefault("HingeName") == "CPM-FH1") == 9, "the hinge's nine force-deformation points were not read back");
            // The next save finds nothing to change: the Engine's model holds the whole hinge as the file does.
            var again = SdbSave.Save(work, engine.Model, work);
            Check(again.Refused.Count == 0 && !again.Edits.Any(x => x.Contains("hinge", StringComparison.OrdinalIgnoreCase)), "the next save: " + string.Join("; ", again.Refused.Concat(again.Edits)));
        }
        finally { File.Delete(work); }
    }

    static void P12(string p01, string p12)
    {
        var model = ProgramModel.Open(ProgramFile.Read(p01));
        var e = new SdbEdits(model);
        var steel = model.Section(1).Field("FrameSections")!.Items!.First(s => s.Field("Shape")!.Number == 1 && s.Field("Concrete")?.Class is null);
        var material = model.Section(1).Field("Materials")!.Items![(int)steel.Field("Material")!.Number - 1].Field("Name")!.Text;
        e.AddDefaultHingeM3("CPM-H10");
        var sections = new[] { ("CPM-I1", 0.3, 0.15, 0.01, 0.006), ("CPM-I2", 0.5, 0.2, 0.016, 0.01), ("CPM-I3", 0.7, 0.3, 0.02, 0.012) };
        foreach (var (name, d, b, tf, tw) in sections)
        {
            var fields = SdbSave.ShapedFields(1, new() { ["t3"] = N(d), ["t2"] = N(b), ["tf"] = N(tf), ["tw"] = N(tw), ["FilletRadius"] = "0" }) ?? throw new Exception(name + ": no fields");
            e.AddShapedSection(name, steel.Field("Name")!.Text, 1, fields, material: material);
        }
        var n = 0;
        foreach (var (section, _, _, _, _) in sections)
            foreach (var length in new[] { 3.0, 5.0, 8.0 })
            {
                n++;
                var y = -10.0 - n;
                e.AddFrame(e.AddJoint(0, y, 0), e.AddJoint(length, y, 0), section, "CPM-F" + n);
            }
        // P01 counts as analysed, so the writer gives a new frame a cleared hinge record (series 2, A02, B01); SAP2000's
        // API gave P12's frames a copy of the others'. Each new frame gets the first frame's here, so only the assignment
        // is compared.
        var br = model.Section(1).Field("BR")!;
        var assigns = (br.Field("FrameHinges") ?? br.Items!.Where(v => v.Kind == CsiProMax.ProgramFiles.RecordLayouts.Kind.Present).Select(v => v.Field("FrameHinges")).First(v => v is not null))!.Items!;
        var first = ProgramModel.Open(ProgramFile.Read(p01)).Section(1).Field("BR")!;
        var fresh = (first.Field("FrameHinges") ?? first.Items!.Where(v => v.Kind == CsiProMax.ProgramFiles.RecordLayouts.Kind.Present).Select(v => v.Field("FrameHinges")).First(v => v is not null))!.Items!;
        for (var i = 0; i < 9; i++) assigns[assigns.Count - 9 + i] = fresh[i];
        for (var i = 1; i <= 9; i++) e.AssignUserHinge("CPM-F" + i, "CPM-H10", 0.05);
        var mine = ProgramFile.Read(model.Write()).Data;
        var sap = ProgramFile.Read(p12).Data;
        for (var i = 1; i <= 9; i++)
        {
            var name = System.Text.Encoding.ASCII.GetBytes($"CPM-F{i}H1");
            byte[] Hinge(byte[] data)
            {
                var head = new List<byte>(System.Text.Encoding.ASCII.GetBytes("\u000bS_HingeProp")) { 3, 0, 0, 0, (byte)name.Length }; head.AddRange(name);
                var at = data.AsSpan().IndexOf(head.ToArray());
                Check(at >= 0, $"no generated hinge CPM-F{i}H1");
                return data.AsSpan(at, head.Count + 7410).ToArray();
            }
            // P12's CPM-H10 is not the writer's default hinge in five places (its absolute hinge length 0.1, bytes 71 to 78 after
            // the name, and 4 for 2 at bytes 3847, 4691, 5535 and 5923: it was made through the tables, P9's CPM-H9 in the
            // form). Each generated hinge copies its property there, so those bytes are the property's, not compared.
            var head = 17 + name.Length;
            // The section's moduli may be one step of their last binary digit apart, and with them the yield moment and rotation (since the fillet rule of 2026-12-31).
            var (made, saved) = (Hinge(mine), Hinge(sap));
            for (var at = head + 39; at < head + 71; at += 8)
                if (Math.Abs(BitConverter.ToDouble(made, at) / BitConverter.ToDouble(saved, at) - 1) < 1e-15) saved.AsSpan(at, 8).CopyTo(made.AsSpan(at));
            Same($"generated hinge CPM-F{i}H1", made, saved, [.. Enumerable.Range(head + 71, 8), head + 3847, head + 4691, head + 5535, head + 5923]);
        }
        var (a, b2) = (Assigns(mine), Assigns(sap));
        Check(a.Count == b2.Count, $"{a.Count} frame hinge records (P12 {b2.Count})");
        for (var i = a.Count - 9; i < a.Count; i++)
            Same($"frame hinge record {i + 1}", Record(mine, a, i), Record(sap, b2, i));
    }

    static void Rows(string p01)
    {
        // A P01 copy with one steel I frame (the writer's own section and frame), then the Engine's tables with a new
        // default M3 hinge and its assignment at 0.25, as the Assign > Frame > Hinges form gives them.
        var model = ProgramModel.Open(ProgramFile.Read(p01));
        var e = new SdbEdits(model);
        var steel = model.Section(1).Field("FrameSections")!.Items!.First(s => s.Field("Shape")!.Number == 1 && s.Field("Concrete")?.Class is null);
        var material = model.Section(1).Field("Materials")!.Items![(int)steel.Field("Material")!.Number - 1].Field("Name")!.Text;
        e.AddShapedSection("CPM-I1", steel.Field("Name")!.Text, 1, SdbSave.ShapedFields(1, new() { ["t3"] = "0.3", ["t2"] = "0.15", ["tf"] = "0.01", ["tw"] = "0.006", ["FilletRadius"] = "0" })!, material: material);
        e.AddFrame(e.AddJoint(0, -11, 0), e.AddJoint(3, -11, 0), "CPM-I1", "CPM-F1");
        var start = Path.Combine(Path.GetTempPath(), "cpm-hinge-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        var output = start + ".out.sdb";
        File.WriteAllBytes(start, model.Write());
        try
        {
            var was = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(start)).Text);
            Dictionary<string, List<Dictionary<string, string>>> With(string frame)
            {
                var now = was.ToDictionary(kv => kv.Key, kv => kv.Value.Select(r => new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase)).ToList(), StringComparer.OrdinalIgnoreCase);
                foreach (var (table, rows) in SdbSave.DefaultHingeM3Rows)
                    foreach (var fields in rows)
                    {
                        var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["HingeName"] = "CPM-HA" };
                        if (fields[0].Key != "AssignHinge") r["AssignHinge"] = "No";
                        foreach (var (k, v) in fields) r[k] = v;
                        (now.TryGetValue(table, out var l) ? l : now[table] = []).Add(r);
                    }
                (now.TryGetValue("FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE", out var t0) ? t0 : now["FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE"] = [])
                    .Add(new(StringComparer.OrdinalIgnoreCase) { ["Frame"] = frame, ["HgeDistrTyp"] = "User Defined", ["IsHgeLenRel"] = "No", ["HgeLenRel"] = "0", ["HgeLenAbs"] = "0" });
                (now.TryGetValue("FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES", out var t2) ? t2 : now["FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES"] = [])
                    .Add(new(StringComparer.OrdinalIgnoreCase) { ["Frame"] = frame, ["HgeDistrTyp"] = "User Defined", ["AssignProp"] = "CPM-HA", ["SaveFibResp"] = "Yes", ["DistType"] = "RelDist", ["RelDist"] = "0.25", ["AbsDist"] = "0", ["LenOWType"] = "None" });
                return now;
            }
            var r = SdbSave.Save(start, With("CPM-F1"), output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused.Take(4)));
            var back = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(output)).Text);
            var row = back.GetValueOrDefault("FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES")?.SingleOrDefault();
            Check(row is not null && row["Frame"] == "CPM-F1" && row["AssignProp"] == "CPM-HA" && row["RelDist"] == "0.25", "read back: " + (row is null ? "no row" : string.Join(", ", row)));
            // The property's hinge taken off and the spread given with a length of its own, both in one OK of the form (line 1031 of the 0.5.3 test).
            back.Remove("FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES");
            back["FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE"] = [new(StringComparer.OrdinalIgnoreCase) { ["Frame"] = "CPM-F1", ["HgeDistrTyp"] = "Nonlinear Beam Column", ["IsHgeLenRel"] = "No", ["HgeLenAbs"] = "0.33" }];
            var spread = SdbSave.Save(output, back, output);
            Check(spread.Written, "the hinge length: " + string.Join(" | ", spread.Refused.Take(3)));
            Check(CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(output)).Text)["FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE"].Exists(x => x["Frame"] == "CPM-F1" && x["HgeLenAbs"] == "0.33"), "the hinge length read back");
            var concrete = was["CONNECTIVITY - FRAME"].Select(x => x["Frame"]).First(f => f != "CPM-F1");
            // A concrete frame takes one too: SAP2000 generates none for it and works the values out at the run (W14a2).
            var other = SdbSave.Save(start, With(concrete), output);
            Check(other.Written, "the concrete frame: " + string.Join(" | ", other.Refused.Take(3)));
        }
        finally { File.Delete(start); File.Delete(output); }
    }

    static List<int> Assigns(byte[] data)
    {
        var key = System.Text.Encoding.ASCII.GetBytes("\u0012S_FrameHingeAssign");
        var list = new List<int>();
        for (var at = data.AsSpan().IndexOf(key); at >= 0;)
        {
            list.Add(at);
            var next = data.AsSpan(at + 1).IndexOf(key);
            at = next < 0 ? -1 : at + 1 + next;
        }
        return list;
    }

    // A frame's hinge record: from its class name to the next one's (the last: P12's 1708 bytes, a frame with a user hinge).
    static byte[] Record(byte[] data, List<int> at, int i) => data.AsSpan(at[i], i + 1 < at.Count ? at[i + 1] - at[i] : 1708).ToArray();

    static void Same(string what, byte[] mine, byte[] sap, int[]? skip = null)
    {
        if (mine.Length != sap.Length) { var k0 = 0; while (k0 < Math.Min(mine.Length, sap.Length) && mine[k0] == sap[k0]) k0++; throw new Exception($"{what}: {mine.Length} bytes (P12 {sap.Length}), first differ at {k0}: {Convert.ToHexString(mine.AsSpan(Math.Max(0, k0 - 8), Math.Min(40, mine.Length - k0 + 8)))} / {Convert.ToHexString(sap.AsSpan(Math.Max(0, k0 - 8), Math.Min(40, sap.Length - k0 + 8)))}"); }
        for (var k = 0; k < mine.Length; k++)
            if (mine[k] != sap[k] && !(skip?.Contains(k) ?? false)) throw new Exception($"{what}: byte {k} is {mine[k]:X2} (P12 {sap[k]:X2}) {Convert.ToHexString(mine.AsSpan(Math.Max(0, k - 40), 80))} / {Convert.ToHexString(sap.AsSpan(Math.Max(0, k - 40), 80))}");
    }

    static string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
}
