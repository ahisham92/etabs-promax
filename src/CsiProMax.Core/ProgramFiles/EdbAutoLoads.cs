using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Lateral;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The Engine's code load on a pattern (set_lateral_load, <see cref="LateralDef"/>) as the line ETABS's own .EDB reads
/// back to (SEISMIC "pattern" "code" ...), so that EdbSave writes ETABS's own automatic lateral load record and ETABS
/// works the loads out itself when it analyses (Ahmed 2026-12-04: the writer keeps the definition; house rule: results
/// come from the program). The Engine's story forces (the pattern's joint loads) are its own preview of them and are
/// not written.
/// </summary>
public static class EdbAutoLoads
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The line, or the reason there is none yet (<paramref name="why"/>).</summary>
    public static string? Line(StructuralModel m, LoadPattern p, out string why)
    {
        why = "";
        if (p.Auto is not { } def) { why = "it has no code load"; return null; }
        var code = LateralCodes.Find(def.Kind, def.Code, m.Target);
        if (code is null) { why = $"the {def.Kind.ToLowerInvariant()} code {def.Code} is not one the Engine has"; return null; }
        string Text(string key) => def.Get(key) ?? code.Params.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Default ?? "";
        if (m.Stories.Count < 2) { why = "the model has no stories above its base"; return null; }
        var top = Text("TopStory") is { Length: > 0 } t ? t : m.Stories[^1].Name;
        var bottom = Text("BottomStory") is { Length: > 0 } b ? b : m.Stories[0].Name;
        if (code.Family == "user-loads") return Forces(m, p, code, out why);
        if (code.Family == LateralCodes.ProgramFamily) return Program(p, code, Text, top, bottom, out why);
        if (code.Kind == LateralCodes.Wind) return Wind(p, code, Text, top, bottom, out why);
        var dir = Text("Dir").ToUpperInvariant().Replace(" ", "");
        if (dir is not ("X" or "Y" or "X+ECC" or "Y+ECC" or "X-ECC" or "Y-ECC")) { why = $"the direction {Text("Dir")}"; return null; }
        var head = new List<string> { "SEISMIC", E2kText.Quote(p.Name) };
        var tail = new List<string> { "DIR", E2kText.Quote(dir) };
        if (dir.Contains("ECC", StringComparison.Ordinal)) tail.AddRange(["ECC", E2kText.Number(Number(Text("Ecc")) ?? 0.05)]);
        tail.AddRange(["TOPSTORY", E2kText.Quote(top), "BOTTOMSTORY", E2kText.Quote(bottom)]);

        // User Coefficient is ETABS's own code: C and K as given.
        if (code.Family == "user-coefficient")
        {
            if (Number(Text("C")) is not { } c || Number(Text("K")) is not { } k) { why = "C and K must be numbers"; return null; }
            return E2kText.Line([.. head, E2kText.Quote("User Coefficient"), .. tail, "SHEARCOEFF", E2kText.Number(c), "HEIGHTEXPONENT", E2kText.Number(k)]);
        }
        // Any other code: ETABS's own record of that code (request 11 L03: every code ETABS 23.2 lists, saved by ETABS
        // and read back to these words; L06: the four Ct and x choices of ASCE 7), with the Engine's inputs. A code
        // ETABS does not list (IBC, SBC, NSCP, UBC 94, BOCA, NBC 97, ECP, the Engine's own spectrum) is refused, as is an
        // input ETABS's record has no place for (coordinator 2026-12-05: never stand one code in for another).
        double? hnM = m.StoryIndex(top) is var ti and >= 0 && m.StoryIndex(bottom) is var bi and >= 0 && CsiTables.ModelTables.UnitFactor(m.Units.Length) is { } toM
            ? (m.Elevation(ti) - m.Elevation(bi)) * toM : null;
        var rest = SeismicWords(code, Text, def, hnM, out why);
        return rest is null ? null : E2kText.Line([.. head, E2kText.Quote(rest[0]), .. tail, .. rest.Skip(1)]);
    }

    /// <summary>ETABS's code name then its words after the stories, for an Engine seismic code (null with why).</summary>
    static List<string>? SeismicWords(LateralCode code, Func<string, string> text, LateralDef def, double? hnM, out string whyOut)
    {
        var why = "";
        var result = Body();
        whyOut = why;
        return result;

        List<string>? Body()
        {
            string N(double d) => E2kText.Number(d);
            double? Num(string key) => Number(text(key));
            string Q(string t) => E2kText.Quote(t);
            var user = text("Period").Equals("User", StringComparison.OrdinalIgnoreCase);
            double? userT = user ? Num("UserT") : null;
            if (user && userT is null) { why = "a user period with no T"; return null; }
            // The Engine's Ct and x, in metres: from its own system list unless given.
            var (ct0, x0) = SystemCt(code.Family, text("System"));
            var (ct, x) = (Num("Ct") ?? ct0, Num("x") ?? x0);
            static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-4 * Math.Max(1, Math.Abs(b));
            // A period ETABS has no Ct choice for is given to it as the user period the Engine worked out (Ta), so ETABS
            // takes the same period.
            List<string>? UserPeriod(string word = "USERT")
            {
                var t = userT ?? (def.Results.TryGetValue("Ta", out var ta) ? ta : (double?)null);
                return t is { } tt ? ["PERIODTYPE", Q("USER"), word, N(tt)] : null;
            }
            List<string>? AscePeriod()
            {
                if (user) return UserPeriod();
                // ETABS's list (L06): 0 0.028/0.8, 1 0.016/0.9, 2 0.03/0.75, 3 0.02/0.75 (ft); the Engine's are the same in metres.
                (double Ct, double X)[] list = [(0.0724, 0.8), (0.0466, 0.9), (0.0731, 0.75), (0.0488, 0.75)];
                var at = Array.FindIndex(list, c => Near(c.X, x) && Math.Abs(c.Ct - ct) <= 0.0002);
                return at >= 0 ? ["PERIODTYPE", Q("APPROXIMATE"), "CTTYPE", N(at)] : UserPeriod();
            }
            bool Blank(params string[] keys)
            {
                foreach (var k in keys) if (text(k).Length > 0) { why = $"{k} given directly, which ETABS's {code.Name} record takes from the site class (its option for it was not saved)"; return false; }
                return true;
            }
            string? Site(string[] ours, string[] etabs)
            {
                var at = Array.IndexOf(ours, text("SiteClass").ToUpperInvariant());
                if (at < 0) why = $"site class {text("SiteClass")}";
                return at < 0 ? null : etabs[at];
            }
            // NBCC's approximate period Ct hn^x (4.1.8.11), when the Engine's forces were not worked out (no weight yet).
            double? NbccTa() => hnM is { } hn && hn > 0 ? ct * Math.Pow(hn, x) : null;
            string[] abcde = ["A", "B", "C", "D", "E"];
            List<string> w;
            switch (code.Family, code.Name)
            {
                case ("asce7", "ASCE 7-05" or "ASCE 7-10" or "ASCE 7-16"):
                {
                    if (!Blank("Fa", "Fv", "SDS", "SD1") || AscePeriod() is not { } period || Site(abcde, abcde) is not { } site) { why = why.Length > 0 ? why : "no period"; return null; }
                    w = [code.Name, .. period];
                    if (code.Name != "ASCE 7-16") w.AddRange(["OPTION", "USER"]);
                    w.AddRange(["R", N(Num("R") ?? 8), "OMEGA", N(Num("Omega") ?? 3), "CD", N(Num("Cd") ?? 5.5), "I", N(Num("I") ?? 1), "SITECLASS", Q(site),
                        "Ss", N(Num("Ss") ?? 1.5), "S1", N(Num("S1") ?? 0.6), "TL", N(Num("TL") ?? 8)]);
                    return w;
                }
                case ("asce7", "KBC 2016"):
                {
                    if (!Blank("Fa", "Fv", "SDS", "SD1") || AscePeriod() is not { } period || Site(abcde, ["SA", "SB", "SC", "SD", "SE"]) is not { } site) { why = why.Length > 0 ? why : "no period"; return null; }
                    return [code.Name, .. period, "R", N(Num("R") ?? 8), "OMEGA", N(Num("Omega") ?? 3), "CD", N(Num("Cd") ?? 5.5), "I", N(Num("I") ?? 1),
                        "SITECLASS", Q(site), "Ss", N(Num("Ss") ?? 1.5), "S1", N(Num("S1") ?? 0.6)];
                }
                case ("asce7", "ASCE 7-22"):
                {
                    if (AscePeriod() is not { } period || Num("SDS") is not { } sds || Num("SD1") is not { } sd1) { why = "ASCE 7-22 needs SDS and SD1"; return null; }
                    // ETABS's 7-22 record takes SDS and SD1 as given (method 2, site class "Default", L03 S07).
                    return [code.Name, .. period, "METHODTYPE", Q("2"), "SITECLASS", Q("DEFAULT"), "Sds", N(sds), "Sd1", N(sd1), "TL", N(Num("TL") ?? 8), "S1", N(Num("S1") ?? 0.6),
                        "R", N(Num("R") ?? 8), "I", N(Num("I") ?? 1), "OMEGA", N(Num("Omega") ?? 3), "CD", N(Num("Cd") ?? 5.5)];
                }
                case ("ubc97", "UBC 97"):
                {
                    // ETABS's Method A Ct is the feet one (0.035, 0.030, 0.020 for x 0.75); the Engine's is in metres.
                    List<string>? period = user || !Near(x, 0.75) ? UserPeriod() : ["PERIODTYPE", Q("METHODA"), "CT", N(Math.Round(ct * Math.Pow(0.3048, 0.75), 6))];
                    if (period is null) { why = "no period"; return null; }
                    // Na and Nv are 1 for a source 15 km or more away (ETABS's own default, type B at 15 km); any other is refused.
                    if (Num("Na") is { } na && na != 1 || Num("Nv") is { } nv && nv != 1) { why = "near-source Na or Nv other than 1: ETABS's record holds a source type and distance instead"; return null; }
                    w = ["UBC 97", .. period];
                    if (Num("Ca") is { } ca && Num("Cv") is { } cv) w.AddRange(["Ca", N(ca), "Cv", N(cv)]);
                    else w.AddRange(["SOIL", Q(text("SoilType")), "Z", N(Num("Z") ?? 0.4)]);
                    w.AddRange(["SOURCETYPE", Q("B"), "SOURCEDIST", "15", "I", N(Num("I") ?? 1), "R", N(Num("R") ?? 8.5)]);
                    return w;
                }
                case ("ec8", "Eurocode 8 2004"):
                {
                    // CEN Default: S, TB, TC, TD and beta are the code's own (ETABS takes them from the country).
                    if (!Blank("S", "TB", "TC", "TD")) return null;
                    if (Num("Beta") is { } beta && beta != 0.2) { why = $"a lower bound beta of {beta}; ETABS's CEN Default takes 0.2"; return null; }
                    List<string>? period = user || !Near(x, 0.75) ? UserPeriod() : ["PERIODTYPE", Q("APPROXIMATE"), "CT", N(ct)];
                    if (period is null || period[1] == Q("USER")) { why = "a user period, which ETABS's Eurocode 8 record has no place for"; return null; }
                    var lambda = Num("Lambda") ?? (def.Results.TryGetValue("lambda", out var l) ? l : 1);
                    return ["EUROCODE8 2004", .. period, "COUNTRY", Q("CEN Default"), "AG", N((Num("ag") ?? 0.25) * (Num("GammaI") ?? 1)), "SPECTRUMTYPE", text("SpectrumType") is "2" ? "2" : "1",
                        "GROUNDTYPE", text("Ground"), "Q", N(Num("q") ?? 3.9), "LAMBDA", N(lambda)];
                }
                case ("is1893", _):
                {
                    var all = text("System").StartsWith("All", StringComparison.OrdinalIgnoreCase) && text("Ct").Length == 0;
                    List<string>? period = user || all || !Near(x, 0.75) ? UserPeriod() : ["PERIODTYPE", Q("APPROXIMATE"), "CT", N(ct)];
                    if (period is null) { why = "no period"; return null; }
                    return [code.Name == "IS 1893:2002" ? "IS1893 2002" : "IS 1893:2016", .. period, "Z", N(Num("Z") ?? 0.24), "I", N(Num("I") ?? 1), "S", Q(text("Soil")), "R", N(Num("R") ?? 5)];
                }
                case ("nbcc", _):
                {
                    // ETABS's NBCC Ct choices were not saved in their order: the Engine's period goes in as the user's.
                    var t = userT ?? (def.Results.TryGetValue("T", out var tt) ? tt : def.Results.TryGetValue("Ta", out var ta2) ? ta2 : (double?)null) ?? NbccTa();
                    var sys = text("System").ToLowerInvariant();
                    var type = sys.StartsWith("steel moment") ? "SMF" : sys.StartsWith("concrete") ? "CMF" : null;
                    if (t is null || type is null) { why = type is null ? $"the system {text("System")}: ETABS's own saves showed moment frames only" : "no period"; return null; }
                    double[] at = [0.2, 0.5, 1.0, 2.0, 5.0, 10.0];
                    var sa = new[] { "Sa02", "Sa05", "Sa10", "Sa20", "Sa50", "Sa100" }.Select(k => Num(k) ?? 0).ToArray();
                    // S(4.0) for 2010, as the Engine's own spectrum reads it between S(2.0) and S(5.0).
                    var s4 = sa[3] + (sa[4] - sa[3]) * (4.0 - 2.0) / (5.0 - 2.0);
                    w = [code.Name, "PERIODTYPE", Q("USER"), "USERT", N(t.Value), "STRUCTURETYPE", Q(type), "Rd", N(Num("Rd") ?? 4), "Ro", N(Num("Ro") ?? 1.7), "IE", N(Num("IE") ?? 1), "Mv", N(Num("Mv") ?? 1)];
                    // The Engine's S(T) are the site's own: class C keeps them as given (Fa = Fv = 1) in the editions that ask for one.
                    if (code.Name != "NBCC 2020") w.AddRange(["SITECLASS", Q("C")]);
                    w.AddRange(["S02", N(sa[0]), "S05", N(sa[1]), "S1", N(sa[2]), "S2", N(sa[3])]);
                    if (code.Name == "NBCC 2010") w.AddRange(["S4", N(s4)]);
                    if (code.Name is "NBCC 2015" or "NBCC 2020") w.AddRange(["S5", N(sa[4]), "S10", N(sa[5])]);
                    return w;
                }
            }
            why = $"{code.Name}, which ETABS 23.2 does not list as one of its own seismic codes in a form the Engine's inputs fit";
            return null;
        }
    }

    /// <summary>The Engine's Ct and x in metres for a system (LateralLoads), by code family.</summary>
    static (double Ct, double X) SystemCt(string family, string system)
    {
        var s = system.ToLowerInvariant();
        bool concrete = s.StartsWith("concrete"), steel = s.StartsWith("steel moment"), braced = s.Contains("braced");
        return family switch
        {
            "asce7" or "user-spectrum" => concrete ? (0.0466, 0.9) : steel ? (0.0724, 0.8) : braced ? (0.0731, 0.75) : (0.0488, 0.75),
            "ubc97" => steel ? (0.0853, 0.75) : concrete || braced ? (0.0731, 0.75) : (0.0488, 0.75),
            "nbcc" => steel ? (0.085, 0.75) : concrete ? (0.075, 0.75) : braced ? (0.025, 1.0) : (0.05, 0.75),
            _ => steel ? (0.085, 0.75) : concrete || braced ? (0.075, 0.75) : (0.05, 0.75),
        };
    }

    /// <summary>
    /// The Engine's User Loads as ETABS's own User Loads. The Engine's joint loads of the pattern are summed per story and diaphragm, one row each
    /// (L05: each row names its diaphragm), so a story with several diaphragms keeps each one's share as the Engine
    /// spread it. Wind rows stand at the joints' centroid (XLOC, YLOC) with the moment about it; seismic rows go to the
    /// diaphragm's mass center with eccentricity 0 and the moment about the joints' centroid.
    /// </summary>
    static string? Forces(StructuralModel m, LoadPattern p, LateralCode code, out string why)
    {
        why = "";
        if (p.Auto?.Error is { } error) { why = $"its forces could not be worked out ({error})"; return null; }
        var wind = code.Kind == LateralCodes.Wind;
        // Each joint's diaphragm at each story: its own assignment, else the floor's whose corner it is.
        var diaphragm = new Dictionary<(string, string), string>();
        foreach (var a in m.PointAssigns.Where(a => a.Diaphragm is { Length: > 0 } d && d != "None")) diaphragm[(a.Point, a.Story)] = a.Diaphragm!;
        var areas = m.Areas.GroupBy(a => a.Label).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in m.AreaAssigns.Where(a => a.Diaphragm is { Length: > 0 } d && d != "None"))
            if (areas.TryGetValue(a.Label, out var area))
                for (var i = 0; i < area.PointNames.Count; i++)
                    if (area.StoriesBelow.ElementAtOrDefault(i) == 0) diaphragm.TryAdd((area.PointNames[i], a.Story), a.Diaphragm!);
        var points = m.Points.GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First());
        var known = diaphragm.Where(kv => points.ContainsKey(kv.Key.Item1)).GroupBy(kv => kv.Key.Item2)
            .ToDictionary(g => g.Key, g => g.Select(kv => (points[kv.Key.Item1].X, points[kv.Key.Item1].Y, D: kv.Value)).ToList());
        var groups = new Dictionary<(string Story, string Diaphragm), List<(double X, double Y, double Fx, double Fy)>>();
        foreach (var l in m.PointLoads.Where(l => l.Pattern == p.Name))
        {
            if (E2kText.Value(l.Tokens, "TYPE") != "FORCE" || !points.TryGetValue(l.Object, out var pt)) continue;
            if (!diaphragm.TryGetValue((l.Object, l.Story), out var d))
            {
                // A joint no floor corner or assignment names (a column top inside a slab): the diaphragm of the nearest
                // joint at that story that has one.
                var near = known.TryGetValue(l.Story, out var there) && there.Count > 0
                    ? there.MinBy(q => Math.Pow(q.X - pt.X, 2) + Math.Pow(q.Y - pt.Y, 2)).D : null;
                if (near is null) { why = $"story {l.Story} takes a force of {p.Name} and has no diaphragm"; return null; }
                d = near;
            }
            double V(string key) => E2kText.TryNumber(E2kText.Value(l.Tokens, key), out var v) ? v : 0;
            if (V("FZ") != 0 || V("MX") != 0 || V("MY") != 0 || V("MZ") != 0) { why = $"joint {l.Object} at {l.Story} takes more than a horizontal force"; return null; }
            (groups.TryGetValue((l.Story, d), out var list) ? list : groups[(l.Story, d)] = []).Add((pt.X, pt.Y, V("FX"), V("FY")));
        }
        if (groups.Count == 0)
        {
            // No forces given yet: ETABS's User Loads with one row of zeros, at the range's top story and its first
            // diaphragm (every-button test 2026-12-06: User Loads set before any load is entered).
            var top = p.Auto?.Get("TopStory") is { Length: > 0 } t ? t : m.Stories[^1].Name;
            if (!known.TryGetValue(top, out var at) || at.Count == 0) { why = $"it has no forces and story {top} has no diaphragm"; return null; }
            var first = at.Select(q => q.D).Min(StringComparer.Ordinal)!;
            var those = at.Where(q => q.D == first).ToList();
            groups[(top, first)] = [(those.Average(q => q.X), those.Average(q => q.Y), 0, 0)];
        }
        var key = wind ? "WIND" : "SEISMIC";
        var name = E2kText.Quote(p.Name);
        var lines = new List<string> { E2kText.Line(wind ? [key, name, E2kText.Quote("User Loads"), "REVERSIBLE", E2kText.Quote("No")] : [key, name, E2kText.Quote("User Loads")]) };
        // Top story first, as ETABS lists its rows (L05).
        foreach (var ((story, d), loads) in groups.OrderBy(g => -m.StoryIndex(g.Key.Story)).ThenBy(g => g.Key.Diaphragm, StringComparer.Ordinal))
        {
            double fx = loads.Sum(x => x.Fx), fy = loads.Sum(x => x.Fy), gx = loads.Average(x => x.X), gy = loads.Average(x => x.Y);
            var mz = loads.Sum(x => (x.X - gx) * x.Fy - (x.Y - gy) * x.Fx);
            static string R(double v) => E2kText.Number(Math.Abs(v) < 1e-9 ? 0 : Math.Round(v, 9));
            var words = new List<string> { key, name, wind ? E2kText.Quote("USERLOAD") : "USERLOAD", "SET", wind ? E2kText.Quote("1") : "1", E2kText.Quote(story), E2kText.Quote(d) };
            foreach (var (word, v) in new[] { ("FX", fx), ("FY", fy), ("MZ", mz) }) if (R(v) != "0") words.AddRange([word, R(v)]);
            words.AddRange(wind ? ["XLOC", R(gx), "YLOC", R(gy)] : ["ECC", "0"]);
            lines.Add(E2kText.Line(words));
        }
        return string.Join("\n", lines);
    }

    /// <summary>A wind code ETABS has, exposure from the diaphragms at the Engine's angle (a WINDEXPOSURE line after the
    /// WIND line): ASCE 7-05 to 7-22 (speed in mph, the field's unit in any model units, request 11 L07), Eurocode 1 2005
    /// and IS 875. The Engine's own exposure width has no place: ETABS works the widths out from the diaphragms.</summary>
    static string? Wind(LoadPattern p, LateralCode code, Func<string, string> text, string top, string bottom, out string why)
    {
        why = "";
        if (text("Width").Length > 0) { why = "an exposure width of the Engine's own; ETABS takes the widths from the diaphragms"; return null; }
        var speed = Number(text("Speed")) ?? 0;
        var (cpw, cpl) = (Number(text("Cpw")) ?? 0.8, Number(text("Cpl")) ?? 0.5);
        var angle = Number(text("Angle")) ?? 0;
        var head = new List<string> { "WIND", E2kText.Quote(p.Name) };
        var stories = new[] { "TOPSTORY", E2kText.Quote(top), "BOTTOMSTORY", E2kText.Quote(bottom) };
        var cps = new[] { "WINDWARDCP", E2kText.Number(cpw), "LEEWARDCP", E2kText.Number(cpl) };
        string N(string key, double fallback) => E2kText.Number(Number(text(key)) ?? fallback);
        List<string> words;
        switch (code.Family)
        {
            case "asce7-wind" when code.Name is "ASCE 7-22" or "ASCE 7-16" or "ASCE 7-10" or "ASCE 7-05":
                var mph = text("SpeedUnit") switch { "m/s" => speed / 0.44704, "km/h" => speed / 1.609344, _ => speed };
                var etabs = code.Name == "ASCE 7-05" ? "ASCE 7-05" : code.Name;
                var c = text("ASCECase") is "5" or "" ? "ALL" : text("ASCECase");
                words = [.. head, E2kText.Quote(etabs), "EXPOSUREFROM", E2kText.Quote("DIAPHRAGMS"), .. cps, .. stories, "SPEED", E2kText.Number(mph), "EXPOSURE", E2kText.Quote(text("Exposure"))];
                if (code.Name == "ASCE 7-05") words.AddRange(["I", N("Iw", 1)]);
                if (code.Name is "ASCE 7-16" or "ASCE 7-22") words.AddRange(["KE", N("Ke", 1)]);
                words.AddRange(["KZT", N("Kzt", 1), "GUSTFACTOR", N("G", 0.85), "KD", N("Kd", 0.85), "CASE", c, "E1", N("ASCEe1", 0.15), "E2", N("ASCEe2", 0.15)]);
                break;
            case "ec1-wind" when code.Name == "Eurocode 1 2005":
                if (text("SpeedUnit") is { Length: > 0 } u && u != "m/s") { why = $"a speed in {u}"; return null; }
                words = [.. head, E2kText.Quote("EUROCODE1 2005"), "EXPOSUREFROM", E2kText.Quote("DIAPHRAGMS"), .. cps, .. stories, "VB", E2kText.Number(speed), "TERRAIN", E2kText.Quote(text("Terrain")),
                    "ORO", N("Co", 1), "CSCD", N("CsCd", 1), "RHO", N("Rho", 1.25)];
                break;
            case "is875-wind":
                if (text("SpeedUnit") is { Length: > 0 } iu && iu != "m/s") { why = $"a speed in {iu}"; return null; }
                if (Number(text("k4")) is { } k4 && k4 != 1) { why = "k4 other than 1, which ETABS's IS 875 has no place for"; return null; }
                words = [.. head, E2kText.Quote(code.Name == "IS 875:2015" ? "Indian IS 875:2015" : "Indian IS875:1987"), "EXPOSUREFROM", E2kText.Quote("DIAPHRAGMS"), .. cps, .. stories,
                    "VB", E2kText.Number(speed), "TERRAIN", E2kText.Quote(text("Category")), "K1", N("k1", 1), "K3", N("k3", 1)];
                break;
            default:
                why = $"the wind code {code.Name}, which ETABS 23.2 does not list as its own";
                return null;
        }
        return E2kText.Line(words) + "\n" + E2kText.Line(["WINDEXPOSURE", E2kText.Quote(p.Name), E2kText.Quote("SET"), E2kText.Quote("1"), "ANGLE", E2kText.Number(angle)]);
    }

    /// <summary>One of ETABS's own codes the Engine keeps as ETABS's words (<see cref="LateralCodes.ProgramCodes"/>): its
    /// record's words at their defaults, each set to the Engine's input, the user period in place of the Ct words when
    /// PERIODTYPE is USER.</summary>
    static string? Program(LoadPattern p, LateralCode code, Func<string, string> text, string top, string bottom, out string why)
    {
        why = "";
        var wind = code.Kind == LateralCodes.Wind;
        var parts = LateralCodes.ProgramWords(code).Split('|');
        var stories = new[] { "TOPSTORY", E2kText.Quote(top), "BOTTOMSTORY", E2kText.Quote(bottom) };
        var words = new List<string> { wind ? "WIND" : "SEISMIC", E2kText.Quote(p.Name), E2kText.Quote(code.Name) };
        if (!wind)
        {
            var dir = text("Dir").ToUpperInvariant().Replace(" ", "");
            if (dir is not ("X" or "Y" or "X+ECC" or "Y+ECC" or "X-ECC" or "Y-ECC")) { why = $"the direction {text("Dir")}"; return null; }
            words.AddRange(["DIR", E2kText.Quote(dir)]);
            if (dir.Contains("ECC", StringComparison.Ordinal)) words.AddRange(["ECC", E2kText.Number(Number(text("Ecc")) ?? 0.05)]);
            words.AddRange(stories);
        }
        var user = text("PERIODTYPE").Equals("USER", StringComparison.OrdinalIgnoreCase);
        var userWord = LateralCodes.UserPeriodWord(LateralCodes.SpecOf(code.Kind, code.Name));
        for (var part = 0; part < parts.Length; part++)
        {
            if (part == 1) words.AddRange(stories);
            var w = E2kText.Tokenize(parts[part]);
            for (var i = 0; i + 1 < w.Count; i += 2)
            {
                var key = w[i];
                if (!wind && user && LateralCodes.PeriodWords.Contains(key)) continue;
                var value = LateralCodes.FixedWords.Contains(key) ? E2kText.Unquote(w[i + 1]) : text(key);
                if (value.Length == 0) { why = $"{key} has no value"; return null; }
                if (code.Params.FirstOrDefault(x => x.Key == key)?.Choices is { } choices) value = choices.FirstOrDefault(c => c.Equals(value, StringComparison.OrdinalIgnoreCase)) ?? value;
                else if (E2kText.TryNumber(value, out var d)) value = E2kText.Number(d);
                var quoted = E2kText.IsQuoted(w[i + 1]);
                if (!quoted && !E2kText.TryNumber(value, out _) && E2kText.TryNumber(E2kText.Unquote(w[i + 1]), out _)) { why = $"{key} needs a number: {value}"; return null; }
                words.AddRange([key, quoted ? E2kText.Quote(value) : value]);
                if (key == "PERIODTYPE" && user)
                {
                    if (userWord is null || Number(text(userWord)) is not { } t) { why = "a user period with no T"; return null; }
                    words.AddRange([userWord, E2kText.Number(t)]);
                }
            }
        }
        var line = E2kText.Line(words);
        return wind ? line + "\n" + E2kText.Line(["WINDEXPOSURE", E2kText.Quote(p.Name), E2kText.Quote("SET"), E2kText.Quote("1"), "ANGLE", E2kText.Number(Number(text("Angle")) ?? 0)]) : line;
    }

    static double? Number(string text) => double.TryParse(text, NumberStyles.Float, Inv, out var v) ? v : null;
}
