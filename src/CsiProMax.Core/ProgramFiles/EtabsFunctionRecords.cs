using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Lateral;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Where ETABS 23.2 keeps the values of a code's response spectrum and of a generated time history in its function record, and how its
/// .e2k words them. Every function has room for every code; its type and the number after it (1 for a user function) say which one it
/// is. The places are in the seed functions-etabs.txt, learnt from the saves FN1 to FN4 of 2026-12-23, which hold each table's functions
/// with different values and the choices of its lists. ETABS saves no points for them (User Periodic apart): it works the curve out from
/// the values. A few values its tables do not show, because it works them out itself, are written with the rest (<see cref="WorkedOut"/>).
/// </summary>
public static class EtabsFunctionRecords
{
    /// <summary>One value: its table column, its place in bytes from field 3 of the record on, how it is kept (d an eight-byte number, i four
    /// bytes, b one, t a text, c always the same), a list's words by their number, the numbers no save showed, and whether the place itself is one.</summary>
    public sealed record Place(string Column, char Kind, int At, IReadOnlyDictionary<long, string>? Words, IReadOnlySet<long> Guessed, bool Unproven);

    /// <summary>One pair of the .e2k's words: KEY, how the value is said, its column, the words where they are others, and the column and
    /// words it is written for (none: always).</summary>
    public sealed record Said(string Key, string Kind, string Column, IReadOnlyDictionary<string, string> Words, string When, string[] Whens);

    public sealed record Shape(string Table, int Type, int Code, IReadOnlyList<Place> Places, IReadOnlyList<(string Column, string Other, string[] Words)> LeftOut, string E2kType, IReadOnlyList<Said> E2k)
    {
        public bool HasPoints => Table.EndsWith("User Periodic", StringComparison.OrdinalIgnoreCase);

        /// <summary>The type as the Engine's text model says it: ETABS's .e2k word, or the code's number for one of the tables whose words
        /// no .e2k of ETABS has shown, so no word of ETABS is made up. ETABS calls both Italian NTC NTC2008 (U5 of 2026-12-31); here the later has a name of
        /// its own, so that it stays the later one in the .EDB, and the exported text says it ETABS's way (<see cref="ForText"/>).</summary>
        public string Word => Code == 47 && Type == 1 ? "NTC2018" : E2kType.Length > 0 ? E2kType : "Code" + Code.ToString(CultureInfo.InvariantCulture);
    }

    public static readonly IReadOnlyList<Shape> All = Load();

    public static Shape? Of(string table) => All.FirstOrDefault(s => s.Table.Equals(table, StringComparison.OrdinalIgnoreCase));

    public static Shape? Of(long type, long code) => All.FirstOrDefault(s => s.Type == type && s.Code == code);

    static int I(string s) => int.Parse(s, CultureInfo.InvariantCulture);

    static Dictionary<string, string> Pairs(string text) => text.Split('|').Select(x => x.Split('=')).ToDictionary(x => string.Join("=", x[..^1]), x => x[^1], StringComparer.Ordinal);

    static List<Shape> Load()
    {
        const string seed = "functions-etabs.txt";
        using var stream = typeof(EtabsFunctionRecords).Assembly.GetManifestResourceStream(seed) ?? throw new InvalidOperationException(seed + " is missing.");
        using var reader = new StreamReader(stream);
        var shapes = new List<Shape>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('\t');
            var places = new List<Place>();
            var left = new List<(string, string, string[])>();
            var type = "";
            var said = new List<Said>();
            foreach (var part in parts.Skip(4))
            {
                if (part.StartsWith("* e ", StringComparison.Ordinal))
                {
                    var all = part[4..].Split(';');
                    type = all[0];
                    foreach (var one in all.Skip(1))
                    {
                        var x = one.Split(' ', 4);
                        if (x[1][0] == '=') { said.Add(new(x[0], x[1], "", new Dictionary<string, string>(), "", [])); continue; }
                        var more = x.Length > 3 ? x[3] : "";
                        var when = more.StartsWith('?') ? more[1..].Split('=', 2) : null;
                        said.Add(new(x[0], x[1], x[2], when is null && more.Length > 0 ? Pairs(more) : new Dictionary<string, string>(), when?[0] ?? "", when?[1].Split('|') ?? []));
                    }
                    continue;
                }
                if (part.StartsWith("* ? ", StringComparison.Ordinal)) { var x = part[4..].Split(' ', 3); left.Add((x[0], x[1], x[2].Split('|'))); continue; }
                var w = part.Split(' ', 4);
                var words = w.Length > 3 ? w[3].Split('|').Select(x => x.Split('=', 2)).ToDictionary(x => (long)I(x[0]), x => x[1]) : null;
                var guessed = (words ?? []).Where(x => x.Value[0] == '~').Select(x => x.Key).ToHashSet();
                foreach (var g in guessed) words![g] = words[g][1..];
                places.Add(new(w[0].TrimStart('~'), w[1][0], I(w[2]), words, guessed, w[0][0] == '~'));
            }
            shapes.Add(new(parts[0], I(parts[1]), I(parts[2]), places, left, type, said));
        }
        return shapes;
    }

    static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);
    static double? Num(string? s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : null;

    /// <summary>ETABS's own word for one of a list that the Engine's forms and tools say another way ("Zone 3" for "3", "Group 4" for "4",
    /// "≥15 km" for ">= 15 km", "Design Spectrum" for "Design", "User Specified" for "User Defined", "Building Horiz" for "Horizontal"). ETABS's
    /// tables take its own words only and put the default in for any other (its log of FN1 to FN3). The word as given when the list has none like it.</summary>
    static string Word(IEnumerable<string> list, string said)
    {
        static string Plain(string s) => s.Replace(" ", "").Replace("≥", ">=").Replace("≤", "<=").ToUpperInvariant();
        var words = list.ToList();
        var p = Plain(said);
        string? Same(string x) => words.Find(w => Plain(w) == x);
        return Same(p) ?? (p.EndsWith("LAT/LONG", StringComparison.Ordinal) || p.EndsWith("LATITUDE/LONGITUDE", StringComparison.Ordinal) ? Same("LATITUDEANDLONGITUDE") : p.EndsWith("BYZIPCODE", StringComparison.Ordinal) ? Same("ZIPCODE") : p == "BYISLAND" ? Same("ISLAND") : null) ?? (p.StartsWith("ZONE", StringComparison.Ordinal) ? Same(p[4..]) : null) ?? (p.StartsWith("GROUP", StringComparison.Ordinal) ? Same(p[5..]) : null)
            ?? (p is "DESIGNSPECTRUM" ? Same("DESIGN") : p is "MCERSPECTRUM" or "MCER" ? Same("MCE_R") : p is "HORIZONAL" or "BUILDINGHORIZ" ? Same("HORIZONTAL") : p is "BUILDINGVERT" ? Same("VERTICAL") : null)
            ?? (p.StartsWith("USER", StringComparison.Ordinal) || p.EndsWith("USERSPECIFIED", StringComparison.Ordinal) ? words.Find(w => w.StartsWith("User", StringComparison.Ordinal)) : null)
            ?? (Num(said) is { } x ? words.Find(w => Num(w) == x) : null) ?? said;
    }

    /// <summary>A row of one of ETABS's function tables with its list columns in ETABS's own words; the others as they are.</summary>
    public static Dictionary<string, string> InEtabsWords(string table, IReadOnlyDictionary<string, string> row)
    {
        var shape = Of(table);
        return row.ToDictionary(kv => kv.Key, kv => kv.Value.Length > 0 && shape?.Places.FirstOrDefault(p => p.Column == kv.Key) is { Words: { } words } ? Word(words.Values, kv.Value) : kv.Value, StringComparer.Ordinal);
    }

    static long Number(byte[] run, Place p) => p.Kind switch { 'b' => run[p.At], 'c' => 0, _ => BitConverter.ToInt32(run, p.At) };

    /// <summary>A function's values by ETABS's column names. A list's number no save showed is said as "#7", not guessed.</summary>
    public static Dictionary<string, string> Read(Value record, Shape shape)
    {
        var row = Read(SapFunctionRecords.Run(record), shape);
        foreach (var p in shape.Places) if (p.Kind == 't' && row.ContainsKey(p.Column)) row[p.Column] = SapFunctionRecords.TextAt(record, p.At)?.Text ?? "";
        return row;
    }

    static Dictionary<string, string> Read(byte[] run, Shape shape)
    {
        var row = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in shape.Places)
            row[p.Column] = p.Kind == 'd' ? N(BitConverter.ToDouble(run, p.At))
                : p.Words is null ? Number(run, p).ToString(CultureInfo.InvariantCulture)
                : p.Words.TryGetValue(Number(run, p), out var word) ? word : "#" + Number(run, p).ToString(CultureInfo.InvariantCulture);
        foreach (var (column, other, words) in shape.LeftOut)
            if (words.Contains(row.GetValueOrDefault(other, ""))) row.Remove(column);
        if (Singapore(shape, row) && row.Remove("GroundType")) row["SGroundType"] = SingaporeGround.GetValueOrDefault(BitConverter.ToInt32(run, 484)) is { } ground ? ground : "#" + BitConverter.ToInt32(run, 484).ToString(CultureInfo.InvariantCulture);
        // Malaysia's three parts have spectra of their own, in the table's column MSpecType, kept where the others have the spectrum type (U4 of 2026-12-31).
        if (shape is { Type: 1, Code: 15 } && row["Country"] == "Malaysia" && row.Remove("SpecType")) row["MSpecType"] = BitConverter.ToInt32(run, 480) is >= 1 and <= 3 and var part ? MalaysianParts[part - 1] : "#" + BitConverter.ToInt32(run, 480).ToString(CultureInfo.InvariantCulture);
        // Its "Soil deposit exceeding 30m in depth": 1 ticked, 2 not, 0 from ETABS's own table (FORMS6 and FORMS7 of 2026-12-31).
        if (shape is { Type: 1, Code: 15 } && row["Country"] == "Malaysia" && BitConverter.ToInt32(run, 1306) is var deep and (1 or 2)) row["SoilDepth"] = deep == 1 ? "Yes" : "No";
        // Peru E.030: an irregular structure's R is kept as three quarters of it (F338, R 7.1038 kept as 5.32785).
        if (shape.Code == 31 && shape.Type == 1 && row["Config"] == "Irregular") row["R"] = N(Math.Round(Num(row["R"])!.Value / 0.75, 12));
        return row;
    }

    static readonly string[] MalaysianParts = ["Peninsular", "Sabah", "Sarawak"];

    /// <summary>The columns ETABS's tables have for what it works out itself, or shows only: nothing is lost when they are not written.</summary>
    static readonly HashSet<string> Shown = new(["SDS", "SD1", "S", "Tb", "Tc", "Td", "Beta", "Fa", "Fv", "Fs", "F1", "F5", "Ao", "AvgOverAg", "AgvOverg", "k",
        "SGroundType", "Latitude", "Longitude", "ZipCode", "IslandName", "LimitState", "UsageClass", "NominalLife", "MSpecType", "SoilDepth", "DampRatio", "Name"], StringComparer.Ordinal);

    /// <summary>Makes the record a function of the code with a row's values, over <paramref name="run"/>, the bytes of a user function of its
    /// type. A value that is not a number, a word no save showed and a column without a known place are refused by name. Answers what was
    /// written with a number or at a place no save showed.</summary>
    public static List<string> Write(Value? record, Shape shape, IReadOnlyDictionary<string, string> given, byte[] run)
    {
        var row = InEtabsWords(shape.Table, given);
        var unproven = new List<string>();
        if (row.Where(kv => kv.Value.Length > 0).Select(kv => kv.Key).FirstOrDefault(k => !Shown.Contains(k) && !shape.Places.Any(p => p.Column == k) && !NothingSaid(shape, k, row[k])) is { } unknown)
            throw new InvalidDataException($"The function's {unknown} {row[unknown]} is not known in ETABS's file."); // ETABS itself
        foreach (var (column, value) in Missing(shape, row)) row[column] = value;
        BitConverter.GetBytes(shape.Type).CopyTo(run, 0);
        BitConverter.GetBytes(shape.Code).CopyTo(run, 4);
        if (shape.Type == 1) BitConverter.GetBytes(4).CopyTo(run, 28); // every spectrum of FN1 to FN4 has it, the file's first ones too once the program wrote functions
        var was = record is null ? [] : shape.Places.Where(p => p.Kind == 't').ToDictionary(p => p.At, p => SapFunctionRecords.TextAt(record, p.At)?.Text ?? "");
        foreach (var p in shape.Places)
        {
            if (p.Column == "GroundType" && Singapore(shape, row)) continue; // WorkedOut writes it
            if (p.Column == "SpecType" && shape.Code == 15 && row.GetValueOrDefault("Country") == "Malaysia")
            {
                var part = Array.IndexOf(MalaysianParts, row.GetValueOrDefault("MSpecType") ?? "") + 1;
                if (part == 0) throw new InvalidDataException("The function of Malaysia has no MSpecType (Peninsular, Sabah or Sarawak).");
                BitConverter.GetBytes(part).CopyTo(run, p.At);
                continue;
            }
            if (!row.TryGetValue(p.Column, out var text) || text.Length == 0)
            {
                if (p.Column is ("Fa" or "Fv" or "Fs" or "F1") && OwnSite(shape, row) || p.Column == "Ao" && shape.Code == 21 || p.Column is ("AgvOverg" or "k" or "Tc") && shape.Code == 51 || p.Column is ("R" or "D" or "I") && shape.Code == 46) continue; // the program works them out
                // One of a list or a number the form always has: left out, ETABS would open the function with another's.
                if (!shape.LeftOut.Any(x => x.Column == p.Column) && p.Column is not ("NonlinSoil" or "Asoil" or "SpecType" or "SitePeriod" or "ConsTSite" or "PGA" or "Direction" or "Beta" or "AvgOverAg" or "DampParam")) throw new InvalidDataException(p.Column is "Ss" or "S1" or "PGA" or "F0" or "TcStar" && ByPlace(row)
                    ? $"The function has no {p.Column}: the program takes it from its own maps for a site by place, which are not in the Engine, so give it with the place." : $"The function has no {p.Column}.");
                continue;
            }
            if (shape.LeftOut.Any(x => x.Column == p.Column && x.Words.Contains(row.GetValueOrDefault(x.Other, "")))) continue;
            if (p.Kind == 't')
            {
                if (p.Column == "ZipCode" && (text.Length != 5 || !text.All(char.IsAsciiDigit))) throw new InvalidDataException($"The function's zip code is \"{text}\", which is not five digits.");
                if (record is not null) EdbEdits.SetText(SapFunctionRecords.TextAt(record, p.At) ?? throw new InvalidDataException($"The function's {p.Column} has no place in the file."), text);
                continue;
            }
            var x = Num(text);
            if (p.Unproven && x is not 0) unproven.Add($"{p.Column} of {shape.Table}");
            if (p.Kind == 'd') { Put(run, p.At, x ?? throw new InvalidDataException($"The function's {p.Column} is \"{text}\", which is not a number.")); continue; }
            long n;
            if (p.Words is { } words)
            {
                var known = words.Where(w => w.Value.Equals(text, StringComparison.OrdinalIgnoreCase)).ToList();
                if (known.Count == 0) throw new InvalidDataException($"The function's {p.Column} is \"{text}\"; the ones known in ETABS's file are {string.Join(", ", words.Values)}."); // ETABS itself
                n = known[0].Key;
                if (p.Guessed.Contains(n)) unproven.Add($"{p.Column} {text} of {shape.Table}");
            }
            else n = x is { } whole && whole == Math.Floor(whole) ? (long)whole : throw new InvalidDataException($"The function's {p.Column} is \"{text}\", which is not a whole number.");
            if (p.Kind == 'b') run[p.At] = (byte)n;
            else if (p.Kind == 'i') BitConverter.GetBytes((int)n).CopyTo(run, p.At);
        }
        WorkedOut(shape, row, run, unproven);
        if (record is not null)
        {
            // The place ETABS found for a zip code stays while the zip code does (NPZ11, 2026-12-31: 34.0624, -118.242 for 90012). A text the function has no more is emptied.
            foreach (var p in shape.Places.Where(p => p.Kind == 't'))
            {
                var said = shape.LeftOut.Any(x => x.Column == p.Column && x.Words.Contains(row.GetValueOrDefault(x.Other, ""))) ? "" : row.GetValueOrDefault(p.Column) ?? "";
                if (p.Column == "ZipCode" && said.Length > 0 && was[p.At] == said) Array.Copy(SapFunctionRecords.Run(record), p.At - 16, run, p.At - 16, 16);
                if (said.Length == 0 && SapFunctionRecords.TextAt(record, p.At) is { Text.Length: > 0 } old) EdbEdits.SetText(old, "");
            }
            SapFunctionRecords.SetRun(record, run);
        }
        return unproven;
    }

    /// <summary>The row as the file will hold it: written into nothing and read back, or null when a value of it has no known place there.</summary>
    public static Dictionary<string, string>? Completed(Shape shape, IReadOnlyDictionary<string, string> given) => Completed(shape, given, out _);

    public static Dictionary<string, string>? Completed(Shape shape, IReadOnlyDictionary<string, string> given, out string? why)
    {
        why = null;
        try
        {
            var run = new byte[1542];
            Write(null, shape, given, run);
            var row = InEtabsWords(shape.Table, given);
            foreach (var (column, value) in Missing(shape, row).ToList()) row[column] = value;
            if ((why = Otherwise(shape, row)) is not null) return null;
            var read = Read(run, shape);
            foreach (var p in shape.Places) if (p.Kind == 't' && read.ContainsKey(p.Column)) read[p.Column] = row.GetValueOrDefault(p.Column) ?? "";
            return read;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException) { why = ex.Message.TrimEnd('.'); return null; }
    }

    static void Put(byte[] run, int at, double x) => BitConverter.GetBytes(x).CopyTo(run, at);

    /// <summary>A column the seed has no place for that says what ETABS's function is anyway: R, D and I of TSC-2018 as nought, which is how
    /// ETABS's own table took them (FN3).</summary>
    static bool NothingSaid(Shape shape, string column, string value) => column is "R" or "D" or "I" && shape.Code == 46 && Num(value) == 0;

    /// <summary>S, Tb, Tc and Td ETABS has for a country of its own and ground, as its own tables gave them back whatever was sent (F119, F120 and F122 of FN1, G109 and G111 of
    /// EF2; every ground of Norway and Portugal, NPZ11, and of Malaysia's three territories, NPZ11 and NPZ14 of 2026-12-31), or null for one no save showed. A vertical one of Norway or
    /// Portugal has ground B's. Portugal's S falls from the ground's own to 1 as ag goes from 1 to 4 m/s2 (its annex, NA.3.2.2.2; ETABS's curve at 0.4 g has 1.009, G108 of EF1).</summary>
    static double[]? OfCountry(Dictionary<string, string> row)
    {
        string W(string c) => row.GetValueOrDefault(c) ?? "";
        var (country, vertical) = (W("Country"), W("Direction") == "Vertical");
        if (vertical && country is not ("Norway" or "Portugal")) return null;
        var ground = vertical ? "B" : country == "Singapore" && W("SGroundType").Length > 0 ? W("SGroundType") : W("GroundType");
        double Falls(double most) => Num(W("Ag")) is { } ag ? most - (most - 1) / 3 * (Math.Clamp(ag * 9.80665, 1, 4) - 1) : 1;
        return (country, W("MSpecType"), ground) switch
        {
            ("Norway", _, "A") => [1, 0.1, 0.2, 1.7],
            ("Norway", _, "B") => [1.3, 0.1, 0.25, 1.5],
            ("Norway", _, "C") => [1.4, 0.1, 0.3, 1.5],
            ("Norway", _, "D") => [1.55, 0.15, 0.4, 1.6],
            ("Norway", _, "E") => [1.65, 0.1, 0.3, 1.4],
            ("Portugal", _, "A") => [1, 0.1, 0.6, 2],
            ("Portugal", _, "B") => [Falls(1.35), 0.1, 0.6, 2],
            ("Portugal", _, "C") => [Falls(1.6), 0.1, 0.6, 2],
            ("Portugal", _, "D") => [Falls(2), 0.1, 0.8, 2],
            ("Portugal", _, "E") => [Falls(1.8), 0.1, 0.6, 2],
            ("Singapore", _, "C") => [1.6, 0.4, 1.1, 10.4],
            ("Singapore", _, "D") => [2.5, 0.9, 1.6, 4.6],
            ("Singapore", _, "S1") => [3.2, 1.6, 2.4, 2.4],
            // "Soil deposit exceeding 30m in depth" ticked: every ground of the three (FORMS7 and NPZ15 of 2026-12-31).
            ("Malaysia", var part, "A" or "B") when W("SoilDepth") == "Yes" => [ground == "A" ? 1 : 1.5, 0.1, 0.3, part switch { "Sabah" => 4, "Sarawak" => 1.25, _ => ground == "A" ? 2 : 1.5 }],
            ("Malaysia", _, "C") when W("SoilDepth") == "Yes" => [1.8, 0.1, 0.6, 1],
            ("Malaysia", _, "D") when W("SoilDepth") == "Yes" => [1.35, 0.1, 0.8, 1.5],
            ("Malaysia", _, "E") when W("SoilDepth") == "Yes" => [1.8, 0.1, 0.6, 2],
            ("Malaysia", "Peninsular", "A") => [1, 0.05, 0.2, 2.2],
            ("Malaysia", "Peninsular", "B") => [1.4, 0.05, 0.3, 2.2],
            ("Malaysia", "Peninsular", "C") => [1.15, 0.05, 0.5, 2.2],
            ("Malaysia", "Peninsular" or "Sabah" or "Sarawak", "E") => [1.4, 0.15, 0.5, W("MSpecType") switch { "Peninsular" => 2.2, "Sabah" => 2, _ => 1.2 }],
            ("Malaysia", "Peninsular", "D") => [1.35, 0.3, 0.8, 2.2],
            ("Malaysia", "Sabah", "A") => [1, 0.1, 0.4, 2],
            ("Malaysia", "Sabah", "B") => [1.4, 0.15, 0.4, 2],
            ("Malaysia", "Sabah", "C") => [1.35, 0.15, 0.6, 2],
            ("Malaysia", "Sabah", "D") => [1.35, 0.2, 0.8, 2],
            ("Malaysia", "Sarawak", "A") => [1, 0.05, 0.5, 1.2],
            ("Malaysia", "Sarawak", "B") => [1.2, 0.15, 0.5, 1.2],
            ("Malaysia", "Sarawak", "C") => [1.3, 0.2, 0.5, 1.2],
            ("Malaysia", "Sarawak", "D") => [1.35, 0.2, 0.5, 1.2],
            _ => null,
        };
    }

    /// <summary>Why ETABS would not give the curve these values say, or null. ETABS read these functions of the file EF1 on 2026-12-23 and gave
    /// another one, so each is kept as the points of its curve.</summary>
    static string? Otherwise(Shape shape, Dictionary<string, string> row)
    {
        string W(string c) => row.GetValueOrDefault(c) ?? "";
        if (shape.Type != 1) return null;
        switch (shape.Code)
        {
            case 15 when W("Country") is not "CEN Default":
                if (W("Direction") == "Vertical" && W("Country") is not ("Norway" or "Portugal")) return $"The program has no vertical spectrum for {W("Country")}"; // NPZ11: sent Vertical, Horizontal came back
                if (W("Country") == "Other") return null; // the user's own
                if (W("SpecType") == "2") return $"The program has spectrum type 1 only for {W("Country")}";
                var own = OfCountry(row);
                if (W("Direction") == "Vertical" && Num(W("AvgOverAg")) is not 0.9) return $"The program has 0.9 as the acceleration ratio of {W("Country")} and does not take another";
                return own is not null && new[] { "S", "Tb", "Tc", "Td" }.Zip(own).All(x => x.First == "S" && W("Direction") == "Vertical" || Num(W(x.First)) is { } y && Math.Abs(y - x.Second) < 0.0006) ? null
                    : $"The program has values of its own for S, Tb, Tc and Td in {W("Country")} and does not take the ones given";
            case 26 when Num(W("DampParam")) is not > 0: return "The program gives no spectrum for a damping of 0"; // F035 to F043
            case 31 when W("Config") == "Irregular": return "The program takes a quarter off the R of an irregular structure again each time it opens the file"; // G349: 5.25 saved back as 3.9375
            case 40: return "The program puts Sa(5.0) in the place of F(5.0) when it saves, and its curve is wrong from 5 s on when the file is opened again"; // F302 to F308, G327: 0.0012 g for 0.065
            case 41 when W("Seismicity") == "9" && W("SoilCat") is "III" or "IV": return "The program gives no spectrum for soil III or IV at seismicity 9"; // G391, G392: all nought
            case 46 when new[] { "R", "D", "I" }.Any(k => Num(W(k)) is not > 0): return "The program works out no spectrum of TSC-2018 without R, D and I"; // G412, G413
            // The vertical one is 2.25 agv/q, whatever ag is (NPZ14 of 2026-12-31), and falls by the power 0.2 to 2 s. No save shows if the lower bound Beta ag holds for it too, so one that would come under it stays points.
            case 51 when W("Direction") == "Vertical" && Num(W("AgOverg")) is { } ag && Num(W("q")) is > 0 and var q && Num(W("Beta")) is { } beta:
                return 2.25 * (ag <= 0.4 + 1e-9 ? 0.8 : 0.9) / q * Math.Pow(W("SoilType") switch { "IA" or "IB" => 0.6, "III" => 0.35, _ => 0.45 } / 2, 0.2) < beta * ag ? "The program's vertical spectrum under the lower bound Beta ag is not known here" : null;
            default: return null;
        }
    }

    /// <summary>The values a row may leave to its code: site coefficients from the edition's own tables, and the soil factor and periods of
    /// Eurocode 8's recommended spectra (EN 1998-1 tables 3.2 and 3.3) and of TCVN 9386, which has the same Type 1.</summary>
    static IEnumerable<(string Column, string Value)> Missing(Shape shape, Dictionary<string, string> row)
    {
        bool Has(string c) => row.GetValueOrDefault(c) is { Length: > 0 };
        if (shape.Type != 1) yield break;
        var site = row.GetValueOrDefault("SiteClass") ?? "";
        if (shape.Code is 18 or 44 or 13 && site is not "F" && Num(row.GetValueOrDefault("Ss")) is { } ss && Num(row.GetValueOrDefault("S1")) is { } s1)
        {
            var code = shape.Code == 18 ? "ASCE 7-10" : shape.Code == 13 ? "ASCE 7-05" : "ASCE 7-16";
            if (!Has("Fa")) yield return ("Fa", N(SiteCoefficients.Fa(code, site, ss)));
            if (!Has("Fv")) yield return ("Fv", N(SiteCoefficients.Fv(code, site, s1)));
        }
        if (shape.Code == 26 && !Has("DampParam")) yield return ("DampParam", "0.05"); // with 0 ETABS's curve is nought (F035 to F043)
        if (shape.Code is 48 or 54 && !Has("TL")) yield return ("TL", "5"); // the form's; ETABS's own table has no TL and leaves 8 s there
        if (shape.Code is 20 or 47 && !Has("Xi") && (row.GetValueOrDefault("SpecType") ?? "").StartsWith("Elastic", StringComparison.Ordinal)) yield return ("Xi", "5"); // left empty it was 0, and ETABS's curve 1.41 times the code's (G155)
        if (shape.Code == 15 && row.GetValueOrDefault("Country") == "Other")
        {
            if (!Has("S") || !Has("Tb") || !Has("Tc") || !Has("Td")) throw new InvalidDataException("The function of Other has no S, Tb, Tc and Td.");
            yield break;
        }
        if (shape.Code is 15 or 42 && row.GetValueOrDefault("Direction") != "Vertical" && !(Has("S") && Has("Tb") && Has("Tc") && Has("Td")))
        {
            if (shape.Code == 15 && row.GetValueOrDefault("Country") != "CEN Default")
            {
                var own = OfCountry(row) ?? throw new InvalidDataException($"The function of {row.GetValueOrDefault("Country")} has no S, Tb, Tc and Td.");
                foreach (var (c, v) in new[] { "S", "Tb", "Tc", "Td" }.Zip(own)) if (!Has(c)) yield return (c, N(v));
                yield break;
            }
            var (s, tb, tc, td) = LateralLoads.Eurocode8Ground(row.GetValueOrDefault("GroundType") ?? "", row.GetValueOrDefault("SpecType") == "2");
            foreach (var (c, v) in new[] { ("S", s), ("Tb", tb), ("Tc", tc), ("Td", td) }) yield return (c, N(v));
        }
        // The vertical spectrum's own values: EN 1998-1 table 3.4, and TCVN 9386's the same (F376).
        if (shape.Code is 15 or 42 && row.GetValueOrDefault("Direction") == "Vertical" && (shape.Code == 42 || row.GetValueOrDefault("Country") == "CEN Default"))
            foreach (var (c, v) in new[] { ("AvgOverAg", row.GetValueOrDefault("SpecType") == "2" ? "0.45" : "0.9"), ("Tb", "0.05"), ("Tc", "0.15"), ("Td", "1") }) if (!Has(c)) yield return (c, v);
        if (shape.Code == 15 && row.GetValueOrDefault("Direction") == "Vertical" && row.GetValueOrDefault("Country") is "Norway" or "Portugal" && OfCountry(row) is { } up)
            foreach (var (c, v) in new[] { ("AvgOverAg", 0.9), ("Tb", up[1]), ("Tc", up[2]), ("Td", up[3]) }) if (!Has(c)) yield return (c, N(v));
        if (shape.Code == 41 && !Has("Kpsi")) yield return ("Kpsi", "0"); // a vertical one (F362)
    }

    /// <summary>Singapore's annex to Eurocode 8 has ground types of its own, in the table's column SGroundType, and the file numbers those from 1 at
    /// the same place: F122 of FN1 holds D as 2. C as 1 and S1 as 3 are by the annex's order, not proven.</summary>
    static readonly Dictionary<int, string> SingaporeGround = new() { [1] = "C", [2] = "D", [3] = "S1" };

    /// <summary>A site the program looks up itself: by latitude and longitude, zip code or island.</summary>
    static bool ByPlace(IReadOnlyDictionary<string, string> row) => (row.GetValueOrDefault("SsAndS1From") ?? row.GetValueOrDefault("Source") ?? "") is "Latitude and Longitude" or "Zip Code" or "Island";

    static bool Singapore(Shape shape, IReadOnlyDictionary<string, string> row) => shape.Type == 1 && shape.Code == 15 && row.GetValueOrDefault("Country") == "Singapore";

    /// <summary>A Korean or Turkish function whose site has coefficients of its own in the code, not a special study's.</summary>
    static bool OwnSite(Shape shape, Dictionary<string, string> row) => shape.Type == 1 && shape.Code is (34 or 45 or 48 or 54 or 46) && row.GetValueOrDefault("SiteClass") is not ("SF" or "S6" or "ZF");

    /// <summary>What ETABS works out from the values and keeps beside them, as FN1 to FN3 hold it: it does not let a user give them.</summary>
    static void WorkedOut(Shape shape, Dictionary<string, string> row, byte[] run, List<string> unproven)
    {
        if (shape.Type != 1) return;
        string W(string c) => row.GetValueOrDefault(c) ?? "";
        double V(string c) => Num(W(c)) ?? throw new InvalidDataException($"The function has no {c}.");
        switch (shape.Code)
        {
            case 15 when Singapore(shape, row):
            {
                var ground = W("SGroundType") is { Length: > 0 } own ? own : W("GroundType");
                var n = SingaporeGround.FirstOrDefault(x => x.Value.Equals(ground, StringComparison.OrdinalIgnoreCase)).Key;
                if (n == 0) throw new InvalidDataException($"The function's SGroundType is \"{ground}\"; Singapore's are C, D and S1.");
                BitConverter.GetBytes(n).CopyTo(run, 484);
                break;
            }
            case 15 when W("Direction") == "Vertical" && OfCountry(row) is { } b: // ETABS keeps ground B and its S under a vertical one
                BitConverter.GetBytes(2).CopyTo(run, 484); Put(run, 488, b[0]);
                break;
            case 15 when W("Country") is "Malaysia" or "Other":
                BitConverter.GetBytes(W("Country") == "Malaysia" && W("SoilDepth") == "Yes" ? 1 : 2).CopyTo(run, 1306); // "Soil deposit exceeding 30m in depth" not ticked, as the form saves it (FORMS6 of 2026-12-31). ETABS's own table leaves 0 here, and its .e2k export then stops at the function.
                break;
            case 43: Put(run, 234, W("Zone") switch { "II" => 0.10, "III" => 0.16, "IV" => 0.24, _ => 0.36 }); break; // IS 1893-2016 table 3
            case 20 or 47: // Tb, Tc and Td (NTC 3.2.3.2.1 and 3.2.3.2.2)
            {
                var (tb, tc, td) = LateralLoads.NtcPeriods(W("SpecType").EndsWith("Vertical", StringComparison.Ordinal), W("SoilType"), V("PGA"), V("TcStar"));
                Put(run, 948, tb); Put(run, 956, tc); Put(run, 964, td);
                if (W("Source") != "User Specified") break;
                // With ag, F0 and Tc* given the form keeps its own place, state, class and life under them (FORMS7 of 2026-12-31). ETABS's own table leaves them empty, and its .e2k export then stops at the function (NPZ14).
                Put(run, 859, 45.95721); Put(run, 867, 12.661589); BitConverter.GetBytes(3).CopyTo(run, 900); BitConverter.GetBytes(2).CopyTo(run, 904); Put(run, 912, 50);
                if (W("Xi").Length == 0) Put(run, 972, 5);
                if (W("q").Length == 0) Put(run, 980, 1);
                break;
            }
            case 40 or 50 or 53: Put(run, 1526, V("Sa5")); break; // Sa(5.0) a second time, where ETABS reads F(5.0) of NBCC 2015 back from (Otherwise)
            case 21: Put(run, 1028, W("Zone") switch { "1" => 0.4, "2" => 0.3, "3" => 0.2, _ => 0.1 }); break; // TSC-2007 table 2.2
            case 31 when W("Config") == "Irregular": Put(run, 1326, V("R") * 0.75); break; // table 6 of E.030, note 1
            case 51: // SNiP KR 20-02: k and Tc by the soil, agv the user's; the vertical one has its own
                // Soil IB, and 0.9 at ag 0.6 g: F09 of 2026-12-31. IA is as IB, both ways: the form's own of FORMS6 and NPZ14's curves, the same day.
                var soil = W("SoilType");
                if (W("Direction") == "Vertical") { Put(run, 1334, V("AgOverg") <= 0.4 + 1e-9 ? 0.8 : 0.9); Put(run, 1342, soil is "IA" or "IB" ? 0.6 : 0.2); Put(run, 1350, soil switch { "IA" or "IB" => 0.2, "III" => 0.35, _ => 0.45 }); }
                else // agv and k its table gives stay; Tc is the soil's (FN3)
                {
                    if (W("AgvOverg").Length == 0) Put(run, 1334, 0.8);
                    if (W("k").Length == 0) Put(run, 1342, 0.45);
                    Put(run, 1350, soil switch { "IA" or "IB" => 0.48, "III" => 0.96, _ => 0.72 });
                }
                break;
            case 34 or 45 or 48 or 54 or 46 when OwnSite(shape, row):
            {
                if (shape.Code == 45 && (V("Ss") < 0.3 || W("Depth").StartsWith('<') && W("SiteClass") is not ("SA" or "SB")) && !(W("SiteClass") == "SC" && V("Ss") == 0.2)) unproven.Add($"site coefficients of {W("SiteClass")}, rock at {W("Depth")}, Ss {W("Ss")} of {shape.Table}");
                var (fa, fv) = Site(shape.Code, W("SiteClass"), shape.Code is 48 or 54 ? V("S") : V("Ss"), shape.Code is 48 or 54 ? V("S") : V("S1"), W("S-Wave") == "Yes", W("Depth").StartsWith('<'));
                Put(run, 743, fa); Put(run, 751, fv);
                break;
            }
        }
    }

    static double At(double[] xs, double[] ys, double x)
    {
        if (x <= xs[0]) return ys[0];
        for (var i = 1; i < xs.Length; i++) if (x <= xs[i]) return ys[i - 1] + (ys[i] - ys[i - 1]) * (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
        return ys[^1];
    }

    static readonly Dictionary<string, (double[] Fa, double[] Fv)> Kds = new()
    {
        ["S1"] = ([1.12, 1.12, 1.12], [0.84, 0.84, 0.84]), ["S2"] = ([1.4, 1.4, 1.3], [1.5, 1.4, 1.3]), ["S3"] = ([1.7, 1.5, 1.3], [1.7, 1.6, 1.5]),
        ["S4"] = ([1.6, 1.4, 1.2], [2.2, 2.0, 1.8]), ["S5"] = ([1.8, 1.3, 1.3], [3.0, 2.7, 2.4]),
    };

    static readonly Dictionary<string, (double[] Fs, double[] F1)> Tsc = new()
    {
        ["ZA"] = ([0.8, 0.8, 0.8, 0.8, 0.8, 0.8], [0.8, 0.8, 0.8, 0.8, 0.8, 0.8]), ["ZB"] = ([0.9, 0.9, 0.9, 0.9, 0.9, 0.9], [0.8, 0.8, 0.8, 0.8, 0.8, 0.8]),
        ["ZC"] = ([1.3, 1.3, 1.2, 1.2, 1.2, 1.2], [1.5, 1.5, 1.5, 1.5, 1.5, 1.4]), ["ZD"] = ([1.6, 1.4, 1.2, 1.1, 1.0, 1.0], [2.4, 2.2, 2.0, 1.9, 1.8, 1.7]),
        ["ZE"] = ([2.4, 1.7, 1.3, 1.1, 0.9, 0.8], [4.2, 3.3, 2.8, 2.4, 2.2, 2.0]),
    };

    /// <summary>Fa and Fv of the Korean and Turkish codes: KBC 2009 and 2016, KDS 41 17 00 (tables 4.2-1 and 4.2-2; Fv a fifth less with rock deeper
    /// than 20 m and a shear wave velocity of 360 m/s or more), TBDY 2018 tables 2.1 and 2.2.</summary>
    static (double Fa, double Fv) Site(int code, string site, double ss, double s1, bool deep, bool shallow)
    {
        if (code is 48 or 54) return Kds.TryGetValue(site, out var k) ? (At([0.1, 0.2, 0.3], k.Fa, ss), At([0.1, 0.2, 0.3], k.Fv, s1) * (deep ? 0.8 : 1)) : throw new InvalidDataException($"The function's SiteClass is \"{site}\".");
        if (code == 46) return Tsc.TryGetValue(site, out var t) ? (At([0.25, 0.5, 0.75, 1, 1.25, 1.5], t.Fs, ss), At([0.1, 0.2, 0.3, 0.4, 0.5, 0.6], t.F1, s1)) : throw new InvalidDataException($"The function's SiteClass is \"{site}\".");
        if (code == 34) return (SiteCoefficients.Fa("KBC 2009", site[1..], ss), SiteCoefficients.Fv("KBC 2009", site[1..], s1));
        // KBC 2016: with rock less than 20 m down SC and SD have the coefficients of KDS's S2 and S3 (SAP2000's Q154 for SC; SD not proven). ETABS looks
        // Fv up by Ss where SAP2000 does by S1 (F223 to F225: 1.5, 1.8 and 2.8, those of 0.3 and more, for S1 of 0.247), and its own files keep that.
        var from = shallow && (site is "SC" or "SD") ? Kds[site == "SC" ? "S2" : "S3"] : default;
        return from.Fa is not null ? (At([0.25, 0.5, 0.75], from.Fa, ss), At([0.1, 0.2, 0.3], from.Fv, ss))
            : (SiteCoefficients.Fa("KBC 2016", site[1..], ss), SiteCoefficients.Fv("KBC 2016", site[1..], Math.Min(ss, 0.3)));
    }

    /// <summary>The words of a function's line after its name, as ETABS's .e2k says them, or by the table's columns for one ETABS leaves out of it.</summary>
    public static List<string> Words(Shape shape, IReadOnlyDictionary<string, string> given, double damping)
    {
        var row = InEtabsWords(shape.Table, given);
        var spectrum = shape.Type == 1;
        row["DampRatio"] = N(damping);
        static string Number(string s) => Num(s) is { } x ? E2kText.Number(x) : s;
        string[] head = spectrum ? ["FUNCTYPE", "\"SPECTRUM\"", "DAMPRATIO", E2kText.Number(damping), "SPECTYPE"] : ["FUNCTYPE", "\"HISTORY\"", "HISTTYPE"];
        List<string> words = [.. head, E2kText.Quote(shape.Word)];
        if (shape.E2kType.Length == 0)
        {
            // The Italian NTC's own column SpecType may not be said as SPECTYPE, which names the code: its functions were refused by the save until 2026-12-23.
            foreach (var p in shape.Places)
                if (row.GetValueOrDefault(p.Column) is { Length: > 0 } v && !shape.LeftOut.Any(x => x.Column == p.Column && x.Words.Contains(row.GetValueOrDefault(x.Other, ""))))
                    words.AddRange([p.Column == "SpecType" ? "SPECKIND" : p.Column.ToUpperInvariant(), p.Words is null ? Number(v) : E2kText.Quote(v)]);
            return words;
        }
        foreach (var s in shape.E2k)
        {
            // ASCE 7-16's site class E has coefficients of its table while Ss is under 1 and S1 under 0.2 (11.4.8), and ETABS then leaves them out (A16E of U2, F025 of FN1).
            if (shape is { Type: 1, Code: 44 } && s.Key is "FA" or "FV" && row.GetValueOrDefault("SiteClass") == "E" && Num(row.GetValueOrDefault("Ss")) < 1 && Num(row.GetValueOrDefault("S1")) < 0.2) continue;
            if (s.When.Length > 0 && !s.Whens.Contains(row.GetValueOrDefault(s.When, ""))) continue;
            if (s.Kind[0] == '=') { words.AddRange([s.Key, s.Kind[1..]]); continue; }
            var v = row.GetValueOrDefault(s.Column == "GroundType" && Singapore(shape, row) && row.ContainsKey("SGroundType") ? "SGroundType" : s.Column, "");
            if (v.Length == 0 && s.Column == "SoilDepth") v = "No";
            if (v.Length == 0 && shape.Code is 20 or 47 && spectrum && row.GetValueOrDefault("Source") == "User Specified") v = s.Column switch { "LimitState" => "SLV", "UsageClass" => "II", "NominalLife" => "50", "Xi" => "5", "q" => "1", _ => v }; // what the form keeps under them (FORMS7)
            if (s.Words.TryGetValue(v, out var other)) v = other;
            words.AddRange([s.Key, s.Kind[0] switch
            {
                'n' => Number(v.Length > 0 ? v : "0"),
                'q' => E2kText.Quote(v),
                'u' => v.Replace(" ", "").ToUpperInvariant(),
                'p' => s.Kind[1..] + v,
                _ => v,
            }]);
        }
        // Peru E.030 says an irregular structure's R as it is kept.
        if (shape.Code == 31 && spectrum && row.GetValueOrDefault("Config") == "Irregular" && Num(row.GetValueOrDefault("R")) is { } r) words[^1] = E2kText.Number(r * 0.75);
        return words;
    }

    /// <summary>The functions as an .e2k takes them. One whose words ETABS's own .e2k does not have goes there as User Defined points of its curve: a code no export of ETABS has shown,
    /// a site class F with coefficients of its own of NBCC and KBC 2009, and TSC-2018's vertical one (ETABS's .e2k has no direction for it and reads it back as horizontal, NPZ14 of 2026-12-31). One read from a file has no points and keeps its line.</summary>
    public static List<string> ForText(StructuralModel model, IReadOnlyList<string> lines)
    {
        var said = new List<string>();
        foreach (var line in lines)
        {
            said.Add(line.Replace("SPECTYPE \"NTC2018\"", "SPECTYPE \"NTC2008\"", StringComparison.Ordinal));
            var t = E2kText.Tokenize(line);
            if (t.Count < 4 || t[0] != "FUNCTION" || E2kText.Value(t, "SPECTYPE") is not { } type || !Pointwise(t, type)) continue;
            var name = E2kText.Unquote(t[1]);
            if (EtabsFunctions.Find(model, name) is not { } table || type == "TSC-2018" && !Vertical(model, table, name) || EtabsFunctions.Points(model, table, name) is not { Count: > 1 } points) continue;
            var start = $"  FUNCTION {t[1]}  ";
            said[^1] = $"{start}FUNCTYPE \"SPECTRUM\"  DAMPRATIO {E2kText.Value(t, "DAMPRATIO") ?? "0.05"}  SPECTYPE \"USER\"";
            said.Add($"{start}TIMEVAL {E2kText.Quote(string.Join("  ", points.Select(p => E2kText.Number(p.X) + "  " + E2kText.Number(p.Y))))}");
        }
        return said;
    }

    static bool Pointwise(List<string> line, string type) => type.StartsWith("Code", StringComparison.Ordinal) || type == "TSC-2018"
        || E2kText.Value(line, "SITECLASS") is "F" or "SF" && (type.StartsWith("NBCC", StringComparison.Ordinal) || type == "KOREAN KBC 2009");

    static bool Vertical(StructuralModel model, string table, string name) => model.DefinitionTables?.GetValueOrDefault(table)?.FirstOrDefault(r => r.GetValueOrDefault("Name") == name)?.GetValueOrDefault("Direction") == "Vertical";

    /// <summary>The functions of an opened file by code, as rows of ETABS's tables, so their forms show their inputs. One with a word no save showed has none.</summary>
    public static void IntoModel(StructuralModel model, ProgramModel records)
    {
        foreach (var f in EdbEdits.FunctionsIn(records))
        {
            if (Shaped(f) is not { } shape || EtabsFunctions.Find(model, f.Field("Name")!.Text) is not null) continue;
            var row = Read(f, shape);
            if (row.Values.Any(v => v.StartsWith('#'))) continue;
            if (shape.Type == 1) row["DampRatio"] = N(f.Field("DampRatio")!.Double);
            var fields = EtabsFunctions.Tables[shape.Table];
            var (x, y) = EtabsFunctions.PointFields(shape.Table);
            var name = f.Field("Name")!.Text;
            var points = shape.HasPoints ? EdbEdits.PointsOf(f) : [];
            row["Name"] = name;
            if (points.Count > 0) (row[x], row[y]) = (N(points[0].X), N(points[0].Y));
            var rows = new List<Dictionary<string, string>> { fields.Where(row.ContainsKey).ToDictionary(k => k, k => row[k], StringComparer.Ordinal) };
            rows.AddRange(points.Skip(1).Select(p => new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = name, [x] = N(p.X), [y] = N(p.Y) }));
            model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            (model.DefinitionTables.TryGetValue(shape.Table, out var have) ? have : model.DefinitionTables[shape.Table] = []).AddRange(rows);
        }
    }

    /// <summary>The kind of a function record of the format the saves are in (13, ETABS 23), or null.</summary>
    public static Shape? Shaped(Value f) => f.Format == 13 && f.Items is { Count: > 113 } g ? Of(g[3].Number, g[4].Number) : null;
}
