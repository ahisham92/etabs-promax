using System.Globalization;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The records of two model files of the same program compared value by value (Ahmed 2026-12-04: a change the Engine
/// writes counts only when it gives the same records as the program's own save of the same change). GUIDs are new on
/// every object the program or the Engine makes, so a text that is a GUID on both sides is taken as the same. Each
/// difference names the section, the path of record classes and field names down to it, and both values.
/// </summary>
public static class ProgramFileDiff
{
    public sealed record Difference(int Section, string Path, string Ours, string Theirs);

    /// <summary>Every difference between the records of two opened files, section by section. Sections listed in
    /// <paramref name="skip"/> are not compared (the window state and save log change on every save).</summary>
    public static List<Difference> Of(ProgramModel ours, ProgramModel theirs, ISet<int>? skip = null)
    {
        var found = new List<Difference>();
        var count = Math.Max(ours.SectionCount, theirs.SectionCount);
        for (var s = 1; s <= count; s++)
        {
            if (skip?.Contains(s) == true) continue;
            if (s > ours.SectionCount || s > theirs.SectionCount) { found.Add(new(s, "", s > ours.SectionCount ? "(no section)" : "section", s > theirs.SectionCount ? "(no section)" : "section")); continue; }
            Compare(s, "", ours.Section(s), theirs.Section(s), found);
        }
        return found;
    }

    static void Compare(int section, string path, Value a, Value b, List<Difference> found)
    {
        if (a.Class != b.Class || a.Format != b.Format)
        {
            found.Add(new(section, path, Label(a), Label(b)));
            return;
        }
        if (a.Items is null || b.Items is null)
        {
            if (a.Items is null != b.Items is null) found.Add(new(section, path, a.Items is null ? "(none)" : $"{a.Items.Count} items", b.Items is null ? "(none)" : $"{b.Items.Count} items"));
            else if (!Same(a, b)) found.Add(new(section, path, Show(a), Show(b)));
            return;
        }
        var here = path + (a.Class is null ? "" : "/" + a.Class + "@" + a.Format);
        if (a.Items.Count != b.Items.Count)
        {
            found.Add(new(section, here, $"{a.Items.Count} items", $"{b.Items.Count} items"));
            // Still compare the common part, so a list with one row more names what follows.
        }
        if (a.Rows != b.Rows || a.Columns != b.Columns) found.Add(new(section, here, $"{a.Rows}x{a.Columns}", $"{b.Rows}x{b.Columns}"));
        var n = Math.Min(a.Items.Count, b.Items.Count);
        for (var i = 0; i < n; i++)
            Compare(section, here + "/" + (a.Items[i].Name ?? i.ToString(CultureInfo.InvariantCulture)), a.Items[i], b.Items[i], found);
    }

    /// <summary>Every value under a section as "path: value" lines, for reading what a save changed; only the paths
    /// that start with <paramref name="under"/> when it is given.</summary>
    public static IEnumerable<string> Dump(ProgramModel model, int section, string? under = null)
    {
        var lines = new List<string>();
        void Walk(string path, Value v)
        {
            var here = path + (v.Class is null ? "" : "/" + v.Class + "@" + v.Format);
            if (v.Items is null)
            {
                if (under is null || here.StartsWith(under, StringComparison.Ordinal)) lines.Add($"{here}: {(v.Class is null && v.Kind is RecordLayouts.Kind.List or RecordLayouts.Kind.ListNoFlag or RecordLayouts.Kind.Record ? "(none)" : Plain(v))}");
                return;
            }
            if (under is not null && !here.StartsWith(under, StringComparison.Ordinal) && !under.StartsWith(here, StringComparison.Ordinal)) return;
            for (var i = 0; i < v.Items.Count; i++) Walk(here + "/" + (v.Items[i].Name ?? i.ToString(CultureInfo.InvariantCulture)), v.Items[i]);
        }
        Walk("", model.Section(section));
        return lines;
    }

    static bool Same(Value a, Value b)
    {
        if (a.Number != b.Number) return false;
        if (a.Bytes.AsSpan().SequenceEqual(b.Bytes)) return true;
        return a.Kind == RecordLayouts.Kind.Text && Guid.TryParse(a.Text, out _) && Guid.TryParse(b.Text, out _);
    }

    static string Label(Value v) => v.Class is null ? "(no record)" : $"{v.Class}@{v.Format}";

    static string Show(Value v)
    {
        var text = Plain(v);
        return text.Length > 80 ? text[..77] + "..." : text;
    }

    static string Plain(Value v) => v.Kind switch
    {
        RecordLayouts.Kind.Double or RecordLayouts.Kind.Single => v.Double.ToString("R", CultureInfo.InvariantCulture),
        RecordLayouts.Kind.Text => "\"" + v.Text + "\"",
        _ when v.Bytes.Length > 0 => Convert.ToHexString(v.Bytes),
        _ => v.Number.ToString(CultureInfo.InvariantCulture),
    };
}
