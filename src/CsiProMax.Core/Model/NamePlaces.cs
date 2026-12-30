using System.Collections;
using System.Reflection;
using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// Every place of a model that can hold a name: a property of an object (a beam's section), a word of a line kept as the
/// program's text has it (MATERIAL "C40"), a field of a row of the program's own tables (RebarMat = A615Gr60). The clean-up
/// of unused definitions and the renaming of many at once (Ahmed 2026-12-30) both ask it, so what one sees the other sees.
/// It walks the whole model by its own classes, so a new kind of data added later is looked at too, without a line here.
/// </summary>
public static class NamePlaces
{
    /// <summary>One place: where it is (<paramref name="Of"/>: the class, the text line's first word or the table), what it is there
    /// (<paramref name="Word"/>: the property, the word before it or the field), its place in the line (0 for a property or a
    /// field), the name of the item it belongs to and how to put another name there. Row and Line are the whole row or line it is in.</summary>
    public readonly record struct Place(string Of, string Word, int At, string Owner, string Value, Action<string> Put, Dictionary<string, string>? Row = null, List<string>? Line = null);

    // The program's file as it was opened, and where: not names of the model.
    static readonly HashSet<string> Skip = new(StringComparer.Ordinal) { nameof(StructuralModel.Source), nameof(StructuralModel.OpenedFrom), nameof(StructuralModel.Units), nameof(StructuralModel.SourceHeadings), nameof(RawSection.Heading), nameof(RawSection.After) };
    static readonly Dictionary<Type, PropertyInfo[]> Known = [];

    static PropertyInfo[] Of(Type t)
    {
        lock (Known)
            return Known.TryGetValue(t, out var p) ? p : Known[t] = [.. t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(x => x.GetIndexParameters().Length == 0 && x.CanRead && !Skip.Contains(x.Name) && x.GetCustomAttribute<System.Text.Json.Serialization.JsonIgnoreAttribute>() is null && !x.PropertyType.IsValueType)];
    }

    /// <summary>Every place that holds one of <paramref name="names"/>, exactly as written.</summary>
    public static List<Place> Find(StructuralModel m, IReadOnlySet<string> names)
    {
        var found = new List<Place>();
        Walk(m, "", found, names);
        return found;
    }

    static void Walk(object o, string owner, List<Place> found, IReadOnlySet<string> names)
    {
        var type = o.GetType();
        var props = Of(type);
        if (o is not StructuralModel)
            foreach (var p in props)
                if (p.PropertyType == typeof(string) && p.Name is "Name" or "Label" or "Object" or "Point" && p.GetValue(o) is string own) { owner = own; break; }
        foreach (var p in props)
            switch (p.GetValue(o))
            {
                case null: break;
                case string s: if (names.Contains(s) && p.CanWrite) found.Add(new(type.Name, p.Name, 0, owner, s, v => p.SetValue(o, v))); break;
                case List<string> line when o is RawSection || p.Name == nameof(StructuralModel.Controls): Raw(line, found, names); break;
                case List<string> tokens: Tokens(tokens, type.Name + "." + p.Name, 0, owner, found, names); break;
                case Dictionary<string, List<string>> raw: foreach (var lines in raw.Values) Raw(lines, found, names); break;
                case Dictionary<string, List<Dictionary<string, string>>> tables:
                    foreach (var (table, rows) in tables) foreach (var row in rows) Row(table, row, owner, found, names);
                    break;
                case Dictionary<string, string> row: Row(type.Name + "." + p.Name, row, owner, found, names); break;
                case IDictionary other: foreach (var v in other.Values) if (v is not null) One(v, type.Name + "." + p.Name, owner, found, names); break;
                case IEnumerable list: foreach (var x in list) if (x is not null) One(x, type.Name + "." + p.Name, owner, found, names); break;
                case { } inner when inner.GetType().Namespace?.StartsWith("CsiProMax", StringComparison.Ordinal) == true: Walk(inner, owner, found, names); break;
            }
    }

    static void One(object x, string of, string owner, List<Place> found, IReadOnlySet<string> names)
    {
        if (x is List<string> tokens) Tokens(tokens, of, 0, owner, found, names);
        else if (x is Dictionary<string, string> row) Row(of, row, owner, found, names);
        else if (x is List<Dictionary<string, string>> rows) foreach (var r in rows) Row(of, r, owner, found, names);
        else if (x.GetType().Namespace?.StartsWith("CsiProMax", StringComparison.Ordinal) == true) Walk(x, owner, found, names);
    }

    static void Tokens(List<string> t, string of, int first, string owner, List<Place> found, IReadOnlySet<string> names)
    {
        for (var i = first; i < t.Count; i++)
        {
            var quoted = t[i].Length > 1 && t[i][0] == '"';
            var value = quoted ? E2kText.Unquote(t[i]) : t[i];
            if (!names.Contains(value)) continue;
            // A bare word is a name only where the line keeps names unquoted (a list of points); a keyword of the same letters is not one.
            var at = i;
            found.Add(new(of, i > 0 ? t[i - 1] : "", quoted ? i : -i - 1, owner, value, v => t[at] = quoted ? E2kText.Quote(v) : v, null, t));
        }
    }

    static void Raw(List<string> lines, List<Place> found, IReadOnlySet<string> names)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (!lines[i].Contains('"')) continue;
            var t = E2kText.Tokenize(lines[i]);
            for (var k = 1; k < t.Count; k++)
            {
                if (t[k].Length < 2 || t[k][0] != '"' || !names.Contains(E2kText.Unquote(t[k]))) continue;
                var (line, at) = (i, k);
                // Read again when it is put in: another name of the same line may have been changed since.
                found.Add(new(t[0], t[k - 1], k, t.Count > 1 ? E2kText.Unquote(t[1]) : "", E2kText.Unquote(t[k]), v =>
                {
                    var now = E2kText.Tokenize(lines[line]);
                    now[at] = E2kText.Quote(v);
                    lines[line] = "  " + string.Join("  ", now);
                }, null, t));
            }
        }
    }

    static void Row(string table, Dictionary<string, string> row, string owner, List<Place> found, IReadOnlySet<string> names)
    {
        foreach (var (key, value) in row.ToList())
            if (value is not null && names.Contains(value)) found.Add(new(table[(table.IndexOf('|') + 1)..], key, 0, owner, value, v => row[key] = v, row));
    }
}
