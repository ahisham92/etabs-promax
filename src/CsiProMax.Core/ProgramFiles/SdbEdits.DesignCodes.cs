using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class SdbEdits
{
    /// <summary>The design codes two real files hold (Model-B the older of each pair, P01 the newer, both saved by SAP2000 26.3): one
    /// record keeps every code's settings at the same places, and only these bytes differ. AISC 360-16 has 0.95 at 458 where
    /// 360-10 has 0.9. The steel record's last byte is not the code's: it says that the model has steel overwrites (MarkSteelOverwrites). No save shows one file before and after its code is changed, so a change is named not proven.</summary>
    static readonly (string Record, string Code, int Length, (int At, string Hex)[] Bytes)[] DesignCodeBytes =
    [
        ("SteelPreferences", "AISC 360-10", 1206, [(458, "CDCCCCCCCCCCEC"), (530, "01")]),
        ("SteelPreferences", "AISC 360-16", 1206, [(458, "666666666666EE"), (530, "02")]),
        ("ConcretePreferences", "ACI 318-14", 1093, [(44, "01"), (721, "000000000000F0"), (735, "F0"), (769, "0000000000000000000000000000000001"), (789, "01")]),
        ("ConcretePreferences", "ACI 318-19", 1093, [(44, "02"), (721, "666666666666D6"), (735, "E0"), (769, "9A9999999999D93F333333333333D33F00"), (789, "00")]),
        ("ColdFormedPreferences", "AISI-ASD96", 481, [(128, "00"), (132, "00"), (142, "0000"), (150, "0000"), (157, "000000"), (166, "0000"), (174, "0000"), (270, "0000")]),
        ("ColdFormedPreferences", "AISI-16", 481, [(128, "01"), (132, "01"), (142, "5E40"), (150, "5E40"), (157, "807640"), (166, "6E40"), (174, "6E40"), (270, "E83F")]),
    ];

    /// <summary>Changes the code of a design (Design > ... > View/Revise Preferences > Design Code). A setting the two codes keep
    /// alike stays as it is in the file. For any other code of SAP2000's own lists (SapDesign) the name alone is written, as ETABS 23.2 does in its
    /// saves PR00 to PR28 (2026-12-23): the values stay, and SAP2000 shows them under the new code. A name SAP2000 does not list is refused.</summary>
    /// <param name="record">SteelPreferences, ConcretePreferences, AluminumPreferences, ColdFormedPreferences or ConcreteShellPreferences.</param>
    public void SetDesignCode(string record, string code)
    {
        Unlocked();
        var own = root.Field(record) ?? throw Refused($"the design code {code}: the file has no {record}");
        var from = own.Field("Code")?.Text ?? "";
        var kind = SapDesign.Kinds.First(k => k.Record == record).Kind;
        if (from == code || SapDesign.TableCode(kind, from).Equals(SapDesign.TableCode(kind, code), StringComparison.OrdinalIgnoreCase)) return;
        if (SapDesign.NoLonger(kind, code)) throw Refused($"the design code {from} changed to {code}: SAP2000 26.3 does not take {code} any more (asked by its own SetCode, 2026-12-24)");
        // The file has the code by the program's own name, which is not always the one in its tables' names (CSA A23.3-19, CSA-A233-19).
        var listed = SapDesign.Codes(kind).FirstOrDefault(c => c.Equals(SapDesign.TableCode(kind, code), StringComparison.OrdinalIgnoreCase)) is { } known ? SapDesign.FileCode(kind, known) : throw Refused($"the design code {from} changed to {code}: SAP2000 26.3 does not list {code} for {kind.ToLowerInvariant()} design");
        var to = DesignCodeBytes.FirstOrDefault(c => c.Record == record && c.Code == code);
        if (to.Bytes is null || !DesignCodeBytes.Any(c => c.Record == record && c.Code == from))
        {
            SetText(own.Field("Code")!, listed);
            NotProven($"the design code {from} changed to {listed} by its name alone: look over that design's preferences");
            return;
        }
        var block = own.Items!.LastOrDefault(v => v.Kind == Kind.Raw);
        if (block is null || block.Bytes.Length != to.Length) throw NoTemplate($"the {record} of the shape SAP2000 26.3 saved");
        var b = (byte[])block.Bytes.Clone();
        foreach (var (at, hex) in to.Bytes) Convert.FromHexString(hex).CopyTo(b, at);
        block.Bytes = b;
        SetText(own.Field("Code")!, code);
        NotProven($"the design code {from} changed to {code}: look over that design's preferences");
    }

    /// <summary>Sets a material's grade, the text SAP2000 shows beside its type (the record's own Grade; "" is none).</summary>
    public void SetMaterialGrade(string name, string grade)
    {
        Unlocked();
        var m = List("Materials").Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no material {name}.");
        SetText(m.Field("Grade") ?? throw NoTemplate("a material's grade"), grade);
    }
}
