using System.Buffers.Binary;
using System.Globalization;
using CsiProMax.E2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public static partial class EdbModel
{
    /// <summary>
    /// Fills an automatic seismic or wind record from the line the reader writes for one (SEISMIC / WIND "pattern" "code"
    /// ...): the reader's own field map read the other way round (<see cref="Writer.SeismicSpecs"/>, <see cref="Writer.WindSpecs"/>
    /// and its words for User Coefficient, Eurocode 8 2004 and ASCE 7-10, all learnt from ETABS 23.2's saves). A word the
    /// map does not hold is refused, and what is written is proven by reading the record back to the very same line.
    /// <paramref name="storyPlace"/> gives a story's 1-based place, top first.
    /// </summary>
    internal static void FillAuto(Value a, IReadOnlyList<string> line, Func<string, long> storyPlace)
    {
        var wind = line[0] == "WIND";
        var code = E2kText.Unquote(line[2]);
        var words = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 3; i + 1 < line.Count; i += 2) words[line[i]] = E2kText.Unquote(line[i + 1]);
        string Need(string key) => words.TryGetValue(key, out var v) ? v : throw new InvalidDataException($"The {code} line has no {key}.");
        double Num(string key) => E2kText.TryNumber(Need(key), out var d) ? d : throw new InvalidDataException($"{key} {Need(key)} is not a number.");
        if (wind) { FillWind(a, code, words, storyPlace); return; }

        long number;
        string? spec = null;
        if (Writer.SeismicCodes.FirstOrDefault(c => c.Value == code) is { Value: not null } plain) number = plain.Key;
        else if (Writer.SeismicSpecs.FirstOrDefault(c => c.Value.Code == code) is { Value.Code: not null } other) (number, spec) = (other.Key, other.Value.Words);
        else throw new NotSupportedException($"the seismic code {code} is not one ETABS 23.2's own files have shown");
        Set(a, 1, number);
        string[] dirs = ["X", "Y", "X+ECC", "Y+ECC", "X-ECC", "Y-ECC"];
        var given = Need("DIR").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (given.Length == 0 || given.Any(d => !dirs.Contains(d))) throw new InvalidDataException($"DIR {Need("DIR")}");
        for (var k = 0; k < dirs.Length; k++) Set(a, 8 + k, given.Contains(dirs[k]) ? 1 : 0);
        if (words.ContainsKey("ECC")) SetD(a, 27, Num("ECC"));
        Set(a, 20, storyPlace(Need("TOPSTORY")));
        Set(a, 22, storyPlace(Need("BOTTOMSTORY")));
        if (spec is not null) { FillSpec(a, spec, words); return; }
        switch (number)
        {
            case 9:
                SetD(a, 219, Num("SHEARCOEFF"));
                SetD(a, 220, Num("HEIGHTEXPONENT"));
                break;
            case 15:
                Set(a, 15, Need("PERIODTYPE") switch { "APPROXIMATE" => 1, "PROGCALC" => 2, var p => throw new InvalidDataException($"PERIODTYPE {p}") });
                if (words.ContainsKey("CT")) SetD(a, 173, Num("CT"));
                Set(a, 163, Writer.Ec8Countries.FirstOrDefault(c => c.Value == Need("COUNTRY")) is { Value: not null } country ? country.Key : throw new InvalidDataException($"COUNTRY {Need("COUNTRY")}"));
                SetD(a, 162, Num("AG"));
                Set(a, 164, (long)Num("SPECTRUMTYPE"));
                Set(a, 165, "ABCDE".IndexOf(Need("GROUNDTYPE"), StringComparison.Ordinal) + 1 is var g and > 0 ? g : throw new InvalidDataException($"GROUNDTYPE {Need("GROUNDTYPE")}"));
                SetD(a, 171, Num("Q"));
                SetD(a, 172, Num("LAMBDA"));
                break;
            case 18:
                var period = Need("PERIODTYPE") switch { "APPROXIMATE" => 1, "PROGCALC" => 2, "USER" => 3, var p => throw new InvalidDataException($"PERIODTYPE {p}") };
                Set(a, 15, period);
                if (period == 3) SetD(a, 18, Num("USERT")); else Set(a, 113, (long)Num("CTTYPE"));
                Set(a, 111, 2);
                foreach (var (key, field) in new[] { ("R", 121), ("OMEGA", 122), ("CD", 123), ("I", 124), ("Ss", 116), ("S1", 117), ("TL", 118) }) SetD(a, field, Num(key));
                Set(a, 112, "ABCDEF".IndexOf(Need("SITECLASS"), StringComparison.Ordinal) + 1 is var c and > 0 ? c : throw new InvalidDataException($"SITECLASS {Need("SITECLASS")}"));
                break;
        }
    }

    /// <summary>The word list of a code (see <see cref="Writer.SeismicSpecs"/>) filled from the words, in its order: an
    /// option's own words ([F=V ...]) are filled when the field already holds V, or when one of them is given (the field
    /// is then set to the first V).</summary>
    static void FillSpec(Value a, string spec, IReadOnlyDictionary<string, string> words)
    {
        var tokens = spec.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var k = 0; k < tokens.Length; k++)
        {
            var token = tokens[k];
            if (token[0] == '[')
            {
                var end = k;
                while (!tokens[end].EndsWith(']')) end++;
                var inner = string.Join(' ', tokens[k..(end + 1)])[1..^1];
                var space = inner.IndexOf(' ');
                var condition = inner[..space];
                var keys = inner[(space + 1)..].Split(' ').Where(t => t.Contains(':') || t is "T" or "T1").Select(t => t.Contains(':') ? t[..t.IndexOf(':')] : t);
                if (!Writer.Holds(a, condition) && keys.Any(words.ContainsKey) && !keys.Any(key => key is "T" or "T1"))
                    SetWhole(a, condition[..condition.IndexOf('=')], long.Parse(condition[(condition.IndexOf('=') + 1)..].Split('|')[0], CultureInfo.InvariantCulture));
                if (Writer.Holds(a, condition)) FillSpec(a, inner[(space + 1)..], words);
                k = end;
            }
            else if (token[0] == '?')
            {
                var eq = token.IndexOf('=');
                SetWhole(a, token[1..eq], long.Parse(token[(eq + 1)..], CultureInfo.InvariantCulture));
            }
            else if (token is "T" or "T1")
            {
                if (words.GetValueOrDefault("PERIODTYPE") != "USER") throw new InvalidDataException("this code takes only a user period");
                Set(a, 15, 3);
                SetD(a, 18, Number(words, token == "T" ? "USERT" : "USERT1"));
            }
            else if (token[0] == '=') { }
            else
            {
                var colon = token.IndexOf(':');
                var key = token[..colon];
                if (!words.TryGetValue(key, out var value)) continue;
                var mark = token.IndexOfAny(['\'', '^'], colon);
                var place = mark < 0 ? token[(colon + 1)..] : token[(colon + 1)..mark];
                if (mark < 0)
                {
                    var field = int.Parse(place, CultureInfo.InvariantCulture);
                    if (a.Items![field].Kind == Kind.Double) SetD(a, field, Number(words, key));
                    else Set(a, field, (long)Number(words, key));
                    continue;
                }
                var options = token[(mark + 1)..].Split(',').Select(o => o.Replace('~', ' ')).ToList();
                var at = options.IndexOf(value);
                if (at < 0 || options[at] == "_") throw new InvalidDataException($"{key} {value} is not one of the values ETABS's own files have shown");
                SetWhole(a, place, at);
            }
        }
    }

    static double Number(IReadOnlyDictionary<string, string> words, string key) =>
        words.TryGetValue(key, out var v) && E2kText.TryNumber(v, out var d) ? d : throw new InvalidDataException($"{key} is missing or not a number.");

    static void Set(Value a, int field, long n) => a.Items![field].Number = n;

    static void SetD(Value a, int field, double d)
    {
        var v = a.Items![field];
        if (v.Kind != Kind.Double) throw new InvalidDataException($"Field {field} is a {v.Kind}, not a double.");
        var bytes = new byte[8];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes, d);
        v.Bytes = bytes;
    }

    /// <summary>A field's whole number, or one half of an 8-byte field ("60.lo" / "60.hi", see Writer.Whole).</summary>
    static void SetWhole(Value a, string place, long n)
    {
        var half = place.EndsWith(".lo", StringComparison.Ordinal) ? 0 : place.EndsWith(".hi", StringComparison.Ordinal) ? 4 : -1;
        if (half < 0) { Set(a, int.Parse(place, CultureInfo.InvariantCulture), n); return; }
        var v = a.Items![int.Parse(place[..^3], CultureInfo.InvariantCulture)];
        var bytes = v.Bytes is { Length: 8 } b ? (byte[])b.Clone() : new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(half), (int)n);
        v.Bytes = bytes;
    }

    /// <summary>A wind record from its WIND line, exposure from the diaphragms: the reader's Wind words the other way round
    /// (ASCE 7-10 and 7-16 b11, Eurocode 1 2005, and the codes of <see cref="Writer.WindSpecs"/>, b13-4/5).</summary>
    static void FillWind(Value a, string code, Dictionary<string, string> words, Func<string, long> storyPlace)
    {
        string Need(string key) => words.TryGetValue(key, out var v) ? v : throw new InvalidDataException($"The {code} line has no {key}.");
        double Num(string key) => E2kText.TryNumber(Need(key), out var d) ? d : throw new InvalidDataException($"{key} {Need(key)} is not a number.");
        long number;
        string? spec = null;
        if (Writer.WindCodes.FirstOrDefault(c => c.Value == code) is { Value: not null } plain) number = plain.Key;
        else if (Writer.WindSpecs.FirstOrDefault(c => c.Value.Code == code) is { Value.Code: not null } other) (number, spec) = (other.Key, other.Value.Words);
        else throw new NotSupportedException($"the wind code {code} is not one ETABS 23.2's own files have shown");
        var frames = Need("EXPOSUREFROM") == "FRAMES" && number == 18;
        if (!frames && Need("EXPOSUREFROM") != "DIAPHRAGMS") throw new NotSupportedException("wind exposure from area objects");
        Set(a, 1, number);
        Set(a, 19, frames ? 3 : 1);
        if (frames && words.ContainsKey("SGRATIO")) SetD(a, 47, Num("SGRATIO"));
        if (words.ContainsKey("WINDWARDCP")) { SetD(a, 20, Num("WINDWARDCP")); SetD(a, 21, Num("LEEWARDCP")); Set(a, 36, 1); }
        else if (words.ContainsKey("USERCP")) Set(a, 36, 0);
        Set(a, 11, storyPlace(Need("TOPSTORY")));
        Set(a, 13, storyPlace(Need("BOTTOMSTORY")));
        if (words.ContainsKey("PARAPETHEIGHT")) { Set(a, 14, 1); SetD(a, 15, Num("PARAPETHEIGHT")); } else Set(a, 14, 0);
        if (spec is not null)
        {
            var bar = spec.IndexOf(" | ", StringComparison.Ordinal);
            if (bar >= 0 && spec[..bar] != "U") FillSpec(a, spec[..bar], words);
            FillSpec(a, bar < 0 ? spec : spec[(bar + 3)..], words);
            return;
        }
        if (number == 16)
        {
            SetD(a, 88, Num("VB"));
            var terrain = Array.IndexOf(new[] { "0", "I", "II", "III", "IV" }, Need("TERRAIN"));
            Set(a, 89, terrain >= 0 ? terrain : throw new InvalidDataException($"TERRAIN {Need("TERRAIN")}"));
            foreach (var (key, field) in new[] { ("ORO", 90), ("K11", 91), ("CSCD", 92), ("RHO", 87) }) if (words.ContainsKey(key)) SetD(a, field, Num(key));
            return;
        }
        SetD(a, 40, Num("SPEED"));
        Set(a, 41, "BCD".IndexOf(Need("EXPOSURE"), StringComparison.Ordinal) + 1 is var e and > 0 ? e : throw new InvalidDataException($"EXPOSURE {Need("EXPOSURE")}"));
        if (words.ContainsKey("KE")) SetD(a, 42, Num("KE"));
        foreach (var (key, field) in new[] { ("KZT", 44), ("GUSTFACTOR", 46), ("KD", 45), ("E1", 49), ("E2", 50) }) if (words.ContainsKey(key)) SetD(a, field, Num(key));
        if (words.TryGetValue("CASE", out var c)) Set(a, 48, c == "ALL" ? 5 : long.Parse(c, CultureInfo.InvariantCulture));
    }
}
