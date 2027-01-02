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
    const int FuncTypeField = 3, FuncCodeField = 4, DampField = 9;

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
            var template = UserFunction(functions, type);
            record = Fresh(template);
            SetText(record.Field("Name")!, name);
            functions.Add(record);
        }
        else if (!Is(record, "Function", 13) || record.Items![FuncTypeField].Number != type)
            throw Refused($"new points for {name}, which is not a function of that type");
        else if (record.Items[FuncCodeField].Number != UserSpectrum)
            // A code's or generated function given points: it is a user function now, with nothing of the code left (its values are ETABS's to work from).
            SapFunctionRecords.SetRun(record, SapFunctionRecords.Run(functions.LastOrDefault(f => Is(f, "Function", 13) && f.Items![FuncTypeField].Number == type && f.Items[FuncCodeField].Number == UserSpectrum)
                ?? throw NoTemplate($"a user function of type {type} of format 13")));
        SetPoints(record, points, functions);
        if (type == SpectrumFunction && damping is { } dr) SetDouble(record.Items![DampField], dr);
        if (type == HistoryFunction) FillHistoryBlocks(functions);
        Changed();
    }

    /// <summary>The user function a new one of its type is copied from: the model's own, else the UnifRS or UnifTH every new ETABS model has
    /// (an older model whose user functions were all deleted could take no spectrum, 2027-01-02).</summary>
    Value UserFunction(List<Value> functions, int type) =>
        functions.LastOrDefault(f => Is(f, "Function", 13) && f.Items![FuncTypeField].Number == type && f.Items[FuncCodeField].Number == UserSpectrum
            && f.Items[FPairs].Items is { Count: > 0 } list && list.All(p => Is(p, "TimeValuePair", 2)))
        ?? (TakesSeeds && type is (SpectrumFunction or HistoryFunction) ? SeedRecord("Function@13", $"user-{type}") : throw NoTemplate($"a user function of type {type} of format 13 with its points"));

    /// <summary>Adds (or sets anew) a generated time history or a code spectrum from its table's values (EtabsFunctionRecords: ETABS 23.2's
    /// saves I03, I04 and FN1 to FN4). It starts from the model's own user function of that type, so nothing of the code it was before stays, and has
    /// no points, as in ETABS's saves: ETABS works the curve out. Any other value of the table is refused by its name.</summary>
    public void SetCodedFunction(string name, string table, IReadOnlyDictionary<string, string> v, IReadOnlyList<(double X, double Y)>? points = null, bool replace = false)
    {
        var shape = EtabsFunctionRecords.Of(table) ?? throw Refused($"a function of the table {table}");
        var functions = FunctionRecords();
        var record = functions.FirstOrDefault(f => f.Field("Name")?.Text == name);
        if (record is not null && !replace) throw Refused($"a second function named {name}");
        if (record is not null && (!Is(record, "Function", 13) || record.Items![FuncTypeField].Number != shape.Type)) throw Refused($"{name} as another kind of function");
        var template = UserFunction(functions, shape.Type);
        double damping = 0;
        if (shape.Type == SpectrumFunction && !double.TryParse(v.GetValueOrDefault("DampRatio"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out damping))
            throw Refused($"function {name} without a number for DampRatio");
        if (shape.HasPoints && points is not { Count: > 0 }) throw Refused($"user periodic function {name} without points");
        var fresh = record is null;
        if (fresh)
        {
            record = Fresh(template);
            SetText(record.Field("Name")!, name);
        }
        try { foreach (var what in EtabsFunctionRecords.Write(record!, shape, v, SapFunctionRecords.Run(template))) NotProvenInEtabs($"function {name}: {what}"); }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException) { throw Refused($"function {name}: {ex.Message}"); }
        if (fresh) functions.Add(record!);
        if (shape.HasPoints) SetPoints(record!, points!, functions);
        else { record!.Field("NPoints")!.Number = 0; record.Items![FPairs].Items = null; }
        if (shape.Type == SpectrumFunction) SetDouble(record!.Items![DampField], damping);
        else FillHistoryBlocks(functions);
        Changed();
    }

    /// <summary>The function records of a file, none when it has no such list.</summary>
    public static List<Value> FunctionsIn(ProgramModel model) =>
        model.Section(LoadsSection).Items is { } s && s.Count > FunctionList && s[FunctionList].Items is { } list ? [.. list.Where(f => f.Field("Name") is not null)] : [];

    public static List<(double X, double Y)> PointsOf(Value function) =>
        [.. (function.Items is { Count: > FPairs } g && g[FPairs].Items is { } l ? l : []).Where(p => Is(p, "TimeValuePair", 2)).Select(p => (p.Field("Time")!.Double, p.Field("Value")!.Double))];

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
        RecordLayouts.Kind.Text => [0], // a site's zip code or island: the one byte an empty one takes
        _ => throw new InvalidDataException($"Field {v.Name} is a {v.Kind}, not a fixed field."),
    };

    static void Put(byte[] run, int at, double x) => BitConverter.GetBytes(x).CopyTo(run, at);
    static void Put(byte[] run, int at, int x) => BitConverter.GetBytes(x).CopyTo(run, at);
}
