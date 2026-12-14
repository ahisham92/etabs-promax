using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.Lateral;

/// <summary>
/// The model's mass source, as ETABS writes it under "$ MASS SOURCE": whether the elements' own mass and the added
/// mass count, and the load patterns that count as mass with their factors. With no section, ETABS's default: the
/// elements and the added mass, no loads.
/// </summary>
public sealed record MassSource(string Name, bool Elements, bool AddedMass, IReadOnlyList<(string Pattern, double Factor)> Loads,
    bool Lateral = true, bool Vertical = false, bool Lump = true, bool Move = false, double MoveX = 0, double MoveY = 0)
{
    public const string Heading = "MASS SOURCE";

    /// <summary>ETABS 23's table of the mass source, where the move ratios (Adjust Diaphragm Lateral Mass to Move Mass
    /// Centroid by) are kept: the .e2k has a keyword for the option (INCLUDEMOVE) but none for the ratios.</summary>
    public const string Table = "Mass Source Definition";

    public static MassSource Of(StructuralModel m)
    {
        var all = All(m);
        return all.Count == 0 ? new MassSource("MsSrc1", true, true, []) : all.Find(s => s.IsDefault) ?? all[0];
    }

    /// <summary>Whether this is the model's default mass source (the one the analysis and the code loads use).</summary>
    public bool IsDefault { get; init; } = true;

    /// <summary>Every mass source the model keeps, in their order, each with its own loads; the default one says so
    /// (the first when none does). SAP2000 keeps several by name (its Mass Source form: Add New, Add Copy, Delete,
    /// Default Mass Source), ETABS's .e2k can name several too.</summary>
    public static List<MassSource> All(StructuralModel m)
    {
        var lines = m.Passthrough.Find(s => s.Heading == Heading)?.Lines ?? [];
        var order = new List<string>();
        var flags = new Dictionary<string, (bool Elements, bool Added, bool Loads, bool Lateral, bool Vertical, bool Lump, bool Move, bool? Default)>(StringComparer.Ordinal);
        var loads = new Dictionary<string, List<(string, double)>>(StringComparer.Ordinal);
        var moveRatios = new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal);
        List<(string, double)> LoadsOf(string n) => loads.TryGetValue(n, out var l) ? l : loads[n] = [];
        foreach (var raw in lines)
        {
            var t = E2kText.Tokenize(raw);
            // ETABS 23 writes each pattern on a line of its own, by position: MASSSOURCELOAD "MsSrc1" "Dead" 1
            // (Ahmed's real model, 2026-11-27).
            if (t.Count >= 3 && t[0].Equals("MASSSOURCELOAD", StringComparison.OrdinalIgnoreCase))
            {
                LoadsOf(E2kText.Unquote(t[1])).Add((E2kText.Unquote(t[2]), t.Count > 3 && E2kText.TryNumber(t[3], out var f) ? f : 1));
                continue;
            }
            if (t.Count < 2 || !t[0].Equals("MASSSOURCE", StringComparison.OrdinalIgnoreCase)) continue;
            var here = E2kText.Unquote(t[1]);
            var rest = t.Skip(2).ToList();
            // An older .e2k repeats the source's line for each of its load patterns: the first line sets the options.
            if (!flags.TryGetValue(here, out var o))
            {
                o = (true, true, false, true, false, true, false, null);
                order.Add(here);
            }
            if (E2kText.Value(rest, "INCLUDEELEMENTS") is { } e) o.Elements = Yes(e);
            if (E2kText.Value(rest, "INCLUDEADDEDMASS") is { } a) o.Added = Yes(a);
            if (E2kText.Value(rest, "INCLUDELOADS") is { } l) o.Loads = Yes(l);
            if (E2kText.Value(rest, "INCLUDELATERALMASS") is { } lm) o.Lateral = Yes(lm);
            if (E2kText.Value(rest, "INCLUDEVERTICALMASS") is { } vm) o.Vertical = Yes(vm);
            if (E2kText.Value(rest, "LUMPATSTORIES") is { } ls) o.Lump = Yes(ls);
            if (E2kText.Value(rest, "INCLUDEMOVE") is { } mv) o.Move = Yes(mv);
            if (E2kText.Value(rest, "ISDEFAULT") is { } d) o.Default = Yes(d);
            // ETABS 23.2's own text gives the move ratios after INCLUDEMOVE (tonight's E1, 2026-12-14: MOVERATIOX 0.031
            // MOVERATIOY 0.047).
            if (E2kText.TryNumber(E2kText.Value(rest, "MOVERATIOX"), out var mx)) moveRatios[here] = (mx, E2kText.TryNumber(E2kText.Value(rest, "MOVERATIOY"), out var my) ? my : 0);
            if (E2kText.Value(rest, "LOADPAT") is { } p && E2kText.TryNumber(E2kText.Value(rest, "SF"), out var sf)) LoadsOf(here).Add((p, sf));
            flags[here] = o;
        }
        // The default source is the one that says so; the first one when none does.
        var chosen = order.FirstOrDefault(n => flags[n].Default == true) ?? order.FirstOrDefault();
        var list = new List<MassSource>();
        foreach (var name in order)
        {
            var o = flags[name];
            double rx = 0, ry = 0;
            if (o.Move && moveRatios.TryGetValue(name, out var ratios)) (rx, ry) = ratios;
            else if (o.Move && m.DefinitionTables?.GetValueOrDefault(Table)?.Find(r => r.GetValueOrDefault("Name") == name) is { } row)
            {
                E2kText.TryNumber(row.GetValueOrDefault("RatioX"), out rx);
                E2kText.TryNumber(row.GetValueOrDefault("RatioY"), out ry);
            }
            list.Add(new MassSource(name, o.Elements, o.Added, o.Loads ? LoadsOf(name) : [], o.Lateral, o.Vertical, o.Lump, o.Move, rx, ry) { IsDefault = name == chosen });
        }
        return list;
    }

    private static bool Yes(string v) => v.Equals("Yes", StringComparison.OrdinalIgnoreCase) || v == "1" || v.Equals("True", StringComparison.OrdinalIgnoreCase);

    private static string YesNo(bool v) => E2kText.Quote(v ? "Yes" : "No");

    /// <summary>Writes this as the model's only mass source.</summary>
    public void WriteTo(StructuralModel m) => WriteAll(m, [this with { IsDefault = true }]);

    /// <summary>Writes the model's mass sources, each with its loads, in this order; the one marked default is the
    /// default (the first when none is).</summary>
    public static void WriteAll(StructuralModel m, IReadOnlyList<MassSource> sources)
    {
        if (sources.Count == 0) throw new ArgumentException("A model keeps one mass source at least.");
        var chosen = sources.FirstOrDefault(s => s.IsDefault) ?? sources[0];
        var lines = new List<string>();
        foreach (var s in sources)
        {
            // As ETABS 23.2 writes it (tonight's E1-E5, 2026-12-14): the move ratios right after INCLUDEMOVE, and ISDEFAULT on
            // the default one only.
            var words = new List<string> { "MASSSOURCE", E2kText.Quote(s.Name), "INCLUDEELEMENTS", YesNo(s.Elements), "INCLUDEADDEDMASS", YesNo(s.AddedMass), "INCLUDELOADS", YesNo(s.Loads.Count > 0), "INCLUDEMOVE", YesNo(s.Move) };
            if (s.Move) words.AddRange(["MOVERATIOX", E2kText.Number(s.MoveX), "MOVERATIOY", E2kText.Number(s.MoveY)]);
            words.AddRange(["INCLUDELATERALMASS", YesNo(s.Lateral), "INCLUDEVERTICALMASS", YesNo(s.Vertical), "LUMPATSTORIES", YesNo(s.Lump)]);
            if (ReferenceEquals(s, chosen)) words.AddRange(["ISDEFAULT", YesNo(true)]);
            lines.Add(E2kText.Line(words));
            foreach (var (pattern, factor) in s.Loads)
                lines.Add(E2kText.Line(["MASSSOURCELOAD", E2kText.Quote(s.Name), E2kText.Quote(pattern), E2kText.Number(factor)]));
        }
        var section = m.Passthrough.Find(s => s.Heading == Heading);
        if (section is null) m.Passthrough.Add(new RawSection { Heading = Heading, After = "ANALYSIS OPTIONS", Lines = lines });
        else section.Lines = lines;
        if (!m.Passthrough.Exists(s => s.Heading == "ANALYSIS OPTIONS") && section is null) m.Passthrough[^1].After = "SHELL OBJECT LOADS";
        // The move ratios, by ETABS's table and field names (put into ETABS through that table).
        m.DefinitionTables?.Remove(Table);
        var moved = sources.Where(s => s.Move).SelectMany(s =>
            // One row per load pattern, as the program's table has them, so putting it back loses none.
            (s.Loads.Count > 0 ? s.Loads.Select(l => l.Pattern) : new[] { "" }).Select(p => new Dictionary<string, string>
                { ["Name"] = s.Name, ["LoadPattern"] = p, ["MoveMass"] = "Yes", ["RatioX"] = E2kText.Number(s.MoveX), ["RatioY"] = E2kText.Number(s.MoveY) })).ToList();
        if (moved.Count > 0)
        {
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            m.DefinitionTables[Table] = moved;
        }
        if (m.DefinitionTables is { Count: 0 }) m.DefinitionTables = null;
    }
}
