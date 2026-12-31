namespace CsiProMax.ProgramFiles;

/// <summary>
/// The layouts of a version CSI ProMax has no file of, put together from the two it has beside it (Ahmed 2026-12-30: "for other
/// versions find a way for them definitely they will be close to each other"). From one version to the next only a few records
/// change, and a version between two has each of them either as the older one keeps it or as the newer one does: a choice for each.
/// </summary>
public sealed partial class RecordLayouts
{
    /// <summary>A record the two versions keep differently: its class and format, and the place in it (empty for the line itself).</summary>
    public sealed record Choice(string Class, int Format, string Place);

    /// <summary>The classes asked for since this was made; only kept by layouts <see cref="Between"/> made.</summary>
    internal HashSet<string>? Asked { get; private init; }

    /// <summary>The records these layouts read as the other of the two versions keeps them; none in the shipped ones.</summary>
    public IReadOnlyCollection<Choice> AsOther { get; private init; } = [];

    static readonly System.Text.RegularExpressions.Regex OfVersion = new(@"^(.+)\.(\d{2}\.\d{2})$");

    static string Plain(string cls) => OfVersion.Match(cls) is { Success: true } m ? m.Groups[1].Value : cls;

    IEnumerable<(string Class, int Format)> PlainKeys() => layouts.Keys.Select(k => (Plain(k.Class), k.Format)).Concat(sections.Keys.Select(n => ("Section", n))).Distinct();

    IReadOnlyList<Field>? Line(string cls, int format, int version) => cls == "Section" ? OfSection(format, version) : Of(cls, format, version);

    /// <summary>What versions <paramref name="low"/> and <paramref name="high"/> keep differently.</summary>
    public List<Choice> Differing(int low, int high)
    {
        var found = new HashSet<Choice>();
        foreach (var (cls, format) in PlainKeys())
        {
            var (older, newer) = (Line(cls, format, low), Line(cls, format, high));
            if (!ReferenceEquals(older, newer)) found.Add(new(cls, format, ""));
            foreach (var line in new[] { older, newer })
                if (line is not null) Walk(line, "", (f, place) => { if (low >= f.Size != high >= f.Size) found.Add(new(cls, format, place)); });
        }
        return [.. found.OrderBy(c => c.Class, StringComparer.Ordinal).ThenBy(c => c.Format).ThenBy(c => c.Place, StringComparer.Ordinal)];

        static void Walk(IReadOnlyList<Field> fields, string at, Action<Field, string> part)
        {
            for (var i = 0; i < fields.Count; i++)
            {
                if (fields[i].Kind is Kind.Since or Kind.Before) part(fields[i], $"{at}/{i}");
                if (fields[i].Items is { } inner) Walk(inner, $"{at}/{i}", part);
            }
        }
    }

    /// <summary>These layouts as version <paramref name="near"/> has them, but for the choices taken as <paramref name="other"/> has them.
    /// They are for reading a file as <paramref name="near"/> only.</summary>
    internal RecordLayouts Between(int near, int other, IReadOnlySet<Choice> asOther)
    {
        var made = new RecordLayouts { Asked = new(StringComparer.Ordinal), AsOther = [.. asOther] };
        foreach (var (cls, format) in PlainKeys())
        {
            int By(string place) => asOther.Contains(new(cls, format, place)) ? other : near;
            if (Line(cls, format, By("")) is not { } line) continue;
            var fields = Settled(line, "");
            if (cls == "Section") made.sections[format] = fields; else made.layouts[(cls, format)] = fields;

            // A V(...) or W(...) is made always there, or never.
            List<Field> Settled(IReadOnlyList<Field> of, string at) => [.. of.Select((f, i) => f with
            {
                Items = f.Items is { } inner ? Settled(inner, $"{at}/{i}") : null,
                Size = f.Kind is Kind.Since or Kind.Before ? By($"{at}/{i}") >= f.Size ? 0 : int.MaxValue : f.Size,
            })];
        }
        return made;
    }

    bool ahead;

    /// <summary>These layouts for a file newer than any known (ETABS 24 beside 23.2, Ahmed 2026-12-31: "hinges and these stuff in 24 won't differ much than
    /// 23"): a record whose format number is newer than the newest known is tried as that one. A program often raises the number and keeps the bytes
    /// (Frame 15, Shell 29, FrameSection 19 of ETABS). Only for reading, and only when the whole file then fits byte for byte.</summary>
    internal RecordLayouts Ahead()
    {
        var made = new RecordLayouts { ahead = true, AsOther = AsOther };
        foreach (var (k, v) in layouts) made.layouts[k] = v;
        foreach (var (k, v) in sections) made.sections[k] = v;
        return made;
    }

    /// <summary>The newest known format of a class to read a newer one by; null when the format is known, or these are not <see cref="Ahead"/>.</summary>
    internal int? Newest(string cls, int format, int version) =>
        ahead && Of(cls, format, version) is null && !layouts.Keys.Any(k => k.Format == format && k.Class.StartsWith(cls + "<", StringComparison.Ordinal)) && layouts.Keys.Where(k => k.Class == cls && k.Format < format).Select(k => k.Format).DefaultIfEmpty(-1).Max() is >= 0 and var known ? known : null;

    /// <summary>The layouts a file is read by: the shipped ones of its program, or those put together for its version.</summary>
    public static RecordLayouts For(ProgramFile file) => file.Layouts ?? Shipped(file.Program);
}
