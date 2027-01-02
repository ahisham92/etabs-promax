using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000's named sets for its database tables, its plot function traces and its response spectra (Define > Named Sets), as SAP2000 26.3 saved them on 2026-12-31 (MD2: B-sets-1 to
/// B-sets-3, and MD3: C-sets). A set with a word no save showed is not turned into a guess: it stays beside the .SDB (SapKept) and goes in through SAP2000's own tables at the Run.
/// </summary>
static class SapSets
{
    /// <summary>A kind of set: the name of its records' list, the field that names a set and its tables, the first one with a single row.</summary>
    public sealed record Kind(string List, string Class, string Key, string What, params string[] Tables)
    {
        public int Format { get; init; } = 1;
    }

    public static readonly Kind Prints = new("NamedTableSets", "DBTABLENAMEDSETARRAY", "DBNamedSet", "database table named set", "NAMED SETS - DATABASE TABLES 1 - GENERAL", "NAMED SETS - DATABASE TABLES 2 - SELECTIONS");
    public static readonly Kind Traces = new("TraceSets", "THTRACENAMEDSETARRAY", "PFNamedSet", "plot function named set", "NAMED SETS - PLOT FUNCTION TRACES 1 - GENERAL", "NAMED SETS - PLOT FUNCTION TRACES 2 - VERTICAL FUNCTIONS");
    public static readonly Kind Spectra = new("ResponseSets", "RSNAMEDSETARRAY", "RSNamedSet", "response spectrum named set", "NAMED SETS - RESPONSE SPECTRUM 1 - GENERAL", "NAMED SETS - RESPONSE SPECTRUM 2 - JOINTS",
        "NAMED SETS - RESPONSE SPECTRUM 3 - DAMPING", "NAMED SETS - RESPONSE SPECTRUM 4 - USER FREQ/PERIODS");
    /// <summary>Which load cases a Run runs (Analyze > Set Load Cases to Run > Save Named Set), one row a case; the first also has the analysis window's two options (form save of 2026-12-31).</summary>
    public static readonly Kind Runs = new("RunSets", "RUNANALYSISNAMEDSETARRAY", "RANamedSet", "run analysis named set", "NAMED SETS - RUN ANALYSIS");
    /// <summary>The pushover curves to show (Define > Named Sets > Pushover Named Sets): a nonlinear static case and a pushover parameter set. After the parameter sets, whose places it holds (NPQ15, 2026-12-31).
    /// Until then a model that had one did not open.</summary>
    public static readonly Kind Pushes = new("PushoverSets", "PONAMEDSETARRAY", "PONamedSet", "pushover named set", "NAMED SETS - PUSHOVER");
    public static readonly Kind[] Kinds = [Prints, Traces, Spectra, Runs, .. SapPushover.Kinds, Pushes];

    /// <summary>The list a kind's records are in: the pushover ones stand in the hinge block.</summary>
    public static Value? ListOf(Value root, Kind kind) => root.Field(SapPushover.Is(kind) ? "BR" : "InDBZeroFormat")?.Field(kind.List);

    /// <summary>A set: its rows, each with the number of its table in the kind's list.</summary>
    public sealed record Set(Kind Kind, string Name, List<(int Table, Dictionary<string, string> Row)> Rows)
    {
        public Dictionary<string, string> General => Rows.Find(r => r.Table == 0).Row ?? [];
        public IEnumerable<Dictionary<string, string>> Of(int table) => Rows.Where(r => r.Table == table).Select(r => r.Row);
        public string Text => string.Join("\n", Rows.Select(r => r.Table + ":" + string.Join("|", r.Row.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + (E2kText.TryNumber(x.Value, out var n) ? n.ToString("G9", CultureInfo.InvariantCulture) : x.Value.ToUpperInvariant())))).Order(StringComparer.Ordinal));
        /// <summary>Whether a set read back is this one. An empty field, and a count of 0, are not in the file: a set with 0 tables typed in
        /// was refused at the save for it (full test, 2027-01-02).</summary>
        public bool HeldBy(Set read)
        {
            if (read.Rows.Count != Rows.Count) return false;
            var left = read.Rows.ToList();
            return Rows.All(r => left.FindIndex(x => x.Table == r.Table && r.Row.All(f => f.Value.Length == 0 || f.Value == "0" && !x.Row.ContainsKey(f.Key) || Same(f.Value, x.Row.GetValueOrDefault(f.Key) ?? ""))) is >= 0 and var at && Take(at));
            bool Take(int at) { left.RemoveAt(at); return true; }
            static bool Same(string a, string b) => E2kText.TryNumber(a, out var v) && E2kText.TryNumber(b, out var w) ? v.ToString("G9", CultureInfo.InvariantCulture) == w.ToString("G9", CultureInfo.InvariantCulture) : a.Equals(b, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>A choice: its field, the byte its number starts at in the options (or the field of the record that holds it), and SAP2000's word for each number a save showed. The first is what an empty field means.</summary>
    public sealed record Choice(string Field, string Place, int At, params (long Number, string Word)[] Words)
    {
        public string? Word(long number) => Array.Find(Words, w => w.Number == number).Word;
        public long? Number(string word) => word.Length == 0 ? Words[0].Number : Array.FindIndex(Words, w => w.Word.Equals(word, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i ? Words[i].Number : null;
    }

    static readonly (long, string)[] Steps = [(1, "Envelopes"), (2, "StepByStep"), (3, "LastStep")];
    /// <summary>The options of a database table set, D1 to D19 of B-sets-1: 59 bytes after its base reaction point.</summary>
    static readonly Choice[] PrintChoices =
    [
        new("DirectHist", "", 16, Steps), new("ModalHist", "", 20, Steps), new("NLStatic", "", 24, Steps),
        new("Combo", "", 28, (1, "Envelopes"), (2, "MultiValued"), (3, "Correspondence")), new("Steady", "", 41, (2, "Frequencies"), (1, "Envelopes")),
        new("SteadyOpt", "", 45, (2, "Magnitude"), (1, "Phases"), (3, "All")), new("PSD", "", 49, (1, "RMS"), (2, "PSD")), new("Multistep", "", 53, Steps),
    ];
    static readonly Choice Sort = new("SortOrder", "Sort", 0, (1, "Elem, Cases"), (2, "Cases, Elem"));
    /// <summary>The two options a set of cases to run keeps (NSET1, saved by SAP2000 26.3 on 2027-01-02): when the analysis window is shown, -1 never, 0 always, else
    /// after that many seconds; and when the messages are.</summary>
    static readonly Choice Messages = new("ShowMsgOpt", "Messages", 0, (0, "Only if Errors"), (1, "If Errors or Warnings"), (2, "Always"));
    static string? MonitorWord(long n) => n switch { < -1 => null, -1 => "Never Show", 0 => "Always Show", _ => "Show After " + n.ToString(CultureInfo.InvariantCulture) + " Seconds" };
    static long? MonitorNumber(string word)
    {
        if (word.Length == 0 || word.Equals("Always Show", StringComparison.OrdinalIgnoreCase)) return 0;
        if (word.Equals("Never Show", StringComparison.OrdinalIgnoreCase)) return -1;
        var w = word.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return w.Length == 4 && w[0].Equals("Show", StringComparison.OrdinalIgnoreCase) && w[1].Equals("After", StringComparison.OrdinalIgnoreCase) && w[3].StartsWith("Second", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(w[2], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;
    }
    /// <summary>What a set picks beside its tables: the word, the two numbers of its record and the list its place is in.</summary>
    static readonly (string Word, long First, long Type, string List)[] Picks = [("LoadPattern", 1, 1, "LoadPatterns"), ("LoadCase", 1, 2, "LoadCases"), ("VWNamedSet", 1, 6, "EnergyNamedSets"), ("Combo", 2, 11, "Combinations")];

    static readonly Choice[] SpectrumChoices =
    [
        new("Dir", "Dir", 0, (1, "UX"), (2, "UY"), (3, "UZ")), new("AbsType", "AbsType", 0, (2, "Period"), (1, "Frequency")), new("OrdType", "OrdType", 0, (5, "PSA"), (1, "SD"), (2, "SV"), (3, "PSV"), (4, "SA")),
        new("AbsScale", "Scale1", 0, (2, "Arithmetic"), (1, "Log")), new("OrdScale", "Scale2", 0, (2, "Arithmetic"), (1, "Log")),
        new("DefFreqPer", "DefFreq", 0, (1, "Yes"), (0, "No")), new("StrFreqPer", "StrFreq", 0, (1, "Yes"), (0, "No")), new("GridOverlay", "Grid", 0, (1, "Yes"), (0, "No")),
    ];
    static readonly Choice Line = new("LineType", "Line", 0, (1, "Solid"), (2, "Dashed"), (3, "Dotted"));
    static readonly Choice[] TraceChoices =
    [
        new("OverrideH", "OverrideH", 0, (0, "No"), (1, "Yes")), new("OverrideV", "OverrideV", 0, (0, "No"), (1, "Yes")), new("GridOverlay", "Grid", 0, (1, "Yes"), (0, "No")), new("SSType", "SteadyType", 0, (0, "Magnitude"), (1, "Magnitude"), (2, "Phased")),
    ];
    static readonly (string Field, string Place)[] TraceNumbers = [("TimeFrom", "From"), ("TimeTo", "To"), ("HorizMin", "HorizMin"), ("HorizMax", "HorizMax"), ("VertMin", "VertMin"), ("VertMax", "VertMax"), ("SSPhaseAng", "SteadyPhase")];

    /// <summary>What a set is drawn against when its place is 0, by the type of its case: 11 steady state, 12 power spectral density, 16 staged. There
    /// Time is -1; of any other case 0 is Time. The numbers from 1 are plot functions (P-sets of 2026-12-31, saved by SAP2000 26.3).</summary>
    static string Against(long type) => type is 11 or 12 ? "Frequency" : type == 16 ? "Step" : "Time";
    static readonly (long Type, string Word)[] CaseTypes = [(11, "LinSteady"), (12, "LinPower"), (16, "StagedConst")];

    static string At(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k) ?? "";
    static double Real(Dictionary<string, string> r, string k, double none = 0) => E2kText.TryNumber(At(r, k), out var v) ? v : none;
    static string Number(double v) => E2kText.Number(v);

    /// <summary>Takes the sets whose every word is known, and whose cases, joints and functions are in the model, out of the rows kept beside the file.</summary>
    public static List<Set> Split(List<SapKept.Item> kept, HashSet<SapKept.Item> gone, Func<string, string, HashSet<string>> names)
    {
        var sets = new List<Set>();
        foreach (var kind in Kinds)
        {
            var rows = kept.Where(k => k.WholeRow && Array.Exists(kind.Tables, t => t.Equals(k.Table, StringComparison.OrdinalIgnoreCase))).GroupBy(k => (Table: Array.FindIndex(kind.Tables, t => t.Equals(k.Table, StringComparison.OrdinalIgnoreCase)), k.Object))
                .Select(g => (g.Key.Table, Items: g.ToList(), Row: g.ToDictionary(k => k.Field, k => k.Value, StringComparer.OrdinalIgnoreCase))).ToList();
            if (SapPushover.Is(kind)) rows.RemoveAll(r => !SapPushover.Mine(kind, r.Table, r.Row));
            if (rows.Count == 0) continue;
            foreach (var g in rows.GroupBy(r => At(r.Row, kind.Key), StringComparer.Ordinal))
            {
                var set = new Set(kind, g.Key, [.. g.Select(r => (r.Table, Full(kind, r.Table, r.Row)))]);
                if (g.Key.Length == 0 || kind != Runs && g.Count(r => r.Table == 0) != 1 || !Fits(set, names)) continue;
                // A pushover curve needs its parameter set in the file: one kept beside it is not there.
                if (kind == Pushes)
                {
                    if (sets.Find(s => s.Kind == SapPushover.KindOf(At(set.General, "PlotType")) && s.Name.Equals(At(set.General, "ParamName"), StringComparison.OrdinalIgnoreCase)) is not { } own) continue;
                    (set.General["PlotType"], set.General["ParamName"]) = (SapPushover.Now(At(set.General, "PlotType")), own.Name);
                }
                // SAP2000 says the window's options on the first case's row alone; where nothing is said they are Always Show and Only if Errors.
                if (kind == Runs)
                    for (var i = 0; i < set.Rows.Count; i++)
                        if (i == 0) (set.Rows[i].Row["MonitorOpt"], set.Rows[i].Row["ShowMsgOpt"]) = (MonitorWord(MonitorNumber(At(set.Rows[i].Row, "MonitorOpt"))!.Value)!, Messages.Word(Messages.Number(At(set.Rows[i].Row, "ShowMsgOpt"))!.Value)!);
                        else { set.Rows[i].Row.Remove("MonitorOpt"); set.Rows[i].Row.Remove("ShowMsgOpt"); }
                foreach (var r in g) gone.UnionWith(r.Items);
                sets.Add(SapPushover.Is(kind) ? SapPushover.Full(set, SapPushover.Metre(names("PROGRAM CONTROL", "CurrUnits").FirstOrDefault() ?? "")) : set);
            }
        }
        return sets;
    }

    /// <summary>A row with SAP2000's own word where it says nothing.</summary>
    static Dictionary<string, string> Full(Kind kind, int table, Dictionary<string, string> given)
    {
        var r = new Dictionary<string, string>(given, StringComparer.OrdinalIgnoreCase);
        if (SapPushover.Is(kind) || kind == Runs || kind == Pushes) return r;
        void Usual(string field, string value) { if (At(r, field).Length == 0) r[field] = value; }
        if (table == 0)
        {
            foreach (var c in kind == Prints ? [.. PrintChoices, Sort] : kind == Traces ? TraceChoices : SpectrumChoices) Usual(c.Field, c.Words[0].Word);
            if (kind == Prints) { Usual("Unformatted", "Yes"); Usual("ModeStart", "1"); Usual("ModeEnd", "All"); foreach (var x in "XYZ") Usual("BaseReac" + x, "0"); }
            if (kind == Traces) { Usual("HorizFunc", "Time"); foreach (var (f, _) in TraceNumbers) Usual(f, "0"); }
            if (kind == Spectra) { Usual("CoordSys", "GLOBAL"); Usual("SpcWidening", "0"); Usual("OrdSF", "1"); }
        }
        else if (kind == Traces) { Usual("LineType", "Solid"); Usual("VertSF", "1"); }
        else if (kind == Spectra && table == 3)
        {
            // A period and a frequency are the same value given in two ways: the one the word names is kept.
            Usual("FreqOrPer", At(r, "Period").Length > 0 && At(r, "Frequency").Length == 0 ? "Period" : "Frequency");
            var (own, other) = At(r, "FreqOrPer").Equals("Period", StringComparison.OrdinalIgnoreCase) ? ("Period", "Frequency") : ("Frequency", "Period");
            if (Real(r, own) == 0 && Real(r, other) > 0) r[own] = Number(1 / Real(r, other));
            if (Real(r, own) > 0) r[other] = Number(1 / Real(r, own));
        }
        return r;
    }

    static bool Fits(Set set, Func<string, string, HashSet<string>> names)
    {
        var g = set.General;
        if (SapPushover.Is(set.Kind)) return SapPushover.Fits(set, field => names("FUNCTION - RESPONSE SPECTRUM*", field));
        bool Known(IEnumerable<Choice> choices, Dictionary<string, string> r) => choices.All(c => c.Number(At(r, c.Field)) is not null);
        bool Case(Dictionary<string, string> r, string field) => names("LOAD CASE DEFINITIONS", "Case").Contains(At(r, field));
        if (set.Kind == Runs)
            return set.Rows.All(r => Case(r.Row, "LoadCase") && At(r.Row, "Action").ToUpperInvariant() is "RUN" or "DO NOT RUN" && MonitorNumber(At(r.Row, "MonitorOpt")) is not null && Messages.Number(At(r.Row, "ShowMsgOpt")) is not null);
        if (set.Kind == Pushes) return names("LOAD CASE DEFINITIONS", "Case@NonStatic").Contains(At(g, "Case")) && SapPushover.PlotNumber(At(g, "PlotType")) is not null;
        bool Function(string name) => names("FUNCTION - PLOT FUNCTIONS", "PlotFunc").Contains(name);
        if (set.Kind == Prints)
            return Known([.. PrintChoices, Sort], g) && int.TryParse(At(g, "ModeStart"), out _) && (At(g, "ModeEnd").Equals("All", StringComparison.OrdinalIgnoreCase) || int.TryParse(At(g, "ModeEnd"), out _))
                && set.Of(1).All(r => At(r, "SelectType") switch
                {
                    "Table" => true,
                    "LoadPattern" => names("LOAD PATTERN DEFINITIONS", "LoadPat").Contains(At(r, "Selection")),
                    "LoadCase" => Case(r, "Selection"),
                    "Combo" => names("COMBINATION DEFINITIONS", "ComboName").Contains(At(r, "Selection")),
                    "VWNamedSet" => names("NAMED SETS - VIRTUAL WORK", "VWNamedSet").Contains(At(r, "Selection")),
                    _ => false,
                });
        if (set.Kind == Traces)
            return Known(TraceChoices, g) && Case(g, "Case") && (At(g, "HorizFunc") == "Time" || (Array.Find(CaseTypes, t => names("LOAD CASE DEFINITIONS", "Case@" + t.Word).Contains(At(g, "Case"))) is { Word: not null } own && At(g, "HorizFunc") == Against(own.Type)) || Function(At(g, "HorizFunc")))
                && set.Of(1).All(r => Known([Line], r) && Function(At(r, "VertFunc")) && Colour(At(r, "LineColor")) is not null);
        return Known(SpectrumChoices, g) && Case(g, "Case") && (At(g, "CoordSys") == "GLOBAL" || names("COORDINATE SYSTEMS", "Name").Contains(At(g, "CoordSys")))
            && set.Of(1).All(r => names("JOINT COORDINATES", "Joint").Contains(At(r, "Joint"))) && set.Of(2).All(r => At(r, "Damping").Length > 0)
            && set.Of(3).All(r => Real(r, "Frequency") > 0 && At(r, "FreqOrPer").ToUpperInvariant() is "PERIOD" or "FREQUENCY");
    }

    static long? Colour(string word) => word.Length == 0 ? 0 : SdbModel.Colors.FirstOrDefault(kv => kv.Value.Equals(word, StringComparison.OrdinalIgnoreCase)) is { Value: not null } kv ? kv.Key : EdbEdits.ColourNumber(word);

    static List<Value> Holder(Value root, string list) => (list is "EnergyNamedSets" ? root.Field("InDBZeroFormat")?.Field(list) : root.Field(list))?.Items ?? [];

    /// <summary>A set's record as rows, or null when it holds a number no save showed.</summary>
    public static Set? Read(Value root, Kind kind, Value v)
    {
        if (SapPushover.Is(kind)) return SapPushover.Read(kind, v, at => root.Field("Functions")?.Items is { } all && at >= 1 && at <= all.Count ? all[(int)at - 1].Field("Name")?.Text : null);
        string? Name(string list, long at) => Holder(root, list) is var l && at >= 1 && at <= l.Count ? l[(int)at - 1].Field("Name")?.Text : null;
        var name = v.Field("Name")!.Text;
        var set = new Set(kind, name, []);
        var ok = true;
        Dictionary<string, string> Add(int table) { var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [kind.Key] = name }; set.Rows.Add((table, r)); return r; }
        void Put(Dictionary<string, string> r, string field, string? value) { if (value is null) ok = false; else r[field] = value; }
        if (kind == Runs)
        {
            var (cases, actions) = (v.Field("Cases")?.Items ?? [], v.Field("Actions")?.Items ?? []);
            if (cases.Count == 0 || cases.Count != actions.Count) return null;
            for (var i = 0; i < cases.Count; i++)
            {
                var r = Add(0);
                Put(r, "LoadCase", Name("LoadCases", cases[i].Number));
                Put(r, "Action", actions[i].Number switch { 1 => "Run", 0 => "Do Not Run", _ => null });
                if (i == 0) { Put(r, "MonitorOpt", MonitorWord(v.Field("Monitor")!.Number)); Put(r, "ShowMsgOpt", Messages.Word(v.Field("Messages")!.Number)); }
            }
            return ok ? set : null;
        }
        var g = Add(0);
        if (kind == Pushes)
        {
            Put(g, "Case", Name("LoadCases", v.Field("Case")!.Number));
            if (SapPushover.OfNumber(v.Field("Kind")!.Number) is not { } plot || v.Items![^1].Number != 1) return null;
            g["PlotType"] = plot.Word;
            var all = ListOf(root, plot.Kind)?.Items ?? [];
            Put(g, "ParamName", v.Field("Param")!.Number is var at && at >= 1 && at <= all.Count ? all[(int)at - 1].Field("Name")!.Text : null);
            return ok ? set : null;
        }
        if (kind == Prints)
        {
            var b = v.Items![^1].Bytes;
            if (b.Length != 59 || v.Field("BaseReac")?.Items is not { Count: 3 } at) return null;
            Put(g, Sort.Field, Sort.Word(v.Field(Sort.Place)!.Number));
            Put(g, "Unformatted", b[57] != 0 ? "Yes" : "No");
            Put(g, "ModeStart", BitConverter.ToInt32(b, 0).ToString(CultureInfo.InvariantCulture));
            Put(g, "ModeEnd", BitConverter.ToInt32(b, 4) is var end && end == 0 ? "All" : end.ToString(CultureInfo.InvariantCulture));
            for (var i = 0; i < 3; i++) Put(g, "BaseReac" + "XYZ"[i], Number(at[i].Double));
            foreach (var c in PrintChoices) Put(g, c.Field, c.Word(BitConverter.ToInt32(b, c.At)));
            foreach (var t in v.Field("Tables")?.Items ?? []) { var r = Add(1); r["SelectType"] = "Table"; r["Selection"] = t.Text; }
            foreach (var s in v.Field("Selections")?.Items ?? [])
            {
                var pick = Array.Find(Picks, p => p.First == s.Items![0].Number && p.Type == s.Items[1].Number);
                if (pick.Word is null) return null;
                var r = Add(1);
                r["SelectType"] = pick.Word;
                Put(r, "Selection", Name(pick.List, s.Items![2].Number));
            }
        }
        else if (kind == Traces)
        {
            Put(g, "Case", Name("LoadCases", v.Field("Case")!.Number));
            var (type, across) = (Holder(root, "LoadCases").ElementAtOrDefault((int)v.Field("Case")!.Number - 1)?.Field("Type")?.Number ?? 0, v.Field("Horizontal")!.Number);
            Put(g, "HorizFunc", across == 0 ? Against(type) : across == -1 ? "Time" : Name("TimeFunctions", across));
            foreach (var (f, at) in TraceNumbers) Put(g, f, Number(v.Field(at)!.Double));
            foreach (var c in TraceChoices) Put(g, c.Field, c.Word(v.Field(c.Place)!.Number));
            foreach (var f in new[] { "HorizLabel", "VertLabel" }) if (v.Field(f)!.Text is { Length: > 0 } label) g[f] = label;
            foreach (var f in v.Field("Functions")?.Items ?? [])
            {
                var r = Add(1);
                Put(r, "VertFunc", Name("TimeFunctions", f.Field("Function")!.Number));
                Put(r, Line.Field, Line.Word(f.Field(Line.Place)!.Number));
                Put(r, "LineColor", SdbModel.Colors.GetValueOrDefault(f.Field("Color")!.Number) ?? f.Field("Color")!.Number.ToString(CultureInfo.InvariantCulture));
                Put(r, "VertSF", Number(f.Field("Scale")!.Double));
            }
        }
        else
        {
            var s = v.Field("Response")!;
            Put(g, "Case", Name("LoadCases", s.Field("Case")!.Number));
            Put(g, "CoordSys", s.Field("CSys")!.Number is 0 or 1 ? "GLOBAL" : Name("CoordSystems", s.Field("CSys")!.Number));
            foreach (var c in SpectrumChoices) Put(g, c.Field, c.Word(s.Field(c.Place)!.Number));
            Put(g, "SpcWidening", Number(s.Field("Widening")!.Double));
            Put(g, "OrdSF", Number(s.Field("OrdSF")!.Double));
            foreach (var j in s.Field("Joints")?.Items ?? []) Put(Add(1), "Joint", Name("Points", j.Number));
            foreach (var d in s.Field("Dampings")?.Items ?? []) Put(Add(2), "Damping", Number(d.Double));
            var (values, kinds) = (s.Field("Freqs")?.Items ?? [], s.Field("FreqPer")?.Items ?? []);
            for (var i = 0; i < values.Count; i++)
            {
                var r = Add(3);
                r["FreqOrPer"] = i < kinds.Count && kinds[i].Number == 1 ? "Period" : "Frequency";
                r["Frequency"] = Number(values[i].Double);
                r["Period"] = Number(values[i].Double > 0 ? 1 / values[i].Double : 0);
            }
        }
        return ok ? set : null;
    }

    /// <summary>Writes a set into its record, a blank one or the file's own of that name.</summary>
    public static void Write(Set set, Value v, Func<string, string, long> place, Func<string, Value> blank)
    {
        var g = set.General;
        static Value Int(long n) => new() { Kind = RecordLayouts.Kind.Int32, Number = n };
        static Value Double(double d) => new() { Kind = RecordLayouts.Kind.Double, Bytes = BitConverter.GetBytes(d) };
        void Fill(Value holder, IEnumerable<Value> items) => SdbEdits.Fill(holder, [.. items]);
        static void Real8(Value at, double d) => at.Bytes = BitConverter.GetBytes(d);
        v.Items![0].Number = 1;
        SdbEdits.SetText(v.Field("Name")!, set.Name);
        if (set.Kind == Runs)
        {
            v.Field("NumCases")!.Number = set.Rows.Count;
            Fill(v.Field("Cases")!, set.Rows.Select(r => Int(place("LoadCases", At(r.Row, "LoadCase")))));
            Fill(v.Field("Actions")!, set.Rows.Select(r => Int(At(r.Row, "Action").Equals("Run", StringComparison.OrdinalIgnoreCase) ? 1 : 0)));
            v.Field("Monitor")!.Number = MonitorNumber(At(g, "MonitorOpt"))!.Value;
            v.Field("Messages")!.Number = Messages.Number(At(g, "ShowMsgOpt"))!.Value;
            return;
        }
        if (set.Kind == Prints)
        {
            var tables = set.Of(1).Where(r => At(r, "SelectType") == "Table").Select(r => At(r, "Selection")).ToList();
            var picks = set.Of(1).Where(r => At(r, "SelectType") != "Table").ToList();
            v.Field("NumTables")!.Number = tables.Count;
            Fill(v.Field("Tables")!, tables.Select(t => { var x = new Value { Kind = RecordLayouts.Kind.Text, Bytes = [] }; SdbEdits.SetText(x, t); return x; }));
            v.Items[4].Number = picks.Count;
            Fill(v.Field("Selections")!, picks.Select(r =>
            {
                var pick = Array.Find(Picks, p => p.Word == At(r, "SelectType"));
                var s = blank("DBINOUTSELECTIONSARRAY");
                (s.Items![0].Number, s.Items[1].Number, s.Items[2].Number) = (pick.First, pick.Type, place(pick.List, At(r, "Selection")));
                return s;
            }));
            v.Field(Sort.Place)!.Number = Sort.Number(At(g, Sort.Field))!.Value;
            Fill(v.Field("BaseReac")!, "XYZ".Select(x => Double(Real(g, "BaseReac" + x))));
            var b = v.Items[^1].Bytes = (byte[])v.Items[^1].Bytes.Clone();
            void I(int at, long n) => BitConverter.GetBytes((int)n).CopyTo(b, at);
            I(0, (long)Real(g, "ModeStart", 1));
            I(4, At(g, "ModeEnd").Equals("All", StringComparison.OrdinalIgnoreCase) ? 0 : (long)Real(g, "ModeEnd"));
            foreach (var c in PrintChoices) I(c.At, c.Number(At(g, c.Field))!.Value);
            b[57] = (byte)(At(g, "Unformatted").Equals("No", StringComparison.OrdinalIgnoreCase) ? 0 : 1);
            return;
        }
        if (set.Kind == Traces)
        {
            v.Field("Case")!.Number = place("LoadCases", At(g, "Case"));
            var usual = Against(place("CaseType", At(g, "Case")));
            v.Field("Horizontal")!.Number = At(g, "HorizFunc") == usual ? 0 : At(g, "HorizFunc") == "Time" ? -1 : place("TimeFunctions", At(g, "HorizFunc"));
            foreach (var (f, at) in TraceNumbers) Real8(v.Field(at)!, Real(g, f));
            foreach (var c in TraceChoices) v.Field(c.Place)!.Number = c.Number(At(g, c.Field))!.Value;
            foreach (var f in new[] { "HorizLabel", "VertLabel" }) SdbEdits.SetText(v.Field(f)!, At(g, f));
            v.Items[3].Number = set.Of(1).Count();
            Fill(v.Field("Functions")!, set.Of(1).Select(r =>
            {
                var f = blank("VERTFUNCTIONARRAY");
                f.Field("Function")!.Number = place("TimeFunctions", At(r, "VertFunc"));
                f.Field(Line.Place)!.Number = Line.Number(At(r, Line.Field))!.Value;
                f.Field("Color")!.Number = Colour(At(r, "LineColor")) ?? 0;
                Real8(f.Field("Scale")!, Real(r, "VertSF", 1));
                return f;
            }));
            v.Items[^1].Number = 1;
            return;
        }
        var s = v.Field("Response")!;
        if (s.Items is null)
        {
            var empty = blank("RESPONSEARRAY");
            v.Items[v.Items.IndexOf(s)] = s = new Value { Kind = RecordLayouts.Kind.Record, Name = s.Name, Class = empty.Class, Format = empty.Format, Items = empty.Items };
            s.Items![^1].Number = 1;
        }
        s.Field("CSys")!.Number = At(g, "CoordSys") == "GLOBAL" ? 1 : place("CoordSystems", At(g, "CoordSys"));
        s.Field("Case")!.Number = place("LoadCases", At(g, "Case"));
        foreach (var c in SpectrumChoices) s.Field(c.Place)!.Number = c.Number(At(g, c.Field))!.Value;
        Real8(s.Field("Widening")!, Real(g, "SpcWidening"));
        Real8(s.Field("OrdSF")!, Real(g, "OrdSF", 1));
        void Counted(string list, List<Value> items) { s.Items![s.Items.FindIndex(x => x.Name == list) - 1].Number = items.Count; Fill(s.Field(list)!, items); }
        Counted("Joints", [.. set.Of(1).Select(r => Int(place("Points", At(r, "Joint"))))]);
        Counted("Freqs", [.. set.Of(3).Select(r => Double(Real(r, "Frequency")))]);
        Fill(s.Field("FreqPer")!, set.Of(3).Select(r => Int(At(r, "FreqOrPer").Equals("Period", StringComparison.OrdinalIgnoreCase) ? 1 : 0)));
        Counted("Dampings", [.. set.Of(2).Select(r => Double(Real(r, "Damping")))]);
    }
}

public sealed partial class SdbEdits
{
    /// <summary>The named sets of one kind (B-sets-1 to B-sets-3, 2026-12-31). A set of the file with a value the Engine cannot say stays as it is.</summary>
    internal void PutNamedSets(SapSets.Kind kind, List<SapSets.Set> sets)
    {
        Unlocked();
        var block = root.Field("InDBZeroFormat");
        var holder = SapSets.ListOf(root, kind) ?? throw NoTemplate("the named sets");
        var had = holder.Items ?? [];
        long Place(string list, string name) => list == "CaseType" ? List("LoadCases")[(int)Place("LoadCases", name) - 1].Field("Type")!.Number : PlaceOf(list == "EnergyNamedSets" ? block!.Field(list)!.Items ?? [] : List(list), name, "item");
        var records = had.Where(v => SapSets.Read(root, kind, v) is null && !sets.Exists(s => s.Name == v.Field("Name")!.Text)).ToList();
        foreach (var set in sets)
        {
            var own = had.Find(x => x.Field("Name")!.Text == set.Name);
            var v = own ?? Blank(kind.Class, kind.Format);
            if (kind == SapSets.Pushes)
            {
                var g = set.General;
                v.Items![0].Number = 1;
                SetText(v.Field("Name")!, set.Name);
                v.Field("Case")!.Number = Place("LoadCases", g["Case"]);
                v.Field("Kind")!.Number = SapPushover.PlotNumber(g["PlotType"])!.Value;
                v.Field("Param")!.Number = PlaceOf(SapSets.ListOf(root, SapPushover.KindOf(g["PlotType"])!)?.Items ?? [], g["ParamName"], "pushover parameter set");
                v.Items[^1].Number = 1;
            }
            else if (SapPushover.Is(kind)) SapPushover.Write(set, v, own is null, TwoFeet / 0.6096, name => PlaceOf(List("Functions"), name, "function"), c => Blank(c, 1));
            else SapSets.Write(set, v, Place, c => Blank(c, 1));
            records.Add(v);
        }
        Fill(holder, records);
    }
}
