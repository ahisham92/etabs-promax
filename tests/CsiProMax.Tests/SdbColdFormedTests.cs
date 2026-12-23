using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;

/// <summary>The cold formed sections the .SDB writer makes are SAP2000 26.3's own: the 64 of DA (samples/sap2000-cold-formed.txt:
/// each one's sizes and its record's numbers) and the eight of P6, P9 and P10 (pc-captures/sap-forms, 2026-12-14).</summary>
static class SdbColdFormedTests
{
    // The record's fields by their place, as the sample file numbers them.
    static readonly Dictionary<string, int> Places = new()
    {
        ["T3"] = 11, ["T2"] = 12, ["Tf"] = 13, ["Tw"] = 14, ["T2b"] = 15, ["Tfb"] = 16, ["Area"] = 27, ["J"] = 28, ["I33"] = 29, ["I22"] = 30, ["As2"] = 31, ["As3"] = 32, ["Z33"] = 33, ["Z22"] = 34,
        ["R33"] = 35, ["R22"] = 36, ["S33Top"] = 43, ["S33Bot"] = 44, ["S22Left"] = 45, ["S22Right"] = 46, ["Cw"] = 63,
    };

    // P6 and P9's C, Z and hat, P10's five (their $2k rows): sizes, then Area, TorsConst, I33, I22, I23, AS2, AS3 and Cw.
    static readonly (string Shape, string Sizes, double[] Values)[] Forms =
    [
        ("Cold Formed Box", "t3=0.2286;t2=0.0762;tw=0.001524;Radius=0.00635", [0.0009011320771907036, 2.9044865539988756E-06, 5.662449516396559E-06, 1.04315573810314E-06, 0, 0.0006487728959999999, 0.00018425769600000002, 0]),
        ("Cold Formed C", "t3=0.2;t2=0.075;tw=0.002;Radius=0.004;LipDepth=0.02", [0.0007468318530717959, 9.957758040957279E-10, 4.596552681579446E-06, 5.51951661588531E-07, 0, 0.00037600000000000003, 0.000252, 4.61538530087042E-09]),
        ("Cold Formed Hat", "t3=0.1;t2=0.15;tw=0.002;Radius=0.004;LipDepth=0.03", [0.000886831853071796, 1.1824424707623947E-09, 2.0130189478865676E-06, 2.65352267348506E-06, 0, 0.00022400000000000002, 0.000552, 3.820581026523974E-09]),
        ("Cold Formed I", "t3=0.2286;t2=0.0762;tw=0.001524;t2b=0.0762;Radius=0.00635", [0.0011333896771907035, 8.774612209636251E-10, 8.65743576205405E-06, 8.990911874960585E-07, 0, 0.0006487728959999999, 0.00041651529599999996, 1.1245445908802433E-08]),
        ("Cold Formed L", "t3=0.1016;tw=0.001524;Radius=0.00635;LipDepth=0.0127", [0.00032746265789302775, 2.5351897003951895E-10, 3.9167168920468615E-07, 3.9167168920468615E-07, -2.3014624029704016E-07, 0.00013083844799999998, 0.00013083844799999998, 1.4322460048230508E-11]),
        ("Cold Formed Pipe", "t3=0.2286;tw=0.001524", [0.001087191567151591, 1.4014853250301456E-05, 7.007426625150728E-06, 7.007426625150728E-06, 0, 0.0008153936753636933, 0.0008153936753636933, 0]),
        ("Cold Formed T", "t3=0.2286;t2=0.0762;tw=0.001524;Radius=0.00635", [0.0009150812385953517, 7.084485742706125E-10, 5.175143605320383E-06, 4.4954559374802925E-07, 0, 0.000672772848, 0.00020825764799999998, -0]),
        ("Cold Formed Z", "t3=0.2;t2=0.075;tw=0.002;Radius=0.004;LipDepth=0.02;LipAngle=90", [0.0007468318530717959, 9.957758040957279E-10, 4.596541327809282E-06, 8.769379433836909E-07, -1.48903260241746E-06, 0.00037600000000000003, 0.000252, 6.2694511689982555E-09]),
    ];
    static readonly string[] FormFields = ["Area", "J", "I33", "I22", "47", "As2", "As3", "Cw"];

    static double V(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
    static Dictionary<string, string> Pairs(string s) => s.Split(';').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);

    static List<(string Shape, Dictionary<string, string> Sizes, Dictionary<int, double> Record)> Saved() =>
        [.. File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "samples", "sap2000-cold-formed.txt")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t'))
            .Select(p => (p[0], Pairs(p[1]), Pairs(p[2]).ToDictionary(x => int.Parse(x.Key, CultureInfo.InvariantCulture), x => V(x.Value))))];

    /// <summary>How near a number is: the last digits, but the warping constant of a Z with sloped lips (said not proven).</summary>
    static double Within(string shape, Dictionary<string, string> sizes, int place) => place == 63 && SdbSave.ColdFormedUnproven(shape, sizes) is not null ? 4e-3 : 1e-11;

    static void Same(string what, double sap, double made, double within)
    {
        if (Math.Abs(made - sap) > Math.Max(Math.Abs(sap) * within, 1e-15)) throw new Exception($"{what}: SAP2000 {sap:R}, made {made:R}");
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sdb cold formed: every number of SAP2000's 64 cold formed records is worked out from the sizes", () =>
        {
            var saved = Saved();
            if (saved.Count != 64 || saved.Select(s => s.Shape).Distinct().Count() != 8) throw new Exception($"{saved.Count} sections in the sample file");
            foreach (var (shape, sizes, record) in saved)
            {
                var name = shape + " " + string.Join(" ", sizes.Values);
                var made = (SdbSave.ColdFormedFields(shape, sizes) ?? throw new Exception(name + ": no section")).Where(f => f.Key != "Notional")
                    .ToDictionary(f => Places.TryGetValue(f.Key, out var at) ? at : int.Parse(f.Key, CultureInfo.InvariantCulture), f => f.Value);
                foreach (var at in record.Keys.Union(made.Keys)) Same($"{name}, field {at}", record.GetValueOrDefault(at), made.GetValueOrDefault(at), Within(shape, sizes, at));
            }
        });
        yield return ("sdb cold formed: the eight sections of SAP2000's own forms (P6, P9, P10) come out the same", () =>
        {
            foreach (var (shape, sizes, values) in Forms)
            {
                var f = SdbSave.ColdFormedFields(shape, Pairs(sizes)) ?? throw new Exception(shape + ": no section");
                for (var k = 0; k < values.Length; k++) Same($"{shape} {sizes}, {FormFields[k]}", values[k], f.GetValueOrDefault(FormFields[k]), 1e-11);
            }
        });
        yield return ("sdb cold formed: only a Z with sloped lips is said not proven, and sizes that leave no flat part make no section", () =>
        {
            foreach (var (shape, sizes, _) in Saved())
                if (SdbSave.ColdFormedUnproven(shape, sizes) is not null != (sizes.TryGetValue("LipAngle", out var angle) && angle != "90")) throw new Exception($"{shape}: {SdbSave.ColdFormedUnproven(shape, sizes)}");
            if (SdbSave.ColdFormedFields("Cold Formed C", Pairs("t3=0.2;t2=0.01;tw=0.002;Radius=0.004;LipDepth=0.02")) is not null) throw new Exception("a C narrower than its corners made a section");
            if (SdbSave.ColdFormedFields("Cold Formed Pipe", Pairs("t3=0.2")) is not null) throw new Exception("a pipe without a thickness made a section");
        });
        // SAP2000's own files (Ahmed's PC, 2026-12-23): DA.sdb and P01.sdb in one folder.
        if (Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") is not { Length: > 0 } folder || !File.Exists(Path.Combine(folder, "DA.sdb"))) yield break;
        yield return ("sdb cold formed: DA's 64 sections put into P01 are DA's records, and read as its .$2k has them (CPM_SAP_SAVES26)", () =>
        {
            const string table = "FRAME SECTION PROPERTIES 01 - GENERAL";
            var was = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, "P01.sdb"))).Text);
            var rows = CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, "DA.$2k")))[table].Where(r => r["Shape"].StartsWith("Cold Formed", StringComparison.Ordinal)).ToList();
            var read = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, "DA.sdb"))).Text)[table].ToDictionary(r => r["SectionName"]);
            if (rows.Count != 64) throw new Exception($"{rows.Count} rows in DA");
            foreach (var r in rows)
                foreach (var (k, v) in r.Where(x => x.Value.Length > 0 && x.Key != "GUID"))
                    if (read[r["SectionName"]].GetValueOrDefault(k) is var got && got != v && !(double.TryParse(got, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && Math.Abs(a - V(v)) <= Math.Abs(a) * 1e-12))
                        throw new Exception($"DA.sdb read: {r["SectionName"]} {k} is {got}, SAP2000's {v}");
            var model = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
            var file = new SdbEdits(model);
            var like = was[table].First(r => r["Shape"] is "I/Wide Flange" or "Box/Tube" or "Pipe")["SectionName"];
            foreach (var r in rows) file.AddShapedSection(r["SectionName"], like, SdbSave.ColdFormedCodes[r["Shape"]], SdbSave.ColdFormedFields(r["Shape"], r)!);
            var sap = ProgramModel.ReadOnly(ProgramFile.Read(Path.Combine(folder, "DA.sdb"))).Section(1).Field("FrameSections")!.Items!.Where(s => s.Class == "SECTIONARRAY").ToDictionary(s => s.Field("Name")!.Text);
            var said = new List<string>();
            foreach (var made in model.Section(1).Field("FrameSections")!.Items!.Where(s => rows.Any(r => r["SectionName"] == s.Field("Name")?.Text)))
            {
                var own = sap[made.Field("Name")!.Text];
                var row = rows.First(r => r["SectionName"] == made.Field("Name")!.Text);
                for (var k = 0; k < own.Items!.Count; k++)
                {
                    var (a, b) = (own.Items[k], made.Items![k]);
                    if (a.Kind == RecordLayouts.Kind.Double) Same($"{row["SectionName"]} field {k}", a.Double, b.Double, Within(row["Shape"], row, k));
                    else if (a.Kind is RecordLayouts.Kind.Int32 or RecordLayouts.Kind.Int16 or RecordLayouts.Kind.Byte && a.Number != b.Number && own.Field("Material") != a && own.Field("Color") != a) said.Add($"{row["Shape"]} field {k}: SAP2000 {a.Number}, made {b.Number}");
                }
                if (own.Field("TimeDependent")?.Items is { } ta && made.Field("TimeDependent")?.Items is { } tb)
                    for (var k = 0; k < ta.Count; k++) if (ta[k].Kind == RecordLayouts.Kind.Double) Same($"{row["SectionName"]} time dependent {k}", ta[k].Double, tb[k].Double, 1e-11);
            }
            if (said.Count > 0) throw new Exception(string.Join("; ", said.Distinct()));
        });
    }
}
