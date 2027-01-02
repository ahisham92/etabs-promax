using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Model;

/// <summary>
/// ETABS's panel zone properties: the row of its form (table "Panel Zone Property Definitions") and the PANELZONE lines of its .e2k, one
/// from the other, in the words ETABS 23.2 wrote for each source, acceptance and axis (forms-054, P1 to P10, Q1 and Q2, 2027-01-02). The lines are
/// what the model keeps and the file is written from and read back as, so a property set by the form is in every file the Engine makes.
/// </summary>
public static class PanelZoneDefs
{
    public const string Heading = "PANEL ZONE PROPERTIES", Table = "Panel Zone Property Definitions", NonlinearTable = Table + " - User Nonlinear Data", After = "LINK PROPERTIES";

    static readonly (string Source, string Word)[] Sources = [("Column", "From Column"), ("Spring", "Spring Constants"), ("ASCE 41-17", "Auto ASCE 41-13"), ("Link", "Link Property"), ("User", "User Auto")];

    /// <summary>The user's acceptance values: the form's field and the .e2k's word of each level and direction.</summary>
    public static readonly (string Field, string Word)[] Moments = Levels("Mom", "MOMENT"), Rotations = Levels("Rot", "ROTATION");

    static (string, string)[] Levels(string field, string word) =>
        [.. new[] { ("Ma", "MAJOR"), ("Mi", "MINOR") }.SelectMany(d => new[] { "IO", "LS", "CP" }.Select(l => ($"User{l}{field}{d.Item1}", l + word + d.Item2)))];

    /// <summary>The PANELZONE lines of a property given as its form's row.</summary>
    public static List<string> Lines(string name, IReadOnlyDictionary<string, string> row, IReadOnlyList<Dictionary<string, string>>? nonlinear = null)
    {
        string V(string k) => row.GetValueOrDefault(k) ?? "";
        string Number(string k) => E2kText.TryNumber(V(k), out var x) ? E2kText.Number(x) : V(k).Length == 0 ? "0" : throw new ArgumentException($"{k} of panel zone {name} is not a number.");
        var source = V("Source").Length > 0 ? V("Source") : "Column";
        var word = Sources.FirstOrDefault(s => s.Source.Equals(source, StringComparison.OrdinalIgnoreCase)).Word ?? throw new ArgumentException($"There is no panel zone source '{source}'. They are {string.Join(", ", Sources.Select(s => s.Source))}.");
        var (link, direction) = (word == "Link Property", V("ActiveDir").Length > 0 ? V("ActiveDir") : "Major");
        var n = E2kText.Quote(name);
        List<string> first = ["PZENDOFFSETSRIGID", E2kText.Quote(V("OffsetRigid").Equals("No", StringComparison.OrdinalIgnoreCase) ? "No" : "Yes"), "PZACTIVEDIRECTIONS", E2kText.Quote(direction), "PZTYPE", E2kText.Quote(word)];
        if (word == "Spring Constants")
        {
            if (direction != "Minor") first.AddRange(["PZKMAJOR", Number("SpringMajor")]);
            if (direction != "Major") first.AddRange(["PZKMINOR", Number("SpringMinor")]);
        }
        if (link)
        {
            first.AddRange(["PZLINKPROP", E2kText.Quote(V("LinkProp"))]);
            if (V("Connect") is { Length: > 0 } connect && connect != "Beam-Column") first.AddRange(["PZCONNECT", E2kText.Quote(connect)]);
            if (V("AxisSource").StartsWith("User", StringComparison.OrdinalIgnoreCase)) first.AddRange(["PZANG", Number("Axis2Angle"), "PZAXIALDIR", E2kText.Quote(V("AxialDir").Length > 0 ? V("AxialDir") : "+Z")]);
        }
        if (V("Notes").Length > 0) first.AddRange(["NOTES", E2kText.Quote(V("Notes"))]);
        var lines = new List<string> { E2kText.Line(["PANELZONE", n], first) };
        // The form's "Link" is ETABS's "From Link".
        var accept = V("AcceptType") == "Link" ? "From Link" : V("AcceptType");
        if (accept.Length > 0 && accept != "None")
        {
            List<string> words = ["ACCEPTANCETYPE", E2kText.Quote(accept)];
            if (accept == "User")
            {
                var rotation = V("UserAccType") == "Rotation";
                words.AddRange(["USERACCEPTANCETYPE", E2kText.Quote(rotation ? "Rotation" : "Moment")]);
                foreach (var (field, w) in rotation ? Rotations : Moments)
                    if (direction == "Both" || field.EndsWith(direction == "Major" ? "Ma" : "Mi", StringComparison.Ordinal)) words.AddRange([w, Number(field)]);
            }
            lines.Add(E2kText.Line(["PANELZONE", n], words));
        }
        if (word == "User Auto")
            foreach (var side in Directions.Where(d => direction == "Both" || direction == d)) lines.AddRange(NonlinearLines(n, side, (nonlinear ?? []).Where(r => r.GetValueOrDefault("Direction") == side).ToList()));
        // The column's values, and its axial load ratio too where ASCE 41-17's own limits are worked out from them: that source, that acceptance, a yield moment or rotation.
        var yields = word == "User Auto" && (nonlinear ?? []).Any(r => (Yes(r.GetValueOrDefault("UseYldForce")) || Yes(r.GetValueOrDefault("UseYldDispl"))) && (direction == "Both" || r.GetValueOrDefault("Direction") == direction));
        var limits = word == "Auto ASCE 41-13" || accept == "Auto" || yields;
        if (word == "From Column" || limits)
            lines.Add(E2kText.Line(["PANELZONE", n], ["PZDOUBLER", Number("DblPlThick"), .. limits ? new[] { "PZAXIALLOADRATIO", V("AxLoadRatio").Length > 0 ? Number("AxLoadRatio") : "0.2" } : []]));
        return lines;
    }

    /// <summary>The form's row of a property's words, or null for a source these words do not say.</summary>
    public static Dictionary<string, string>? Row(string name, IReadOnlyDictionary<string, string> words)
    {
        string W(string k) => words.GetValueOrDefault(k) is { } v ? E2kText.Unquote(v) : "";
        var source = Array.Find(Sources, s => s.Word == W("PZTYPE")).Source;
        if (source is null) return null;
        var row = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Name"] = name, ["Source"] = source, ["ActiveDir"] = W("PZACTIVEDIRECTIONS"), ["OffsetRigid"] = W("PZENDOFFSETSRIGID").Equals("No", StringComparison.OrdinalIgnoreCase) ? "No" : "Yes",
            ["DblPlThick"] = W("PZDOUBLER"), ["AxLoadRatio"] = W("PZAXIALLOADRATIO"), ["SpringMajor"] = W("PZKMAJOR"), ["SpringMinor"] = W("PZKMINOR"), ["LinkProp"] = W("PZLINKPROP"), ["Connect"] = source != "Link" ? "" : W("PZCONNECT") is { Length: > 0 } connect ? connect : "Beam-Column",
            ["AxisSource"] = source != "Link" ? "" : words.ContainsKey("PZAXIALDIR") ? "User Angle" : "Column", ["AxialDir"] = W("PZAXIALDIR"), ["Axis2Angle"] = W("PZANG"),
            ["AcceptType"] = W("ACCEPTANCETYPE") is { Length: > 0 } accept ? accept : "None", ["UserAccType"] = W("USERACCEPTANCETYPE"),
        };
        foreach (var (field, w) in Moments.Concat(Rotations)) row[field] = W(w);
        row["Notes"] = W("NOTES");
        return row;
    }

    /// <summary>The PANELZONE words of each property of the model's text, one dictionary a property.</summary>
    public static List<(string Name, Dictionary<string, string> Words)> Of(StructuralModel m)
    {
        var all = new List<(string Name, Dictionary<string, string> Words)>();
        foreach (var t in m.Passthrough.Where(x => x.Heading == Heading).SelectMany(x => x.Lines).Select(E2kText.Tokenize).Where(t => t.Count > 2 && t[0] == "PANELZONE"))
        {
            var name = E2kText.Unquote(t[1]);
            var at = all.FindIndex(x => x.Name == name);
            if (at < 0) { at = all.Count; all.Add((name, new(StringComparer.OrdinalIgnoreCase))); }
            // A point of the user's curve is its name with two values: "MajorB" 0 1, the rotation first.
            for (var i = 2; i + 1 < t.Count; i += 2)
                if (t[i].StartsWith('"') && i + 2 < t.Count) { all[at].Words.TryAdd(t[i], t[i + 1] + " " + t[i + 2]); i++; }
                else all[at].Words.TryAdd(t[i], t[i + 1]);
        }
        return all;
    }

    static readonly string[] Directions = ["Major", "Minor"], Points = ["B", "BC", "C", "CD", "D", "E"];

    /// <summary>The words of each hysteresis's own values, by the table's field (as a hinge property's words, with the panel zone's prefix).</summary>
    static readonly Dictionary<string, (string Field, string Word)[]> HysteresisWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pivot"] = [("PivotAlpha1", "ALPHA1"), ("PivotAlpha2", "ALPHA2"), ("PivotBeta1", "BETA1"), ("PivotBeta2", "BETA2"), ("PivotEta", "ETA")],
        ["Concrete"] = [("ConcreteFact", "ENERGYDEGFACT")],
        ["BRB Hardening"] = [("BRBTensHF", "BRBHARDFACT"), ("BRBTensMPD", "BRBMAXSTRAIN"), ("BRBTensAPD", "BRBACCUMSTRAIN"), ("BRBTensPro", "BRBPROPORTION")],
        ["Degrading"] = [("DegTensf0", "DEGRADINGENERFACTYIELD"), ("DegTensf1", "DEGRADINGENERFACTMODDEF"), ("DegTensf2", "DEGRADINGENERFACTMAXDEF"), ("DegTensx1", "DEGRADINGMODDEFLEVEL"), ("DegTensx2", "DEGRADINGMAXDEFLEVEL"),
            ("DegTensADWF", "DEGRADINGACCDEFWTFACT"), ("DegStiff", "DEGRADINGSTIFFWTFACT"), ("DegLargeSml", "DEGRADINGLARGESMALLWTFACT")],
    };

    /// <summary>What a new record holds for them (P10); 0 for the ones not named.</summary>
    static readonly Dictionary<string, string> HysteresisDefaults = new()
    {
        ["PivotAlpha1"] = "10", ["PivotAlpha2"] = "10", ["PivotBeta1"] = "0.7", ["PivotBeta2"] = "0.7", ["BRBTensHF"] = "1", ["BRBTensMPD"] = "25", ["BRBTensAPD"] = "50",
        ["DegTensf0"] = "1", ["DegTensf1"] = "1", ["DegTensf2"] = "1", ["DegTensx1"] = "5", ["DegTensx2"] = "10",
    };

    static bool Yes(string? v) => (v ?? "").Equals("Yes", StringComparison.OrdinalIgnoreCase);

    /// <summary>The lines of one direction of a user's own nonlinear data (forms-054 P8 and P10).</summary>
    static IEnumerable<string> NonlinearLines(string quoted, string side, List<Dictionary<string, string>> rows)
    {
        var (p, first) = ("PZUSER" + side.ToUpperInvariant(), rows.FirstOrDefault());
        string V(string k) => first?.GetValueOrDefault(k) ?? "";
        string Number(string v) => E2kText.TryNumber(v, out var x) ? E2kText.Number(x) : v;
        if (V("Type") is "" or "Linear")
        {
            yield return E2kText.Line(["PANELZONE", quoted], [p + "NLTYPE", "\"Linear\"", .. V("LinearStiff").Length > 0 ? new[] { p + "NLLINEARSTIFFNESS", Number(V("LinearStiff")) } : []]);
            yield break;
        }
        var (bc, cd) = (Yes(V("AddBC")), Yes(V("AddCD")));
        yield return E2kText.Line(["PANELZONE", quoted], [p + "NLTYPE", "\"Nonlinear\"", .. bc ? new[] { p + "BCPOINTSEXPOSED", "\"Yes\"" } : [], .. cd ? new[] { p + "CDPOINTSEXPOSED", "\"Yes\"" } : []]);
        foreach (var point in Points)
            if ((point != "BC" || bc) && (point != "CD" || cd) && rows.Find(r => r.GetValueOrDefault("Point") == point) is { } at)
                yield return E2kText.Line(["PANELZONE", quoted], [$"\"{side}{point}\"", Number(at.GetValueOrDefault("Displ") ?? "0"), Number(at.GetValueOrDefault("Force") ?? "0")]);
        var words = new List<string>();
        if (!Yes(V("UseYldForce"))) words.AddRange([p + "MOMENTSF", Number(V("FDPosForSF"))]);
        if (!Yes(V("UseYldDispl"))) words.AddRange([p + "ROTATIONSF", Number(V("FDPosDispSF"))]);
        words.AddRange([p + "BEYONDPOINTE", V("BeyondE").StartsWith("Extrap", StringComparison.OrdinalIgnoreCase) ? "\"Extrapolate\"" : "\"Drop\""]);
        var hysteresis = V("HysType").Length > 0 ? V("HysType") : "Isotropic";
        words.AddRange([p + "HYSTYPE", E2kText.Quote(hysteresis)]);
        foreach (var (field, w) in HysteresisWords.GetValueOrDefault(hysteresis) ?? []) if (V(field).Length > 0) words.AddRange([p + w, Number(V(field))]);
        yield return E2kText.Line(["PANELZONE", quoted], words);
    }

    /// <summary>The rows of ETABS's User Nonlinear Data table of a property's words.</summary>
    public static List<Dictionary<string, string>> NonlinearRows(string name, IReadOnlyDictionary<string, string> words)
    {
        var rows = new List<Dictionary<string, string>>();
        foreach (var side in Directions)
        {
            string W(string k) => words.GetValueOrDefault("PZUSER" + side.ToUpperInvariant() + k) is { } v ? E2kText.Unquote(v) : "";
            if (W("NLTYPE") is not { Length: > 0 } type) continue;
            Dictionary<string, string> New() => new(StringComparer.Ordinal) { ["Name"] = name, ["Direction"] = side };
            var first = New();
            first["Type"] = type;
            if (type == "Linear") { first["LinearStiff"] = W("NLLINEARSTIFFNESS"); rows.Add(first); continue; }
            (first["AddBC"], first["AddCD"]) = (Yes(W("BCPOINTSEXPOSED")) ? "Yes" : "No", Yes(W("CDPOINTSEXPOSED")) ? "Yes" : "No");
            (first["UseYldForce"], first["UseYldDispl"]) = (W("MOMENTSF").Length == 0 ? "Yes" : "No", W("ROTATIONSF").Length == 0 ? "Yes" : "No");
            if (W("MOMENTSF").Length > 0) first["FDPosForSF"] = W("MOMENTSF");
            if (W("ROTATIONSF").Length > 0) first["FDPosDispSF"] = W("ROTATIONSF");
            (first["BeyondE"], first["HysType"]) = (W("BEYONDPOINTE").StartsWith("Extrap", StringComparison.OrdinalIgnoreCase) ? "Extrapolated" : "Drops to Zero", W("HYSTYPE") is { Length: > 0 } h ? h : "Isotropic");
            foreach (var (field, w) in HysteresisWords.GetValueOrDefault(first["HysType"]) ?? []) if (W(w).Length > 0) first[field] = W(w);
            foreach (var point in Points)
                if (words.GetValueOrDefault($"\"{side}{point}\"")?.Split(' ') is [var displ, var force])
                {
                    var row = first.ContainsKey("Point") ? New() : first;
                    (row["Point"], row["Force"], row["Displ"]) = (point, force, displ);
                    if (row != first) rows.Add(row); else rows.Add(first);
                }
        }
        return rows;
    }

    /// <summary>The rows of one of the two tables, of every property the model has.</summary>
    public static IEnumerable<Dictionary<string, string>> Rows(StructuralModel m, string table) =>
        table == Table ? Of(m).Select(z => Row(z.Name, z.Words)).OfType<Dictionary<string, string>>() : Of(m).SelectMany(z => NonlinearRows(z.Name, z.Words));

    /// <summary>What a hinge of these nonlinear rows would be: the record keeps a panel zone's curve as it keeps a hinge's. Null with why when
    /// something is missing.</summary>
    internal static EdbEdits.UserHinge? Curve(string name, IReadOnlyList<Dictionary<string, string>> rows, out string? why)
    {
        const string as_ = "Hinge Definitions - Moment M3";
        var given = WithoutA(rows).Select(r => r.Where(kv => kv.Key is not ("Direction" or "Type" or "LinearStiff")).ToDictionary(kv => kv.Key, kv => kv.Value)).ToList();
        if (given.Count == 0) { why = "points B to E"; return null; }
        foreach (var r in given) r["Name"] = name;
        var f = given[0];
        (f["IsSymmetric"], f["FDType"], f["IOPos"], f["LSPos"], f["CPPos"]) = ("Yes", "Moment-Rotation", "2", "4", "6");
        f["BeyondE"] = (f.GetValueOrDefault("BeyondE") ?? "").StartsWith("Extrap", StringComparison.OrdinalIgnoreCase) ? "Extrapolated" : "Drops to Zero";
        foreach (var k in new[] { "UseYldForce", "UseYldDispl" }) if (string.IsNullOrEmpty(f.GetValueOrDefault(k))) f[k] = "No";
        if (string.IsNullOrEmpty(f.GetValueOrDefault("HysType"))) f["HysType"] = "Isotropic";
        if (f["HysType"] == "Degrading") f["DegSym"] = "Yes";
        var h = EdbSave.HingeFromRows(new StructuralModel { DefinitionTables = new(StringComparer.OrdinalIgnoreCase) { [as_] = given } }, name, out why);
        // ETABS leaves the negative side's factors at 1, and the points between B, C and D that are not shown where a new record has them (P8).
        return h is null ? null : h with { NegForceSF = 1, NegDisplSF = 1, BC = h.AddBC ? h.BC : ((1, 13), (-1, -13)), CD = h.AddCD ? h.CD : ((1, 13), (-1, -13)) };
    }

    /// <summary>Puts what the form set for a property, in one of its two tables, into the model's lines; no row of the first takes it out.
    /// Gives back the rows as the model has them now.</summary>
    internal static IReadOnlyList<Dictionary<string, string>> Put(StructuralModel m, string table, string name, IReadOnlyList<Dictionary<string, string>> rows)
    {
        var had = Of(m).Find(z => z.Name == name).Words;
        var nonlinear = had is null ? [] : NonlinearRows(name, had);
        if (table == NonlinearTable) rows = WithoutA(rows);
        List<string> made = [];
        if (table == NonlinearTable)
        {
            if ((had is null ? null : Row(name, had)) is not { } zone || zone["Source"] != "User")
                return rows.Count == 0 ? [] : throw new ArgumentException($"{name} is not a panel zone property with user nonlinear data: set its Source to User first.");
            rows = Filled(m, zone, rows);
            foreach (var side in rows.Where(r => r.GetValueOrDefault("Direction") is { Length: > 0 }).GroupBy(r => r["Direction"]))
                if (side.First().GetValueOrDefault("Type") is not (null or "" or "Linear") && Curve(name, [.. side], out var why) is null) throw new ArgumentException($"The {side.Key.ToLowerInvariant()} direction of panel zone {name}: {why}.");
            made = Lines(name, zone, rows);
        }
        else if (rows.Count > 0) made = Lines(name, rows[0], Filled(m, rows[0], nonlinear));
        var section = m.Passthrough.Find(x => x.Heading == Heading);
        if (section is null)
        {
            if (made.Count == 0) return [];
            m.Passthrough.Add(section = new RawSection { Heading = Heading, After = After });
        }
        bool Mine(string l) => E2kText.Tokenize(l) is { Count: > 1 } t && t[0] == "PANELZONE" && E2kText.Unquote(t[1]) == name;
        var at = section.Lines.FindIndex(Mine);
        section.Lines.RemoveAll(Mine);
        section.Lines.InsertRange(at < 0 ? section.Lines.Count : at, made);
        if (section.Lines.Count == 0) m.Passthrough.Remove(section);
        return [.. Rows(m, table).Where(r => r["Name"] == name)];
    }

    /// <summary>The form's point A, always 0 and 0, is no row of ETABS's: what its row says of the whole curve goes to the next one.</summary>
    static List<Dictionary<string, string>> WithoutA(IReadOnlyList<Dictionary<string, string>> rows)
    {
        var all = rows.Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal)).ToList();
        for (var i = all.Count - 1; i >= 0; i--)
        {
            if (all[i].GetValueOrDefault("Point") != "A") continue;
            if (all.Skip(i + 1).FirstOrDefault(r => r.GetValueOrDefault("Direction") == all[i].GetValueOrDefault("Direction")) is { } next) foreach (var (k, v) in all[i]) next.TryAdd(k, v);
            all.RemoveAt(i);
        }
        return all;
    }

    /// <summary>The user data with ETABS's own default, a linear stiffness of 35 kN-m a radian (P10), for an active direction that gives none.</summary>
    static List<Dictionary<string, string>> Filled(StructuralModel m, IReadOnlyDictionary<string, string> zone, IReadOnlyList<Dictionary<string, string>> rows)
    {
        var all = rows.ToList();
        var stiffness = ModelUnits.ForceKn(m.Units.Force) is { } f && ModelUnits.LengthM(m.Units.Length) is { } l ? E2kText.Number(ModelUnits.Round(35 / (f * l))) : "35000000";
        foreach (var side in Directions)
            if (all.Find(r => r.GetValueOrDefault("Direction") == side) is not { } first) all.Add(new() { ["Direction"] = side, ["Type"] = "Linear", ["LinearStiff"] = stiffness });
            else if (first.GetValueOrDefault("Type") is null or "" or "Linear" && string.IsNullOrEmpty(first.GetValueOrDefault("LinearStiff"))) first["LinearStiff"] = stiffness;
            else if (HysteresisWords.ContainsKey(first.GetValueOrDefault("HysType") ?? ""))
                foreach (var (field, _) in HysteresisWords[first["HysType"]]) if (string.IsNullOrEmpty(first.GetValueOrDefault(field))) first[field] = HysteresisDefaults.GetValueOrDefault(field) ?? "0";
        return all;
    }
}
