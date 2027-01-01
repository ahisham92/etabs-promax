using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Dim = CsiProMax.Model.ModelUnits.Dim;

namespace CsiProMax.Model;

/// <summary>
/// The unit of each field of a program's own tables, and of the words of the .e2k's links, springs, releases, panel zones, walking
/// vibrations and assignments. Until 0.5.0 a value whose field CSI ProMax did not know stayed as it was when the model was shown in
/// other units, so a link's stiffness or a spectrum's scale factor typed then went into the file a thousand times too big or too
/// small (found 2026-12-31 with a response spectrum). The programs' own lists of their fields give the unit of every one.
/// </summary>
public static partial class TableUnits
{
    static readonly Dim Damping = new(1, -9); // stands for a damper's own: force times (time over length) to its exponent

    static readonly Lazy<Dictionary<string, (Dictionary<string, Dim> Exact, Dictionary<string, Dim> AnyCase)>> tables = new(Load);

    static Dictionary<string, (Dictionary<string, Dim>, Dictionary<string, Dim>)> Load()
    {
        var all = new Dictionary<string, (Dictionary<string, Dim>, Dictionary<string, Dim>)>(StringComparer.OrdinalIgnoreCase);
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("table-units.txt")!;
        using var r = new StreamReader(s);
        while (r.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split(" :: ");
            var exact = new Dictionary<string, Dim>(StringComparer.Ordinal);
            foreach (var part in parts.Skip(1))
            {
                var at = part.IndexOf('=');
                var p = part[..at].Split(',');
                var dim = p.Length == 3 ? new Dim(int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture), int.Parse(p[2], CultureInfo.InvariantCulture)) : Damping;
                foreach (var f in part[(at + 1)..].Split('|')) exact[f] = dim;
            }
            var any = new Dictionary<string, Dim>(StringComparer.OrdinalIgnoreCase);
            foreach (var (f, d) in exact) any.TryAdd(f, d);
            all[parts[0]] = (exact, any);
        }
        return all;
    }

    /// <summary>The unit the program's own list gives a field of its table (None for one without a unit that shares its name with one that has), or null for a field not listed.</summary>
    internal static Dim? Of(string table, string field)
    {
        if (!tables.Value.TryGetValue(table[(table.LastIndexOf('|') + 1)..], out var t)) return null;
        if (!t.Exact.TryGetValue(field, out var d) && !t.AnyCase.TryGetValue(field, out d)) return null;
        return d == Damping ? Dim.PerLen : d;
    }

    /// <summary>A damper's coefficient goes with the length to the power of the exponent beside it: what it changes by besides its force, else null.</summary>
    internal static double? DampingFactor(string table, string field, IReadOnlyDictionary<string, string> row, Func<Dim, double> k)
    {
        if (!tables.Value.TryGetValue(table[(table.LastIndexOf('|') + 1)..], out var t) || t.Exact.GetValueOrDefault(field) != Damping) return null;
        foreach (var name in new[] { "TransCExp", "Trans NL Damping Exponent", "CExp" })
            if (row.TryGetValue(name, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var e)) return k(Dim.Force) * Math.Pow(k(Dim.Len), -e);
        return k(Dim.PerLen);
    }

    /// <summary>The sections of an .e2k whose words are read here.</summary>
    internal static bool Has(string heading) => heading is "LINK PROPERTIES" or "POINT SPRING PROPERTIES" or "LINE SPRING PROPERTIES" or "AREA SPRING PROPERTIES" or "NAMED FRAME RELEASES" or "PANEL ZONE PROPERTIES" or "WALKING VIBRATIONS";

    /// <summary>The lines of one of those sections in other units. A link's points follow the line that says their direction.</summary>
    internal static List<string> Lines(string heading, IEnumerable<string> lines, Func<Dim, double> k, Func<double, string> text)
    {
        var turns = false; // the direction the last LINKPROP line named is a rotation
        var output = new List<string>();
        foreach (var line in lines)
        {
            if (DofWord().Match(line) is { Success: true } dof) turns = dof.Groups[1].Value == "R";
            var exponent = ExponentWord().Match(line) is { Success: true } e ? double.Parse(e.Groups[1].Value, CultureInfo.InvariantCulture) : 1;
            if (line.TrimStart().StartsWith("WALKINGVIBRATIONPOINT ", StringComparison.Ordinal))
            {
                output.Add(PlainNumber().Replace(line, m => m.Value[0] == '"' ? m.Value : text(double.Parse(m.Value, CultureInfo.InvariantCulture) * k(Dim.Len))));
                continue;
            }
            output.Add(WordAndNumber().Replace(line, m =>
            {
                if (m.Value[0] == '"') return m.Value;
                var word = m.Groups[1].Value;
                var factor = heading == "LINK PROPERTIES" && word == "C" && !turns ? k(Dim.Force) * Math.Pow(k(Dim.Len), -exponent)
                    : Word(heading, word, turns) is { IsNone: false } d ? k(d) : (double?)null;
                return factor is { } f ? word + m.Groups[2].Value + text(double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) * f) : m.Value;
            }));
        }
        return output;
    }

    /// <summary>The unit of a word of those sections; <paramref name="turns"/> for the lines of a link's rotation.</summary>
    internal static Dim Word(string heading, string word, bool turns = false) => heading switch
    {
        "LINK PROPERTIES" => word switch
        {
            "KE" or "CE" or "K" or "CDAMP" or "C" => turns ? Dim.Moment : Dim.PerLen,
            "YIELD" or "FORCE" => turns ? Dim.Moment : Dim.Force,
            "OPEN" or "DISPL" => turns ? Dim.None : Dim.Len,
            "RATE" => Dim.PerLength,
            "RADIUS" or "DJ" or "FLDLENGTH" => Dim.Len,
            "EXTENDERMODULUS" => Dim.Stress, "EXTENDERAREA" => Dim.Area,
            "MASS" => Dim.Mass, "RMASS1" or "RMASS2" or "RMASS3" => Dim.Moment, "WEIGHT" => Dim.Force,
            _ => LinearLink().Match(word) is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value) switch { ("U", "" or "U") => Dim.PerLen, ("R", "" or "R") => Dim.Moment, _ => Dim.Force } : Dim.None,
        },
        "POINT SPRING PROPERTIES" => word switch { "UX" or "UY" or "UZ" or "EPCOMPRESSIONSTIFFNESS" or "EPTENSIONSTIFFNESS" => Dim.PerLen, "RX" or "RY" or "RZ" => Dim.Moment, "EPCOMPRESSIONSTRENGTH" or "EPTENSIONSTRENGTH" => Dim.Force, _ => Dim.None },
        "LINE SPRING PROPERTIES" => word switch { "U1" or "U2" or "U3" => Dim.Stress, "R1" => Dim.Force, _ => word.StartsWith("EP", StringComparison.Ordinal) ? word.Contains("STIFF", StringComparison.Ordinal) ? Dim.Stress : word.Contains("STRENGTH", StringComparison.Ordinal) ? Dim.PerLen : Dim.None : Dim.None },
        "AREA SPRING PROPERTIES" => word switch { "U1" or "U2" or "U3" => Dim.UnitWeight, _ => word.StartsWith("EP", StringComparison.Ordinal) ? word.Contains("STIFF", StringComparison.Ordinal) ? Dim.UnitWeight : word.Contains("STRENGTH", StringComparison.Ordinal) ? Dim.Stress : Dim.None : Dim.None },
        "NAMED FRAME RELEASES" => word.EndsWith("SPRING", StringComparison.Ordinal) ? End(word) : Dim.None,
        "PANEL ZONE PROPERTIES" => word switch { "PZDOUBLER" => Dim.Len, "PZKMAJOR" or "PZKMINOR" or "PZUSERMAJORMOMENTSF" or "PZUSERMINORMOMENTSF" or "IOMOMENTMAJOR" or "LSMOMENTMAJOR" or "CPMOMENTMAJOR" or "IOMOMENTMINOR" or "LSMOMENTMINOR" or "CPMOMENTMINOR" => Dim.Moment, _ => Dim.None },
        "WALKING VIBRATIONS" => word switch { "PERSONWEIGHT" => Dim.Force, "FORWARDSPEED" => Dim.Len, _ => Dim.None },
        _ => Dim.None,
    };

    // A release's spring: an axial force's or a shear's goes with a length, a torsion's or a moment's with a rotation.
    static Dim End(string word) => word[0] is 'P' or 'V' ? Dim.PerLen : word[0] is 'T' or 'M' ? Dim.Moment : Dim.None;

    /// <summary>The unit of a word of an object's assignment line in an .e2k (EtabsAssignText writes the same words from the rows).</summary>
    internal static Dim AssignWord(Assign of, string word) => word switch
    {
        "LENGTHOFFI" or "LENGTHOFFJ" or "MAXSTASPC" or "RBSA" or "RBSB" or "RBSC" or "MAXMESHSEGMENTLENGTH" or "MAXMESHSIZE"
            or "OFFSETXI" or "OFFSETYI" or "OFFSETZI" or "OFFSETXJ" or "OFFSETYJ" or "OFFSETZJ" => Dim.Len,
        "MASS" => of is LineAssign ? Dim.MassPerLen : of is AreaAssign ? Dim.MassPerArea : Dim.None,
        "MASSUXUY" => Dim.Mass,
        "LIMITTENSION" or "LIMITCOMPRESSION" => Dim.Force,
        _ => word.StartsWith("PARFIX", StringComparison.Ordinal) && word.Length > 6 ? End(word[6..]) : Dim.None,
    };

    [GeneratedRegex("DOF\\s+\"([UR])[123]\"")]
    private static partial Regex DofWord();

    [GeneratedRegex(@"\sEXP\s+(\d*\.?\d+(?:[Ee][+-]?\d+)?)(?=\s|$)")]
    private static partial Regex ExponentWord();

    [GeneratedRegex("^([UR])[123](?:([UR])[123])?(?:STIFF|DAMP)$")]
    private static partial Regex LinearLink();

    [GeneratedRegex("\"[^\"]*\"|(?<=\\s)([A-Z][A-Z0-9]*)(\\s+)(-?(?:\\d+\\.?\\d*|\\.\\d+)(?:[Ee][+-]?\\d+)?)(?=\\s|$)")]
    private static partial Regex WordAndNumber();

    [GeneratedRegex("\"[^\"]*\"|(?<=\\s)-?(?:\\d+\\.?\\d*|\\.\\d+)(?:[Ee][+-]?\\d+)?(?=\\s|$)")]
    private static partial Regex PlainNumber();
}
