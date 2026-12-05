namespace CsiProMax.ProgramFiles;

/// <summary>
/// Functions of the user's (Ahmed 2026-12-05, every Engine button writes the .EDB): a response spectrum of period and
/// value pairs, and new points for a user function the model has. Learnt from ETABS 23.2's own saves: RS1 (32 of
/// series 2) and RS2 (409 of series 4), each added through the "Functions - Response Spectrum - User Defined" table,
/// are the model's UnifRS record with their own name, GUID, number of points and pairs; F01 of request 10 (CPM-URS on
/// Ahmed's run copy) showed field 7 filled as well.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Adds a response spectrum function of the user's: a copy of the model's last user spectrum function (code
    /// 1) with its own name, damping ratio and (period, value) pairs, at the end of the function list, as ETABS 23.2
    /// saved RS2 (409 of series 4).</summary>
    public void AddUserSpectrumFunction(string name, double damping, IReadOnlyList<(double Period, double Value)> pairs)
    {
        Rising(pairs.Select(p => p.Period).ToList(), "periods");
        if (damping is < 0 or >= 1) throw Refused($"a damping ratio of {damping}");
        var functions = Model.Section(LoadsSection).Items![FunctionList].Items ?? throw NoTemplate("the function list");
        if (functions.Any(f => f.Field("Name")?.Text == name)) throw Refused($"a second function named {name}");
        var template = functions.LastOrDefault(f => Is(f, "Function", 13) && f.Field("FuncType")!.Number == SpectrumType && f.Items![FSpectrumCode].Number == UserSpectrum
            && f.Items[FPairs].Items is { Count: > 0 } list && list.All(p => Is(p, "TimeValuePair", 2)))
            ?? throw NoTemplate("a user response spectrum function of format 13 with its pairs");
        var function = Fresh(template);
        SetText(function.Field("Name")!, name);
        SetDouble(function.Field("DampRatio")!, damping);
        Pairs(function, template, pairs);
        functions.Add(function);
        // ETABS 23.2's own save of a user spectrum (F01 of request 10) has field 7 filled on the new function and on every
        // user spectrum that had it empty, as a time history's fields 5 to 7 and 10 are (AddTimeHistoryFunction).
        foreach (var f in functions.Where(f => Is(f, "Function", 13) && f.Field("FuncType")!.Number == SpectrumType && f.Items![FSpectrumCode].Number == UserSpectrum))
            if (f.Items![7].Bytes.All(b => b == 0)) f.Items[7].Bytes = (byte[])SpectrumField7.Clone();
        Changed();
    }

    /// <summary>Gives a user function (a response spectrum or a time history of points) other points: its number of points
    /// and its pairs, the fields RS1 and RS2 differ in (409 of series 4); a spectrum's damping ratio with them.</summary>
    public void SetUserFunctionPoints(string name, IReadOnlyList<(double X, double Y)> pairs, double? damping = null)
    {
        Rising(pairs.Select(p => p.X).ToList(), "periods or times");
        var functions = Model.Section(LoadsSection).Items![FunctionList].Items ?? throw NoTemplate("the function list");
        var function = functions.FirstOrDefault(f => f.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no function {name}.");
        var type = function.Field("FuncType")?.Number;
        if (!Is(function, "Function", 13) || type is not (SpectrumType or TimeHistoryType) || function.Items![FSpectrumCode].Number != UserSpectrum
            || function.Items[FPairs].Items is not { Count: > 0 } list || !list.All(p => Is(p, "TimeValuePair", 2)))
            throw Refused($"new points for {name}, which is not a user response spectrum or time history of format 13 with its pairs");
        Pairs(function, function, pairs);
        if (damping is { } d)
        {
            if (type != SpectrumType) throw Refused($"a damping ratio for the time history {name}");
            if (d is < 0 or >= 1) throw Refused($"a damping ratio of {d}");
            SetDouble(function.Field("DampRatio")!, d);
        }
        Changed();
    }

    static void Pairs(Value function, Value template, IReadOnlyList<(double X, double Y)> pairs)
    {
        function.Field("NPoints")!.Number = pairs.Count;
        var like = template.Items![FPairs].Items![0];
        function.Items![FPairs].Items = pairs.Select(p =>
        {
            var pair = Fresh(like);
            SetDouble(pair.Field("Time")!, p.X);
            SetDouble(pair.Field("Value")!, p.Y);
            return pair;
        }).ToList();
    }

    static void Rising(IReadOnlyList<double> x, string what)
    {
        if (x.Count < 2 || x.Zip(x.Skip(1)).Any(p => p.Second <= p.First) || x.Any(v => !double.IsFinite(v)))
            throw Refused($"a function of fewer than two points or with {what} not rising");
    }
}
