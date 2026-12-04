using System.Globalization;
using System.Text;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Saving a model file for an older version of its program, record by record (Ahmed 2026-12-04: a model from ETABS 23
/// is saved in the format of the ETABS the engineer chose, and whatever that version cannot hold is named, never
/// dropped quietly). Each version writes every record class in a format of its own; what each version writes is read
/// from files that version saved (Seeds/formats-etabs.txt), never guessed. A record whose class the older version
/// writes in another format, or writes differently, or that no file of that version has shown, is refused by name
/// until a pair of files (the same model saved by both versions) proves how it changes. Nothing is written in part.
/// </summary>
public static class OlderVersion
{
    /// <summary>One version of a program as its files show it: the header's format version ("23.01") and program
    /// version ("22.7.0"), and the format of every record class seen in its files.</summary>
    public sealed record Target(string Program, string FileVersion, string ProgramVersion, IReadOnlyDictionary<string, IReadOnlySet<int>> Formats)
    {
        public int Version => Number(FileVersion);
        public string Label => $"{Program} {ProgramVersion}";
    }

    /// <summary>One thing that stops the model being saved for the older version: a record class and format (or a
    /// section) and why.</summary>
    public sealed record Blocker(string What, string Why)
    {
        public override string ToString() => $"{What}: {Why}";
    }

    /// <summary>The versions whose files CSI ProMax has read, newest first.</summary>
    public static IReadOnlyList<Target> Known(string program)
    {
        if (program.StartsWith("SAFE", StringComparison.OrdinalIgnoreCase)) return [];
        var name = "formats-" + program.ToLowerInvariant() + ".txt";
        using var stream = typeof(OlderVersion).Assembly.GetManifestResourceStream(name);
        if (stream is null) return [];
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Parse(program, reader.ReadToEnd());
    }

    /// <summary>Lines of "fileVersion programVersion: Class@format ...", one per version (a space in a class name is
    /// written %20); # starts a note.</summary>
    public static IReadOnlyList<Target> Parse(string program, string text)
    {
        var list = new List<Target>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var colon = line.IndexOf(':');
            var head = line[..colon].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var formats = new Dictionary<string, IReadOnlySet<int>>(StringComparer.Ordinal);
            foreach (var token in line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var at = token.LastIndexOf('@');
                var cls = token[..at].Replace("%20", " ", StringComparison.Ordinal);
                var format = int.Parse(token[(at + 1)..], CultureInfo.InvariantCulture);
                formats[cls] = formats.TryGetValue(cls, out var set) ? new HashSet<int>(set) { format } : new HashSet<int> { format };
            }
            list.Add(new Target(program, head[0], head[1], formats));
        }
        return list.OrderByDescending(t => t.Version).ToList();
    }

    /// <summary>The known version for a program version ("22.7" or "22.7.0" or 22.7.0.1234), by major and minor.</summary>
    public static Target? For(string program, Version version) =>
        Known(program).FirstOrDefault(t => System.Version.TryParse(t.ProgramVersion, out var v) && v.Major == version.Major && v.Minor == version.Minor);

    /// <summary>The record classes and formats in a file, as a line of the formats seed.</summary>
    public static string FormatsLine(ProgramModel model)
    {
        var seen = Formats(model);
        return $"{model.File.Version} {model.File.Version2}: " + string.Join(" ", seen.OrderBy(p => p.Key, StringComparer.Ordinal)
            .SelectMany(p => p.Value.Order().Select(f => p.Key.Replace(" ", "%20", StringComparison.Ordinal) + "@" + f.ToString(CultureInfo.InvariantCulture))));
    }

    static Dictionary<string, SortedSet<int>> Formats(ProgramModel model)
    {
        var seen = new Dictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        void Walk(Value v)
        {
            if (v.Class is { } cls && v.Class != RecordReader.NothingObject && v.Items is not null)
            {
                if (!seen.TryGetValue(cls, out var set)) seen[cls] = set = [];
                set.Add(v.Format);
            }
            if (v.Items is null) return;
            foreach (var item in v.Items) Walk(item);
        }
        for (var s = 1; s <= model.SectionCount; s++) Walk(model.Section(s));
        return seen;
    }

    /// <summary>Everything that stops the model being saved for the target version. Empty when it can be saved.</summary>
    public static List<Blocker> Check(ProgramModel model, Target target)
    {
        var found = new List<Blocker>();
        if (!string.Equals(model.File.Program, target.Program, StringComparison.OrdinalIgnoreCase) && !model.File.Program.StartsWith(target.Program, StringComparison.OrdinalIgnoreCase))
            found.Add(new("the file", $"it is a {model.File.Program} file, not {target.Program}"));
        var from = model.Version;
        var to = target.Version;
        if (to > from) found.Add(new("the file", $"{target.Label} is newer than the version that saved it ({model.File.Version2}); the program upgrades a file itself when it opens it"));
        if (to >= from) return found;

        for (var s = 1; s <= model.SectionCount; s++)
            if (Signature(model.Layouts, model.Layouts.OfSection(s, from), from) != Signature(model.Layouts, model.Layouts.OfSection(s, to), to))
                found.Add(new($"section {s}", $"{target.Label} lays it out differently, and no pair of files has shown how yet"));

        foreach (var (cls, formats) in Formats(model).OrderBy(p => p.Key, StringComparer.Ordinal))
            foreach (var format in formats)
            {
                var what = $"{cls} format {format}";
                if (!target.Formats.TryGetValue(cls, out var theirs))
                    found.Add(new(what, $"no file saved by {target.Label} has shown this kind of record yet"));
                else if (!theirs.Contains(format))
                    found.Add(new(what, $"{target.Label} writes format {string.Join(" or ", theirs.Order())}, and no pair of files has shown how the two differ yet"));
                else if (Signature(model.Layouts, model.Layouts.Of(cls, format, from), from) != Signature(model.Layouts, model.Layouts.Of(cls, format, to), to))
                    found.Add(new(what, $"{target.Label} writes the same format number with other fields"));
            }
        return found;
    }

    /// <summary>The file as the target version writes it. Refused, naming every blocker, unless nothing blocks it; the
    /// result must read back whole by the target version's layouts, or it is not given at all.</summary>
    public static byte[] Write(ProgramModel model, Target target)
    {
        var blockers = Check(model, target);
        if (blockers.Count > 0)
            throw new InvalidDataException($"Not saved for {target.Label}: " + string.Join("; ", blockers) + ".");
        var data = model.Data(out var sections);
        // The model data starts with the header's three texts again, each a 16 after its length byte: the two versions
        // become the target's, padded as the program padded them.
        Header(data, 17, target.FileVersion);
        Header(data, 34, target.ProgramVersion);
        var copy = new ProgramFile
        {
            Program = model.File.Program, Version = target.FileVersion, Version2 = target.ProgramVersion, Picture = model.File.Picture,
            GzipHeader = model.File.GzipHeader, Sections = sections, Data = data,
        };
        var bytes = copy.Write();
        var check = RecordCoverage.Check(ProgramFile.Read(bytes), model.Layouts).FirstOrDefault(r => !r.Same);
        if (check is not null) throw new InvalidDataException($"The file for {target.Label} does not read back whole (section {check.Section}: {check.Stopped ?? "not the same"}); it was not written.");
        return bytes;
    }

    /// <summary>A layout with its version gates and named parts resolved for one file version, field names aside: two
    /// layouts with the same signature write the same bytes for the same values.</summary>
    static string Signature(RecordLayouts layouts, IReadOnlyList<Field>? fields, int version)
    {
        if (fields is null) return "(none)";
        var text = new StringBuilder();
        void Add(IReadOnlyList<Field> list, int depth)
        {
            if (depth > 50) throw new InvalidDataException("A layout refers to itself.");
            foreach (var f in list)
            {
                switch (f.Kind)
                {
                    case Kind.Since or Kind.Before:
                        if ((version >= f.Size) == (f.Kind == Kind.Since)) Add(f.Items!, depth + 1);
                        break;
                    case Kind.Named:
                        Add(layouts.Of(f.Name!, 0, version) ?? throw new InvalidDataException($"No layout {f.Name}."), depth + 1);
                        break;
                    default:
                        text.Append(f.Kind).Append(':').Append(f.Size);
                        if (f.Items is not null) { text.Append('('); Add(f.Items, depth + 1); text.Append(')'); }
                        text.Append(' ');
                        break;
                }
            }
        }
        Add(fields, 0);
        return text.ToString();
    }

    static void Header(byte[] data, int at, string text)
    {
        if (data.Length < at + 17 || data[at] != 16 || text.Length > 16) throw new InvalidDataException("The model data does not start with the header the program writes.");
        var pad = data[at + 16] == 0 ? (byte)0 : (byte)' ';
        for (var k = 0; k < 16; k++) data[at + 1 + k] = k < text.Length ? (byte)text[k] : pad;
    }

    static int Number(string fileVersion)
    {
        var parts = fileVersion.Split('.');
        return int.Parse(parts[0], CultureInfo.InvariantCulture) * 100 + int.Parse(parts[1], CultureInfo.InvariantCulture);
    }
}
