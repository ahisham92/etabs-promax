using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// File > Project Information and File > Comments and Log of the program's model (ETABS 23.2 pictures 30-33 in
/// field/reference-forms/etabs/File, Ahmed 2026-12-14): read and written in one place, so the Project Information form,
/// Create Report's cover page and the chat all take the same values.
///
/// Where each value is kept:
/// - Company Name and Model Name: the text file's own line, PROJECTINFO COMPANYNAME "xx" MODELNAME "name" under
///   "$ PROJECT INFORMATION" (the only two words seen in a real .e2k: ETABS 23.2's own export of cpm-forms-scratch,
///   field/reference-forms/etabs/e2k, 2026-11-27).
/// - The other fields (Client Name, Project Name, Project Number, Company Logo, Engineer, Checker, Supervisor, Model
///   Description, Revision Number, Issue Number): no .e2k word for them has been seen, so none is made up. They are
///   kept as the one row of the program's own "Project Information" table, by its field keys (ETABS 23.2's editable
///   table dump of 2026-12-04, EtabsTableRows), among the rows put into the program after its text file
///   (<see cref="StructuralModel.Carried"/>), and saved in the Engine's own model file.
/// - Comments and Log: the text file's "$ LOG" section, the lines between STARTCOMMENTS and ENDCOMMENTS.
/// </summary>
public static class ProjectInformation
{
    /// <summary>The program's table the fields are the row of.</summary>
    public const string Table = "Project Information";
    public const string Heading = "PROJECT INFORMATION", LogHeading = "LOG";

    /// <summary>The form's rows in its order (picture 30): the group a row is under, its label as the form shows it
    /// (a star: "Item is used on Report cover page"), and the program's table field key it writes.</summary>
    public static readonly IReadOnlyList<(string Group, string Label, string Key)> Fields =
    [
        ("Project Information", "Client Name", "ClientName"),
        ("Project Information", "Project Name*", "ProjectName"),
        ("Project Information", "Project Number", "ProjectNum"),
        ("Company Information", "Company Name", "CompanyName"),
        ("Company Information", "Company Logo", "CompanyLogo"),
        ("Company Information", "Engineer", "Engineer"),
        ("Company Information", "Checker", "Checker"),
        ("Company Information", "Supervisor", "Supervisor"),
        ("Model Information", "Model GUID", "ModelGUID"),
        ("Model Information", "Model Name*", "ModelName"),
        ("Model Information", "Model Description", "ModelDesc"),
        ("Model Information", "Revision Number*", "RevisionNum"),
        ("Model Information", "Issue Number", "IssueNum"),
    ];

    /// <summary>The two fields the text file's PROJECTINFO line carries, by its words.</summary>
    public static readonly IReadOnlyDictionary<string, string> TextWords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["CompanyName"] = "COMPANYNAME", ["ModelName"] = "MODELNAME",
    };

    /// <summary>The program shows the model's GUID and makes it itself: read, never written.</summary>
    public const string GuidKey = "ModelGUID";

    /// <summary>The field key for a key or a label as the form shows it ("Project Name*", "Project Name", "ProjectName"), or null.</summary>
    public static string? KeyOf(string name)
    {
        var n = name.Trim().TrimEnd('*').Trim();
        foreach (var f in Fields)
            if (f.Key.Equals(n, StringComparison.OrdinalIgnoreCase) || f.Label.TrimEnd('*').Equals(n, StringComparison.OrdinalIgnoreCase)) return f.Key;
        return null;
    }

    /// <summary>Every field's value, by field key; a field never set is "" (Revision Number "0", as the program shows it).</summary>
    public static Dictionary<string, string> Read(StructuralModel m)
    {
        var d = Fields.ToDictionary(f => f.Key, _ => "", StringComparer.OrdinalIgnoreCase);
        d["RevisionNum"] = "0";
        if (Carried(m, create: false) is { } row)
            foreach (var (k, v) in row)
                if (KeyOf(k) is { } key && !TextWords.ContainsKey(key)) d[key] = v;
        foreach (var w in Words(m))
            foreach (var (key, word) in TextWords)
                if (E2kText.Value(w, word) is { } v) d[key] = E2kText.Unquote(v);
        return d;
    }

    /// <summary>Sets the fields given (by field key or by the form's label); the others keep their values. Company Name and
    /// Model Name go on the text file's PROJECTINFO line, the rest into the program's table row the model carries.</summary>
    public static void Set(StructuralModel m, IReadOnlyDictionary<string, string> values)
    {
        var now = Read(m);
        foreach (var (name, value) in values)
        {
            var key = KeyOf(name) ?? throw new ArgumentException($"'{name}' is not a Project Information field. The fields: {string.Join(", ", Fields.Select(f => f.Label.TrimEnd('*')))}.");
            if (key == GuidKey) continue;
            if ((value ?? "").Contains('\n') || (value ?? "").Contains('\r')) throw new ArgumentException($"{key} is one line of text.");
            now[key] = (value ?? "").Trim();
        }
        // The text file's line: COMPANYNAME then MODELNAME, each only when it has a value, as the program writes them.
        var words = new List<string> { "PROJECTINFO" };
        foreach (var (key, word) in TextWords)
            if (now[key].Length > 0) words.AddRange([word, E2kText.Quote(now[key])]);
        var section = m.Passthrough.Find(s => s.Heading == Heading);
        if (section is null && words.Count > 1)
        {
            var log = m.Passthrough.FindIndex(s => s.Heading == LogHeading);
            section = new RawSection { Heading = Heading, After = "TABLE SETS" };
            if (log >= 0) m.Passthrough.Insert(log, section); else m.Passthrough.Add(section);
        }
        if (section is not null)
        {
            var other = section.Lines.Where(l => E2kText.Tokenize(l) is not ["PROJECTINFO", ..]).ToList();
            section.Lines = words.Count > 1 ? [E2kText.Line(words), .. other] : other;
        }
        // The other fields: the program's own table row, by its field keys. A field at its default is not put.
        var rest = Fields.Where(f => !TextWords.ContainsKey(f.Key) && f.Key != GuidKey).ToDictionary(f => f.Key, f => now[f.Key], StringComparer.OrdinalIgnoreCase);
        var had = Carried(m, create: false);
        var changed = rest.Where(kv => kv.Value != (kv.Key == "RevisionNum" ? "0" : "") || had?.ContainsKey(kv.Key) == true).ToList();
        if (changed.Count == 0) return;
        var row = Carried(m, create: true) ?? throw new ArgumentException(
            $"This model carries the tables of {m.Carried!.Program}, so the fields beyond Company Name and Model Name have no place in it. Set them in the program itself.");
        foreach (var k in TextWords.Keys) row.Remove(k);
        foreach (var (k, v) in rest) row[k] = v;
    }

    /// <summary>The model's comments and log (Comments and Log), one line per line.</summary>
    public static string Log(StructuralModel m)
    {
        var section = m.Passthrough.Find(s => s.Heading == LogHeading);
        if (section is null) return "";
        var lines = new List<string>();
        var inside = false;
        foreach (var l in section.Lines)
        {
            var t = l.Trim();
            if (!inside) { if (t.Equals("STARTCOMMENTS", StringComparison.OrdinalIgnoreCase)) inside = true; continue; }
            if (t.Equals("ENDCOMMENTS", StringComparison.OrdinalIgnoreCase)) break;
            lines.Add(l);
        }
        return string.Join("\r\n", lines);
    }

    /// <summary>
    /// Puts <paramref name="text"/> as the model's comments and log. A line the text file would read as something else (a
    /// "$" heading, ENDCOMMENTS or END on its own) is refused, and empty lines are left out (the text file's reader skips them).
    /// </summary>
    public static void SetLog(StructuralModel m, string text)
    {
        var lines = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => l.TrimEnd()).Where(l => l.Trim().Length > 0).ToList();
        foreach (var l in lines)
        {
            var t = l.Trim();
            if (t.StartsWith('$')) throw new ArgumentException($"The line '{l}' starts with $, which the model's text file reads as a new section. Start it with another character.");
            if (t.Equals("ENDCOMMENTS", StringComparison.OrdinalIgnoreCase) || t.Equals("END", StringComparison.OrdinalIgnoreCase) || t.Equals("STARTCOMMENTS", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"The line '{l}' alone is a word of the model's text file. Add another word to it.");
        }
        var section = m.Passthrough.Find(s => s.Heading == LogHeading);
        if (section is null)
        {
            if (lines.Count == 0) return;
            m.Passthrough.Add(section = new RawSection { Heading = LogHeading, After = Heading });
        }
        // As the text file's reader keeps them (each line's trailing spaces cut), so a save and a read give the same lines.
        section.Lines = ["  STARTCOMMENTS", .. lines, "  ENDCOMMENTS", "  END"];
    }

    private static IEnumerable<List<string>> Words(StructuralModel m) =>
        m.Passthrough.Where(s => s.Heading == Heading).SelectMany(s => s.Lines).Select(E2kText.Tokenize).Where(t => t is ["PROJECTINFO", ..]);

    /// <summary>The model's one row of the program's Project Information table among the rows it carries into the
    /// program, made when asked; null when there is none, or the rows carried are another program's.</summary>
    private static Dictionary<string, string>? Carried(StructuralModel m, bool create)
    {
        var c = m.Carried;
        if (c is not null && c.Program.Length > 0 && !c.Program.Equals(ProgramOptions.Etabs, StringComparison.OrdinalIgnoreCase)) return null;
        var rows = c?.Rows.FirstOrDefault(kv => kv.Key.Equals(Table, StringComparison.OrdinalIgnoreCase)).Value;
        if (rows is { Count: > 0 }) return rows[0];
        if (!create) return null;
        c = m.Carried ??= new CarriedTables { Program = ProgramOptions.Etabs, Measured = DateTime.UtcNow };
        if (c.Program.Length == 0) c.Program = ProgramOptions.Etabs;
        // A table of one row with nothing that names it is put by merging into the program's one row (TableCarry.KeyFields).
        c.Keys[Table] = "";
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        c.Rows[Table] = [row];
        return row;
    }
}
