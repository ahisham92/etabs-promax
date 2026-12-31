using System.Globalization;
using CsiProMax.E2k;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000's pushover parameter sets (Define > Pushover Parameter Sets), as SAP2000 26.3 saved them on 2026-12-31 (NPQ5 U02 and NPQ6 V01): five lists, one a kind, in the
/// model's hinge block. A set's own row is in its kind's table; its axis data and, for two kinds, its soil-structure interaction are in tables the kinds share.
/// Until then the Engine kept them beside the .SDB, and a model that had one did not open.
/// </summary>
static class SapPushover
{
    const string P = "PUSHOVER PARAMETERS - ", Axis = P + "AXIS DATA", Ssi = P + "FEMA440 SOIL STRUCTURE INTERACTION";

    /// <summary>A field: its place in the record, what it is, SAP2000's own value where nothing is given (in metres), and the field and word it is shown with.</summary>
    sealed record Field(string Name, string Usual, string? With = null, string? Word = null, (long Number, string Word)[]? Words = null)
    {
        public bool Colour => Name.EndsWith("Color", StringComparison.Ordinal);
        /// <summary>A length (1) in the model's unit; a velocity is one too.</summary>
        public bool Length => Name is "EffSize" or "Embedment" or "SWaveVel";
        /// <summary>Damp1 to Damp4, Period1 to Period4: one list in the record.</summary>
        public (string List, int At)? InList => Name[^1] is >= '1' and <= '4' && Name[..^1] is "Damp" or "Period" or "DuctRatio" ? (Name[..^1] + "s", Name[^1] - '1') : null;
    }

    static readonly (long, string)[] YesNo = [(0, "No"), (1, "Yes")], Axes = [(0, "Sa-Sd"), (1, "Sa-T"), (2, "Sd-T")], Classes = [(1, "A"), (2, "B"), (3, "C"), (4, "D"), (5, "E")], Behaviours = [(0, "A"), (1, "B"), (2, "C"), (3, "User")];
    /// <summary>What the Engine's form said before SAP2000's own words were seen; a model saved then may still have them.</summary>
    static readonly Dictionary<string, string> Old = new(StringComparer.OrdinalIgnoreCase)
    {
        ["User Coeffs"] = "ATC40", ["FEMA 356 General Response Spectrum"] = "FEMA356", ["ASCE 7-10 General Response Spectrum"] = "ASCE710",
        ["Force Displacement"] = "Force-Displ", ["FEMA440 Equivalent Linearization"] = "FEMA440EL", ["ASCE 41-13 NSP"] = "ASCE4113NSP",
    };

    static Field Yes(string name, string usual) => new(name, usual, Words: YesNo);
    static Field[] Demand(string own, params Field[] rest) => [new("DemandFrom", own, Words: [(0, own), (1, "Function")]), new("Function", "", "DemandFrom", "Function"), new("FuncSF", "1", "DemandFrom", "Function"), .. rest];
    static Field[] List(string name, params string[] usual) => [.. usual.Select((v, i) => new Field(name + (i + 1), v))];
    static Field[] User(string flag, params (string Name, string Usual)[] values) => [Yes(flag, "No"), .. values.Select(v => new Field(v.Name, v.Usual, flag, "Yes"))];
    static readonly Field[] Coefficients = Demand("ATC40", new("Ca", "0.4", "DemandFrom", "ATC40"), new("Cv", "0.4", "DemandFrom", "ATC40"));
    static Field[] General(string own) => Demand(own, new("FuncTs", "1", "DemandFrom", "Function"), new("Ss", "1", "DemandFrom", own), new("S1", "0.4", "DemandFrom", own), new("SiteClass", "D", "DemandFrom", own, Classes));
    static readonly Field[] Capacity = [Yes("PlotCap", "Yes"), new("CapColor", "Green")], BiLinear = [.. Capacity, Yes("PlotBiLin", "Yes"), new("BiLinColor", "Red")],
        Spectra = [.. Capacity, Yes("PlotDemand", "Yes"), new("DemandColor", "Red"), Yes("PlotLocus", "Yes"), new("LocusColor", "Yellow"), Yes("PlotPeriod", "Yes"), new("PeriodColor", "13882323")],
        Periods = List("Period", "0.5", "1", "1.5", "2");
    static readonly Field[] Soil = [Yes("KinEffects", "Yes"), new("EffSize", "21.336"), new("Embedment", "0"), new("SWaveVel", "609.6"), new("SWaveFact", "0.65"), Yes("FndDamp", "Yes"), new("BetaZero", "0.07")];

    /// <summary>One kind: its list in the model's hinge block, its class and format, the word the shared tables name it by, its table and fields.</summary>
    sealed record Of(string List, string Class, int Format, string Plot, string Table, bool TwoSpectra, bool HasSoil, Field[] Fields);
    static readonly Of[] All =
    [
        new("PushoverVD", "S_POParamVD", 1, "Force-Displ", P + "FORCE DISPLACEMENT", false, false, [new("CapColor", "Green")]),
        new("PushoverATC40", "S_POParamATC40", 1, "ATC40", P + "ATC40", true, false, [new("PlotAxes", "Sa-Sd", Words: Axes), .. Coefficients, new("AddDamp", "0.05"), new("StructType", "B", Words: Behaviours), new("BetaZero1", "25"), new("Kappa1", "0.67"), new("BetaZero2", "45"), new("Kappa2", "0.53"),
            .. Spectra, .. List("Damp", "0.05", "0.1", "0.15", "0.2"), .. Periods]),
        new("PushoverFEMA356", "S_POParamFEMA356", 1, "FEMA356", P + "FEMA356", false, false, [new("Beff", "0.05"), .. General("FEMA356"), .. User("UserC2", ("C2", "1")), .. User("UserC3", ("C3", "1")), .. User("UserCm", ("Cm", "1")), .. BiLinear]),
        new("PushoverFEMA440DM", "S_POParamFEMA440DM", 2, "ASCE4113NSP", P + "ASCE 41-13 NSP", false, true, [new("Beff", "0.05"), .. General("ASCE710"), new("Tl", "8", "DemandFrom", "ASCE710"), Yes("IncludeSSI", "No"), .. User("UserC2", ("C2", "1")), .. User("UserCm", ("Cm", "1")), .. BiLinear]),
        new("PushoverFEMA440EL", "S_POParamFEMA440EL", 1, "FEMA440EL", P + "FEMA440 EQUIVALENT LINEARIZATION", true, true, [new("PlotAxes", "Sa-Sd", Words: Axes), .. Coefficients, Yes("IncludeSSI", "No"), new("AddDamp", "0.05"),
            .. User("UserBeff", ("A", "4.2"), ("B", "-0.83"), ("C", "10"), ("D", "1.6"), ("E", "22"), ("F", "0.4")), .. User("UserTeff", ("G", "0.11"), ("H", "-0.018"), ("I", "0.09"), ("J", "0.14"), ("K", "0.77"), ("L", "0.05")),
            .. Spectra, .. List("DuctRatio", "1", "1.5", "2", "2.5"), .. Periods]),
    ];

    public static readonly SapSets.Kind[] Kinds = [.. All.Select(k => new SapSets.Kind(k.List, k.Class, "ParamName", "pushover parameter set", k.HasSoil ? [k.Table, Axis, Ssi] : [k.Table, Axis]) { Format = k.Format })];
    public static bool Is(SapSets.Kind kind) => Array.IndexOf(Kinds, kind) >= 0;
    /// <summary>The number a pushover named set has for each kind of parameter set (SAP2000 26.3's own, NPQ16, 2026-12-31). 4 is an older coefficient method SAP2000's table has no parameters for.</summary>
    static readonly (long Number, string Plot)[] Plots = [(0, "Force-Displ"), (1, "ATC40"), (2, "FEMA356"), (3, "FEMA440EL"), (5, "ASCE4113NSP")];
    public static long? PlotNumber(string word) => Array.Find(Plots, p => p.Plot.Equals(Now(word), StringComparison.OrdinalIgnoreCase)) is { Plot: not null } p ? p.Number : null;
    public static SapSets.Kind? KindOf(string word) => Array.FindIndex(All, k => k.Plot.Equals(Now(word), StringComparison.OrdinalIgnoreCase)) is >= 0 and var i ? Kinds[i] : null;
    public static (string Word, SapSets.Kind Kind)? OfNumber(long number) => Array.Find(Plots, p => p.Number == number) is { Plot: { } plot } ? (plot, KindOf(plot)!) : null;
    static Of The(SapSets.Kind kind) => All[Array.IndexOf(Kinds, kind)];

    /// <summary>A metre in the length of SAP2000's units, "KN, m, C".</summary>
    public static double Metre(string units) => units.Split(',').ElementAtOrDefault(1)?.Trim() switch { "mm" => 1000, "cm" => 100, "in" => 1 / 0.0254, "ft" => 1 / 0.3048, _ => 1 };

    static readonly string[] Four = ["BetaZero1", "Kappa1", "BetaZero2", "Kappa2"];
    /// <summary>What SAP2000's table shows for the structural behaviour types A, B and C whatever the record has; only User has values of its own (V01-push-1).</summary>
    static readonly (string Type, string[] Values)[] Behaviour = [("A", ["16.25", "1", "45", "0.77"]), ("B", ["25", "0.67", "45", "0.53"]), ("C", ["16.25", "0.33", "45", "0.33"])];

    static string At(IReadOnlyDictionary<string, string> r, string k) => r.GetValueOrDefault(k) ?? "";
    public static string Now(string word) => Old.GetValueOrDefault(word) ?? word;
    /// <summary>Whether a row of a shared table is of this kind.</summary>
    public static bool Mine(SapSets.Kind kind, int table, Dictionary<string, string> row) => table == 0 || Now(At(row, "PlotType")).Equals(The(kind).Plot, StringComparison.OrdinalIgnoreCase);

    /// <summary>The fields of the axis data: what is drawn across and up, with SAP2000's own titles.</summary>
    static (string Across, string Up, string AcrossTitle, string UpTitle) Drawn(Of k, Dictionary<string, string> general) => !k.TwoSpectra ? ("Displ", "Force", "Displacement", "Base Reaction") : At(general, "PlotAxes") switch
    {
        "Sa-T" => ("Period", "Sa", "Spectral Displacement", "Spectral Acceleration - g"), // the same titles whatever is drawn (V01-push-1)
        "Sd-T" => ("Period", "Displ", "Spectral Displacement", "Spectral Acceleration - g"),
        _ => ("Displ", "Sa", "Spectral Displacement", "Spectral Acceleration - g"),
    };

    /// <summary>The set's rows as SAP2000 shows them: its own value where nothing is given, and a value that is not in use left out.</summary>
    public static SapSets.Set Full(SapSets.Set set, double metre)
    {
        var k = The(set.Kind);
        Dictionary<string, string> Row(IEnumerable<Field> fields, Dictionary<string, string> given, params string[] keys)
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in keys) r[key] = key == "PlotType" ? k.Plot : set.Name;
            foreach (var f in fields)
            {
                if (f.With is not null && !At(r, f.With).Equals(f.Word, StringComparison.OrdinalIgnoreCase)) continue;
                var v = Now(At(given, f.Name));
                if (v.Length == 0) v = f.Length ? E2kText.Number(Number(f.Usual) * metre) : f.Usual;
                if (f.Words is { } words && Array.Find(words, w => w.Word.Equals(v, StringComparison.OrdinalIgnoreCase)).Word is { } own) v = own;
                if (v.Length > 0) r[f.Name] = v;
            }
            return r;
        }
        var general = Row(k.Fields, set.General, "ParamName");
        if (At(general, "IncludeSSI") == "No") general.Remove("IncludeSSI"); // SAP2000's table shows it only where it is Yes
        if (Array.Find(Behaviour, b => b.Type.Equals(At(general, "StructType"), StringComparison.OrdinalIgnoreCase)) is { Type: not null } fixedOnes)
            foreach (var (name, i) in Four.Select((n, i) => (n, i))) general[name] = fixedOnes.Values[i];
        var rows = new List<(int, Dictionary<string, string>)> { (0, general) };
        var (across, up, acrossTitle, upTitle) = Drawn(k, general);
        rows.Add((1, Row([new(across + "Min", "0"), new(across + "Max", "0"), new(up + "Min", "0"), new(up + "Max", "0"), new("HorizLabel", acrossTitle), new("VertLabel", upTitle), new("Note", "")], set.Of(1).FirstOrDefault() ?? [], "PlotType", "ParamName")));
        if (k.HasSoil && At(general, "IncludeSSI") == "Yes") rows.Add((2, Row(Soil, set.Of(2).FirstOrDefault() ?? [], "PlotType", "ParamName")));
        return new(set.Kind, set.Name, rows);
    }

    static double Number(string v) => E2kText.TryNumber(v, out var d) ? d : double.NaN;
    static long? Colour(string word) => SdbModel.Colors.FirstOrDefault(kv => kv.Value.Equals(word, StringComparison.OrdinalIgnoreCase)) is { Value: not null } kv ? kv.Key : EdbEdits.ColourNumber(word);

    /// <summary>Whether every value is one SAP2000 has a place for.</summary>
    public static bool Fits(SapSets.Set set, Func<string, HashSet<string>> functions)
    {
        var k = The(set.Kind);
        bool Good(Field f, string v) => v.Length == 0 || (f.Words is { } words ? Array.Exists(words, w => w.Word.Equals(v, StringComparison.OrdinalIgnoreCase)) : f.Name == "Function" ? functions("Name").Contains(v) : f.Colour ? Colour(v) is not null : double.IsFinite(Number(v)));
        return k.Fields.All(f => Good(f, Now(At(set.General, f.Name)))) && set.Rows.Count(r => r.Table == 1) <= 1 && set.Of(1).All(r => r.All(x => x.Key is "PlotType" or "ParamName" or "HorizLabel" or "VertLabel" or "Note" || double.IsFinite(Number(x.Value)))) && set.Rows.Count(r => r.Table == 2) <= 1 && set.Of(2).All(r => Soil.All(f => Good(f, At(r, f.Name))));
    }

    /// <summary>A record as rows, or null when it holds a number no save showed.</summary>
    public static SapSets.Set? Read(SapSets.Kind kind, Value v, Func<long, string?> function)
    {
        var k = The(kind);
        var ok = true;
        string Get(Field f)
        {
            if (f.InList is { } list) return v.Field(list.List)?.Items is { } l && l.Count > list.At ? E2kText.Number(l[list.At].Double) : "";
            var at = v.Field(f.Name)!;
            if (f.Words is { } words) { var word = Array.Find(words, w => w.Number == at.Number).Word; ok &= word is not null; return word ?? ""; }
            if (f.Name == "Function") return at.Number == 0 ? "" : function(at.Number) ?? "";
            if (f.Colour) return SdbModel.Colors.GetValueOrDefault(at.Number) ?? at.Number.ToString(CultureInfo.InvariantCulture);
            return E2kText.Number(at.Double);
        }
        var name = v.Field("Name")!.Text;
        var general = k.Fields.ToDictionary(f => f.Name, Get, StringComparer.OrdinalIgnoreCase);
        var rows = new List<(int, Dictionary<string, string>)> { (0, general) };
        if (v.Field("Axis") is { Items: not null } a)
        {
            var (across, up, _, _) = Drawn(k, general);
            rows.Add((1, new(StringComparer.OrdinalIgnoreCase) { [across + "Min"] = E2kText.Number(a.Field("HorizMin")!.Double), [across + "Max"] = E2kText.Number(a.Field("HorizMax")!.Double), [up + "Min"] = E2kText.Number(a.Field("VertMin")!.Double),
                [up + "Max"] = E2kText.Number(a.Field("VertMax")!.Double), ["HorizLabel"] = a.Field("HorizLabel")!.Text, ["VertLabel"] = a.Field("VertLabel")!.Text, ["Note"] = a.Field("Note")!.Text }));
        }
        if (k.HasSoil) rows.Add((2, Soil.ToDictionary(f => f.Name, Get, StringComparer.OrdinalIgnoreCase)));
        return ok ? Full(new(kind, name, rows), 1) : null;
    }

    /// <summary>Writes a set into its record, a blank one or the file's own of that name.</summary>
    public static void Write(SapSets.Set given, Value v, bool made, double metre, Func<string, long> function, Func<string, Value> blank)
    {
        var (set, k) = (Full(given, metre), The(given.Kind));
        v.Items![0].Number = 1;
        SdbEdits.SetText(v.Field("Name")!, set.Name);
        static void Real(Value at, double d) => at.Bytes = BitConverter.GetBytes(d);
        void Put(Field f, string word)
        {
            // What a set does not use keeps what the file has; a new record gets SAP2000's own.
            if (word.Length == 0) { if (!made) return; word = f.Length ? E2kText.Number(Number(f.Usual) * metre) : f.Usual; }
            if (f.InList is { } list)
            {
                var holder = v.Field(list.List)!;
                if (holder.Items is not { Count: 4 }) SdbEdits.Fill(holder, [.. Enumerable.Range(0, 4).Select(_ => new Value { Kind = RecordLayouts.Kind.Double, Bytes = new byte[8] })]);
                Real(holder.Items![list.At], Number(word));
                return;
            }
            var at = v.Field(f.Name)!;
            if (f.Words is { } words) at.Number = Array.Find(words, w => w.Word.Equals(word, StringComparison.OrdinalIgnoreCase)).Number;
            else if (f.Name == "Function") at.Number = word.Length == 0 ? 0 : function(word);
            else if (f.Colour) at.Number = Colour(word) ?? 0;
            else Real(at, Number(word));
        }
        var fixedType = Array.Exists(Behaviour, b => b.Type == At(set.General, "StructType"));
        foreach (var f in k.Fields) Put(f, fixedType && Four.Contains(f.Name) ? "" : f.Name == "IncludeSSI" && At(set.General, f.Name).Length == 0 ? "No" : At(set.General, f.Name));
        var axis = v.Field("Axis")!;
        if (axis.Items is null)
        {
            var empty = blank("S_POAxisData");
            v.Items[v.Items.IndexOf(axis)] = axis = new Value { Kind = RecordLayouts.Kind.Record, Name = axis.Name, Class = empty.Class, Format = empty.Format, Items = empty.Items };
        }
        var (across, up, _, _) = Drawn(k, set.General);
        var row = set.Of(1).First();
        foreach (var (place, field) in new[] { ("HorizMin", across + "Min"), ("HorizMax", across + "Max"), ("VertMin", up + "Min"), ("VertMax", up + "Max") }) Real(axis.Field(place)!, Number(At(row, field)));
        foreach (var place in new[] { "HorizLabel", "VertLabel", "Note" }) SdbEdits.SetText(axis.Field(place)!, At(row, place));
        if (k.HasSoil) { var soil = set.Of(2).FirstOrDefault() ?? []; foreach (var f in Soil) Put(f, At(soil, f.Name)); }
    }
}
