using CsiProMax.Assistant.Etabs;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The load assignment tables of a large Engine run, from the model the Engine ran instead of asked of the program. They
/// are the engineer's input, which the Engine holds already, and ETABS took 10 minutes to list them on Ahmed's large model
/// (timed run of 2026-12-23: 975 frame loads 127 s, 1,295 frame temperatures 127 s, and the joint loads never came back).
/// The rows were set against ETABS's own of that run and are the same. A table with anything in it that is not known here
/// is asked of the program as before. The one column left out is the load's GUID.
///
/// SAFE's five tables (Ahmed 2026-12-30) are laid out as SAFE 20.1 lists them for Ehab's three analysed models: no story
/// or label, and a top and a bottom temperature. The joint loads' field names are SAFE 23.1's own (field test of
/// 2026-11-27); the others are ETABS's for the same column, and SAFE's own heading where ETABS has none: those names are not proven.
/// </summary>
internal static class OwnLoads
{
    private const string Line = "Frame Loads Assignments - Distributed", LineHeat = "Frame Loads Assignments - Temperature", AreaHeat = "Area Load Assignments - Temperature",
        AreaSlope = "Area Load Assignments - Non-uniform", AreaEven = "Area Load Assignments - Uniform", Joint = "Joint Loads Assignments - Force";

    /// <summary>The objects' own names are taken from these tables of the program, which it gives in a second or two.</summary>
    private const string Frames = "Frame Assignments - Summary", Areas = "Area Assignments - Summary", Joints = "Joint Assignments - Summary";

    /// <summary>
    /// The tables that can be given from <paramref name="m"/>, by the program's table names. <paramref name="read"/> gives one
    /// of the program's tables by name, or null when it has none. Only for ETABS and SAFE, whose tables these are; ETABS's when the
    /// model is in the units (<paramref name="force"/>, <paramref name="length"/>) it gives its tables in, SAFE's turned into those.
    /// <paramref name="file"/>: the model file that ran, for SAFE, whose tables have no label to tell an object's name by.
    /// </summary>
    internal static Dictionary<string, TableData> Of(StructuralModel m, CsiProgram program, string force, string length, Func<string, TableData?> read, string? file = null)
    {
        var made = new Dictionary<string, TableData>(StringComparer.OrdinalIgnoreCase);
        var safe = program.Key == CsiProgram.Safe.Key;
        var alike = Same(m.Units.Force, force) && Same(m.Units.Length, length);
        if (program.Key != CsiProgram.Etabs.Key && !safe || !alike && !safe) return made;
        // SAFE gives its tables in the units it shows, which need not be the model's: each value is turned into those (Ahmed 2027-01-01). A degree is another where
        // one is metric and the other is not, so the temperatures of such a model are asked of SAFE.
        double f = 1, l1 = 1;
        if (!alike)
        {
            if (ModelTables.UnitFactor(m.Units.Force) is not { } f0 || ModelTables.UnitFactor(force) is not { } f2 || ModelTables.UnitFactor(m.Units.Length) is not { } m0 || ModelTables.UnitFactor(length) is not { } m2) return made;
            (f, l1) = (f0 / f2, m0 / m2);
        }
        var degrees = alike || Inches(m.Units.Length) == Inches(length);
        static bool Inches(string unit) => unit.Trim().ToLowerInvariant() is "in" or "inch" or "ft";
        // as written where the units are the same, so that no digit changes
        string To(string v, double by) => alike ? v : E2kText.TryNumber(v, out var n) ? E2kText.Number(double.Parse((n * by).ToString("G12", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture)) : v;
        var lengths = new Lazy<Dictionary<(string, string), double>>(() => Physical.Frames(m).GroupBy(f => (f.Label, f.Story)).ToDictionary(g => g.Key, g => g.First().Length));
        var named = new Lazy<Dictionary<EdbObjectIds.Key, EdbObjectIds.Id>?>(() => FileNames(m, file));
        void Make(string table, string objects, IEnumerable<ObjectLoad> loads, string[] fields, Func<ObjectLoad, Dictionary<string, string>, string[]?> row)
        {
            var all = loads.ToList();
            if (all.Count == 0) return;
            var ids = safe ? SafeNames(named.Value, objects, all, read(objects)) : Names(read(objects));
            if (ids is not { } names) return;
            var rows = new List<string[]>();
            foreach (var l in all)
            {
                if (Words(l) is not { } w || !names.TryGetValue((l.Object, l.Story), out var unique) || row(l, w) is not { } r) return;
                rows.Add(safe ? [unique, .. r] : [l.Story, l.Object, unique, .. r]);
            }
            made[table] = new TableData(safe ? ["UniqueName", .. fields] : ["Story", "Label", "UniqueName", .. fields], rows);
        }
        static string Type(ObjectLoad l) => E2kText.Unquote(E2kText.Value(l.Tokens, "TYPE") ?? "").ToUpperInvariant();

        // every line load that is not a temperature or a point load is of this table: one of another kind sends it to the program
        Make(Line, Frames, m.LineLoads.Where(l => Type(l) is not ("TEMP" or "POINTF" or "POINTM")),
            [.. LineFields, .. safe ? Array.Empty<string>() : ["MomentA", "MomentB"]], (l, w) =>
            {
                var type = w["TYPE"].ToUpperInvariant();
                var moment = type is "UNIFM" or "TRAPM";
                var even = type is "UNIFF" or "UNIFM";
                var kind = moment ? "M" : "F";
                if (type is not ("UNIFF" or "UNIFM" or "TRAPF" or "TRAPM")
                    || !Only(w, even ? ["TYPE", "DIR", "LC", kind + "VAL"] : ["TYPE", "DIR", "LC", kind + "START", kind + "END", "RDSTART", "RDEND"])
                    || Direction(w["DIR"]) is not { } dir || !lengths.Value.TryGetValue((l.Object, l.Story), out var full)) return null;
                var (a, b) = even ? ("0", "1") : (w["RDSTART"], w["RDEND"]);
                var (va, vb) = even ? (w[kind + "VAL"], w[kind + "VAL"]) : (w[kind + "START"], w[kind + "END"]);
                if (!E2kText.TryNumber(a, out var ra) || !E2kText.TryNumber(b, out var rb) || !E2kText.TryNumber(va, out _) || !E2kText.TryNumber(vb, out _)) return null;
                if (safe) return moment ? null : [w["LC"], "Force", dir, "Relative", a, b, To(E2kText.Number(ra * full), l1), To(E2kText.Number(rb * full), l1), To(va, f / l1), To(vb, f / l1)];
                return [w["LC"], moment ? "Moment" : "Force", dir, "Relative", a, b, E2kText.Number(ra * full), E2kText.Number(rb * full), moment ? "" : va, moment ? "" : vb, moment ? va : "", moment ? vb : ""];
            });
        if (safe)
        {
            string[] heat = ["LoadPattern", "Top Temperature", "Bottom Temperature"];
            if (degrees) Make(LineHeat, Frames, m.LineLoads.Where(l => Type(l) == "TEMP"), heat, (_, w) => TwoFaces(w));
            if (degrees) Make(AreaHeat, Areas, m.AreaLoads.Where(l => Type(l) == "TEMP"), heat, (_, w) => TwoFaces(w));
            // every floor load that is not a temperature or of a table of its own is of this one: one of another kind sends it to the program
            Make(AreaEven, Areas, m.AreaLoads.Where(l => Type(l) is not ("TEMP" or "NONUNIF")), ["LoadPattern", "Dir", "Load"], (l, w) =>
                Only(w, ["TYPE", "DIR", "LC", "FVAL"]) && w["TYPE"].Equals("UNIFF", StringComparison.OrdinalIgnoreCase) && Direction(w["DIR"]) is { } dir && E2kText.TryNumber(w["FVAL"], out _) ? [w["LC"], dir, To(w["FVAL"], f / l1 / l1)] : null);
            Make(Joint, Joints, m.PointLoads.Where(l => Type(l) is "" or "FORCE"), JointFields, (_, w) => JointRow(w) is { } r ? [r[0], .. r[1..4].Select(v => To(v, f)), .. r[4..7].Select(v => To(v, f * l1)), r[7], r[8]] : null);
            return made;
        }
        Make(LineHeat, Frames, m.LineLoads.Where(l => Type(l) == "TEMP"), ["LoadPattern", "TempType", "Temp", "JointTemp"], (_, w) => Heat(w));
        Make(AreaHeat, Areas, m.AreaLoads.Where(l => Type(l) == "TEMP"), ["LoadPattern", "TempType", "TempChange", "IncludeJts"], (_, w) => Heat(w));
        Make(AreaSlope, Areas, m.AreaLoads.Where(l => Type(l) == "NONUNIF"), ["LoadPattern", "Dir", "A", "B", "C", "D", "Restriction"], (_, w) =>
            Only(w, ["TYPE", "DIR", "LC", "A", "B", "C", "D", "RESTRICTION"]) && Direction(w["DIR"]) is { } dir
                && w["RESTRICTION"] == "All" ? [w["LC"], dir, w["A"], w["B"], w["C"], w["D"], "Use All Values"] : null);
        // a joint load of another kind (a ground displacement, a temperature) has a table of its own, asked of the program
        Make(Joint, Joints, m.PointLoads.Where(l => Type(l) is "" or "FORCE"), JointFields, (_, w) => JointRow(w));
        return made;
    }

    private static readonly string[] LineFields = ["LoadPattern", "LoadType", "Dir", "DistType", "RelDistA", "RelDistB", "AbsDistA", "AbsDistB", "ForceA", "ForceB"];
    private static readonly string[] Forces = ["FX", "FY", "FZ", "MX", "MY", "MZ"], JointFields = ["LoadPattern", .. Forces, "XDim", "YDim"];

    private static string[]? JointRow(Dictionary<string, string> w) =>
        w.ContainsKey("LC") && w.Keys.All(k => k is "TYPE" or "LC" || Forces.Contains(k)) ? [w["LC"], .. Forces.Select(f => w.GetValueOrDefault(f, "0")), "0", "0"] : null;

    /// <summary>SAFE's temperatures: the two faces', the same one twice where the Engine has one.</summary>
    private static string[]? TwoFaces(Dictionary<string, string> w) => Only(w, ["TYPE", "LC", "T"]) ? [w["LC"], w["T"], w["T"]] : Only(w, ["TYPE", "LC", "T", "TEMPTOP", "TEMPBOT"]) ? [w["LC"], w["TEMPTOP"], w["TEMPBOT"]] : null;

    /// <summary>
    /// SAFE's names of the objects with a load, from the model file. Null when that cannot be read, or an object is not in the program's own list.
    /// </summary>
    private static Dictionary<(string Label, string Story), string>? SafeNames(Dictionary<EdbObjectIds.Key, EdbObjectIds.Id>? file, string objects, List<ObjectLoad> loads, TableData? t)
    {
        if (file is null || t is null || t.Fields.ToList().IndexOf("UniqueName") is not (>= 0 and var at)) return null;
        var had = t.Rows.Select(r => r[at]).ToHashSet(StringComparer.Ordinal);
        var kind = objects == Frames ? EdbObjectIds.Kind.Frame : objects == Areas ? EdbObjectIds.Kind.Shell : EdbObjectIds.Kind.Joint;
        var names = new Dictionary<(string, string), string>();
        foreach (var l in loads)
            if (file.GetValueOrDefault(new(kind, l.Object, l.Story))?.Name is { Length: > 0 } name && had.Contains(name)) names[(l.Object, l.Story)] = name; else return null;
        return names;
    }

    private static Dictionary<EdbObjectIds.Key, EdbObjectIds.Id>? FileNames(StructuralModel m, string? file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var had = EdbObjectIds.OfFile(file);
            var names = EdbObjectIds.Of(m, had);
            foreach (var (key, id) in had) names.TryAdd(key, id); // a joint in the middle of a slab, which no object of the model stands on
            return names;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException or InvalidOperationException or FormatException) { return null; }
    }

    private static bool Same(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string[]? Heat(Dictionary<string, string> w) => Only(w, ["TYPE", "LC", "T"]) ? [w["LC"], "Temperature", w["T"], "No"] : null;

    private static bool Only(Dictionary<string, string> w, string[] words) => w.Count == words.Length && words.All(w.ContainsKey);

    /// <summary>A load's words and their values; null when they do not go in pairs, or one comes twice.</summary>
    private static Dictionary<string, string>? Words(ObjectLoad l)
    {
        var w = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (l.Tokens.Count % 2 != 0) return null;
        for (var i = 0; i < l.Tokens.Count; i += 2) if (!w.TryAdd(l.Tokens[i], E2kText.Unquote(l.Tokens[i + 1]))) return null;
        return w;
    }

    /// <summary>The directions seen in ETABS's own rows; a table with a load in another one is asked of the program.</summary>
    private static string? Direction(string dir) => dir.ToUpperInvariant() switch { "GRAV" => "Gravity", "1" => "Local-1", "2" => "Local-2", "3" => "Local-3", _ => null };

    /// <summary>Each object's unique name by its label and story; null when the table does not give them, or gives two the same.</summary>
    private static Dictionary<(string Label, string Story), string>? Names(TableData? t)
    {
        if (t is null) return null;
        var f = t.Fields.ToList();
        int story = f.IndexOf("Story"), label = f.IndexOf("Label"), unique = f.IndexOf("UniqueName");
        if (story < 0 || label < 0 || unique < 0) return null;
        var names = new Dictionary<(string, string), string>();
        foreach (var r in t.Rows) if (!names.TryAdd((r[label], r[story]), r[unique])) return null;
        return names;
    }
}
