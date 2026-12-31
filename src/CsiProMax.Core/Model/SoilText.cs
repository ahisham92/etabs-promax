using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// ETABS's soil profiles and isolated column footings (Define > Spring Properties) in its .e2k text, and the point springs made
/// of them, in the words ETABS 23.2 wrote (samples/etabs23-forms-scratch.e2k). The Engine keeps them as rows of the program's own
/// tables, so a file's own now show in the forms, and those made in the forms go into the text (Ahmed 2026-12-31: nothing left open).
/// </summary>
public static class SoilText
{
    public const string Profiles = "SOIL PROFILES", Footings = "ISOLATED COLUMN FOOTINGS";
    const string Springs = "POINT SPRING PROPERTIES", ProfileWord = "SOILPROFILE", FootingWord = "ISOLATEDCOLUMNFOOTING";
    internal const string SoilOption = "Soil Profile", SoilWord = "SOILPROFILEANDFOOTING";
    internal const string LayerName = "Soil Layer Name", Embedment = "Embedment Source", UserEmbedment = "User Embedment", Period = "First Period", Footing = "Isolated Column Footing";

    /// <summary>A profile's own values (kept on its first layer's row), then a layer's, then a footing's sizes: ETABS's word and the row's field.</summary>
    static readonly (string Word, string Field)[] ProfileWords = [("SHEARMODREDUCTIONFACTOR", "Shear Modulus Reduction Factor"), ("HYSTERETICDAMPINGRATIO", "Hysteretic Damping Ratio")],
        LayerWords = [("ELEVTOP", "Elevation of Top of Layer"), ("UNITWEIGHT", "Unit Weight"), ("SHEARMODULUS", "Shear Modulus"), ("POISSONSRATIO", "Poissons Ratio"), ("COHESION", "Cohesion"), ("FRICTIONANGLE", "Friction Angle"), ("SHEARVELOCITY", "Shear Wave Velocity")],
        SizeWords = [("LENGTH", "Length"), ("WIDTH", "Width"), ("THICKNESS", "Thickness")];

    /// <summary>The unit of a field of the two tables whose name alone does not tell it (Elevation of Top of Layer, Cohesion, ...).</summary>
    internal static ModelUnits.Dim? DimOf(string table, string field) =>
        table.Equals(DefineTables.SoilProfiles, StringComparison.OrdinalIgnoreCase) ? field switch
        {
            "Elevation of Top of Layer" or "Shear Wave Velocity" => ModelUnits.Dim.Len, "Unit Weight" => ModelUnits.Dim.UnitWeight, "Shear Modulus" or "Cohesion" => ModelUnits.Dim.Stress, _ => ModelUnits.Dim.None,
        }
        : table.Equals(DefineTables.ColumnFootings, StringComparison.OrdinalIgnoreCase) ? field is "Length" or "Width" or "Thickness" or UserEmbedment ? ModelUnits.Dim.Len : ModelUnits.Dim.None : null;

    /// <summary>True for a line of one of these two sections.</summary>
    public static bool IsLine(string line) => line.StartsWith(ProfileWord + " ", StringComparison.Ordinal) || line.StartsWith(FootingWord + " ", StringComparison.Ordinal);

    static List<Dictionary<string, string>> Rows(StructuralModel m, string table) => m.DefinitionTables?.GetValueOrDefault(table) ?? [];
    static string Get(Dictionary<string, string> row, string field) => row.GetValueOrDefault(field) ?? "";

    /// <summary>Takes the two sections, and the springs that name them, out of a text just read into the tables' rows. A section with a word not known here stays as it was read.</summary>
    internal static void Take(StructuralModel m)
    {
        if (m.Target is not ("etabs" or "")) return;
        foreach (var (heading, table, read) in new (string, string, Func<List<string>, List<Dictionary<string, string>>?>)[] { (Profiles, DefineTables.SoilProfiles, ReadProfiles), (Footings, DefineTables.ColumnFootings, ReadFootings) })
        {
            if (m.Passthrough.Find(s => s.Heading == heading) is not { } raw || read(raw.Lines) is not { } rows) continue;
            if (rows.Count > 0) (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = rows;
            foreach (var next in m.Passthrough.Where(s => s.After == heading)) next.After = raw.After;
            m.Passthrough.Remove(raw);
        }
        foreach (var line in m.Passthrough.Find(s => s.Heading == Springs)?.Lines ?? [])
            if (E2kText.Tokenize(line) is { Count: > 3 } t && t[0] == "POINTSPRING" && E2kText.Unquote(E2kText.Value(t, "STIFFNESSOPTION") ?? "") == SoilWord)
            {
                var table = StructureExtras.SpringTable("point"); var name = E2kText.Unquote(t[1]);
                m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
                var rows = m.DefinitionTables.TryGetValue(table, out var l) ? l : m.DefinitionTables[table] = [];
                if (rows.Exists(r => Get(r, "Name") == name)) continue;
                rows.Add(new(StringComparer.Ordinal)
                {
                    ["Name"] = name, ["Stiffness Option"] = SoilOption, [SoilOption] = E2kText.Unquote(E2kText.Value(t, "SOILPROFILE") ?? ""),
                    [Footing] = E2kText.Unquote(E2kText.Value(t, "ISOLATEDFOOTING") ?? ""), [Period] = E2kText.Value(t, "TIMEPERIOD") ?? "",
                });
            }
    }

    /// <summary>A line's notes, its last words (T2 and T4 of 2026-12-31), into the row.</summary>
    static void Notes(List<string> t, Dictionary<string, string> row)
    {
        if (t.Count < 5 || t[^2] != "NOTES") return;
        row["Notes"] = E2kText.Unquote(t[^1]);
        t.RemoveRange(t.Count - 2, 2);
    }
    static string Notes(Dictionary<string, string> row) => Get(row, "Notes") is { Length: > 0 } notes ? $"NOTES {E2kText.Quote(notes)}  " : "";

    /// <summary>Puts a line's word and value pairs, from <paramref name="at"/>, into a row; false for a word that is not one of <paramref name="words"/>.</summary>
    static bool Fill(List<string> t, int at, (string Word, string Field)[] words, Dictionary<string, string> row)
    {
        if ((t.Count - at) % 2 != 0) return false;
        for (var i = at; i < t.Count; i += 2)
        {
            var w = Array.Find(words, x => x.Word == t[i]);
            if (w.Word is null || !E2kText.TryNumber(t[i + 1], out _)) return false;
            row[w.Field] = t[i + 1];
        }
        return true;
    }

    static List<Dictionary<string, string>>? ReadProfiles(List<string> lines)
    {
        var rows = new List<Dictionary<string, string>>();
        var own = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var t in lines.Select(E2kText.Tokenize))
        {
            if (t.Count < 4 || t[0] != ProfileWord) return null;
            var name = E2kText.Unquote(t[1]);
            var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = name };
            Notes(t, row);
            if (t[2] != "LAYER") { if (!Fill(t, 2, ProfileWords, row)) return null; own[name] = row; continue; }
            row[LayerName] = E2kText.Unquote(t[3]);
            if (!Fill(t, 4, LayerWords, row)) return null;
            if (own.Remove(name, out var first)) foreach (var (k, v) in first) row[k] = v;
            rows.Add(row);
        }
        return own.Count > 0 ? null : rows; // a profile with no layer has no row to stand on
    }

    static List<Dictionary<string, string>>? ReadFootings(List<string> lines)
    {
        var rows = new List<Dictionary<string, string>>();
        foreach (var t in lines.Select(E2kText.Tokenize))
        {
            if (t.Count < 4 || t[0] != FootingWord) return null;
            var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = E2kText.Unquote(t[1]) };
            Notes(t, row);
            if (t.IndexOf("EMBEDMENTDEPTH") is > 1 and var at && at + 1 < t.Count)
            {
                if (E2kText.Unquote(t[at + 1]) is var how && how is not ("USERDEFINED" or "PROGRAMDETERMINED")) return null;
                row[Embedment] = how == "USERDEFINED" ? "User Defined" : "Program Determined";
                t.RemoveRange(at, 2);
            }
            if (!Fill(t, 2, [.. SizeWords, ("DEPTH", UserEmbedment)], row)) return null;
            rows.Add(row);
        }
        return rows;
    }

    static string Words((string Word, string Field)[] words, Dictionary<string, string> row) =>
        string.Concat(words.Where(w => E2kText.TryNumber(Get(row, w.Field), out _)).Select(w => $"{w.Word}  {Number(Get(row, w.Field))} "));
    static string Number(string text) => E2kText.TryNumber(text, out var v) ? E2kText.Number(v) : "0";

    /// <summary>Puts the two sections, from the rows, ahead of the point springs that name them, and the springs made of them in ETABS's words.</summary>
    internal static void Add(StructuralModel m, List<RawSection> sections)
    {
        if (m.Target is not ("etabs" or "")) return;
        var profiles = new List<string>();
        foreach (var p in Rows(m, DefineTables.SoilProfiles).GroupBy(r => Get(r, "Name")))
        {
            var name = E2kText.Quote(p.Key);
            profiles.Add($"  {ProfileWord}  {name}  {Words(ProfileWords, p.First())}{Notes(p.First())}");
            profiles.AddRange(p.Select(r => $"  {ProfileWord}  {name}  LAYER {E2kText.Quote(Get(r, LayerName))}  {Words(LayerWords, r)}"));
        }
        var footings = Rows(m, DefineTables.ColumnFootings).Select(r =>
        {
            var user = Get(r, Embedment).StartsWith("User", StringComparison.OrdinalIgnoreCase);
            return $"  {FootingWord}  {E2kText.Quote(Get(r, "Name"))}  {Words(SizeWords, r)}EMBEDMENTDEPTH {(user ? $"\"USERDEFINED\"  DEPTH  {Number(Get(r, UserEmbedment))} " : "\"PROGRAMDETERMINED\"  ")}{Notes(r)}";
        }).ToList();
        var springs = sections.FindIndex(s => s.Heading == Springs);
        var after = springs >= 0 ? sections[springs].After : "WALL PROPERTIES";
        foreach (var (heading, lines) in new[] { (Profiles, profiles), (Footings, footings) })
        {
            if (lines.Count == 0) continue;
            // A section kept as it was read for a word not known here: the rows made since join it.
            if (sections.FindIndex(s => s.Heading == heading) is >= 0 and var at) { sections[at] = new RawSection { Heading = heading, After = sections[at].After, Lines = [.. sections[at].Lines, .. lines] }; continue; }
            if (springs >= 0) sections[springs] = new RawSection { Heading = Springs, After = heading, Lines = sections[springs].Lines };
            sections.Add(new RawSection { Heading = heading, After = after, Lines = lines });
            after = heading;
        }
        if (springs < 0) return;
        var soil = Rows(m, StructureExtras.SpringTable("point")).Where(r => Get(r, "Stiffness Option") == SoilOption).ToList();
        if (soil.Count == 0) return;
        var said = new HashSet<string>(StringComparer.Ordinal);
        sections[springs] = new RawSection
        {
            Heading = Springs, After = sections[springs].After,
            Lines = sections[springs].Lines.Where(l => soil.Find(r => IsOf(l, r)) is not { } row || said.Add(Get(row, "Name"))).Select(l => soil.Find(r => IsOf(l, r)) is { } row ? Spring(row) : l).ToList(),
        };
    }
    static bool IsOf(string line, Dictionary<string, string> row) => E2kText.Tokenize(line) is { Count: > 1 } t && t[0] == "POINTSPRING" && E2kText.Unquote(t[1]) == Get(row, "Name");
    static string Spring(Dictionary<string, string> r) =>
        $"  POINTSPRING  {E2kText.Quote(Get(r, "Name"))}  STIFFNESSOPTION  \"{SoilWord}\"  SOILPROFILE  {E2kText.Quote(Get(r, SoilOption))}  ISOLATEDFOOTING  {E2kText.Quote(Get(r, Footing))}  TIMEPERIOD  {Number(Get(r, Period))}";
}
