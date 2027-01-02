using System.Globalization;
using System.Text.RegularExpressions;
using CsiProMax.Model;
using CsiProMax.S2k;

namespace CsiProMax.ProgramFiles;

/// <summary>A concrete section's rebar changed or given in the Engine (Define > Frame Sections > Modify/Show Rebar), put on
/// SAP2000's own concrete column and beam tables, which the Engine's tables only carry as the file has them. Only what the
/// engineer changed from the model as opened is put in; a bar area becomes the model's bar size of that area. What SAP2000
/// itself does is in DC and DC2 (columns, 2026-12-23), P1 and x017 (beams).</summary>
public static partial class SdbSave
{
    const string ConcreteColumn = "FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN", ConcreteBeam = "FRAME SECTION PROPERTIES 03 - CONCRETE BEAM";

    static readonly string[] SideBars = ["NumBars3Dir", "NumBars2Dir", "NumCBars2", "NumCBars3"];

    /// <summary>A beam's words in the Engine and SAP2000's fields: I is the left end (P1's areas 0.0011 to 0.0014).</summary>
    static readonly (string Word, string Field)[] BeamFields =
        [("LONGBARMATERIAL", "RebarMatL"), ("CONFINEBARMATERIAL", "RebarMatC"), ("COVERTOP", "TopCover"), ("COVERBOTTOM", "BotCover"), ("ATI", "TopLeftArea"), ("ATJ", "TopRghtArea"), ("ABI", "BotLeftArea"), ("ABJ", "BotRghtArea")];

    static readonly string[] RebarShapes = ["Rectangular", "Circle", "Trapezoidal", "Tee"];

    static Dictionary<string, string>? RebarRow(Dictionary<string, List<Dictionary<string, string>>> tables, string table, string section) =>
        tables.GetValueOrDefault(table)?.Find(r => S(r, "SectionName") == section);

    internal static void ConcreteRebar(StructuralModel opened, StructuralModel target, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        var bars = (now.GetValueOrDefault("REBAR SIZES") ?? []).Select(r => (Name: S(r, "RebarID"), Area: Number(S(r, "Area")))).ToList();
        string? SizeOf(string area) => Number(area) is var v && bars.Find(z => Math.Abs(z.Area - v) <= 1e-9 * Math.Max(1, Math.Abs(z.Area))).Name is { Length: > 0 } n ? n : null;
        var shapes = (now.GetValueOrDefault("FRAME SECTION PROPERTIES 01 - GENERAL") ?? []).GroupBy(r => S(r, "SectionName")).ToDictionary(g => g.Key, g => S(g.First(), "Shape"), StringComparer.Ordinal);
        foreach (var fs in target.FrameSections)
        {
            var name = fs.Name;
            if (DefineTables.Rebar(target, name) is not { } b || target.Materials.Find(x => x.Name == fs.Material) is not { IsConcrete: true }) continue;
            var had = opened.FrameSections.Find(x => x.Name == name);
            var (column, beamRow) = (RebarRow(now, ConcreteColumn, name), RebarRow(now, ConcreteBeam, name));
            var shape = shapes.GetValueOrDefault(name) ?? "";
            // A new section has SAP2000's concrete record when it is one of these shapes. One with no row and no record is named (UnwrittenRebar).
            if (had is null ? !RebarShapes.Contains(shape) : column is null && beamRow is null) continue;
            var a = had is null ? [] : DefineTables.Rebar(opened, name) ?? S2kReader.RebarWords((column ?? beamRow)!, column is null, bars.ToDictionary(z => z.Name, z => z.Area, StringComparer.Ordinal));
            var beam = b.GetValueOrDefault("TYPE") == "Beam";
            var row = beam ? beamRow : column;
            var sizes = DefineTables.BarSizes(fs);
            var sizesWere = had is null ? new Dictionary<string, string>() : DefineTables.BarSizes(had);
            bool Changed(string key) => b.ContainsKey(key) && b[key] != a.GetValueOrDefault(key);
            string? Bar(string field) => sizes.GetValueOrDefault(field) is { Length: > 0 } s && s != sizesWere.GetValueOrDefault(field) && bars.Exists(z => z.Name == s) ? s : null;
            if (row is not null && !b.Keys.Any(Changed) && Bar("BarSizeLong") is null && Bar("BarSizeConf") is null) continue;
            var made = row is null;
            if (row is null)
            {
                // SAP2000's own start (DC-C2, DC-T1), then what the Engine gives.
                string L(double metres) => N(target.FromMetres(metres));
                string Size(string usual, double metres2) => bars.Exists(z => z.Name == usual) || bars.Count == 0 ? usual : bars.MinBy(z => Math.Abs(z.Area - metres2 * target.FromMetres(1) * target.FromMetres(1))).Name;
                var steel = target.Materials.Find(x => x.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase))?.Name;
                var other = column ?? beamRow;
                row = new(StringComparer.OrdinalIgnoreCase) { ["SectionName"] = name, ["RebarMatL"] = other is null ? steel ?? "" : S(other, "RebarMatL"), ["RebarMatC"] = other is null ? steel ?? "" : S(other, "RebarMatC") };
                foreach (var (k, v) in beam
                    ? new[] { ("TopCover", L(0.06)), ("BotCover", L(0.06)), ("TopLeftArea", "0"), ("TopRghtArea", "0"), ("BotLeftArea", "0"), ("BotRghtArea", "0") }
                    : [("ReinfConfig", shape == "Circle" ? "Circular" : "Rectangular"), ("LatReinf", "Ties"), ("Cover", L(0.04)), ("BarSizeL", Size("#9", 0.000645)), ("BarSizeC", Size("#4", 0.000129)), ("SpacingC", L(0.15)), ("ReinfType", "Design")]) row[k] = v;
                if (!beam) Arrange(row, shape == "Circle" ? "C-8" : "R-3-3", [], fresh: true);
                foreach (var (t, r) in new[] { (ConcreteColumn, column), (ConcreteBeam, beamRow) }) if (r is not null) now[t].Remove(r);
                (now.TryGetValue(beam ? ConcreteBeam : ConcreteColumn, out var rows) ? rows : now[beam ? ConcreteBeam : ConcreteColumn] = []).Add(row);
            }
            bool Known(string material) => target.Materials.Exists(x => x.Name == material);
            foreach (var key in b.Keys.Where(k => k != "TYPE" && (made || Changed(k))))
            {
                var v = b[key];
                if (beam)
                {
                    if (BeamFields.FirstOrDefault(f => f.Word == key) is not { Field: { } field }) row["Engine " + key] = v;
                    else if (!field.StartsWith("RebarMat", StringComparison.Ordinal) || Known(v)) row[field] = v;
                    continue;
                }
                switch (key)
                {
                    case "COVER": row["Cover"] = v; break;
                    case "CONFINEBARSPACING": row["SpacingC"] = v; break;
                    case "DESIGNCHECK": row["ReinfType"] = v.Equals("DESIGN", StringComparison.OrdinalIgnoreCase) ? "Design" : "Check"; break;
                    case "LONGBARMATERIAL": if (Known(v)) row["RebarMatL"] = v; break;
                    case "CONFINEBARMATERIAL": if (Known(v)) row["RebarMatC"] = v; break;
                    case "LONGBARAREA" or "CONFINEBARAREA":
                        var (size, field, start) = key == "LONGBARAREA" ? (Bar("BarSizeLong"), "BarSizeL", 0.0003142) : (Bar("BarSizeConf"), "BarSizeC", 7.85E-05);
                        if ((size ?? SizeOf(v)) is { } bar) row[field] = bar;
                        // The area every new section of the Engine starts with is no bar the engineer chose: SAP2000's own start stays.
                        // Near enough: in inches the same area comes out a last figure apart, and the column was then left as the one it was copied from (2027-01-02).
                        else if (!made || !(Math.Abs(Number(v) / (target.FromMetres(1) * target.FromMetres(1) * start) - 1) < 1e-6)) row["Engine " + key] = v;
                        break;
                    case "PATTERN" or "TRANSREINF" or "NUMCONFINEBARS3" or "NUMCONFINEBARS2": break; // Arrange
                    default: row["Engine " + key] = v; break; // no SAP2000 field: named by the comparison
                }
            }
            if (beam) continue;
            if (Bar("BarSizeLong") is { } longBar) row["BarSizeL"] = longBar;
            if (Bar("BarSizeConf") is { } tie) row["BarSizeC"] = tie;
            if (made || new[] { "PATTERN", "TRANSREINF", "NUMCONFINEBARS3", "NUMCONFINEBARS2" }.Any(Changed)) Arrange(row, b.GetValueOrDefault("PATTERN"), b, made);
        }
    }

    /// <summary>A column row's bars: along the sides (R-n3-n2) with their tie legs, or in a circle (C-n), which has neither. A
    /// spiral goes with a circle of bars only: SAP2000 gives bars along the sides ties whatever is asked (DC-R4, 2026-12-23).</summary>
    static void Arrange(Dictionary<string, string> row, string? pattern, Dictionary<string, string> words, bool fresh)
    {
        if (pattern is not null && Regex.Match(pattern, @"^C-(\d+)$") is { Success: true } c)
        {
            row["ReinfConfig"] = "Circular"; row["NumBarsCirc"] = c.Groups[1].Value;
            foreach (var side in SideBars) row.Remove(side);
        }
        else if (pattern is not null && Regex.Match(pattern, @"^R-(\d+)-(\d+)$") is { Success: true } r)
        {
            row["ReinfConfig"] = "Rectangular"; row.Remove("NumBarsCirc");
            (row["NumBars3Dir"], row["NumBars2Dir"]) = (r.Groups[1].Value, r.Groups[2].Value);
        }
        var circular = S(row, "ReinfConfig") == "Circular";
        if (!circular)
            foreach (var (word, field) in new[] { ("NUMCONFINEBARS3", "NumCBars3"), ("NUMCONFINEBARS2", "NumCBars2") })
                if (words.GetValueOrDefault(word) is { Length: > 0 } legs) row[field] = legs; else row.TryAdd(field, "3");
        if (words.GetValueOrDefault("TRANSREINF") is { } ties) row["LatReinf"] = circular && ties.Equals("SPIRAL", StringComparison.OrdinalIgnoreCase) ? "Spiral" : "Ties";
        if (!circular) row["LatReinf"] = "Ties";
    }

    static double Number(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.NaN;

    static void ColumnRebarStep(string name, Dictionary<string, string> r, Action<string, Action<SdbEdits>> todo)
    {
        var (ml, mc, cover, size, tie, spacing, design) = (S(r, "RebarMatL"), S(r, "RebarMatC"), D(r, "Cover"), S(r, "BarSizeL"), S(r, "BarSizeC"), D(r, "SpacingC"), S(r, "ReinfType").Equals("Design", StringComparison.OrdinalIgnoreCase));
        if (S(r, "ReinfConfig").Equals("Circular", StringComparison.OrdinalIgnoreCase))
        {
            var (n, spiral) = ((long)D(r, "NumBarsCirc"), S(r, "LatReinf").Equals("Spiral", StringComparison.OrdinalIgnoreCase));
            todo($"section {name}: column rebar cover {N(cover)}, {n} {size} in a circle, {tie} {(spiral ? "spiral" : "ties")} at {N(spacing)}", e => e.SetCircularColumnRebar(name, ml, mc, cover, n, size, tie, spacing, design, spiral));
            return;
        }
        var (b3, b2, l2, l3) = ((long)D(r, "NumBars3Dir"), (long)D(r, "NumBars2Dir"), (long)D(r, "NumCBars2"), (long)D(r, "NumCBars3"));
        todo($"section {name}: column rebar cover {N(cover)}, {b3} x {b2} {size}, {tie} ties at {N(spacing)}", e => e.SetColumnRebar(name, ml, mc, cover, b3, b2, size, tie, spacing, l2, l3, design));
    }

    static void BeamRebarStep(string name, Dictionary<string, string> r, Action<string, Action<SdbEdits>> todo)
    {
        var (ml, mc, top, bottom) = (S(r, "RebarMatL"), S(r, "RebarMatC"), D(r, "TopCover"), D(r, "BotCover"));
        var areas = (D(r, "TopLeftArea"), D(r, "BotLeftArea"), D(r, "TopRghtArea"), D(r, "BotRghtArea"));
        todo($"section {name}: beam rebar, covers {N(top)} and {N(bottom)}, areas {N(areas.Item1)} {N(areas.Item3)} top, {N(areas.Item2)} {N(areas.Item4)} bottom", e => e.SetBeamRebar(name, ml, mc, top, bottom, areas));
    }

    /// <summary>A concrete section's rebar the Engine changed that SAP2000 keeps no concrete record for (a box, a pipe, a shape
    /// the Engine hands over as General: its own SetRebarColumn refuses them, DC-B1 and DC-P1), named instead of lost:
    /// define_frame_rebar on Model-B's B1200X800PT changed the Engine's model and the save said the file "already holds the
    /// model" (silent drop, SAP2000 every-command rerun 2026-12-14; Ahmed: a change is written or refused by name).</summary>
    public static List<string> UnwrittenRebar(StructuralModel opened, StructuralModel target, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        var list = new List<string>();
        foreach (var fs in target.FrameSections)
        {
            if (DefineTables.Rebar(target, fs.Name) is not { } b || target.Materials.Find(x => x.Name == fs.Material) is not { IsConcrete: true }) continue;
            if (RebarRow(now, ConcreteColumn, fs.Name) is not null || RebarRow(now, ConcreteBeam, fs.Name) is not null) continue;
            var a = DefineTables.Rebar(opened, fs.Name);
            var changed = b.Keys.Where(k => b[k] != a?.GetValueOrDefault(k)).ToList();
            if (changed.Count == 0) continue;
            list.Add($"the rebar of frame section {fs.Name} ({string.Join(", ", changed.Select(k => k + " " + b[k]))}) is not written into the .SDB: " +
                "SAP2000 keeps no concrete reinforcement for this section (it does for a concrete rectangle, circle, trapezoid or tee)");
        }
        return list;
    }
}
