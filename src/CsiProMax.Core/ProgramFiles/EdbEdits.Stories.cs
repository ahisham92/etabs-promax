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

    Value StoryRecord(string story)
    {
        var record = Stories().FirstOrDefault(s => s.Field("Name")?.Text == story) ?? throw new InvalidDataException($"The model has no story {story}.");
        if (!Is(record, "Story", 3) || record.Items!.Count < 8) throw NoTemplate("a story record of format 3");
        return record;
    }
}
