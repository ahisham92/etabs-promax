using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// Define > Functions on a live model, in every program (ETABS, SAP2000 and SAFE): a response spectrum or a time
/// history, either as the program's own type (a code's spectrum such as Eurocode 8 2004, or a sine, ramp, periodic...
/// history, set through the program's own Func.FuncRS / Func.FuncTH calls, so the program builds its values itself
/// and the function stays that code or type in its form), or as user points (given, or a wave worked out the same way
/// as the Engine's define_function does).
/// Until 0.4.98 define_function was the Engine's alone: in SAP2000 the Claude desktop app found no function tool and
/// fell back on code it wrote itself (Ahmed 2026-12-02, an Eurocode 8 spectrum in SAP2000).
/// </summary>
public static class FunctionTools
{
    public const string Name = "define_function";

    public static IReadOnlyList<Tool> All { get; } =
    [
        new(Name,
            "Adds or changes a response spectrum or time history function (Define > Functions) in the program's open model. " +
            "from 'program' (or 'code'): the program's own function type, as its Define > Functions form makes it, with its own parameters: a code's spectrum " +
            "(type e.g. Eurocode82004, ASCE716, IS18932016, NBCC2015, NZS11705, the names the program lists) or a history type (Sine, Cosine, Ramp, Sawtooth, Triangular, UserPeriodic). " +
            "The program works out the points itself, so the function keeps its code and parameters. Give values: every parameter by its name in the program's API (preview true, or a call without values, lists them with their types). " +
            "from 'points': the [x, y] pairs given (period and Sa for a spectrum, time and value for a history); 'sine', 'cosine', 'ramp', 'sawtooth', 'triangular', 'periodic': a history wave worked out from period, cycles, amplitude, steps_per_cycle, ramp_time, max_time, kept as user points. " +
            "preview true changes nothing: it lists the program's types, or a type's parameters, or the points. was: the function's old name, to rename it first. " +
            "Read the function back with read_table (the program's own function table) or call_api Func.GetValues.",
            """
            {"type":"object","required":["kind"],"properties":{
              "name":{"type":"string","description":"The function's name. Needed unless preview lists the types."},
              "was":{"type":"string","description":"The function's present name, when it is renamed."},
              "kind":{"type":"string","enum":["spectrum","history"]},
              "from":{"type":"string","enum":["program","code","points","sine","cosine","ramp","sawtooth","triangular","periodic"],"description":"Default program when type or code is given, else points."},
              "type":{"type":"string","description":"The program's own function type, as it lists it (Eurocode82004, ASCE716, Sine...)."},
              "code":{"type":"string","description":"The same as type, for a code's spectrum."},
              "values":{"type":"object","additionalProperties":{"type":["string","number","boolean"]},"description":"The type's parameters by their API names (a name's end is enough when only one parameter ends so: Ag for EURO2004Ag)."},
              "damping":{"type":"number","description":"The spectrum's damping ratio, when values does not give it. Default 0.05 (said so in the answer)."},
              "points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},
              "period":{"type":"number"},"cycles":{"type":"number"},"amplitude":{"type":"number"},"steps_per_cycle":{"type":"integer"},
              "ramp_time":{"type":"number"},"max_time":{"type":"number"},
              "preview":{"type":"boolean"}}}
            """, Ask.Changes, Define, a => a.Flag("preview") ? "Look at the program's function types" : $"Define the function {a.Text("name")}"),
    ];

    /// <summary>One of the program's own function types: the API call that sets it, or else the function table it is kept in.</summary>
    internal sealed record FuncType(string Type, string? Setter, string? Table);

    private static JsonNode Define(JsonElement a, ICsiLink e)
    {
        var program = e.Program.Name;
        var kind = a.Need("kind").ToLowerInvariant();
        if (kind is not ("spectrum" or "history")) throw new ToolInputException("kind is spectrum or history.");
        var typeText = a.Text("type", a.Text("code")).Trim();
        var preview = a.Flag("preview");
        // A preview with nothing to draw lists the program's own types.
        var from = a.Text("from", typeText.Length > 0 || preview && !a.TryGetProperty("points", out _) ? "program" : "points").ToLowerInvariant();
        if (from == "code") from = "program";

        if (from == "program")
        {
            var types = Types(e, kind);
            if (typeText.Length == 0)
            {
                if (preview) return new JsonObject { ["program"] = program, ["kind"] = kind, ["types"] = new JsonArray(types.Select(t => (JsonNode)t.Type).ToArray()) };
                throw new ToolInputException($"Give type: {program}'s own {Words(kind)} types are {string.Join(", ", types.Select(t => t.Type))}.");
            }
            var type = Pick(types, typeText, program, kind);
            return type.Setter is not null ? BySetter(a, e, type, kind, preview) : ByTable(a, e, type, kind, preview);
        }

        var points = CaseTools.Points(a, kind, from);
        if (preview) return new JsonObject { ["points"] = new JsonArray(points.Select(p => (JsonNode)new JsonArray(p.Item1, p.Item2)).ToArray()) };
        var name = a.Need("name").Trim();
        if (points.Count < 2) throw new ToolInputException($"The function {name} needs two points at least.");
        for (var i = 1; i < points.Count; i++)
            if (points[i].Item1 <= points[i - 1].Item1)
                throw new ToolInputException($"The function {name}: the {(kind == "spectrum" ? "periods" : "times")} must go up ({points[i].Item1} after {points[i - 1].Item1}).");
        Rename(a, e, name);
        var xs = points.Select(p => p.Item1).ToArray();
        var ys = points.Select(p => p.Item2).ToArray();
        var damping = a.Number("damping", 0.05);
        if (kind == "spectrum")
        {
            // ETABS 23's FuncRS has no SetUser (NTC only): its User Defined table takes the points there, as add_response_spectrum does.
            if (e.Program.Key == CsiProgram.Etabs.Key) EtabsLateral.UserSpectrum(e, name, xs, ys, damping);
            else CsiTools.Call(e, $"add the spectrum {name}", "Func.FuncRS.SetUser", CsiTools.D(("Name", name), ("NumberItems", xs.Length), ("Period", xs), ("Value", ys), ("DampRatio", damping)));
        }
        else
            try { CsiTools.Call(e, $"add the time history {name}", "Func.FuncTH.SetUser", CsiTools.D(("Name", name), ("NumberItems", xs.Length), ("MyTime", xs), ("Value", ys))); }
            catch (Exception ex) when (ex is ToolInputException or EtabsException && ex.Message.Contains("has nothing to call", StringComparison.Ordinal) && e.Program.Key == CsiProgram.Etabs.Key)
            {
                // ETABS 20's FuncTH answers nothing through its API (the colleague's ETABS 20.0.0 run, 2026-12-05: "FuncTH
                // has nothing to call"); its own table "Functions - Time History - User Defined" (Name, Time, Value, as
                // ETABS 20 lists it) takes the points, as the User Defined spectrum table does.
                var rows = xs.Select((t, i) => EditableTables.Row(("Name", name), ("Time", CsiProMax.CsiTables.CsiTableText.Number(t)), ("Value", CsiProMax.CsiTables.CsiTableText.Number(ys[i])))).ToList();
                EditableTables.Put(e, "Functions - Time History - User Defined", "Name", rows, $"add the time history {name}");
            }
        var made = new JsonObject { ["done"] = $"The {Words(kind)} function {name} in {program}, {points.Count} user points.", ["name"] = name, ["points"] = points.Count };
        if (kind == "spectrum") { made["damping"] = damping; if (!a.TryGetProperty("damping", out _)) made["note"] = "Damping 0.05, the default: give damping for another."; }
        ReadBack(e, name, kind, null, made);
        return made;
    }

    /// <summary>
    /// The program's own function types of a kind: each Func.FuncRS / Func.FuncTH Set call this API has (its newest
    /// overload: SetEurocode82004_1 before SetEurocode82004), then each function table of the program's list that no call
    /// sets (ETABS 23 sets only the Italian spectra by call; its other codes are kept in its tables).
    /// </summary>
    internal static List<FuncType> Types(ICsiLink e, string kind)
    {
        var group = kind == "spectrum" ? "Func.FuncRS.Set" : "Func.FuncTH.Set";
        var types = new List<FuncType>();
        try
        {
            types.AddRange(ApiCall.Index(ApiCall.ModelType(e))
                .Where(m => m.Path.StartsWith(group, StringComparison.Ordinal) && m.Path.Length > group.Length && m.Method.GetParameters() is { Length: > 1 } p && p[0].ParameterType == typeof(string))
                .Select(m => (Member: m, Base: Regex.Replace(m.Path[group.Length..], @"_\d+$", ""), Suffix: Regex.Match(m.Path, @"_(\d+)$") is { Success: true } s ? int.Parse(s.Groups[1].Value, CultureInfo.InvariantCulture) : 0))
                .Where(x => !x.Base.Equals("User", StringComparison.OrdinalIgnoreCase) && !x.Base.Equals("FromFile", StringComparison.OrdinalIgnoreCase))
                .GroupBy(x => x.Base, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderByDescending(x => x.Suffix).First())
                .Select(x => new FuncType(x.Base, x.Member.Path, null)));
        }
        catch (EtabsException) { }
        var words = kind == "spectrum" ? "Response Spectrum" : "Time History";
        IReadOnlyList<TableName> tables;
        try { tables = e.Tables(); } catch (EtabsException) { tables = []; }
        foreach (var t in tables)
        {
            if (!t.Key.StartsWith("Function", StringComparison.OrdinalIgnoreCase) || !t.Key.Contains(" - " + words + " - ", StringComparison.OrdinalIgnoreCase)) continue;
            var type = t.Key[(t.Key.LastIndexOf(" - ", StringComparison.Ordinal) + 3)..].Trim();
            if (Norm(type) is "user" or "userdefined" or "fromfile") continue;
            if (types.Any(x => Norm(x.Type) == Norm(type))) continue;
            types.Add(new FuncType(type, null, t.Key));
        }
        return types;
    }

    /// <summary>
    /// The type the engineer named: exactly as the program lists it, or the one whose name matches when spaces, dashes
    /// and case are left out. A name that is also the start of another type's is refused unless given exactly: "Eurocode 8"
    /// would be SAP2000's EuroCode8 of 1998, not Eurocode82004.
    /// </summary>
    internal static FuncType Pick(IReadOnlyList<FuncType> types, string given, string program, string kind)
    {
        var exact = types.FirstOrDefault(t => t.Type.Equals(given, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        var n = Norm(given);
        var same = types.Where(t => Norm(t.Type) == n).ToList();
        var longer = types.Where(t => Norm(t.Type) != n && Norm(t.Type).StartsWith(n, StringComparison.Ordinal)).ToList();
        if (same.Count == 1 && longer.Count == 0) return same[0];
        if (same.Count + longer.Count > 0)
            throw new ToolInputException($"'{given}' could be {string.Join(" or ", same.Concat(longer).Select(t => t.Type))} in {program}: give type exactly as one of them.");
        var inside = types.Where(t => Norm(t.Type).Contains(n, StringComparison.Ordinal)).ToList();
        if (n.Length >= 3 && inside.Count == 1) return inside[0];
        throw new ToolInputException($"{program} has no {Words(kind)} type '{given}'. Its types: {string.Join(", ", types.Select(t => t.Type))}.");
    }

    private static JsonNode BySetter(JsonElement a, ICsiLink e, FuncType type, string kind, bool preview)
    {
        var program = e.Program.Name;
        var method = ApiCall.Index(ApiCall.ModelType(e)).First(m => m.Path == type.Setter).Method;
        var parameters = method.GetParameters().Skip(1).ToArray(); // the first is the function's name
        var described = ApiCall.Describe(method, type.Setter!);
        if (preview)
            return new JsonObject { ["program"] = program, ["type"] = type.Type, ["call"] = type.Setter, ["parameters"] = described["parameters"]!.DeepClone(), ["note"] = "Give every parameter but Name in values." };

        var name = a.Need("name").Trim();
        var given = Given(a);
        var args = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { [method.GetParameters()[0].Name!] = name };
        // Each given name goes to the parameter of that name, or else to the shortest parameter whose name ends with it
        // (Ag is EURO2004Ag, not EURO2004AvgOverAg; q is EURO2004q), when only one is that short.
        var byParam = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var unknown = new List<string>();
        foreach (var k in given.Keys)
        {
            var target = parameters.FirstOrDefault(p => (p.Name ?? "").Equals(k, StringComparison.OrdinalIgnoreCase))?.Name;
            if (target is null)
            {
                var ends = parameters.Where(p => (p.Name ?? "").EndsWith(k, StringComparison.OrdinalIgnoreCase)).Select(p => p.Name!).ToList();
                var shortest = ends.Count == 0 ? [] : ends.Where(n => n.Length == ends.Min(x => x.Length)).ToList();
                if (shortest.Count == 1) target = shortest[0];
            }
            if (target is null || byParam.ContainsKey(target)) unknown.Add(k);
            else byParam[target] = k;
        }
        var missing = new List<string>();
        string? defaultDamp = null;
        foreach (var p in parameters)
        {
            var pname = p.Name ?? "";
            var key = byParam.TryGetValue(pname, out var k) ? k : null;
            if (key is not null)
            {
                var value = given[key];
                // A choice (Country, GroundType...) is a whole number: 2.5 would be rounded to a choice nobody gave.
                var t = p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType;
                if (t == typeof(int) && value.ValueKind == JsonValueKind.Number && !value.TryGetInt32(out _))
                    throw new ToolInputException($"{pname} is a whole number (a choice, by its number in the program's API): '{value.GetRawText()}' is not.");
                args[pname] = value; continue;
            }
            if (kind == "spectrum" && pname.Contains("Damp", StringComparison.OrdinalIgnoreCase) && p.ParameterType == typeof(double))
            {
                args[pname] = a.Number("damping", 0.05);
                if (!a.TryGetProperty("damping", out _)) defaultDamp = pname;
                continue;
            }
            missing.Add(pname);
        }
        if (unknown.Count > 0 || missing.Count > 0)
            throw new ToolInputException(
                (unknown.Count > 0 ? $"{program}'s {type.Type} has no parameter {string.Join(", ", unknown)}. " : "") +
                (missing.Count > 0 ? $"values needs {string.Join(", ", missing)} too: nothing of a code is filled in by default. " : "") +
                $"{type.Setter}'s parameters: {string.Join(", ", parameters.Select(p => $"{p.Name} ({ApiCall.Name(p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType)})"))}. " +
                "A choice is given by its number in the API; the answer reads the function back in the program's own words (table_row), to check against the form.");

        Rename(a, e, name);
        CsiTools.Call(e, $"set the {Words(kind)} {name} to {type.Type}", type.Setter!, args);
        var made = new JsonObject { ["done"] = $"The {Words(kind)} function {name} in {program}: its own {type.Type}, its points worked out by {program}.", ["name"] = name, ["type"] = type.Type, ["call"] = type.Setter };
        if (defaultDamp is not null) made["note"] = $"{defaultDamp} 0.05, the default: give damping for another.";
        var getter = Regex.Replace(type.Setter!, @"\.Set(?=[^.]*$)", ".Get");
        if (CsiTools.Try(e, $"read {name} back", getter, CsiTools.D((method.GetParameters()[0].Name!, name))) is { } back && back["values"] is JsonObject v) made["read_back"] = v.DeepClone();
        ReadBack(e, name, kind, type.Type, made);
        return made;
    }

    /// <summary>A type the program sets through its function table only (ETABS 23's codes): one row of the type's fields.</summary>
    private static JsonNode ByTable(JsonElement a, ICsiLink e, FuncType type, string kind, bool preview)
    {
        var program = e.Program.Name;
        var fields = Fields(e, type.Table!);
        if (preview) return new JsonObject { ["program"] = program, ["type"] = type.Type, ["table"] = type.Table, ["fields"] = new JsonArray(fields.Select(f => (JsonNode)f).ToArray()), ["note"] = "Give the parameter fields in values (not Name, and not the points: the program works them out)." };
        var name = a.Need("name").Trim();
        var given = Given(a);
        if (given.Count == 0) throw new ToolInputException($"Give the parameters of {type.Type} in values, by the fields of {program}'s table '{type.Table}': {string.Join(", ", fields)}.");
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Name"] = name };
        foreach (var (k, v) in given)
        {
            var field = fields.FirstOrDefault(f => f.Equals(k, StringComparison.OrdinalIgnoreCase))
                ?? throw new ToolInputException($"{program}'s table '{type.Table}' has no field '{k}'. Its fields: {string.Join(", ", fields)}.");
            row[field] = Plain(v);
        }
        if (kind == "spectrum" && !row.Keys.Any(k => k.Contains("Damp", StringComparison.OrdinalIgnoreCase)) && fields.FirstOrDefault(f => f.Contains("Damp", StringComparison.OrdinalIgnoreCase)) is { } damp)
            row[damp] = a.Number("damping", 0.05).ToString("R", CultureInfo.InvariantCulture);
        Rename(a, e, name);
        EditableTables.Put(e, type.Table!, "Name", [row], $"set the {Words(kind)} {name} to {type.Type}");
        var made = new JsonObject { ["done"] = $"The {Words(kind)} function {name} in {program}: its own {type.Type}, through its table '{type.Table}'.", ["name"] = name, ["type"] = type.Type, ["table"] = type.Table };
        ReadBack(e, name, kind, type.Type, made);
        if (made["points"] is null) throw new EtabsException($"{program} took the table '{type.Table}', but has no function {name} when read back.");
        return made;
    }

    /// <summary>The function as the program now has it: its points (Func.GetValues) and its row of the program's own table, in the program's words.</summary>
    private static void ReadBack(ICsiLink e, string name, string kind, string? type, JsonObject made)
    {
        if (CsiTools.Try(e, $"read the points of {name}", "Func.GetValues", CsiTools.D(("Name", name))) is { } values)
        {
            var x = ApiCall.Value(values, "MyTime") as JsonArray;
            var y = ApiCall.Value(values, "Value") as JsonArray;
            if (x is { Count: > 0 } && y is { Count: > 0 })
            {
                made["points"] = x.Count;
                made["first"] = new JsonArray(x[0]?.DeepClone(), y[0]?.DeepClone());
                made["last"] = new JsonArray(x[^1]?.DeepClone(), y[^1]?.DeepClone());
                if (kind == "spectrum") made["peak"] = y.Max(v => ApiCall.Number(v) is var d && double.IsFinite(d) ? d : 0);
            }
        }
        if (made["points"] is null && FunctionNames(e).Contains(name, StringComparer.OrdinalIgnoreCase)) made["points"] = "the program did not give them";
        try
        {
            var words = kind == "spectrum" ? "Response Spectrum" : "Time History";
            // The type's own table; user points are in the User (SAP2000) or User Defined table.
            var table = e.Tables().FirstOrDefault(t => t.Key.StartsWith("Function", StringComparison.OrdinalIgnoreCase) && t.Key.Contains(" - " + words + " - ", StringComparison.OrdinalIgnoreCase)
                && Norm(t.Key[(t.Key.LastIndexOf(" - ", StringComparison.Ordinal) + 3)..]) is var own && (type is null ? own is "user" or "userdefined" : own == Norm(type)));
            if (table is null) return;
            var data = e.ReadTable(table.Key, null, null);
            var at = data.Fields.ToList().FindIndex(f => f.Equals("Name", StringComparison.OrdinalIgnoreCase));
            var first = at < 0 ? null : data.Rows.FirstOrDefault(r => at < r.Length && r[at].Equals(name, StringComparison.OrdinalIgnoreCase));
            if (first is null) return;
            var row = new JsonObject();
            for (var i = 0; i < data.Fields.Count && i < first.Length; i++) if (first[i].Length > 0) row[data.Fields[i]] = first[i];
            made["table"] = table.Key;
            made["table_row"] = row;
            // The points as the program's own table holds them win over Func.GetValues when the two disagree: ETABS 20.0.0
            // gives one point more through the API than its table holds (a (0, 0) in front: 3 user points read back 4, a
            // 17-point sine 18; its own table had 3 and 17, Ehab's PC, 0.4.114 rerun 2026-12-13).
            if (TablePoints(data, name) is { Count: > 0 } own && (made["points"] is not JsonValue v || !v.TryGetValue<int>(out var api) || api != own.Count))
            {
                if (made["points"] is JsonValue { } was && was.TryGetValue<int>(out var n)) made["api_points"] = n;
                made["points"] = own.Count;
                made["first"] = new JsonArray(own[0].X, own[0].Y);
                made["last"] = new JsonArray(own[^1].X, own[^1].Y);
                if (kind == "spectrum") made["peak"] = own.Max(p => p.Y);
            }
        }
        catch (Exception ex) when (ex is EtabsException or ToolInputException) { }
    }

    /// <summary>A function's points as rows of the program's own table (Period or Time, and Value), in order.</summary>
    internal static List<(double X, double Y)> TablePoints(TableData data, string name)
    {
        var fields = data.Fields.ToList();
        int at = fields.FindIndex(f => f.Equals("Name", StringComparison.OrdinalIgnoreCase));
        int xi = fields.FindIndex(f => f.Equals("Period", StringComparison.OrdinalIgnoreCase) || f.Equals("Time", StringComparison.OrdinalIgnoreCase) || f.Equals("Frequency", StringComparison.OrdinalIgnoreCase));
        int yi = fields.FindIndex(f => f.Equals("Value", StringComparison.OrdinalIgnoreCase));
        var list = new List<(double, double)>();
        if (at < 0 || xi < 0 || yi < 0) return list;
        foreach (var r in data.Rows)
            if (at < r.Length && xi < r.Length && yi < r.Length && r[at].Equals(name, StringComparison.OrdinalIgnoreCase)
                && double.TryParse(r[xi], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
                && double.TryParse(r[yi], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y))
                list.Add((x, y));
        return list;
    }

    private static void Rename(JsonElement a, ICsiLink e, string name)
    {
        var was = a.Text("was").Trim();
        if (was.Length == 0 || was.Equals(name, StringComparison.Ordinal)) return;
        if (!FunctionNames(e).Contains(was, StringComparer.Ordinal)) throw new ToolInputException($"{e.Program.Name} has no function '{was}' to rename.");
        CsiTools.Call(e, $"rename the function {was} to {name}", "Func.ChangeName", CsiTools.D(("Name", was), ("NewName", name)));
    }

    private static List<string> FunctionNames(ICsiLink e) =>
        CsiTools.Names(CsiTools.Try(e, "list the functions", "Func.GetNameList"), "MyName");

    private static List<string> Fields(ICsiLink e, string table)
    {
        var call = CsiTools.Try(e, $"read the fields of {table}", "DatabaseTables.GetAllFieldsInTable", CsiTools.D(("TableKey", table)));
        var keys = CsiTools.Names(call, "FieldKey");
        if (keys.Count == 0) keys = CsiTools.Names(call, "FieldKeys");
        return keys.Where(k => !k.Equals("Name", StringComparison.OrdinalIgnoreCase) && !k.Equals("Period", StringComparison.OrdinalIgnoreCase) && !k.Equals("Value", StringComparison.OrdinalIgnoreCase) && !k.Equals("Accel", StringComparison.OrdinalIgnoreCase) && !k.Equals("Time", StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>values as given: ApiCall turns each into its parameter's type (a choice by its number, a number, text).</summary>
    private static Dictionary<string, JsonElement> Given(JsonElement a)
    {
        var given = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (a.TryGetProperty("values", out var v) && v.ValueKind == JsonValueKind.Object)
            foreach (var x in v.EnumerateObject()) given[x.Name] = x.Value.Clone();
        return given;
    }

    private static string Plain(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString() ?? "",
        JsonValueKind.True => "Yes",
        JsonValueKind.False => "No",
        _ => v.GetRawText(),
    };

    private static string Norm(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static string Words(string kind) => kind == "spectrum" ? "response spectrum" : "time history";
}
