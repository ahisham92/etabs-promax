using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A concrete column's bar sizes by name (Frame Section Property Definitions - Concrete Column Reinforcing: Longitudinal,
/// Corner and Confinement Bar Size; define_frame_rebar sizes), refused on the every-option rerun of 2026-12-15 ("a change
/// to the Concrete Column Reinforcing rows of frame section CPM-RC1 is not written into the .EDB"). ETABS 23.2 keeps each
/// as the bar's place in Define > Reinforcing Bar Sizes, counted from 1, in fields 17, 18 and 19 of the section's
/// ConcreteProperties, and the bar's area, the same eight bytes as the bar's own Area, in fields 20, 21 and 22: its own
/// save of 00-base has ConcCol and COL400 with 8, 8, 3 (bars "20", "20", "10") and 314.20001220703125, the same again,
/// and 78.5, the areas of bars 8 and 3 to the byte.
/// </summary>
public sealed partial class EdbEdits
{
    static readonly string[] ColumnBarFields = ["BarSizeLong", "BarSizeCorn", "BarSizeConf"];

    /// <summary>Gives a concrete column section its bar sizes by name (the ones given; the others stay).</summary>
    public void SetColumnBarSizes(string section, IReadOnlyDictionary<string, string> sizes)
    {
        var s = FrameSectionRecord(section);
        var c = s.Field("Concrete") is { Class: "ConcreteProperties", Format: 6 } own ? own.Items! : throw NoTemplate($"the rebar of frame section {section}");
        if (c.Count < 23 || c[3].Number != 1) throw Refused($"bar sizes on frame section {section}, which is no concrete column");
        var bars = Model.Section(PropertiesSection).Field("Rebars")?.Items ?? throw NoTemplate("the rebar size list");
        for (var k = 0; k < ColumnBarFields.Length; k++)
        {
            if (sizes.GetValueOrDefault(ColumnBarFields[k]) is not { Length: > 0 } bar) continue;
            var at = bars.FindIndex(b => b.Field("Name")?.Text == bar);
            if (at < 0) throw new InvalidDataException($"The model has no rebar size {bar}.");
            if (bars[at].Field("Area") is not { Kind: Kind.Double } area || c[17 + k].Kind != Kind.Int32 || c[20 + k].Kind != Kind.Double)
                throw NoTemplate($"frame section {section}'s bar size fields");
            c[17 + k].Number = at + 1;
            c[20 + k].Bytes = (byte[])area.Bytes.Clone();
        }
        NotProven($"bar sizes of column section {section}");
        Changed();
    }
}
