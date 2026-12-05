namespace CsiProMax.ProgramFiles;

/// <summary>
/// Functions as ETABS 23.2 saved them (batch I, 2026-12-05: I03 time histories, I04 code spectra, I05 power spectral
/// density and steady state, each a copy of 00-base with the functions added through ETABS's own tables). A new function
/// is ETABS's user function of its kind (UnifTH, UnifRS, UnifPSD, UnifSS in 00-base) with the code number in field 4, its
/// values, and its points or none: ETABS keeps each code's and type's values at fixed places of the one record and works
/// the curve out itself. Places in the record's raw middle (fields 12 on and 113 on, which the layout reads as eight-byte
/// blocks) are counted in bytes from the start of that run, as the saves showed them.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Function types (field 3) and the codes of field 4 seen in ETABS 23.2's saves.</summary>
    public const int SpectrumFunction = 1, HistoryFunction = 2, PsdFunction = 3, SteadyFunction = 4;
    const int FuncTypeField = 3, FuncCodeField = 4, DampField = 9, RunA = 12, RunB = 113, RunBEnd = 159;

    /// <summary>A function of the user's: its points (time, period or frequency and value), and for a spectrum its
    /// damping ratio. Added as a copy of the model's last user function of that type, or, when <paramref name="replace"/>,
    /// the points of that function set anew.</summary>
    public void SetUserFunction(string name, int type, IReadOnlyList<(double X, double Y)> points, double? damping = null, bool replace = false)
    {
        if (type is < SpectrumFunction or > SteadyFunction) throw Refused($"function type {type}");
        if (points.Count < 1 || points.Zip(points.Skip(1)).Any(p => p.Second.X < p.First.X)) throw Refused($"function {name} with no points or points not in order");
        var functions = FunctionRecords();
        var record = functions.FirstOrDefault(f => f.Field("Name")?.Text == name);
        if (record is not null && !replace) throw Refused($"a second function named {name}");
        if (record is null)
        {
            var template = functions.LastOrDefault(f => Is(f, "Function", 13) && f.Items![FuncTypeField].Number == type && f.Items[FuncCodeField].Number == UserSpectrum
                && f.Items[FPairs].Items is { Count: > 0 } list && list.All(p => Is(p, "TimeValuePair", 2)))
                ?? throw NoTemplate($"a user function of type {type} of format 13 with its points");
            record = Fresh(template);
            SetText(record.Field("Name")!, name);
            functions.Add(record);
        }
        else if (!Is(record, "Function", 13) || record.Items![FuncTypeField].Number != type || record.Items[FuncCodeField].Number != UserSpectrum)
            throw Refused($"new points for {name}, which is not a user function of that type");
        SetPoints(record, points, functions);
        if (type == SpectrumFunction && damping is { } dr) SetDouble(record.Items![DampField], dr);
        if (type == HistoryFunction) FillHistoryBlocks(functions);
        Changed();
    }

    /// <summary>The values of a generated time history or a code spectrum, by ETABS's table field names (I03, I04).</summary>
    public sealed record FunctionCode(int Type, int Code, string Words);

    /// <summary>Time history types and spectrum codes known from ETABS 23.2's saves, by their table.</summary>
    public static readonly IReadOnlyDictionary<string, FunctionCode> FunctionCodes = new Dictionary<string, FunctionCode>(StringComparer.OrdinalIgnoreCase)
    {
        ["Functions - Time History - Sine"] = new(HistoryFunction, 2, "SINE"),
        ["Functions - Time History - Ramp"] = new(HistoryFunction, 4, "RAMP"),
        ["Functions - Time History - Triangular"] = new(HistoryFunction, 6, "TRIANGULAR"),
        ["Functions - Time History - User Periodic"] = new(HistoryFunction, 7, "USERPERIODIC"),
        ["Functions - Response Spectrum - UBC 97"] = new(SpectrumFunction, 3, "UBC97"),
        ["Functions - Response Spectrum - ASCE7-16"] = new(SpectrumFunction, 44, "ASCE716"),
        ["Functions - Response Spectrum - Eurocode8-2004"] = new(SpectrumFunction, 15, "EUROCODE8-2004"),
    };

    /// <summary>Adds (or sets anew) a generated time history or a code spectrum from its table's values. Sine (I03): period
    /// at byte 241 of the run from field 113, steps per cycle 249, cycles 253, amplitude 257; ramp: ramp time 289,
    /// amplitude 297, maximum time 305; triangular: period 341, cycles 349, amplitude 353; user periodic: cycles 361 and
    /// its points. UBC 97 (I04): Ca at byte 2 and Cv 10 of the run from field 12. ASCE 7-16: Ss, S1, TL, site class, Fa,
    /// Fv in fields 101-106 (Fa and Fv as the form gives them). Eurocode 8 2004: ag 64, country 65 (1 CEN Default),
    /// direction 66 (1 horizontal, 2 vertical), spectrum type 67, ground type 68 (1 A to 5 E), vertical ratio 70, q 75.
    /// Any other value of the table is refused by its name.</summary>
    public void SetCodedFunction(string name, string table, IReadOnlyDictionary<string, string> v, IReadOnlyList<(double X, double Y)>? points = null, bool replace = false)
    {
        if (!FunctionCodes.TryGetValue(table, out var code)) throw Refused($"a function of the table {table}");
        var functions = FunctionRecords();
        var record = functions.FirstOrDefault(f => f.Field("Name")?.Text == name);
        if (record is not null && !replace) throw Refused($"a second function named {name}");
        if (record is null)
        {
            var template = functions.LastOrDefault(f => Is(f, "Function", 13) && f.Items![FuncTypeField].Number == code.Type && f.Items[FuncCodeField].Number == UserSpectrum
                && f.Items[FPairs].Items is { Count: > 0 } list && list.All(p => Is(p, "TimeValuePair", 2)))
                ?? throw NoTemplate($"a user function of type {code.Type} of format 13 with its points");
            record = Fresh(template);
            SetText(record.Field("Name")!, name);
            functions.Add(record);
        }
        else if (!Is(record, "Function", 13) || record.Items![FuncTypeField].Number != code.Type) throw Refused($"{name} as another kind of function");
        var g = record.Items!;
        g[FuncCodeField].Number = code.Code;
        double D(string key) => v.TryGetValue(key, out var s) && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
            ? x : throw Refused($"function {name} without a number for {key}");
        var run = Run(g, RunB, RunBEnd);
        Array.Clear(run, 241, run.Length - 241);
        switch (code.Words)
        {
            case "SINE":
                Put(run, 241, D("Period")); Put(run, 249, checked((int)D("StepsPerCyc"))); Put(run, 253, checked((int)D("NumCycles"))); Put(run, 257, D("Amplitude"));
                break;
            case "RAMP":
                Put(run, 289, D("RampTime")); Put(run, 297, D("Amplitude")); Put(run, 305, D("MaxTime"));
                break;
            case "TRIANGULAR":
                Put(run, 341, D("Period")); Put(run, 349, checked((int)D("NumCycles"))); Put(run, 353, D("Amplitude"));
                break;
            case "USERPERIODIC":
                Put(run, 361, checked((int)D("NumCycles")));
                break;
        }
        SetRun(g, RunB, RunBEnd, run);
        if (code.Words == "USERPERIODIC") SetPoints(record, points is { Count: > 0 } p ? p : throw Refused($"user periodic function {name} without points"), functions);
        else { record.Field("NPoints")!.Number = 0; g[FPairs].Items = null; }
        if (code.Type == SpectrumFunction)
        {
            SetDouble(g[DampField], D("DampRatio"));
            var a = Run(g, RunA, RunA + 2);
            Array.Clear(a);
            if (code.Words == "UBC97") { Put(a, 2, D("Ca")); Put(a, 10, D("Cv")); }
            SetRun(g, RunA, RunA + 2, a);
            if (code.Words == "ASCE716")
            {
                var site = Array.IndexOf(SiteClasses, v.GetValueOrDefault("SiteClass") ?? "");
                if (site < 1) throw Refused($"function {name} with site class {v.GetValueOrDefault("SiteClass")}");
                SetDouble(record.Field("Ss")!, D("Ss")); SetDouble(record.Field("S1")!, D("S1")); SetDouble(record.Field("TL")!, D("TL"));
                record.Field("SiteClass")!.Number = site;
                SetDouble(record.Field("Fa")!, D("Fa")); SetDouble(record.Field("Fv")!, D("Fv"));
            }
            if (code.Words == "EUROCODE8-2004")
            {
                if ((v.GetValueOrDefault("Country") ?? "") != "CEN Default") throw Refused($"function {name} with country {v.GetValueOrDefault("Country")}; CEN Default is proven");
                var vertical = (v.GetValueOrDefault("Direction") ?? "") switch { "Horizontal" => false, "Vertical" => true, var x => throw Refused($"function {name} with direction {x}") };
                g[65].Number = 1;
                g[66].Number = vertical ? 2 : 1;
                SetDouble(g[64], D("Ag"));
                SetDouble(g[75], D("q"));
                if (vertical) SetDouble(g[70], D("AvgOverAg"));
                else
                {
                    var ground = Array.IndexOf(SiteClasses, v.GetValueOrDefault("GroundType") ?? "");
                    if (ground is < 1 or > 5) throw Refused($"function {name} with ground type {v.GetValueOrDefault("GroundType")}");
                    g[67].Number = checked((int)D("SpecType"));
                    g[68].Number = ground;
                }
            }
        }
        if (code.Type == HistoryFunction) FillHistoryBlocks(functions);
        Changed();
    }

    static readonly string[] SiteClasses = ["", "A", "B", "C", "D", "E", "F"];

    List<Value> FunctionRecords() => Model.Section(LoadsSection).Items![FunctionList].Items ?? throw NoTemplate("the function list");

    void SetPoints(Value record, IReadOnlyList<(double X, double Y)> points, List<Value> functions)
    {
        var like = record.Items![FPairs].Items?.FirstOrDefault(p => Is(p, "TimeValuePair", 2))
            ?? functions.SelectMany(f => f.Items is { Count: > FPairs } i && i[FPairs].Items is { } l ? l : []).FirstOrDefault(p => Is(p, "TimeValuePair", 2))
            ?? throw NoTemplate("a function point");
        record.Field("NPoints")!.Number = points.Count;
        record.Items[FPairs].Items = points.Select(p =>
        {
            var pair = Fresh(like);
            SetDouble(pair.Field("Time")!, p.X);
            SetDouble(pair.Field("Value")!, p.Y);
            return pair;
        }).ToList();
    }

    /// <summary>The same blocks ETABS 23.2 kept in fields 5 to 7 and 10 of every time history function (174 of series 3).</summary>
    static void FillHistoryBlocks(List<Value> functions)
    {
        foreach (var f in functions.Where(f => Is(f, "Function", 13) && f.Items![FuncTypeField].Number == HistoryFunction))
        {
            var g = f.Items!;
            if (g[10].Number != 0 && g[10].Number != 10) continue;
            g[5].Bytes = BitConverter.GetBytes(2L);
            g[6].Bytes = BitConverter.GetBytes(1.999159027354973E+37);
            g[7].Bytes = BitConverter.GetBytes(2.649013339E-314);
            g[10].Number = 10;
        }
    }

    /// <summary>The bytes of fixed fields <paramref name="from"/> to <paramref name="to"/>, one after another.</summary>
    internal static byte[] Run(List<Value> g, int from, int to)
    {
        var bytes = new List<byte>();
        for (var i = from; i <= to; i++) bytes.AddRange(FieldBytes(g[i]));
        return [.. bytes];
    }

    static void SetRun(List<Value> g, int from, int to, byte[] run)
    {
        var at = 0;
        for (var i = from; i <= to; i++)
        {
            var size = FieldBytes(g[i]).Length;
            var part = run[at..(at + size)];
            switch (g[i].Kind)
            {
                case RecordLayouts.Kind.Double or RecordLayouts.Kind.Single or RecordLayouts.Kind.Raw: g[i].Bytes = part; break;
                case RecordLayouts.Kind.Int32: g[i].Number = BitConverter.ToInt32(part); break;
                case RecordLayouts.Kind.Int64: g[i].Number = BitConverter.ToInt64(part); break;
                case RecordLayouts.Kind.Int16: g[i].Number = BitConverter.ToInt16(part); break;
                case RecordLayouts.Kind.Byte: g[i].Number = part[0]; break;
            }
            at += size;
        }
    }

    static byte[] FieldBytes(Value v) => v.Kind switch
    {
        RecordLayouts.Kind.Double or RecordLayouts.Kind.Single or RecordLayouts.Kind.Raw => v.Bytes,
        RecordLayouts.Kind.Int32 => BitConverter.GetBytes((int)v.Number),
        RecordLayouts.Kind.Int64 => BitConverter.GetBytes(v.Number),
        RecordLayouts.Kind.Int16 => BitConverter.GetBytes((short)v.Number),
        RecordLayouts.Kind.Byte => [(byte)v.Number],
        _ => throw new InvalidDataException($"Field {v.Name} is a {v.Kind}, not a fixed field."),
    };

    static void Put(byte[] run, int at, double x) => BitConverter.GetBytes(x).CopyTo(run, at);
    static void Put(byte[] run, int at, int x) => BitConverter.GetBytes(x).CopyTo(run, at);
}
