using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The load assignment tables of a large Engine run, from the model the Engine ran instead of asked of the program. They
/// are the engineer's input, which the Engine holds already, and ETABS took 10 minutes to list them on Ahmed's large model
/// (timed run of 2026-12-23: 975 frame loads 127 s, 1,295 frame temperatures 127 s, and the joint loads never came back).
/// The rows were set against ETABS's own of that run and are the same. A table with anything in it that is not known here
/// is asked of the program as before. The one column left out is the load's GUID.
/// </summary>
internal static class OwnLoads
{
    private const string Line = "Frame Loads Assignments - Distributed", LineHeat = "Frame Loads Assignments - Temperature", AreaHeat = "Area Load Assignments - Temperature",
        AreaSlope = "Area Load Assignments - Non-uniform", Joint = "Joint Loads Assignments - Force";

    /// <summary>The objects' own names are taken from these tables of the program, which it gives in a second or two.</summary>
    private const string Frames = "Frame Assignments - Summary", Areas = "Area Assignments - Summary", Joints = "Joint Assignments - Summary";

    /// <summary>
    /// The tables that can be given from <paramref name="m"/>, by the program's table names. <paramref name="read"/> gives one
    /// of the program's tables by name, or null when it has none. Only for ETABS, whose tables these are, and when the
    /// model is in the units (<paramref name="force"/>, <paramref name="length"/>) the program gives its tables in.
    /// </summary>
    internal static Dictionary<string, TableData> Of(StructuralModel m, CsiProgram program, string force, string length, Func<string, TableData?> read)
    {
        var made = new Dictionary<string, TableData>(StringComparer.OrdinalIgnoreCase);
        if (program.Key != CsiProgram.Etabs.Key || !Same(m.Units.Force, force) || !Same(m.Units.Length, length)) return made;
        var lengths = new Lazy<Dictionary<(string, string), double>>(() => Physical.Frames(m).GroupBy(f => (f.Label, f.Story)).ToDictionary(g => g.Key, g => g.First().Length));
        void Make(string table, string objects, IEnumerable<ObjectLoad> loads, string[] fields, Func<ObjectLoad, Dictionary<string, string>, string[]?> row)
        {
            var all = loads.ToList();
            if (all.Count == 0 || Names(read(objects)) is not { } names) return;
            var rows = new List<string[]>();
            foreach (var l in all)
            {
                if (Words(l) is not { } w || !names.TryGetValue((l.Object, l.Story), out var unique) || row(l, w) is not { } r) return;
                rows.Add([l.Story, l.Object, unique, .. r]);
            }
            made[table] = new TableData(["Story", "Label", "UniqueName", .. fields], rows);
        }
        static string Type(ObjectLoad l) => E2kText.Unquote(E2kText.Value(l.Tokens, "TYPE") ?? "").ToUpperInvariant();

        // every line load that is not a temperature or a point load is of this table: one of another kind sends it to the program
        Make(Line, Frames, m.LineLoads.Where(l => Type(l) is not ("TEMP" or "POINTF" or "POINTM")),
            ["LoadPattern", "LoadType", "Dir", "DistType", "RelDistA", "RelDistB", "AbsDistA", "AbsDistB", "ForceA", "ForceB", "MomentA", "MomentB"], (l, w) =>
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
                return [w["LC"], moment ? "Moment" : "Force", dir, "Relative", a, b, E2kText.Number(ra * full), E2kText.Number(rb * full), moment ? "" : va, moment ? "" : vb, moment ? va : "", moment ? vb : ""];
            });
        Make(LineHeat, Frames, m.LineLoads.Where(l => Type(l) == "TEMP"), ["LoadPattern", "TempType", "Temp", "JointTemp"], (_, w) => Heat(w));
        Make(AreaHeat, Areas, m.AreaLoads.Where(l => Type(l) == "TEMP"), ["LoadPattern", "TempType", "TempChange", "IncludeJts"], (_, w) => Heat(w));
        Make(AreaSlope, Areas, m.AreaLoads.Where(l => Type(l) == "NONUNIF"), ["LoadPattern", "Dir", "A", "B", "C", "D", "Restriction"], (_, w) =>
            Only(w, ["TYPE", "DIR", "LC", "A", "B", "C", "D", "RESTRICTION"]) && Direction(w["DIR"]) is { } dir
                && w["RESTRICTION"] == "All" ? [w["LC"], dir, w["A"], w["B"], w["C"], w["D"], "Use All Values"] : null);
        // a joint load of another kind (a ground displacement, a temperature) has a table of its own, asked of the program
        string[] forces = ["FX", "FY", "FZ", "MX", "MY", "MZ"];
        Make(Joint, Joints, m.PointLoads.Where(l => Type(l) is "" or "FORCE"), ["LoadPattern", .. forces, "XDim", "YDim"], (_, w) =>
            w.ContainsKey("LC") && w.Keys.All(k => k is "TYPE" or "LC" || forces.Contains(k)) ? [w["LC"], .. forces.Select(f => w.GetValueOrDefault(f, "0")), "0", "0"] : null);
        return made;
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
