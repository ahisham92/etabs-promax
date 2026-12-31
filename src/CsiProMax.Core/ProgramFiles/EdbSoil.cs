using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// ETABS's soil profiles and isolated column footings (Define > Spring Properties) in the .EDB, and the point springs made of
/// them, as ETABS 23.2 saved S1, T1 to T5 and U1 to U5 (Ahmed's PC, 2026-12-31). Two lists of section 2 after the panel zones;
/// a spring names its profile and footing by their places from 1. The Engine keeps them as rows of the program's own tables.
/// </summary>
public static class EdbSoil
{
    const string Reduction = "Shear Modulus Reduction Factor", Damping = "Hysteretic Damping Ratio", LayerColour = "Layer Color", Option = "Stiffness Option";
    internal const string Profiles = "SoilProfiles", Footings = "ColumnFootings";

    /// <summary>The numbers of a layer and of a footing: the record's field and the row's.</summary>
    static readonly (string At, string Field)[] LayerNumbers = [("Top", "Elevation of Top of Layer"), ("UnitWeight", "Unit Weight"), ("ShearModulus", "Shear Modulus"), ("Poisson", "Poissons Ratio"), ("Cohesion", "Cohesion"), ("Friction", "Friction Angle"), ("Velocity", "Shear Wave Velocity")],
        FootingNumbers = [("Length", "Length"), ("Width", "Width"), ("Thickness", "Thickness")];

    /// <summary>The fields of a point spring's row that say it is made of a profile and a footing.</summary>
    internal static readonly string[] SpringFields = [Option, SoilText.SoilOption, SoilText.Footing, SoilText.Period];
    internal static bool OfSoil(IReadOnlyDictionary<string, string>? spring) => spring?.GetValueOrDefault(Option) == SoilText.SoilOption;

    static List<Value> List(ProgramModel file, string name) => file.Section(2).Field(name)?.Items ?? [];
    static string Name(Value v) => v.Field("Name")?.Text ?? "";

    /// <summary>What the file holds, as rows of the two tables; an empty list for one it has none of.</summary>
    public static (List<Dictionary<string, string>> Soils, List<Dictionary<string, string>> Footings) Rows(ProgramModel file)
    {
        var (soils, footings) = (new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>());
        if (!file.File.Program.StartsWith("ETABS", StringComparison.Ordinal)) return (soils, footings); // ETABS itself
        static string N(Value v, string field) => E2kText.Number(v.Field(field)!.Double);
        static void Notes(Value v, Dictionary<string, string> row) { if (v.Items![2].Text is { Length: > 0 } t && t != "~NothingString~") row["Notes"] = t; }
        foreach (var p in List(file, Profiles))
        {
            var first = true;
            foreach (var l in p.Field("Layers")?.Items ?? [])
            {
                var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = Name(p), [SoilText.LayerName] = Name(l) };
                foreach (var (at, field) in LayerNumbers) row[field] = N(l, at);
                row[LayerColour] = EdbSafeValues.ColourWord((int)l.Field("Color")!.Number);
                if (first) { row[Reduction] = N(p, "Reduction"); row[Damping] = N(p, "Damping"); Notes(p, row); }
                first = false;
                soils.Add(row);
            }
        }
        foreach (var f in List(file, Footings))
        {
            var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = Name(f) };
            foreach (var (at, field) in FootingNumbers) row[field] = N(f, at);
            var user = f.Field("User")!.Number != 0;
            row[SoilText.Embedment] = user ? "User Defined" : "Program Determined";
            if (user) row[SoilText.UserEmbedment] = N(f, "Embedment");
            row["Color"] = EdbSafeValues.ColourWord((int)f.Field("Color")!.Number);
            Notes(f, row);
            footings.Add(row);
        }
        return (soils, footings);
    }

    /// <summary>The file's rows put into the model just read from it.</summary>
    public static void Take(StructuralModel m, ProgramModel file)
    {
        var (soils, footings) = Rows(file);
        foreach (var (table, rows) in new[] { (DefineTables.SoilProfiles, soils), (DefineTables.ColumnFootings, footings) })
            if (rows.Count > 0) (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = rows;
    }

    /// <summary>The fields a point spring's row has of its profile, footing and first period.</summary>
    internal static void SpringRow(ProgramModel file, Value spring, Dictionary<string, string> row)
    {
        if (EdbSafeValues.PointOption(spring) is null || spring.Items![7] is not { } s || s.Field("Option")?.Number != 2) return;
        row[Option] = SoilText.SoilOption;
        row[SoilText.SoilOption] = At(List(file, Profiles), s.Field("Soil")!.Number);
        row[SoilText.Footing] = At(List(file, Footings), s.Field("Footing")!.Number);
        row[SoilText.Period] = E2kText.Number(s.Field("Period")!.Double);
        static string At(List<Value> list, long place) => place > 0 && place <= list.Count ? Name(list[(int)place - 1]) : "";
    }

    /// <summary>The words of such a spring in ETABS's text; none for another.</summary>
    internal static List<string>? SpringWords(Value section2, Value spring)
    {
        if (EdbSafeValues.PointOption(spring) is null || spring.Items![7] is not { } s || s.Field("Option")?.Number != 2) return null;
        string At(string list, long place) => E2kText.Quote(section2.Field(list)?.Items is { } all && place > 0 && place <= all.Count ? Name(all[(int)place - 1]) : "");
        return ["STIFFNESSOPTION", $"\"{SoilText.SoilWord}\"", "SOILPROFILE", At(Profiles, s.Field("Soil")!.Number), "ISOLATEDFOOTING", At(Footings, s.Field("Footing")!.Number), "TIMEPERIOD", E2kText.Number(s.Field("Period")!.Double)];
    }

    static List<Dictionary<string, string>> Wanted(StructuralModel m, string table) => m.DefinitionTables?.GetValueOrDefault(table) ?? [];

    /// <summary>Whether the file says all the model does; what the model leaves out is at the form's own default.</summary>
    static bool Same(List<Dictionary<string, string>> file, List<Dictionary<string, string>> model) => file.Count == model.Count && file.Zip(model).All(p =>
        p.Second.All(kv => kv.Value.Length == 0 || kv.Key == SoilText.UserEmbedment && !p.First.ContainsKey(kv.Key)
            || (kv.Key is "Color" or LayerColour ? EdbSafeValues.Colour(p.First.GetValueOrDefault(kv.Key)) == EdbSafeValues.Colour(kv.Value) : EdbSafeValues.Equal(p.First.GetValueOrDefault(kv.Key), kv.Value)))
        && (p.First.GetValueOrDefault("Notes") ?? "") == (p.Second.GetValueOrDefault("Notes") ?? ""));

    /// <summary>In the order the file keeps them: one the file has keeps its place, a new one goes last, as ETABS puts it (U3).</summary>
    static List<Dictionary<string, string>> Ordered(List<Dictionary<string, string>> file, List<Dictionary<string, string>> model)
    {
        var places = file.Select(r => r["Name"]).Distinct().ToList();
        return [.. model.GroupBy(r => r.GetValueOrDefault("Name") ?? "").OrderBy(g => places.IndexOf(g.Key) is >= 0 and var at ? at : int.MaxValue).SelectMany(g => g)];
    }

    /// <summary>The one step that makes the file's profiles, footings and the springs made of them say what the model does. It comes after the steps that add, change and delete springs.</summary>
    public static IEnumerable<(string What, Action<EdbEdits> Step)> Plan(StructuralModel target, ProgramModel file)
    {
        if (target.Target != ProgramOptions.Etabs) yield break;
        var (soils, footings) = Rows(file);
        var (wantSoils, wantFootings) = (Ordered(soils, Wanted(target, DefineTables.SoilProfiles)), Ordered(footings, Wanted(target, DefineTables.ColumnFootings)));
        var springs = SafeKept.SpringRows(target).Where(r => r.Table == StructureExtras.SpringTable("point") && OfSoil(r.Row)).Select(r => (r.Name, r.Row)).ToList();
        var was = EdbSafeValues.PointSprings(file.Section(2).All("PointSpringProperty")).Select(s => { var row = new Dictionary<string, string>(StringComparer.Ordinal); SpringRow(file, s, row); return (Name: Name(s), Row: row); }).Where(s => s.Row.Count > 0).ToDictionary(s => s.Name, s => s.Row);
        var said = new List<string>();
        if (!Same(soils, wantSoils)) said.Add("soil profiles " + Names(wantSoils));
        if (!Same(footings, wantFootings)) said.Add("isolated column footings " + Names(wantFootings));
        if (springs.Where(s => !(was.GetValueOrDefault(s.Name) is { } old && SpringFields.All(f => EdbSafeValues.Equal(old[f], s.Row.GetValueOrDefault(f))))).Select(s => s.Name).ToList() is { Count: > 0 } changed) said.Add($"point spring{(changed.Count > 1 ? "s" : "")} {string.Join(", ", changed)} from a soil profile and footing");
        else if (was.Keys.Any(n => PropertyDefs.Springs(target).Exists(s => s.Kind == "point" && s.Name == n) && !springs.Exists(s => s.Name == n))) said.Add("point springs no more from a soil profile");
        if (said.Count > 0) yield return (string.Join("; ", said), e => e.SetSoil(wantSoils, wantFootings, springs, 200 * ModelUnits.Factor(ModelUnits.Dim.PerLen, new Units { Force = "kN", Length = "m", Temperature = "C" }, target.Units)));
        static string Names(List<Dictionary<string, string>> rows) => rows.Count == 0 ? "none" : string.Join(", ", rows.Select(r => r["Name"]).Distinct());
    }

    /// <summary>What a file just written lacks of them.</summary>
    public static IEnumerable<string> ReadBack(StructuralModel target, ProgramModel back)
    {
        if (target.Target != ProgramOptions.Etabs) yield break;
        var (soils, footings) = Rows(back);
        if (!Same(soils, Ordered(soils, Wanted(target, DefineTables.SoilProfiles)))) yield return "read back: the soil profiles are not in the file as the Engine has them";
        if (!Same(footings, Ordered(footings, Wanted(target, DefineTables.ColumnFootings)))) yield return "read back: the isolated column footings are not in the file as the Engine has them";
    }

    static double D(Dictionary<string, string> row, string field, double other = 0) => E2kText.TryNumber(row.GetValueOrDefault(field), out var v) ? v : other;

    internal static Value Text(string name, string text) { var v = new Value { Kind = Kind.Text, Name = name }; EdbEdits.SetText(v, text); return v; }
    static Value I(string name, long n) => new() { Kind = Kind.Int32, Name = name, Number = n };
    static Value B(long n) => new() { Kind = Kind.Byte, Number = n };
    static Value Number(string name, double x) => new() { Kind = Kind.Double, Name = name, Bytes = BitConverter.GetBytes(x) };

    /// <summary>A profile's record from its layers' rows; <paramref name="guid"/> is the one it had, or a new one.</summary>
    internal static Value Profile(List<Dictionary<string, string>> rows, string guid) => new()
    {
        Kind = Kind.Record, Class = "SoilProfiles", Format = 2, Items =
        [
            Text("Name", rows[0]["Name"]), Text("Guid", guid), Text("Notes", rows[0].GetValueOrDefault("Notes") ?? ""), B(0), B(1), Number("Damping", D(rows[0], Damping, 0.5)), I("Count", rows.Count),
            new Value { Kind = Kind.List, Name = "Layers", Items = [.. rows.Select(r => new Value
            {
                Kind = Kind.Record, Class = "SoilProfileLayers", Format = 1,
                Items = [Text("Name", r.GetValueOrDefault(SoilText.LayerName) ?? ""), I("Color", EdbSafeValues.Colour(r.GetValueOrDefault(LayerColour)) ?? 16711680), .. LayerNumbers.Select(n => Number(n.At, D(r, n.Field)))],
            })] },
            Number("Reduction", D(rows[0], Reduction, 1)),
        ],
    };

    /// <summary>A footing's record from its row. The depth stays in it when ETABS determines the embedment (U2).</summary>
    internal static Value FootingRecord(Dictionary<string, string> r, string guid, double depth)
    {
        var user = (r.GetValueOrDefault(SoilText.Embedment) ?? "").StartsWith("User", StringComparison.OrdinalIgnoreCase);
        return new()
        {
            Kind = Kind.Record, Class = "PointSpringProperty", Format = 1, Items =
            [
                Text("Name", r["Name"]), Text("Guid", guid), Text("Notes", r.GetValueOrDefault("Notes") ?? ""), I("Color", EdbSafeValues.Colour(r.GetValueOrDefault("Color")) ?? 16711680), B(0), B(1),
                .. FootingNumbers.Select(n => Number(n.At, D(r, n.Field))), I("User", user ? 1 : 0), Number("Embedment", user ? D(r, SoilText.UserEmbedment) : depth),
            ],
        };
    }
}

public sealed partial class EdbEdits
{
    /// <summary>Puts the soil profiles and column footings in, and sets each point spring made of them (<see cref="EdbSoil"/>). A spring no more made
    /// of them takes its own stiffness again. <paramref name="vertical"/> is the Z stiffness ETABS keeps beside, unused, in such a spring.</summary>
    internal void SetSoil(List<Dictionary<string, string>> soils, List<Dictionary<string, string>> footings, List<(string Name, Dictionary<string, string> Row)> springs, double vertical)
    {
        var s2 = Model.Section(PropertiesSection);
        var (soilList, footingList) = (s2.Field(EdbSoil.Profiles) ?? throw NoTemplate("the soil profile list"), s2.Field(EdbSoil.Footings) ?? throw NoTemplate("the footing list"));
        // ETABS before 23 may keep these in an older form, which no save shows.
        if (soilList.Items is null && footingList.Items is null && Model.Version < 2300) throw Refused($"soil profiles and column footings in a file of ETABS {Model.File.Version}: only ETABS 23's are known. Its .e2k takes them"); // ETABS itself
        string Guid0(Value list, string name) => list.Items?.Find(v => v.Field("Name")?.Text == name)?.Field("Guid")?.Text is { Length: > 0 } g ? g : Guid.NewGuid().ToString("D");
        var names = soils.Select(r => r["Name"]).Distinct().ToList();
        var profiles = names.Select(n => EdbSoil.Profile(soils.Where(r => r["Name"] == n).ToList(), Guid0(soilList, n))).ToList();
        var bases = footings.Select(r => EdbSoil.FootingRecord(r, Guid0(footingList, r["Name"]), footingList.Items?.Find(v => v.Field("Name")?.Text == r["Name"])?.Field("Embedment")?.Double ?? 0)).ToList();
        (soilList.Items, footingList.Items) = (profiles.Count > 0 ? profiles : null, bases.Count > 0 ? bases : null);
        foreach (var s in s2.Field("PointSprings")?.Items ?? [])
        {
            var name = s.Field("Name")?.Text ?? "";
            if (springs.Find(x => x.Name == name) is not { Row: { } row })
            {
                if (EdbSafeValues.PointOption(s) is not null && s.Items![7].Field("Option") is { Number: 2 } option) { option.Number = 1; s.Items[7].Field("Soil")!.Number = 0; s.Items[7].Field("Footing")!.Number = 0; }
                continue;
            }
            if (EdbSafeValues.PointOption(s) is null) throw Refused($"point spring {name} from a soil profile, which is made of links in the file: delete it and add it again");
            var (soil, footing) = (names.IndexOf(row.GetValueOrDefault(SoilText.SoilOption) ?? "") + 1, footings.FindIndex(r => r["Name"] == row.GetValueOrDefault(SoilText.Footing)) + 1);
            if (soil == 0) throw Refused($"point spring {name}: the model has no soil profile {row.GetValueOrDefault(SoilText.SoilOption)}");
            if (footing == 0) throw Refused($"point spring {name}: the model has no isolated column footing {row.GetValueOrDefault(SoilText.Footing)}");
            var inline = s.Items![7];
            if (inline.Field("Option")!.Number != 2)
            {
                var terms = Stiffness(s)!.Items!;
                foreach (var t in terms) SetDouble(t, 0);
                SetDouble(terms[5], vertical);
                inline.Items![1].Number = 0;
            }
            inline.Field("Option")!.Number = 2; inline.Field("Soil")!.Number = soil; inline.Field("Footing")!.Number = footing;
            if (E2kText.TryNumber(row.GetValueOrDefault(SoilText.Period), out var period)) SetDouble(inline.Field("Period")!, period);
        }
        Changed();
    }
}
