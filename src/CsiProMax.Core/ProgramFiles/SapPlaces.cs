using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The time dependence, soil and relaxation values of a material, and where the .SDB holds each (Ahmed's rule: the Engine works directly in the .SDB with nothing missing).
/// SAP2000 26.3 was given every one with a value of its own on 2026-12-31 (saves MD, learn-*.sdb) and its files show the places. The few it did not take then
/// (<see cref="Place.Proven"/> false: CEB-FIP 2010, a lightweight density) are known by their default, their unit or ETABS's record of the same
/// class (EdbEdits.MaterialPlaces); each is written as "not proven" (docs/NOT-PROVEN.md). A word whose number no save shows stays in SapKept.
/// </summary>
static class SapPlaces
{
    /// <summary>One place: the table and field, the type its material has, the default SAP2000 gives it (null where it depends on the units), and where it is.</summary>
    sealed record Place(string Table, string Field, long? Type, double? Default, Func<Value, Value?> At)
    {
        /// <summary>What a unit-dependent default is in the units SAP2000 offers.</summary>
        public double[] Defaults { get; init; } = [];
        /// <summary>The words of a choice, by the number the file has for each; a number that is not here has no word a save shows.</summary>
        public (long Number, string Word)[] Words { get; init; } = [];
        /// <summary>SAP2000 saved another value than its default here.</summary>
        public bool Proven { get; init; } = true;
        /// <summary>The Yes or No of the same table it belongs to: SAP2000 shows it where that is Yes.</summary>
        public string? With { get; init; }
        public bool IsDefault(double v) => Default is { } d ? Near(v, d) : Defaults.Any(x => Near(v, x));
    }

    const string General = "MATERIAL PROPERTIES 01 - GENERAL", Concrete = "MATERIAL PROPERTIES 03B - CONCRETE DATA", Tendon = "MATERIAL PROPERTIES 03F - TENDON DATA",
        Soil = "MATERIAL PROPERTIES 03H - SOIL DATA", Eurocode2023 = "Eurocode 2-2023", SoilPoints = "MATERIAL PROPERTIES 03I - SOIL USER STRAIN DEPENDENT SHEAR DATA";
    static readonly string[] PointFields = ["Strain", "ModRedFact", "SWaveDamp"];
    static readonly (long, string)[] Hysteresis = [(0, "Elastic"), (1, "Kinematic"), (2, "Takeda")], YesNo = [(0, "No"), (1, "Yes")], Series = [(0, "Full Integration"), (1, "Dirichlet Series")];
    /// <summary>A concrete's code by its number. Both Eurocode 2 editions have 5: SAP2000 exports the two tables of either, so the 2023 one's name stays beside the file.</summary>
    static readonly (long Number, string Word)[] Strengths = [(1, "32.5N"), (2, "32.5R"), (3, "42.5N"), (4, "42.5R"), (5, "52.5N"), (6, "52.5R")];
    static readonly (long Number, string Word)[] Codes = [(1, "CEB-FIP 90"), (2, "CEB-FIP 2010"), (3, "ACI 209R-92"), (4, "JTG D62-2004"), (5, "Eurocode 2-2004"), (6, "AS 3600-2009"), (7, "GL2000"), (8, "NZS 3101-2006"), (9, "AS 3600-2018")];
    static readonly string[] Flags = ["TimeE", "TimeCreep", "TimeShrink", "TimeRelax"];
    /// <summary>The number SAP2000 gives a soil material's type (learn-soils); the Engine kept one as Other (3) until then.</summary>
    const long SoilType = 9, OtherType = 3;

    static readonly List<Place> Places = Make();

    static List<Place> Make()
    {
        var all = new List<Place>();
        Place Add(string table, string field, long? type, double? start, Func<Value, Value?> at, params double[] defaults) { all.Add(new(table, field, type, start, at) { Defaults = defaults }); return all[^1]; }
        void Word(string table, string field, long type, double start, Func<Value, Value?> at, params (long, string)[] words) => Alter(Add(table, field, type, start, at), p => p with { Words = words });
        void Alter(Place p, Func<Place, Place> how) => all[all.IndexOf(p)] = how(p);
        Func<Value, Value?> In(string record, int at) => m => m.Field(record)?.Items is { } r && r.Count > at ? r[at] : null;
        Func<Value, Value?> Of(string record, int at) => m => m.Field("Concrete")?.Field(record)?.Items is { } r && r.Count > at ? r[at] : null;
        string Table(string code) => ProgramTables.SapMaterialTable("Time Dependence - " + code)!;
        void Code(string code, string record, params (string Field, int At, double Default)[] values)
        {
            foreach (var (field, at, start) in values) Add(Table(code), field, 2, start, Of(record, at));
        }
        Code("CEB-FIP 90", "CEBFIP90", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("BetaSC", 2, 5), ("CementCoeff", 3, 0.25));
        // The only length of a concrete's record beside the user curves' Ho: 0.1 m, converted to 3.937 in where the file is in inches. SAP2000's table does not take one, and its
        // export showed the 0.3 the Engine wrote here (WD, 2026-12-31).
        Add(Table("CEB-FIP 90"), "NotionSize", 2, null, In("Concrete", 17), 0.1, 10, 100, 0.1 / 0.0254, 0.1 / 0.3048);
        Code("CEB-FIP 2010", "CEBFIP2010", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("LtwtDensity", 4, 2200));
        // The words of the lists below: SAP2000 26.3's own export of each number the Engine wrote (Y files, 2026-12-31).
        Word(Table("CEB-FIP 2010"), "CementType", 2, 3, Of("CEBFIP2010", 2), Strengths);
        Code("ACI 209R-92", "ACI209", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("A", 2, 2.3), ("Beta", 3, 0.92), ("FineAgg", 6, 50), ("AirContent", 7, 6), ("CementCont", 8, 700));
        Word(Table("ACI 209R-92"), "CuringType", 2, 1, Of("ACI209", 4), (1, "Moist"), (2, "Steam"));
        Add(Table("ACI 209R-92"), "Slump", 2, null, Of("ACI209", 5), 0.06858, 6.858, 68.58, 2.7, 0.225);
        Code("JTG D62-2004", "JTG", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("CementCoeff", 2, 0.25));
        foreach (var code in new[] { "Eurocode 2-2004", Eurocode2023 })
        {
            Code(code, "EC2", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("LtwtDensity", 4, 2200));
            Word(Table(code), "CementType", 2, 1, Of("EC2", 2), (1, "Class R"), (2, "Class N"), (3, "Class S")); // MD2 w01 to w03, 2026-12-31
        }
        foreach (var (code, record) in new[] { ("AS 3600-2009", "AS3600"), ("AS 3600-2018", "AS3600b") })
        {
            Code(code, record, ("CreepCoeff", 0, 4.2), ("DryShrink", 2, 0.0008), ("CompFactA", 3, 2.3), ("CompFactB", 4, 0.92));
            Word(Table(code), "Environment", 2, 3, Of(record, 1), (1, "Arid"), (2, "Interior"), (3, "Temperate Inland"), (4, "Tropical/Near-coastal"));
        }
        Code("GL2000", "GL2000", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("StrDevParam", 3, 0.4), ("Correction", 4, 0.75));
        // The last two are in no table of SAP2000's; it kept 0.31 and 0.83 in these places when it opened and saved the file (NPQ12 T10, 2026-12-31).
        Word(Table("GL2000"), "CementType", 2, 2, Of("GL2000", 2), (1, "Type I"), (2, "Type II"), (3, "Type III"));
        Code("NZS 3101-2006", "NZS3101", ("RelHumid", 0, 50), ("CreepCoeff", 1, 4.2), ("AggTypeFact", 2, 1), ("DryShrink", 3, 0.0008), ("DeltaF", 4, 10));
        Word(Table("NZS 3101-2006"), "CementType", 2, 3, Of("NZS3101", 5), Strengths);
        foreach (var p in all.Where(p => p.Field is "LtwtDensity").ToList()) Alter(p, x => x with { Proven = false });

        // A concrete's three effects, each with its factor, and the way creep is worked out.
        Word(Concrete, "TimeType", 2, 1, m => m.Field("Concrete")?.Field("TimeDepType"), Codes);
        foreach (var (flag, at, factor, factorAt) in new[] { ("TimeE", 14, "EFact", 25), ("TimeCreep", 16, "CreepFact", 26), ("TimeShrink", 21, "ShrinkFact", 27) })
        {
            Word(Concrete, flag, 2, 0, In("Concrete", at), YesNo);
            Alter(Add(Concrete, factor, 2, 1, In("Concrete", factorAt)), p => p with { With = flag });
        }
        Relaxation(Concrete, 2, "Concrete", "TimeCreep", "Creep");
        Word(Tendon, "TimeType", 7, 0, m => m.Field("Tendon")?.Field("TimeType"), (0, "CEB-FIP 90"), (1, "ACI 209R-92"));
        Word(Tendon, "TimeRelax", 7, 0, m => m.Field("Tendon")?.Field("TimeRelax"), YesNo);
        Alter(Add(Tendon, "RelaxFact", 7, 1, In("Tendon", 12)), p => p with { With = "TimeRelax" });
        Relaxation(Tendon, 7, "Tendon", "TimeRelax", "Relax");
        Add(Table("CEB-FIP 90"), "RelaxClass", 7, 1, m => m.Field("Tendon")?.Field("RelaxClass"));
        void Relaxation(string table, long type, string record, string flag, string name)
        {
            Word(table, name + "Type", type, 0, m => m.Field(record)?.Field("Creep")?.Items?[0], Series);
            Alter(all[^1], p => p with { With = flag });
            Alter(Add(table, name + "Terms", type, 10, m => m.Field(record)?.Field("Creep")?.Field("Steps")), p => p with { With = flag });
        }

        Word(Soil, "SSHysType", OtherType, 2, In("Soil", 1), Hysteresis);
        Word(Soil, "SoilType", OtherType, 2, In("Soil", 3), (1, "Rock"), (2, "Sand"), (3, "Clay"));
        Add(Soil, "Cohesion", OtherType, null, In("Soil", 4));
        Add(Soil, "FAngle", OtherType, 30, In("Soil", 5));
        Add(Soil, "DAngle", OtherType, 0, In("Soil", 6));
        Add(Soil, "PWaveDamp", OtherType, 0.05, In("Soil", 7));
        Add(Soil, "SWaveDamp", OtherType, 0.05, In("Soil", 8));
        Word(Soil, "StrainOpt", OtherType, 0, In("Soil", 9), (0, "None"), (2, "User"));
        Word(Soil, "CoupModType", OtherType, 1, m => m.Items?[22], (1, "None"), (2, "Von Mises"), (3, "Modified Darwin-Pecknold"));
        return all;
    }

    static bool Near(double a, double b) => a == b || Math.Abs(a - b) <= 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b));

    static Place? Of(string table, string field) => Places.Find(p => p.Table.Equals(table, StringComparison.OrdinalIgnoreCase) && p.Field.Equals(field, StringComparison.OrdinalIgnoreCase));

    /// <summary>The number a text of the tables stands for: a word's own, or the number itself. SAP2000's words are "Clay" and "Sand"; its help says "Clays".</summary>
    static double? NumberOf(Place p, string text)
    {
        if (p.Words.Length == 0) return E2kText.TryNumber(text, out var v) ? v : null;
        if (p.Field == "SoilType" && text.Equals("Clays", StringComparison.OrdinalIgnoreCase)) text = "Clay";
        foreach (var (number, word) in p.Words) if (word.Equals(text, StringComparison.OrdinalIgnoreCase)) return number;
        return null;
    }

    static string TextOf(Place p, double v) => p.Words.Length == 0 ? E2kText.Number(v) : Array.Find(p.Words, w => w.Number == v).Word ?? "";

    static double At(Value v) => v.Kind == RecordLayouts.Kind.Double ? v.Double : v.Number;

    /// <summary>Values for one material: the table's field and the number; a soil's points one after the other.</summary>
    public sealed record Set(string Name, List<(string Table, string Field, double Value)> Values, List<double[]>? Points, bool IsSoil = false);

    /// <summary>What the Run still gives SAP2000 through its own tables: what is kept beside the file, and what is in it at a place that is not proven. SAP2000's
    /// tables do not take three of those.</summary>
    public static List<SapKept.Item> ToSend(List<SapKept.Item> kept, Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        var send = Split(kept, tables).Left.ToHashSet();
        send.UnionWith(kept.Where(k => Of(k.Table, k.Field) is { Proven: false, Field: not ("NotionSize" or "StrDevParam" or "Correction") }));
        var rows = send.Where(k => k.WholeRow).Select(k => (k.Table, k.Object)).ToHashSet();
        return [.. kept.Where(k => send.Contains(k) || k.WholeRow && k.Field == k.Key[1..] && rows.Contains((k.Table, k.Object)))];
    }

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
        var soils = kept.Where(k => k is { Key: "Material", Field: "Type", Value: "Soil" } && types.GetValueOrDefault(k.Object) == OtherType).ToDictionary(k => k.Object, k => k, StringComparer.Ordinal);
        gone.UnionWith(soils.Values);
        foreach (var k in kept)
        {
            // The two Eurocode 2 editions have one number, so which of them stays beside the file.
            if (k.Table == Concrete && k.Field == "TimeType" && k.Value.Equals(Eurocode2023, StringComparison.OrdinalIgnoreCase) && types.GetValueOrDefault(k.Object) == 2) { Put(k.Object, Concrete, "TimeType", 5); continue; }
            if (Of(k.Table, k.Field) is not { } p || NumberOf(p, k.Value) is not { } v) continue;
            var name = NameOf(k);
            if (p.Type is { } type && (types.GetValueOrDefault(name) != type || type == OtherType && !soils.ContainsKey(name))) continue;
            Put(name, p.Table, p.Field, v);
            gone.Add(k);
        }
        // A soil's own points go in together or not at all.
        foreach (var soil in kept.Where(k => k.WholeRow && k.Table.Equals(SoilPoints, StringComparison.OrdinalIgnoreCase)).GroupBy(NameOf))
        {
            var each = soil.GroupBy(k => k.Object).Select(g => PointFields.Select(f => g.FirstOrDefault(k => k.Field == f) is { } k && E2kText.TryNumber(k.Value, out var v) ? v : (double?)null).ToArray()).ToList();
            if (!soils.ContainsKey(soil.Key) || each.Exists(p => p.Contains(null))) continue;
            points[soil.Key] = [.. each.Select(p => p.Select(v => v!.Value).ToArray())];
            gone.UnionWith(soil);
        }
        // A row with every value in the file is in it whole: nothing of it stays beside.
        foreach (var row in kept.Where(k => k.WholeRow && k.Field == "Material" && k.Table.StartsWith("MATERIAL", StringComparison.OrdinalIgnoreCase)).ToList())
            if (types.ContainsKey(row.Value) && kept.Where(k => k.WholeRow && k.Table == row.Table && k.Object == row.Object && k != row).ToList() is { Count: > 0 } rest && rest.TrueForAll(gone.Contains)) gone.Add(row);
        var sets = values.Keys.Union(points.Keys).Union(soils.Keys).Select(n => new Set(n, values.GetValueOrDefault(n) ?? [], points.GetValueOrDefault(n), soils.ContainsKey(n))).ToList();
        return (kept.Where(k => !gone.Contains(k)).ToList(), sets);
    }

    static Value? Record(Value root, string name) => root.Field("Materials")?.Items?.FirstOrDefault(x => x.Field("Name")?.Text == name);

    /// <summary>The steps that bring the file's records to these sets: only what differs, and what the model no longer has goes back to SAP2000's default.</summary>
    public static List<(string What, Action<SdbEdits> Step)> Steps(ProgramFile file, List<Set> was, List<Set> now)
    {
        var steps = new List<(string, Action<SdbEdits>)>();
        if (was.Count + now.Count == 0) return steps;
        var root = ProgramModel.ReadOnly(file).Section(1);
        foreach (var set in now.Concat(was.Where(w => !now.Exists(n => n.Name == w.Name)).Select(w => w with { Values = [], Points = null, IsSoil = false })))
        {
            var had = was.Find(w => w.Name == set.Name);
            var values = set.Values.ToList();
            var record = Record(root, set.Name);
            // A soil made another type leaves its soil record as it is, as SAP2000 leaves a steel's in a concrete.
            foreach (var (table, field, _) in had?.Values ?? [])
                if (!(had!.IsSoil && !set.IsSoil) && !values.Exists(v => v.Table == table && v.Field == field) && Of(table, field) is { Default: { } start } p0
                    && (record is null || !values.Exists(v => ReferenceEquals(Of(v.Table, v.Field)!.At(record), p0.At(record))))) values.Add((table, field, start));
            // Points of its own are the option User (learn-soils).
            if (set.Points is not null && !values.Exists(v => v.Field == "StrainOpt")) values.Add((Soil, "StrainOpt", 2));
            if (record is null && !now.Contains(set)) continue;
            var soil = set.IsSoil && record?.Field("Type")?.Number != SoilType || had?.IsSoil == true && !set.IsSoil;
            if (record is not null) values.RemoveAll(v => Of(v.Table, v.Field)!.At(record) is { } at && Near(At(at), v.Value));
            var points = set.Points is { } p && !(record?.Field("Soil")?.Field("SSIUserShear")?.Items is { } list && list.Count == p.Count && list.Zip(p).All(x => x.First.Items!.Zip(x.Second).All(y => Near(y.First.Double, y.Second)))) ? p : null;
            if (values.Count == 0 && points is null && !soil) continue;
            var what = $"material {set.Name}: {string.Join(", ", (soil ? new[] { set.IsSoil ? "Soil" : "no longer a soil" } : []).Concat(values.Select(v => $"{v.Field} {TextOf(Of(v.Table, v.Field)!, v.Value)}")).Concat(points is null ? [] : [$"{points.Count} strain dependent shear points"]))}";
            steps.Add((what, e => e.SetPlaced(set.Name, values.Select(v => (v.Field, Of(v.Table, v.Field)!.At, v.Value)).ToList(), points, values.Where(v => !Of(v.Table, v.Field)!.Proven).ToList() is { Count: > 0 } guessed ? $"material {set.Name}: {string.Join(", ", guessed.Select(v => $"{v.Field} {TextOf(Of(v.Table, v.Field)!, v.Value)}"))}" : null, !now.Contains(set))));
        }
        return steps;
    }

    /// <summary>The values asked for that did not come back as they were, for the save's own proof. A value at its default is not shown, so one that is missing is one of those.</summary>
    public static IEnumerable<string> Lost(List<Set> asked, List<Set> got)
    {
        foreach (var set in asked)
        {
            var back = got.Find(g => g.Name == set.Name);
            if (set.IsSoil && back?.IsSoil != true) yield return $"material {set.Name} is not a soil";
            foreach (var (table, field, value) in set.Values)
            {
                var (place, has) = (Of(table, field)!, back?.Values.Where(v => v.Table == table && v.Field == field).Select(v => (double?)v.Value).FirstOrDefault());
                if (has is { } h ? !Near(h, value) : !place.IsDefault(value) && back?.Values.Exists(v => v.Field == field && Near(v.Value, value)) != true) yield return $"material {set.Name}'s {field} is {(has is { } x ? TextOf(place, x) : "not there")}, not {TextOf(place, value)}";
            }
            if (set.Points is { } p && (back?.Points is not { } q || q.Count != p.Count || p.Zip(q).Any(x => x.First.Zip(x.Second).Any(y => !Near(y.First, y.Second))))) yield return $"material {set.Name}'s strain dependent shear points came back otherwise";
        }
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
            if (m.Field("Type")?.Number is not (2 or OtherType or 7 or SoilType) || m.Field("TempDepend")?.Number != 0 || m.Field("Name")?.Text is not { } name) continue;
            var type = m.Field("Type")!.Number;
            // One the Engine saved before 2026-12-31 is an Other in the file and a soil in what is kept beside it.
            if (type == OtherType && !soils.Contains(name)) continue;
            if (type == SoilType) type = OtherType;
            var on = Places.Where(p => p.Type == type && Flags.Contains(p.Field) && p.At(m) is { Number: not 0 }).Select(p => p.Field).ToHashSet(StringComparer.Ordinal);
            var second = beside.Any(k => k.Table.Equals(Concrete, StringComparison.OrdinalIgnoreCase) && k.Object == name && k is { Field: "TimeType", Value: Eurocode2023 });
            var code = type == 2 ? second ? Eurocode2023 : Array.Find(Codes, c => c.Number == m.Field("Concrete")?.Field("TimeDepType")?.Number).Word : type == 7 ? "CEB-FIP 90" : null;
            var used = code is null || on.Count == 0 ? null : ProgramTables.SapMaterialTable("Time Dependence - " + code);
            var other = ProgramTables.SapMaterialTable("Time Dependence - " + (second ? "Eurocode 2-2004" : Eurocode2023));
            foreach (var table in Places.Where(p => p.Type == type && p.Table != other).GroupBy(p => p.Table))
            {
                var found = table.Select(p => (Place: p, Value: p.At(m) is { } v ? At(v) : (double?)null)).Where(x => x.Value is not null).ToList();
                var whole = table.Key != Concrete && table.Key != Tendon;
                var shown = type == OtherType || (whole ? table.Key == used || named.ContainsKey((table.Key, name)) || found.Exists(x => !x.Place.IsDefault(x.Value!.Value)) : fields.Contains((table.Key, name)));
                if (!shown) found.RemoveAll(x => whole || x.Place.IsDefault(x.Value!.Value) && !(on.Count > 0 && (x.Place.With is null || on.Contains(x.Place.With))));
                if (found.Count == 0) continue;
                var (key, at) = whole ? ("#Material", named.GetValueOrDefault((table.Key, name)) ?? (++row).ToString(CultureInfo.InvariantCulture)) : ("Material", name);
                if (whole && !named.ContainsKey((table.Key, name))) items.Add(new(table.Key, key, at, "Material", name));
                items.AddRange(found.Select(x => new SapKept.Item(table.Key, key, at, x.Place.Field, TextOf(x.Place, x.Value!.Value))).Where(i => i.Value.Length > 0));
            }
            if (type != OtherType || m.Field("Soil")?.Field("SSIUserShear")?.Items is not { Count: > 0 } points || points.Exists(p => p.Items is not { Count: 3 })) continue;
            // One point of 0.01, 1 and 0.05 is SAP2000's default.
            if (points.Count == 1 && m.Field("Soil")!.Items is { Count: > 9 } own && own[9].Number != 2 && !beside.Any(k => k.Field == "StrainOpt" && k.Value == "User" && named.GetValueOrDefault((Soil, name)) == k.Object) && Near(points[0].Items![0].Double, 0.01) && Near(points[0].Items![1].Double, 1) && Near(points[0].Items![2].Double, 0.05)) continue;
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
    /// <summary>Values of a material at their places in its records (SapPlaces); what is said is not proven where one's place is known by its default only.</summary>
    internal void SetPlaced(string name, List<(string Field, Func<Value, Value?> At, double Value)> values, List<double[]>? points, string? unproven, bool mayBeGone = false)
    {
        var found = root.Field("Materials")?.Items?.FirstOrDefault(x => x.Field("Name")?.Text == name);
        if (found is null && mayBeGone) return; // deleted, or renamed, in the same save
        var record = found ?? throw new InvalidDataException($"The model has no material {name}.");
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
        if (unproven is not null) NotProven(unproven);
    }

    /// <summary>A soil stands in the save's plan as a material of type Other, whose edits are a soil's too: it is one while they are made, and a soil again after them (type 9,
    /// SAP2000 26.3's learn-soils of 2026-12-31).</summary>
    internal void SoilsAsOther() { foreach (var m in root.Field("Materials")?.Items ?? []) if (m.Field("Type") is { Number: 9 } t) t.Number = 3; }
    internal void MakeSoils(IReadOnlyCollection<string> names) { foreach (var m in root.Field("Materials")?.Items ?? []) if (names.Contains(m.Field("Name")?.Text ?? "") && m.Field("Type") is { Number: 3 } t) t.Number = 9; }
}
