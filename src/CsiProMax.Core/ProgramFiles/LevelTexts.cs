namespace CsiProMax.ProgramFiles;

/// <summary>The three texts ETABS keeps for every level, the base first, near the end of the file: the last field of section
/// 10's AutoDeskModel starts with them, before the program's own three steel design texts. They are empty in most models
/// (3 bytes a level: 9 in the small model of 3 levels, 27 in Ahmed's run copy of 9), "~NothingString~" after ETABS moved a
/// level, or a design text each in a model from a composite template. ETABS reads as many as the model has levels. A story
/// added without its three made it read 3 bytes too far: the file was refused ("May not be a valid ETABS .EDB file"), or
/// opened with its log of saves cut up when that log was long enough (ETABS 23.2 Ultimate, 2026-12-31).</summary>
public static class LevelTexts
{
    /// <summary>Where each level's three texts start, and at the end where the last one's stop; null when the bytes do not hold
    /// that many levels followed by the program's own texts.</summary>
    public static List<int>? Starts(byte[] bytes, long levels)
    {
        var at = 0;
        // One text: its length in bytes, seven bits at a time, then the bytes (as .NET writes a string).
        bool Text()
        {
            int length = 0, shift = 0;
            while (at < bytes.Length && shift < 32)
            {
                var b = bytes[at++];
                length |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) { at += length; return length >= 0 && at <= bytes.Length; }
                shift += 7;
            }
            return false;
        }
        var starts = new List<int> { 0 };
        for (var i = 0L; i < levels; i++)
        {
            if (!Text() || !Text() || !Text()) return null;
            starts.Add(at);
        }
        var own = at;
        return Text() && bytes.AsSpan(own, at - own).IndexOf("\"$type\""u8) >= 0 ? starts : null;
    }

    /// <summary>The field of a file that starts with these texts, or null in one that keeps none.</summary>
    internal static (Value Field, List<int> Starts)? Of(ProgramModel model, long levels, string what = "a tower added or deleted")
    {
        var record = Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("AutoDeskModel")).FirstOrDefault();
        if (record?.Items is not [.., { Bytes.Length: > 0 } last]) return null;
        return (last, Starts(last.Bytes, levels) ?? throw new InvalidDataException($"Not changed without the program: {what} in a model whose texts for each level are not as ETABS keeps them."));
    }

    /// <summary>The bytes with three empty texts for a level added at a place counted from the base, as ETABS's own saves hold.</summary>
    public static byte[] Add(byte[] bytes, List<int> starts, int place) => [.. bytes.AsSpan(0, starts[place]), 0, 0, 0, .. bytes.AsSpan(starts[place])];

    /// <summary>The bytes without a deleted level's three texts.</summary>
    public static byte[] Drop(byte[] bytes, List<int> starts, int place) => [.. bytes.AsSpan(0, starts[place]), .. bytes.AsSpan(starts[place + 1])];
}

public sealed partial class EdbEdits
{
    /// <summary>The field that starts with the levels' texts (<see cref="LevelTexts"/>), or null in a file that keeps none. SAFE's have none: its
    /// field starts with its own two texts, the components and the floor models (SAFE 20.1, 20.3 and 22.7 files).</summary>
    (Value Field, List<int> Starts)? LevelTextsOf(long levels, string what)
    {
        if (IsSafeFile) return null;
        return LevelTexts.Of(Model, levels + HiddenLevels.All, what);
    }
}
