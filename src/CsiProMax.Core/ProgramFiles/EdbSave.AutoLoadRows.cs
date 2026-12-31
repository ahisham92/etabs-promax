using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    // The field test's Define > Load Patterns forms (EtabsFormRoundTrip: CPM-EQ22, CPM-EQUC, CPM-W16) set a pattern's code
    // load as rows of ETABS 23.2's own auto load tables (define_table_rows), and setting them takes the pattern's SEISMIC /
    // WIND line out of the text model (EtabsLoadTables.ClearCode), so the save had only the rows and refused them (Ahmed
    // 2026-12-05). Here each row is turned into the very line ETABS 23.2 writes for it, and that line goes into the .EDB as
    // ETABS's own automatic load record (EdbEdits.SetAutoLateral), as a code load set by set_lateral_load does. What a
    // row says and the line it becomes were learnt from ETABS's own table import and save (defs-I/I06-auto-loads, ETABS
    // 23.2 on Ahmed's PC, 2026-12-05: the rows sent, the .e2k it exported, the rows it read back). A value those saves
    // have not shown is refused, never guessed.

    const string AutoSeismicTable = "Load Pattern Definitions - Auto Seismic - ";
    const string AutoWindTable = "Load Pattern Definitions - Auto Wind - ";

    /// <summary>The auto load tables whose rows are written as ETABS's own records (I06).</summary>
    static readonly string[] AutoRowTables = [AutoSeismicTable + "ASCE 7-22", AutoSeismicTable + "User Coefficient", AutoWindTable + "ASCE 7-16", AutoSeismicTable + "User Loads", AutoWindTable + "User Loads"];

    /// <summary>Each pattern whose code load is given only by rows of one of <see cref="AutoRowTables"/>: the line (or
    /// lines) it is written as, or null with the reason it is not.</summary>
    static Dictionary<string, (string? Line, string Why)> AutoRowLines(StructuralModel m)
    {
        var map = new Dictionary<string, (string?, string)>(StringComparer.Ordinal);
        var lines = AutoLines(m);
        foreach (var table in AutoRowTables)
        {
            var rows = m.DefinitionTables?.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value;
            foreach (var group in (rows ?? []).GroupBy(r => r.GetValueOrDefault("Name") ?? ""))
            {
                var name = group.Key;
                if (name.Length == 0) continue;
                if (map.ContainsKey(name)) { map[name] = (null, "rows in two code tables"); continue; }
                var p = m.LoadPatterns.Find(x => x.Name == name);
                if (p is null) { map[name] = (null, "no load pattern of that name"); continue; }
                // The Engine's own code load (set_lateral_load) is the pattern's: both at once is not one ETABS keeps.
                if (p.Auto is not null) { map[name] = (null, "the pattern has a code load of the Engine's too"); continue; }
                var line = AutoRowLine(m, table, name, group.ToList(), out var why);
                // A line the text model keeps for the pattern (a model read back from the file) must say the same.
                if (line is not null && lines.TryGetValue(name, out var have) && !Covers(have, string.Join("\n", line.Split('\n').Select(Normal))))
                    (line, why) = (null, "the pattern's automatic load line says otherwise");
                map[name] = (line, why);
            }
        }
        return map;
    }

    /// <summary>The plan's steps for the rows of <see cref="AutoRowTables"/>: each pattern's line written as ETABS's
    /// own automatic load record, unless the file holds it already. <paramref name="autos"/> takes the line, so the
    /// read-back must show it.</summary>
    static void AutoRowPlan(StructuralModel now, Dictionary<string, List<string>> fileAuto, Dictionary<string, List<string>> nowAuto, Dictionary<string, string> autos, Action<string, Action<EdbEdits>> doStep)
    {
        foreach (var (name, (line, _)) in AutoRowLines(now))
        {
            // A refused row is named by TableRowRefusals; a line the text model keeps is written as the file's own.
            if (line is null || nowAuto.ContainsKey(name)) continue;
            var normal = string.Join("\n", line.Split('\n').Select(Normal));
            autos[name] = normal;
            if (fileAuto.TryGetValue(name, out var have) && Covers(have, normal)) continue;
            var parts = normal.Split('\n');
            var tokens = E2kText.Tokenize(parts[0]);
            if (E2kText.Unquote(tokens[2]) == "User Loads")
            {
                var all = parts.Select(x => (IReadOnlyList<string>)E2kText.Tokenize(x)).ToList();
                doStep($"{name}: the User Loads {(tokens[0] == "WIND" ? "wind" : "seismic")} form's {(all.Count == 2 ? "row" : $"{all.Count - 1} rows")}, as ETABS's own User Loads", e => e.SetUserLoads(name, all));
                continue;
            }
            double? angle = parts.Length > 1 && E2kText.TryNumber(E2kText.Value(E2kText.Tokenize(parts[1]), "ANGLE"), out var an) ? an : null;
            doStep($"{name}: the {E2kText.Unquote(tokens[2])} {(tokens[0] == "WIND" ? "wind" : "seismic")} form's row, as ETABS's own automatic load", e => e.SetAutoLateral(name, tokens, angle));
        }
    }

    /// <summary>The patterns whose rows are written (no refusal for them), and the reason for each that is not.</summary>
    static (HashSet<string> Written, Dictionary<string, string> Why) AutoRowsWritten(StructuralModel target)
    {
        var all = AutoRowLines(target);
        return (all.Where(x => x.Value.Line is not null).Select(x => x.Key).ToHashSet(StringComparer.Ordinal),
            all.Where(x => x.Value.Line is null).ToDictionary(x => x.Key, x => x.Value.Why, StringComparer.Ordinal));
    }

    /// <summary>A row of an auto load table naming a pattern the model does not have: the pattern is made with its linear
    /// static case, as ETABS's Define > Load Patterns form makes the pattern with its code (every-button test 2026-12-06:
    /// the form's rows came after its patterns were lost to an earlier refusal).</summary>
    static void RowPatterns(StructuralModel m)
    {
        foreach (var table in AutoRowTables)
            foreach (var name in (m.DefinitionTables?.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [])
                         .Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0).Distinct().ToList())
                if (!m.LoadPatterns.Exists(p => p.Name == name) && !m.LoadCases.Exists(c => c.Name == name) && !m.Combos.Exists(c => c.Name == name))
                    m.AddLoadPattern(name, table.StartsWith(AutoWindTable, StringComparison.OrdinalIgnoreCase) ? "Wind" : "Seismic", 0);
    }

    static bool IsAutoRowTable(string table) => AutoRowTables.Contains(table, StringComparer.OrdinalIgnoreCase);

    /// <summary>The lines ETABS writes for a pattern's rows of User Loads (L05: the head line, then a row for each story and
    /// diaphragm with its forces), or null with why. The form was refused by the save until a diaphragm with such loads
    /// had to be deleted (Ahmed 2026-12-24).</summary>
    static string? UserLoadLines(StructuralModel m, string table, string pattern, List<Dictionary<string, string>> rows, out string why)
    {
        why = "";
        var wind = table.StartsWith(AutoWindTable, StringComparison.OrdinalIgnoreCase);
        var key = wind ? "WIND" : "SEISMIC";
        static string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k)?.Trim() ?? "";
        var lines = new List<string> { E2kText.Line(wind ? [key, E2kText.Quote(pattern), E2kText.Quote("User Loads"), "REVERSIBLE", E2kText.Quote(rows.Exists(r => V(r, "Reversible").Equals("Yes", StringComparison.OrdinalIgnoreCase)) ? "Yes" : "No")] : [key, E2kText.Quote(pattern), E2kText.Quote("User Loads")]) };
        // Load at CM? No: each row stands at its own X and Y, and no ECC is said (U24b of ETABS 23.2, 2026-12-31).
        var atPoint = !wind && rows.Exists(r => V(r, "LoadAtCM").Equals("No", StringComparison.OrdinalIgnoreCase));
        foreach (var r in rows)
        {
            var (story, diaphragm) = (V(r, "Story"), V(r, "Diaphragm"));
            if (V(r, "SetNumber") is not ("" or "1")) { why = $"load set {V(r, "SetNumber")}; only load set 1 was saved"; return null; }
            if (m.Stories.Skip(1).All(s => s.Name != story)) { why = story.Length == 0 ? "a row with no story" : $"there is no story {story}"; return null; }
            if (m.Diaphragms.All(d => d.Name != diaphragm)) { why = diaphragm.Length == 0 ? "a row with no diaphragm" : $"there is no diaphragm {diaphragm}"; return null; }
            var words = new List<string> { key, E2kText.Quote(pattern), wind ? E2kText.Quote("USERLOAD") : "USERLOAD", "SET", wind ? E2kText.Quote("1") : "1", E2kText.Quote(story), E2kText.Quote(diaphragm) };
            foreach (var (field, word, always, own) in wind || atPoint ? new[] { ("Fx", "FX", false, 0.0), ("Fy", "FY", false, 0), ("Mz", "MZ", false, 0), ("X", "XLOC", true, 0), ("Y", "YLOC", true, 0) } : [("Fx", "FX", false, 0.0), ("Fy", "FY", false, 0), ("Mz", "MZ", false, 0), ("EccRatio", "ECC", true, 0.05)])
            {
                var value = own;
                if (V(r, field).Length > 0 && !E2kText.TryNumber(V(r, field), out value)) { why = $"{field} {V(r, field)} is not a number"; return null; }
                if (always || value != 0) words.AddRange([word, E2kText.Number(value)]);
            }
            lines.Add(E2kText.Line(words));
        }
        return string.Join("\n", lines);
    }

    /// <summary>
    /// The line ETABS 23.2 writes for a pattern's row of an auto load table, or null with <paramref name="why"/>. I06 sent
    /// (ETABS's own table import, then its .e2k):
    /// ASCE 7-22 XDir Yes, EccRatio 0.05, Program Calculated, Ct and x "0.028; 0.8", Method 2, Sds 1.93, Sd1 1.45, TL 8,
    /// site class Default, S1 0.869, R 8, I 1, Omega 3, Cd 5.5 (Smax and Tmax are not in ETABS's editing table: dropped)
    /// gave SEISMIC "CPM-EQ22" "ASCE 7-22" DIR "X" TOPSTORY BOTTOMSTORY PERIODTYPE "PROGCALC" CTTYPE 0 METHODTYPE "2"
    /// SITECLASS "DEFAULT" Sds 1.93 Sd1 1.45 TL 8 S1 0.869 R 8 I 1 OMEGA 3 CD 5.5;
    /// User Coefficient YDir Yes, C 0.06, K 1.2 gave SEISMIC "CPM-EQUC" "User Coefficient" DIR "Y" ... SHEARCOEFF 0.06
    /// HEIGHTEXPONENT 1.2;
    /// ASCE 7-16 wind from the diaphragms, no parapet, no user Cp, case "Create All Sets" (read back "Create All"), e1 and
    /// e2 0.15, 85, exposure B, Ke 1, Kzt 1, G 0.85, Kd 0.85 gave WIND "CPM-W16" "ASCE 7-16" EXPOSUREFROM "DIAPHRAGMS"
    /// USERCP "No" ... SPEED 85 EXPOSURE "B" KE 1 KZT 1 GUSTFACTOR 0.85 KD 0.85 CASE ALL E1 0.15 E2 0.15, and one exposure
    /// set at angle 0 (WINDEXPOSURE "CPM-W16" "SET" "1" ANGLE 0).
    /// </summary>
    static string? AutoRowLine(StructuralModel m, string table, string pattern, List<Dictionary<string, string>> rows, out string why)
    {
        why = "";
        if (table.EndsWith("User Loads", StringComparison.OrdinalIgnoreCase)) return UserLoadLines(m, table, pattern, rows, out why);
        if (rows.Count != 1) { why = $"{rows.Count} rows; ETABS's form gives one"; return null; }
        var r = rows[0];
        string V(string key) => r.GetValueOrDefault(key)?.Trim() ?? "";
        string? bad = null;
        string Num(string key)
        {
            if (E2kText.TryNumber(V(key), out var d)) return E2kText.Number(d);
            bad ??= $"{key} {(V(key).Length == 0 ? "is not given" : V(key) + " is not a number")}";
            return "";
        }
        if (V("IsAuto").Equals("Yes", StringComparison.OrdinalIgnoreCase)) { why = "a program-made pattern (Is Auto Load Yes)"; return null; }
        // The form fills Top Story and Bottom Story with the top story and the base.
        var top = V("TopStory") is { Length: > 0 } t ? t : m.Stories.Count > 0 ? m.Stories[^1].Name : "";
        var bottom = V("BotStory") is { Length: > 0 } b ? b : m.Stories.Count > 0 ? m.Stories[0].Name : "";
        if (m.Stories.All(s => s.Name != top) || m.Stories.All(s => s.Name != bottom)) { why = $"the stories {top} and {bottom}"; return null; }
        var stories = new[] { "TOPSTORY", E2kText.Quote(top), "BOTTOMSTORY", E2kText.Quote(bottom) };
        var head = new List<string> { table.StartsWith(AutoWindTable, StringComparison.OrdinalIgnoreCase) ? "WIND" : "SEISMIC", E2kText.Quote(pattern) };
        List<string> words;

        if (head[0] == "WIND")
        {
            // Exposure from the area objects, and the user's own exposure widths, have no save of ETABS's to learn from.
            if (!V("Exposure").Equals("Diaphragms", StringComparison.OrdinalIgnoreCase)) { why = $"exposure from {V("Exposure")}; only from the diaphragms was saved"; return null; }
            if (new[] { "SolidGross", "Set", "WidthType", "Angle", "Story", "Diaphragm", "Width", "Depth", "X", "Y" }.FirstOrDefault(k => V(k).Length > 0) is { } own) { why = $"{own} given; ETABS works the exposure out from the diaphragms"; return null; }
            words = [.. head, E2kText.Quote("ASCE 7-16"), "EXPOSUREFROM", E2kText.Quote("DIAPHRAGMS")];
            if (V("UserCp").Equals("Yes", StringComparison.OrdinalIgnoreCase)) words.AddRange(["WINDWARDCP", Num("UserCpw"), "LEEWARDCP", Num("UserCpl")]);
            else words.AddRange(["USERCP", E2kText.Quote("No")]);
            words.AddRange(stories);
            if (V("Parapet").Equals("Yes", StringComparison.OrdinalIgnoreCase)) words.AddRange(["PARAPETHEIGHT", Num("ParapetHt")]);
            // ETABS's ASCE Case list: "Create All" (the form's "Create All Sets") is case 5, ALL in the file.
            if (V("ASCECase") is not ("" or "Create All" or "Create All Sets")) { why = $"ASCE case {V("ASCECase")}; only Create All was saved"; return null; }
            var exposure = V("ExpType").ToUpperInvariant();
            if (exposure is not ("B" or "C" or "D")) { why = $"exposure type {V("ExpType")}"; return null; }
            words.AddRange(["SPEED", Num("WindSpeed"), "EXPOSURE", E2kText.Quote(exposure), "KE", Num("GrdElevFact"), "KZT", Num("kzt"), "GUSTFACTOR", Num("GustFact"),
                "KD", Num("Kd"), "CASE", "ALL", "E1", Num("e1"), "E2", Num("e2")]);
            if (bad is not null) { why = bad; return null; }
            return E2kText.Line(words) + "\n" + E2kText.Line(["WINDEXPOSURE", E2kText.Quote(pattern), E2kText.Quote("SET"), E2kText.Quote("1"), "ANGLE", "0"]);
        }

        // Seismic: the directions in the reader's order, the ratio only with an eccentric one (as ETABS's file).
        string[] dirs = ["X", "Y", "X+ECC", "Y+ECC", "X-ECC", "Y-ECC"];
        string[] fields = ["XDir", "YDir", "XDirPlusE", "YDirPlusE", "XDirMinusE", "YDirMinusE"];
        var given = dirs.Where((_, k) => V(fields[k]).Equals("Yes", StringComparison.OrdinalIgnoreCase)).ToList();
        if (given.Count == 0) { why = "no load direction"; return null; }
        if (new[] { "OverStory", "OverDiaph", "OverEcc" }.FirstOrDefault(k => V(k).Length > 0) is { } over) { why = $"eccentricity overwrites ({over}), which no save of ETABS's has shown"; return null; }
        words = [.. head];
        var tail = new List<string> { "DIR", E2kText.Quote(string.Join(" ", given)) };
        if (given.Any(d => d.Contains("ECC", StringComparison.Ordinal))) tail.AddRange(["ECC", V("EccRatio").Length > 0 ? Num("EccRatio") : "0.05"]);
        tail.AddRange(stories);
        if (table.EndsWith("User Coefficient", StringComparison.OrdinalIgnoreCase))
        {
            words.AddRange([E2kText.Quote("User Coefficient"), .. tail, "SHEARCOEFF", Num("C"), "HEIGHTEXPONENT", Num("K")]);
            if (bad is not null) { why = bad; return null; }
            return E2kText.Line(words);
        }

        // ASCE 7-22. The period: Ct and x by ETABS's list (L06: 0 0.028/0.8, 1 0.016/0.9, 2 0.03/0.75, 3 0.02/0.75, ft).
        words.AddRange([E2kText.Quote("ASCE 7-22"), .. tail]);
        switch (V("PeriodType"))
        {
            case "Program Calculated" or "Approximate":
                var ct = V("CtAndX").Split(';', StringSplitOptions.TrimEntries);
                (double Ct, double X)[] list = [(0.028, 0.8), (0.016, 0.9), (0.03, 0.75), (0.02, 0.75)];
                var at = ct.Length == 2 && E2kText.TryNumber(ct[0], out var c) && E2kText.TryNumber(ct[1], out var x) ? Array.FindIndex(list, l => Math.Abs(l.Ct - c) < 1e-9 && Math.Abs(l.X - x) < 1e-9) : -1;
                if (at < 0) { why = $"Ct and x {V("CtAndX")}, not one of ETABS's list"; return null; }
                words.AddRange(["PERIODTYPE", E2kText.Quote(V("PeriodType") == "Approximate" ? "APPROXIMATE" : "PROGCALC"), "CTTYPE", E2kText.Number(at)]);
                break;
            case "User Defined":
                words.AddRange(["PERIODTYPE", E2kText.Quote("USER"), "USERT", Num("UserT")]);
                break;
            default:
                why = $"period type {V("PeriodType")}";
                return null;
        }
        // Method 2 (SDS and SD1 given) and site class Default are what I06 saved; method 1 takes a spectrum ETABS's file
        // keeps elsewhere, and another site class was not saved.
        if (V("MethodType") is not ("" or "Method 2")) { why = $"{V("MethodType")}; only Method 2 was saved"; return null; }
        if (V("RSFunc").Length > 0) { why = "a response spectrum function (method 1)"; return null; }
        if (V("SiteClass").Length > 0 && !V("SiteClass").Equals("Default", StringComparison.OrdinalIgnoreCase)) { why = $"site class {V("SiteClass")}; only Default was saved"; return null; }
        // Smax and Tmax are not in ETABS's editing table: its import drops them (I06), and so does this.
        words.AddRange(["METHODTYPE", E2kText.Quote("2"), "SITECLASS", E2kText.Quote("DEFAULT"), "Sds", Num("Sds"), "Sd1", Num("Sd1"), "TL", Num("TL"), "S1", Num("S1"),
            "R", Num("R"), "I", Num("I"), "OMEGA", Num("Omega"), "CD", Num("Cd")]);
        if (bad is not null) { why = bad; return null; }
        return E2kText.Line(words);
    }
}
