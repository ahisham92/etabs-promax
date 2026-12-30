using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A story made a master story or similar to another (Edit Stories, Story Data; 0.4.113 every-option test, bug 11, Ehab
/// 2026-12-07). ETABS 23.2's own default model (00-base and its .e2k: Story2 MASTERSTORY "Yes", Story1 SIMILARTO
/// "Story2") keeps both in the Story@3 record, as the reader takes them: the master flag is the top byte of field 7
/// (16777216 on Story2, 0 on the others) and similar-to is field 2, the other story's 1-based place in the tower's list
/// from the top (1 on Story1, 0 for none). InsertStory moves field 2 the same way (S01, S02). Nothing else in the record
/// differs between those stories, so each is written as that one field.
/// </summary>
public sealed partial class EdbEdits
{
    const long MasterStoryFlag = 0x01000000;

    /// <summary>Makes <paramref name="story"/> a master story or not.</summary>
    public void SetStoryMaster(string story, bool master)
    {
        var record = StoryRecord(story);
        var flags = record.Items![7];
        if (flags.Kind != Kind.Int32) throw NoTemplate("a story's master story flag (an Int32 field 7, as in 00-base)");
        flags.Number = master ? flags.Number | MasterStoryFlag : flags.Number & ~MasterStoryFlag;
        Changed();
    }

    /// <summary>Makes <paramref name="story"/> similar to <paramref name="similarTo"/> (null: to none).</summary>
    public void SetStorySimilar(string story, string? similarTo)
    {
        var stories = Stories();
        var record = StoryRecord(story);
        if (record.Items![2].Kind != Kind.Int32) throw NoTemplate("a story's similar-to field (an Int32 field 2, as in 00-base)");
        var place = 0;
        if (similarTo is not null)
        {
            place = stories.FindIndex(s => s.Field("Name")?.Text == similarTo) + 1;
            if (place == 0) throw new InvalidDataException($"The model has no story {similarTo}.");
            if (similarTo == story) throw Refused($"story {story} similar to itself");
        }
        record.Items[2].Number = place;
        Changed();
    }

    /// <summary>Makes <paramref name="story"/> a splice story at <paramref name="height"/> above it, or not (Story Data's
    /// Splice Story; every-option test, E1 of 2026-12-14: ETABS 23.2 saved Story1 splice Yes at 1500 mm). E1 against 00-base
    /// shows two places and nothing else in the record: the flag is byte 1 of field 22 (the bytes that end with the
    /// colour), and the height is a double in the nine bytes the layout reads as fields 5, 6 and 7 (a byte, then two whole
    /// numbers): bytes 0-7 of them, whose last byte is the master story flag (SetStoryMaster). A story no longer spliced
    /// gets 0 back in both, as every story of 00-base and the run copy has.</summary>
    public void SetStorySplice(string story, bool splice, double height)
    {
        var record = StoryRecord(story);
        var f = record.Items!;
        if (f[5].Kind != Kind.Byte || f[6].Kind != Kind.Int32 || f[7].Kind != Kind.Int32) throw NoTemplate("a story's splice height (a byte and two whole numbers in fields 5-7, as in E1)");
        if (f.Count < 23 || f[22].Bytes is not { Length: 10 } bytes) throw NoTemplate("a story's splice flag (ten bytes in field 22, as in E1)");
        if (splice && !(height >= 0)) throw Refused($"story {story}: a splice height of {N(height)}");
        var raw = SpliceBytes(record);
        BitConverter.GetBytes(splice ? height : 0.0).CopyTo(raw, 0);
        f[5].Number = raw[0];
        f[6].Number = BitConverter.ToInt32(raw, 1);
        f[7].Number = BitConverter.ToInt32(raw, 5);
        bytes[1] = (byte)(splice ? 1 : 0);
        Changed();
    }

    /// <summary>A story's splice as the file holds it (E1): the flag, byte 1 of field 22, and the height in fields 5-7.</summary>
    public static (bool Splice, double Height)? StorySplice(Value record)
    {
        if (record.Items is not { Count: > 22 } f || f[22].Bytes is not { Length: 10 } flag || f[5].Kind != Kind.Byte || f[6].Kind != Kind.Int32 || f[7].Kind != Kind.Int32) return null;
        return (flag[1] != 0, BitConverter.ToDouble(SpliceBytes(record), 0));
    }

    // Fields 5, 6 and 7 as the nine bytes the file has: the splice height (0-7) and the master story flag (8).
    static byte[] SpliceBytes(Value record)
    {
        var f = record.Items!;
        var raw = new byte[9];
        raw[0] = (byte)f[5].Number;
        BitConverter.GetBytes((int)f[6].Number).CopyTo(raw, 1);
        BitConverter.GetBytes((int)f[7].Number).CopyTo(raw, 5);
        return raw;
    }

    /// <summary>Gives <paramref name="story"/> its colour (Story Data's Story Color; Ehab 2026-12-07): the whole number
    /// in bytes 6 to 9 of the record's last field, red in the low byte. ETABS 23.2 put its yellow for a new story there
    /// (S01, S02: FF FF 00), and the run copy's ten stories hold the program's colour cycle there (Red, Yellow, Green,
    /// Cyan, Blue, Magenta, Gray8Dark: 255, 65535, 65280, ...), the numbers its colour tables name (ColourNames).</summary>
    public void SetStoryColour(string story, int colour)
    {
        var record = StoryRecord(story);
        if (record.Items!.Count < 23 || record.Items[22].Bytes is not { Length: 10 } bytes) throw NoTemplate("a story's colour (ten bytes in field 22, as in S01)");
        BitConverter.GetBytes(colour).CopyTo(bytes, 6);
        Changed();
    }

    /// <summary>The colours the programs' files have a word for.</summary>
    public static IReadOnlyCollection<string> ColourWords => EdbModel.ColourNames.Values;

    /// <summary>The whole number of a colour as the Engine keeps it: a name ETABS's tables use, #rrggbb or a number.</summary>
    public static int? ColourNumber(string? colour)
    {
        if (string.IsNullOrWhiteSpace(colour)) return null;
        var c = colour.Trim();
        if (EdbModel.ColourNames.FirstOrDefault(kv => kv.Value.Equals(c, StringComparison.OrdinalIgnoreCase)) is { Value: not null } named) return named.Key;
        if (c.Equals("Gray", StringComparison.OrdinalIgnoreCase) || c.Equals("Grey", StringComparison.OrdinalIgnoreCase)) return 8421504;
        if (c.StartsWith('#') && c.Length == 7 && int.TryParse(c[1..], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var rgb))
            return (rgb >> 16 & 0xFF) | (rgb & 0xFF00) | (rgb & 0xFF) << 16;
        return int.TryParse(c, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= 0 && n <= 0xFFFFFF ? n : null;
    }

    /// <summary>A story's colour as the file holds it (bytes 6 to 9 of field 22), or null.</summary>
    public static int? StoryColourOf(ProgramModel file, string story)
    {
        var tower = file.Section(1).All("Tower").FirstOrDefault();
        var record = tower?.Items?.FirstOrDefault(v => v.Items is { Count: > 0 } list && list.All(s => s.Class == "Story"))?.Items?.Find(s => s.Field("Name")?.Text == story);
        return record?.Items is { Count: > 22 } f && f[22].Bytes is { Length: 10 } b ? BitConverter.ToInt32(b, 6) : null;
    }

    Value StoryRecord(string story)
    {
        var record = Stories().FirstOrDefault(s => s.Field("Name")?.Text == story) ?? throw new InvalidDataException($"The model has no story {story}.");
        if (!Is(record, "Story", 3) || record.Items!.Count < 8) throw NoTemplate("a story record of format 3");
        return record;
    }
}
