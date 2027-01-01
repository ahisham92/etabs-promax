using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.CsiTables;

/// <summary>
/// The Engine's model as rows of ETABS 23.2's own editable tables, by ETABS's table keys and field keys, so the Engine's
/// changes can be put into the model open in ETABS through its tables, with no second program and no .e2k import
/// (Ahmed 2026-12-04: saving must not take another licence, and nothing may be lost).
///
/// Every table key, field key and value form here was taken from ETABS 23.2 itself on Ahmed's PC (the editable-table
/// dump of 2026-12-04, live-bridge/program-tables: GetAllFieldsInTable and GetTableForEditingCSVString of two real
/// models), not from memory. A row holds only the fields this class writes exactly as ETABS does; the others (GUIDs,
/// colours, values ETABS works out) are left out, and the program keeps its own. A table this class does not cover is
/// not given, so it is not touched.
///
/// Objects are keyed in ETABS's tables by their unique names, which the .e2k does not carry: <see cref="UniqueNames"/>
/// finds them from the open model's own connectivity tables by place. An object it cannot find is left out.
/// </summary>
public static class EtabsTableRows
{
    /// <summary>The unique names of the open model's objects, by the Engine's label and story.</summary>
    public sealed class Names
    {
        public Dictionary<(string Point, string Story), string> Points { get; } = new();
        public Dictionary<(string Label, string Story), string> Frames { get; } = new();
        public Dictionary<(string Label, string Story), string> Areas { get; } = new();
        /// <summary>The open model's tables these names were found in, so a value the .e2k only rounds is given back
        /// exactly as the open model holds it.</summary>
        public IReadOnlyDictionary<string, List<Dictionary<string, string>>>? Open { get; init; }
        /// <summary>What the model file itself holds that its .e2k loses, when the model was read from an .edb.</summary>
        public FileFacts? File { get; set; }
    }

    /// <summary>What an .edb holds that ETABS's own .e2k does not write (EdbModel.Facts): each opening's diaphragm ("None"
    /// for none) and each joint's own coordinates, by the point and story names.</summary>
    public sealed record FileFacts(IReadOnlyDictionary<(string Label, string Story), string> OpeningDiaphragms,
        IReadOnlyDictionary<(string Point, string Story), Xyz> Joints)
    {
        /// <summary>The special joints (Joint field 15 is 1), by point and story names.</summary>
        public HashSet<(string Point, string Story)>? Special { get; init; }
        /// <summary>Each frame with a rebar ratio for creep record, by line label and story: the user's ratio, or "" for From Design.</summary>
        public Dictionary<(string Label, string Story), string>? CreepRatios { get; init; }
    }

    /// <summary>Lengths closer than this are the same place (ETABS's merge tolerance is 0.001 m; coordinates come back
    /// rounded in the tables).</summary>
    private const double Tolerance = 1e-3;

    /// <summary>
    /// Finds each Engine point, frame and area in the open model's own tables: points by their place in "Point Object
    /// Connectivity", frames by their two ends in the Beam, Column and Brace connectivity tables, areas by their corners
    /// in the Floor and Wall connectivity tables. <paramref name="open"/> holds the open model's tables by key, each row
    /// by field key, in the model's units.
    /// </summary>
    public static Names UniqueNames(StructuralModel m, IReadOnlyDictionary<string, List<Dictionary<string, string>>> open)
    {
        var names = new Names { Open = open };
        List<Dictionary<string, string>> T(string key) => open.FirstOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value ?? [];
        // Points by place: each in a cell of the tolerance's size, looked up in its own cell and the 26 around it, so two
        // values either side of a cell's edge (214.0245 in the .e2k, 214.02449999 in the table) still meet.
        long Cell(double v) => (long)Math.Floor(v / Tolerance);
        var cells = new Dictionary<(long, long, long), List<(Xyz At, string Name)>>();
        foreach (var r in T("Point Object Connectivity"))
            if (Num(r, "X") is { } x && Num(r, "Y") is { } y && Num(r, "Z") is { } z && r.TryGetValue("UniqueName", out var u))
            {
                var key = (Cell(x), Cell(y), Cell(z));
                if (!cells.TryGetValue(key, out var list)) cells[key] = list = [];
                list.Add((new Xyz(x, y, z), u));
            }
        string? PointOf(Xyz p)
        {
            string? best = null;
            var bestD = double.MaxValue;
            var (cx, cy, cz) = (Cell(p.X), Cell(p.Y), Cell(p.Z));
            for (var i = -1; i <= 1; i++)
                for (var j = -1; j <= 1; j++)
                    for (var k = -1; k <= 1; k++)
                        if (cells.TryGetValue((cx + i, cy + j, cz + k), out var list))
                            foreach (var (at, name) in list)
                            {
                                var d = Math.Max(Math.Abs(at.X - p.X), Math.Max(Math.Abs(at.Y - p.Y), Math.Abs(at.Z - p.Z)));
                                if (d <= Tolerance && d < bestD) (best, bestD) = (name, d);
                            }
            return best;
        }

        for (var s = 0; s < m.Stories.Count; s++)
            foreach (var p in m.Points)
                if (PointOf(Physical.At(m, p, s)) is { } u) names.Points.TryAdd((p.Name, m.Stories[s].Name), u);

        var frameAt = new Dictionary<string, string>();
        foreach (var table in new[] { "Beam Object Connectivity", "Column Object Connectivity", "Brace Object Connectivity" })
            foreach (var r in T(table))
                if (r.TryGetValue("UniquePtI", out var i) && r.TryGetValue("UniquePtJ", out var j) && r.TryGetValue("UniqueName", out var u))
                    frameAt.TryAdd(Pair(i, j), u);
        foreach (var f in Physical.Frames(m))
            if (PointOf(f.I) is { } i && PointOf(f.J) is { } j && frameAt.TryGetValue(Pair(i, j), out var u))
                names.Frames.TryAdd((f.Label, f.Story), u);

        // An area with more than four corners takes more rows: the program repeats its unique name with the next four
        // corners and no GUID (Model-C's floor 117 has 42 corners over 11 rows), so the rows of a name are joined first.
        var areaAt = new Dictionary<string, string>();
        var nullAt = new Dictionary<string, string>();
        foreach (var table in new[] { "Floor Object Connectivity", "Wall Object Connectivity", "Null Area Object Connectivity" })
        {
            var into = table.StartsWith("Null", StringComparison.Ordinal) ? nullAt : areaAt;
            var cornersOf = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var r in T(table))
                if (r.TryGetValue("UniqueName", out var u))
                {
                    if (!cornersOf.TryGetValue(u, out var list)) cornersOf[u] = list = [];
                    list.AddRange(r.Where(kv => kv.Key.StartsWith("UniquePt", StringComparison.Ordinal) && kv.Value.Length > 0).Select(kv => kv.Value));
                }
            foreach (var (u, corners) in cornersOf)
                if (corners.Count >= 3) into.TryAdd(Set(corners), u);
        }
        foreach (var a in Physical.Areas(m))
        {
            var corners = a.Corners.Select(PointOf).ToList();
            if (corners.All(c => c is not null) && areaAt.TryGetValue(Set(corners!), out var u)) names.Areas.TryAdd((a.Label, a.Story), u);
        }
        // Openings and other null areas: the Engine's model has no kind for them, so the .e2k reader keeps their AREA
        // lines as read, and they are found here from those lines, in the open model's Null Area connectivity table.
        var nullAreas = NullAreas(m);
        var points = m.Points.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in m.AreaAssigns)
        {
            var story = m.StoryIndex(a.Story);
            if (story < 0 || !nullAreas.TryGetValue(a.Label, out var area)) continue;
            var corners = new List<string?>();
            for (var i = 0; i < area.Points.Count; i++)
            {
                var below = i < area.Below.Count ? area.Below[i] : 0;
                if (!points.TryGetValue(area.Points[i], out var p) || story - below < 0) { corners.Clear(); break; }
                corners.Add(PointOf(Physical.At(m, p, story - below)));
            }
            if (corners.Count >= 3 && corners.All(c => c is not null) && nullAt.TryGetValue(Set(corners), out var u)) names.Areas.TryAdd((a.Label, a.Story), u);
        }
        return names;

        static string Pair(string a, string b) => string.CompareOrdinal(a, b) <= 0 ? a + "|" + b : b + "|" + a;
        static string Set(IEnumerable<string?> c) => string.Join("|", c.OrderBy(x => x, StringComparer.Ordinal));
    }

    /// <summary>The null areas (openings among them) by label, from the AREA lines of kind AREA that the .e2k reader
    /// keeps as read: AREA "A1" AREA 4 "345" "346" "347" "348" 0 0 0 0.</summary>
    static Dictionary<string, (List<string> Points, List<int> Below)> NullAreas(StructuralModel m)
    {
        var found = new Dictionary<string, (List<string>, List<int>)>(StringComparer.Ordinal);
        if (!m.UnparsedLines.TryGetValue(E2kSections.Areas, out var lines)) return found;
        foreach (var line in lines)
        {
            var t = E2kText.Tokenize(line);
            if (t.Count < 4 || t[0] != "AREA" || !E2kText.Unquote(t[2]).Equals("AREA", StringComparison.OrdinalIgnoreCase)) continue;
            if (!int.TryParse(t[3], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var count) || t.Count < 4 + 2 * count) continue;
            var below = new List<int>();
            foreach (var o in t.Skip(4 + count).Take(count))
                below.Add(int.TryParse(o, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var b) ? b : 0);
            found.TryAdd(E2kText.Unquote(t[1]), (t.Skip(4).Take(count).Select(E2kText.Unquote).ToList(), below));
        }
        return found;
    }

    /// <summary>The model's rows of ETABS 23.2's editable tables, by table key; each row by field key.</summary>
    public static Dictionary<string, List<Dictionary<string, string>>> Of(StructuralModel m, Names? names = null)
    {
        var t = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        var pending = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        void Add(string table, Dictionary<string, string> row) { if (!t.TryGetValue(table, out var rows)) t[table] = rows = []; rows.Add(row); }

        // ---- materials ----
        foreach (var x in m.Materials)
        {
            var g = new Dictionary<string, string> { ["Material"] = x.Name, ["Type"] = x.Type };
            if (x.Get("SYMTYPE") is { Length: > 0 } sym) g["SymType"] = sym;
            if (x.Get("GRADE") is { Length: > 0 } grade) g["Grade"] = grade;
            Add("Material Properties - General", g);
            var b = new Dictionary<string, string> { ["Material"] = x.Name };
            if (x.Number("WEIGHTPERVOLUME") is { } w) { b["DensityType"] = "Weight"; b["UnitWeight"] = N(w); }
            if (x.Number("E") is { } e) b["E1"] = N(e);
            if (x.Number("U") is { } u) b["U12"] = N(u);
            if (x.Number("A") is { } a) b["A1"] = N(a);
            if (b.Count > 1) Add("Material Properties - Basic Mechanical Properties", b);
            var type = x.Type;
            if (type.Equals("Concrete", StringComparison.OrdinalIgnoreCase) && x.Number("FC") is { } fc)
                Add("Material Properties - Concrete Data", new() { ["Material"] = x.Name, ["Fc"] = N(fc) });
            if (type.Equals("Steel", StringComparison.OrdinalIgnoreCase) || type.Equals("Rebar", StringComparison.OrdinalIgnoreCase))
            {
                var s = new Dictionary<string, string> { ["Material"] = x.Name };
                foreach (var (k, f) in new[] { ("FY", "Fy"), ("FU", "Fu"), ("FYE", "Fye"), ("FUE", "Fue") })
                    if (x.Number(k) is { } v) s[f] = N(v);
                if (s.Count > 1) Add(type.Equals("Steel", StringComparison.OrdinalIgnoreCase) ? "Material Properties - Steel Data" : "Material Properties - Rebar Data", s);
            }
            // A user stress-strain curve: ETABS's .e2k writes each point normalised, the table as typed (tables-b b13 and Model-A,
            // ETABS 23.2, 2026-12-04): steel strain over Fy/E and stress over Fy, concrete strain over fc/E and stress over fc,
            // and an Other material strain times E with the stress as typed. A rebar or other type has not been seen.
            var curve = x.Lines.Where(l => l.Count >= 4 && l[0] == "STRAIN" && l[2] == "STRESS").ToList();
            var e1 = x.Number("E");
            (double Strain, double Stress)? scale = type.ToUpperInvariant() switch
            {
                "STEEL" when x.Number("FY") is { } fy && e1 is { } es && es != 0 => (fy / es, fy),
                "CONCRETE" when x.Number("FC") is { } fc2 && e1 is { } ec && ec != 0 => (fc2 / ec, fc2),
                "OTHER" when e1 is { } eo && eo != 0 => (1 / eo, 1),
                _ => null,
            };
            // ETABS's .e2k writes 8 significant digits, so a product of two of its numbers is good to 7: given so rounded
            // (b13's 0.0019999999 is the 0.002 typed). Numbers written in full (the .edb's) are given in full.
            var shortWords = curve.All(l => SignificantDigits(l[1]) <= 8 && SignificantDigits(l[3]) <= 8)
                && new[] { "E", type.Equals("Concrete", StringComparison.OrdinalIgnoreCase) ? "FC" : "FY" }.All(key => x.Get(key) is not { } v || SignificantDigits(v) <= 8);
            double Typed(double v) => shortWords && v != 0 ? double.Parse(v.ToString("G7", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture) : v;
            if (curve.Count > 0 && scale is { } sc && curve.All(l => E2kText.TryNumber(l[1], out _) && E2kText.TryNumber(l[3], out _)))
                for (var i = 0; i < curve.Count; i++)
                {
                    E2kText.TryNumber(curve[i][1], out var strain); E2kText.TryNumber(curve[i][3], out var stress);
                    var id = curve[i].Count >= 6 && curve[i][4] == "POINTID" ? E2kText.Unquote(curve[i][5]) : "";
                    Add("Material Properties - User Stress-Strain Curves", new() { ["Material"] = x.Name, ["Point"] = N(i + 1), ["Strain"] = N(Typed(strain * sc.Strain)), ["Stress"] = N(Typed(stress * sc.Stress)), ["PointID"] = id });
                }
        }

        // ---- frame sections: concrete rectangles, with their modifiers ----
        foreach (var s in m.FrameSections.Where(s => s.Shape == "Concrete Rectangular"))
        {
            if (s.Number("D") is not { } d || s.Number("B") is not { } w) continue;
            var r = new Dictionary<string, string> { ["Name"] = s.Name, ["Material"] = s.Material, ["t3"] = N(d), ["t2"] = N(w) };
            var mods = PropertyDefs.Modifiers(s.Lines, PropertyDefs.FrameModifiers);
            foreach (var (k, f) in new[] { ("AMOD", "AMod"), ("A2MOD", "A2Mod"), ("A3MOD", "A3Mod"), ("JMOD", "JMod"), ("I2MOD", "I2Mod"), ("I3MOD", "I3Mod"), ("MMOD", "MMod"), ("WMOD", "WMod") })
                r[f] = N(mods[k]);
            Add("Frame Section Property Definitions - Concrete Rectangular", r);
        }

        // ---- frame sections: concrete circles (Ahmed's run copy, D1000 to D1500, ETABS 23.2 table dump 2026-12-05) ----
        foreach (var s in m.FrameSections.Where(s => s.Shape == "Concrete Circle"))
        {
            if (s.Number("D") is not { } d) continue;
            var r = new Dictionary<string, string> { ["Name"] = s.Name, ["Material"] = s.Material, ["t3"] = N(d) };
            var mods = PropertyDefs.Modifiers(s.Lines, PropertyDefs.FrameModifiers);
            foreach (var (k, f) in new[] { ("AMOD", "AMod"), ("A2MOD", "A2Mod"), ("A3MOD", "A3Mod"), ("JMOD", "JMod"), ("I2MOD", "I2Mod"), ("I3MOD", "I3Mod"), ("MMOD", "MMod"), ("WMOD", "WMod") })
                r[f] = N(mods[k]);
            Add("Frame Section Property Definitions - Concrete Circle", r);
        }

        // ---- slab and wall sections of a plain thickness, with their modifiers (ETABS 23.2's tables of Model-C and
        // Model-A hold "Shell-Thin" and the slab types "Slab" and "Drop"; another modelling or slab type is not given, as
        // its table form has not been seen) ----
        foreach (var s in m.ShellSections)
        {
            var wall = s.IsWall;
            var thick = s.Number(wall ? "WALLTHICKNESS" : "SLABTHICKNESS");
            var slabType = s.Get("SLABTYPE");
            if (thick is null || s.IsDeck || (!wall && slabType is not ("Slab" or "Drop"))) continue;
            var r = new Dictionary<string, string> { ["Name"] = s.Name, ["Material"] = s.Material, ["Thickness"] = N(thick.Value) };
            if (!wall) r["PropType"] = slabType!;
            if (s.Get("MODELINGTYPE") == "ShellThin") r["ModelType"] = "Shell-Thin";
            var mods = PropertyDefs.Modifiers(s.Lines, PropertyDefs.ShellModifiers);
            foreach (var k in PropertyDefs.ShellModifiers) r[k is "MMOD" or "WMOD" ? k[..1] + "Mod" : k[..3].ToLowerInvariant() + "Mod"] = N(mods[k]);
            Add(wall ? "Wall Property Definitions - Specified" : "Slab Property Definitions", r);
        }

        // ---- wall auto select lists: one row a wall, the start and colour on the first (ETABS 23.2's table read back after
        // L13 of samples/defs-L, 2026-12-05: CPM-WAS,Wall1,Wall1,Gray8Dark then CPM-WAS,CPM-W250; the list was sent Cyan) ----
        foreach (var s in m.ShellSections.Where(s => s.IsWall && s.Get("AUTOSELECTLIST") == "Yes"))
        {
            var walls = s.Lines.Where(l => l.Count > 0 && l[0] == "AUTOSELECTWALLSECTION").SelectMany(l => l.Skip(1)).Select(E2kText.Unquote).ToList();
            for (var i = 0; i < walls.Count; i++)
            {
                var r = new Dictionary<string, string> { ["Name"] = s.Name, ["IncludedPrp"] = walls[i] };
                if (i == 0) { r["StartProp"] = s.Get("AUTOSELECTWALLSTARTPROP") ?? ""; r["Color"] = "Gray8Dark"; }
                Add("Wall Property Definitions - Auto Select List", r);
            }
        }

        // ---- load patterns ----
        foreach (var p in m.LoadPatterns)
            // "Is Auto Load" is Yes for the program's own patterns (named "~...", Model-C) and No for the user's, auto lateral
            // loads included (tables-a, Model-A, 2026-12-04).
            Add("Load Pattern Definitions", new() { ["Name"] = p.Name, ["IsAuto"] = p.Name.StartsWith('~') ? "Yes" : "No", ["Type"] = p.Type, ["SelfWtMult"] = N(p.SelfWeight) });

        // ---- automatic seismic and wind loads: the definition's own row, as ETABS 23.2's auto load tables hold it (Model-C,
        // tables-a, tables-b b11, 2026-12-04). Only what the definition stores is given (Ahmed 2026-12-04: ETABS generates
        // the rest): values ETABS works out from the code (Fa, Fv, S, Tb, Tc, Td, Beta), the rows it generates for each
        // direction or wind case (EQX(1/2), WIND(1/12)...) and the exposure widths it measures are left out.
        foreach (var w in Raw(m, "LOAD PATTERNS").Where(w => w.Count >= 3 && w[0] is "SEISMIC" or "WIND"))
        {
            var name = E2kText.Unquote(w[1]);
            var code = E2kText.Unquote(w[2]).ToUpperInvariant();
            var d = Pairs(w, 3);
            var r = new Dictionary<string, string> { ["Name"] = name, ["IsAuto"] = "No" };
            if (w[0] == "SEISMIC")
            {
                var dirs = (d.GetValueOrDefault("DIR") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
                string Has(string dir) => dirs.Contains(dir) ? "Yes" : "No";
                r["XDir"] = Has("X"); r["XDirPlusE"] = Has("X+ECC"); r["XDirMinusE"] = Has("X-ECC"); r["YDir"] = Has("Y"); r["YDirPlusE"] = Has("Y+ECC"); r["YDirMinusE"] = Has("Y-ECC");
                r["EccRatio"] = Val(d, "ECC"); r["TopStory"] = d.GetValueOrDefault("TOPSTORY", ""); r["BotStory"] = d.GetValueOrDefault("BOTTOMSTORY", "");
                r["OverStory"] = ""; r["OverDiaph"] = ""; r["OverEcc"] = "";
                if (code == "USER COEFFICIENT")
                {
                    r["C"] = Val(d, "SHEARCOEFF"); r["K"] = Val(d, "HEIGHTEXPONENT");
                    Add("Load Pattern Definitions - Auto Seismic - User Coefficient", r);
                    continue;
                }
                // Period: program calculated, user defined (b11: PERIODTYPE "USER" USERT 0.83) or approximate (b11: CT 0.065).
                var period = d.GetValueOrDefault("PERIODTYPE") switch { "PROGCALC" => "Program Calculated", "USER" => "User Defined", "APPROXIMATE" => "Approximate", _ => null };
                if (period is null) continue;
                r["PeriodType"] = period; r["UserT"] = period == "User Defined" ? Val(d, "USERT") : "";
                if (code == "ASCE 7-10" && d.GetValueOrDefault("OPTION") == "USER")
                {
                    // Ct and x by the structure type ETABS stores (ASCE 7-10 Table 12.8-2): type 0 steel moment frames 0.028 and 0.8
                    // (tables-a), type 3 all other structural systems 0.02 and 0.75 (Model-C); blank for a user period (b11).
                    // Other types are left out.
                    if (period == "User Defined") r["CtAndX"] = "";
                    else if (d.GetValueOrDefault("CTTYPE") switch { "0" => "0.028; 0.8", "3" => "0.02; 0.75", _ => null } is { } ct) r["CtAndX"] = ct;
                    r["SsAndS1From"] = "User Defined"; r["Latitude"] = ""; r["Longitude"] = ""; r["ZipCode"] = "";
                    foreach (var (k, key) in new[] { ("Ss", "SS"), ("S1", "S1"), ("TL", "TL"), ("R", "R"), ("Omega", "OMEGA"), ("Cd", "CD"), ("I", "I") }) r[k] = Val(d, key);
                    r["SiteClass"] = d.GetValueOrDefault("SITECLASS", "");
                    Add("Load Pattern Definitions - Auto Seismic - ASCE 7-10", r);
                }
                else if (code == "ASCE 7-22" && d.GetValueOrDefault("SITECLASS") == "DEFAULT" && d.ContainsKey("SDS"))
                {
                    // As ETABS 23.2 read I06's row back after its save (defs-I, Ahmed's PC, 2026-12-05): Ct and x by ETABS's
                    // list (L06: types 0 to 3), site class DEFAULT. MethodType is left out: the file's METHODTYPE is "2"
                    // for method 1 and method 2 alike (b13, b16), so the line cannot say which.
                    if (period == "User Defined") r["CtAndX"] = "";
                    else if (d.GetValueOrDefault("CTTYPE") switch { "0" => "0.028; 0.8", "1" => "0.016; 0.9", "2" => "0.03; 0.75", "3" => "0.02; 0.75", _ => null } is { } ct) r["CtAndX"] = ct;
                    r["RSFunc"] = "";
                    foreach (var (k, key) in new[] { ("Sds", "SDS"), ("Sd1", "SD1"), ("TL", "TL") }) r[k] = Val(d, key);
                    r["SiteClass"] = "DEFAULT";
                    foreach (var (k, key) in new[] { ("S1", "S1"), ("R", "R"), ("I", "I"), ("Omega", "OMEGA"), ("Cd", "CD") }) r[k] = Val(d, key);
                    Add("Load Pattern Definitions - Auto Seismic - ASCE 7-22", r);
                }
                else if (code == "EUROCODE8 2004" && d.ContainsKey("AG"))
                {
                    r["Ct"] = period == "Approximate" ? Val(d, "CT") : ""; r["Country"] = d.GetValueOrDefault("COUNTRY", ""); r["Ag"] = Val(d, "AG");
                    r["SpecType"] = d.GetValueOrDefault("SPECTRUMTYPE", ""); r["MSpecType"] = ""; r["GroundType"] = d.GetValueOrDefault("GROUNDTYPE", ""); r["SGroundType"] = "";
                    r["q"] = Val(d, "Q"); r["Lambda"] = Val(d, "LAMBDA");
                    Add("Load Pattern Definitions - Auto Seismic - Eurocode8 2004", r);
                }
                continue;
            }
            // Wind: exposure from diaphragms or from shell objects (b11 WAREA: EXPOSUREFROM "AREAS" shows Shells, with no
            // Cp, case or eccentricities); a parapet when PARAPETHEIGHT is given (Model-C 3); user Cp when the line gives
            // WINDWARDCP / LEEWARDCP (b11), else USERCP "No".
            var frames = d.GetValueOrDefault("EXPOSUREFROM") == "FRAMES"; // an open structure (T17, 2026-12-31)
            var areas = frames || d.GetValueOrDefault("EXPOSUREFROM") == "AREAS";
            if (d.GetValueOrDefault("EXPOSUREFROM") is not ("DIAPHRAGMS" or "AREAS" or "FRAMES")) continue;
            r["Exposure"] = frames ? "Frames" : areas ? "Shells" : "Diaphragms"; r["TopStory"] = d.GetValueOrDefault("TOPSTORY", ""); r["BotStory"] = d.GetValueOrDefault("BOTTOMSTORY", "");
            r["Parapet"] = d.ContainsKey("PARAPETHEIGHT") ? "Yes" : "No"; r["ParapetHt"] = Val(d, "PARAPETHEIGHT");
            if (code is "ASCE 7-10" or "ASCE 7-16")
            {
                var userCp = d.ContainsKey("WINDWARDCP");
                r["UserCp"] = areas ? "" : userCp ? "Yes" : "No"; r["UserCpw"] = userCp ? Val(d, "WINDWARDCP") : ""; r["UserCpl"] = userCp ? Val(d, "LEEWARDCP") : "";
                r["ASCECase"] = d.GetValueOrDefault("CASE") is { } c ? (c == "ALL" ? "Create All" : c) : "";
                r["e1"] = Val(d, "E1"); r["e2"] = Val(d, "E2"); r["WindSpeed"] = Val(d, "SPEED"); r["ExpType"] = d.GetValueOrDefault("EXPOSURE", "");
                r["kzt"] = Val(d, "KZT"); r["GustFact"] = Val(d, "GUSTFACTOR"); r["Kd"] = Val(d, "KD"); r["SolidGross"] = Val(d, "SGRATIO");
                if (code == "ASCE 7-16") r["GrdElevFact"] = Val(d, "KE");
                Add("Load Pattern Definitions - Auto Wind - " + (code == "ASCE 7-10" ? "ASCE 7-10" : "ASCE 7-16"), r);
            }
            else if (code == "EUROCODE1 2005")
            {
                r["CPWindward"] = Val(d, "WINDWARDCP"); r["CPLeeward"] = Val(d, "LEEWARDCP"); r["WindSpeed"] = Val(d, "VB"); r["Terrain"] = d.GetValueOrDefault("TERRAIN", "");
                r["Orography"] = Val(d, "ORO"); r["K1"] = Val(d, "K11"); r["CsCd"] = Val(d, "CSCD"); r["Rho"] = Val(d, "RHO");
                Add("Load Pattern Definitions - Auto Wind - Eurocode1 2005", r);
            }
        }

        // ---- load combinations: a row for each case or combination in it, the combination's type on the first, as
        // ETABS 23.2's "Load Combination Definitions" holds them (Model-C, Model-A) ----
        foreach (var c in m.Combos)
        {
            var type = c.Lines.Select(l => Token([l], "TYPE")).FirstOrDefault(x => x is not null);
            var first = true;
            foreach (var l in c.Lines)
            {
                var name = Token([l], "LOADCASE") ?? Token([l], "LOADCOMBO");
                if (name is null || Token([l], "SF") is not { } sf || !E2kText.TryNumber(sf, out var factor)) continue;
                var r = new Dictionary<string, string> { ["Name"] = c.Name, ["LoadName"] = name, ["SF"] = N(factor) };
                if (first && type is not null) r["Type"] = type;
                first = false;
                Add("Load Combination Definitions", r);
            }
        }

        // ---- linear static load cases: a row for each load pattern in them (only the patterns and their scale
        // factors; the stiffness the case starts from is the program's) ----
        foreach (var c in m.LoadCases)
        {
            if (!string.Equals(c.Lines.Select(l => Token([l], "TYPE")).FirstOrDefault(x => x is not null), "Linear Static", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var l in c.Lines)
                if (Token([l], "LOADPAT") is { } pat && Token([l], "SF") is { } sf && E2kText.TryNumber(sf, out var factor))
                    Add("Load Case Definitions - Linear Static", new() { ["Name"] = c.Name, ["LoadType"] = "Load", ["LoadName"] = pat, ["LoadSF"] = N(factor) });
        }

        // ---- mass source: its switches on the first row, then a row for each load pattern, as ETABS 23.2's "Mass
        // Source Definition" holds them (Model-C) ----
        if (m.Passthrough.Find(x => x.Heading.Equals("MASS SOURCE", StringComparison.OrdinalIgnoreCase)) is { } mass)
        {
            var first = new HashSet<string>(StringComparer.Ordinal);
            foreach (var line in mass.Lines)
            {
                var w = E2kText.Tokenize(line);
                if (w.Count < 2) continue;
                var name = E2kText.Unquote(w[1]);
                if (w[0] == "MASSSOURCE")
                {
                    string? Flag(string key) => Token([w], key) is { } v ? (v.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? "Yes" : "No") : null;
                    var r = new Dictionary<string, string> { ["Name"] = name };
                    foreach (var (f, k) in new[] { ("IsDefault", "ISDEFAULT"), ("IncLateral", "INCLUDELATERALMASS"), ("IncVertical", "INCLUDEVERTICALMASS"), ("LumpMass", "LUMPATSTORIES"),
                                 ("SourceSelf", "INCLUDEELEMENTS"), ("SourceAdded", "INCLUDEADDEDMASS"), ("SourceLoads", "INCLUDELOADS"), ("MoveMass", "INCLUDEMOVE") })
                        if (Flag(k) is { } v) r[f] = v;
                    // The switches go on the source's first load row, or on a row of their own when it has no loads.
                    if (!mass.Lines.Any(x => E2kText.Tokenize(x) is [ "MASSSOURCELOAD", var n, ..] && E2kText.Unquote(n) == name)) Add("Mass Source Definition", r);
                    else first.Add(name);
                    pending[name] = r;
                }
                else if (w[0] == "MASSSOURCELOAD" && w.Count >= 4 && E2kText.TryNumber(w[3], out var mult))
                {
                    var r = new Dictionary<string, string> { ["Name"] = name, ["LoadPattern"] = E2kText.Unquote(w[2]), ["Multiplier"] = N(mult) };
                    if (first.Remove(name) && pending.TryGetValue(name, out var head)) foreach (var (k, v) in head) r.TryAdd(k, v);
                    Add("Mass Source Definition", r);
                }
            }
        }

        // ---- diaphragms ----
        foreach (var d in m.Diaphragms)
            Add("Diaphragm Definitions", new() { ["Name"] = d.Name, ["Rigidity"] = d.Type.Equals("RIGID", StringComparison.OrdinalIgnoreCase) ? "Rigid" : "Semi-Rigid" });

        Definitions(m, Add);
        Cases(m, Add);

        if (names is null) return t;
        try
        {
        // ---- objects, by their unique names in the open model ----
        foreach (var a in m.LineAssigns)
        {
            if (!names.Frames.TryGetValue((a.Label, a.Story), out var u)) continue;
            if (a.Section is { Length: > 0 } section) Add("Frame Assignments - Section Properties", new() { ["UniqueName"] = u, ["SectProp"] = section });
            if (Token(a.Extra, "ANG") is { } ang && E2kText.TryNumber(ang, out var angle)) Add("Frame Assignments - Local Axes", new() { ["UniqueName"] = u, ["Angle"] = N(angle) });
            // A member's own modifiers: ETABS lists only the members that have them, so a row of ones is given only where
            // the open model has one to put back.
            var mods = PropertyDefs.Modifiers(a.Extra, PropertyDefs.FrameModifiers);
            if (mods.Values.Any(v => v != 1) || Has(names, "Frame Assignments - Property Modifiers", u))
            {
                var r = new Dictionary<string, string> { ["UniqueName"] = u };
                foreach (var (k, f) in new[] { ("AMOD", "AMod"), ("A2MOD", "A2Mod"), ("A3MOD", "A3Mod"), ("JMOD", "JMod"), ("I2MOD", "I2Mod"), ("I3MOD", "I3Mod"), ("MMOD", "MMod"), ("WMOD", "WMod") })
                    r[f] = N(mods[k]);
                Add("Frame Assignments - Property Modifiers", r);
            }
        }
        var floors = m.Areas.Where(a => a.Kind == AreaKind.Floor).Select(a => a.Label).ToHashSet(StringComparer.Ordinal);
        // ETABS 23.2 lists a floor with no diaphragm ("None") only in a model where some area has one: ao-1 and ao-2, with
        // none, have no rows at all (2026-12-04).
        var anyDiaphragm = m.AreaAssigns.Any(a => a.Diaphragm is { Length: > 0 });
        foreach (var a in m.AreaAssigns)
        {
            if (!names.Areas.TryGetValue((a.Label, a.Story), out var u)) continue;
            // An opening has no section: ETABS 23.2 lists it as "None" (Model-A's 51 openings, Model-C's 68).
            var opening = Token(a.Extra, "OPENING") is { } o && o.Equals("Yes", StringComparison.OrdinalIgnoreCase);
            if (a.Section is { Length: > 0 } section) Add("Area Assignments - Section Properties", new() { ["UniqueName"] = u, ["SectProp"] = section });
            else if (opening) Add("Area Assignments - Section Properties", new() { ["UniqueName"] = u, ["SectProp"] = "None" });
            // Every floor has a diaphragm row, "None" when it has none; walls only when they have one. An opening has one
            // too, but its diaphragm is not in the .e2k (OPENING "Yes" and nothing else): it is given only from the .edb.
            if (a.Diaphragm is { Length: > 0 } diaphragm) Add("Area Assignments - Diaphragms", new() { ["UniqueName"] = u, ["Diaphragm"] = diaphragm });
            else if (opening && names.File?.OpeningDiaphragms.TryGetValue((a.Label, a.Story), out var od) == true) Add("Area Assignments - Diaphragms", new() { ["UniqueName"] = u, ["Diaphragm"] = od });
            else if (!opening && floors.Contains(a.Label) && anyDiaphragm) Add("Area Assignments - Diaphragms", new() { ["UniqueName"] = u, ["Diaphragm"] = "None" });
            if (Token(a.Extra, "PIER") is { Length: > 0 } pier) Add("Area Assignments - Pier Labels", new() { ["UniqueName"] = u, ["PierName"] = pier });
            // Stiffness modifiers: a row for an area with any (ETABS 23.2, slab 1102 of the big test on Ahmed's run copy,
            // 2026-12-05: PROPMODM11 0.25 PROPMODM22 0.25 PROPMODM12 0.25 lists all ten, the others 1).
            var mods = AreaModifiers.Select(k => Token(a.Extra, k.Word) ?? Token(a.Extra, EtabsModifiers.Area.First(e => e.Value == k.Word).Key)).ToList();
            if (mods.Any(v => v is not null))
            {
                var r = new Dictionary<string, string> { ["UniqueName"] = u };
                for (var i = 0; i < AreaModifiers.Length; i++) r[AreaModifiers[i].Field] = mods[i] is { } v && E2kText.TryNumber(v, out var x) ? N(x) : "1";
                Add("Area Assignments - Stiffness Modifiers", r);
            }
        }
        foreach (var a in m.PointAssigns)
            if (names.Points.TryGetValue((a.Point, a.Story), out var u) && a.Restraint is { Length: > 0 } restraint)
            {
                var dofs = restraint.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var r = new Dictionary<string, string> { ["UniqueName"] = u };
                foreach (var dof in new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }) r[dof] = dofs.Contains(dof) ? "Yes" : "No";
                Add("Joint Assignments - Restraints", r);
            }
        foreach (var l in m.AreaLoads)
        {
            if (!names.Areas.TryGetValue((l.Object, l.Story), out var u)) continue;
            var type = Token([l.Tokens], "TYPE")?.ToUpperInvariant();
            if (type == "UNIFLOADSET")
            {
                // AREALOAD "F17" "TOP ROOF" TYPE "UNIFLOADSET" "Top of Roof": the set's name follows the type.
                var at = l.Tokens.FindIndex(x => E2kText.Unquote(x).Equals("UNIFLOADSET", StringComparison.OrdinalIgnoreCase));
                if (at >= 0 && at + 1 < l.Tokens.Count) Add("Area Load Assignments - Uniform Load Sets", new() { ["UniqueName"] = u, ["LoadSet"] = E2kText.Unquote(l.Tokens[at + 1]) });
                continue;
            }
            if (Temperature(l) is { } temp) { Add("Area Load Assignments - Temperature", new() { ["UniqueName"] = u, ["LoadPattern"] = temp.Pattern, ["TempType"] = "Temperature", ["TempChange"] = N(temp.T) }); continue; }
            if (type == "NONUNIF")
            {
                // AREALOAD "F1" "Story2" TYPE "NONUNIF" DIR "GRAV" LC "Live" A .. B .. C .. D .. RESTRICTION "Zero Negative"
                // (tables-a capture, 2026-12-04). Another restriction is not given until a capture shows its table words.
                if (Token([l.Tokens], "LC") is not { } lc || Direction(Token([l.Tokens], "DIR")) is not { } d) continue;
                var restriction = Token([l.Tokens], "RESTRICTION") switch { "Zero Negative" => "Zero Negative Values", "All" => "Use All Values", null => "", _ => null };
                if (restriction is null) continue;
                var r = new Dictionary<string, string> { ["UniqueName"] = u, ["LoadPattern"] = lc, ["Dir"] = d, ["Restriction"] = restriction };
                var all = true;
                foreach (var k in new[] { "A", "B", "C", "D" })
                    if (Token([l.Tokens], k) is { } v && E2kText.TryNumber(v, out var x)) r[k] = N(x); else all = false;
                if (all) Add("Area Load Assignments - Non-uniform", r);
                continue;
            }
            if (type != "UNIFF") continue;
            if (Token([l.Tokens], "LC") is not { } pattern || Token([l.Tokens], "FVAL") is not { } value || !E2kText.TryNumber(value, out var load)) continue;
            if (Direction(Token([l.Tokens], "DIR")) is not { } dir) continue;
            Add("Area Load Assignments - Uniform", new() { ["UniqueName"] = u, ["LoadPattern"] = pattern, ["Dir"] = dir, ["Load"] = N(load) });
        }
        var lengths = Physical.Frames(m).GroupBy(f => (f.Label, f.Story)).ToDictionary(g => g.Key, g => g.First().Length);
        foreach (var l in m.LineLoads)
        {
            if (!names.Frames.TryGetValue((l.Object, l.Story), out var u)) continue;
            if (Temperature(l) is { } temp)
            {
                Add("Frame Loads Assignments - Temperature", new() { ["UniqueName"] = u, ["LoadPattern"] = temp.Pattern, ["TempType"] = "Temperature", ["Temp"] = N(temp.T) });
                continue;
            }
            // LINELOAD "B499" "ROOF-TOC" TYPE "POINTF" DIR "GRAV" LC "Canopy _DEAD_" FVAL 11 RDIST 0.5: a point force by
            // relative distance, the absolute one the frame's length times it (big test on Ahmed's run copy, 2026-12-05).
            if (string.Equals(Token([l.Tokens], "TYPE"), "POINTF", StringComparison.OrdinalIgnoreCase))
            {
                if (Token([l.Tokens], "LC") is { } plc && Direction(Token([l.Tokens], "DIR")) is { } pdir && lengths.TryGetValue((l.Object, l.Story), out var plen)
                    && Token([l.Tokens], "FVAL") is { } fv && E2kText.TryNumber(fv, out var force) && Token([l.Tokens], "RDIST") is { } rd && E2kText.TryNumber(rd, out var rel))
                    Add("Frame Loads Assignments - Point", new() { ["UniqueName"] = u, ["LoadPattern"] = plc, ["LoadType"] = "Force", ["Dir"] = pdir, ["DistType"] = "Relative",
                        ["RelDist"] = N(rel), ["AbsDist"] = N(rel * plen), ["Force"] = N(force), ["Moment"] = "" });
                continue;
            }
            // LINELOAD "B2" "Story2" TYPE "TRAPF" DIR "GRAV" LC "Dead" FSTART 2.1 FEND 4.3 RDSTART 0.2 RDEND 0.8: a force by
            // relative distance, the absolute ones the frame's length times those (tables-a capture, 2026-12-04).
            if (!string.Equals(Token([l.Tokens], "TYPE"), "TRAPF", StringComparison.OrdinalIgnoreCase)) continue;
            if (Token([l.Tokens], "LC") is not { } lp || Direction(Token([l.Tokens], "DIR")) is not { } dir || !lengths.TryGetValue((l.Object, l.Story), out var length)) continue;
            double? Num(string k) => Token([l.Tokens], k) is { } v && E2kText.TryNumber(v, out var x) ? x : null;
            if (Num("FSTART") is not { } fa || Num("FEND") is not { } fb || Num("RDSTART") is not { } ra || Num("RDEND") is not { } rb) continue;
            Add("Frame Loads Assignments - Distributed", new() { ["UniqueName"] = u, ["LoadPattern"] = lp, ["LoadType"] = "Force", ["Dir"] = dir, ["DistType"] = "Relative",
                ["RelDistA"] = N(ra), ["RelDistB"] = N(rb), ["AbsDistA"] = N(ra * length), ["AbsDistB"] = N(rb * length), ["ForceA"] = N(fa), ["ForceB"] = N(fb), ["MomentA"] = "", ["MomentB"] = "" });
        }
        Objects(m, names, Add);
        }
        finally { if (names.Open is { } open) KeepExact(t, open); }
        return t;
    }

    static readonly (string Word, string Field)[] AreaModifiers = [("PROPMODF11", "f11Mod"), ("PROPMODF22", "f22Mod"), ("PROPMODF12", "f12Mod"), ("PROPMODM11", "m11Mod"),
        ("PROPMODM22", "m22Mod"), ("PROPMODM12", "m12Mod"), ("PROPMODV13", "v13Mod"), ("PROPMODV23", "v23Mod"), ("PROPMODM", "MMod"), ("PROPMODW", "WMod")];

    /// <summary>The lines of a section of the .e2k that the reader keeps as read (a section it has no model for, and
    /// the lines of a known section it does not understand), each split into words.</summary>
    private static IEnumerable<List<string>> Raw(StructuralModel m, string heading)
    {
        foreach (var x in m.Passthrough.Where(x => x.Heading.Trim().Equals(heading, StringComparison.OrdinalIgnoreCase)))
            foreach (var l in x.Lines) if (E2kText.Tokenize(l) is { Count: > 0 } w) yield return w;
        foreach (var (h, lines) in m.UnparsedLines)
            if (h.Trim().Equals(heading, StringComparison.OrdinalIgnoreCase))
                foreach (var l in lines) if (E2kText.Tokenize(l) is { Count: > 0 } w) yield return w;
    }

    /// <summary>The words after a line's first two (keyword and name) as key/value pairs, upper-cased keys.</summary>
    private static Dictionary<string, string> Pairs(List<string> w, int from = 2)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = from; i + 1 < w.Count; i += 2) d.TryAdd(w[i], E2kText.Unquote(w[i + 1]));
        return d;
    }

    /// <summary>The same keys merged over all lines of one name, in order (a definition written over several lines).</summary>
    private static List<(string Name, Dictionary<string, string> Keys)> ByName(IEnumerable<List<string>> lines, string keyword)
    {
        var list = new List<(string, Dictionary<string, string>)>();
        var at = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var w in lines)
        {
            if (w.Count < 2 || !w[0].Equals(keyword, StringComparison.OrdinalIgnoreCase)) continue;
            var name = E2kText.Unquote(w[1]);
            if (!at.TryGetValue(name, out var d)) { at[name] = d = new(StringComparer.OrdinalIgnoreCase); list.Add((name, d)); }
            foreach (var (k, v) in Pairs(w)) d.TryAdd(k, v);
        }
        return list;
    }

    private static string Val(Dictionary<string, string> d, string key, string otherwise = "") =>
        d.TryGetValue(key, out var v) && E2kText.TryNumber(v, out var x) ? N(x) : otherwise;

    /// <summary>
    /// Definitions the .e2k carries in sections of their own: labels, groups, rebar sizes, tendon and deck sections,
    /// concrete reinforcing, springs, functions, shell load sets, materials' other data, analysis options and project
    /// information, in the forms ETABS 23.2's tables of Model-C and Model-A hold them (2026-12-04). A definition with
    /// a word whose table form has not been seen is not given.
    /// </summary>
    private static void Definitions(StructuralModel m, Action<string, Dictionary<string, string>> add)
    {
        // ---- pier and spandrel labels ----
        foreach (var w in Raw(m, "PIER/SPANDREL NAMES"))
        {
            if (w.Count == 2 && w[0] == "PIERNAME") add("Pier Label Definitions", new() { ["Name"] = E2kText.Unquote(w[1]) });
            else if (w.Count == 2 && w[0] == "SPANDRELNAME") add("Spandrel Label Definitions", new() { ["Name"] = E2kText.Unquote(w[1]), ["MultiStory"] = "No" });
        }

        // ---- groups: "All" is the program's own and always there ----
        var groups = Raw(m, "GROUPS").Where(w => w.Count == 2 && w[0] == "GROUP").Select(w => E2kText.Unquote(w[1])).Distinct(StringComparer.Ordinal).ToList();
        if (!groups.Contains("All", StringComparer.OrdinalIgnoreCase)) groups.Insert(0, "All");
        // A group's design flags are lines of their own (GROUP "900D" STEELDESIGN / CONCRETEDESIGN: Ahmed's run copy 2026-12-05).
        var flags = Raw(m, "GROUPS").Where(w => w.Count == 3 && w[0] == "GROUP").Select(w => (E2kText.Unquote(w[1]), w[2].ToUpperInvariant())).ToHashSet();
        string Flag(string g, string f) => flags.Contains((g, f)) ? "Yes" : "No";
        foreach (var g in groups) add("Group Definitions", new() { ["Name"] = g, ["Steel"] = Flag(g, "STEELDESIGN"), ["Concrete"] = Flag(g, "CONCRETEDESIGN"), ["Composite"] = Flag(g, "COMPOSITEDESIGN") });

        // ---- rebar sizes ----
        var bars = new List<(string Name, double Area)>();
        foreach (var w in Raw(m, "REBAR DEFINITIONS"))
            if (w[0] == "REBARDEFINITION" && w.Count == 6 && Pairs(w) is var d && d.Count == 2 && E2kText.TryNumber(d.GetValueOrDefault("AREA"), out var area) && E2kText.TryNumber(d.GetValueOrDefault("DIA"), out var dia))
            {
                bars.Add((E2kText.Unquote(w[1]), area));
                add("Reinforcing Bar Sizes", new() { ["Name"] = E2kText.Unquote(w[1]), ["Diameter"] = N(dia), ["Area"] = N(area) });
            }
        // A section's bar area can be said with more digits than the bar's own (SAFE 20.1: 0.20000000298023224 for 0.200000002980232).
        string? Bar(string? area) => E2kText.TryNumber(area, out var a) ? bars.Find(b => b.Area == a).Name ?? bars.Find(b => Math.Abs(b.Area - a) <= 1e-9 * Math.Abs(a)).Name : null;

        // ---- concrete reinforcing of frame sections ----
        foreach (var (name, d) in ByName(Raw(m, "CONCRETE SECTIONS"), "CONCRETESECTION"))
        {
            var type = d.GetValueOrDefault("TYPE");
            if (type == "Beam" && d.Count == 9)
                add("Frame Section Property Definitions - Concrete Beam Reinforcing", new() { ["Name"] = name, ["RebarMatL"] = d.GetValueOrDefault("LONGBARMATERIAL", ""), ["RebarMatC"] = d.GetValueOrDefault("CONFINEBARMATERIAL", ""),
                    ["TopCover"] = Val(d, "COVERTOP"), ["BotCover"] = Val(d, "COVERBOTTOM"), ["TopIEndArea"] = Val(d, "ATI"), ["TopJEndArea"] = Val(d, "ATJ"), ["BotIEndArea"] = Val(d, "ABI"), ["BotJEndArea"] = Val(d, "ABJ") });
            else if (type == "Column" && d.Count == 12 && d.GetValueOrDefault("PATTERN") is { } pattern && pattern.Split('-') is ["R", var n2, var n3]
                     && d.GetValueOrDefault("TRANSREINF") == "TIES" && d.GetValueOrDefault("DESIGNCHECK") is "CHECK" or "DESIGN" && Bar(d.GetValueOrDefault("LONGBARAREA")) is { } longBar && Bar(d.GetValueOrDefault("CONFINEBARAREA")) is { } tie)
                // PATTERN "R-6-3": 6 bars along the 2 direction, 3 along the 3 direction (Model-C's C300X600 (14T20) has Number Bars 3-Dir 3, 2-Dir 6).
                // DESIGN shows Is Designed Yes (Ahmed's run copy, C1100x1100, 2026-12-05).
                add("Frame Section Property Definitions - Concrete Column Reinforcing", new() { ["Name"] = name, ["RebarMatL"] = d.GetValueOrDefault("LONGBARMATERIAL", ""), ["RebarMatC"] = d.GetValueOrDefault("CONFINEBARMATERIAL", ""),
                    ["ReinfConfig"] = "Rectangular", ["IsSpiral"] = "", ["IsDesigned"] = d["DESIGNCHECK"] == "DESIGN" ? "Yes" : "No", ["Cover"] = Val(d, "COVER"), ["NumBars3Dir"] = n3, ["NumBars2Dir"] = n2, ["NumBarsCirc"] = "",
                    ["BarSizeLong"] = longBar, ["BarSizeCorn"] = longBar, ["BarSizeConf"] = tie, ["SpacingConf"] = Val(d, "CONFINEBARSPACING"), ["NumCBars3"] = Val(d, "NUMCONFINEBARS3"), ["NumCBars2"] = Val(d, "NUMCONFINEBARS2") });
            else if (type == "Column" && d.Count == 10 && d.GetValueOrDefault("PATTERN") is { } circle && circle.Split('-') is ["C", var count]
                     && d.GetValueOrDefault("TRANSREINF") is "TIES" or "SPIRAL" && d.GetValueOrDefault("DESIGNCHECK") is "CHECK" or "DESIGN" && Bar(d.GetValueOrDefault("LONGBARAREA")) is { } cBar && Bar(d.GetValueOrDefault("CONFINEBARAREA")) is { } cTie)
                // PATTERN "C-8": 8 bars round a circle (Ahmed's run copy, D1000: Circular, ties, 8 bars, no corner bar, 2026-12-05).
                add("Frame Section Property Definitions - Concrete Column Reinforcing", new() { ["Name"] = name, ["RebarMatL"] = d.GetValueOrDefault("LONGBARMATERIAL", ""), ["RebarMatC"] = d.GetValueOrDefault("CONFINEBARMATERIAL", ""),
                    ["ReinfConfig"] = "Circular", ["IsSpiral"] = d["TRANSREINF"] == "SPIRAL" ? "Yes" : "No", ["IsDesigned"] = d["DESIGNCHECK"] == "DESIGN" ? "Yes" : "No", ["Cover"] = Val(d, "COVER"), ["NumBars3Dir"] = "", ["NumBars2Dir"] = "", ["NumBarsCirc"] = count,
                    ["BarSizeLong"] = cBar, ["BarSizeCorn"] = "", ["BarSizeConf"] = cTie, ["SpacingConf"] = Val(d, "CONFINEBARSPACING"), ["NumCBars3"] = "", ["NumCBars2"] = "" });
        }

        // ---- tendon sections ----
        foreach (var w in Raw(m, "TENDON SECTIONS"))
            if (w[0] == "TENDONSECTION" && w.Count is (6 or 8) && Pairs(w) is var d && d.Count == (w.Count - 2) / 2 && d.TryGetValue("MATERIAL", out var mat))
                add("Tendon Section Properties", new() { ["Name"] = E2kText.Unquote(w[1]), ["Material"] = mat, ["StrandArea"] = Val(d, "STRANDAREA"), ["Notes"] = d.GetValueOrDefault("NOTES", "") });

        // ---- deck sections of a solid slab ----
        foreach (var s in m.ShellSections.Where(s => s.IsDeck && s.Get("DECKTYPE") == "Solid Slab"))
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in s.Lines) foreach (var (k, v) in Pairs(l, 0)) d.TryAdd(k, v);
            var known = new[] { "PROPTYPE", "DECKTYPE", "CONCMATERIAL", "DECKSLABDEPTH", "SHEARSTUDDIAM", "SHEARSTUDHEIGHT", "SHEARSTUDFU", "F11MOD", "F22MOD", "F12MOD", "M11MOD", "M22MOD", "M12MOD", "V13MOD", "V23MOD", "MMOD", "WMOD" };
            if (d.Keys.Any(k => !known.Contains(k, StringComparer.OrdinalIgnoreCase))) continue;
            var r = new Dictionary<string, string> { ["Name"] = s.Name, ["DeckType"] = "Solid Slab", ["MaterialSlb"] = d.GetValueOrDefault("CONCMATERIAL", ""), ["MaterialDck"] = "", ["SlabDepth"] = Val(d, "DECKSLABDEPTH"),
                ["RibDepth"] = "", ["RibWidthTop"] = "", ["RibWidthBot"] = "", ["RibSpacing"] = "", ["DeckShrThk"] = "", ["DeckUnitWt"] = "",
                ["StudDiam"] = Val(d, "SHEARSTUDDIAM"), ["StudHeight"] = Val(d, "SHEARSTUDHEIGHT"), ["StudFu"] = Val(d, "SHEARSTUDFU") };
            foreach (var k in new[] { "f11", "f22", "f12", "m11", "m22", "m12", "v13", "v23" }) r[k + "Mod"] = Val(d, k.ToUpperInvariant() + "MOD", "1");
            r["MMod"] = Val(d, "MMOD", "1"); r["WMod"] = Val(d, "WMOD", "1"); r["Notes"] = "";
            add("Deck Property Definitions", r);
        }

        // ---- filled metal decks (Ahmed's run copy: Deck1, Deck150, Deck 190, ETABS 23.2 table dump 2026-12-05) ----
        foreach (var s in m.ShellSections.Where(s => s.IsDeck && s.Get("DECKTYPE") == "Filled"))
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in s.Lines) foreach (var (k, v) in Pairs(l, 0)) d.TryAdd(k, v);
            var known = new[] { "PROPTYPE", "DECKTYPE", "CONCMATERIAL", "DECKMATERIAL", "DECKSLABDEPTH", "DECKRIBDEPTH", "DECKRIBWIDTHTOP", "DECKRIBWIDTHBOTTOM", "DECKRIBSPACING", "DECKSHEARTHICKNESS",
                "DECKUNITWEIGHT", "SHEARSTUDDIAM", "SHEARSTUDHEIGHT", "SHEARSTUDFU", "F11MOD", "F22MOD", "F12MOD", "M11MOD", "M22MOD", "M12MOD", "V13MOD", "V23MOD", "MMOD", "WMOD" };
            if (d.Keys.Any(k => !known.Contains(k, StringComparer.OrdinalIgnoreCase))) continue;
            var r = new Dictionary<string, string> { ["Name"] = s.Name, ["DeckType"] = "Filled", ["MaterialSlb"] = d.GetValueOrDefault("CONCMATERIAL", ""), ["MaterialDck"] = d.GetValueOrDefault("DECKMATERIAL", ""),
                ["SlabDepth"] = Val(d, "DECKSLABDEPTH"), ["RibDepth"] = Val(d, "DECKRIBDEPTH"), ["RibWidthTop"] = Val(d, "DECKRIBWIDTHTOP"), ["RibWidthBot"] = Val(d, "DECKRIBWIDTHBOTTOM"), ["RibSpacing"] = Val(d, "DECKRIBSPACING"),
                ["DeckShrThk"] = Val(d, "DECKSHEARTHICKNESS"), ["DeckUnitWt"] = Val(d, "DECKUNITWEIGHT"),
                ["StudDiam"] = Val(d, "SHEARSTUDDIAM"), ["StudHeight"] = Val(d, "SHEARSTUDHEIGHT"), ["StudFu"] = Val(d, "SHEARSTUDFU") };
            foreach (var k in new[] { "f11", "f22", "f12", "m11", "m22", "m12", "v13", "v23" }) r[k + "Mod"] = Val(d, k.ToUpperInvariant() + "MOD", "1");
            r["MMod"] = Val(d, "MMOD", "1"); r["WMod"] = Val(d, "WMOD", "1"); r["Notes"] = "";
            add("Deck Property Definitions", r);
        }

        // ---- materials' other tables ----
        foreach (var x in m.Materials)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in x.Lines) foreach (var (k, v) in Pairs(l, 0)) d.TryAdd(k, v);
            if (new[] { "IOTENSION", "LSTENSION", "CPTENSION", "IOCOMPRESSION", "LSCOMPRESSION", "CPCOMPRESSION" }.All(d.ContainsKey))
            {
                // Compression limits are given as positive strains in the .e2k and negative in the table.
                string Neg(string k) => E2kText.TryNumber(d[k], out var v) ? N(-v) : "";
                add("Material Properties - Acceptance Criteria", new() { ["Material"] = x.Name, ["IOTens"] = Val(d, "IOTENSION"), ["LSTens"] = Val(d, "LSTENSION"), ["CPTens"] = Val(d, "CPTENSION"),
                    ["IOComp"] = Neg("IOCOMPRESSION"), ["LSComp"] = Neg("LSCOMPRESSION"), ["CPComp"] = Neg("CPCOMPRESSION") });
            }
            add("Material Properties - Damping Parameters", new() { ["Material"] = x.Name, ["ModalRatio"] = Val(d, "MODALRATIO", "0"), ["VisMass"] = "0", ["VisStiff"] = "0" });
            // HYSTYPE "Concrete" ENERGYDEGFACT 0 (tables-a's 4000Psi and CUSER, 2026-12-04).
            if (d.GetValueOrDefault("HYSTYPE") == "Concrete" && d.ContainsKey("ENERGYDEGFACT"))
                add("Material Properties - Hysteresis Parameters - Concrete", new() { ["Material"] = x.Name, ["EnrgyDegFac"] = Val(d, "ENERGYDEGFACT") });
            if (x.Type == "Tendon" && d.GetValueOrDefault("SSTYPE") == "270ksi" && d.TryGetValue("HYSTYPE", out var hys))
                add("Material Properties - Tendon Data", new() { ["Material"] = x.Name, ["Fy"] = Val(d, "FY"), ["Fu"] = Val(d, "FU"), ["SSCurveOpt"] = "270 ksi", ["SSHysType"] = hys, ["FinalSlope"] = Val(d, "FINALSLOPE") });
            if (x.Type == "Other" && d.TryGetValue("HYSTYPE", out var otherHys))
                add("Material Properties - Other Data", new() { ["Material"] = x.Name, ["SSHysType"] = otherHys, ["FAngle"] = "0", ["DAngle"] = "0" });
        }

        // ---- springs ----
        foreach (var (name, d) in ByName(Raw(m, "AREA SPRING PROPERTIES"), "AREASPRING"))
            if (d.Count == 3 && d.ContainsKey("U1") && d.ContainsKey("U2") && d.ContainsKey("U3"))
                add("Spring Property Definitions - Area Springs", new() { ["Name"] = name, ["StiffOpt"] = "User", ["StiffU1"] = Val(d, "U1"), ["StiffU2"] = Val(d, "U2"), ["StiffU3"] = Val(d, "U3"),
                    ["NonlinOpt3"] = "None", ["EPCompStiff"] = "", ["EPCompStrength"] = "", ["EPTensStiff"] = "", ["EPTensStrength"] = "", ["LinkProp"] = "", ["Notes"] = "" });
        foreach (var (name, d) in ByName(Raw(m, "POINT SPRING PROPERTIES"), "POINTSPRING"))
            if (d.GetValueOrDefault("NONLINEARSPECOPTION") == "LINKS" && d.TryGetValue("LINKPROP", out var link) && d.Keys.All(k => k is "NONLINEARSPECOPTION" or "LINKPROP" or "AXIALDIR" or "ANGLE" or "UX" or "UY" or "UZ" or "RX" or "RY" or "RZ"))
            {
                var r = new Dictionary<string, string> { ["Name"] = name, ["StiffOpt"] = "User" };
                foreach (var dof in new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }) r["Stiff" + dof] = Val(d, dof, "0");
                r["NonlinSpecOpt"] = "From Links"; r["NonlinOpt"] = ""; r["EPCompStiff"] = ""; r["EPCompStrength"] = ""; r["EPTensStiff"] = ""; r["EPTensStrength"] = "";
                r["LinkProp"] = link; r["AxialDir"] = d.GetValueOrDefault("AXIALDIR", ""); r["Axis2Angle"] = Val(d, "ANGLE", "0"); r["SoilProfile"] = ""; r["IsoColFtg"] = ""; r["Period"] = ""; r["Notes"] = "";
                add("Spring Property Definitions - Point Springs", r);
            }

        // ---- functions: user time histories (a row a point) and code spectra ----
        foreach (var (name, d) in ByName(Raw(m, "FUNCTIONS"), "FUNCTION"))
        {
            if (d.GetValueOrDefault("FUNCTYPE") == "HISTORY" && d.GetValueOrDefault("HISTTYPE") == "USER" && d.TryGetValue("TIMEVAL", out var tv) && d.Count == 3)
            {
                var v = tv.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (var i = 0; i + 1 < v.Length; i += 2)
                    if (E2kText.TryNumber(v[i], out var time) && E2kText.TryNumber(v[i + 1], out var val))
                        add("Functions - Time History - User Defined", new() { ["Name"] = name, ["Time"] = N(time), ["Value"] = N(val) });
            }
            else if (d.TryGetValue("TIMEVAL", out var pairs) && UserTable(d) is { } user)
            {
                // User spectrum, power spectral density and steady state functions (tables-a's UnifRS, UnifPSD and UnifSS,
                // 2026-12-04): a row a point; a spectrum's damping ratio on its first row.
                var v = pairs.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (var i = 0; i + 1 < v.Length; i += 2)
                    if (E2kText.TryNumber(v[i], out var x) && E2kText.TryNumber(v[i + 1], out var val))
                    {
                        var r = new Dictionary<string, string> { ["Name"] = name, [user.X] = N(x), ["Value"] = N(val) };
                        if (user.Table.Contains("Response Spectrum")) r["DampRatio"] = i == 0 ? Val(d, "DAMPRATIO") : "";
                        add(user.Table, r);
                    }
            }
            else if (d.GetValueOrDefault("FUNCTYPE") == "SPECTRUM" && d.GetValueOrDefault("SPECTYPE") == "ASCE710" && d.GetValueOrDefault("OPTION") == "USER")
                // Fa and Fv are the program's from the site class (ASCE 7-10 tables 11.4-1 and 11.4-2), so not given.
                add("Functions - Response Spectrum - ASCE7-10", new() { ["Name"] = name, ["SsAndS1From"] = "User Defined", ["Latitude"] = "", ["Longitude"] = "", ["ZipCode"] = "",
                    ["Ss"] = Val(d, "SS"), ["S1"] = Val(d, "S1"), ["TL"] = Val(d, "TL"), ["SiteClass"] = d.GetValueOrDefault("SITECLASS", ""), ["DampRatio"] = Val(d, "DAMPRATIO") });
            else if (d.GetValueOrDefault("FUNCTYPE") == "SPECTRUM" && d.GetValueOrDefault("SPECTYPE") == "EUROCODE8-2004" && d.GetValueOrDefault("DIRECTION") is "Horizontal" or "Vertical")
            {
                // S, Tb, Tc, Td and Beta are the program's from the spectrum and ground types (EN 1998-1 tables 3.2 to 3.4), so not given.
                var horizontal = d["DIRECTION"] == "Horizontal";
                add("Functions - Response Spectrum - Eurocode8-2004", new() { ["Name"] = name, ["Country"] = d.GetValueOrDefault("COUNTRY", ""), ["Direction"] = d["DIRECTION"], ["Ag"] = Val(d, "AG"),
                    ["SpecType"] = horizontal ? d.GetValueOrDefault("SPECTRUMTYPE", "") : "", ["MSpecType"] = "", ["GroundType"] = horizontal ? d.GetValueOrDefault("GROUNDTYPE", "") : "", ["SGroundType"] = "",
                    ["AvgOverAg"] = horizontal ? "" : Val(d, "ACCRATIO"), ["q"] = Val(d, "Q"), ["DampRatio"] = Val(d, "DAMPRATIO") });
            }
        }

        // ---- shell uniform load sets: a row for each load pattern ----
        foreach (var w in Raw(m, "SHELL UNIFORM LOAD SETS"))
            if (w[0] == "SHELLUNIFORMLOADSET" && Pairs(w) is var d && d.Count == 2 && d.TryGetValue("LOADPAT", out var pat))
                add("Shell Uniform Load Sets", new() { ["Name"] = E2kText.Unquote(w[1]), ["LoadPattern"] = pat, ["LoadValue"] = Val(d, "VALUE") });

        // ---- analysis options ----
        var pdelta = new List<Dictionary<string, string>>();
        string? method = null, tol = null;
        foreach (var w in Raw(m, "ANALYSIS OPTIONS"))
        {
            var d = Pairs(w, 1);
            switch (w[0])
            {
                case "ACTIVEDOF" when w.Count == 2:
                    var dofs = E2kText.Unquote(w[1]).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var r = new Dictionary<string, string>();
                    foreach (var dof in new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }) r[dof] = dofs.Contains(dof) ? "Yes" : "No";
                    add("Analysis Options - Active Degrees of Freedom", r);
                    break;
                case "MODELHINGESINLINKS" when w.Count == 2 || (w.Count == 4 && w[2] == "HINGEDAMPINGOPTION" && E2kText.Unquote(w[3]) == "KT"):
                    // "Yes" is the table's SeparateLink and damping "KT" its TangentStiff (analysis-options capture ao-1, 2026-12-04);
                    // another damping option is not given until a capture shows its table form.
                    var hinges = new Dictionary<string, string> { ["ModelOpt"] = Yes(E2kText.Unquote(w[1])) ? "SeparateLink" : "WithinElements" };
                    if (w.Count == 4) hinges["PropDampOpt"] = "TangentStiff";
                    add("Analysis Options - Analysis Model for Nonlinear Hinges", hinges);
                    break;
                case "PDELTA" when d.TryGetValue("METHOD", out var mth):
                    method = mth; tol = Val(d, "TOL");
                    break;
                case "PDELTA" when d.TryGetValue("LOAD", out var lp) && d.ContainsKey("FACTOR"):
                    pdelta.Add(new() { ["LoadPattern"] = lp, ["ScaleFactor"] = Val(d, "FACTOR") });
                    break;
                case "AUTOMESHOPTIONS":
                    if (d.GetValueOrDefault("MESHTYPE") is { } mesh && mesh.ToUpperInvariant() switch { "RECTANGULAR" => "Rectangular", "GENERAL" => "General", _ => null } is { } meshOpt)
                        add("Analysis Options - Automatic Mesh Settings for Floors", new() { ["MeshOpt"] = meshOpt,
                            ["Localized"] = d.TryGetValue("LOCALIZEDFLOORMESHING", out var loc) ? YesNo(loc) : "", ["MergeJoints"] = d.TryGetValue("FLOORMESHMERGEJOINTS", out var merge) ? YesNo(merge) : "",
                            ["MaxMeshSize"] = Val(d, "FLOORMESHMAXSIZE") });
                    if (d.ContainsKey("WALLMESHMAXSIZE")) add("Analysis Options - Automatic Rectangular Mesh Options for Walls", new() { ["MaxMeshSize"] = Val(d, "WALLMESHMAXSIZE") });
                    break;
            }
        }
        // P-delta: the method and tolerance on the first row, then a row for each load pattern (Model-C); none when the
        // method is not by loads (Model-A has a row with the tolerance only).
        if (method == "ITERATIVE")
        {
            if (pdelta.Count == 0) pdelta.Add(new() { ["LoadPattern"] = "", ["ScaleFactor"] = "" });
            pdelta[0]["RelConTol"] = tol ?? ""; pdelta[0]["AutoMethod"] = "Iterative Based on Loads";
            for (var i = 1; i < pdelta.Count; i++) { pdelta[i]["RelConTol"] = ""; pdelta[i]["AutoMethod"] = ""; }
            foreach (var r in pdelta) add("P-Delta Option Definition", r);
        }
        // Non-iterative on mass: one row with the method only (ao-2, tables-a, 2026-12-04).
        else if (method == "NONITERATIVE")
            add("P-Delta Option Definition", new() { ["LoadPattern"] = "", ["ScaleFactor"] = "", ["RelConTol"] = "", ["AutoMethod"] = "Non-iterative Based on Mass" });

        // ---- preferences, grids and project information ----
        foreach (var c in Raw(m, "CONTROLS"))
            if (c is ["PREFERENCE", "MERGETOL", var t] && E2kText.TryNumber(t, out var mergeTol)) add("Preferences - Tolerance", new() { ["MergeTol"] = N(mergeTol) });
        // Grid systems: each with its tower, "T1" while several are not allowed; the story range is the program's own unless the line gives one.
        foreach (var (name, extra) in new[] { (m.GridSystem, m.GridSystemExtra) }.Concat(m.MoreGridSystems.Select(g => (g.Name, g.Extra))))
        {
            var d = Pairs(extra, 0);
            if (!d.Keys.All(k => k is "TYPE" or "BUBBLESIZE" or "TOPSTORY" or "BOTTOMSTORY") || !string.Equals(d.GetValueOrDefault("TYPE"), "CARTESIAN", StringComparison.OrdinalIgnoreCase)) continue;
            var user = d.ContainsKey("TOPSTORY") && d.ContainsKey("BOTTOMSTORY");
            add("Grid Definitions - General", new() { ["Tower"] = Towers.OfSystem(m, name) ?? "T1", ["Name"] = Towers.Plain(m, Towers.OfSystem(m, name), name), ["Type"] = "Cartesian", ["Ux"] = "0", ["Uy"] = "0", ["Rz"] = "0", ["StoryRange"] = user ? "User" : "Default",
                ["TopStory"] = user ? d["TOPSTORY"] : "", ["BotStory"] = user ? d["BOTTOMSTORY"] : "", ["BubbleSize"] = Val(d, "BUBBLESIZE") });
        }
        // Grid lines of a Cartesian system: GRID "G1" LABEL "A" DIR "X" COORD 0 VISIBLE "Yes" BUBBLELOC "End" (tables-a, 2026-12-04).
        foreach (var g in m.Grids)
        {
            var d = Pairs(g.Extra, 0);
            if (!d.Keys.All(k => k is "VISIBLE" or "BUBBLELOC") || g.Direction is not ("X" or "Y")) continue;
            add("Grid Definitions - Grid Lines", new() { ["Name"] = g.System ?? m.GridSystem, ["LineType"] = g.Direction + " (Cartesian)", ["ID"] = g.Label, ["Ordinate"] = N(g.Coordinate),
                ["Angle"] = "", ["X1"] = "", ["Y1"] = "", ["X2"] = "", ["Y2"] = "", ["BubbleLoc"] = d.GetValueOrDefault("BUBBLELOC", ""), ["Visible"] = d.GetValueOrDefault("VISIBLE", "") });
        }
        foreach (var w in Raw(m, "PROJECT INFORMATION"))
            if (w[0] == "PROJECTINFO" && Pairs(w, 1) is var d && d.Keys.All(k => k is "CLIENTNAME" or "PROJECTNAME" or "COMPANYNAME" or "ENGINEER" or "MODELNAME" or "MODELDESCRIPTION"))
            {
                // The line's words (ETABS 23.2's E8-1 export, 2026-12-14) and the fields it has no word for, as File > Project
                // Information keeps them (ProjectInformation, 2026-12-14).
                var info = ProjectInformation.Read(m);
                add("Project Information", new() { ["ClientName"] = info["ClientName"], ["ProjectName"] = info["ProjectName"], ["ProjectNum"] = info["ProjectNum"], ["CompanyName"] = d.GetValueOrDefault("COMPANYNAME", ""), ["CompanyLogo"] = info["CompanyLogo"],
                    ["Engineer"] = info["Engineer"], ["Checker"] = info["Checker"], ["Supervisor"] = info["Supervisor"], ["ModelName"] = d.GetValueOrDefault("MODELNAME", ""), ["ModelDesc"] = info["ModelDesc"], ["RevisionNum"] = info["RevisionNum"], ["IssueNum"] = info["IssueNum"] });
            }
    }

    /// <summary>
    /// Load cases other than linear static, link and panel zone properties, in the forms ETABS 23.2's tables of
    /// Model-C and Model-A hold them (2026-12-04). A field the .e2k leaves out is the value those tables show for it
    /// (the .e2k writes only what differs from it); a case or property with a word whose table form has not been seen
    /// is not given.
    /// </summary>
    private static void Cases(StructuralModel m, Action<string, Dictionary<string, string>> add)
    {
        static Dictionary<string, string> Row(string name, params (string Key, string Value)[] fields)
        {
            var r = new Dictionary<string, string> { ["Name"] = name };
            foreach (var (k, v) in fields) r[k] = v;
            return r;
        }
        foreach (var c in m.LoadCases)
        {
            var type = c.Lines.Select(l => Token([l], "TYPE")).FirstOrDefault(x => x is not null);
            var words = c.Lines.SelectMany(l => l.Where((x, i) => i % 2 == 0)).Select(x => x.ToUpperInvariant()).ToHashSet();
            if (type == "Response Spectrum" && words.IsSubsetOf(["TYPE", "MODALCASE", "ACCEL", "FUNC", "SF", "MODALDAMPTYPE", "CONSTDAMP", "ECCENRATIOTYPICAL", "MODECOMBO", "DIRCOMBO"])
                && Token(c.Lines, "MODALDAMPTYPE") == "Constant")
            {
                var first = true;
                foreach (var l in c.Lines.Where(l => l.Count >= 2 && l[0].Equals("ACCEL", StringComparison.OrdinalIgnoreCase)))
                {
                    var sf = Token([l], "SF") is { } s && E2kText.TryNumber(s, out var f) ? N(f) : "";
                    var r = Row(c.Name, ("LoadName", E2kText.Unquote(l[1])), ("Function", Token([l], "FUNC") ?? ""), ("TransAccSF", sf), ("RotAccSF", ""), ("Angle", "0"));
                    foreach (var k in new[] { "ModalCase", "ModalCombo", "RigidResp", "f1", "f2", "RigidCombo", "td", "DirCombo", "AbsSF", "EccenRatio", "OverStory", "OverDiaph", "OverEccen", "DesignType", "UserDesType", "Notes" }) r[k] = "";
                    if (first)
                    {
                        r["ModalCase"] = Token(c.Lines, "MODALCASE") ?? ""; r["ModalCombo"] = AnalysisDefs.ReadCase(c).ModalCombo; r["RigidResp"] = "No"; r["DirCombo"] = AnalysisDefs.ReadCase(c).DirCombo;
                        r["EccenRatio"] = Token(c.Lines, "ECCENRATIOTYPICAL") is { } e && E2kText.TryNumber(e, out var ecc) ? N(ecc) : "0";
                        r["DesignType"] = "Program Determined";
                    }
                    first = false;
                    add("Load Case Definitions - Response Spectrum", r);
                }
                if (Token(c.Lines, "CONSTDAMP") is { } cd && E2kText.TryNumber(cd, out var damp))
                {
                    var r = Row(c.Name, ("ConsMaxFreq", ""), ("MaxFreq", ""), ("DampType", "Constant"), ("ConstDamp", N(damp)));
                    foreach (var k in new[] { "IntBy", "IntTimeVal", "IntDamping", "ProBy", "MassCoeff", "StiffCoeff", "ProTimeVal1", "ProDamping1", "ProTimeVal2", "ProDamping2", "Mode4Ratio", "OverMode", "OverDamp" }) r[k] = "";
                    add("Load Case Definitions - Damping - Modal", r);
                }
            }
            else if (type == "Modal - Eigen" && words.IsSubsetOf(["TYPE", "INITCOND", "MAXMODES", "MINMODES", "EIGENSHIFTFREQ", "EIGENCUTOFF", "EIGENTOL"]) && Token(c.Lines, "INITCOND") == "PRESET")
            {
                // LOADCASE "Modal" MAXMODES 12 MINMODES 1 EIGENSHIFTFREQ 0 EIGENCUTOFF 0 EIGENTOL 1E-09 (tables-a, ao-1, ao-2, 2026-12-04).
                string Num(string k) => Token(c.Lines, k) is { } v && E2kText.TryNumber(v, out var x) ? N(x) : "";
                add("Modal Case Definitions - Eigen", Row(c.Name, ("Group", "None"), ("StiffType", "P-Delta"), ("NonlinCase", ""), ("LoadType", ""), ("LoadName", ""), ("TargetRatio", ""), ("StatCorr", ""),
                    ("MaxModes", Num("MAXMODES")), ("MinModes", Num("MINMODES")), ("FreqShift", Num("EIGENSHIFTFREQ")), ("CutoffFreq", Num("EIGENCUTOFF")), ("ConvTol", Num("EIGENTOL")),
                    ("AutoShift", "Yes"), ("DesignType", "Program Determined"), ("UserDesType", ""), ("Notes", "")));
            }
            else if (type == "Modal - Ritz" && words.IsSubsetOf(["TYPE", "INITCOND", "ACCEL", "MAXMODES", "MINMODES"]) && Token(c.Lines, "INITCOND") == "PRESET")
            {
                // A modal case from the preset P-delta stiffness (INITCOND "PRESET"), as both models' are.
                var first = true;
                foreach (var l in c.Lines.Where(l => l.Count == 2 && l[0].Equals("ACCEL", StringComparison.OrdinalIgnoreCase)))
                {
                    var r = Row(c.Name, ("Group", ""), ("StiffType", ""), ("NonlinCase", ""), ("LoadType", "Accel"), ("LoadName", "Accel " + E2kText.Unquote(l[1])), ("MaxCycles", "0"), ("TargetRatio", "99"),
                        ("MaxModes", ""), ("MinModes", ""), ("DesignType", ""), ("UserDesType", ""), ("Notes", ""));
                    if (first)
                    {
                        r["Group"] = "None"; r["StiffType"] = "P-Delta"; r["DesignType"] = "Program Determined";
                        r["MaxModes"] = Token(c.Lines, "MAXMODES") ?? ""; r["MinModes"] = Token(c.Lines, "MINMODES") ?? "";
                    }
                    first = false;
                    add("Modal Case Definitions - Ritz", r);
                }
            }
            else if (type == "Nonlinear Static Staged Construction" && words.IsSubsetOf(["TYPE", "INITCOND", "MASSSOURCE", "STAGE", "DURATION", "PROVIDEOUTPUT", "USERCOMMENT", "OPERATION", "OBJECTTYPE", "OBJECTNAME", "AGE",
                         "LOADTYPE", "LOADNAME", "SF", "RESULTSSAVEDSTAGED", "SOLUTIONSCHEME", "MAXTOTALSTEPS", "MAXNULLSTEPS", "MAXEVENTSPERSTEP"])
                     && Token(c.Lines, "INITCOND") is { } init && (init == "NONE" || m.LoadCases.Any(x => x.Name == init)) && StagedResults(Token(c.Lines, "RESULTSSAVEDSTAGED")) is { } results && StagedScheme(Token(c.Lines, "SOLUTIONSCHEME")) is { } scheme)
            {
                var stages = c.Lines.Where(l => l.Count >= 2 && l[0].Equals("STAGE", StringComparison.OrdinalIgnoreCase)).Select(l => E2kText.Unquote(l[1])).Distinct().ToList();
                var first = true;
                var fields = new[] { "MassSource", "InitialCond", "NonlinCase", "Stage", "StageName", "Duration", "Output", "Comments", "Operation", "ObjectType", "ObjectName", "AgeAtAdd", "ItemType", "ItemName", "LoadSF",
                    "TransAccSF", "RotAccSF", "GeoNonlin", "ResultsType", "MinInstant", "MinTimeDep", "SolScheme", "MaxTotal", "MaxNull", "EventTol", "MaxEvents", "MaxCSIters", "MaxNRIters", "IterTol",
                    "LineSearch", "MaxSearches", "SearchTol", "SearchFact", "StopAnalysis", "MinEvStepSz", "MaxNullEvStp", "UseCorrStep", "MatTimeDep", "CrackedOpt", "CrackAge", "optConvChkType",
                    "DisplTol", "MaxIter", "DesignType", "UserDesType", "Notes" };
                for (var s = 0; s < stages.Count; s++)
                {
                    var newStage = true;
                    foreach (var l in c.Lines.Where(l => l.Count >= 2 && l[0].Equals("STAGE", StringComparison.OrdinalIgnoreCase) && E2kText.Unquote(l[1]) == stages[s] && Token([l], "OPERATION") is not null))
                    {
                        var r = new Dictionary<string, string> { ["Name"] = c.Name };
                        foreach (var k in fields) r[k] = "";
                        r["Stage"] = (s + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                        var op = Token([l], "OPERATION")!;
                        r["Operation"] = op; r["ObjectType"] = Token([l], "OBJECTTYPE") ?? ""; r["ObjectName"] = Token([l], "OBJECTNAME") ?? "";
                        if (op == "Add Structure") r["AgeAtAdd"] = Token([l], "AGE") is { } age && E2kText.TryNumber(age, out var a) ? N(a) : "";
                        else if (op == "Load Objects") { r["ItemType"] = Token([l], "LOADTYPE") ?? ""; r["ItemName"] = Token([l], "LOADNAME") ?? ""; r["LoadSF"] = Token([l], "SF") is { } sf && E2kText.TryNumber(sf, out var f) ? N(f) : ""; }
                        else continue;
                        if (newStage)
                        {
                            r["StageName"] = stages[s];
                            var head = c.Lines.FirstOrDefault(x => Token([x], "STAGE") == stages[s] && Token([x], "OPERATION") is null);
                            r["Duration"] = head is not null && Token([head], "DURATION") is { } dur && E2kText.TryNumber(dur, out var days) ? N(days) : "0";
                            r["Comments"] = head is not null ? Token([head], "USERCOMMENT") ?? "" : "";
                            r["Output"] = c.Lines.Any(x => Token([x], "STAGE") == stages[s] && Yes(Token([x], "PROVIDEOUTPUT"))) ? "Yes" : "No";
                        }
                        if (first)
                        {
                            r["MassSource"] = Token(c.Lines, "MASSSOURCE") ?? ""; r["GeoNonlin"] = "None"; r["ResultsType"] = results;
                            // From unstressed (INITCOND "NONE") or from the end of a nonlinear case (tables-b b5: INITCOND "NLS1"
                            // shows Initial Condition "Nonlinear Case", Nonlinear Case NLS1).
                            (r["InitialCond"], r["NonlinCase"]) = init == "NONE" ? ("Unstressed", "") : ("Nonlinear Case", init);
                            r["SolScheme"] = scheme; r["MaxTotal"] = Token(c.Lines, "MAXTOTALSTEPS") ?? ""; r["MaxNull"] = Token(c.Lines, "MAXNULLSTEPS") ?? ""; r["EventTol"] = "0.01";
                            r["MaxEvents"] = Token(c.Lines, "MAXEVENTSPERSTEP") ?? ""; r["MaxCSIters"] = "10"; r["MaxNRIters"] = "40"; r["IterTol"] = "0.0001"; r["MatTimeDep"] = "No"; r["DesignType"] = "Program Determined";
                        }
                        newStage = first = false;
                        add("Load Case Definitions - Nonlinear Staged Construction", r);
                    }
                }
            }
        }

        // ---- links: every direction fixed (the only form both models show) ----
        foreach (var (name, lines) in Raw(m, "LINK PROPERTIES").Where(w => w.Count >= 2 && w[0] == "LINKPROP").GroupBy(w => E2kText.Unquote(w[1])).Select(g => (g.Key, g.ToList())))
        {
            var type = lines.Select(l => Pairs(l)).FirstOrDefault(d => d.ContainsKey("TYPE"))?["TYPE"];
            var dofs = lines.Select(l => Pairs(l)).Where(d => d.ContainsKey("DOF")).ToList();
            if (type == "LINEAR" && dofs.Count is >= 1 and <= 6 && dofs.All(d => d.Count == 1))
            {
                // Active directions with a stiffness each (Ahmed's run copy: Link1, DOF U1, U1STIFF 1; ETABS 23.2 shows U1
                // Active with damping 0 and the rest Inactive, 2026-12-05).
                // Each direction has its own DOF line, so DOF comes once per line: the last one stands (the save crashed on
                // "same key: DOF" for a link with two directions, every-button test 2026-12-05).
                var given = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in lines.Select(l => Pairs(l)).SelectMany(d => d)) given[kv.Key] = kv.Value;
                var active = dofs.Select(d => d["DOF"]).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var dofNames = new[] { "U1", "U2", "U3", "R1", "R2", "R3" };
                if (given.Keys.Any(k => k is not ("TYPE" or "DOF") && !dofNames.Any(n => k.Equals(n + "STIFF", StringComparison.OrdinalIgnoreCase) || k.Equals(n + "DAMP", StringComparison.OrdinalIgnoreCase)))) continue;
                var r = new Dictionary<string, string> { ["Name"] = name };
                for (var k = 0; k < 6; k++) r[dofNames[k] + "Status"] = active.Contains(dofNames[k]) ? "Active" : "Inactive";
                for (var j = 1; j <= 6; j++)
                    for (var i = 1; i <= j; i++)
                    {
                        var key = i == j ? "U" + i : "U" + i + "U" + j;
                        var on = i == j && active.Contains(dofNames[i - 1]);
                        r["Stiff" + key] = on ? Val(given, dofNames[i - 1] + "STIFF", "0") : "";
                        r["Damp" + key] = on ? Val(given, dofNames[i - 1] + "DAMP", "0") : "";
                    }
                r["DJ2"] = ""; r["DJ3"] = "";
                foreach (var (k, v) in new Dictionary<string, string> { ["Mass"] = "0", ["Weight"] = "0", ["RotInert1"] = "0", ["RotInert2"] = "0", ["RotInert3"] = "0", ["DefLength"] = "1", ["DefArea"] = "1",
                    ["PDM2I"] = "0", ["PDM2J"] = "0", ["PDM3I"] = "0", ["PDM3J"] = "0", ["StiffLOpt"] = "", ["StiffDOpt"] = "", ["StiffDFact"] = "1", ["Notes"] = "" }) r[k] = v;
                add("Link Property Definitions - Linear", r);
                continue;
            }
            if (lines.Count != 7 || dofs.Count != 6 || dofs.Any(d => d.Count != 2 || !Yes(d.GetValueOrDefault("FIXED")))) continue;
            var common = new Dictionary<string, string> { ["Mass"] = "0", ["Weight"] = "0", ["RotInert1"] = "0", ["RotInert2"] = "0", ["RotInert3"] = "0", ["DefLength"] = "1", ["DefArea"] = "1",
                ["PDM2I"] = "0", ["PDM2J"] = "0", ["PDM3I"] = "0", ["PDM3J"] = "0", ["StiffLOpt"] = "", ["StiffDOpt"] = "", ["StiffDFact"] = "1", ["Notes"] = "" };
            if (type == "GAP")
                for (var i = 0; i < 6; i++)
                {
                    var r = new Dictionary<string, string> { ["Name"] = name, ["Direction"] = dofs[i]["DOF"], ["Fixed"] = "Yes" };
                    foreach (var k in new[] { "TransKE", "TransCE", "TransK", "TransOpen", "DJ", "RotKE", "RotCE", "RotK", "RotOpen" }) r[k] = "";
                    foreach (var (k, v) in common) r[k] = i == 0 ? v : "";
                    add("Link Property Definitions - Gap", r);
                }
            else if (type == "LINEAR")
            {
                var r = new Dictionary<string, string> { ["Name"] = name };
                foreach (var d in new[] { "U1", "U2", "U3", "R1", "R2", "R3" }) r[d + "Status"] = "Fixed";
                for (var j = 1; j <= 6; j++)
                    for (var i = 1; i <= j; i++)
                    {
                        string Dof(int k) => "U" + k;
                        r["Stiff" + (i == j ? Dof(i) : Dof(i) + Dof(j))] = "";
                        r["Damp" + (i == j ? Dof(i) : Dof(i) + Dof(j))] = "";
                    }
                r["DJ2"] = ""; r["DJ3"] = "";
                foreach (var (k, v) in common) r[k] = v;
                add("Link Property Definitions - Linear", r);
            }
        }

        // ---- panel zones from the column ----
        foreach (var (name, d) in ByName(Raw(m, "PANEL ZONE PROPERTIES"), "PANELZONE"))
            if (d.GetValueOrDefault("PZTYPE") == "From Column" && d.Count == 4 && d.TryGetValue("PZACTIVEDIRECTIONS", out var dir) && d.TryGetValue("PZENDOFFSETSRIGID", out var rigid))
            {
                var r = new Dictionary<string, string> { ["Name"] = name, ["Source"] = "Column", ["ActiveDir"] = dir, ["OffsetRigid"] = YesNo(rigid), ["DblPlThick"] = Val(d, "PZDOUBLER") };
                foreach (var k in new[] { "AxLoadRatio", "SpringMajor", "SpringMinor", "LinkProp", "Connect", "AxisSource", "AxialDir", "Axis2Angle" }) r[k] = "";
                r["AcceptType"] = "None";
                foreach (var k in new[] { "UserAccType", "UserIOMomMa", "UserLSMomMa", "UserCPMomMa", "UserIOMomMi", "UserLSMomMi", "UserCPMomMi", "UserIORotMa", "UserLSRotMa", "UserCPRotMa", "UserIORotMi", "UserLSRotMi", "UserCPRotMi", "Notes" }) r[k] = "";
                add("Panel Zone Property Definitions", r);
            }
    }

    /// <summary>
    /// The objects' own tables: connectivity, and the assignments every frame, area and joint has, as ETABS 23.2's
    /// tables of Model-C and Model-A hold them (live-bridge/program-tables, 2026-12-04). A value is given only in the
    /// forms those tables show; an object whose .e2k line holds a word whose table form has not been seen gets no row
    /// in that table, so the program keeps its own.
    /// </summary>
    private static void Objects(StructuralModel m, Names names, Action<string, Dictionary<string, string>> add)
    {
        string? Pt(string point, int story) => story >= 0 && story < m.Stories.Count && names.Points.TryGetValue((point, m.Stories[story].Name), out var u) ? u : null;
        var lines = m.Lines.GroupBy(l => l.Label).ToDictionary(g => g.Key, g => g.First());
        var areas = m.Areas.GroupBy(a => a.Label).ToDictionary(g => g.Key, g => g.First());
        var nullAreas = NullAreas(m);
        var checkedColumns = ByName(Raw(m, "CONCRETE SECTIONS"), "CONCRETESECTION")
            .Where(x => x.Item2.GetValueOrDefault("TYPE") == "Column" && x.Item2.GetValueOrDefault("DESIGNCHECK") == "CHECK").Select(x => x.Item1).ToHashSet(StringComparer.Ordinal);

        // ---- joints: every point at every story the model uses it on ----
        var used = new HashSet<(string, int)>();
        foreach (var a in m.PointAssigns) used.Add((a.Point, m.StoryIndex(a.Story)));
        foreach (var a in m.LineAssigns)
            if (lines.TryGetValue(a.Label, out var line) && m.StoryIndex(a.Story) is var s and >= 0)
            { used.Add((line.PointI, s - line.BelowI)); used.Add((line.PointJ, s - line.BelowJ)); }
        foreach (var a in m.AreaAssigns)
        {
            var s = m.StoryIndex(a.Story);
            if (s < 0) continue;
            if (areas.TryGetValue(a.Label, out var area))
                for (var i = 0; i < area.PointNames.Count; i++) used.Add((area.PointNames[i], s - (i < area.StoriesBelow.Count ? area.StoriesBelow[i] : 0)));
            else if (nullAreas.TryGetValue(a.Label, out var na))
                for (var i = 0; i < na.Points.Count; i++) used.Add((na.Points[i], s - (i < na.Below.Count ? na.Below[i] : 0)));
        }
        var points = m.Points.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
        var ownDiaphragm = m.PointAssigns.Any(a => !string.IsNullOrEmpty(a.Diaphragm))
            || m.Diaphragms.Any(d => d.Type.Equals("SEMIRIGID", StringComparison.OrdinalIgnoreCase));
        var done = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (point, s) in used.OrderBy(x => x.Item2).ThenBy(x => x.Item1, StringComparer.Ordinal))
        {
            if (Pt(point, s) is not { } u || !points.TryGetValue(point, out var p) || !done.Add(u)) continue;
            // A joint the .edb places off its point label (Model-A's 2206, 0.7 mm off label 825 on one story, which ETABS's
            // own .e2k cannot write) takes the .edb's own coordinates.
            var at = names.File?.Joints.TryGetValue((point, m.Stories[s].Name), out var own) == true ? own : Physical.At(m, p, s);
            // A special joint (the Joint record's field 15 is 1: three in Ahmed's run copy, 2026-12-05) shows IsSpecial Yes.
            var special = names.File?.Special?.Contains((point, m.Stories[s].Name)) == true ? "Yes" : "No";
            add("Point Object Connectivity", new() { ["UniqueName"] = u, ["IsAuto"] = "No", ["IsSpecial"] = special, ["X"] = N(at.X), ["Y"] = N(at.Y), ["Z"] = N(at.Z) });
            // A joint takes its diaphragm from the floors it is in. ETABS 23.2 lists every joint so only in a model with a
            // semi-rigid diaphragm (Model-C, Model-A, whose special joints hold one of their own) or a joint with its own; a
            // model with rigid diaphragms only has no rows (ao-1, ao-2, tables-a, 2026-12-04).
            if (ownDiaphragm) add("Joint Assignments - Diaphragms", new() { ["UniqueName"] = u, ["Diaphragm"] = "From Shell Object" });
        }
        foreach (var a in m.PointAssigns)
        {
            if (Pt(a.Point, m.StoryIndex(a.Story)) is not { } u) continue;
            if (Token(a.Extra, "INCLUDEINANALYSISMESH") is { } mesh)
                add("Joint Assignments - Floor Meshing Option", new() { ["UniqueName"] = u, ["IncludeInMesh"] = YesNo(mesh) });
            // POINTASSIGN "756" "ROOF-TOC" PANELZONE "PZone2" (big test on Ahmed's run copy, ETABS 23.2, 2026-12-05).
            if (Token(a.Extra, "PANELZONE") is { Length: > 0 } zone)
                add("Joint Assignments - Panel Zone", new() { ["UniqueName"] = u, ["PanelZone"] = zone });
        }

        // ---- frames ----
        foreach (var a in m.LineAssigns)
        {
            if (!names.Frames.TryGetValue((a.Label, a.Story), out var u) || !lines.TryGetValue(a.Label, out var line)) continue;
            var s = m.StoryIndex(a.Story);
            var table = line.Kind switch { LineKind.Column => "Column Object Connectivity", LineKind.Beam => "Beam Object Connectivity", LineKind.Brace => "Brace Object Connectivity", _ => null };
            if (table is not null && Pt(line.PointI, s - line.BelowI) is { } i && Pt(line.PointJ, s - line.BelowJ) is { } j)
                add(table, new() { ["UniqueName"] = u, ["UniquePtI"] = i, ["UniquePtJ"] = j });
            // Insertion point: ETABS 23.2's tables show cardinal points 8 and 10 only, with no offsets.
            var cardinal = Token(a.Extra, "CARDINALPT") ?? "10";
            // A frame with an offset record (OFFSETSYS LOCAL, offsets all 0) shows Local and six zeros (Ahmed's run copy,
            // 426 frames, ETABS 23.2 table dump 2026-12-05).
            var local = Token(a.Extra, "OFFSETSYS") is { } sys && sys.Equals("LOCAL", StringComparison.OrdinalIgnoreCase);
            var z = local ? "0" : "";
            if (cardinal switch { "8" => "8 (Top Center)", "10" => "10 (Centroid)", _ => null } is { } cp)
                add("Frame Assignments - Insertion Point", new() { ["UniqueName"] = u, ["CardinalPt"] = cp, ["Mirror2"] = "No", ["Mirror3"] = "No", ["OffsetCSys"] = local ? "Local" : "",
                    ["XI"] = z, ["YI"] = z, ["ZI"] = z, ["XJ"] = z, ["YJ"] = z, ["ZJ"] = z, ["NoTransform"] = Yes(Token(a.Extra, "TRANSFORMSTIFF")) ? "No" : "Yes" });
            if (Token(a.Extra, "MAXSTASPC") is { } spacing && E2kText.TryNumber(spacing, out var sp))
                add("Frame Assignments - Output Stations", new() { ["UniqueName"] = u, ["StationOpt"] = "Max Spacing", ["MaxSpacing"] = N(sp), ["MinStations"] = "" });
            else if (Token(a.Extra, "MINNUMSTA") is { } count && E2kText.TryNumber(count, out var n))
                add("Frame Assignments - Output Stations", new() { ["UniqueName"] = u, ["StationOpt"] = "Min Stations", ["MaxSpacing"] = "", ["MinStations"] = N(n) });
            if (Yes(Token(a.Extra, "AUTOMESH")) && Yes(Token(a.Extra, "MESHATINTERSECTIONS")))
                add("Frame Assignments - Frame Auto Mesh Options", new() { ["UniqueName"] = u, ["AutoMesh"] = "Yes", ["AtIntJoints"] = "Yes", ["AtIntersect"] = "Yes",
                    ["MinNumber"] = Yes(Token(a.Extra, "MESHMINSEGMENTS")) ? "Yes" : "No", ["NumSegments"] = Yes(Token(a.Extra, "MESHMINSEGMENTS")) ? Token(a.Extra, "MINMESHSEGMENTS") ?? "" : "",
                    ["MaxLength"] = "No", ["SegLength"] = "" });
            // ETABS lists the frames whose option is given and no other (no rows in Model-C and Model-A, 2026-12-05).
            if (AssignTables.InFloorMesh(a) is { } inMesh) add(AssignTables.FrameInMesh, new() { ["UniqueName"] = u, ["MeshOption"] = inMesh ? AssignTables.InMesh : AssignTables.NotInMesh });
            // Releases (RELEASE "M3I M3J"): Yes for each named end, no partial fixity springs.
            if (Token(a.Extra, "RELEASE") is { Length: > 0 } released)
            {
                var ends = released.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
                string[] keys = ["PI", "PJ", "V2I", "V2J", "V3I", "V3J", "TI", "TJ", "M2I", "M2J", "M3I", "M3J"];
                if (ends.IsSubsetOf(keys))
                {
                    var r = new Dictionary<string, string> { ["UniqueName"] = u };
                    foreach (var k in keys) r[k] = ends.Contains(k) ? "Yes" : "No";
                    foreach (var k in keys) r[k + "Spring"] = "";
                    add("Frame Assignments - Releases and Partial Fixity", r);
                }
            }
            if (Token(a.Extra, "PIER") is { Length: > 0 } framePier) add("Frame Assignments - Pier Labels", new() { ["UniqueName"] = u, ["PierLabel"] = framePier });
            switch (Token(a.Extra, "COLSPLICEOVERWRITE"))
            {
                case "None": add("Frame Assignments - Column Splice Overwrites", new() { ["UniqueName"] = u, ["SpliceOpt"] = "No Splice", ["SpliceHt"] = "" }); break;
                case "At Height" when Token(a.Extra, "COLSPLICEHEIGHT") is { } h && E2kText.TryNumber(h, out var height):
                    add("Frame Assignments - Column Splice Overwrites", new() { ["UniqueName"] = u, ["SpliceOpt"] = "User Splice Height", ["SpliceHt"] = N(height) }); break;
            }
            // Rebar ratio for creep: a user ratio on any frame (tables-b b3: beam B1, REBARRATIOUSER 0.0137 shows "User
            // Specified"); otherwise a row "From Design" only for a column whose concrete section's rebar is to be checked.
            // Model-C and Model-A (sections CHECK) list every column; ao-1, ao-2, tables-a and 00-base (sections DESIGN) none.
            if (names.File?.CreepRatios is { } creeps)
            {
                if (creeps.TryGetValue((a.Label, a.Story), out var given))
                    add("Frame Assignments - Rebar Ratio For Creep Analysis", new() { ["UniqueName"] = u, ["RebarOpt"] = given.Length > 0 ? "User Specified" : "From Design", ["UserRatio"] = given });
            }
            else if (Token(a.Extra, "REBARRATIOUSER") is { } creep && E2kText.TryNumber(creep, out var ratio))
                add("Frame Assignments - Rebar Ratio For Creep Analysis", new() { ["UniqueName"] = u, ["RebarOpt"] = "User Specified", ["UserRatio"] = N(ratio) });
            else if (line.Kind == LineKind.Column && a.Section is { } section && checkedColumns.Contains(section))
                add("Frame Assignments - Rebar Ratio For Creep Analysis", new() { ["UniqueName"] = u, ["RebarOpt"] = "From Design", ["UserRatio"] = "" });
            // LINELOAD ... TYPE "OPENSTRUCTWIND" ICETHICKNESS 0.01 CF 1.6: the ice and a user coefficient (big test, 1141).
            var osw = m.LineLoads.FirstOrDefault(l => l.Object == a.Label && l.Story == a.Story && string.Equals(Token([l.Tokens], "TYPE"), "OPENSTRUCTWIND", StringComparison.OrdinalIgnoreCase));
            var ice = osw is not null && Token([osw.Tokens], "ICETHICKNESS") is { } it && E2kText.TryNumber(it, out var iv) ? N(iv) : "0";
            var cf = osw is not null && Token([osw.Tokens], "CF") is { } ct && E2kText.TryNumber(ct, out var cv) ? N(cv) : null;
            add("Frame Loads Assignments - Open Structure Wind Parameters", new() { ["UniqueName"] = u, ["IsLoaded"] = osw is not null && Token([osw.Tokens], "ELMLOADEDBYWIND") == "NO" ? "No" : "Yes", ["IceThick"] = ice, ["CoeffType"] = cf is null ? "Program Calculated" : "User", ["UserCoeff"] = cf ?? "" });
        }

        // ---- joint forces the user gave (POINTLOAD TYPE "FORCE"; Ahmed's run copy holds 938, ETABS 23.2 table dump
        // 2026-12-05). The rows ETABS generates from automatic wind and seismic loads are left to ETABS.
        foreach (var l in m.PointLoads)
        {
            if (Token([l.Tokens], "TYPE")?.ToUpperInvariant() != "FORCE" || Token([l.Tokens], "LC") is not { } lc || Pt(l.Object, m.StoryIndex(l.Story)) is not { } u) continue;
            var r = new Dictionary<string, string> { ["UniqueName"] = u, ["LoadPattern"] = lc };
            foreach (var k in new[] { "FX", "FY", "FZ", "MX", "MY", "MZ" })
                r[k] = Token([l.Tokens], k) is { } v && E2kText.TryNumber(v, out var x) ? N(x) : "0";
            r["XDim"] = "0"; r["YDim"] = "0";
            add("Joint Loads Assignments - Force", r);
        }

        // ---- areas ----
        foreach (var a in m.AreaAssigns)
        {
            if (!names.Areas.TryGetValue((a.Label, a.Story), out var u)) continue;
            var s = m.StoryIndex(a.Story);
            // A local axis angle (ANG; Ahmed's run copy, 588 areas, ETABS 23.2 table dump 2026-12-05).
            if (Token(a.Extra, "ANG") is { } ang && E2kText.TryNumber(ang, out var angle))
                add("Area Assignments - Local Axes", new() { ["UniqueName"] = u, ["Angle"] = N(angle) });
            // Corners as the .e2k lists them, four a row; the rows after the first repeat the unique name.
            List<string?> corners;
            string table;
            if (areas.TryGetValue(a.Label, out var area))
            {
                corners = area.PointNames.Select((p, i) => Pt(p, s - (i < area.StoriesBelow.Count ? area.StoriesBelow[i] : 0))).ToList();
                table = area.Kind == AreaKind.Wall ? "Wall Object Connectivity" : area.Kind == AreaKind.Floor ? "Floor Object Connectivity" : "";
            }
            else if (nullAreas.TryGetValue(a.Label, out var na))
            {
                corners = na.Points.Select((p, i) => Pt(p, s - (i < na.Below.Count ? na.Below[i] : 0))).ToList();
                table = "Null Area Object Connectivity";
            }
            else continue;
            if (table.Length > 0 && corners.All(c => c is not null))
                for (var k = 0; k < corners.Count; k += 4)
                {
                    var r = new Dictionary<string, string> { ["UniqueName"] = u };
                    for (var c = 0; c < 4; c++) r["UniquePt" + (c + 1)] = k + c < corners.Count ? corners[k + c]! : "";
                    add(table, r);
                }
            // An opening sits in the middle, as ETABS 23.2 lists all of Model-C's 68 and Model-A's 51.
            if (table == "Null Area Object Connectivity" && Token(a.Extra, "OPENING") is { } o && Yes(o) && a.Extra.Sum(x => x.Count) == 2)
                add("Area Assignments - Insertion Point", new() { ["UniqueName"] = u, ["CardinalPt"] = "Middle", ["CoordSys"] = "", ["PointNumber"] = "", ["Offset1"] = "", ["Offset2"] = "", ["Offset3"] = "", ["Transform"] = "No" });
            if (table == "Null Area Object Connectivity" || a.Section is not { Length: > 0 }) continue;
            var wall = table.StartsWith("Wall", StringComparison.Ordinal);
            var restraints = Token(a.Extra, "ADDRESTRAINT") is { } ar ? YesNo(ar) : null;
            add("Area Assignments - Auto Edge Constraints", new() { ["UniqueName"] = u, ["Constraint"] = "Yes" });
            if (Token(a.Extra, "CARDINALPOINT") is { } cardinal && cardinal.ToUpperInvariant() switch { "TOP" => "Top", "MIDDLE" => "Middle", _ => null } is { } cp
                && Token(a.Extra, "TRANSFORMSTIFFNESSFOROFFSETS") is { } transform)
                add("Area Assignments - Insertion Point", new() { ["UniqueName"] = u, ["CardinalPt"] = cp, ["CoordSys"] = "", ["PointNumber"] = "", ["Offset1"] = "", ["Offset2"] = "", ["Offset3"] = "", ["Transform"] = YesNo(transform) });
            if (wall)
            {
                // OBJMESHTYPE "AUTOMESH" MESHVERT 3 MESHHORIZ 2 is "Mesh Nv x Nh" (wall 240 of the big test, ETABS 23.2).
                var (nv, nh) = (Token(a.Extra, "MESHVERT"), Token(a.Extra, "MESHHORIZ"));
                if (restraints is not null && nv is not null && nh is not null)
                    add("Area Assignments - Wall Auto Mesh Options", new() { ["UniqueName"] = u, ["MeshOption"] = "Mesh Nv x Nh", ["Nv"] = nv, ["Nh"] = nh, ["Restraints"] = restraints });
                else if (restraints is not null && Token(a.Extra, "OBJMESHTYPE")?.ToUpperInvariant() switch { "AUTOMESH" => "Auto Rectangular", "DEFAULT" => "Default", _ => null } is { } mesh)
                    add("Area Assignments - Wall Auto Mesh Options", new() { ["UniqueName"] = u, ["MeshOption"] = mesh, ["Nv"] = "", ["Nh"] = "", ["Restraints"] = restraints });
                // REBARRATIOUSER 0.004 on the wall's line is a user ratio (wall 240 of the big test, ETABS 23.2's .e2k).
                if (Token(a.Extra, "REBARRATIOUSER") is { } wr && E2kText.TryNumber(wr, out var wallRatio))
                    add("Area Assignments - Wall Rebar Ratio for Creep Analysis", new() { ["UniqueName"] = u, ["RebarOption"] = "User Ratio", ["UserRatio"] = N(wallRatio) });
                else add("Area Assignments - Wall Rebar Ratio for Creep Analysis", new() { ["UniqueName"] = u, ["RebarOption"] = "Default", ["UserRatio"] = "" });
            }
            else if (restraints is not null && Token(a.Extra, "OBJMESHTYPE") is null or "DEFAULT")
                add("Area Assignments - Floor Auto Mesh Options", new() { ["UniqueName"] = u, ["MeshOption"] = "Default", ["N1"] = "", ["N2"] = "", ["AtBeams"] = "", ["AtWalls"] = "",
                    ["AtGrids"] = "", ["Submesh"] = "", ["SubmeshSize"] = "", ["Restraints"] = restraints });
            // A floor meshed N1 by N2 (tables-b b1/b2: OBJMESHTYPE "MESHN1XN2" MESHFLOORN1 4 MESHFLOORN2 3, ETABS "Mesh N1 x N2").
            else if (restraints is not null && Token(a.Extra, "OBJMESHTYPE") == "MESHN1XN2" && Token(a.Extra, "MESHFLOORN1") is { } n1 && Token(a.Extra, "MESHFLOORN2") is { } n2
                     && E2kText.TryNumber(n1, out var mesh1) && E2kText.TryNumber(n2, out var mesh2))
                add("Area Assignments - Floor Auto Mesh Options", new() { ["UniqueName"] = u, ["MeshOption"] = "Mesh N1 x N2", ["N1"] = N(mesh1), ["N2"] = N(mesh2), ["AtBeams"] = "", ["AtWalls"] = "",
                    ["AtGrids"] = "", ["Submesh"] = "", ["SubmeshSize"] = "", ["Restraints"] = restraints });
            // A floor meshed by cookie cut at beams and walls with a submesh size, as the analysis-options capture's ao-1 holds it
            // (ETABS 23.2, 2026-12-04): OBJMESHTYPE "AUTOMESH" MESHAT "BEAMS" MESHAT "WALLS" MAXMESHSIZE 370.
            else if (restraints is not null && Token(a.Extra, "OBJMESHTYPE") == "AUTOMESH" && Token(a.Extra, "MAXMESHSIZE") is { } size && E2kText.TryNumber(size, out var submesh))
            {
                var at = a.Extra.SelectMany(x => x.Select((w, i) => (w, i, x))).Where(z => z.w.Equals("MESHAT", StringComparison.OrdinalIgnoreCase) && z.i + 1 < z.x.Count)
                    .Select(z => E2kText.Unquote(z.x[z.i + 1]).ToUpperInvariant()).ToHashSet();
                if (at.IsSubsetOf(["BEAMS", "WALLS", "GRIDS"]))
                    add("Area Assignments - Floor Auto Mesh Options", new() { ["UniqueName"] = u, ["MeshOption"] = "Auto Cookie Cut", ["N1"] = "", ["N2"] = "", ["AtBeams"] = at.Contains("BEAMS") ? "Yes" : "No",
                        ["AtWalls"] = at.Contains("WALLS") ? "Yes" : "No", ["AtGrids"] = at.Contains("GRIDS") ? "Yes" : "No", ["Submesh"] = "Yes", ["SubmeshSize"] = N(submesh), ["Restraints"] = restraints });
            }
        }

        // ---- groups: the objects in them ----
        foreach (var x in m.Passthrough.Where(x => x.Heading.Equals("GROUPS", StringComparison.OrdinalIgnoreCase)).SelectMany(x => x.Lines))
        {
            var w = E2kText.Tokenize(x);
            if (w.Count < 5 || w[0] != "GROUP") continue;
            var (label, story) = (E2kText.Unquote(w[3]), E2kText.Unquote(w[4]));
            // Points and areas are group members too (Ahmed's run copy: 901 points and 568 areas beside 885 lines, 2026-12-05).
            var (type, u) = w[2].ToUpperInvariant() switch
            {
                "LINE" => ("Line", names.Frames.GetValueOrDefault((label, story))),
                "AREA" => ("Area", names.Areas.GetValueOrDefault((label, story))),
                "POINT" => ("Point", m.StoryIndex(story) is var si && si >= 0 ? Pt(label, si) : null),
                _ => ("", null),
            };
            if (u is not null) add("Group Assignments", new() { ["GroupName"] = E2kText.Unquote(w[1]), ["ObjectType"] = type, ["UniqueName"] = u });
        }
    }

    private static bool Yes(string? v) => string.Equals(v, "Yes", StringComparison.OrdinalIgnoreCase);
    private static string YesNo(string v) => Yes(v) ? "Yes" : "No";

    /// <summary>
    /// The .e2k writes numbers to fewer digits than the program holds (an angle of 262.02395701291 is "262.02396"), so a
    /// value read from it differs from the open model's in the last digits although nothing was changed. Such a value
    /// is given back exactly as the open model holds it, so the save neither writes nor rounds it. A change bigger than
    /// the .e2k's own rounding (1 part in 10 million) is kept as the Engine has it.
    /// </summary>
    private static void KeepExact(Dictionary<string, List<Dictionary<string, string>>> t, IReadOnlyDictionary<string, List<Dictionary<string, string>>> open)
    {
        foreach (var (table, rows) in t)
        {
            var theirs = open.FirstOrDefault(kv => kv.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value;
            if (theirs is null || rows.Count == 0) continue;
            var id = rows[0].ContainsKey("UniqueName") ? "UniqueName" : rows[0].ContainsKey("Name") ? "Name" : "Material";
            string Id(Dictionary<string, string> r) => r.GetValueOrDefault(id, "") + "|" + r.GetValueOrDefault("LoadPattern", "") + "|" + r.GetValueOrDefault("LoadName", "");
            var byId = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in theirs) byId.TryAdd(Id(r), r);
            foreach (var r in rows)
            {
                if (!byId.TryGetValue(Id(r), out var o)) continue;
                foreach (var key in r.Keys.ToList())
                    if (o.TryGetValue(key, out var v) && E2kText.TryNumber(v, out var exact) && E2kText.TryNumber(r[key], out var ours)
                        && Math.Abs(exact - ours) <= 1e-7 * Math.Max(Math.Abs(exact), Math.Abs(ours)))
                        r[key] = v;
            }
        }
    }

    /// <summary>A uniform temperature change, TYPE "TEMP" LC "TEMP" T 20, as ETABS 23.2 writes it (Model-C, Model-A). A
    /// line with more than that (a gradient) is not given, as its table form has not been seen.</summary>
    private static (string Pattern, double T)? Temperature(ObjectLoad l)
    {
        if (!string.Equals(Token([l.Tokens], "TYPE"), "TEMP", StringComparison.OrdinalIgnoreCase)) return null;
        var words = l.Tokens.Where((x, i) => i % 2 == 0).Select(x => x.ToUpperInvariant()).ToHashSet();
        if (!words.SetEquals(["TYPE", "LC", "T"])) return null;
        return Token([l.Tokens], "LC") is { } p && Token([l.Tokens], "T") is { } t && E2kText.TryNumber(t, out var v) ? (p, v) : null;
    }

    private static bool Has(Names names, string table, string unique) =>
        names.Open?.FirstOrDefault(kv => kv.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value?.Exists(r => r.GetValueOrDefault("UniqueName") == unique) == true;

    // The .e2k's load direction as ETABS's tables name it.
    /// <summary>The table and its abscissa field of a user function of a kind other than a time history, when the
    /// function's line holds only the words seen for it (tables-a, 2026-12-04).</summary>
    private static (string Table, string X)? UserTable(Dictionary<string, string> d) => d.GetValueOrDefault("FUNCTYPE") switch
    {
        "SPECTRUM" when d.GetValueOrDefault("SPECTYPE") == "USER" && d.Keys.All(k => k is "FUNCTYPE" or "SPECTYPE" or "DAMPRATIO" or "TIMEVAL") => ("Functions - Response Spectrum - User Defined", "Period"),
        "POWERSPECDENSITY" when d.GetValueOrDefault("PSDTYPE") == "USER" && d.GetValueOrDefault("FREQUNIT") == "HZ" && d.Keys.All(k => k is "FUNCTYPE" or "PSDTYPE" or "FREQUNIT" or "TIMEVAL") => ("Functions - Power Spectral Density - User Defined", "Frequency"),
        "STEADYSTATE" when d.GetValueOrDefault("SSTYPE") == "USER" && d.GetValueOrDefault("FREQUNIT") == "HZ" && d.Keys.All(k => k is "FUNCTYPE" or "SSTYPE" or "FREQUNIT" or "TIMEVAL") => ("Functions - Steady State - User Defined", "Frequency"),
        _ => null,
    };

    /// <summary>A staged case's results saved and solution scheme in its table's words (tables-a-SC-A/B/C, 2026-12-04);
    /// null for one no capture has shown.</summary>
    private static string? StagedResults(string? word) => word switch { "FinalStageEnd" => "End Final Stage", "EachStageEnd" => "End Each Stage", "StartAndEndEachStage" => "Start and End Each Stage", _ => null };
    private static string? StagedScheme(string? word) => word switch { "Iterative Events" => "Iterative Events", "Events Only" => "Events Only", _ => null };

    private static string? Direction(string? dir) => dir?.ToUpperInvariant() switch
    {
        "GRAV" => "Gravity", "X" => "X", "Y" => "Y", "Z" => "Z", "1" => "Local-1", "2" => "Local-2", "3" => "Local-3",
        "XPROJ" => "X Projected", "YPROJ" => "Y Projected", "GRAVPROJ" => "Gravity Projected", _ => null,
    };

    private static string? Token(IEnumerable<List<string>> lines, string key)
    {
        foreach (var l in lines)
            for (var i = 0; i + 1 < l.Count; i++)
                if (l[i].Equals(key, StringComparison.OrdinalIgnoreCase)) return E2kText.Unquote(l[i + 1]);
        return null;
    }

    private static double? Num(Dictionary<string, string> r, string key) => r.TryGetValue(key, out var v) && E2kText.TryNumber(v, out var d) ? d : null;

    private static string N(double v) => E2kText.Number(v);

    /// <summary>How many significant digits a number is written with ("1.1603018" 8, "-300" 3, "0" 1).</summary>
    private static int SignificantDigits(string word)
    {
        var mantissa = E2kText.Unquote(word).Split('E', 'e')[0].TrimStart('-', '+').Replace(".", "").TrimStart('0');
        return Math.Max(1, mantissa.Length);
    }
}
