using System.Globalization;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// An older ETABS file's records seen as ETABS 23.2's, so that every edit written for 23.2 serves every version from 20 on (Ahmed
/// 2027-01-02: a file is always saved in the version it has, and the versions are not far from each other). A record of an older format
/// whose layout line has each field at the place 23.2's has it (see <c>-d:Name</c>) is read with 23.2's format number and written back
/// with its own; a value put where the old record has no place is refused by name as the file is written.
/// </summary>
public sealed partial class RecordLayouts
{
    internal const int NewestEtabs = 2305;

    readonly Dictionary<(string, int, int), int?> stands = new();
    bool standing;
    /// <summary>Whether these are the layouts an older ETABS file is changed by, each field at 23.2's place.</summary>
    internal bool Standing => standing;
    static readonly Lazy<RecordLayouts> olderEtabs = new(MadeOlder);

    /// <summary>The layouts an older ETABS file is changed by: the shipped ones with the lines of Seeds/stands-etabs.txt over them, each
    /// record read with the number of ETABS 23.2's it stands for.</summary>
    internal static RecordLayouts OlderEtabs => olderEtabs.Value;

    static RecordLayouts MadeOlder()
    {
        var text = SeedText("stands-etabs.txt");
        var made = Parse(text);
        var over = made.layouts.ToList();
        foreach (var (key, fields) in Shipped("ETABS").layouts) // ETABS itself
            // A line of one version only gives way to the one that puts its fields in 23.2's places.
            if (!over.Any(o => o.Key.Item2 == key.Format && (key.Class == o.Key.Item1 || key.Class.StartsWith(o.Key.Item1 + ".", StringComparison.Ordinal) && !key.Class.Contains('<')))) made.layouts[key] = fields;
        foreach (var (key, fields) in Shipped("ETABS").sections) made.sections[key] = fields; // ETABS itself
        made.standing = true;
        return made;
    }

    static string SeedText(string name)
    {
        using var reader = new StreamReader(typeof(RecordLayouts).Assembly.GetManifestResourceStream(name)!, System.Text.Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>The newest format a record of this one stands for, with every field at the same place; null when it has none, or is it.</summary>
    internal int? Stands(string cls, int format, int version)
    {
        if (!standing || version >= NewestEtabs) return null;
        lock (stands)
        {
            if (stands.TryGetValue((cls, format, version), out var done)) return done;
            return stands[(cls, format, version)] = Find();
        }

        int? Find()
        {
            if (Of(cls, format, version) is not { } own || Newest(cls) is not { } newest || newest <= format) return null;
            return SamePlaces(own, version, Of(cls, newest, NewestEtabs)!, NewestEtabs) ? newest : null;
        }
    }

    /// <summary>The newest format of a class there is a line for.</summary>
    internal int? Newest(string cls)
    {
        var own = layouts.Keys.Where(k => k.Class == cls || k.Class == cls + "." + VersionText(NewestEtabs)).Select(k => k.Format).ToList();
        return own.Count == 0 ? null : own.Max();
    }

    /// <summary>Whether two lines have the same fields at the same places, the ones only one of them keeps left out.</summary>
    internal bool SamePlaces(IReadOnlyList<Field> own, int version, IReadOnlyList<Field> newest, int newestVersion)
    {
        var (a, b) = (Places(own, version).ToList(), Places(newest, newestVersion).ToList());
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            var (x, y) = (a[i], b[i]);
            if (x.Kind != y.Kind || x.Name is not null && y.Name is not null && x.Name != y.Name) return false;
            if (x.Kind is Kind.Raw or Kind.RawWithLists && x.Size + x.Pad != y.Size + y.Pad) return false;
            // A field that is not there is only known by its kind.
            if (x.Items is { } inner && y.Items is { } others && !SamePlaces(inner, version, others, newestVersion)) return false;
        }
        return true;
    }

    IEnumerable<Field> Places(IReadOnlyList<Field> fields, int version)
    {
        foreach (var f in fields)
            switch (f.Kind)
            {
                case Kind.Named: foreach (var inner in Places(Of(f.Name!, 0, version)!, version)) yield return inner; break;
                case Kind.Since or Kind.Before: if (NewestEtabs >= f.Size == (f.Kind == Kind.Since)) yield return new Field(Kind.Group, f.Name, version >= f.Size == (f.Kind == Kind.Since) ? f.Items : null); break;
                case Kind.Aside: break;
                case Kind.Absent: yield return f.Items![0] with { Items = null }; break;
                default: yield return f; break;
            }
    }

    static readonly Lazy<Dictionary<string, List<(int From, int To, int[] Formats)>>> formatsOf = new(() => SeedText("formats-etabs.txt").Split('\n').Select(l => l.Split('#')[0].Trim()).Where(l => l.Length > 0)
        .ToDictionary(l => l[..l.IndexOf(':')], l => l[(l.IndexOf(':') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(r =>
        {
            var (versions, numbers) = (r[..r.IndexOf('=')].Split('-'), r[(r.IndexOf('=') + 1)..].Split('/'));
            return (int.Parse(versions[0], CultureInfo.InvariantCulture), int.Parse(versions[^1], CultureInfo.InvariantCulture), numbers.Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray());
        }).ToList(), StringComparer.Ordinal));

    /// <summary>The format numbers a file version writes a record with, as the files we have say (Seeds/formats-etabs.txt): its own, else the
    /// last one an earlier version wrote, as every ETABS reads the records of the ones before it. None when no file tells. A number only
    /// grows, so a record whose newest is 1 was always 1.</summary>
    internal IReadOnlyList<int> FormatsIn(string cls, int version)
    {
        if (formatsOf.Value.TryGetValue(cls, out var runs))
        {
            if (runs.FirstOrDefault(r => r.From <= version && version <= r.To) is { Formats: { } here }) return here;
            if (runs.LastOrDefault(r => r.To < version) is { Formats: { } below }) return below;
        }
        return Newest(cls) == 1 ? [1] : [];
    }

    /// <summary>The numbers later versions than this one write a record with, the lowest first.</summary>
    internal IReadOnlyList<int> FormatsAfter(string cls, int version) =>
        formatsOf.Value.TryGetValue(cls, out var runs) ? [.. runs.Where(r => r.From > version).SelectMany(r => r.Formats).Distinct().Order()] : [];
}
