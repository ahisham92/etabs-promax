using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>A concrete section's rebar written as the Engine has it (every-button test on Ahmed's run copy,
/// 2026-12-05: add_section's column bars, define_frame_rebar's cover). The fields are the ones the reader takes the
/// CONCRETESECTION words from (EdbModel.ConcreteSections); the save's read back proves each one.</summary>
public sealed partial class EdbEdits
{
    public void SetConcreteRebar(string name, IReadOnlyDictionary<string, string> words)
    {
        var s = FrameSectionRecord(name);
        var c = s.Field("Concrete") is { Class: "ConcreteProperties", Format: 6 } own ? own.Items! : throw NoTemplate($"the rebar of frame section {name}");
        var materials = Model.Section(PropertiesSection).Field("Materials")!.Items!;
        int Index(string material) => materials.FindIndex(x => x.Field("Name")?.Text == material) is var i and >= 0 ? i + 1 : throw new InvalidDataException($"The model has no material {material}.");
        double Num(string key) => double.Parse(words[key], NumberStyles.Float, CultureInfo.InvariantCulture);
        long Whole(string key) => long.Parse(words[key], NumberStyles.Integer, CultureInfo.InvariantCulture);
        var column = words.GetValueOrDefault("TYPE") == "Column";
        var switched = column != (c[3].Number == 1);
        string Drawn() => string.Join("|", new[] { 10, 12, 13, 14, 15, 20, 22 }.Where(k => k < c.Count).Select(k => c[k].Number + ":" + Convert.ToHexString(c[k].Bytes)));
        var (drawn, bar) = (Drawn(), c.Count > 21 ? Convert.ToHexString(c[20].Bytes) : "");
        foreach (var (key, value) in words)
        {
            switch (key)
            {
                case "TYPE": break;
                // Ties or spiral beside the bar layout, as the program's own API numbers them (1, 2); every column seen has ties.
                case "TRANSREINF" when column && value is "TIES" or "SPIRAL": c[11].Number = value == "SPIRAL" ? 2 : 1; break;
                case "LONGBARMATERIAL": c[1].Number = Index(value); break;
                case "CONFINEBARMATERIAL": c[2].Number = Index(value); break;
                case "COVERTOP" when !column: SetDouble(c[4], Num(key)); break;
                case "COVERBOTTOM" when !column: SetDouble(c[5], Num(key)); break;
                case "ATI" when !column: SetDouble(c[6], Num(key)); break;
                case "ABI" when !column: SetDouble(c[7], Num(key)); break;
                case "ATJ" when !column: SetDouble(c[8], Num(key)); break;
                case "ABJ" when !column: SetDouble(c[9], Num(key)); break;
                case "COVER" when column: SetDouble(c[12], Num(key)); break;
                case "LONGBARAREA" when column: SetDouble(c[20], Num(key)); break;
                case "CONFINEBARAREA" when column: SetDouble(c[22], Num(key)); break;
                case "CONFINEBARSPACING" when column: SetDouble(c[23], Num(key)); break;
                // The legs in direction 2 come first in the record, as the bars do (seven sections of ETABS's own .EDB beside its .e2k; the other way round until 2026-12-31).
                case "NUMCONFINEBARS3" when column: c[25].Number = Whole(key); break;
                case "NUMCONFINEBARS2" when column: c[24].Number = Whole(key); break;
                case "DESIGNCHECK" when column && value is "DESIGN" or "CHECK": c[16].Number = value == "DESIGN" ? 1 : 0; break;
                case "PATTERN" when column:
                    var p = value.Split('-');
                    // The bar layout's kind is the value before the ties': 1 in rows, 2 round a ring, as every rectangle and circle
                    // of the files seen has them (2026-12-24). So a rectangle takes a ring too (Ahmed: find how it is done).
                    if (p is ["C", var n] && long.TryParse(n, out var bars) && bars >= 3) { c[13].Number = bars; c[10].Number = 2; }
                    else if (p is ["R", var n3, var n2] && long.TryParse(n3, out var b3) && long.TryParse(n2, out var b2))
                    {
                        (c[15].Number, c[14].Number) = (b3, b2);
                        if (s.Field("Shape")!.Number != 9) c[10].Number = 1;
                    }
                    else throw Refused($"bar pattern {value}");
                    break;
                default:
                    // Read back would show anything else; a word the reader never writes is refused here by name.
                    if (key is "DESIGNCHECK" or "TRANSREINF") throw Refused($"{key} {value} on section {name}");
                    break;
            }
        }
        // The text has one bar area for the column: its corner bars, which were the same bar, stay the same.
        if (column && c.Count > 21 && Convert.ToHexString(c[21].Bytes) == bar && Convert.ToHexString(c[20].Bytes) != bar) SetDouble(c[21], Num("LONGBARAREA"));
        if (switched) SetSafeSectionType(s, c, column); // SAFE's Section Type; ETABS's file refuses it
        if (column && (switched || Drawn() != drawn))
        {
            // The bar sizes by name are the ones of these areas, where the model has them (every column section of the programs' own
            // files, 2026-12-23); an area no size has leaves the name as it was.
            var sizes = Model.Section(PropertiesSection).Field("Rebars")?.Items ?? [];
            for (var k = 0; k < 3; k++)
            {
                var area = Safe20Area(c[20 + k]);
                bool Has(Value size) => size.Field("Area") is { } a && Math.Abs(Safe20Area(a) - area) <= 1e-6 * area;
                if (area > 0 && !(c[17 + k].Number is >= 1 and var at && at <= sizes.Count && Has(sizes[(int)at - 1])) && sizes.FindIndex(Has) is >= 0 and var place) c[17 + k].Number = place + 1;
            }
            DrawColumnBars(s);
        }
        if (column && c[10].Number == 2 && s.Field("Shape")!.Number != 9) NotProven($"bars in a ring in section {name}");
        Changed();
    }
}
