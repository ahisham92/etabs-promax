using System.Buffers.Binary;
using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>An ASCE 7-16 auto seismic load on a Quake pattern, as SAP2000 26.3 saves it (sap-cmd2 D04 on the big-test pile
/// model, D06 on Model-B, Ahmed 2026-12-06). The values are those of SAP2000's own table "AUTO SEISMIC - ASCE 7-16".</summary>
public sealed record SdbAsce716(string Dir, double PercentEcc, string PeriodCalc, string CtAndX, bool UserZ, double R, double Omega,
    double Cd, double I, double Ss, double S1, double TL, string SiteClass, double Fa, double Fv)
{
    /// <summary>The values both saves had: the form's defaults kept in D04, the same values given by
    /// AutoSeismic.SetASCE716 in D06.</summary>
    public static readonly SdbAsce716 Captured = new("X", 0.05, "Prog Calc", "0.028ft, 0.8", false, 8, 3, 5.5, 1, 2.29, 0.869, 8, "B", 0.9, 0.8);
}

public sealed partial class SdbEdits
{
    /// <summary>The fields of the auto seismic record (AutoSeismic@8) as SAP2000 26.3 wrote them in sap-cmd2 D04 and D06:
    /// the general block (field 2), each older code's own block and ASCE 7-16's. The two saves differ only in the top and
    /// bottom of the model in field 2 (bytes 47 and 55, below), so every other byte is SAP2000's own default, and the
    /// values the engineer gives are checked equal to those the saves had (no save has shown where a changed value goes,
    /// or what SAP2000 works out from it: ASCE 7-16's block keeps 1.93, 1.45 and 0.869 beside the values given). Ss, S1,
    /// Fa and Fv are the exception: sap-vars x005 and x006 show where they go (Ehab 2026-12-07).</summary>
    static readonly (string Field, string Hex)[] Asce716Record =
    [
        ("2", "0100020000000100000002000000000000000000F03FEC51B81E85EBA13F000000000000F03F000000000000000000010000000000344000000000000039C09A9999999999A93F00000000000000010000009A9999999999D93F000000000000F03F333333333333F33F000000000000284001000000030000009A9999999999D93F9A9999999999D93FEC51B81E85EBE13F01000000020000000000000000002E40000000000000F03F000000000000F03F000000000000F03F000000000000214001000000030000009A9999999999D93FEC51B81E85EBE13F01000000020000000000000000002E40000000000000F03F0000000000000040333333333333F33F000000000000F03F000000000000F03F000000000000000000000000000000009A9999999999D93F9A9999999999D93F000000000000F83F0000000000002040"),
        ("NBCC95", "010000000400000001000000040000009A9999999999C93F000000000000F03FCDCCCCCCCCCCF43F0000000000001040000000000000F03F"),
        ("IBC2003", "010000000100000003000000000000000000F03F9A9999999999D93F000000000000F03F666666666666F63F000000000000204000000000000008400000000000001640010000000100000003000000000000000000F03F9A9999999999D93F000000000000F03F666666666666F63F00000000000020407B14AE47E17AC43F040000009A9999999999A93F9A9999999999D93F000000000000F03F000000000000F03F010000000AD7A3703D0AD73F000000000000F03F020000000000000000001440333333333333B33F000000000000F03F"),
        ("IBC2006", "00000000000000000000204000000000000008400000000000001640000000000000F03F02000000E63FA4DFBEEE42409CC420B072905EC005393437303452B81E85EB510240022B8716D9CEEB3F000000000000204002000000000000000000F03F000000000000F03F"),
        ("NBCC2005", "000000000000000000001440000000000000F83F000000000000F03F000000000000E03F000000000000F03FC3F5285C8FC2E53FC3F5285C8FC2D53F0AD7A3703D0AC73F000000000000F03F000000000000F03F03000000000000000000F03F000000000000F03F9A9999999999D93F010000000100000002000000333333333333F33F333333333333C33F000000000000E03F00000000000000409A9999999999C93F0000000000000040000000000000F03F333333333333B33F333333333333B33F03000000CDCCCCCCCCCCF43F0AD7A3703D0AB73FA4703D0AD7A3E83F0000000000000040030000009A9999999999D93FCDCCCCCCCCCCF43F0000000000003440666666666666E63F000000000000084000000000000000F03F00"),
        ("IBC2009", "053934373034020000000200000000000000E63FA4DFBEEE42409CC420B072905EC052B81E85EB510240022B8716D9CEEB3F0000000000002040000000000000F03F000000000000F03F000000000000204000000000000008400000000000001640000000000000F03F"),
        ("NBCC2010", "0300000000000000000000000000E03F000000000000F03FC3F5285C8FC2E53FC3F5285C8FC2D53F0AD7A3703D0AC73F9A9999999999B93F000000000000F03F000000000000F03F0000000000001440000000000000F83F000000000000F03F000000000000F03F000000000000F03F"),
        ("IBC2012", "053934373034020000000200000000000000E63FA4DFBEEE42409CC420B072905EC052B81E85EB510240022B8716D9CEEB3F0000000000002040000000000000F03F000000000000F03F000000000000204000000000000008400000000000001640000000000000F03F02000000BCB376DB85FA464064C91CCBBB52294007416C6963756469AEB6627FD93DC93FE9B7AF03E78C0340A5BDC1172653D53F03000000030000000000000000004940020000000200000001000000000000000000F03FECC039234A7BC33F62A1D634EF38DD3FEA95B20C71AC22400000000000001440000000000000F03F333333333333EB3F000000000000F03F0100000002000000000000000000F03F0000000000002040333333333333C33F9A9999999999D93F9A999999"),
        ("10", "9999D93F9A9999999999A93F0100000001000000010000000100000001000000CDCCCCCCCCCCF83F000000000000E83F000000000000F03FCDCCCCCCCCCCF43F000000000000F03F0000000000001640000000000000F03F000000000000F03F000000000000F03F000000000000F03F9A9999999999B93F000000000000F03F"),
        ("NBCC2015", "0300000000000000000000000000E03F000000000000F03FC3F5285C8FC2E53FC3F5285C8FC2D53F0AD7A3703D0AC73F9A9999999999B93F9A9999999999B93F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F0000000000001440000000000000F83F000000000000F03F000000000000F03F000000000000F03F"),
        ("ASCE716", "020000000000000052B81E85EB510240022B8716D9CEEB3F0000000000002040CDCCCCCCCCCCEC3F9A9999999999E93F000000000000204000000000000008400000000000001640000000000000F03F0200000000000000E17A14AE47E1FE3F333333333333F73F022B8716D9CEEB3F000000000000F03F010000000000000000000000000000000000000000"),
        ("User", "000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000"),
    ];

    /// <summary>The classes of the record's own records, by field name (layouts-sap2000.txt, AutoSeismic@8).</summary>
    static readonly Dictionary<string, string> AutoSeismicParts = new()
    {
        ["NBCC95"] = "AutoSeismic_NBCC95", ["IBC2003"] = "AutoSeismic_IBC2003", ["IBC2006"] = "AutoSeismic_IBC2006", ["NBCC2005"] = "AutoSeismic_NBCC2005",
        ["IBC2009"] = "AutoSeismic_IBC2009", ["NBCC2010"] = "AutoSeismic_NBCC2010", ["IBC2012"] = "AutoSeismic_IBC2012", ["NBCC2015"] = "AutoSeismic_NBCC2015",
        ["ASCE716"] = "AutoSeismic_ASCE716", ["User"] = "UserSeismicLoads",
    };

    /// <summary>Gives a Quake pattern an ASCE 7-16 auto seismic load, as SAP2000 26.3 saves it (sap-cmd2 D04: picked in the
    /// Load Patterns form; D06: AutoSeismic.SetASCE716, the same bytes). SAP2000 adds one auto seismic record (code 27,
    /// "ASCE 7-16") and puts 1 in the pattern's field 5, where a pattern with none has 0. In field 2 of the record it keeps
    /// the model's top and bottom, the highest and lowest joint Z (20.000000000000004 and -25 on the pile, 18.4 and 0 on
    /// Model-B, each the joints' own value). A second load, beside other auto seismic and wind
    /// loads or in place of the pattern's own, goes where P1 shows (PutAutoLoad). Any value the saves did not have is refused, named.</summary>
    public void SetAutoSeismicAsce716(string pattern, SdbAsce716 values)
    {
        Unlocked();
        var patterns = List("LoadPatterns");
        var p = patterns.FirstOrDefault(x => x.Field("Name")?.Text == pattern) ?? throw new InvalidDataException($"The model has no load pattern {pattern}.");
        if (!Is(p, "LOADPATTERNARRAY", 3) || p.Field("DesignType")!.Number != 5) throw Refused($"an auto seismic load on {pattern}, which is not a Quake pattern");
        if (p.Items is not { Count: > 5 } pf || pf[5].Kind != Kind.Double || pf[5].Bytes.Length != 8) throw NoTemplate($"load pattern {pattern}'s auto load field");
        var c = SdbAsce716.Captured;
        var differ = new List<string>();
        void Same<T>(string name, T got, T saved) { if (!EqualityComparer<T>.Default.Equals(got, saved)) differ.Add($"{name} {got} (the saves had {saved})"); }
        Same("Dir", values.Dir, c.Dir); Same("PeriodCalc", values.PeriodCalc, c.PeriodCalc);
        Same("UserZ", values.UserZ, c.UserZ);
        // Ct and x and the site class: SAP2000 26.3's P1 save of 2026-12-14 (pc-captures/tonight/results/P1, CPM-EQ-A16CT and
        // CPM-EQ-A16D, each D04's record but for these) keeps the Ct type in ASCE 7-16's block bytes 4 to 7 (0 "0.028ft, 0.8",
        // 1 "0.016ft, 0.9") and the site class in bytes 0 to 3 (B 2, D 4). Other Ct types and site classes no save shows.
        int? ctType = values.CtAndX switch { "0.028ft, 0.8" => 0, "0.016ft, 0.9" => 1, _ => null };
        int? site = values.SiteClass.Trim().ToUpperInvariant() switch { "B" => 2, "D" => 4, _ => null };
        if (ctType is null) differ.Add($"CtAndX {values.CtAndX} (the saves had 0.028ft, 0.8 and 0.016ft, 0.9)");
        if (site is null) differ.Add($"SiteClass {values.SiteClass} (the saves had B and D)");
        if (differ.Count > 0) throw Refused($"an ASCE 7-16 auto seismic load on {pattern} with {string.Join(", ", differ)}; only the values of the saves were shown");
        var points = List("Points");
        if (points.Count == 0) throw NoTemplate("the model's top and bottom (it has no joints)");
        var zs = points.Select(j => j.Field("Z") ?? throw NoTemplate("a joint's Z")).Select(z => z.Double).ToList();

        var record = Blank("AutoSeismic", 8);
        var f = record.Items!;
        if (f.Count != 19 || f[0].Kind != Kind.Int32 || f[1].Kind != Kind.Text) throw NoTemplate("the auto seismic record's layout as the saves showed it");
        f[0].Number = 27;
        SetText(f[1], "ASCE 7-16");
        foreach (var (field, hex) in Asce716Record)
        {
            var bytes = Convert.FromHexString(hex);
            if (AutoSeismicParts.TryGetValue(field, out var cls))
            {
                var at = f.FindIndex(v => v.Name == field);
                if (at < 0) throw NoTemplate($"the auto seismic record's field {field}");
                f[at] = new Value { Kind = Kind.Record, Name = field, Class = cls, Format = 1, Items = [new Value { Kind = Kind.Raw, Bytes = bytes }] };
            }
            else
            {
                PutSeismicBlock(f, field, bytes);
            }
        }
        // Ss, S1, Fa and Fv where the saves showed them in ASCE 7-16's block: Ss 1.5 and S1 0.6 in sap-vars x006 against x005
        // (bytes 8 and 16), Fa and Fv 1 and 1 in x005 against D04's 0.9 and 0.8 (bytes 32 and 40); Ehab 2026-12-07.
        var asce = f.First(v => v.Name == "ASCE716").Items![0].Bytes;
        BinaryPrimitives.WriteInt32LittleEndian(asce.AsSpan(0), site!.Value);
        BinaryPrimitives.WriteInt32LittleEndian(asce.AsSpan(4), ctType!.Value);
        BinaryPrimitives.WriteDoubleLittleEndian(asce.AsSpan(8), values.Ss);
        BinaryPrimitives.WriteDoubleLittleEndian(asce.AsSpan(16), values.S1);
        BinaryPrimitives.WriteDoubleLittleEndian(asce.AsSpan(32), values.Fa);
        BinaryPrimitives.WriteDoubleLittleEndian(asce.AsSpan(40), values.Fv);
        // R, Omega, Cd, I and TL, derived from their neighbours (Ehab 2026-12-07, no save changes them): the block keeps Ss,
        // S1, a double, Fa and Fv at bytes 8 to 40 (x006, x005), as SAP2000's table has Ss, S1, TL, SiteClass, Fa, Fv, so the
        // double at 24 (8 in every save) is TL; then four doubles 8, 3, 5.5 and 1 at 48 to 72, Omega 3 and Cd 5.5 the only
        // such values in the block, in the table's order R, Omega, Cd, I. IBC2012's block in the same record keeps the same
        // run (Ss, S1, TL, Fa, Fv, R, Omega, Cd, I) after its latitude and longitude.
        BinaryPrimitives.WriteDoubleLittleEndian(asce.AsSpan(24), values.TL);
        BinaryPrimitives.WriteDoubleLittleEndian(asce.AsSpan(48), values.R);
        BinaryPrimitives.WriteDoubleLittleEndian(asce.AsSpan(56), values.Omega);
        BinaryPrimitives.WriteDoubleLittleEndian(asce.AsSpan(64), values.Cd);
        BinaryPrimitives.WriteDoubleLittleEndian(asce.AsSpan(72), values.I);
        // The eccentricity ratio: 0.05, the one such value in the general block, at byte 63 after the model's top and
        // bottom (47, 55) in every save (D04, D06, x005, x006).
        BinaryPrimitives.WriteDoubleLittleEndian(f[2].Bytes.AsSpan(63), values.PercentEcc);
        BinaryPrimitives.WriteDoubleLittleEndian(f[2].Bytes.AsSpan(47), zs.Max());
        BinaryPrimitives.WriteDoubleLittleEndian(f[2].Bytes.AsSpan(55), zs.Min());
        PutAutoLoad(pattern, pf, record, wind: false);
    }

    /// <summary>Puts one of the record's own blocks in, by the number the saved records name it with: "2" is the general
    /// block, which holds the eccentricity overrides (none: seven zero bytes from byte 71) in its middle, and "10" the
    /// block between IBC2012's and NBCC2015's.</summary>
    static void PutSeismicBlock(List<Value> f, string field, byte[] bytes)
    {
        void Raw(int at, ReadOnlySpan<byte> b)
        {
            if (f[at].Kind != Kind.Raw || f[at].Bytes.Length != b.Length) throw NoTemplate($"the auto seismic record's field {field}");
            f[at].Bytes = b.ToArray();
        }
        if (field == "10") { Raw(15, bytes); return; }
        if (field != "2" || bytes.Length != 322 || bytes.AsSpan(71, 7).IndexOfAnyExcept((byte)0) >= 0) throw NoTemplate($"the auto seismic record's field {field}");
        Raw(2, bytes.AsSpan(0, 71));
        Raw(7, bytes.AsSpan(78));
    }

    /// <summary>Puts each auto lateral load's own pattern place (1-based, the general block's bytes 2 to 5) right after
    /// the patterns moved: 48 of 48 loads of D04 to D06, S03 to S05 and W6 have it. Taken for a count before, so a pattern
    /// added or deleted left them pointing at another pattern, and SAP2000 26.3 dropped every auto lateral load of the
    /// file on opening it (EN4, 2026-12-22: 28 seismic codes gone).</summary>
    void AutoLoadPlaces()
    {
        var patterns = List("LoadPatterns");
        for (var k = 0; k < patterns.Count; k++)
        {
            if (patterns[k].Items is not { Count: > 5 } pf || pf[5].Kind != Kind.Double || pf[5].Bytes.Length != 8) continue;
            var both = BitConverter.ToInt64(pf[5].Bytes);
            foreach (var (list, at) in new[] { ("AutoSeismicLoads", (int)(both & 0xFFFFFFFF)), ("AutoWindLoads", (int)(both >> 32)) })
            {
                if (at == 0) continue;
                if (root.Field(list)?.Items is not { } loads || at < 0 || at > loads.Count || loads[at - 1].Items is not { Count: > 2 } f || f[2].Bytes.Length < 6)
                    throw NoTemplate($"load pattern {patterns[k].Field("Name")?.Text}'s auto load {at}");
                BinaryPrimitives.WriteInt32LittleEndian(f[2].Bytes.AsSpan(2), k + 1);
            }
        }
    }

    /// <summary>Puts an auto load record in its list and its place in the pattern's field 5: the first whole number for
    /// an auto seismic load, the second for an auto wind load, each 1-based in its own list, as SAP2000 26.3's P1 save
    /// keeps 17 seismic and 8 wind loads side by side (2026-12-14: CPM-EQ-ULOAD 1 ... CPM-EQ-UCOEF 17, CPM-W-A705 1 ...
    /// CPM-W710 8). A pattern that has one already gets the new record in the old one's place, so no other pattern's
    /// place moves.</summary>
    void PutAutoLoad(string pattern, List<Value> pf, Value record, bool wind)
    {
        var name = wind ? "AutoWindLoads" : "AutoSeismicLoads";
        var loads = List(name, create: true);
        var both = BitConverter.ToInt64(pf[5].Bytes);
        int seismicAt = (int)(both & 0xFFFFFFFF), windAt = (int)(both >> 32);
        if ((wind ? seismicAt : windAt) != 0) throw Refused($"an auto {(wind ? "wind" : "seismic")} load on {pattern}, which has an auto {(wind ? "seismic" : "wind")} load");
        var at = wind ? windAt : seismicAt;
        if (at > 0)
        {
            if (at > loads.Count || loads[at - 1].Items is not { Count: > 2 } old || old[2].Bytes.Length < 6) throw NoTemplate($"load pattern {pattern}'s auto load {at}");
            loads[at - 1] = record;
        }
        else
        {
            loads.Add(record);
            Recount(name);
            at = loads.Count;
        }
        pf[5].Bytes = BitConverter.GetBytes(wind ? (long)at << 32 : at);
        AutoLoadPlaces();
    }
}
