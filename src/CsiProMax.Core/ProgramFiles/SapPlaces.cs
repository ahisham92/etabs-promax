using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Values no SAP2000 save at hand uses whose place in the .SDB is known all the same (Ahmed's rule: the Engine works directly in the .SDB with nothing missing).
/// About 700 saves of SAP2000 26.3 were read on 2026-12-30; each keeps every material's time dependence, soil and tendon values
/// at SAP2000's defaults, so a place is known by its default (a relative humidity of 50, an age of 0, a cement coefficient of 0.25), by
/// its unit (a length of 0.1 m, a stress of 20 kN/m2), by ETABS's record of the same class (EdbEdits.MaterialPlaces) and by its neighbours. None was set by
/// SAP2000 itself, so each is written as "not proven" (docs/NOT-PROVEN.md). The Run still puts them in through SAP2000's own tables, which settles them.
/// A value known only as a number for a word (cement type, soil type, the code itself) or as one of several alike (which byte is creep) stays in SapKept.
/// </summary>
static class SapPlaces
{
    /// <summary>One place: the table and field, the type its material has, the default SAP2000 gives it (null where it depends on the units), and where it is.</summary>
    sealed record Place(string Table, string Field, long? Type, double? Default, Func<Value, Value?> At)
    {
        /// <summary>What a unit-dependent default is in the units SAP2000 offers.</summary>
        public double[] Defaults { get; init; } = [];
        public bool IsDefault(double v) => Default is { } d ? Near(v, d) : Defaults.Any(x => Near(v, x));
    }

    const string General = "MATERIAL PROPERTIES 01 - GENERAL", Concrete = "MATERIAL PROPERTIES 03B - CONCRETE DATA", Tendon = "MATERIAL PROPERTIES 03F - TENDON DATA",
        Soil = "MATERIAL PROPERTIES 03H - SOIL DATA", SoilPoints = "MATERIAL PROPERTIES 03I - SOIL USER STRAIN DEPENDENT SHEAR DATA";
    static readonly string[] PointFields = ["Strain", "ModRedFact", "SWaveDamp"];
    static readonly string[] Hysteresis = ["Elastic", "Kinematic", "Takeda"];

    static readonly List<Place> Places = Make();

    static List<Place> Make()
    {
        var all = new List<Place>();
        void Add(string table, string field, long? type, double? start, Func<Value, Value?> at, params double[] defaults) => all.Add(new(table, field, type, start, at) { Defaults = defaults });
        Func<Value, Value?> In(string record, int at) => m => m.Field(record)?.Items is { } r && r.Count > at ? r[at] : null;
        void Code(string code, string record, params (string Field, int At, double Default)[] values)
        {
            foreach (var (field, at, start) in values)
                Add(ProgramTables.SapMaterialTable("Time Dependence - " + code)!, field, 2, start, m => m.Field("Concrete")?.Field(record)?.Items is { } r && r.Count > at ? r[at] : null);
        }
        Code("CEB-FIP 90", "CEBFIP90", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("BetaSC", 2, 5), ("CementCoeff", 3, 0.25));
        // The only length of a concrete's record beside the user curves' Ho: 0.1 m, converted to 3.937 in where the file is in inches.
        Add(ProgramTables.SapMaterialTable("Time Dependence - CEB-FIP 90")!, "NotionSize", 2, null, In("Concrete", 17), 0.1, 10, 100, 0.1 / 0.0254, 0.1 / 0.3048);
        Code("CEB-FIP 2010", "CEBFIP2010", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("LtwtDensity", 4, 2200));
        Code("ACI 209R-92", "ACI209", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("A", 2, 2.3), ("Beta", 3, 0.92), ("FineAgg", 6, 50), ("AirContent", 7, 6), ("CementCont", 8, 700));
        Add(ProgramTables.SapMaterialTable("Time Dependence - ACI 209R-92")!, "Slump", 2, null, m => m.Field("Concrete")?.Field("ACI209")?.Items is { Count: > 5 } r ? r[5] : null, 0.06858, 6.858, 68.58, 2.7, 0.225);
        Code("JTG D62-2004", "JTG", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("CementCoeff", 2, 0.25));
        Code("Eurocode 2-2004", "EC2", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("LtwtDensity", 4, 2200));
        foreach (var (code, record) in new[] { ("AS 3600-2009", "AS3600"), ("AS 3600-2018", "AS3600b") })
            Code(code, record, ("CreepCoeff", 0, 4.2), ("DryShrink", 2, 0.0008), ("CompFactA", 3, 2.3), ("CompFactB", 4, 0.92));
        Code("GL2000", "GL2000", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("StrDevParam", 3, 0.4), ("Correction", 4, 0.75));
        Code("NZS 3101-2006", "NZS3101", ("RelHumid", 0, 50), ("CreepCoeff", 1, 4.2), ("AggTypeFact", 2, 1), ("DryShrink", 3, 0.0008), ("DeltaF", 4, 10));
        // Three factors of 1 after the two angles, in the table's order.
        foreach (var (field, at) in new[] { ("EFact", 25), ("CreepFact", 26), ("ShrinkFact", 27) }) Add(Concrete, field, 2, 1, In("Concrete", at));
        Add(Concrete, "CreepTerms", 2, 10, m => m.Field("Concrete")?.Field("Creep")?.Field("Steps"));
        // A tendon's record has one on/off byte, one factor and the series' terms for its relaxation.
        Add(Tendon, "TimeRelax", 7, 0, In("Tendon", 6));
        Add(Tendon, "RelaxFact", 7, 1, In("Tendon", 12));
        Add(Tendon, "RelaxTerms", 7, 10, m => m.Field("Tendon")?.Field("Creep")?.Field("Steps"));
        // A soil stands in the file as an Other material (its own type's number is not known), with its values in the soil's record.
        Add(Soil, "SSHysType", 3, 2, In("Soil", 1));
        Add(Soil, "Cohesion", 3, null, In("Soil", 4));
        Add(Soil, "FAngle", 3, 30, In("Soil", 5));
        Add(Soil, "DAngle", 3, 0, In("Soil", 6));
        Add(Soil, "PWaveDamp", 3, 0.05, In("Soil", 7));
        Add(Soil, "SWaveDamp", 3, 0.05, In("Soil", 8));
        // A frame's nonprismatic parameters are not here: its fields 9 to 11 hold the auto select list (a whole number in the first half of 9) and the
        // material overwrite (the second half of 11), and the four numbers between them are 0 in every save, so their order is not known.
        return all;
    }

    static bool Near(double a, double b) => a == b || Math.Abs(a - b) <= 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b));

    static Place? Of(string table, string field) => Places.Find(p => p.Table.Equals(table, StringComparison.OrdinalIgnoreCase) && p.Field.Equals(field, StringComparison.OrdinalIgnoreCase));

    /// <summary>The number a text of the tables stands for: Yes, a hysteresis word or the number itself.</summary>
    static double? NumberOf(string field, string text) => field == "SSHysType" ? Array.FindIndex(Hysteresis, h => h.Equals(text, StringComparison.OrdinalIgnoreCase)) is >= 0 and var h ? h : null
        : text.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? 1 : text.Equals("No", StringComparison.OrdinalIgnoreCase) ? 0 : E2kText.TryNumber(text, out var v) ? v : null;

    static string TextOf(Place p, double v) => p.Field == "SSHysType" ? v is >= 0 and < 3 ? Hysteresis[(int)v] : "" : p.Field == "TimeRelax" ? v == 0 ? "No" : "Yes" : E2kText.Number(v);

    static double At(Value v) => v.Kind == RecordLayouts.Kind.Double ? v.Double : v.Number;

    /// <summary>Values for one material: the table's field and the number; a soil's points one after the other.</summary>
    public sealed record Set(string Name, List<(string Table, string Field, double Value)> Values, List<double[]>? Points);

    /// <summary>Takes what has a place out of the kept ones: the rest stays beside the file, the sets go into it.</summary>
    public static (List<SapKept.Item> Left, List<Set> Sets) Split(List<SapKept.Item> kept, Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        var rows = tables.GetValueOrDefault(General) ?? [];
        // A material with values for several temperatures has several of each record, and no save shows which is which here.
        var types = rows.Where(r => !"Yes".Equals(r.GetValueOrDefault("TempDepend"), StringComparison.OrdinalIgnoreCase)).GroupBy(r => r.GetValueOrDefault("Material") ?? "")
            .ToDictionary(g => g.Key, g => (long)Array.IndexOf(["", "Steel", "Concrete", "Other", "Aluminum", "ColdFormed", "Rebar", "Tendon"], g.First().GetValueOrDefault("Type") ?? "?"), StringComparer.Ordinal);
        // A whole row is named by its Material field.
        var named = kept.Where(k => k.WholeRow && k.Field == "Material").GroupBy(k => (k.Table, k.Object)).ToDictionary(g => g.Key, g => g.First().Value);
        string NameOf(SapKept.Item k) => k.WholeRow ? named.GetValueOrDefault((k.Table, k.Object)) ?? "" : k.Object;
        var values = new Dictionary<string, List<(string, string, double)>>(StringComparer.Ordinal);
        var points = new Dictionary<string, List<double[]>>(StringComparer.Ordinal);
        var gone = new HashSet<SapKept.Item>();
        void Put(string name, string table, string field, double v)
        {
            if (!values.TryGetValue(name, out var l)) values[name] = l = [];
            l.Add((table, field, v));
        }
        foreach (var k in kept)
        {
            if (Of(k.Table, k.Field) is not { } p || NumberOf(k.Field, k.Value) is not { } v) continue;
            var name = NameOf(k);
            if (p.Type is { } type && types.GetValueOrDefault(name) != type) continue;
            Put(name, p.Table, p.Field, v);
            gone.Add(k);
        }
        // A soil's own points go in together or not at all.
        foreach (var soil in kept.Where(k => k.WholeRow && k.Table.Equals(SoilPoints, StringComparison.OrdinalIgnoreCase)).GroupBy(NameOf))
        {
            var each = soil.GroupBy(k => k.Object).Select(g => PointFields.Select(f => g.FirstOrDefault(k => k.Field == f) is { } k ? NumberOf(f, k.Value) : null).ToArray()).ToList();
            if (types.GetValueOrDefault(soil.Key) != 3 || each.Exists(p => p.Contains(null))) continue;
            points[soil.Key] = [.. each.Select(p => p.Select(v => v!.Value).ToArray())];
            gone.UnionWith(soil);
        }
        var sets = values.Select(v => new Set(v.Key, v.Value, points.GetValueOrDefault(v.Key))).ToList();
        sets.AddRange(points.Where(p => !values.ContainsKey(p.Key)).Select(p => new Set(p.Key, [], p.Value)));
        return (kept.Where(k => !gone.Contains(k)).ToList(), sets);
    }

    static Value? Record(Value root, string name) => root.Field("Materials")?.Items?.FirstOrDefault(x => x.Field("Name")?.Text == name);

    /// <summary>The steps that bring the file's records to these sets: only what differs, and what the model no longer has goes back to SAP2000's default.</summary>
    public static List<(string What, Action<SdbEdits> Step)> Steps(ProgramFile file, List<Set> was, List<Set> now)
    {
        var steps = new List<(string, Action<SdbEdits>)>();
        if (was.Count + now.Count == 0) return steps;
        var root = ProgramModel.ReadOnly(file).Section(1);
        foreach (var set in now.Concat(was.Where(w => !now.Exists(n => n.Name == w.Name)).Select(w => w with { Values = [], Points = null })))
        {
            var had = was.Find(w => w.Name == set.Name);
            var values = set.Values.ToList();
            foreach (var (table, field, _) in had?.Values ?? [])
                if (!values.Exists(v => v.Table == table && v.Field == field) && Of(table, field)!.Default is { } start) values.Add((table, field, start));
            var record = Record(root, set.Name);
            if (record is null && !now.Contains(set)) continue;
            if (record is not null) values.RemoveAll(v => Of(v.Table, v.Field)!.At(record) is { } at && Near(At(at), v.Value));
            var points = set.Points is { } p && !(record?.Field("Soil")?.Field("SSIUserShear")?.Items is { } list && list.Count == p.Count && list.Zip(p).All(x => x.First.Items!.Zip(x.Second).All(y => Near(y.First.Double, y.Second)))) ? p : null;
            if (values.Count == 0 && points is null) continue;
            var what = $"material {set.Name}: {string.Join(", ", values.Select(v => $"{v.Field} {TextOf(Of(v.Table, v.Field)!, v.Value)}").Concat(points is null ? [] : [$"{points.Count} strain dependent shear points"]))}";
            steps.Add((what, e => e.SetPlaced(set.Name, values.Select(v => (v.Field, Of(v.Table, v.Field)!.At, v.Value)).ToList(), points, what)));
        }
        return steps;
    }

    /// <summary>What the file's records hold of these, as items to show in its rows with the ones kept beside it: what is not SAP2000's default, and every value of a row
    /// that one kept beside the file belongs to.</summary>
    public static List<SapKept.Item> Read(Value root, IReadOnlyList<SapKept.Item> beside)
    {
        var items = new List<SapKept.Item>();
        var row = 100000;
        var named = beside.Where(k => k.WholeRow && k.Field == "Material").GroupBy(k => (Table: k.Table.ToUpperInvariant(), k.Value)).ToDictionary(g => g.Key, g => g.First().Object);
        var fields = beside.Where(k => k.Key == "Material").Select(k => (k.Table.ToUpperInvariant(), k.Object)).ToHashSet();
        var soils = beside.Where(k => k is { Key: "Material", Field: "Type", Value: "Soil" }).Select(k => k.Object).ToHashSet(StringComparer.Ordinal);
        foreach (var m in root.Field("Materials")?.Items ?? [])
        {
            if (m.Field("Type")?.Number is not (2 or 3 or 7) || m.Field("TempDepend")?.Number != 0 || m.Field("Name")?.Text is not { } name) continue;
            var type = m.Field("Type")!.Number;
            if (type == 3 && !soils.Contains(name)) continue;
            foreach (var table in Places.Where(p => p.Type == type).GroupBy(p => p.Table))
            {
                var found = table.Select(p => (Place: p, Value: p.At(m) is { } v ? At(v) : (double?)null)).Where(x => x.Value is not null).ToList();
                var whole = table.Key != Concrete && table.Key != Tendon;
                var shown = type == 3 || (whole ? named.ContainsKey((table.Key, name)) || found.Exists(x => !x.Place.IsDefault(x.Value!.Value)) : fields.Contains((table.Key, name)));
                if (!shown) found.RemoveAll(x => whole || x.Place.IsDefault(x.Value!.Value));
                if (found.Count == 0) continue;
                var (key, at) = whole ? ("#Material", named.GetValueOrDefault((table.Key, name)) ?? (++row).ToString(CultureInfo.InvariantCulture)) : ("Material", name);
                if (whole && !named.ContainsKey((table.Key, name))) items.Add(new(table.Key, key, at, "Material", name));
                items.AddRange(found.Select(x => new SapKept.Item(table.Key, key, at, x.Place.Field, TextOf(x.Place, x.Value!.Value))).Where(i => i.Value.Length > 0));
            }
            if (type != 3 || m.Field("Soil")?.Field("SSIUserShear")?.Items is not { Count: > 0 } points || points.Exists(p => p.Items is not { Count: 3 })) continue;
            // One point of 0.01, 1 and 0.05 is SAP2000's default.
            if (points.Count == 1 && !beside.Any(k => k.Field == "StrainOpt" && k.Value == "User" && named.GetValueOrDefault((Soil, name)) == k.Object) && Near(points[0].Items![0].Double, 0.01) && Near(points[0].Items![1].Double, 1) && Near(points[0].Items![2].Double, 0.05)) continue;
            for (var i = 0; i < points.Count; i++)
            {
                var at = (++row).ToString(CultureInfo.InvariantCulture);
                items.Add(new(SoilPoints, "#Material", at, "Material", name));
                items.Add(new(SoilPoints, "#Material", at, "Point", (i + 1).ToString(CultureInfo.InvariantCulture)));
                for (var k = 0; k < 3; k++) items.Add(new(SoilPoints, "#Material", at, PointFields[k], E2kText.Number(points[i].Items![k].Double)));
            }
        }
        // A file an earlier version of the Engine saved may still have the same value beside it: that one is the user's.
        var had = beside.Select(k => (k.Table.ToUpperInvariant(), k.Key, k.Object, k.Field)).ToHashSet();
        items.RemoveAll(i => had.Contains((i.Table.ToUpperInvariant(), i.Key, i.Object, i.Field)));
        return items;
    }
}

public sealed partial class SdbEdits
{
    /// <summary>Values of a material whose place is known by its default only (SapPlaces).</summary>
    internal void SetPlaced(string name, List<(string Field, Func<Value, Value?> At, double Value)> values, List<double[]>? points, string what)
    {
        var record = root.Field("Materials")?.Items?.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no material {name}.");
        foreach (var (field, place, value) in values)
        {
            var at = place(record) ?? throw NoTemplate($"{field} of {name}");
            if (at.Kind == RecordLayouts.Kind.Double) SetDouble(at, value); else at.Number = (long)value;
        }
        if (points is not null)
        {
            var soil = record.Field("Soil")?.Items is { Count: > 11 } s ? s : throw NoTemplate($"the soil values of {name}");
            var list = record.Field("Soil")!.Field("SSIUserShear")!;
            var like = list.Items?.FirstOrDefault() ?? throw NoTemplate("a strain dependent shear point");
            list.Items = [.. points.Select(p => { var c = Clone(like); for (var k = 0; k < 3; k++) SetDouble(c.Items![k], p[k]); return c; })];
            soil[10].Number = points.Count;
        }
        NotProven(what);
    }
}
