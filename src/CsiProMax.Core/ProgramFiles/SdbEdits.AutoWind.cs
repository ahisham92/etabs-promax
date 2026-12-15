using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>An ASCE 7 auto wind load on a Wind pattern, in SAP2000 26.3's own words: the direction angle, the basic wind
/// speed in mph (SAP2000 keeps mph for every ASCE 7 edition), the exposure (B or C), the ASCE wind case (1 to 5) and its
/// eccentricities. Its other values are SAP2000's defaults, which the saves kept: windward Cp 0.8, leeward Cp 0.5,
/// exposure from the diaphragms' extents, program-calculated exposure heights, Kzt 1, G 0.85, Kd 0.85, I 1.</summary>
public sealed record SdbWindAsce7(string Code, double Angle, double SpeedMph, string Exposure, int Case, double E1, double E2)
{
    /// <summary>The values SAP2000 26.3's own saves have shown for each edition (x001 and x007: every default).</summary>
    public static SdbWindAsce7 Defaults(string code) => new(code, 0, 70, "B", 5, 0.15, 0.15);
}

public sealed partial class SdbEdits
{
    // SAP2000 26.3's own ASCE 7-16 auto wind record (AutoWind@14), as the Load Patterns form saved it on the big-test pile
    // model: sap-cmd2 D05 (Ahmed's PC, 2026-12-06), its first record CPM-WA (case 1, angle 0, the form's defaults). Field 2
    // is the general block, Exposure every code's own values, BridgeAngles the bridge wind angles (the same bytes in every
    // save). What changes between the saves, and where (Ehab 2026-12-07, record by record):
    //   field 2 bytes 2-5: a number SAP2000 gives each auto lateral record, 2 for the first (D04, D05, D06, w005), the last
    //     one's plus one for the next (D05 2 to 13, x004 3 and 4);
    //   field 2 bytes 10-17: the direction angle (x004 WIND2 90, D05's records at 90);
    //   field 2 bytes 22: 1 in a record SAP2000 took from its tables (x001, x004 WIND1, x007), 0 from the form or the API
    //     (D05, w005, x002, x003, x004 WIND2);
    //   field 2 bytes 27-42: the model's top and bottom, the highest and lowest joint Z (D05 20.000000000000004 and -25 on
    //     the pile, x001 6 and 0 on the sap-vars model), as in the auto seismic record;
    //   Exposure bytes 155-162: the ASCE 7-16 wind speed in mph (x001 70, x002 60, w005 51.4);
    //   Exposure bytes 163-166: the exposure, B 1 and C 2 (x002);
    //   Exposure bytes 215-218, 219-226, 227-234: the ASCE case and its e1 and e2 (D05's twelve records: cases 1 to 4,
    //     e1 and e2 kept 0 in a case that has none; x001 case 5 with 0.15 and 0.15);
    //   Exposure bytes 586-593: 0.17 in kN, so 0.17 / 9.80665019960652 in Tonf (x001 kN and m, D05 Tonf and m).
    static readonly byte[] WindGeneral = Convert.FromHexString("010002000000010000000000000000000000000000000000000000010000000000344000000000000039C0010000009A9999999999E93F000000000000E03F9A9999999999E93F000000000000E03F9A9999999999E93F000000000000E03F00");
    static readonly byte[] WindExposure = Convert.FromHexString(
        "0000000000000000000000000000000000000080514001000000000000000000F03F000000000080514001000000000000000000F03F000000000000F03F666666666666E63F000000000000004001000000000000000000F03F000000000000F03F000000000080514002000000000000000000F03F00000000000000F03F00000000000000000100000000000000000000000000000000000000000000000080514001000000000000000000F03F0000000000000000000000000000F03F333333333333EB3F333333333333EB3F9A9999999999C93F01000000000000000000000000000000000000000000000000003E40000000000000F03F000000000000D03F0000000000804140CDCCCCCCCCCCDC3F0000000000000000000000000000F03F020000009A9999999999A93F010000000000000000000000000000000000000000000000000000000000000000000000F03F00000000000000000000666666666666F63F0000000000000000000000000000000008400000000000004940000000000000F03F0200000002000000000000000000F03F000000000000F03F0000000000405740000000000000F03F333333333333EB3F000000000000F43F000000000080414002000000000000000000F03F000000000000F03F000000000000F03F0000000000004940000000000000F03F02000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F00010000000100000000000000010000005CD761EB4FC0913F02000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F000000000000010000000000000000000000000000000000000000000000000000000000000000000000010000000000000000");
    static readonly byte[] WindBridgeAngles = Convert.FromHexString("00000000000000000000000000594001000000000000000002000000000000000000F03FCDCCCCCCCCCCF43F9A9999999999F93F000000000000004001000000000000F03F0000000000000040333333333333F33F000000000000F03F01000000CDCCCCCCCCCCF43FCDCCCCCCCCCCEC3FCDCCCCCCCCCCEC3F");

    /// <summary>The editions written, with SAP2000's code number and word and the general block's byte 22: ASCE 7-16 as the
    /// form wrote it (D05), ASCE 7-10 as SAP2000's table import wrote it (sap-vars x007, the only save of it: code 19,
    /// "ASCE7-10", and every other byte that of x001, the same import of ASCE 7-16).</summary>
    static readonly Dictionary<string, (int Number, string Word, byte FromTable)> WindEditions = new()
    {
        ["ASCE 7-16"] = (27, "ASCE 7-16", 0),
        ["ASCE 7-10"] = (19, "ASCE7-10", 1),
        // ASCE 7-05: SAP2000 26.3's P12 save (2026-12-14, the table import of each code at its defaults on P01): CPM-W08's
        // record is CPM-W10's (ASCE 7-16) but for the code's number 14, its word "ASCE7-05" and SAP2000's own record
        // number, as ASCE 7-10's is (CPM-W09, number 19). Its other codes differ in more than that (ASCE 7-22's case
        // field 13, the others' exposure), so they stay refused.
        ["ASCE 7-05"] = (14, "ASCE7-05", 1),
        // P12's table imports at the defaults (pc-captures/sap-forms, 2026-12-14), each ASCE 7-16's record but for its number
        // and word and, as every code but ASCE's, exposure 2 and case 1 in the ASCE fields; P14 then moved their own values.
        ["Eurocode1 2005"] = (17, "EUROCODE1 2005", 1),
        ["IS875-1987"] = (13, "IS875 1987", 1),
        ["IS 875-2015"] = (26, "IS 875-2015", 1),
        // ASCE 7-22: P12's record at the defaults (case 13, Create All Cases), P14b's from the window (SetAutoWind722).
        ["ASCE 7-22"] = (36, "ASCE 7-22", 1),
        // User wind loads: P1's CPM-W-USER (2026-12-14), ASCE 7-16's record at the defaults (P1's CPM-WSW) but for its number
        // 11, the table import's byte 22 (1), its word "USER", byte 95 of the general block and two whole numbers of the exposure block (SetAutoWindUser).
        ["User"] = (11, "USER", 1),
    };

    /// <summary>A Wind pattern's User Loads wind with no loads given, as SAP2000 26.3 saved CPM-W-USER in P1 (2026-12-14): ASCE
    /// 7-16's record at its defaults but for the code, byte 95 of the general block (1, where ASCE 7-16 has 0) and, as every
    /// code but ASCE's (P12), exposure 2 and case 1 in the ASCE fields (exposure block 163 and 215; P1's model has the
    /// diaphragm D1, whose 116 bytes in the exposure block move them to 279 and 331 there). P1 gave D1 no force, so a user
    /// wind with loads is refused where the save of it is made (SdbSave.CodeLoads).</summary>
    public void SetAutoWindUser(string pattern) => AddAutoWind(pattern, SdbWindAsce7.Defaults("User"), (g, ex) =>
    {
        g[95] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(ex.AsSpan(163), 2);
        BinaryPrimitives.WriteInt32LittleEndian(ex.AsSpan(215), 1);
    });

    /// <summary>ASCE 7-22 wind in SAP2000 26.3's words (P14b, 2026-12-14, Define > Load Patterns > Modify Lateral Load on
    /// CPM-W11, against P12's defaults): the speed (mph) at byte 155 of the exposure block and the exposure (B 1, C 2) at 163
    /// as in ASCE 7-16; Ke at 167, Kzt at 183, the gust factor and Kd at 191 and 199 (both 0.85, then both 0.9: which is
    /// which is not shown, so only equal values are written); the case at 215 (Create All Cases 13, 2x(+e1) 3) with e1 and
    /// e2 at 219 and 227; the along-wind Cps at 63 and 71 of the general block, the across-wind ones at 79 and 87.</summary>
    public sealed record SdbWind722(double Angle, double SpeedMph, string Exposure, double Ke, double Kzt, double GustAndKd,
        int SapCase, double E1, double E2, double CpwAlong, double CplAlong, double CpwAcross = 0.8, double CplAcross = 0.5);

    public void SetAutoWind722(string pattern, SdbWind722 v)
    {
        if (v.SapCase is not (3 or 13)) throw Refused($"the ASCE 7-22 case of {pattern}; P12 and P14b showed Create All Cases and 2x(+e1) only");
        var exposure = v.Exposure.Trim().ToUpperInvariant() switch { "B" => 1, "C" => 2, _ => 0 };
        if (exposure == 0) throw Refused($"the exposure {v.Exposure} of {pattern}'s ASCE 7-22 wind; P12 and P14b showed B and C only");
        AddAutoWind(pattern, SdbWindAsce7.Defaults("ASCE 7-22"), (g, ex) =>
        {
            BinaryPrimitives.WriteDoubleLittleEndian(g.AsSpan(10), v.Angle);
            foreach (var (at, value) in new[] { (63, v.CpwAlong), (71, v.CplAlong), (79, v.CpwAcross), (87, v.CplAcross) }) BinaryPrimitives.WriteDoubleLittleEndian(g.AsSpan(at), value);
            BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(155), v.SpeedMph);
            BinaryPrimitives.WriteInt32LittleEndian(ex.AsSpan(163), exposure);
            foreach (var (at, value) in new[] { (167, v.Ke), (183, v.Kzt), (191, v.GustAndKd), (199, v.GustAndKd), (219, v.E1), (227, v.E2) }) BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(at), value);
            BinaryPrimitives.WriteInt32LittleEndian(ex.AsSpan(215), v.SapCase);
        });
    }

    /// <summary>The Eurocode 1 2005 or IS 875 wind of a pattern in SAP2000 26.3's words (table "Auto Wind - ..."): its
    /// angle, windward and leeward Cp and the code's own values. Eurocode: speed (m/s), terrain II or III, orography, air
    /// density and structural factor (turbulence 1, SAP2000's default; the Engine has none). IS 875: speed (m/s), terrain
    /// category 2 or 3, k1 and k3 (IS 875-2015's importance factor stays SAP2000's 1.15).</summary>
    public sealed record SdbWindOther(string Code, double Angle, double Cpw, double Cpl, double Speed, int Terrain,
        double K1 = 1, double K3 = 1, double Orography = 1, double Density = 1.25, double Structural = 1, int ImportanceClass = 2);

    /// <summary>Gives a Wind pattern a Eurocode 1 2005 or IS 875 auto wind load: P12's record at the code's defaults, with
    /// the values P14 moved (P14 against P12, the same patterns, Tonf and m): the angle at byte 10 and the Cps at 47 and 55
    /// of the general block; in the exposure block Eurocode's air density at 441, speed 449, terrain 457 (II 2, III 3),
    /// orography 461, turbulence 469, structural factor 477; IS 875's speed at 377, k1 385, terrain 393 (2, 3), k3 409.
    /// Only a model in Tonf and m (P12 and P14's) and only the terrains P14 showed.</summary>
    public void SetAutoWindOther(string pattern, SdbWindOther v)
    {
        var euro = v.Code == "Eurocode1 2005";
        if (!euro && v.Code is not ("IS875-1987" or "IS 875-2015")) throw Refused($"an auto wind load of the code {v.Code} on {pattern}; P12 and P14 showed Eurocode1 2005, IS875-1987 and IS 875-2015");
        if (root.Field("StartUp")?.Items?[0].Number != 12) throw Refused($"a {v.Code} wind in a model not in Tonf and m; P12 and P14 were in Tonf, m");
        if (v.Terrain is not (2 or 3)) throw Refused($"the terrain {v.Terrain} of {pattern}'s {v.Code} wind; P14 showed {(euro ? "II and III" : "2 and 3")} only");
        AddAutoWind(pattern, SdbWindAsce7.Defaults(v.Code), (g, ex) =>
        {
            BinaryPrimitives.WriteDoubleLittleEndian(g.AsSpan(10), v.Angle);
            BinaryPrimitives.WriteDoubleLittleEndian(g.AsSpan(47), v.Cpw);
            BinaryPrimitives.WriteDoubleLittleEndian(g.AsSpan(55), v.Cpl);
            BinaryPrimitives.WriteInt32LittleEndian(ex.AsSpan(163), 2);
            BinaryPrimitives.WriteInt32LittleEndian(ex.AsSpan(215), 1);
            if (euro)
            {
                BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(441), v.Density);
                BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(449), v.Speed);
                BinaryPrimitives.WriteInt32LittleEndian(ex.AsSpan(457), v.Terrain);
                BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(461), v.Orography);
                BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(469), 1);
                BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(477), v.Structural);
            }
            else
            {
                BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(377), v.Speed);
                BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(385), v.K1);
                BinaryPrimitives.WriteInt32LittleEndian(ex.AsSpan(393), v.Terrain);
                BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(409), v.K3);
                // IS 875-2015's importance factor by its place in SAP2000's list (1.00, 1.15, 1.30): 2 in P12, 3 for 1.30 in P14b.
                BinaryPrimitives.WriteInt32LittleEndian(ex.AsSpan(397), v.ImportanceClass);
            }
        });
    }

    /// <summary>Gives a Wind pattern an ASCE 7 auto wind load as SAP2000 26.3 saves it (see the bytes above). SAP2000 adds
    /// one record to the model's auto wind list and puts its place (1-based) in the second whole number of the pattern's
    /// field 5 (x004: WIND1 1, WIND2 2; D05: 1 to 12), where an auto seismic load has its own in the first. ASCE 7-10's
    /// record is ASCE 7-16's with its own code number and word (x007 against x001), so its values go where 7-16's do. A model in units
    /// other than kN or Tonf and m is refused; auto seismic loads may sit beside it, as in P1 (PutAutoLoad).</summary>
    public void SetAutoWindAsce7(string pattern, SdbWindAsce7 values) => AddAutoWind(pattern, values, null);

    void AddAutoWind(string pattern, SdbWindAsce7 values, Action<byte[], byte[]>? other)
    {
        Unlocked();
        if (!WindEditions.TryGetValue(values.Code, out var edition)) throw Refused($"an auto wind load of the code {values.Code} on {pattern}; only ASCE 7-16, 7-10 and 7-05 were in the saves");
        var p = List("LoadPatterns").FirstOrDefault(x => x.Field("Name")?.Text == pattern) ?? throw new InvalidDataException($"The model has no load pattern {pattern}.");
        if (!Is(p, "LOADPATTERNARRAY", 3) || p.Field("DesignType")!.Number != 6) throw Refused($"an auto wind load on {pattern}, which is not a Wind pattern");
        if (p.Items is not { Count: > 5 } pf || pf[5].Kind != Kind.Double || pf[5].Bytes.Length != 8) throw NoTemplate($"load pattern {pattern}'s auto load field");
        if (values.Case is < 1 or > 5) throw Refused($"the ASCE wind case {values.Case} on {pattern}; SAP2000 has cases 1 to 4 and 5 (all)");
        var exposure = values.Exposure.Trim().ToUpperInvariant() switch { "B" => 1, "C" => 2, _ => 0 };
        if (exposure == 0) throw Refused($"the exposure {values.Exposure} of {pattern}'s wind; the saves showed B and C only");
        var units = root.Field("StartUp")?.Items?[0].Number;
        var pressure = units switch { 6 => 0.17, 12 => 0.17 * (1 / MaterialGravity), _ => throw Refused($"an auto wind load in a model whose units are {units}; kN, m (6) and Tonf, m (12) were in the saves") };
        var points = List("Points");
        if (points.Count == 0) throw NoTemplate("the model's top and bottom (it has no joints)");
        var zs = points.Select(j => (j.Field("Z") ?? throw NoTemplate("a joint's Z")).Double).ToList();

        var record = Blank("AutoWind", 14);
        var f = record.Items!;
        if (f.Count != 5 || f[0].Kind != Kind.Int32 || f[1].Kind != Kind.Text || f[2].Kind != Kind.Raw || f[2].Bytes.Length != WindGeneral.Length)
            throw NoTemplate("the auto wind record's layout as the saves showed it");
        f[0].Number = edition.Number;
        SetText(f[1], edition.Word);
        var general = (byte[])WindGeneral.Clone();
        BinaryPrimitives.WriteDoubleLittleEndian(general.AsSpan(10), values.Angle);
        general[22] = edition.FromTable;
        BinaryPrimitives.WriteDoubleLittleEndian(general.AsSpan(27), zs.Max());
        BinaryPrimitives.WriteDoubleLittleEndian(general.AsSpan(35), zs.Min());
        f[2].Bytes = general;
        var ex = (byte[])WindExposure.Clone();
        BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(155), values.SpeedMph);
        BinaryPrimitives.WriteInt32LittleEndian(ex.AsSpan(163), exposure);
        BinaryPrimitives.WriteInt32LittleEndian(ex.AsSpan(215), values.Case);
        // SAP2000 keeps 0 for an eccentricity the case has not: e1 and e2 in cases 1 and 3, e2 in case 2 (D05).
        BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(219), values.Case is 2 or 4 or 5 ? values.E1 : 0);
        BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(227), values.Case is 4 or 5 ? values.E2 : 0);
        BinaryPrimitives.WriteDoubleLittleEndian(ex.AsSpan(586), pressure);
        other?.Invoke(general, ex);
        f[3] = new Value { Kind = Kind.Record, Name = "Exposure", Class = "AutoExposure", Format = 1, Items = [new Value { Kind = Kind.Raw, Bytes = ex }] };
        f[4] = new Value { Kind = Kind.Record, Name = "BridgeAngles", Class = "S_WindBridgeAngles", Format = 2, Items = [new Value { Kind = Kind.Raw, Bytes = (byte[])WindBridgeAngles.Clone() }] };
        PutAutoLoad(pattern, pf, record, wind: true);
    }
}
