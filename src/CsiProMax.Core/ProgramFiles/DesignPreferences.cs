using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// Design > (a design) > View/Revise Preferences of a model that already has them, item by item, for all eight designs of
// ETABS (Ahmed 2026-12-23, "Release once modelling options forms are completed for the 3 programs").
//
// One list says for each item its word in ETABS's text file, its field in ETABS's own table (what the form sets) and its
// place in the design's record. The reader, the form and the writer all use it, so an item is shown as the file holds it and
// written where it was read. The places come from 665 .EDB files laid beside the text ETABS wrote of the same model
// (2026-12-23): an item whose value differs between them has one place that follows it. An item that is the same in all of
// them is at the place SAP2000's own record of the same form has it, or the one its neighbours leave: ETABS has not been seen
// to change it, and the save says so (NotProven).
//
// Since 2026-12-24 the list is Seeds/design-preferences-etabs.txt, every item of every code, from saves with each item of each
// code changed on ETABS's own tables (Ahmed, "we need to complete everything today"). The same word can stand at another place
// for another code, so an item is always taken with its code. An item no save shows a place for is not refused: it stays in
// the Engine, the save goes on, and its note says the file does not hold it.
//
// The choices are numbered in the order ETABS lists them in its table descriptions (etabs23-editable-fields.txt).

public static partial class EdbModel
{
    /// <summary>How an item is kept: a number, a whole number, a percentage (kept as a fraction), No and Yes as 1 and 2, a
    /// yes/no byte, a choice by its number, or the place of a material, a story or a bar size in the model's list. BarPlace is a bar size the text too gives by its place
    /// (REBARSIZELONGTOP 6).</summary>
    public enum Pref { Number, Whole, Percent, YesNo, Flag, Choice, Material, Story, Bar, BarPlace }

    /// <summary>One item: its word, its table field, its place (from <see cref="InGroup"/> in the record's last group, from
    /// <see cref="InInnerGroup"/> in that group's own, <see cref="NoPlace"/> for one no save shows a place for), the codes it belongs
    /// to (null: every one) and its choices, "WORD=Table text", numbered from First. InText is false for an item ETABS's text file
    /// has no known word for: the Engine keeps it beside the text by a name of its own; When is the item the text has this one
    /// for ("PROVISION=ASD", "THDESIGN!=PROGRAMDETERMINED"), "" for always. Label is the form's name for one that ETABS's table
    /// has no field for either.</summary>
    public sealed record Preference(string Word, string Key, int At, Pref How = Pref.Number, bool Proven = true, string[]? Codes = null, string[]? Choices = null, int First = 1, bool InText = true, string When = "", string? Label = null)
    {
        internal bool Of(string code) => Codes is null || Codes.Contains(code, StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether the text has a line for the item in a design with these words.</summary>
        internal bool OnText(IReadOnlyDictionary<string, string> words)
        {
            if (!InText) return false;
            if (When.Length == 0) return true;
            var not = When.Contains("!=");
            var at = When.IndexOf(not ? "!=" : "=", StringComparison.Ordinal);
            // A code without the other item always has this one (KBC 2009 has the Phi factors and no provision).
            return !words.TryGetValue(When[..at], out var have) || have.Equals(When[(at + (not ? 2 : 1))..], StringComparison.OrdinalIgnoreCase) != not;
        }
    }

    internal const int InGroup = 1000, InInnerGroup = 2000, SlabPattern = 3000, NoPlace = -1;

    /// <summary>The preferences ETABS keeps for its masonry and composite walls beside the concrete walls', and the joists',
    /// none of which has a line in its text file: the Engine keeps their words beside the text (Kept).</summary>
    internal const string MasonryWalls = "wall_masonry", CompositeWalls = "wall_composite";
    public const string PreferencesKept = "model|DESIGN PREFERENCES OF THE FILE";

    /// <summary>The items of each design, in the order ETABS's text gives them.</summary>
    internal static readonly IReadOnlyDictionary<string, Preference[]> Preferences = PreferenceList();

    static Dictionary<string, Preference[]> PreferenceList()
    {
        using var stream = typeof(EdbModel).Assembly.GetManifestResourceStream("design-preferences-etabs.txt") ?? throw new InvalidOperationException("The preference list design-preferences-etabs.txt is missing.");
        using var reader = new StreamReader(stream);
        static string[]? Listed(string text, char by) => text.Length == 0 ? null : text.Split(by);
        var all = reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('|'))
            .GroupBy(f => f[0], f => new Preference(f[1], f[2], int.Parse(f[3], CultureInfo.InvariantCulture), Enum.Parse<Pref>(f[4]), f[5] == "yes", Listed(f[6], ';'), Listed(f[7], '~'),
                int.Parse(f[8], CultureInfo.InvariantCulture), f[9] == "text", f[10], f[11].Length == 0 ? null : f[11])).ToDictionary(g => g.Key, g => g.ToArray());
        all[MasonryWalls] = all["shear_wall"];
        // B, C, T and V in the order of the other designs' factors; ETABS changed the tension one in edits3 210.
        all[CompositeWalls] = [all["shear_wall"].First(p => p.Word == "THDESIGN"), new("PHI-B", "PhiBending", 125, Proven: false), new("PHI-C", "PhiComp", 126, Proven: false), new("PHI-T", "PhiTen", 127), new("PHI-V", "PhiShear", 128, Proven: false)];
        all["joist"] = [new("PROVISION", "DesProv", 2, Pref.Choice, true, null, ["LRFD=LRFD", "ASD=ASD"])];
        return all;
    }

    /// <summary>The codes ETABS 23.2 did not take from its own tables, or that no save has: their items stand where the other codes'
    /// are, and the save says they are not proven.</summary>
    static readonly (string Kind, string Code)[] UnseenCodes =
    [
        ("steel", "Chinese 2010"), ("steel", "Chinese 2018"), ("steel", "SP 16.13330.2011"), ("concrete", "Chinese 2010"), ("composite", "CSA S16-09"), ("composite", "Chinese 2010"), ("composite", "Chinese 2018"),
        ("composite", "KDS 14 31 80 : 2022"), ("shear_wall", "Chinese 2010"), ("shear_wall", "KDS 14 20 00:2022"), ("slab", "Chinese 2010"), ("slab", "Eurocode 2-2023"),
    ];
    internal static bool Seen(string kind, string code) => !UnseenCodes.Contains((kind, code));

    /// <summary>The record of a design's preferences, its masonry and composite walls' by their own codes.</summary>
    internal static Value? PreferenceRecord(Value section8, string kind)
    {
        if (kind is not (MasonryWalls or CompositeWalls)) return DesignRecord(section8, DesignRecords.First(d => d.Kind == kind).Record) is { } r && Whole(r) ? r : null;
        return section8.All("WallPreferences").Skip(1).FirstOrDefault(w => Whole(w) && w.Items![1].Text == (kind == CompositeWalls ? ProgramForms.CompositeWallCode : "ACI 530-11 Masonry"));
    }

    /// <summary>The places are those of ETABS 23.2's records; an older file's record has others, except the frames', composite beams', slabs' and walls',
    /// which are laid out in 23.2's places from ETABS 20 on (a value the older one does not have is absent, 2026-12-30; composite beams and slabs F4, 2027-01-02). A composite
    /// column's is the same up to its 42nd value.</summary>
    static bool Whole(Value r) => (r.Class, r.Format) is ("SteelPreferences", >= 12 and <= 15) or ("ConcretePreferences", 13 or 14 or 15 or 16 or 18) or ("CompositePreferences", >= 19 and <= 26) or (CompositeColumn, >= 1 and <= 4)
        or ("SteelJoistPreferences", 4) or ("WallPreferences", >= 7 and <= 11) or ("ConcreteSlabPreferences", >= 12 and <= 16) or ("S_ConcreteShellPreferences", 1);

    internal static Value? PreferenceField(Value section8, Value record, Preference p) => record is { Class: CompositeColumn, Format: < 4 } && p.At is >= 42 and < InGroup
        // Before ETABS 22 the walls' ACI 318-19 has no R and no critical story: ETABS 23.2 reads such a file with its own 5, not with the 7 that stands there (2027-01-02).
        || p is { Word: "R" } && record is { Class: "WallPreferences", Items.Count: > 124 } && record.Items[124].Absent ? null : PlaceOf(section8, record, p) is { Absent: false } v ? v : null;
    const string CompositeColumn = "CompositeColumnPreferences";

    /// <summary>What the text does not give of an older version's file, said when it is opened so nothing is left out in silence
    /// (2026-12-30): design preferences whose record has other places than ETABS 23.2's. The file keeps them.</summary>
    public static string NotShown(ProgramModel model)
    {
        if (!model.File.Program.StartsWith("ETABS", StringComparison.Ordinal)) return ""; // ETABS itself
        var other = DesignRecords.Select(d => (d.Name, Record: DesignRecord(model.Section(8), d.Record))).Where(d => d.Record is { } r && !Whole(r))
            .Select(d => $"{d.Name} ({d.Record!.Class} format {d.Record.Format})").ToList();
        var said = new List<string>();
        if (other.Count > 0) said.Add($"the design preferences other than the code of {string.Join(", ", other)}");
        return said.Count == 0 ? "" : $"In the file but not shown by the Engine, and not in a text file it saves: {string.Join("; ", said)}.";
    }

    /// <summary>The last record held in a design's record. Not its last item: a composite column's is followed by numbers only
    /// newer versions have, so its phi factors, pattern live load factor and D/C limit were not shown (2026-12-30).</summary>
    static Value? LastRecord(Value record) => record.Items!.LastOrDefault(v => v is { Items: not null, Class.Length: > 0 }) ?? record.Items!.LastOrDefault();

    static Value? PlaceOf(Value section8, Value record, Preference p) => p.At switch
    {
        < 0 => null,
        < InGroup => record.Items!.ElementAtOrDefault(p.At),
        // A composite column's first format has the pattern live load factor, the iterations and the D/C limit in itself (ETABS 20.2's own default, F4, 2027-01-02).
        < InInnerGroup when record is { Class: CompositeColumn, Format: 1 } => p.At is >= InGroup + 16 and <= InGroup + 18 ? record.Items!.ElementAtOrDefault(p.At - InGroup + 27) : null,
        < InInnerGroup => LastRecord(record)?.Items?.ElementAtOrDefault(p.At - InGroup),
        < SlabPattern => LastRecord(record)?.Items?.ElementAtOrDefault(19)?.Items?.ElementAtOrDefault(p.At - InInnerGroup),
        // The slabs' pattern live load factor is kept with the stories picked for design (PR00 to PR28), from ETABS 21.2 on.
        _ => section8.All("SelectedStoryList").FirstOrDefault()?.Items?.SelectMany(v => v.Kind == Kind.Group ? v.Items ?? [] : [v]).FirstOrDefault(v => v.Kind == Kind.Double),
    };

    /// <summary>An item as the text has it, or null when the file's value is none of the known choices.</summary>
    static string? PreferenceText(Func<Pref, List<string>> names, Value section8, Value record, Preference p)
    {
        if (PreferenceField(section8, record, p) is not { } v) return null;
        // Two words ETABS's text has only when they are not 0 (DS00 to DS27, 2026-12-31).
        if (p.Key.Length == 0 && p.Word is "MINNUMEXTRASTUDS" or "RATIOLONGTERMLIVELOAD" && (v.Kind == Kind.Double ? v.Double == 0 : v.Number == 0)) return null;
        string? Named(List<string> names) => v.Number > 0 && v.Number <= names.Count ? names[(int)v.Number - 1] : null;
        return p.How switch
        {
            Pref.Number => v.Kind == Kind.Double ? Rounded(v.Double) : null,
            Pref.Percent => v.Kind == Kind.Double ? Rounded(v.Double * 100) : null,
            Pref.Whole or Pref.BarPlace => v.Kind == Kind.Int32 ? v.Number.ToString(CultureInfo.InvariantCulture) : null,
            Pref.YesNo => v.Kind == Kind.Int32 && v.Number is 1 or 2 ? v.Number == 2 ? "YES" : "NO" : null,
            Pref.Flag => v.Kind == Kind.Byte ? p.Choices is { } own ? WordOf(own[v.Number == 0 ? 0 : 1]) : v.Number == 0 ? "NO" : "YES" : null,
            Pref.Choice => v.Kind is Kind.Int32 or Kind.Byte && v.Number - p.First >= 0 && v.Number - p.First < p.Choices!.Length ? WordOf(p.Choices[v.Number - p.First]) : null,
            Pref.Material => Named(names(p.How)),
            Pref.Bar => Named(names(p.How)),
            Pref.Story => v.Number == 0 ? "NONE" : Named(names(p.How)),
            _ => null,
        };
    }

    /// <summary>12 digits, as ETABS's text shows 76.2 for the 76.19999999999999 a change of units leaves.</summary>
    static string Rounded(double d) => N(double.Parse(d.ToString("G12", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));

    static string WordOf(string choice) => choice[..choice.IndexOf('=')];

    internal static List<string> PreferenceNames(ProgramModel model, Pref how) => how switch
    {
        Pref.Material => Records(model.Section(2), 0).Select(r => r.Field("Name")!.Text).ToList(),
        Pref.Bar => Records(model.Section(2), 1).Select(r => r.Field("Name")!.Text).ToList(),
        _ => EdbEdits.StoryNames(model),
    };

    /// <summary>A bar size leaves its place in the list: the preferences that name a later bar by its place name it one lower. One that
    /// names this bar keeps the delete from being made.</summary>
    internal static void BarPlaceLeaves(StructuralModel m, string name, int at)
    {
        var words = Preferences.Values.SelectMany(x => x).Where(p => p.How == Pref.BarPlace).Select(p => p.Word).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Moved(string word, string value) => !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var place) || place < at ? value
            : place > at ? (place - 1).ToString(CultureInfo.InvariantCulture) : throw new ArgumentException($"The concrete frame design preferences use bar size {name} ({word}): pick another there first.");
        foreach (var lines in m.Passthrough.Select(s => s.Lines))
            for (var i = 0; i < lines.Count; i++)
                if (words.Any(w => lines[i].Contains(w, StringComparison.Ordinal)) && E2kText.Tokenize(lines[i]) is var t)
                {
                    for (var k = 0; k + 1 < t.Count; k++) if (words.Contains(t[k])) t[k + 1] = Moved(t[k], t[k + 1]);
                    lines[i] = "  " + E2kText.Line([.. t]);
                }
        foreach (var row in m.Kept?.GetValueOrDefault(PreferencesKept) ?? [])
            foreach (var w in words) if (row.TryGetValue(w, out var v)) row[w] = Moved(w, v);
    }

    /// <summary>The words of a design's items as the file holds them, for the code it designs by.</summary>
    internal static List<(string Word, string Value)> PreferenceWords(ProgramModel model, string kind) => PreferenceWords(model.Section(8), how => PreferenceNames(model, how), kind);

    static string PreferenceCode(Value section8, string kind) => kind is MasonryWalls or CompositeWalls ? PreferenceRecord(section8, kind)?.Items![1].Text ?? "" : CodeNow(DesignCodeOf(section8, kind)?.Text ?? "");

    /// <summary>A code by the name ETABS 23.2 has for it: an older file's Eurocode 3-2005 is its EN 1993-1-1:2005/A1:2014, as its own export of a 21.0 file
    /// says (2027-01-02). The file keeps the name it has.</summary>
    internal static string CodeNow(string code) => code == "Eurocode 3-2005" ? "EN 1993-1-1:2005/A1:2014" : code;

    static List<(string Word, string Value)> PreferenceWords(Value section8, Func<Pref, List<string>> names, string kind)
    {
        if (PreferenceRecord(section8, kind) is not { } record) return [];
        var code = PreferenceCode(section8, kind);
        return Preferences[kind].Where(p => p.Of(code)).Select(p => (p.Word, Value: PreferenceText(names, section8, record, p))).Where(x => x.Value is not null).Select(x => (x.Word, x.Value!)).ToList();
    }

    /// <summary>The order ETABS's own text has a design's words in, by the line's first word. Its import takes them one after the other, and COUNTRY,
    /// COMBOSFROM or FRAMETYPE puts the others at its own defaults: a Eurocode 4 model whose COUNTRY stood last lost twelve values (2026-12-31).</summary>
    static readonly IReadOnlyDictionary<string, string[]> WordOrder = WordOrders();

    static Dictionary<string, string[]> WordOrders()
    {
        using var stream = typeof(EdbModel).Assembly.GetManifestResourceStream("design-preference-order-etabs.txt") ?? throw new InvalidOperationException("The list design-preference-order-etabs.txt is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('|')).ToDictionary(f => f[0], f => f[1].Split(' '));
    }

    static int PlaceOfWord(string keyword, string word) => Array.IndexOf(WordOrder.GetValueOrDefault(keyword) ?? [], word) is var i and >= 0 ? i : int.MaxValue;

    /// <summary>The words of a preference line in the order ETABS's own text has them; one it has no place for comes last.</summary>
    public static string[] InEtabsOrder(string keyword, IEnumerable<string> words) => [.. words.OrderBy(w => PlaceOfWord(keyword, w))];

    /// <summary>A design's preference lines, six items a line, in ETABS's own order; a word it has no place for comes last.</summary>
    internal static List<string[]> PreferenceLines(string keyword, string code, IEnumerable<KeyValuePair<string, string>> words)
    {
        // Two words ETABS's own text has without quotes (KBC, KDS and CSA A23.3-24 concrete, IS 800; DS03 to DS21, 2026-12-31).
        bool Bare(string word) => keyword == "CONCRETEPREFERENCE" && word == "FRAMETYPE" && code is "KBC 2009" or "KBC 2016" or "KDS 14 20 00:2022" or "CSA A23.3-24" || keyword == "STEELPREFERENCE" && word == "ZONE" && code == "IS 800:2007";
        var lines = keyword == ProgramForms.ShellWord ? [] : new List<string[]> { new[] { keyword, "CODE", Q(code) } };
        lines.AddRange(words.Where(w => w.Key != "CODE").OrderBy(w => PlaceOfWord(keyword, w.Key)).Chunk(6).Select(c => c.SelectMany(w => new[] { w.Key, E2kText.TryNumber(w.Value, out _) && w.Key is not "BARSIZE" || Bare(w.Key) ? w.Value : Q(w.Value) }).Prepend(keyword).ToArray()));
        return lines;
    }

    sealed partial class Writer
    {
        void PreferenceLinesOf(string kind, string keyword, string code)
        {
            List<string> Names(Pref how) => how == Pref.Story ? stories : Records(s2, how == Pref.Bar ? 1 : 0).Select(r => r.Field("Name")!.Text).ToList();
            var words = PreferenceWords(s8, Names, kind).ToDictionary(w => w.Word, w => w.Value, StringComparer.OrdinalIgnoreCase);
            foreach (var line in PreferenceLines(keyword, code, words.Where(w => OnLine(kind, code, w.Key, words)))) Line(line);
        }
    }

    /// <summary>The table field's text of an item's word ("EVERYSTEP-ALL" is Step-by-Step - All), and back; null for a text that is none of its choices.</summary>
    internal static string TableText(Preference p, string word, IReadOnlyList<string>? bars = null) => p.How is Pref.YesNo or Pref.Flag ? word.Equals("YES", StringComparison.OrdinalIgnoreCase) ? "Yes" : "No"
        : p.How == Pref.Story && word == "NONE" ? "None"
        : p.How == Pref.BarPlace ? int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var place) && place > 0 && place <= bars?.Count ? bars[place - 1] : word
        : p.Choices?.FirstOrDefault(c => WordOf(c).Equals(word, StringComparison.OrdinalIgnoreCase)) is { } c ? c[(c.IndexOf('=') + 1)..] : word;

    internal static string? WordText(Preference p, string text, IReadOnlyList<string>? bars = null)
    {
        text = text.Trim();
        if (p.How is Pref.YesNo or Pref.Flag) return text.Equals("Yes", StringComparison.OrdinalIgnoreCase) || text.Equals("No", StringComparison.OrdinalIgnoreCase)
            ? p.Choices is { } own ? WordOf(own[text.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? 1 : 0]) : text.ToUpperInvariant() : null;
        if (p.Choices is not null) return p.Choices.FirstOrDefault(c => c[(c.IndexOf('=') + 1)..].Equals(text, StringComparison.OrdinalIgnoreCase) || WordOf(c).Equals(text, StringComparison.OrdinalIgnoreCase)) is { } c ? WordOf(c) : null;
        if (p.How == Pref.Story && text.Equals("None", StringComparison.OrdinalIgnoreCase)) return "NONE";
        if (p.How is Pref.Material or Pref.Story or Pref.Bar) return text;
        if (p.How == Pref.BarPlace) return bars is not null && Array.FindIndex(bars.ToArray(), b => b.Equals(text, StringComparison.OrdinalIgnoreCase)) is var bar and >= 0 ? (bar + 1).ToString(CultureInfo.InvariantCulture) : null;
        return E2kText.TryNumber(text, out var d) ? Rounded(d) : null;
    }

    static bool HasLines(string kind) => kind is not ("joist" or MasonryWalls or CompositeWalls);
    /// <summary>Whether the text has a line for a word of the design under its code, beside its other words. A word the list does not know came with the text.</summary>
    internal static bool OnLine(string kind, string code, string word, IReadOnlyDictionary<string, string> words) =>
        HasLines(kind) && (Preferences[kind].FirstOrDefault(p => p.Word.Equals(word, StringComparison.OrdinalIgnoreCase) && p.Of(code)) is { } item ? item.OnText(words)
            : !Preferences[kind].Any(p => p.Word.Equals(word, StringComparison.OrdinalIgnoreCase))); // another code's own word stays beside the text (LRFD 93 picked over AISC 360, 180)

    /// <summary>The bar sizes of the model, in the file's order.</summary>
    static List<string> Bars(StructuralModel m) => DefineTables.RebarSizes(m).Select(b => b.Name).ToList();

    /// <summary>The field an item answers to with the design's other words: one form field stands for the damping ratio of walking,
    /// rhythmic activity or sensitive equipment, and one for the driving force of walking or running, by the vibration
    /// criterion picked (PR00 to PR04); ETABS leaves the others as they are.</summary>
    static string KeyOf(Preference p, IReadOnlyDictionary<string, string> words) => (p.Word, words.GetValueOrDefault("VIBRATIONCRITERION") ?? "") switch
    {
        ("DAMPINGRATIO", "RHYTHMIC") => "Damp2",
        ("DAMPINGRATIO", "SENSITIVEEQUIPMENT") => "Damp3",
        ("P0", "RUNNING") or ("P0", "RHYTHMIC") or ("P0", "SENSITIVEEQUIPMENT") => "",
        ("Q", "RUNNING") => "DrivingForce",
        _ => p.Key,
    };

    /// <summary>A form's row in the words of the design: what it changes, and the fields that no item takes.</summary>
    internal static (Dictionary<string, string> Changed, List<string> Left) RowWords(StructuralModel m, string kind, Preference[] items, IReadOnlyDictionary<string, string> have, IReadOnlyDictionary<string, string> row)
    {
        var (changed, left) = (new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), new List<string>());
        var now = new Dictionary<string, string>(have, StringComparer.OrdinalIgnoreCase);
        var bars = items.Any(p => p.How == Pref.BarPlace) ? Bars(m) : null;
        foreach (var (key, text) in row.Where(x => x.Value.Length > 0).OrderBy(x => x.Key == "Criteria" ? 0 : 1)) // what the damping fields hang on comes first
        {
            if ((items.FirstOrDefault(p => KeyOf(p, now) is { Length: > 0 } k && k == key) ?? (key == "PMax" ? items.FirstOrDefault(p => p.Word == "PTMAX") : null)) is not { } p || WordText(p, text, bars) is not { } word) { left.Add(key); continue; }
            changed[p.Word] = now[p.Word] = word;
            // The composite beams' one Phi for bending is written three times (PR00): fully composite, its end parts and its positive parts.
            if (kind == "composite" && p.Word == "PHI-B") foreach (var also in items.Where(x => x.Word is "PHI-BCNE" or "PHI-BCNP")) changed[also.Word] = now[also.Word] = word;
        }
        return (changed, left);
    }

    /// <summary>The designs' preferences of an ETABS model beside its text: the joists', the masonry walls' and the composite
    /// walls', which ETABS's text file has no lines for, and the items of the others it has no word for.</summary>
    internal static List<Dictionary<string, string>> PreferencesBesideText(ProgramModel model)
    {
        var rows = new List<Dictionary<string, string>>();
        foreach (var kind in Preferences.Keys)
            if (PreferenceWords(model, kind).ToDictionary(w => w.Word, w => w.Value, StringComparer.OrdinalIgnoreCase) is var all && all.Where(w => !OnLine(kind, PreferenceCode(model.Section(8), kind), w.Key, all)).ToList() is { Count: > 0 } words)
                rows.Add(words.Prepend(KeyValuePair.Create("Kind", kind)).ToDictionary(StringComparer.OrdinalIgnoreCase));
        return rows;
    }

    /// <summary>The design a preference table belongs to, and its items; ("", []) for a table of a code the model does not design by.</summary>
    public static (string Kind, Preference[] Items) PreferencesOf(StructuralModel m, string table)
    {
        if (ProgramForms.Designs(m.Target).FirstOrDefault(d => table.StartsWith(d.TablePrefix, StringComparison.OrdinalIgnoreCase)) is not { } design) return ("", []);
        var code = table[design.TablePrefix.Length..];
        // The masonry tab is the masonry walls' record, also where the walls' own code is ACI 530 (edits3 207).
        var kind = design.Kind == "shear_wall" && code.StartsWith("ACI 530", StringComparison.OrdinalIgnoreCase) ? MasonryWalls
            : design.Kind == "shear_wall" && code.Equals(ProgramForms.CompositeWallCode, StringComparison.OrdinalIgnoreCase) ? CompositeWalls
            : code.Equals(ProgramForms.Code(m, design.Kind), StringComparison.OrdinalIgnoreCase) ? design.Kind : "";
        return kind.Length == 0 ? ("", []) : (kind, Preferences[kind].Where(p => p.Of(ProgramForms.CodeInFile(m.Target, code))).ToArray());
    }

    /// <summary>What a code's form lets the engineer pick for a table field, in the table's own words, so the form of a code
    /// that is not pictured has ETABS's lists too (Ahmed 2026-12-24), and SAP2000's its own. Empty for SAFE.</summary>
    public static Dictionary<string, string[]> PreferenceChoices(StructuralModel m, string kind, string code)
    {
        var picks = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (m.Target == ProgramOptions.Sap2000 && ProgramForms.Designs(m.Target).FirstOrDefault(d => d.Kind == kind) is { } sap) return SapDesign.Choices('P', sap.TablePrefix + code);
        if (m.Target != ProgramOptions.Etabs) return picks;
        if (kind == "shear_wall") kind = code.StartsWith("ACI 530", StringComparison.OrdinalIgnoreCase) ? MasonryWalls : code.Equals(ProgramForms.CompositeWallCode, StringComparison.OrdinalIgnoreCase) ? CompositeWalls : kind;
        foreach (var p in Preferences.GetValueOrDefault(kind) ?? [])
            if (p.Key.Length > 0 && p.Of(ProgramForms.CodeInFile(m.Target, code)))
            {
                string[] list = (p.How is Pref.YesNo or Pref.Flag) ? ["Yes", "No"] : (p.How is Pref.BarPlace or Pref.Bar) ? [.. Bars(m)] : p.Choices?.Select(c => c[(c.IndexOf('=') + 1)..]).ToArray() ?? [];
                if (list.Length > 0) picks.TryAdd(p.Key, list);
            }
        return picks;
    }

    /// <summary>A design's words in the Engine's model: its lines, and what is kept beside them.</summary>
    internal static Dictionary<string, string> WordsOf(StructuralModel m, string kind)
    {
        var words = HasLines(kind) ? ProgramForms.E2kPreferences(m, kind) : new(StringComparer.OrdinalIgnoreCase);
        foreach (var (word, value) in m.Kept?.GetValueOrDefault(PreferencesKept)?.Find(r => r.GetValueOrDefault("Kind") == kind) ?? []) if (word != "Kind") words[word] = value;
        return words;
    }

    /// <summary>What the file holds for a form's fields, in the table's own words: shown where the engineer set nothing.</summary>
    internal static Dictionary<string, string> HeldValues(StructuralModel m, string table)
    {
        if (m.Target != ProgramOptions.Etabs) return [];
        var (kind, items) = PreferencesOf(m, table);
        if (items.Length == 0) return [];
        var words = WordsOf(m, kind);
        var bars = items.Any(p => p.How == Pref.BarPlace) ? Bars(m) : null;
        var held = items.Where(p => KeyOf(p, words).Length > 0 && words.ContainsKey(p.Word)).ToDictionary(p => KeyOf(p, words), p => TableText(p, words[p.Word], bars));
        // The Russian walls' form has PT-Max a second time under the name of ACI's Pmax factor: one place, one value (PR21).
        if (table.Contains("SP 63", StringComparison.Ordinal) && held.TryGetValue("PTMax", out var most)) held.TryAdd("PMax", most);
        return held;
    }

    /// <summary>A form's row as the words of the design's own line, those the line has or has with these values.</summary>
    internal static (string Kind, Dictionary<string, string> Items) HeldWords(StructuralModel m, string table, IReadOnlyDictionary<string, string> row)
    {
        if (m.Target != ProgramOptions.Etabs) return ("", []);
        var (kind, items) = PreferencesOf(m, table);
        if (items.Length == 0 || !HasLines(kind)) return ("", []);
        var (line, words) = (ProgramForms.E2kPreferences(m, kind), WordsOf(m, kind));
        var changed = RowWords(m, kind, items, words, row).Changed;
        var now = new Dictionary<string, string>(words, StringComparer.OrdinalIgnoreCase);
        foreach (var (word, value) in changed) now[word] = value;
        var code = line.GetValueOrDefault("CODE") ?? "";
        return (kind, changed.Where(w => line.ContainsKey(w.Key) || items.First(p => p.Word == w.Key) is { At: NoPlace, InText: true } || words.ContainsKey(w.Key) && OnLine(kind, code, w.Key, now)).ToDictionary(w => "e2k:" + w.Key, w => w.Value));
    }

    /// <summary>The same for the items ETABS's table has no field for, by the form's names.</summary>
    internal static Dictionary<string, string> HeldLabels(StructuralModel m, string kind) => m.Target != ProgramOptions.Etabs || !Preferences.TryGetValue(kind, out var items) ? []
        : WordsOf(m, kind) is var words ? items.Where(p => p.Of(words.GetValueOrDefault("CODE") ?? "") && p.Label is not null && words.ContainsKey(p.Word)).ToDictionary(p => p.Label!, p => words[p.Word]) : [];
}

public sealed partial class EdbEdits
{
    internal static List<string> StoryNames(ProgramModel model) => StoriesOf(model).Select(s => s.Field("Name")?.Text ?? "").ToList();

    /// <summary>Writes one preference at its place, from its word.</summary>
    internal void SetDesignPreference(string kind, string code, EdbModel.Preference p, string word)
    {
        var name = $"the {EdbSave.PreferenceName(kind)} design preference {p.Word}";
        var record = EdbModel.PreferenceRecord(Model.Section(DesignSection), kind) ?? throw NoTemplate($"the {EdbSave.PreferenceName(kind)} design's preferences");
        if (p.At == EdbModel.NoPlace)
        {
            if (p.InText) NoSaveShows($"{name} {word}: the program's own save does not keep it, only its text file does, so it goes into the file's Comments and Log, and the Engine puts it into the program at its Run, or with the text file");
            else SayNotInFile($"{name} {word}");
            return;
        }
        var v = EdbModel.PreferenceField(Model.Section(DesignSection), record, p) ?? throw NoTemplate(name);
        double Num() => E2kText.TryNumber(word, out var d) ? d : throw Refused($"{name} {word}");
        switch (p.How)
        {
            case EdbModel.Pref.Number: SetDouble(v, Num()); break;
            case EdbModel.Pref.Percent: SetDouble(v, Num() / 100); break;
            case EdbModel.Pref.Whole: if (Num() != Math.Floor(Num())) throw Refused($"{name} {word}"); v.Number = (long)Num(); break;
            case EdbModel.Pref.YesNo: v.Number = word.Equals("YES", StringComparison.OrdinalIgnoreCase) ? 2 : 1; break;
            case EdbModel.Pref.Flag: v.Number = word.Equals("YES", StringComparison.OrdinalIgnoreCase) ? 1 : 0; break;
            case EdbModel.Pref.Choice:
                var at = Array.FindIndex(p.Choices!, c => c.StartsWith(word + "=", StringComparison.OrdinalIgnoreCase));
                if (at < 0) throw Refused($"{name} {word}");
                v.Number = at + p.First;
                // A wall's ductility stands a second time at 85, as ETABS writes it (its saves WD, 2026-12-31).
                if (p is { Word: "DUCTILITY", At: 27 or 37 or 38 } && kind == "shear_wall" && record.Items!.ElementAtOrDefault(85) is { Kind: Kind.Int32 or Kind.Byte } again) again.Number = v.Number;
                break;
            case EdbModel.Pref.BarPlace:
                if (Num() != Math.Floor(Num()) || Num() < 1 || Num() > EdbModel.PreferenceNames(Model, EdbModel.Pref.Bar).Count) throw Refused($"{name} {word}, which the model does not have");
                v.Number = (long)Num();
                break;
            default:
                var place = word == "NONE" && p.How == EdbModel.Pref.Story ? 0 : EdbModel.PreferenceNames(Model, p.How).FindIndex(n => n.Equals(word, StringComparison.OrdinalIgnoreCase)) + 1;
                if (place == 0 && word != "NONE") throw Refused($"{name} {word}, which the model does not have");
                v.Number = place;
                break;
        }
        // ETABS writes every item of the form at once, and with it LRFD 93's own Phi for compression and shear, which a model of
        // an older version can hold the wrong way round (J01, edits3 179).
        if (kind == "steel" && !code.StartsWith("AISC LRFD", StringComparison.OrdinalIgnoreCase) && record.Items![60] is { Double: 0.9 } c && record.Items[62] is { Double: 0.85 } s) { SetDouble(c, 0.85); SetDouble(s, 0.9); }
        if (!p.Proven || !EdbModel.Seen(kind, code)) NotProvenInEtabs(name);
        Changed();
    }
}

public static partial class EdbSave
{
    internal static string PreferenceName(string kind) => kind switch { EdbModel.MasonryWalls => "masonry wall", EdbModel.CompositeWalls => "composite wall", _ => EdbModel.DesignRecords.First(d => d.Kind == kind).Name };

    /// <summary>What the file has of the joists', masonry walls' and composite walls' preferences goes beside the text.</summary>
    static void TakePreferences(StructuralModel model, ProgramModel records) =>
        (model.Kept ??= new(StringComparer.OrdinalIgnoreCase))[EdbModel.PreferencesKept] = EdbModel.PreferencesBesideText(records);

    /// <summary>The forms' rows in the words the plan compares: an item of the code the model designs by goes from its row to
    /// its word, so a row that says what the file holds is no change. What has no known place stays in its row and is named.
    /// Gives the tables whose rows became words, for a save with nothing to write to say that the file holds them (HeldRows).</summary>
    static List<string> PreferenceRows(StructuralModel before, StructuralModel target)
    {
        // A line spaced or ordered otherwise, or that a form wrote again with the values it had, says no more than the file does
        // (AISC 360-16 with its limit of 0.95 set twice on the run copy, 2026-12-23).
        static string Lines(StructuralModel m, string? heading) => string.Join("\n", (m.Passthrough.Find(x => x.Heading == heading)?.Lines ?? []));
        var said = ProgramForms.Designs(ProgramOptions.Etabs).Where(d => d.E2kHeading is not null && Lines(before, d.E2kHeading) != Lines(target, d.E2kHeading)).Select(d => d.Name + " Preferences").ToList();
        // A model the Engine did not open from this file has nothing beside its text: it is as the file has it.
        foreach (var row in before.Kept?.GetValueOrDefault(EdbModel.PreferencesKept) ?? [])
            if (target.Kept?.GetValueOrDefault(EdbModel.PreferencesKept)?.Exists(r => r["Kind"] == row["Kind"]) != true)
            {
                if (!(target.Kept ??= new(StringComparer.OrdinalIgnoreCase)).TryGetValue(EdbModel.PreferencesKept, out var rows)) target.Kept[EdbModel.PreferencesKept] = rows = [];
                rows.Add(new(row, StringComparer.OrdinalIgnoreCase));
            }
        DrivingForces(target);
        foreach (var kind in EdbModel.Preferences.Keys)
            foreach (var (label, value) in ProgramForms.PreferenceExtras(target, kind))
                if (EdbModel.Preferences[kind].FirstOrDefault(p => p.Label == label && p.Of(EdbModel.WordsOf(target, kind).GetValueOrDefault("CODE") ?? "")) is { } p && EdbModel.WordText(p, value) is { } word)
                    PutWords(target, kind, new(EdbModel.WordsOf(target, kind), StringComparer.OrdinalIgnoreCase) { [p.Word] = word });
        // The file's own model too: a value its Comments and Log keep came into it as a row (the concrete shells' MultiMethod), and
        // was written again at every save of a file ETABS had saved since (ULT2 to ULT5, 2026-12-30).
        foreach (var m in new[] { before, target })
        {
            var tables = m.DefinitionTables ?? [];
            foreach (var table in tables.Keys.ToList())
            {
                var (kind, items) = EdbModel.PreferencesOf(m, table);
                if (items.Length == 0 || tables[table] is not [var row]) continue;
                var words = EdbModel.WordsOf(m, kind);
                var (changed, not) = EdbModel.RowWords(m, kind, items, words, row);
                foreach (var (word, value) in changed) words[word] = value;
                var left = row.Where(x => not.Contains(x.Key)).ToDictionary();
                if (left.Count < row.Count && m == target) said.Add(table);
                if (left.Count == 0) tables.Remove(table); else tables[table] = [left];
                PutWords(m, kind, words);
            }
        }
        // The lines in the reader's own order and spelling, so that only a value can differ.
        foreach (var d in ProgramForms.Designs(ProgramOptions.Etabs).Where(d => d.E2kHeading is not null))
            if (ProgramForms.E2kPreferences(target, d.Kind) is { Count: > 0 } now && ProgramForms.E2kPreferences(before, d.Kind) is { Count: > 0 } was && !(now.Count == was.Count && now.All(w => was.GetValueOrDefault(w.Key) == w.Value)))
                PutWords(target, d.Kind, EdbModel.WordsOf(target, d.Kind));
            // The same values on lines broken elsewhere (the Engine's new model, from ETABS's text) are the file's own lines.
            else if (target.Passthrough.Find(x => x.Heading == d.E2kHeading) is { } mine && before.Passthrough.Find(x => x.Heading == d.E2kHeading) is { } held && mine.Lines.Count > 0 && ProgramForms.E2kPreferences(target, d.Kind).Count == ProgramForms.E2kPreferences(before, d.Kind).Count)
                mine.Lines = [.. held.Lines];
        BarSizes(before, target);
        return said;
    }

    /// <summary>The file keeps a bar's area in single precision, whose last digits a text and a change of units do not give back: a size equal
    /// to a millionth is the file's own (bar 36 of a new ETABS model in kN, m, 2027-01-01).</summary>
    static void BarSizes(StructuralModel before, StructuralModel target)
    {
        List<string>? held = before.Passthrough.Find(x => x.Heading == "REBAR DEFINITIONS")?.Lines, mine = target.Passthrough.Find(x => x.Heading == "REBAR DEFINITIONS")?.Lines;
        if (held is null || mine is null) return;
        for (var i = 0; i < mine.Count; i++)
            if (held.Find(l => l != mine[i] && SameBar(l, mine[i])) is { } own) mine[i] = own;
    }

    static bool SameBar(string a, string b)
    {
        var (x, y) = (E2kText.Tokenize(a), E2kText.Tokenize(b));
        return x.Count > 1 && y.Count > 1 && x[1] == y[1] && new[] { "AREA", "DIA" }.All(k => Number(x, k) is { } u && Number(y, k) is { } v && Math.Abs(u - v) <= 1e-6 * Math.Abs(v));
    }

    /// <summary>ETABS's text runs the composite beams' driving forces into their numbers ("P065  Q168"): they are the words P0 and Q the
    /// file holds, in a model made from that text (the Engine's own new one, 2027-01-01).</summary>
    static void DrivingForces(StructuralModel m)
    {
        var words = new Dictionary<string, string>(EdbModel.WordsOf(m, "composite"), StringComparer.OrdinalIgnoreCase);
        if (words.Keys.FirstOrDefault(k => k.Length > 2 && k.StartsWith("P0", StringComparison.Ordinal) && E2kText.TryNumber(k[2..], out _)) is not { } run || words[run] is not ['Q', .. var q] || !E2kText.TryNumber(q, out _)) return;
        words.Remove(run);
        (words["P0"], words["Q"]) = (run[2..], q);
        PutWords(m, "composite", words);
    }

    static void PutWords(StructuralModel m, string kind, Dictionary<string, string> words)
    {
        var inFile = words.GetValueOrDefault("CODE") ?? "";
        // The studs' position stands once in the file and twice here: for every choice beside the text, and as a word of AISC 360-16's own line for the weak
        // and the strong one. The line's word follows the form's, or a position picked in the Engine made the save refuse the file (2026-12-31).
        if (kind == "composite" && inFile == "AISC 360-16" && words.GetValueOrDefault("StudPos") is { Length: > 0 } studs)
            if (studs.ToUpperInvariant() is "WEAK" or "STRONG") words["STUDPOSITION"] = studs.ToUpperInvariant(); else words.Remove("STUDPOSITION");
        var beside = words.Where(w => w.Key != "CODE" && !EdbModel.OnLine(kind, inFile, w.Key, words)).ToList();
        var rows = (m.Kept ??= new(StringComparer.OrdinalIgnoreCase)).TryGetValue(EdbModel.PreferencesKept, out var have) ? have : m.Kept[EdbModel.PreferencesKept] = [];
        rows.RemoveAll(r => r.GetValueOrDefault("Kind") == kind);
        if (beside.Count > 0) rows.Add(beside.Prepend(KeyValuePair.Create("Kind", kind)).ToDictionary(StringComparer.OrdinalIgnoreCase));
        if (ProgramForms.Designs(ProgramOptions.Etabs).FirstOrDefault(d => d.Kind == kind)?.E2kHeading is null) return;
        var design = ProgramForms.Design(ProgramOptions.Etabs, kind);
        var section = m.Passthrough.Find(x => x.Heading == design.E2kHeading);
        if (section is null || !words.TryGetValue("CODE", out var code)) return;
        var order = EdbModel.Preferences[kind].Where(p => p.Of(code)).Select(p => p.Word).ToList();
        section.Lines.RemoveAll(l => E2kText.Tokenize(l) is { Count: > 0 } t && t[0] == design.E2kKeyword);
        section.Lines.InsertRange(0, EdbModel.PreferenceLines(design.E2kKeyword!, code, words.Where(w => EdbModel.OnLine(kind, code, w.Key, words)).OrderBy(w => order.IndexOf(w.Key) is var i and >= 0 ? i : 999)).Select(l => "  " + string.Join("  ", l)));
    }

    /// <summary>After another code is picked the file shows that code's own values: an item the Engine left as it was follows it.</summary>
    static void PreferencesAfterCode(StructuralModel before, StructuralModel target, StructuralModel back, Func<ProgramModel> written)
    {
        foreach (var d in ProgramForms.Designs(ProgramOptions.Etabs).Where(d => d.E2kHeading is not null))
        {
            var (was, now, file) = (ProgramForms.E2kPreferences(before, d.Kind), ProgramForms.E2kPreferences(target, d.Kind), ProgramForms.E2kPreferences(back, d.Kind));
            // A word the text has and the .EDB does not hold (CSA A23.3-19's slab factors) is no difference: the save's note names it.
            var code = now.GetValueOrDefault("CODE") ?? "";
            if (file.Count > 0 && EdbModel.Preferences[d.Kind].Where(p => p is { At: EdbModel.NoPlace, InText: true } && p.Of(code) && now.ContainsKey(p.Word)).ToList() is { Count: > 0 } lost)
            {
                foreach (var p in lost) file[p.Word] = now[p.Word];
                PutWords(back, d.Kind, file);
                PutWords(target, d.Kind, file.Keys.Where(now.ContainsKey).Concat(now.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(k => k, k => now[k], StringComparer.OrdinalIgnoreCase));
            }
            if (was.GetValueOrDefault("CODE") == now.GetValueOrDefault("CODE") || file.Count == 0) continue;
            foreach (var (word, value) in now) if (word != "CODE" && was.GetValueOrDefault(word) != value) file[word] = value;
            file["CODE"] = now["CODE"];
            var words = EdbModel.WordsOf(target, d.Kind);
            // The same for the items kept beside the text (the composite beams' greyed pattern factor, 190).
            if (back.Kept?.ContainsKey(EdbModel.PreferencesKept) != true) TakePreferences(back, written());
            var (had, held) = (EdbModel.WordsOf(before, d.Kind), EdbModel.WordsOf(back, d.Kind));
            foreach (var (word, value) in words)
                if (word != "CODE" && !EdbModel.OnLine(d.Kind, file["CODE"], word, words) && EdbModel.Preferences[d.Kind].Any(p => p.Word.Equals(word, StringComparison.OrdinalIgnoreCase) && p.Of(file["CODE"]))) file[word] = had.GetValueOrDefault(word) == value && held.TryGetValue(word, out var own) ? own : value;
            PutWords(target, d.Kind, file);
        }
    }

    /// <summary>Each preference changed in the Engine: a step of its own.</summary>
    static void PreferencePlan(StructuralModel was, StructuralModel now, List<string> lineDiffs, HashSet<string> taken, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        foreach (var kind in EdbModel.Preferences.Keys)
        {
            var (a, b) = (EdbModel.WordsOf(was, kind), EdbModel.WordsOf(now, kind));
            var design = ProgramForms.Designs(ProgramOptions.Etabs).FirstOrDefault(d => d.Kind == kind);
            var code = kind switch { EdbModel.CompositeWalls => ProgramForms.CompositeWallCode, EdbModel.MasonryWalls => "ACI 530-11 Masonry", _ => ProgramForms.CodeInFile(ProgramOptions.Etabs, ProgramForms.Code(now, kind)) };
            var otherCode = design?.E2kKeyword is not null && a.GetValueOrDefault("CODE") != b.GetValueOrDefault("CODE");
            foreach (var word in a.Keys.Union(b.Keys, StringComparer.OrdinalIgnoreCase).ToList())
            {
                var (from, to) = (a.GetValueOrDefault(word), b.GetValueOrDefault(word));
                if (word == "CODE" || from == to || from is not null && to is not null && SameValue(from, to)) continue;
                if (to is null && EdbModel.Preferences[kind].Any(p => p is { At: EdbModel.NoPlace } && p.Word.Equals(word, StringComparison.OrdinalIgnoreCase) && p.Of(code))) continue; // taken off, and the file never had it
                if (to is null && word == "STUDPOSITION" && b.ContainsKey("StudPos")) continue; // the studs back in the middle of the ribs: the line has no word for it, and StudPos writes it
                if (to is null && (otherCode || !EdbModel.OnLine(kind, code, word, b))) continue;
                if (to is not null && EdbModel.Preferences[kind].FirstOrDefault(p => p.Word.Equals(word, StringComparison.OrdinalIgnoreCase) && p.Of(code)) is { } p)
                    Do($"{PreferenceName(kind)} design preference {word} {to}", e => e.SetDesignPreference(kind, code, p, to));
                else No($"the {PreferenceName(kind)} design preference {word} {to ?? "(removed)"}");
            }
            if (design?.E2kKeyword is { } keyword) taken.UnionWith(lineDiffs.Where(x => x.Contains($": {keyword} ", StringComparison.Ordinal)));
        }
    }

    /// <summary>The preferences ETABS's text has no lines for, read back from the written file.</summary>
    static IEnumerable<string> PreferencesBesideTextDifferences(StructuralModel target, ProgramModel written)
    {
        foreach (var row in target.Kept?.GetValueOrDefault(EdbModel.PreferencesKept) ?? [])
            foreach (var (word, value) in EdbModel.PreferenceWords(written, row["Kind"]))
                if (row.TryGetValue(word, out var want) && want != value && !SameValue(want, value))
                    yield return $"the {PreferenceName(row["Kind"])} design preference {word} is {value} in the file, {want} in the Engine";
    }
}
