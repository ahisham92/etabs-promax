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
    };

    /// <summary>Gives a Wind pattern an ASCE 7 auto wind load as SAP2000 26.3 saves it (see the bytes above). SAP2000 adds
    /// one record to the model's auto wind list and puts its place (1-based) in the second whole number of the pattern's
    /// field 5 (x004: WIND1 1, WIND2 2; D05: 1 to 12), where an auto seismic load has its own in the first. ASCE 7-10's
    /// record was shown only at SAP2000's defaults, so any other value of it is refused, named; so is a model in units
    /// other than kN or Tonf and m, and a model with an auto seismic load (no save had both).</summary>
    public void SetAutoWindAsce7(string pattern, SdbWindAsce7 values)
    {
        Unlocked();
        if (!WindEditions.TryGetValue(values.Code, out var edition)) throw Refused($"an auto wind load of the code {values.Code} on {pattern}; only ASCE 7-16 and ASCE 7-10 were in the saves");
        var p = List("LoadPatterns").FirstOrDefault(x => x.Field("Name")?.Text == pattern) ?? throw new InvalidDataException($"The model has no load pattern {pattern}.");
        if (!Is(p, "LOADPATTERNARRAY", 3) || p.Field("DesignType")!.Number != 6) throw Refused($"an auto wind load on {pattern}, which is not a Wind pattern");
        if (p.Items is not { Count: > 5 } pf || pf[5].Kind != Kind.Double || pf[5].Bytes.Any(b => b != 0)) throw Refused($"an auto wind load on {pattern}, which has an auto lateral load already; the saves added one to a pattern with none");
        if (values.Case is < 1 or > 5) throw Refused($"the ASCE wind case {values.Case} on {pattern}; SAP2000 has cases 1 to 4 and 5 (all)");
        var exposure = values.Exposure.Trim().ToUpperInvariant() switch { "B" => 1, "C" => 2, _ => 0 };
        if (exposure == 0) throw Refused($"the exposure {values.Exposure} of {pattern}'s wind; the saves showed B and C only");
        if (values.Code != "ASCE 7-16")
        {
            var d = SdbWindAsce7.Defaults(values.Code);
            var differ = new List<string>();
            if (values.SpeedMph != d.SpeedMph) differ.Add($"wind speed {values.SpeedMph} mph");
            if (exposure != 1) differ.Add($"exposure {values.Exposure}");
            if (values.Case != d.Case || values.E1 != d.E1 || values.E2 != d.E2) differ.Add($"case {values.Case} with e1 {values.E1} and e2 {values.E2}");
            if (differ.Count > 0) throw Refused($"{values.Code} wind on {pattern} with {string.Join(", ", differ)}; its only save (x007) kept SAP2000's defaults (70 mph, B, case 5, 0.15 and 0.15)");
        }
        if (List("AutoSeismicLoads", create: true).Count > 0) throw Refused($"an auto wind load on {pattern} in a model that has an auto seismic load; no save had both");
        var units = root.Field("StartUp")?.Items?[0].Number;
        var pressure = units switch { 6 => 0.17, 12 => 0.17 * (1 / MaterialGravity), _ => throw Refused($"an auto wind load in a model whose units are {units}; kN, m (6) and Tonf, m (12) were in the saves") };
        var points = List("Points");
        if (points.Count == 0) throw NoTemplate("the model's top and bottom (it has no joints)");
        var zs = points.Select(j => (j.Field("Z") ?? throw NoTemplate("a joint's Z")).Double).ToList();

        var loads = List("AutoWindLoads", create: true);
        var number = loads.Count == 0 ? 2 : loads.Max(r => r.Items is { Count: > 2 } x && x[2].Bytes.Length >= 6 ? BitConverter.ToInt32(x[2].Bytes, 2) : throw NoTemplate("an auto wind record's number")) + 1;
        var record = Blank("AutoWind", 14);
        var f = record.Items!;
        if (f.Count != 5 || f[0].Kind != Kind.Int32 || f[1].Kind != Kind.Text || f[2].Kind != Kind.Raw || f[2].Bytes.Length != WindGeneral.Length)
            throw NoTemplate("the auto wind record's layout as the saves showed it");
        f[0].Number = edition.Number;
        SetText(f[1], edition.Word);
        var general = (byte[])WindGeneral.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(general.AsSpan(2), number);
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
        f[3] = new Value { Kind = Kind.Record, Name = "Exposure", Class = "AutoExposure", Format = 1, Items = [new Value { Kind = Kind.Raw, Bytes = ex }] };
        f[4] = new Value { Kind = Kind.Record, Name = "BridgeAngles", Class = "S_WindBridgeAngles", Format = 2, Items = [new Value { Kind = Kind.Raw, Bytes = (byte[])WindBridgeAngles.Clone() }] };
        loads.Add(record);
        Recount("AutoWindLoads");
        pf[5].Bytes = BitConverter.GetBytes((long)loads.Count << 32);
    }
}
