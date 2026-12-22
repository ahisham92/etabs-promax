using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Define > Load Combinations > Convert Combos to Nonlinear Cases, as SAP2000 26.3 does it (sap-kind-cd N02,
/// Ahmed's PC 2026-12-06: ULT on the pile model became the nonlinear static case ULT-NL, and ULT was left holding that
/// case alone, factor 1).</summary>
public sealed partial class SdbEdits
{
    /// <summary>The case the window's Convert made of ULT on the pile model (N02): nonlinear static, initial conditions
    /// zero, full load, P-Delta, final state only, iterative events, the joint it monitors in U1, no run block. Its
    /// loads, place and monitored joint are set for each new case.</summary>
    static readonly byte[] NonlinearStaticSeed = Convert.FromHexString("0111414E414C595349534341534541525241590900000006554C542D4E4C2430383836366136362D636365632D343364342D616362362D3436323332666239373732650000020000000000000000000000000000000000000000000000000000000002000000010200000001074C41415252415902000000000000000100000001000000000000000000000000000000010000000000000000000000333333333333F33F0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000001074C41415252415902000000000000000100000002000000000000000000000000000000010000000000000000000000333333333333FB3F00000000000000000000000000000000000000000000000000000000000000000001000000010000000100000001000000010000000101000000010954594E4C434469737001000000010000009800000001000000000000000000F03F000000000000000000000001000000000000000000F03F0100000001000000000000000000F03F00000000000000000000000000004E4004000000010000000100000000000059409A9999999999A93F02000000010000000110494E544547524154494F4E41525241590100000004000000000000000000E03F000000000000D03F000000000000F03F000000000000E03F555555555555C53F000000000000F03F000000000000000000000000000000000000000000000000000000000000E03F000000000000D03F000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000114534F4C5554494F4E434F4E54524F4C4152524159050000000C000000010000000100000095D626E80B2E113E000000000000000000000000000000000100000006000000640000009A9999999999B93F0000000000000000000000000000000032000000C80000002D431CEBE2361A3F2D431CEBE2361A3F7B14AE47E17A843F7B14AE47E17A843F0A0000002800000001140000009A9999999999B93F17D9CEF753E3F93F01000000000A000000640000000000000000000101000000C80000000000000000000000010000000000000000000000F168E388B5F8E43EF168E388B5F8E43E000000000000F03F64000000020000000000000001000000010000001800000001000001050000008DEDB5A0F7C6B03E0200000001114E4F4E4C494E45415249545941525241590200000000010000000110544152474554464F5243454152524159010000007B14AE47E17A843F0A00000000000000000000F03F000000000000000000000107444441525241590200000000000000000000000000000000000000000000000000F03F00000000000024400000000000000000000000000000000000010000000107444441525241590200000000000000000000000000000000000000000000000000F03F000000000000244000000000000000000000000000000000000100000000000000000000000000000000000000000000000000000000000000F03F01000000000000000001000000000000000000004000000000011A4144444954494F4E414C4652455155454E434945534152524159010000000000000000000000000000000001164859535445524554494344414D50494E474152524159010000000100000000000000000000009A9999999999A93F0100000000000000000000010000000100000000000000010000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000100000000000001000000000600000000000000000000000000000000000000F03F000000000000000000000000000000000116535F535349436F6E74726F6C506172616D657465727301000000000000000000000000000000000000000000000000000000000000000100000001000000000000F03F050000000115535F576176654669656C64506172616D65746572730100000001000000000000000000000001010101010000000000000000000000000000000000000000000000000100000001010000000116535F57617665436F6D706F736974696F6E526174696F01000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F0123535F5353494672657175656E6379526573706F6E7365496E746572706F6C6174696F6E0100000000010000000000407F40000000000000000000000000000000000000000000407F400A00000000000000000000000000");

    /// <summary>Where the monitored joint's 1-based place sits in the case's nonlinear displacement record (N02: 152,
    /// joint 183, after a 1).</summary>
    const int MonitoredJoint = 4;

    /// <summary>Converts a linear combination into a nonlinear static case of the same loads, as the window's Convert does
    /// (N02): the case is named after the combination with "-NL", holds each load pattern with its factor, and the
    /// combination keeps only that case at factor 1.</summary>
    public void ConvertComboToNonlinear(string combo, string name, IReadOnlyList<(string Pattern, double Factor)> loads, string? monitor = null)
    {
        Unlocked();
        var c = List("Combinations").FirstOrDefault(x => x.Field("Name")?.Text == combo) ?? throw new InvalidDataException($"The model has no combination {combo}.");
        if (c.Field("Type")!.Number != 0) throw Refused($"converting combination {combo}, which is not Linear Add");
        AddConvertedCase(name, loads, monitor);
        SetCombinationCases(combo, [(name, 1.0)]);
    }

    /// <summary>Adds the nonlinear static case the window's Convert makes, as N02 holds ULT-NL (the API's StaticNonlinear.SetCase
    /// gives a few other bytes, sap-kinds-am N01: <see cref="AddNonlinearStaticCase"/>). SAP2000 monitors U1 at the first joint
    /// (in the model's own joint order) at the highest Z (N02: joint 183, the first of the pile model's joints at
    /// 20.000000000000004; N03 on D19011 the same rule). A monitored joint given (MonitorJt) must be that one. The case's design type codes follow its patterns as a linear static case's do (Dead first:
    /// 1 and 1 in N02), and each design limit state that lists every case gets an entry of 0 for it.</summary>
    void AddConvertedCase(string name, IReadOnlyList<(string Pattern, double Factor)> loads, string? monitor = null)
    {
        if (loads.Count == 0) throw new ArgumentException("A case needs at least one load.");
        Unlocked();
        var cases = List("LoadCases");
        if (cases.Any(c => c.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a load case {name}.");
        if ((root.Field("Combinations")?.Items ?? []).Any(c => c.Field("Name")?.Text == name)) throw Refused($"a load case named {name}, which a combination is named already");
        var loadCase = Fresh(Model.Layouts.ReadRecord(NonlinearStaticSeed, Model.Version));
        SetText(loadCase.Field("Name")!, name);
        var patterns = List("LoadPatterns");
        var like = loadCase.Field("Loads")!.Items![0];
        var entries = new List<Value>();
        var types = new List<long>();
        foreach (var (pattern, factor) in loads)
        {
            var p = patterns.FindIndex(x => x.Field("Name")?.Text == pattern);
            if (p < 0) p = patterns.FindIndex(x => string.Equals(x.Field("Name")?.Text, pattern, StringComparison.OrdinalIgnoreCase));
            if (p < 0) throw new InvalidDataException($"The model has no load pattern {pattern}.");
            var type = patterns[p].Field("DesignType")!.Number;
            if (!CaseCodes.ContainsKey(type)) throw NoTemplate($"the case codes of design type {type}");
            types.Add(type);
            var e = Clone(like);
            e.Field("LoadPattern")!.Number = p + 1;
            SetDouble(e.Field("ScaleFactor")!, factor);
            // The entry's last bytes are those of the pattern's entry in its own linear static case (N02: DEAD's zeros,
            // Live's four 1s; N03 the same for OW, PARTITION, SDL, ST-D), zeros when no case holds the pattern alone.
            var own = cases.Where(x => x.Field("Type")?.Number == 1 && x.Field("Loads")?.Items is [{ } only] && only.Field("LoadPattern")?.Number == p + 1)
                .OrderBy(x => x.Field("Name")?.Text == patterns[p].Field("Name")?.Text ? 0 : 1).Select(x => x.Field("Loads")!.Items![0].Items![8]).FirstOrDefault();
            e.Items![8].Bytes = own is not null && own.Kind == e.Items[8].Kind && own.Bytes.Length == e.Items[8].Bytes.Length ? (byte[])own.Bytes.Clone() : new byte[e.Items[8].Bytes.Length];
            entries.Add(e);
        }
        var list = loadCase.Field("Loads")!;
        list.Items = entries;
        Count(list);
        loadCase.Field("NumLoads")!.Number = entries.Count;
        var caseType = types.Contains(1) ? 1 : types[0];
        var bytes = CaseBytes(loadCase);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType), (int)CaseCodes[caseType].Type);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType2), (int)CaseCodes[types[0]].Second);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CasePlace), cases.Count);

        var points = List("Points");
        if (points.Count == 0) throw Refused($"nonlinear case {name} in a model with no joints to monitor");
        var top = points.Max(p => p.Field("Z")!.Double);
        var monitored = points.FindIndex(p => p.Field("Z")!.Double == top) + 1;
        if (monitor is { Length: > 0 } && points[monitored - 1].Field("Name")?.Text != monitor)
            throw Refused($"nonlinear case {name} monitoring joint {monitor}; SAP2000's Convert monitors the first joint at the highest Z, {points[monitored - 1].Field("Name")?.Text}");
        var disp = loadCase.Field("NonlinearDisp")?.Items is [{ Items: [{ Kind: Kind.Raw } raw, ..] }] && raw.Bytes.Length > MonitoredJoint + 4 ? raw.Bytes : throw NoTemplate("the case's monitored joint");
        BinaryPrimitives.WriteInt32LittleEndian(disp.AsSpan(MonitoredJoint), monitored);

        // The design limit states list the new case unchosen (N02: an entry of 0 in both of the pile model's).
        NewLimitStateEntries(caseType, cases.Count, 0);
        cases.Add(loadCase);
        Recount("LoadCases");
    }

    /// <summary>Gives a linear combination a new list of load cases and factors, as RespCombo.SetCaseList does after the
    /// window's Convert (N02: ULT left holding ULT-NL at 1, its field 22 the case's type). Entries copy the
    /// combination's first case entry; one naming a combination is refused (not seen).</summary>
    public void SetCombinationCases(string combo, IReadOnlyList<(string Case, double Factor)> entries)
    {
        Unlocked();
        if (entries.Count == 0) throw Refused($"combination {combo} with nothing in it");
        var c = List("Combinations").FirstOrDefault(x => x.Field("Name")?.Text == combo) ?? throw new InvalidDataException($"The model has no combination {combo}.");
        if (c.Field("Type")!.Number != 0) throw Refused($"changing the cases of combination {combo}, which is not Linear Add");
        var old = c.Field("Cases")?.Items ?? [];
        var like = old.FirstOrDefault(e => Is(e, "CLARRAY", 1) && e.Items![0].Number == 0) ?? throw NoTemplate($"a case entry of combination {combo}");
        if (c.Items![22].Kind is not (Kind.Int32 or Kind.Int16 or Kind.Byte)) throw Refused($"changing combination {combo}, a combination of a shape not seen");
        var cases = List("LoadCases");
        var list = new List<Value>();
        foreach (var (name, factor) in entries)
        {
            var place = cases.FindIndex(x => x.Field("Name")?.Text == name);
            if (place < 0) throw Refused($"combination {combo} naming {name}, which is not a load case of the model");
            var e = Clone(like);
            e.Field("Case")!.Number = place + 1;
            SetDouble(e.Field("ScaleFactor")!, factor);
            list.Add(e);
        }
        var cl = c.Field("Cases")!;
        cl.Items = list;
        Count(cl);
        c.Field("NumCases")!.Number = list.Count;
        c.Items[22].Number = list.Max(e => (long)BinaryPrimitives.ReadInt32LittleEndian(CaseBytes(cases[(int)e.Field("Case")!.Number - 1]).AsSpan(CaseType)));
    }
}
