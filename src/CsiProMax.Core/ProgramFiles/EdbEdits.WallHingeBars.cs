using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Assign > Shell > Reinforcement for Wall Hinge, as ETABS 23.2's own saves keep it (WH0 to WH4 of wall-hinge-bars, Ahmed's PC
/// 2027-01-02). S_WallHingeReinforcement: 0 never set, 1 From Current Design, 2 Uniform Rebar Ratio, 3 Specified Rebar Layout, then the vertical and
/// horizontal ratios and their materials by place. A layout stands in WallLegArray (1, its two materials) and WallLegMaterialArray (the number of
/// legs, three zones of flexure and of shear), one WallLegGeometryArray a leg: its line, thickness and end zones, a S_RebarLayerNew for each
/// zone (kind 1 flexure or 2 shear, zone 1 to 3, bar by place, number, cover to its centre, area, spacing, confined), and the additional bars.
/// </summary>
public sealed partial class EdbEdits
{
    static readonly string[] WallZones = ["S", "C", "E"];

    /// <summary>The legs of a wall's Specified Rebar Layout; none without one.</summary>
    static List<Value> LegsOf(Value shell) => shell.Field("LegMaterials")?.Items?.Find(v => v.Kind == Kind.Present)?.Items?.Find(v => v.Name == "Legs")?.Items ?? [];

    /// <summary>A wall's hinge reinforcement as the row of ETABS's table; null for From Current Design, which ETABS gives no row.</summary>
    internal static Dictionary<string, string>? WallHingeBarsOf(Value shell, Func<long, string> material, Func<long, string> bar)
    {
        if (shell.Field("WallReinforcement") is not { Class: "S_WallHingeReinforcement", Items: { Count: 5 } r } || r[0].Number is not (2 or 3)) return null;
        static string N(double v) => E2kText.Number(v);
        if (r[0].Number == 2)
            return new() { ["ReinfOption"] = WallHingeBars.Uniform, ["VertRebar"] = N(r[1].Double), ["VertRebarMat"] = material(r[3].Number), ["HorizRebar"] = N(r[2].Double), ["HorizRebarMat"] = material(r[4].Number) };
        if (shell.Field("Legs")?.Items is not { Count: 4 } legs || LegsOf(shell) is not [{ Items: { Count: 12 } g }]) return null;
        var row = new Dictionary<string, string> { ["ReinfOption"] = WallHingeBars.Layout, ["WallDesignType"] = "Pier", ["RebarMatFlex"] = material(legs[2].Number), ["RebarMatShear"] = material(legs[3].Number) };
        if (g[8].Items is not { Count: 3 } flexure || g[9].Items is not { Count: 3 } shear || flexure.Concat(shear).Any(l => l.Items is not { Count: 10 })) return null;
        // A spandrel (the last number 2, WH5): its top bars in the first zone, its bottom ones in the third, each with its own cover.
        if (shell.Field("LegMaterials")!.Items![^1].Number == 2)
        {
            var (top, bottom, ties) = (flexure[0].Items!, flexure[2].Items!, shear[0].Items!);
            (row["WallDesignType"], row["ShearBarSizeSpand"], row["ShearBarSpacingSpand"]) = ("Spandrel", bar(ties[4].Number), N(ties[8].Double));
            foreach (var (z, l) in new[] { ("T", top), ("B", bottom) })
                (row["FlexBarSize" + z], row["FlexNumBars" + z], row["CoverToCenter" + z]) = (bar(l[4].Number), l[5].Number.ToString(CultureInfo.InvariantCulture), N(l[6].Double));
            return row;
        }
        // The cover stands with the first shear bars, which lie outermost (45 in WH2; the others kept the 40 of before).
        (row["ClearCover"], row["StartZoneSize"], row["EndZoneSize"]) = (N(shear[0].Items![6].Double), N(g[6].Double), N(g[7].Double));
        for (var k = 0; k < 3; k++)
        {
            var (f, s, z) = (flexure[k].Items!, shear[k].Items!, WallZones[k]);
            row["FlexBarSize" + z] = bar(f[4].Number);
            if (k == 1) row["FlexBarSpacingC"] = N(f[8].Double); else row["FlexNumBars" + z] = f[5].Number.ToString(CultureInfo.InvariantCulture);
            (row["ShearBarSize" + z], row["ShearBarSpacing" + z], row["ShearRebarConfined" + z]) = (bar(s[4].Number), N(s[8].Double), s[9].Number == 1 ? "Yes" : "No");
        }
        if (g[11].Items is { Count: > 0 } more) row[WallHingeBars.Added] = WallHingeBars.Join(more.Select(b => (material(b.Items![1].Number), b.Items[2].Double, b.Items[3].Double)));
        return row;
    }

    /// <summary>Gives a wall the reinforcement of its hinges: the row as <see cref="EdbModel.MeaningOf(Assign, string)"/> has it, empty for From Current Design.</summary>
    public void SetWallHingeBars(string area, IReadOnlyDictionary<string, string> row)
    {
        var shell = FindArea(area);
        if (shell.Field("WallReinforcement") is not { Class: "S_WallHingeReinforcement", Items: { Count: 5 } r } || shell.Field("Legs") is not { Class: "WallLegArray", Items: { Count: 4 } legs }
            || shell.Field("LegMaterials") is not { Class: "WallLegMaterialArray" } old) throw NoTemplate("a wall's hinge reinforcement");
        string S(string k) => row.GetValueOrDefault(k) ?? "";
        double D(string k) => E2kText.TryNumber(S(k), out var v) ? v : 0;
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? [];
        int Place(string name) => materials.FindIndex(m => m.Field("Name")?.Text == name && m.Field("Type")?.Number == RebarType) + 1 is > 0 and var at ? at : throw Refused($"the reinforcement of wall {area}: {(name.Length == 0 ? "no material given" : $"{name} is no rebar material of the model")}");
        var option = S("ReinfOption");
        // Each option starts from the form's own values, as ETABS wrote them back (WH2 and WH4 after WH1).
        var first = materials.FindIndex(m => m.Field("Type")?.Number == RebarType) + 1;
        if (option != WallHingeBars.Uniform && r[0].Number == 2) { SetDouble(r[1], 0.0025); SetDouble(r[2], 0.0025); (r[3].Number, r[4].Number) = (first, first); }
        r[0].Number = option == WallHingeBars.Uniform ? 2 : option == WallHingeBars.Layout ? 3 : 1;
        if (option != WallHingeBars.Layout && legs[0].Number == 1)
        {
            (legs[0].Number, legs[2].Number, legs[3].Number) = (0, first, first);
            shell.Items![shell.Items.IndexOf(old)] = Named(NoLegs(), old.Name);
        }
        if (option == WallHingeBars.Uniform)
        {
            SetDouble(r[1], D("VertRebar")); SetDouble(r[2], D("HorizRebar"));
            (r[3].Number, r[4].Number) = (Place(S("VertRebarMat")), Place(S("HorizRebarMat")));
        }
        if (option == WallHingeBars.Layout)
        {
            var spandrel = S("WallDesignType") == "Spandrel";
            var mm = 1 / MillimetresPerUnit();
            var bars = Model.Section(PropertiesSection).Field("Rebars")?.Items ?? throw NoTemplate("the rebar size list");
            (int At, double Area, double Diameter) Bar(string k)
            {
                var at = bars.FindIndex(b => b.Field("Name")?.Text == S(k));
                return at < 0 ? throw Refused($"the reinforcement of wall {area}: there is no rebar size '{S(k)}'") : (at + 1, bars[at].Field("Area")!.Double, bars[at].Field("Diameter")!.Double);
            }
            var flexBars = WallZones.Select(z => Bar(spandrel ? z switch { "S" => "FlexBarSizeT", "E" => "FlexBarSizeB", _ => "ShearBarSizeSpand" } : "FlexBarSize" + z)).ToArray();
            var shearBars = WallZones.Select(z => Bar(spandrel ? "ShearBarSizeSpand" : "ShearBarSize" + z)).ToArray();
            var edge = shell.Items![SCurves].Items is { Count: > 2 } edges && edges[0].Items is { Count: > 5 } e ? e : throw NoTemplate("a wall's edges");
            double[] line = [edge[4].Items![0].Double, edge[5].Items![0].Double, edge[4].Items![1].Double, edge[5].Items![1].Double];
            var length = Math.Sqrt(Math.Pow(line[2] - line[0], 2) + Math.Pow(line[3] - line[1], 2));
            var (start, end, cover) = (D("StartZoneSize"), D("EndZoneSize"), D("ClearCover"));
            if (spandrel) (start, end) = (length / 5, length / 5); // the zones the form starts with (WH5)
            if (start + end > length + 1e-6) throw Refused($"the reinforcement of wall {area}: its two end zones, {E2kText.Number(start)} and {E2kText.Number(end)}, are longer than the wall, {E2kText.Number(length)}");
            var property = (Model.Section(PropertiesSection).Field("Shells")?.Items ?? []).ElementAtOrDefault((int)shell.Items[SProperty].Number - 1);
            var thickness = property is null ? 0 : property.Items![4].Number == 3 ? property.Items[WallThickness].Double : property.Field("SlabThickness")!.Double;
            var leg = Blank("WallLegGeometryArray", 2);
            var g = leg.Items!;
            SetText(g[0], "Leg1");
            foreach (var (at, v) in new[] { line[0], line[1], line[2], line[3], thickness, start, end }.Select((v, i) => (i + 1, v))) SetDouble(g[at], v);
            Value Layer(int kind, int zone, (int At, double Area, double Diameter) bar, int number, double centre, double spacing, bool confined)
            {
                var layer = Blank("S_RebarLayerNew", 2);
                var i = layer.Items!;
                (i[0].Number, i[1].Number, i[2].Number, i[3].Number, i[4].Number, i[5].Number, i[9].Number) = (1, kind, zone, 1, bar.At, number, confined ? 1 : 0);
                SetDouble(i[6], centre); SetDouble(i[7], bar.Area); SetDouble(i[8], spacing);
                return layer;
            }
            g[8].Items = [.. WallZones.Select((z, k) =>
            {
                var centre = spandrel ? k == 0 ? D("CoverToCenterT") : k == 2 ? D("CoverToCenterB") : 66.5 * mm : cover + shearBars[k].Diameter + flexBars[k].Diameter / 2;
                var (zone, spacing) = (k == 0 ? start : end, k == 1 ? spandrel ? 300 * mm : D("FlexBarSpacingC") : 0);
                var number = k == 1 ? spacing > 0 ? (int)Math.Ceiling((length - start - end) / spacing - 1e-6) : 0 : (int)D("FlexNumBars" + (!spandrel ? z : k == 0 ? "T" : "B"));
                // The spacing in an end zone is worked out, never given: what is left beside the cover, squared, over the zone (WH2 and WH5, to the last digit).
                if (k != 1) spacing = number > 1 && zone > 0 ? (zone - centre) * (zone - centre) / zone / (number - 1) : 0;
                return Layer(1, k + 1, flexBars[k], number, centre, spacing, false);
            })];
            // A spandrel's ties: the top and bottom ones inside their bars' cover by the tie and one and a half bar, the spacing given for the first zone and the
            // form's own 300 and 150 mm for the others (WH5).
            if (spandrel)
                g[9].Items = [.. WallZones.Select((_, k) => Layer(2, k + 1, shearBars[k], 3, k == 1 ? 40 * mm : D(k == 0 ? "CoverToCenterT" : "CoverToCenterB") - shearBars[k].Diameter - 1.5 * flexBars[k].Diameter,
                    k == 0 ? D("ShearBarSpacingSpand") : k == 1 ? 300 * mm : 150 * mm, k != 1))];
            else g[9].Items = [.. WallZones.Select((z, k) => Layer(2, k + 1, shearBars[k], 3, cover, D("ShearBarSpacing" + z), S("ShearRebarConfined" + z) == "Yes"))];
            var added = spandrel ? [] : WallHingeBars.Split(S(WallHingeBars.Added)).ToList();
            g[10].Number = added.Count;
            g[11].Items = added.Count == 0 ? null : [.. added.Select(b =>
            {
                var one = Blank("S_RebarOneLayer", 1);
                (one.Items![0].Number, one.Items[1].Number) = (1, b.Material.Length == 0 ? 0 : Place(b.Material));
                SetDouble(one.Items[2], b.Distance); SetDouble(one.Items[3], b.Area);
                return one;
            })];
            (legs[0].Number, legs[1].Number, legs[2].Number, legs[3].Number) = (1, 0, Place(S("RebarMatFlex")), Place(S("RebarMatShear")));
            var made = NoLegs();
            (made.Items![3].Number, made.Items[4].Number, made.Items[5].Number) = (1, 3, 3);
            made.Items[^1].Number = spandrel ? 2 : 1;
            PutLegs(made, [leg]);
            shell.Items[shell.Items.IndexOf(shell.Field("LegMaterials")!)] = Named(made, old.Name);
        }
        Changed();

        Value NoLegs() { var v = Blank("WallLegMaterialArray", 1); v.Items![^1].Number = 1; return v; }
    }

    /// <summary>Puts the legs in their record: the byte before them 1, the list in place of the bytes an empty one has.</summary>
    void PutLegs(Value record, List<Value> legs)
    {
        // Read back from its own bytes, so the record has the same shape as one of a file.
        var i = record.Items!;
        var at = i.FindIndex(v => v.Kind == Kind.Present);
        if (at < 0) throw NoTemplate("the legs of a wall hinge's reinforcement");
        i[at].Number = 1;
        i[at].Items = [new Value { Kind = Kind.ListNoFlag, Name = "Legs", Items = legs }];
        i.RemoveAll(v => v.Kind == Kind.Otherwise);
    }

    /// <summary>The places of a wall's hinge reinforcement that name a material, where the wall has any of the user's.</summary>
    static IEnumerable<Value> WallHingeMaterials(Value shell) =>
        shell.Field("WallReinforcement")?.Items is not { Count: 5 } r ? [] :
        [.. r[0].Number == 2 ? r.Skip(3) : [], .. r[0].Number == 3 && shell.Field("Legs")?.Items is { Count: 4 } legs ? legs.Skip(2) : [],
            .. LegsOf(shell).SelectMany(l => l.Items is { Count: 12 } g ? g[11].Items ?? [] : []).Select(b => b.Items![1])];

    /// <summary>The places that name a rebar size in a wall's Specified Rebar Layout.</summary>
    static IEnumerable<Value> WallHingeBarSizes(Value shell) =>
        LegsOf(shell).SelectMany(l => l.Items is { Count: 12 } g ? (g[8].Items ?? []).Concat(g[9].Items ?? []) : []).Select(b => b.Items![4]);
}
