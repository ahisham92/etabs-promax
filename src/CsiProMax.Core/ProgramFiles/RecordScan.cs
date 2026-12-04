using System.Text;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The kinds of record in a program file's model data, found without knowing their layouts. Every record the programs
/// write starts the same way: 1, its class name after its length ("MaterialProperty"), then the class's own format
/// number as a 4-byte whole number (MaterialProperty 3 in ETABS 23.2). A program reads only the format numbers it knows,
/// which is why ETABS 20 refuses a file saved by ETABS 23: Frame went from 15 to 17, Shell from 28 to 30. The values
/// inside a record come in a fixed order with no labels, so this scan only names and counts the records; it is what a
/// reader checks first, to refuse a file holding a class or format number it has not learnt.
/// </summary>
public static class RecordScan
{
    public sealed record Kind(string Class, int Format, int Count, long FirstAt);

    /// <summary>Every class and format number in the data, most frequent first. A text value that happens to look
    /// like a record start (a load pattern called "Retail" followed by a small number) shows up too; the readers that
    /// know a section's layout never take one for the other.</summary>
    public static IReadOnlyList<Kind> Kinds(ReadOnlySpan<byte> data)
    {
        var found = new Dictionary<(string, int), (int Count, long First)>();
        for (var i = 0; i + 6 < data.Length; i++)
        {
            if (data[i] != 1) continue;
            int length = data[i + 1];
            if (length < 3 || length > 100 || i + 2 + length + 4 > data.Length) continue;
            var name = data.Slice(i + 2, length);
            if (!IsClassName(name)) continue;
            var format = BitConverter.ToInt32(data.Slice(i + 2 + length, 4));
            if (format < 0 || format > 500) continue;
            var key = (Encoding.ASCII.GetString(name), format);
            found[key] = found.TryGetValue(key, out var seen) ? (seen.Count + 1, seen.First) : (1, i);
            i += 1 + length;
        }
        return found.Select(f => new Kind(f.Key.Item1, f.Key.Item2, f.Value.Count, f.Value.First))
            .OrderByDescending(k => k.Count).ThenBy(k => k.Class, StringComparer.Ordinal).ToList();
    }

    /// <summary>A class name as the programs write them: a letter, then letters, digits and the punctuation of .NET
    /// type names ("CSI.CSICommon.cUnits", "System.Collections.Generic.SortedDictionary`2[...]").</summary>
    static bool IsClassName(ReadOnlySpan<byte> name)
    {
        if (!char.IsAsciiLetter((char)name[0])) return false;
        foreach (var b in name)
            if (!(char.IsAsciiLetterOrDigit((char)b) || b is (byte)'_' or (byte)'.' or (byte)'`' or (byte)'[' or (byte)']' or (byte)',' or (byte)'+'))
                return false;
        return true;
    }
}
