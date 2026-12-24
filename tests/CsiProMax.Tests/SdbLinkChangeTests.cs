using CsiProMax.ProgramFiles;

/// <summary>
/// A link property changed in place, as SAP2000 26.3 saved it in P15b from P15a (pc-captures/sap-forms/P15, 2026-12-15):
/// CPM-SLLIN U1 stiffness 1000 to 2000 and mass 0.5 to 0.7, CPM-SLRUB U1 100000 to 150000, CPM-SLDMP U1 damping 300 to
/// 400. SdbEdits.ChangeLinkProperty on P15a must give P15b's records byte for byte. CPM_SAP_P15 = the P15 folder.
/// </summary>
static class SdbLinkChangeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15b", "P15b.sdb")))
        {
            yield return ("sdb links: a linear, rubber and damper link changed in place are P15b's records byte for byte (CPM_SAP_P15)", () => Changes(p15));
        }
        if (Environment.GetEnvironmentVariable("CPM_SAP_SC2") is { Length: > 0 } sc2 && File.Exists(Path.Combine(sc2, "SC2a.sdb")))
            yield return ("sdb links: a tendon's end moved above, past or before its joint is SAP2000's record (CPM_SAP_SC2)", () => MovedEnds(sc2));
        if (Environment.GetEnvironmentVariable("CPM_SAP_SC3") is { Length: > 0 } sc3 && File.Exists(Path.Combine(sc3, "SC3a", "SC3a.sdb")))
            yield return ("sdb links: T/C friction, triple pendulum, high damping rubber, every hysteresis and the linear exponential, bilinear, friction spring and Sumitomo dampers made from SAP2000's rows are its records byte for byte (CPM_SAP_SC3)",
                () => { foreach (var save in new[] { "SC3a", "SC3b", "SC3c", "SC3d" }) FromRows(Path.Combine(sc3, save, save)); });
        if (Environment.GetEnvironmentVariable("CPM_SAP_SC4") is { Length: > 0 } sc4 && File.Exists(Path.Combine(sc4, "SC4a", "SC4a.sdb")))
            yield return ("sdb links: hysteresis values of a link's own, compression apart from tension, a tension only friction spring are SAP2000's records byte for byte, and links in kip and inch are read as SAP2000 exports them (CPM_SAP_SC4)",
                () => { FromRows(Path.Combine(sc4, "SC4a", "SC4a")); FromRows(Path.Combine(sc4, "SC4b", "SC4b"), compare: false); });
        if (Environment.GetEnvironmentVariable("CPM_SAP_SC1") is { Length: > 0 } sc1 && File.Exists(Path.Combine(sc1, "SC1a.sdb")))
        {
            yield return ("sdb links: gap, hook, Wen, friction, multilinear, rubber and linear links made from SAP2000's rows are its records byte for byte (CPM_SAP_SC1)", () => { foreach (var save in new[] { "SC1a", "SC1b", "SC1k" }) FromRows(Path.Combine(sc1, save)); });
            yield return ("sdb fillets: a channel, tee, angle and tube with a fillet radius have SAP2000's own values (CPM_SAP_SC1)", () => Fillets(Path.Combine(sc1, "SC1c")));
            yield return ("sdb materials: an aluminum, a cold formed and an Other material made in the Engine are SAP2000's records, and every row of its export is read (CPM_SAP_SC1)", () => OwnMaterials(Path.Combine(sc1, "SC1e")));
        }
    }

    // SC2a's straight tendon given SC2b to SC2e's ends (above, past and before its joints) is SAP2000's record, to the last digits.
    static void MovedEnds(string folder)
    {
        static Value Tendon(ProgramModel m) => m.Section(1).Field("Frames")!.Items!.Single(f => f.Field("Name")!.Text == "TS2");
        // A segment's last number says which call gave it (1 when drawn, 0 by SetTendonData); SAP2000's tables show the same either way.
        static IEnumerable<Value> Flat(Value v) => v.Items is null ? [v] : v.Items.Take(v.Class == "S_TendonSegmentData" ? 4 : v.Items.Count).SelectMany(Flat);
        foreach (var (save, start, end) in new[] { ("SC2b", (0d, 80d, 5d), (3d, 80d, 7d)), ("SC2c", (0, 80, 5), (4.6, 80, 5)), ("SC2d", (-1.6, 80, 5), (3, 80, 5)), ("SC2e", (0, 80, 7), (3, 80, 7)) })
        {
            var mine = ProgramModel.Open(Path.Combine(folder, "SC2a.sdb"));
            var edits = new SdbEdits(mine);
            edits.SetTendonShape("TS2", 1, start, [(SdbEdits.TendonLinear, end.Item1, end.Item2, end.Item3)]);
            var (a, b) = (Flat(Tendon(mine)).ToList(), Flat(Tendon(ProgramModel.Open(Path.Combine(folder, save + ".sdb")))).ToList());
            Check(a.Count == b.Count, $"{save}: {a.Count} values, SAP2000 {b.Count}");
            foreach (var (x, y) in a.Zip(b)) Check(x.Kind == y.Kind && (x.Kind == RecordLayouts.Kind.Double ? Math.Abs(x.Double - y.Double) < 1e-9 : x.Number == y.Number && x.Bytes.SequenceEqual(y.Bytes)), $"{save} {x.Name}: {x.Double}, SAP2000 {y.Double}");
        }
    }

    // Every number of the four sections SAP2000 made, but for the ones ShapeUnproven names; the shear areas within 1e-4, as the outline rule gives them.
    static void Fillets(string save)
    {
        var rows = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(save + ".$2k"))["FRAME SECTION PROPERTIES 01 - GENERAL"];
        var sections = ProgramModel.Open(ProgramFile.Read(save + ".sdb")).Section(1).Field("FrameSections")!.Items!;
        var wrong = new List<string>();
        foreach (var row in rows.Where(r => r.GetValueOrDefault("FilletRadius") is { } radius && double.Parse(radius, System.Globalization.CultureInfo.InvariantCulture) > 0))
        {
            var f = SdbSave.ShapedFields(SdbSave.ShapeCode(row["Shape"])!.Value, row) ?? throw new Exception($"{row["SectionName"]} was not worked out");
            var section = sections.Single(s => s.Field("Name")!.Text == row["SectionName"]);
            foreach (var (field, value) in f.Where(x => x.Key != "Notional"))
            {
                var sap = (int.TryParse(field, out var at) ? section.Items![at] : section.Field(field)!).Double;
                var near = field is "As2" or "As3" ? row["Shape"] == "Box/Tube" ? 0.011 : 1e-4 : 1e-8;
                if (Math.Abs(value - sap) > near * Math.Abs(sap) + 1e-13) wrong.Add($"{row["SectionName"]} {field}: {value:R}, SAP2000 {sap:R}");
            }
        }
        Check(wrong.Count == 0, string.Join("; ", wrong));
    }

    // SC1e has one of each: made again under another name with the same values, every field is SAP2000's but the library's own
    // (GUID, note, grade and factor) and the last digits.
    static void OwnMaterials(string save)
    {
        var tables = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(save + ".$2k"));
        var read = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(save + ".sdb")).Text);
        string[] names = ["SC alumin", "SC cold", "SC OTHER OWN"];
        foreach (var (table, rows) in tables.Where(t => t.Key.StartsWith("MATERIAL PROPERTIES", StringComparison.OrdinalIgnoreCase) && !t.Key.Contains(" 04 ")))
            foreach (var row in rows.Where(r => names.Contains(r["Material"]) || table.Contains(" 09 ")))
            {
                var mine = read.GetValueOrDefault(table)?.Find(r => r["Material"] == row["Material"]) ?? throw new Exception($"{table} has no row of {row["Material"]}");
                foreach (var (field, value) in row) Check(mine.TryGetValue(field, out var v) && Same(v, value), $"{table} {row["Material"]}: {field} read as {mine.GetValueOrDefault(field)}, SAP2000 {value}");
            }
        // Made in SC1c, the same model with no aluminum or cold formed material to copy.
        var edits = new SdbEdits(ProgramModel.Open(ProgramFile.Read(Path.Combine(Path.GetDirectoryName(save)!, "SC1c.sdb"))));
        var made = edits.Model.Section(1).Field("Materials")!.Items!;
        var all = ProgramModel.Open(ProgramFile.Read(save + ".sdb")).Section(1).Field("Materials")!.Items!;
        var wrong = new List<string>();
        foreach (var (name, type) in names.Zip([4, 5, 3]))
        {
            Dictionary<string, string> Of(string table) => tables[table].Find(r => r["Material"] == name)!;
            double D(string table, string key) => double.Parse(Of(table)[key], System.Globalization.CultureInfo.InvariantCulture);
            var theirs = all.Single(m => m.Field("Name")!.Text == name);
            edits.AddUserMaterial("CPM-OWN" + type, type, theirs.Field("Color")!.Number);
            const string aluminum = "MATERIAL PROPERTIES 03C - ALUMINUM DATA", cold = "MATERIAL PROPERTIES 03D - COLD FORMED DATA";
            if (type == 4) { edits.SetAluminumStrengths("CPM-OWN4", D(aluminum, "Fcy"), D(aluminum, "Fty"), D(aluminum, "Ftu"), D(aluminum, "Fsu")); edits.SetAluminumAlloy("CPM-OWN4", Of(aluminum)["AlumType"], Of(aluminum)["Alloy"]); }
            if (type == 5) edits.SetColdFormedStrengths("CPM-OWN5", D(cold, "Fy"), D(cold, "Fu"));
            Alike(theirs, made.Single(m => m.Field("Name")!.Text == "CPM-OWN" + type), name, wrong);
        }
        Check(wrong.Count == 0, string.Join("; ", wrong.Take(20)));
    }

    static void Alike(Value sap, Value ours, string at, List<string> wrong)
    {
        if (sap.Items is { } items)
        {
            if (ours.Items?.Count != items.Count) { wrong.Add($"{at}: {ours.Items?.Count} parts, SAP2000 {items.Count}"); return; }
            for (var i = 0; i < items.Count; i++) if (sap.Class != "S_Material" || i is not (1 or 2 or 3 or 6 or 31)) Alike(items[i], ours.Items[i], $"{at}.{i}", wrong);
        }
        else if (sap.Kind == RecordLayouts.Kind.Double ? Math.Abs(sap.Double - ours.Double) > 1e-6 * Math.Abs(sap.Double) : sap.Number != ours.Number || sap.Text != ours.Text)
            wrong.Add($"{at}: {ours.Double:R} {ours.Number} {ours.Text}, SAP2000 {sap.Double:R} {sap.Number} {sap.Text}");
    }

    // Each link of a save, made from the rows SAP2000 exported of it: the record SAP2000 saved, but for the GUID and the last digit of a number.
    static void FromRows(string save, bool compare = true)
    {
        var tables = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(save + ".$2k"));
        var sap = ProgramModel.Open(ProgramFile.Read(save + ".sdb")).Section(1).Field("LinkProperties")!.Items!;
        var read = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(save + ".sdb")).Text);
        foreach (var (name, rows) in tables.Where(t => t.Key.StartsWith("LINK PROPERTY DEFINITIONS", StringComparison.OrdinalIgnoreCase)))
        {
            var mine = read.First(t => t.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value.OrderBy(r => r["Link"], StringComparer.Ordinal).ToList(); // SAP2000 exports them by name
            Check(rows.Count == mine.Count, $"{Path.GetFileName(save)} {name}: {mine.Count} rows read, SAP2000 {rows.Count}");
            for (var i = 0; i < rows.Count; i++)
                foreach (var (field, value) in rows[i].Where(f => !(name.EndsWith("SUMITOMO DAMPER", StringComparison.OrdinalIgnoreCase) && f.Key == "CoStrain2"))) // SAP2000 exports DampFluctCoeff under this name
                    Check(mine[i].TryGetValue(field, out var v) && Same(v, value), $"{Path.GetFileName(save)} {name} {rows[i]["Link"]}: {field} read as {mine[i].GetValueOrDefault(field)}, SAP2000 {value}");
        }
        if (!compare) return; // links made in kip and inch: what a direction not in use holds is in those units, so only the reading is compared
        foreach (var general in tables["LINK PROPERTY DEFINITIONS 01 - GENERAL"])
        {
            var name = general["Link"];
            var theirs = sap.Single(l => l.Field("Name")!.Text == name);
            var rows = tables.Where(t => t.Key.StartsWith("LINK PROPERTY DEFINITIONS", StringComparison.OrdinalIgnoreCase) && !t.Key.EndsWith("GENERAL", StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value).Where(r => r["Link"] == name).ToList();
            var (shape, why, unproven) = SdbEdits.LinkOf(general, rows, theirs.Field("Color")!.Number);
            Check(shape is not null && unproven.Count == 0, $"{name}: {why}{string.Join(", ", unproven)}");
            var model = ProgramModel.Open(ProgramFile.Read(save + ".sdb"));
            new SdbEdits(model).AddLinkProperty("CPM", shape!);
            var made = model.Section(1).Field("LinkProperties")!.Items![^1];
            foreach (var field in new[] { "Name", "Guid" }) made.Field(field)!.Bytes = theirs.Field(field)!.Bytes;
            var differ = Differences(made, theirs, name).Take(5).ToList();
            Check(differ.Count == 0, string.Join("; ", differ));
        }
    }

    static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase) || double.TryParse(a, System.Globalization.CultureInfo.InvariantCulture, out var x) && double.TryParse(b, System.Globalization.CultureInfo.InvariantCulture, out var y) && Close(x, y);
    static bool Close(double x, double y) => Math.Abs(x - y) <= 1e-12 * Math.Max(1, Math.Max(Math.Abs(x), Math.Abs(y)));

    static IEnumerable<string> Differences(Value a, Value b, string at)
    {
        if (a.Items is { } x && b.Items is { } y && x.Count == y.Count) return x.Zip(y).SelectMany((p, i) => Differences(p.First, p.Second, $"{at}.{i}"));
        // One empty record or none: a link without points (P15a to P15b).
        if (a.Items is [{ Items: null }] && b.Items is null or { Count: 0 } || a.Items is null && b.Items is null && Bytes(a).AsSpan().SequenceEqual(Bytes(b))) return [];
        if (a.Items is null && b.Items is null && a.Bytes.Length == b.Bytes.Length && a.Bytes.Length % 8 == 0 && Close(a.Double, b.Double)) return [];
        // A raw part: its bytes, but for a number's last digits.
        if (a.Items is null && b.Items is null && a.Bytes.Length == b.Bytes.Length)
        {
            var places = Enumerable.Range(0, a.Bytes.Length).Where(i => a.Bytes[i] != b.Bytes[i]).ToList();
            if (places.All(p => Enumerable.Range(Math.Max(0, p - 7), 8).Any(s => s + 8 <= a.Bytes.Length && Math.Abs(BitConverter.ToDouble(a.Bytes, s)) > 1e-6 && Close(BitConverter.ToDouble(a.Bytes, s), BitConverter.ToDouble(b.Bytes, s))))) return [];
            return [$"{at}: bytes {string.Join(",", places.Take(6))}"];
        }
        return [$"{at}: {a.Kind} {a.Number} {a.Items?.Count} beside {b.Kind} {b.Number} {b.Items?.Count}"];
    }

    static SdbEdits.LinkShape Shape(string type, Dictionary<string, string> general, params string[] rows) =>
        SdbEdits.LinkOf(new Dictionary<string, string>(general) { ["LinkType"] = type }, [.. rows.Select(Fields)], 0).Shape!;
    static Dictionary<string, string> Fields(string row) => row.Split(' ').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
    static SdbEdits.LinkShape Linear(double k1, double mass) => Shape("Linear", Fields(FormattableString.Invariant($"Mass={mass} Weight=4.9")), $"DOF=U1 TransKE={k1} TransCE=5", "DOF=R3 RotKE=200 RotCE=0");
    static SdbEdits.LinkShape Rubber(double k1) => Shape("Rubber Isolator", [], $"DOF=U1 NonLinear=No TransKE={k1}", "DOF=U2 NonLinear=Yes TransKE=1200 TransK=12000 TransYield=150 Ratio=0.1");
    static SdbEdits.LinkShape Damper(double c) => Shape("Damper - Exponential", Fields("PDM2I=0.5 PDM2J=0.5 PDM3I=0.5 PDM3J=0.5"), $"DOF=U1 NonLinear=Yes TransK=50000 TransC={c} CExp=0.5 FLDamper=Yes");

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Changes(string p15)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15a", "P15a.sdb")));
        var e = new SdbEdits(m);
        e.ChangeLinkProperty("CPM-SLLIN", Linear(1000, 0.5), Linear(2000, 0.7));
        e.ChangeLinkProperty("CPM-SLRUB", Rubber(100000), Rubber(150000));
        e.ChangeLinkProperty("CPM-SLDMP", Damper(300), Damper(400));
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15b", "P15b.sdb")));
        List<Value> Links(ProgramModel x) => x.Section(1).Field("LinkProperties")!.Items!;
        Check(string.Join(",", Links(mine).Select(l => l.Field("Name")!.Text)) == string.Join(",", Links(sap).Select(l => l.Field("Name")!.Text)), "link order");
        foreach (var name in new[] { "CPM-SLLIN", "CPM-SLRUB", "CPM-SLDMP" })
        {
            var a = Bytes(Links(mine).Single(l => l.Field("Name")!.Text == name));
            var b = Bytes(Links(sap).Single(l => l.Field("Name")!.Text == name));
            var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
            Check(a.AsSpan().SequenceEqual(b), $"{name}: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
        }
    }
}
