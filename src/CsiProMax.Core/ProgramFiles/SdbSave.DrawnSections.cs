using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class SdbSave
{
    const string DrawnColumn = "SdLines", FrameGeneral = "FRAME SECTION PROPERTIES 01 - GENERAL";

    /// <summary>Drawn sections (Section Designer) into the frame section table's rows, in a column of the Engine's own that holds their shapes, so the plan sees one
    /// added, changed or taken off and the proof reads its shapes back. Until 2026-12-24 one the Engine made was left out of the .sdb with no word. A new or changed one's
    /// values are worked out as SAP2000 does; the others keep the file's. What is not written is said in the answer.</summary>
    /// <param name="opened">The tables of the file as it was, their own column filled; null for the file itself.</param>
    static List<(string What, Action<SdbEdits>? Step, string? Refusal)> DrawnRows(StructuralModel m, Dictionary<string, List<Dictionary<string, string>>> tables, Dictionary<string, List<Dictionary<string, string>>>? opened)
    {
        var refused = new List<(string, Action<SdbEdits>?, string?)>();
        var drawn = m.FrameSections.Where(s => s.Shape == "SD Section").ToDictionary(s => s.Name, StringComparer.Ordinal);
        if (!tables.TryGetValue(FrameGeneral, out var rows)) { if (drawn.Count == 0) return refused; tables[FrameGeneral] = rows = []; }
        // The file's own row of one that is gone, or has another shape now.
        rows.RemoveAll(r => S(r, "Shape") == "SD Section" && !drawn.ContainsKey(S(r, "SectionName")) && m.FrameSections.Find(s => s.Name == S(r, "SectionName"))?.Shape is not "General");
        var had = (opened?.GetValueOrDefault(FrameGeneral) ?? []).Where(r => r.ContainsKey(DrawnColumn)).GroupBy(r => S(r, "SectionName")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var (name, section) in drawn)
        {
            var lines = SectionDesigner.Lines(m, name);
            var row = rows.Find(r => S(r, "SectionName") == name);
            // With no shapes given it is as the file has it, or there is nothing to draw.
            if (lines.Count == 0)
            {
                if (row is null) refused.Add(No(name, "it has no shapes"));
                else if (had.GetValueOrDefault(name) is { } asRead) row[DrawnColumn] = S(asRead, DrawnColumn);
                continue;
            }
            if (SdShapes.Read(lines.Skip(1).ToList(), out var why, true) is not { } read) { refused.Add(No(name, why)); continue; }
            var shapes = SdShapes.InSap2000(read);
            var header = lines[0];
            string Word(string key) => E2kText.Value(header, key) is { } v ? E2kText.Unquote(v) : "";
            var design = Word("DESIGNTYPE").ToUpperInvariant() switch { "STEEL" => "STEEL", "CONCRETE" => "CONCRETE", _ => "OTHER" };
            var angle = E2kText.TryNumber(E2kText.Value(header, "ANGLE"), out var a) ? a : 90;
            var text = string.Join("\n", new List<List<string>> { new(["DESIGNTYPE", E2kText.Quote(design), .. (design == "CONCRETE" ? new[] { "DESIGNCHECK", E2kText.Quote(Word("DESIGNCHECK").Equals("DESIGN", StringComparison.OrdinalIgnoreCase) ? "DESIGN" : "CHECK") } : []), "ANGLE", E2kText.Number(angle)]) }.Concat(SdShapes.Lines(shapes)).Select(l => string.Join(" ", l)));
            var before = had.GetValueOrDefault(name);
            if (row is not null && (opened is null || before is not null && S(before, DrawnColumn) == text && S(before, "Material") == section.Material)) { row[DrawnColumn] = text; continue; }
            var fresh = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["SectionName"] = name, ["Material"] = section.Material, ["Shape"] = "SD Section" };
            try { foreach (var (k, v) in SdbEdits.Worked(new(shapes, section.Material, 0, angle), Modulus, Strength).Row) fresh[k] = N(v); }
            catch (InvalidDataException e) { refused.Add(No(name, e.Message)); continue; }
            foreach (var k in new[] { "EccV2", "EccV3", "Cw" }) fresh[k] = "0";
            fresh["Color"] = PropertyDefs.FrameExtras(section).GetValueOrDefault("Color") is { Length: > 0 } own ? own : row is not null && S(row, "Color").Length > 0 ? S(row, "Color") : "Yellow";
            fresh["FromFile"] = "No";
            var mods = PropertyDefs.Modifiers(section.Lines, PropertyDefs.FrameModifiers);
            foreach (var k in new[] { "AMod", "A2Mod", "A3Mod", "JMod", "I2Mod", "I3Mod", "MMod", "WMod" }) fresh[k] = N(mods[k.ToUpperInvariant()]);
            if (row is not null && S(row, "Notes").Length > 0) fresh["Notes"] = S(row, "Notes");
            fresh[DrawnColumn] = text;
            if (row is null) rows.Add(fresh); else rows[rows.IndexOf(row)] = fresh;
        }
        return refused;

        static (string, Action<SdbEdits>?, string?) No(string name, string why) => ($"drawn section {name}", null, $"drawn section {name} (Section Designer): {why}");
        Dictionary<string, string> Of(string table, string material) => (tables.GetValueOrDefault(table) ?? []).Find(r => S(r, "Material") == material) ?? throw new InvalidDataException($"there is no material {material}");
        double Modulus(string material, string which)
        {
            var r = Of("MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES", material);
            return (which == "G" ? D(r, "E1") / (2 * (1 + D(r, "U12"))) : D(r, "E1")) is > 0 and var v ? v : throw new InvalidDataException($"material {material} has no {which}");
        }
        double Strength(string material)
        {
            foreach (var (table, key) in new[] { ("MATERIAL PROPERTIES 03A - STEEL DATA", "Fy"), ("MATERIAL PROPERTIES 03B - CONCRETE DATA", "Fc"), ("MATERIAL PROPERTIES 03C - ALUMINUM DATA", "Fty"), ("MATERIAL PROPERTIES 03D - COLD FORMED DATA", "Fy"), ("MATERIAL PROPERTIES 03E - REBAR DATA", "Fy"), ("MATERIAL PROPERTIES 03F - TENDON DATA", "Fy") })
                if ((tables.GetValueOrDefault(table) ?? []).Find(r => S(r, "Material") == material) is { } own && D(own, key) > 0) return D(own, key);
            return 1;
        }
    }

    /// <summary>The section a row of <see cref="DrawnRows"/> says.</summary>
    static SdbEdits.Drawn DrawnOf(Dictionary<string, string> row)
    {
        var lines = S(row, DrawnColumn).Split('\n').Select(E2kText.Tokenize).ToList();
        var shapes = SdShapes.Read(lines.Skip(1).ToList(), out var why, true) ?? throw new InvalidDataException($"drawn section {S(row, "SectionName")}: {why}");
        return new(shapes, S(row, "Material"), E2kText.Unquote(E2kText.Value(lines[0], "DESIGNTYPE") ?? "") switch { "STEEL" => 1, "CONCRETE" => 2, _ => 0 }, E2kText.TryNumber(E2kText.Value(lines[0], "ANGLE"), out var angle) ? angle : 90, E2kText.Unquote(E2kText.Value(lines[0], "DESIGNCHECK") ?? "") == "DESIGN");
    }
}
