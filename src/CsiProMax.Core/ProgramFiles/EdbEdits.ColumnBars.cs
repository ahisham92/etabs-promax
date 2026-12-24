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
            // The area the section's own words give stays where it is this bar's to six places: 314.2 beside the bar's single-precision
            // 314.2000122 read back as another area, and a circle's new size was refused for it (2026-12-23).
            if (Math.Abs(c[20 + k].Double - area.Double) > 1e-6 * area.Double) c[20 + k].Bytes = (byte[])area.Bytes.Clone();
        }
        DrawColumnBars(s);
        NotProven($"bar sizes of column section {section}");
        Changed();
    }

    /// <summary>
    /// Draws a concrete column's bars again after its cover, bars or ties changed. The program keeps each bar of a column
    /// section, its place, area and diameter, and they always follow the section's cover, tie, bar area and counts: so on
    /// every column rectangle, trapezoid and circle of Ehab's SAFE 20.1 saves and of the ETABS 19.1 to 23.2 and SAFE 22.7 files
    /// (2026-12-23). Until then the drawn bars stayed as they were before the change.
    /// Bars that do not fit (a column of 0.6 in by 0.3 in with 40 mm cover, the option rows on Ehab's RC-PN) are left as drawn and said
    /// at the save: the sizes are the engineer's, so the save is not refused for them.
    /// </summary>
    void DrawColumnBars(Value section)
    {
        var s = section.Items!;
        if (section.Field("Concrete")?.Items is not { Count: > 22 } c || c[3].Number != 1 || section.Field("Rebars")?.Items is not { Count: > 0 }) return;
        double d = s[12].Double, b = s[13].Double, inset = Safe20BarInset(c);
        // A ring in a rectangle goes round its middle, inside its short side.
        if (section.Field("Shape")!.Number == 8 && c[10].Number == 2)
        {
            if (c[13].Number < 3 || 2 * inset >= Math.Min(d, b)) { NotProven($"bars of column section {s[0].Text} that do not fit in it: drawn as before"); return; }
            var round = Math.Min(d, b);
            Safe20Bars(section, [.. RingBars(c, round).Select(p => (p.Item1 + (b - round) / 2, p.Item2 + (d - round) / 2))]);
        }
        else if (section.Field("Shape")!.Number is 8 or TrapezoidShape)
        {
            var bottom = section.Field("Shape")!.Number == 8 ? b : s[IsSafe20 ? 18 : 17].Double;
            if (c[14].Number < 2 || c[15].Number < 2 || 2 * inset >= Math.Min(d, Math.Min(b, bottom))) { NotProven($"bars of column section {s[0].Text} that do not fit in it: drawn as before"); return; }
            Safe20Bars(section, SideBars(c, d, b, bottom));
        }
        else if (section.Field("Shape")!.Number is ConcreteTeeShape or ConcreteLShape)
        {
            double tf = s[SectionAt(section, 14)].Double, web = Math.Min(s[SectionAt(section, 15)].Double, s[SectionAt(section, 16)].Double);
            if (c[14].Number < 2 || c[15].Number < 2 || 2 * inset >= Math.Min(Math.Min(d, b), Math.Min(tf, web))) { NoSaveShows($"bars of column section {s[0].Text} that do not fit in it: drawn as before"); return; }
            Safe20Bars(section, FlangedBars(section, c, d, b, tf, web));
            if ((c[14].Number, c[15].Number) != (3, 3)) NoSaveShows($"bars of column section {s[0].Text}: only 3 x 3 bars in a tee or L are in a save");
        }
        else if (section.Field("Shape")!.Number == 9)
        {
            if (c[13].Number < 3 || 2 * inset >= d) { NotProven($"bars of column section {s[0].Text} that do not fit in it: drawn as before"); return; }
            Safe20Bars(section, RingBars(c, d));
        }
    }

    // The bars of a tee or L in ETABS's own order (TL4, 3 x 3 bars, 2026-12-23): the flange's four corners, the web's four, then those between them
    // along the flange's top and bottom and along the web's sides. The web's go from end to end of the section and are as far apart as its tip lets them.
    static List<(double X, double Y)> FlangedBars(Value section, List<Value> c, double d, double b, double tf, double web)
    {
        var tee = section.Field("Shape")!.Number == ConcreteTeeShape;
        double inset = Safe20BarInset(c), left = (tee ? (b - web) / 2 : 0) + inset, right = (tee ? (b + web) / 2 : web) - inset, top = (tee ? d : tf) - inset, bottom = (tee ? d - tf : 0) + inset;
        int across = (int)c[14].Number, along = (int)c[15].Number;
        List<(double X, double Y)> bars = [(inset, top), (b - inset, top), (b - inset, bottom), (inset, bottom), (left, d - inset), (right, d - inset), (right, inset), (left, inset)];
        for (var k = 1; k < across - 1; k++) { var x = inset + k * (b - 2 * inset) / (across - 1); bars.Add((x, top)); bars.Add((x, bottom)); }
        for (var k = 1; k < along - 1; k++) { var y = inset + k * (d - 2 * inset) / (along - 1); bars.Add((left, y)); bars.Add((right, y)); }
        var (two, three) = MirrorsOf(section);
        return [.. bars.Select(p => (two ? b - p.X : p.X, three ? d - p.Y : p.Y))];
    }
}
