using System.Text;
using CsiProMax.ProgramFiles;
using CsiProMax.CsiTables;

/// <summary>The first foundation property of a model on a material that is not the model's second, as SAP2000 26.3 saved
/// it in P22a (pc-captures/sap-forms/P22, 2026-12-17, script pc-captures/tonight/sap2000/P22.cs): P01 with concrete CPM-C30
/// added as its 7th material and CPM-FOOT3, an Isolated Footing Lx 2, Ly 2, T 0.6 on CPM-C30, added by the form. D19011's
/// 4000Psi is its 35th material, and the writer had refused any place but the 2nd. CPM_SAP_P22 = the P22 folder, CPM_SAP_P01_BASE
/// the P01.sdb it started from (pc-captures/tonight/bases).</summary>
static class SdbP22FoundationTests
{
    public static IEnumerable<(string, Action)> All()
    {
        // The real models (the pile model P01 and D19011, not in the public repo): the first property on the last concrete.
        foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Append(Environment.GetEnvironmentVariable("CPM_SAP_BIG_D19011") ?? "").Where(File.Exists).Distinct())
            yield return ($"sdb foundations: the first foundation property on the model's last concrete is written and read back, on {Path.GetFileName(model)} (CPM_SAP_BUTTONS, CPM_SAP_BIG_D19011)", () => LastConcrete(model));
        if (Environment.GetEnvironmentVariable("CPM_SAP_P22") is not { Length: > 0 } p22 || !File.Exists(Path.Combine(p22, "P22a", "P22a.sdb"))) yield break;
        yield return ("sdb foundations: CPM-FOOT3 on CPM-C30, the 7th material, taken off P22a and added again is P22a's record byte for byte but the GUID (CPM_SAP_P22)", () => SeventhMaterial(p22));
    }

    static void LastConcrete(string model)
    {
        if (CsiProMax.Model.SapFoundations.Properties(SdbModel.Read(ProgramFile.Read(model))) is { Count: > 0 }) return;
        var mats = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(model)).Text)["MATERIAL PROPERTIES 01 - GENERAL"];
        var concrete = mats.LastOrDefault(r => r.GetValueOrDefault("Type") == "Concrete")?["Material"] ?? throw new Exception("no concrete");
        var target = SdbSave.Open(model);
        ((target.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[CsiProMax.Model.SapFoundations.PropertyTable] = []).Add(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Name"] = "CPM-FOOT3", ["Type"] = "Isolated Footing", ["Material"] = concrete, ["Lx"] = "2", ["Ly"] = "2", ["T"] = "0.6",
            ["MeshSize"] = "1", ["SoilCover"] = "1", ["Layers"] = "2,1835.46,0.1;2,3670.92,0.1",
        });
        var output = Path.Combine(Path.GetTempPath(), "cpm-foot3-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        try
        {
            var r = SdbSave.Save(model, target, output);
            if (!r.Written) throw new Exception($"{concrete} (place {mats.FindIndex(m => m["Material"] == concrete) + 1}) refused: " + string.Join(" | ", r.Refused.Take(4)));
            var back = CsiProMax.Model.SapFoundations.Properties(SdbModel.Read(ProgramFile.Read(output)));
            if (back is not [var b] || b["Name"] != "CPM-FOOT3" || b["Material"] != concrete || b["Lx"] != "2" || b["T"] != "0.6")
                throw new Exception("read back: " + string.Join(" / ", back.Select(x => string.Join(", ", x))));
        }
        finally { File.Delete(output); }
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void SeventhMaterial(string p22)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p22, "P22a", "P22a.sdb")));
        var root = m.Section(1);
        var holder = root.Field("BridgeMisc")!.Field("FoundationProperties")!;
        var sap = holder.Items![0];
        if (holder.Items.Count != 1 || sap.Field("Name")!.Text != "CPM-FOOT3") throw new Exception("P22a's property is not CPM-FOOT3 alone");
        if (root.Field("Materials")!.Items!.FindIndex(x => x.Field("Name")?.Text == "CPM-C30") != 6) throw new Exception("CPM-C30 is not P22a's 7th material");
        // As P01 has it before the form: no list of properties.
        holder.Items = null; holder.Columns = 0; holder.Rows = 0;
        var e = new SdbEdits(m);
        e.AddFoundationProperty(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Name"] = "CPM-FOOT3", ["Type"] = "Isolated Footing", ["Material"] = "CPM-C30", ["Lx"] = "2", ["Ly"] = "2", ["T"] = "0.6",
            ["MeshSize"] = "1", ["SoilCover"] = "1", ["Layers"] = "2,1835.46,0.1;2,3670.92,0.1",
        });
        var mine = holder.Items![0];
        // The property's own GUID is new on each add (SAP2000 makes one too): SAP2000's put in its two places.
        var entity = mine.Field("Entity")!;
        var ours = entity.Field("Guid")!.Text;
        var theirs = sap.Field("Entity")!.Field("Guid")!.Text;
        entity.Field("Guid")!.Bytes = (byte[])sap.Field("Entity")!.Field("Guid")!.Bytes.Clone();
        var xml = entity.Field("Xml")!;
        var text = Encoding.UTF8.GetString(xml.Items!.Select(b => (byte)b.Number).ToArray()).Replace(ours, theirs, StringComparison.Ordinal);
        xml.Items = Encoding.UTF8.GetBytes(text).Select(b => new Value { Kind = RecordLayouts.Kind.Byte, Number = b }).ToList();
        var a = Bytes(ProgramModel.Open(ProgramFile.Read(m.Write())).Section(1).Field("BridgeMisc")!.Field("FoundationProperties")!);
        var b = Bytes(ProgramModel.Open(ProgramFile.Read(Path.Combine(p22, "P22a", "P22a.sdb"))).Section(1).Field("BridgeMisc")!.Field("FoundationProperties")!);
        if (!a.AsSpan().SequenceEqual(b))
            throw new Exception($"writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8))}");
        // The last property deleted leaves the list as P01 had it before the form (P22a's base).
        var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01_BASE") is { Length: > 0 } b0 && File.Exists(b0) ? b0 : null;
        var gone = ProgramModel.Open(ProgramFile.Read(Path.Combine(p22, "P22a", "P22a.sdb")));
        new SdbEdits(gone).DeleteFoundationProperty("CPM-FOOT3");
        var after = ProgramModel.Open(ProgramFile.Read(gone.Write())).Section(1).Field("BridgeMisc")!.Field("FoundationProperties")!;
        if (after.Items is not null) throw new Exception("the last property deleted left a list");
        if (p01 is not null && !Bytes(after).AsSpan().SequenceEqual(Bytes(ProgramModel.Open(ProgramFile.Read(p01)).Section(1).Field("BridgeMisc")!.Field("FoundationProperties")!)))
            throw new Exception("the emptied list is not P01's");
        // A footing on a steel is refused by name.
        var steel = ProgramModel.Open(ProgramFile.Read(Path.Combine(p22, "P22a", "P22a.sdb")));
        try
        {
            new SdbEdits(steel).AddFoundationProperty(new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = "CPM-FOOT4", ["Type"] = "Isolated Footing", ["Material"] = "A992Fy50", ["Lx"] = "2", ["Ly"] = "2", ["T"] = "0.6" });
            throw new Exception("a footing on A992Fy50 was not refused");
        }
        catch (Exception x) when (x.Message.Contains("not a concrete", StringComparison.Ordinal)) { }
    }
}
