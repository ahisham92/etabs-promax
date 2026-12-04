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
        // corners and no GUID (A36-Part4's floor 117 has 42 corners over 11 rows), so the rows of a name are joined first.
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

        // ---- slab and wall sections of a plain thickness, with their modifiers (ETABS 23.2's tables of A36-Part4 and
        // P0155 hold "Shell-Thin" and the slab types "Slab" and "Drop"; another modelling or slab type is not given, as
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

        // ---- load patterns ----
        foreach (var p in m.LoadPatterns)
            Add("Load Pattern Definitions", new() { ["Name"] = p.Name, ["Type"] = p.Type, ["SelfWtMult"] = N(p.SelfWeight) });

        // ---- load combinations: a row for each case or combination in it, the combination's type on the first, as
        // ETABS 23.2's "Load Combination Definitions" holds them (A36-Part4, P0155) ----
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
        // Source Definition" holds them (A36-Part4) ----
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
        foreach (var a in m.AreaAssigns)
        {
            if (!names.Areas.TryGetValue((a.Label, a.Story), out var u)) continue;
            // An opening has no section: ETABS 23.2 lists it as "None" (P0155's 51 openings, A36-Part4's 68).
            var opening = Token(a.Extra, "OPENING") is { } o && o.Equals("Yes", StringComparison.OrdinalIgnoreCase);
            if (a.Section is { Length: > 0 } section) Add("Area Assignments - Section Properties", new() { ["UniqueName"] = u, ["SectProp"] = section });
            else if (opening) Add("Area Assignments - Section Properties", new() { ["UniqueName"] = u, ["SectProp"] = "None" });
            // Every floor has a diaphragm row, "None" when it has none; walls only when they have one. An opening has one
            // too, but its diaphragm is not in the .e2k (OPENING "Yes" and nothing else), so its row is not given.
            if (a.Diaphragm is { Length: > 0 } diaphragm) Add("Area Assignments - Diaphragms", new() { ["UniqueName"] = u, ["Diaphragm"] = diaphragm });
            else if (!opening && floors.Contains(a.Label)) Add("Area Assignments - Diaphragms", new() { ["UniqueName"] = u, ["Diaphragm"] = "None" });
            if (Token(a.Extra, "PIER") is { Length: > 0 } pier) Add("Area Assignments - Pier Labels", new() { ["UniqueName"] = u, ["PierName"] = pier });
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
            if (type != "UNIFF") continue;
            if (Token([l.Tokens], "LC") is not { } pattern || Token([l.Tokens], "FVAL") is not { } value || !E2kText.TryNumber(value, out var load)) continue;
            if (Direction(Token([l.Tokens], "DIR")) is not { } dir) continue;
            Add("Area Load Assignments - Uniform", new() { ["UniqueName"] = u, ["LoadPattern"] = pattern, ["Dir"] = dir, ["Load"] = N(load) });
        }
        foreach (var l in m.LineLoads)
            if (names.Frames.TryGetValue((l.Object, l.Story), out var u) && Temperature(l) is { } temp)
                Add("Frame Loads Assignments - Temperature", new() { ["UniqueName"] = u, ["LoadPattern"] = temp.Pattern, ["TempType"] = "Temperature", ["Temp"] = N(temp.T) });
        }
        finally { if (names.Open is { } open) KeepExact(t, open); }
        return t;
    }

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

    /// <summary>A uniform temperature change, TYPE "TEMP" LC "TEMP" T 20, as ETABS 23.2 writes it (A36-Part4, P0155). A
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
}
