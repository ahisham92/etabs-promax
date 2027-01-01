using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The rest of a material's form on a material the file has (Define > Material Properties > Modify/Show, with its Nonlinear,
/// Damping and Time Dependent forms). Every material record holds the values of every type (a concrete has its steel, rebar,
/// tendon and other data beside its own), so each value has a place already, whatever the type. The places are the ones
/// EdbModel reads; the hysteresis values stand as a hinge's do (K01-hinges, 2026-12-05). SAFE's and ETABS's single-change
/// test of 2026-12-23 refused all of them.
/// </summary>
public sealed partial class EdbEdits
{
    static readonly string[] MaterialHysteresis = ["Elastic", "Kinematic", "Takeda", "Pivot", "Concrete", "BRB Hardening", "Degrading", "Isotropic"];
    /// <summary>The time dependent codes by TimeDepType's number: the form's name and the text file's word, both ETABS 23.2's own (TD1, one concrete
    /// of each code, 2027-01-01). 4 is none the form lists. Until then the numbers from 4 up and the words with a dash were guesses, and wrong.</summary>
    static readonly (long Number, string Form, string Text)[] TimeCodes =
    [
        (0, "User", "User"), (1, "CEB-FIP 90", "CEBFIP90"), (2, "CEB-FIP 2010", "CEBFIP2010"), (3, "ACI 209R-92", "ACI209R92"), (5, "Eurocode 2-2004", "Eurocode22004"),
        (6, "AS 3600-2009", "AS36002009"), (7, "GL2000", "GL2000"), (8, "NZS 3101-2006", "NZS31012006"), (9, "AS 3600-2018", "AS36002018"),
    ];
    static readonly string[] AcceptanceWords = ["IOTENSION", "LSTENSION", "CPTENSION", "IOCOMPRESSION", "LSCOMPRESSION", "CPCOMPRESSION"];

    /// <summary>The stress-strain curve types of each material type by the number its record keeps; 0 is the user's own.</summary>
    static string[] MaterialCurveTypes(string type) => type switch { "Concrete" => ["User", "Simple", "Mander"], "Rebar" => ["User", "Simple", "Park"], "Tendon" => ["User", "250ksi", "270ksi"], _ => ["User", "Simple"] };

    static int MaterialTypeNumber(string type) => type switch { "Steel" => SteelType, "Concrete" => 2, "Other" => 3, "Rebar" => RebarType, "Tendon" => TendonType, _ => -1 };

    static Value? MaterialIn(ProgramModel model, string name) => model.Section(PropertiesSection).Field("Materials")?.Items?.FirstOrDefault(x => x.Field("Name")?.Text == name);

    Value MaterialNamed(string name)
    {
        var m = MaterialIn(Model, name) ?? throw new InvalidDataException($"The model has no material {name}.");
        return Is(m, "MaterialProperty", 3) ? m : throw NoTemplate($"material {name} of format 3");
    }

    /// <summary>What a material was before this save gave it another type: its sections are given a copy of it as it was after that.</summary>
    readonly Dictionary<Value, long> retyped = [];

    /// <summary>A material made another type: its type and its directional symmetry (a rebar and a tendon are uniaxial, the
    /// others isotropic). Its record has the new type's data already; the caller gives the values.</summary>
    public void SetMaterialType(string name, string type)
    {
        var m = MaterialNamed(name);
        if (MaterialTypeNumber(type) is var number && number < 0 || m.Field(type)?.Items is null) throw Refused($"material {name} made {type}");
        retyped.TryAdd(m, m.Field("Type")!.Number);
        m.Field("Type")!.Number = number;
        m.Field("SymType")!.Number = type is "Rebar" or "Tendon" ? UniaxialSym : 0;
        Changed();
        ClearStrengthCurves(name);
        // A frame of a section in it is designed as the new material from now on, unless the user chose its procedure (ETABS 23.2, 2026-12-31).
        var procedure = type == "Steel" ? 1 : type == "Concrete" ? 2 : 0;
        if (procedure == 0 || Model.Section(PropertiesSection).Field("FrameSections")?.Items is not { } sections) return;
        var place = Model.Section(PropertiesSection).Field("Materials")!.Items!.IndexOf(m) + 1;
        foreach (var f in ItemsAt(ObjectsSection, FrameList))
            if (f.Items is { Count: > FSection } fi && fi[FSection].Number is > 0 and var at && at <= sections.Count && sections[(int)at - 1].Items![FrameSectionMaterial].Number == place && fi[FDesignProcedure].Number is 1 or 2)
                fi[FDesignProcedure].Number = procedure;
    }

    /// <summary>The values of a material's nonlinear line, by the words the text file gives them, and its time dependent code.
    /// A curve's own values changed (its type, its strains, its slope) leave the worked-out curves empty, as a strength does.</summary>
    public void SetMaterialNonlinear(string name, string type, IReadOnlyDictionary<string, string> words)
    {
        var m = MaterialNamed(name);
        var data = m.Field(type)?.Items ?? throw Refused($"the nonlinear data of material {name}");
        var acceptance = m.Field(type)!.Field("Acceptance")?.Items;
        var curve = false;
        foreach (var (word, text) in words)
        {
            double Value() => CsiProMax.E2k.E2kText.TryNumber(text, out var v) ? v : throw Refused($"{word} of {text} on material {name}");
            int? at = (type, word) switch
            {
                ("Steel", "STRAINATHARDENING") => 7, ("Steel", "STRAINATMAXSTRESS") => 8, ("Steel", "STRAINATRUPTURE") => 9, ("Steel", "FINALSLOPE") => 10,
                ("Rebar", "STRAINATHARDENING") => 8, ("Rebar", "STRAINATULTIMATE") => 9, ("Rebar", "FINALSLOPE") => 10,
                ("Tendon", "FINALSLOPE") => 5,
                ("Concrete", "STRAINATFC") => 6, ("Concrete", "STRAINATULTIMATE") => 7, ("Concrete", "FINALSLOPE") => 8,
                _ => null,
            };
            if (at is { } index) { SetDouble(data[index], Value()); curve = true; }
            else if (Array.IndexOf(AcceptanceWords, word) is var k and >= 0 && acceptance is { Count: >= 6 }) SetDouble(acceptance[k], k < 3 ? Value() : -Value());
            else if (word == "IGNORETENSIONACCEPTANCE" && acceptance is { Count: > 6 }) acceptance[6].Number = text == "Yes" ? 1 : 0;
            else if (word == "ENERGYDEGFACT") SetDouble(MaterialHysteresisItem(m, type, 7) ?? throw NoTemplate($"the hysteresis of material {name}"), Value());
            else if (word == "HYSTYPE" && type != "Other")
            {
                var h = Array.IndexOf(MaterialHysteresis, text);
                if (h < 0) throw Refused($"material {name} with hysteresis {text}");
                if (type == "Concrete") m.Field(type)!.Field("HysType")!.Number = h; else data[type == "Tendon" ? 3 : 5].Number = h;
            }
            else if (word == "SSTYPE" && type != "Other")
            {
                var c = Array.IndexOf(MaterialCurveTypes(type), text);
                if (c < 0) throw Refused($"material {name} with a {text} stress-strain curve");
                if (type == "Concrete") m.Field(type)!.Field("SSCurveType")!.Number = c; else data[type == "Tendon" ? 2 : 4].Number = c;
                curve = true;
            }
            else if (word == "TIMEDEPCONCCODE" && type == "Concrete")
            {
                var c = Array.Find(TimeCodes, t => t.Text == text);
                if (c.Text is null) throw Refused($"material {name} with time dependent code {text}");
                m.Field(type)!.Field("TimeDepType")!.Number = c.Number;
            }
            else throw Refused($"{word} on {type.ToLowerInvariant()} material {name}");
        }
        Changed();
        if (curve) ClearStrengthCurves(name);
    }

    /// <summary>A material's own stress-strain points, in the curve the reader takes them from; the point's letter is its
    /// number from A, below 0 on the compression side.</summary>
    public void SetMaterialCurve(string name, IReadOnlyList<(double Strain, double Stress, int Id)> points)
    {
        if (points.Count < 2 || points.Zip(points.Skip(1)).Any(p => p.First.Strain >= p.Second.Strain)) throw Refused($"a stress-strain curve on material {name} whose strains do not go up from point to point");
        var curve = MaterialNamed(name).Field("SSCurve2");
        if (curve?.Items is null || !Is(curve, "StressStrainCurve", 7) && !Is(curve, "StressStrainCurve", 5)) throw NoTemplate("a stress-strain curve of format 5 or 7");
        curve.Items[2].Number = points.Count;
        curve.Items[3].Items = [.. points.Select(p => I32(p.Id))];
        curve.Field("Strain")!.Items = [.. points.Select(p => Dbl(p.Strain))];
        curve.Field("Stress")!.Items = [.. points.Select(p => Dbl(p.Stress))];
        Changed();
    }

    static Value? MaterialHysteresisItem(Value material, string type, int at) =>
        material.Field(type)?.Items?.FirstOrDefault(v => v.Class == "MaterialPropertyHysteresisParameters") is { Items: { Count: > 11 } h } ? h[at] : null;

    /// <summary>What a value of a material's form tables is in its record: a number, a Yes or No, a colour by name, or a word of a list.</summary>
    internal enum MaterialValueKind { Number, YesNo, Colour, Word }

    /// <summary>The values of a material's form tables that no line of the text file holds: the table, the field, what it is,
    /// the value a material starts with (null where it depends on the units or the material), and its place.</summary>
    internal sealed record MaterialPlace(string Table, string Key, MaterialValueKind Kind, double? Start, Func<Value, string, Value?> At)
    {
        /// <summary>A list's words by their number in the file.</summary>
        public IReadOnlyList<(long Number, string Word)> Words { get; init; } = [];
    }

    /// <summary>The text file's word for a code of the form, or the form's for the text file's; null for another.</summary>
    internal static string? TimeCodeWord(string form) => Array.Find(TimeCodes, t => t.Form == form).Text;
    internal static string? TimeCodeName(string code) => Array.Find(TimeCodes, t => t.Text == code).Form;
    internal static string? TimeCodeText(long number) => Array.Find(TimeCodes, t => t.Number == number).Text;

    internal static readonly IReadOnlyList<MaterialPlace> MaterialPlaces = Places();

    static List<MaterialPlace> Places()
    {
        var all = new List<MaterialPlace>();
        void Add(string table, string key, double? start, Func<Value, string, Value?> at, MaterialValueKind kind = MaterialValueKind.Number) => all.Add(new(table, key, kind, start, at));
        Add("General", "Color", null, (m, _) => m.Field("Color"), MaterialValueKind.Colour);
        Add("Damping Parameters", "VisMass", 0, (m, _) => m.Field("Damping")?.Field("ViscousMass"));
        Add("Damping Parameters", "VisStiff", 0, (m, _) => m.Field("Damping")?.Field("ViscousStiff"));
        Func<Value, string, Value?> Concrete(string field) => (m, _) => m.Field("Concrete")?.Field(field);
        Func<Value, string, Value?> ConcreteAt(int at) => (m, _) => m.Field("Concrete")?.Items is { } c && c.Count > at ? c[at] : null;
        Add("Concrete Data", "LtWtConc", 0, Concrete("IsLightweight"), MaterialValueKind.YesNo);
        Add("Concrete Data", "LtWtFact", 1, Concrete("LightweightFactor"));
        Add("Concrete Data", "IsUserFr", 0, Concrete("IsUserFr"), MaterialValueKind.YesNo);
        Add("Concrete Data", "UserFr", null, Concrete("UserFr"));
        Add("Concrete Data", "FAngle", 0, ConcreteAt(20));
        Add("Concrete Data", "DAngle", 0, ConcreteAt(21));
        // The user time dependence's A, B and Ho, beside the code (1, 1 and 0.1 m, or 4 in, in every file seen).
        void Code(string table, string field, params (string Key, int At, double? Start)[] values)
        {
            foreach (var (key, at, start) in values) Add("Time Dependence - " + table, key, start, (m, _) => m.Field("Concrete")?.Field(field)?.Items is { } c && c.Count > at ? c[at] : null);
        }
        Code("ACI 209R-92", "ACI209", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("A", 2, 2.3), ("Beta", 3, 0.92), ("Slump", 5, null), ("FineAgg", 6, 50), ("AirContent", 7, 6), ("CementCont", 8, 700));
        // The lists of the codes and what of a concrete follows time, as ETABS 23.2 saved one concrete of each code (TD1, 2027-01-01). What it did not save
        // there (the strengths and classes between, Type I and III, Interior) is SAP2000's number, whose records of these codes are the same ones.
        void Word(string table, string key, double start, Func<Value, string, Value?> at, params (long, string)[] words) => all.Add(new(table, key, MaterialValueKind.Word, start, at) { Words = words });
        Func<Value, string, Value?> CodeAt(string field, int at) => (m, _) => m.Field("Concrete")?.Field(field)?.Items is { } c && c.Count > at ? c[at] : null;
        (long, string)[] strengths = [(1, "32.5N"), (2, "32.5R"), (3, "42.5N"), (4, "42.5R"), (5, "52.5N"), (6, "52.5R")], environments = [(1, "Arid"), (2, "Interior"), (3, "Temperate Inland"), (4, "Tropical/Near-coastal")];
        Word("Concrete Data", "TimeType", 1, Concrete("TimeDepType"), [.. TimeCodes.Select(t => (t.Number, t.Form))]);
        foreach (var (flag, at, factor, factorAt) in new[] { ("TimeE", 11, "EFact", 42), ("TimeCreep", 13, "CreepFact", 43), ("TimeShrink", 18, "ShrinkFact", 44) })
        {
            Add("Concrete Data", flag, 0, ConcreteAt(at), MaterialValueKind.YesNo);
            Add("Concrete Data", factor, 1, ConcreteAt(factorAt));
        }
        Word("Concrete Data", "CreepType", 0, CodeAt("Creep", 0), (0, "Full Integration"), (1, "Dirichlet Series"));
        Add("Concrete Data", "CreepTerms", 10, CodeAt("Creep", 1));
        Word("Time Dependence - ACI 209R-92", "CuringType", 1, CodeAt("ACI209", 4), (1, "Moist"), (2, "Steam"));
        Word("Time Dependence - CEB-FIP 2010", "CementType", 3, CodeAt("CEBFIP2010", 2), strengths);
        Word("Time Dependence - CEB-FIP 2010", "LtwtGrade", 1, CodeAt("CEBFIP2010", 3), (1, "LC8 to LC16"), (2, "LC20 to LC80"));
        Word("Time Dependence - Eurocode 2-2004", "LtwtGrade", 2, CodeAt("EC2", 3), (1, "LC 16/18 and lower"), (2, "LC 20/22 and higher"));
        Word("Time Dependence - Eurocode 2-2004", "CementType", 1, CodeAt("EC2", 2), (1, "Class R"), (2, "Class N"), (3, "Class S"));
        Word("Time Dependence - GL2000", "CementType", 2, CodeAt("GL2000", 2), (1, "Type I"), (2, "Type II"), (3, "Type III"), (0, "User Defined"));
        Word("Time Dependence - NZS 3101-2006", "CementType", 3, CodeAt("NZS3101", 5), strengths);
        Word("Time Dependence - AS 3600-2009", "Environment", 3, CodeAt("AS3600", 1), environments);
        Word("Time Dependence - AS 3600-2018", "Environment", 3, CodeAt("AS3600b", 1), environments);
        Code("CEB-FIP 90", "CEBFIP90", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("BetaSC", 2, 5), ("CementCoeff", 3, 0.25));
        Code("CEB-FIP 2010", "CEBFIP2010", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("LtwtDensity", 4, 2200));
        Code("Eurocode 2-2004", "EC2", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("LtwtDensity", 4, 2200));
        Code("GL2000", "GL2000", ("RelHumid", 0, 50), ("ShrinkStart", 1, 0), ("StrDevParam", 3, 0.4), ("Correction", 4, 0.75));
        Code("NZS 3101-2006", "NZS3101", ("RelHumid", 0, 50), ("CreepCoeff", 1, 4.2), ("AggTypeFact", 2, 1), ("DryShrink", 3, 0.0008), ("DeltaF", 4, 10));
        foreach (var (table, field) in new[] { ("AS 3600-2009", "AS3600"), ("AS 3600-2018", "AS3600b") })
            Code(table, field, ("CreepCoeff", 0, 4.2), ("DryShrink", 2, 0.0008), ("CompFactA", 3, 2.3), ("CompFactB", 4, 0.92));
        void Hysteresis(string table, string key, int at, double start, MaterialValueKind kind = MaterialValueKind.Number, int inner = -1) =>
            Add("Hysteresis Parameters - " + table, key, start, (m, type) => MaterialHysteresisItem(m, type, at) is { } v ? inner < 0 ? v : v.Items is { } i && i.Count > inner ? i[inner] : null : null, kind);
        foreach (var (key, at, start) in new[] { ("Alpha1", 0, 10.0), ("Alpha2", 1, 10), ("Beta1", 2, 0.7), ("Beta2", 3, 0.7), ("Eta", 4, 0) }) Hysteresis("Pivot", key, at, start);
        Hysteresis("BRB Hardening", "IsSymmetric", 6, 1, MaterialValueKind.YesNo);
        Hysteresis("Degrading", "IsSymmetric", 9, 1, MaterialValueKind.YesNo);
        Hysteresis("Degrading", "StiffWtFac", 10, 0);
        Hysteresis("Degrading", "LrgSmlWtFac", 11, 0);
        string[] brb = ["TensHardFac", "TensMaxPDef", "TensAccPDef", "TensProAcc", "CompHardFac", "CompMaxPDef", "CompAccPDef", "CompProAcc"];
        string[] degrading = ["Tensf0", "Tensf1", "Tensf2", "Tensx1", "Tensx2", "TensADWtFac", "Compf0", "Compf1", "Compf2", "Compx1", "Compx2", "CompADWtFac"];
        double[] slowly = [1, 1, 1, 5, 10, 0];
        for (var i = 0; i < brb.Length; i++) all.Add(new("Hysteresis Parameters - BRB Hardening", brb[i], MaterialValueKind.Number, null, InnerAt(5, i)));
        for (var i = 0; i < degrading.Length; i++) all.Add(new("Hysteresis Parameters - Degrading", degrading[i], MaterialValueKind.Number, slowly[i % 6], InnerAt(8, i)));
        return all;
        static Func<Value, string, Value?> InnerAt(int at, int inner) => (m, type) => MaterialHysteresisItem(m, type, at)?.Items is { } i && i.Count > inner ? i[inner] : null;
    }

    /// <summary>The value a form's field stands for (a colour by its name, Yes as 1), or null when it is none.</summary>
    internal static double? MaterialValueOf(MaterialPlace place, string text) => place.Kind switch
    {
        MaterialValueKind.Colour => EdbModel.ColourNames.Where(kv => kv.Value.Equals(text, StringComparison.OrdinalIgnoreCase)).Select(kv => (double?)kv.Key).FirstOrDefault()
            ?? (int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var rgb) ? rgb : null),
        MaterialValueKind.Word => place.Words.Where(w => w.Word.Equals(text, StringComparison.OrdinalIgnoreCase)).Select(w => (double?)w.Number).FirstOrDefault(),
        MaterialValueKind.YesNo => text is "Yes" ? 1 : text is "No" ? 0 : null,
        _ => CsiProMax.E2k.E2kText.TryNumber(text, out var v) ? v : null,
    };

    /// <summary>A held value as the form words it.</summary>
    internal static string MaterialTextOf(MaterialPlace place, double value) => place.Kind switch
    {
        MaterialValueKind.YesNo => value != 0 ? "Yes" : "No",
        MaterialValueKind.Word when place.Words.Any(w => w.Number == value) => place.Words.First(w => w.Number == value).Word,
        _ => CsiProMax.E2k.E2kText.Number(value),
    };

    /// <summary>What the file holds at that place of a material.</summary>
    internal static double? MaterialValueAt(ProgramModel model, string name, string type, MaterialPlace place) =>
        MaterialIn(model, name) is { } m && place.At(m, type) is { } v ? v.Kind == Kind.Double ? v.Double : v.Number : null;

    internal void SetMaterialValueAt(string name, string type, MaterialPlace place, double value)
    {
        var at = place.At(MaterialNamed(name), type) ?? throw NoTemplate($"{place.Key} of material {name}");
        if (at.Kind == Kind.Double) SetDouble(at, value); else at.Number = (long)value;
        Changed();
    }

    /// <summary>A concrete's own curves (time dependent type User) as rows of ETABS's tables, the scaling's a, b and ho on each row.</summary>
    internal static Dictionary<string, List<Dictionary<string, string>>> UserTimeDependence(ProgramModel model, string name)
    {
        var tables = new Dictionary<string, List<Dictionary<string, string>>>();
        if (MaterialIn(model, name)?.Field("Concrete") is not { Items: { Count: > 39 } own } concrete || concrete.Field("TimeDepType")?.Number != 0 || concrete.Field("User") is not { Items: not null } user) return tables;
        static string N(Value v) => CsiProMax.E2k.E2kText.Number(v.Double);
        void Add(string table, IEnumerable<Dictionary<string, string>> rows) { if (rows.ToList() is { Count: > 0 } r) tables["Time Dependence - User " + table] = r; }
        if (user.Field("Stiffness")?.Items is [_, var stiff]) Add("Stiffness", (stiff.Items ?? []).Select(p => new Dictionary<string, string> { ["Age"] = N(p.Field("Time")!), ["Multiplier"] = N(p.Field("Value")!) }));
        if (user.Field("Shrinkage")?.Items is [var a, var b, var ho, _, var shrink]) Add("Shrinkage", (shrink.Items ?? []).Select(p => new Dictionary<string, string> { ["A"] = N(a), ["B"] = N(b), ["Ho"] = N(ho), ["Age"] = N(p.Field("Time")!), ["ShrinkStrn"] = N(p.Field("Value")!) }));
        Add("Creep", (user.Field("Creep")?.Items ?? []).SelectMany(c => (c.Items![2].Items ?? []).Select(p => new Dictionary<string, string> { ["A"] = N(own[37]), ["B"] = N(own[38]), ["Ho"] = N(own[39]), ["AgeAtLoad"] = N(c.Items[0]), ["Days"] = N(p.Field("Time")!), ["CreepCoeff"] = N(p.Field("Value")!) })));
        return tables;
    }

    /// <summary>A user time dependence's points (Stiffness: age and multiplier; Shrinkage: age and strain; Creep: days and
    /// coefficient for one age at loading), in place of the ones the material has.</summary>
    internal void SetUserTimeDependence(string name, string table, IReadOnlyList<Dictionary<string, string>> rows)
    {
        var user = MaterialNamed(name).Field("Concrete")?.Field("User") ?? throw NoTemplate($"the user time dependence of material {name}");
        double? Of(Dictionary<string, string> r, string key) => r.TryGetValue(key, out var t) && t.Length > 0 ? CsiProMax.E2k.E2kText.TryNumber(t, out var v) ? v : throw Refused($"{key} of {t} on material {name}") : null;
        void Points(Value list, Value count, IEnumerable<(double, double)> points)
        {
            // A concrete that never had its own curve has no point to take after: a point is made as ETABS 23.2 writes one (TD-USR, 2027-01-01).
            static Value D(string field, double v) { var x = new Value { Kind = Kind.Double, Name = field, Bytes = new byte[8] }; SetDouble(x, v); return x; }
            list.Items = [.. points.Select(p => new Value { Kind = Kind.Record, Class = "S_TimeDependentConcreteUserCurvePoint", Format = 1, Items = [D("Time", p.Item1), D("Value", p.Item2)] })];
            count.Number = list.Items.Count;
        }
        List<(double, double)> Pairs(IEnumerable<Dictionary<string, string>> of, string x, string y)
        {
            var given = of.Where(r => Of(r, x) is not null || Of(r, y) is not null).ToList();
            if (given.Any(r => Of(r, x) is null || Of(r, y) is null)) throw Refused($"a point of {table} on material {name} with only one of {x} and {y}");
            return [.. given.Select(r => (Of(r, x)!.Value, Of(r, y)!.Value)).OrderBy(p => p.Item1)];
        }
        if (table.EndsWith("Stiffness", StringComparison.Ordinal))
        {
            var s = user.Field("Stiffness")!.Items!;
            if (Pairs(rows, "Age", "Multiplier") is { Count: > 0 } p) Points(s[1], s[0], p);
        }
        else if (table.EndsWith("Shrinkage", StringComparison.Ordinal))
        {
            var s = user.Field("Shrinkage")!.Items!;
            foreach (var (key, at) in new[] { ("A", 0), ("B", 1), ("Ho", 2) }) if (rows.Select(r => Of(r, key)).FirstOrDefault(v => v is not null) is { } v) SetDouble(s[at], v);
            if (Pairs(rows, "Age", "ShrinkStrn") is { Count: > 0 } p) Points(s[4], s[3], p);
        }
        else
        {
            // The creep's A, B and Ho stand beside the code: the concrete's three numbers before its modulus of rupture.
            var concrete = MaterialNamed(name).Field("Concrete")!.Items!;
            foreach (var (key, at) in new[] { ("A", 37), ("B", 38), ("Ho", 39) }) if (rows.Select(r => Of(r, key)).FirstOrDefault(v => v is not null) is { } v) SetDouble(concrete[at], v);
            var list = user.Field("Creep")!;
            var made = new List<Value>();
            foreach (var g in rows.GroupBy(r => Of(r, "AgeAtLoad")).OrderBy(g => g.Key ?? 0))
                if (Pairs(g, "Days", "CreepCoeff") is { Count: > 0 } p)
                {
                    var age = new Value { Kind = Kind.Double, Bytes = new byte[8] };
                    SetDouble(age, g.Key ?? 1);
                    var c = new Value { Kind = Kind.Record, Class = "S_TimeDependentConcreteUserCreep", Format = 1, Items = [age, new Value { Kind = Kind.Int32 }, new Value { Kind = Kind.List }] };
                    Points(c.Items![2], c.Items[1], p);
                    made.Add(c);
                }
            if (made.Count > 0) { list.Items = made; user.Items![2].Number = made.Count; }
        }
        Changed();
    }
}
