using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.E2k;

/// <summary>
/// The design overwrites of frames, piers, spandrels and slabs as lines of ETABS's text file (Ahmed 2026-12-24, "No need of anything
/// open find a way so that everything is closed clearly"). The Engine keeps them as rows of ETABS's own tables, which an .EDB
/// gives, and an exported .e2k left them out without a word. ETABS's words are in Seeds/design-overwrite-words-etabs.txt, each
/// found in ETABS's own .e2k and .EDB of the same model. What has no word there is left out and named.
/// </summary>
public static class DesignOverwriteText
{
    sealed record Word(string Design, string Line, int Group, string Text, string Field, string[] Codes, (string Text, string Value)[] Values)
    {
        // Codes after a "!" are the ones whose own saves left the word out.
        public bool For(string code) => Codes.Length == 0 || (Codes[0][0] == '!' ? !Codes.Any(c => c.TrimStart('!') == code) : Codes.Contains(code));
    }

    static readonly Lazy<List<Word>> Words = new(() =>
    {
        using var stream = typeof(DesignOverwriteText).Assembly.GetManifestResourceStream("design-overwrite-words-etabs.txt") ?? throw new InvalidOperationException("design-overwrite-words-etabs.txt is not in the assembly");
        using var reader = new StreamReader(stream);
        var words = new List<Word>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var p = line.Split('|');
            words.Add(new(p[0], p[1], int.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture), p[3], p[4], p[5].Split(';', StringSplitOptions.RemoveEmptyEntries),
                p[6] == "@" ? [("@", "")] : [.. p[6].Split('~', StringSplitOptions.RemoveEmptyEntries).Select(v => (v[..v.IndexOf('=')], v[(v.IndexOf('=') + 1)..]))]));
        }
        return words;
    });

    static readonly Lazy<ILookup<(string, string), Word>> ByField = new(() => Words.Value.ToLookup(w => (w.Design, w.Field)));

    // A table by the start of its name; its section in the text and the section ETABS writes before it (OW10 to OW19).
    static readonly (string Table, string Design, string Heading, string After)[] Designs =
    [
        (EdbModel.SteelOverwrites, "steel", "STEEL DESIGN OVERWRITES", "STEEL DESIGN PREFERENCES"),
        ("Concrete Beam Overwrites - ", "concrete", "CONCRETE DESIGN OVERWRITES", "CONCRETE DESIGN PREFERENCES"),
        ("Concrete Column Overwrites - ", "concrete", "CONCRETE DESIGN OVERWRITES", "CONCRETE DESIGN PREFERENCES"),
        (EdbModel.CompositeBeamOverwrites, "composite", "COMPOSITE DESIGN OVERWRITES", "COMPOSITE DESIGN PREFERENCES"),
        (EdbModel.CompositeColumnOverwrites, "composite_column", "COMPOSITE COLUMN DESIGN OVERWRITES", "COMPOSITE COLUMN DESIGN PREFERENCES"),
        (EdbEdits.PierOverwriteTable, "pier", "PIER DESIGN OVERWRITES", "WALL DESIGN PREFERENCES"),
        (EdbEdits.SpandrelOverwriteTable, "spandrel", "SPANDREL DESIGN OVERWRITES", "WALL DESIGN PREFERENCES"),
        (ProgramForms.SlabOverwrites, "slab", "CONCRETE SLAB DESIGN OVERWRITES - FEM BASED", "CONCRETE SLAB DESIGN PREFERENCES"),
        (AssignTables.ShellOverwrites, "shell", "CONCRETE SHELL DESIGN OVERWRITES", "CONCRETE SHELL DESIGN PREFERENCES"),
    ];

    // Names, which go in quotes, and the two answers ETABS writes without them (OV03, OW15).
    static readonly HashSet<string> Names = ["DesignSect", "Material", "PierSecBot", "PierSecTop", "EndBar", "EdgeBar", "DeckLeft", "DeckRight", "RebarMat"], Bare = ["FREEEDGE", "GIRDERSTEELPROPS"];

    /// <summary>A table's field that only says how another one of the same row is given, so the other one's word says it.</summary>
    static bool SaidByAnother(string field, IReadOnlyDictionary<string, string> row) => field switch
    {
        "Type" or "UniqueName" or "Story" or "Label" or "Pier" or "Spandrel" => true,
        "ResDepth" => row.ContainsKey("MaxDepth") || row.ContainsKey("MinDepth"),
        "ResWidth" => row.ContainsKey("MaxWidth") || row.ContainsKey("MinWidth"),
        "UserStudPattern" => row.ContainsKey("UnifSpacing") || row.ContainsKey("MaxStudsPerRow"),
        "CalculateCamber" => row[field] == "No" || row.ContainsKey("FixedCamber"),
        "BracingC" or "IsL22CAbs" => row.ContainsKey("ABSL22C") || row.ContainsKey("RELL22C"),
        // Lx, Ly and Lz of a composite beam: ETABS's text has the length or the ratio of Lx and Ly (F27, F29, 2026-12-31), Lz not at all.
        "LxMethodC" or "IsLxCAbs" or "LyMethodC" or "IsLyCAbs" or "LzMethodC" or "IsLzCAbs" or "LxMethod" or "IsLxAbs" or "LyMethod" or "IsLyAbs" or "LzMethod" or "IsLzAbs"
            => (field.TrimStart('I', 's')[..2] + (field.Contains("dC") || field.Contains("CAbs") ? "C" : "")) is var of && (row.ContainsKey("ABS" + of) || row.ContainsKey("REL" + of)),
        "Bracing" or "IsL22Abs" => row.ContainsKey("ABSL22") || row.ContainsKey("RELL22"),
        _ => field.EndsWith("Cond", StringComparison.Ordinal) && row.ContainsKey(field[..^4]) || field == "nEffCondition" && row.ContainsKey("NumEffBeams"),
    };

    /// <summary>The left out design overwrites, assignments and hinge properties in one sentence, for the line a save or an export ends with; "" when there are none.</summary>
    public static string Note(IReadOnlyList<string> left) => left.Count == 0 ? ""
        : $"{left.Count} object{(left.Count == 1 ? " has" : "s have")} values the .e2k has no known word for, left out of it: {string.Join("; ", left.Take(10))}{(left.Count > 10 ? $"; and {left.Count - 10} more" : "")}.";

    /// <summary>The unit of each word of an overwrite section of the text file, for a model of this steel code; null for another section.</summary>
    internal static Func<string, ModelUnits.Dim>? UnitsOf(string heading, string steelCode)
    {
        if (Array.Find(Designs, d => d.Heading == heading) is not { Design: { } design, Table: { } table }) return null;
        return word => Words.Value.Where(w => w.Design == design && w.Text == word).Select(w => DesignUnits.FieldDim(table + steelCode, w.Field)).FirstOrDefault(d => d is not null) ?? ModelUnits.Dim.None;
    }

    static bool Said(string? value) => value is { Length: > 0 } && !value.Equals("Program Determined", StringComparison.OrdinalIgnoreCase);

    static string? TextOf(Word w, string value, List<string> bars)
    {
        if (Names.Contains(w.Field)) return E2kText.Quote(value);
        // A concrete frame's bar is its place in the text's own list of bars, from 1 (Eurocode 2, NTC 2008 and SP 63 pairs of 2026-12-31).
        if (w.Text is "REBARSIZELONGTOP" or "REBARSIZELONGBOT") return bars.IndexOf(value) is >= 0 and var at ? E2kText.Number(at + 1) : null;
        // "@" in the list: the table's own words in capitals, "Class N" as CLASS_N.
        if (w.Values is [("@", _)]) return E2kText.Quote(value.ToUpperInvariant().Replace(' ', '_'));
        if (w.Values.Length > 0)
            return Array.Find(w.Values, v => v.Value.Equals(value, StringComparison.OrdinalIgnoreCase)).Text is { } text ? Bare.Contains(w.Text) ? text : E2kText.Quote(text) : null;
        if (!E2kText.TryNumber(value, out var number)) return null;
        return E2kText.Number(w.Text[0] == '%' ? Math.Round(number * 100, 10) : number); // ETABS's text has these two in percent
    }

    /// <summary>The words of one object's row, by the line each goes on, and what has none.</summary>
    static List<(Word Word, string Text)> Of(string design, string code, IReadOnlyDictionary<string, string> row, List<string> bars, List<string> left, bool floor = false)
    {
        var found = new List<(Word, string)>();
        foreach (var (field, value) in row)
        {
            if (!Said(value) || SaidByAnother(field, row)) continue;
            var words = ByField.Value[(design, field)].Where(w => w.For(code)).ToList();
            // The one driving force is P0 of a walking criterion and Q of a running one (OV03, OV06).
            if (field == "DrivingForce") words.RemoveAll(w => w.Text != (row.GetValueOrDefault("VibCriterion") == "Running" ? "Q" : "P0"));
            if (words.Select(w => (Word: w, Text: TextOf(w, value, bars))).FirstOrDefault(w => w.Text is not null) is { Word: { } word, Text: { } text }) found.Add((word, text));
            else left.Add($"{field} {value}");
        }
        // A pier of a section of its own says whether it is designed or checked; ETABS writes a check when nobody said.
        if (design == "pier" && row.ContainsKey("PierSecBot") && !Said(row.GetValueOrDefault("DesignCheck")))
            found.Add((Words.Value.First(w => w is { Design: "pier", Field: "DesignCheck" }), E2kText.Quote("CHECK")));
        // One of uniform bars is designed when nobody said (DS00 to DT28, 2026-12-31).
        else if (design == "pier" && row.GetValueOrDefault("PierSecType") == "Uniform Reinforcing Section" && !Said(row.GetValueOrDefault("DesignCheck")))
            found.Add((Words.Value.First(w => w is { Design: "pier", Field: "DesignCheck" }), E2kText.Quote("DESIGN")));
        // Camber not calculated and none given is a camber of 0 (OW08).
        if (row.GetValueOrDefault("CalculateCamber") == "No" && !Said(row.GetValueOrDefault("FixedCamber"))) found.Add((Words.Value.First(w => w.Field == "FixedCamber"), "0"));
        // A floor given anything, its bar material alone too, has the whole line (U29 of ETABS 23.2, 2026-12-31). A wall's area
        // record has a bar material of its own accord, and ETABS writes no line for it.
        if (design == "slab" && found.Count > 0)
        {
            if (!floor && found is [var only] && only.Item1.Field == "RebarMat") found.Clear();
            else foreach (var (field, text) in new[] { ("CoverType", "\"Preferences\""), ("LLRF", "1"), ("DoDesign", "\"Yes\""), ("IgnorePT", "\"No\"") })
                    if (!found.Exists(f => f.Item1.Field == field) && !left.Exists(l => l.StartsWith(field + " ", StringComparison.Ordinal))) found.Add((Words.Value.First(w => w.Design == "slab" && w.Field == field), text));
        }
        return [.. found.OrderBy(f => Words.Value.IndexOf(f.Item1))];
    }

    /// <summary>A composite beam's brace or section of added studs, each on a line of its own (TB of 2026-12-31): a part of the length or a distance.</summary>
    static string BraceLine(LineAssign a, string field, bool along, EdbBracing.Part p)
    {
        var (studs, end) = (field == "Studs", field.EndsWith('C') ? "C" : "");
        var how = p.Absolute ? "ABS" : "REL";
        string[] words = studs ? ["USERNUMADDSTUDS", E2kText.Number(p.Studs), how + "STARTADDSTUD", E2kText.Number(p.From), how + "ENDADDSTUD", E2kText.Number(p.To ?? 0)]
            : along ? ["UNIFBRACE" + end, E2kText.Quote(p.Flange.ToString()), how + "START" + end, E2kText.Number(p.From), how + "END" + end, E2kText.Number(p.To ?? 0)]
            : ["POINTBRACE" + end, E2kText.Quote(p.Flange.ToString()), how + "LOC" + end, E2kText.Number(p.From)];
        return E2kText.Line(["COMPOSITEDATA", E2kText.Quote(a.Label), E2kText.Quote(a.Story)], words);
    }

    /// <summary>A line of the file without the words its object's own rows give, or null when nothing else was on it.</summary>
    static string? Without(string line, Dictionary<(string, string), HashSet<string>> given)
    {
        var t = E2kText.Tokenize(line);
        if (t.Count < 4 || !given.TryGetValue((E2kText.Unquote(t[1]), E2kText.Unquote(t[2])), out var words)) return line;
        var kept = t.Take(3).ToList();
        for (var k = 3; k < t.Count; k += 2) if (!words.Contains(t[k])) kept.AddRange(t.Skip(k).Take(2));
        return kept.Count == t.Count ? line : kept.Count == 3 ? null : E2kText.Line(kept);
    }

    static string Mended(string line) => line.Replace("COMPOSITECOLUMNLDATA", "COMPOSITECOLUMNDATA", StringComparison.Ordinal).Replace("\"DCMCBFF\"", "\"DCMCBF\"", StringComparison.Ordinal);

    /// <summary>The sections of the text with the model's design overwrites in them. A line the file already had for an object stays,
    /// less the words the model's own rows give. <paramref name="left"/> gets what is not in the text, by its object.</summary>
    internal static List<RawSection> Add(StructuralModel model, List<RawSection> sections, List<string> left)
    {
        var rows = new List<(string Table, string Name, string Story, IReadOnlyDictionary<string, string> Row)>();
        var braces = new Dictionary<(string, string), List<string>>();
        foreach (var a in model.LineAssigns)
        {
            var kinds = new HashSet<string>();
            foreach (var (table, along, field) in EdbBracing.Lists)
                if (field is not null && EdbBracing.Of(a, table) is { Count: > 0 } parts)
                {
                    kinds.Add(field == "Studs" ? "UserStudPattern" : field.EndsWith('C') ? "BracingC" : "Bracing");
                    if (!braces.TryGetValue((a.Label, a.Story), out var own)) braces[(a.Label, a.Story)] = own = [];
                    own.AddRange(parts.Select(p => BraceLine(a, field, along, p)));
                }
            foreach (var (table, r) in a.Tables ?? [])
                if (r is [var row, ..]) rows.Add((table, a.Label, a.Story, kinds.Count > 0 && table.StartsWith(EdbModel.CompositeBeamOverwrites, StringComparison.Ordinal) ? row.Where(f => !kinds.Contains(f.Key)).ToDictionary() : row));
        }
        foreach (var a in model.AreaAssigns) foreach (var (table, r) in a.Tables ?? []) if (r is [var row, ..]) rows.Add((table, a.Label, a.Story, row));
        foreach (var (table, r) in model.DefinitionTables ?? [])
            if (table.StartsWith(EdbEdits.PierOverwriteTable, StringComparison.Ordinal) || table.StartsWith(EdbEdits.SpandrelOverwriteTable, StringComparison.Ordinal))
                foreach (var row in r) rows.Add((table, row.GetValueOrDefault("Pier") ?? row.GetValueOrDefault("Spandrel") ?? "", row.GetValueOrDefault("Story") ?? "", row));
        var floors = model.Areas.Where(x => x.Kind == AreaKind.Floor).Select(x => x.Label).ToHashSet(StringComparer.Ordinal);
        var result = sections.ToList();
        var bars = sections.SelectMany(s => s.Lines).Select(E2kText.Tokenize).Where(t => t is ["REBARDEFINITION", _, ..]).Select(t => E2kText.Unquote(t[1])).ToList();
        foreach (var heading in Designs.Select(d => d.Heading).Distinct().Reverse())
        {
            var given = new Dictionary<(string, string), HashSet<string>>();
            var lines = new List<string>();
            foreach (var (table, name, story, row) in rows)
            {
                if (Array.Find(Designs, d => table.StartsWith(d.Table, StringComparison.Ordinal)) is not { Table: not null } design || design.Heading != heading) continue;
                var none = new List<string>();
                var words = Of(design.Design, table[design.Table.Length..].Trim(), row, bars, none, design.Design == "slab" && floors.Contains(name));
                if (none.Count > 0) left.Add($"{table} {name} at {story}: {string.Join(", ", none)}");
                if (words.Count == 0) continue;
                given[(name, story)] = [.. words.Select(w => w.Word.Text)];
                foreach (var line in words.GroupBy(w => (w.Word.Line, w.Word.Group)))
                    lines.Add(E2kText.Line([line.Key.Line, E2kText.Quote(name), E2kText.Quote(story)], line.SelectMany(w => new[] { w.Word.Text, w.Text })));
            }
            if (heading == "COMPOSITE DESIGN OVERWRITES") lines.AddRange(braces.Values.SelectMany(b => b));
            if (lines.Count == 0) continue;
            var at = result.FindIndex(s => s.Heading == heading);
            if (at >= 0)
            {
                result[at] = new RawSection { Heading = heading, After = result[at].After, Lines = [.. result[at].Lines.Select(l => Without(l, given)).OfType<string>(), .. lines] };
                continue;
            }
            // Right after its preferences, before what already followed them.
            var after = Array.Find(Designs, d => d.Heading == heading).After;
            if (heading.EndsWith("FEM BASED", StringComparison.Ordinal) && result.Exists(s => s.Heading == SlabDefs.StripOverwrites)) after = SlabDefs.StripOverwrites;
            result.Insert(Math.Max(0, result.FindIndex(s => s.After == after)), new RawSection { Heading = heading, After = after, Lines = lines });
        }
        // Two words ETABS writes and doesn't read back, in lines kept from its own text: with the word it does read, the values come back (OW16, OW39, 2027-01-01).
        for (var i = 0; i < result.Count; i++)
            if (result[i].Heading is "STEEL DESIGN OVERWRITES" or "COMPOSITE COLUMN DESIGN OVERWRITES" && result[i].Lines.Any(l => Mended(l) != l))
                result[i] = new RawSection { Heading = result[i].Heading, After = result[i].After, Lines = [.. result[i].Lines.Select(Mended)] };
        return result;
    }
}
