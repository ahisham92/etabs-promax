using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.CsiTables;

/// <summary>
/// The Engine's design settings as rows of ETABS 23.2's own editable design tables, by table key and field key: design
/// preferences (steel, concrete, composite column, shear wall, slab, shell), the design combinations of each kind,
/// concrete frame and pier design overwrites, slab strip and punching overwrites, strips, and pier and spandrel labels
/// (Ahmed 2026-12-04, step 1: the Engine reads and writes the programs' own models, every table checked).
///
/// Every table key, field key and value word here was learnt by laying ETABS 23.2's own table dump of two real models
/// (Model-C and Model-A, live-bridge/program-tables, 2026-12-04) beside the .e2k ETABS 23.2 exported from the same
/// files, never from memory. A value word not seen in those pairs is not guessed: its field is left out, so the program
/// keeps its own. A design code not seen there gives no rows. Fields the .e2k does not carry (GUIDs, values the program
/// holds as defaults and writes no line for) are left out too.
/// </summary>
public static class EtabsDesignRows
{
    /// <summary>How an .e2k value becomes a table value: a number, text as written, or a word looked up.</summary>
    private enum As { Number, Text, Word }

    private sealed record Field(string Key, As How = As.Number);

    /// <summary>The .e2k's words as ETABS 23.2's tables show them, each seen in the Model-C and Model-A pairs.</summary>
    private static readonly Dictionary<string, string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["YES"] = "Yes", ["NO"] = "No",
        ["EVERYSTEP-ALL"] = "Step-by-Step - All", ["EVERYSTEP"] = "Step-by-Step",
        ["SMF"] = "SMF", ["MOMENT FRAME"] = "Moment Frame",
        ["LRFD"] = "LRFD", ["DIRECT ANALYSIS"] = "Direct Analysis", ["GENERAL 2ND ORDER"] = "General 2nd Order", ["TAU-B FIXED"] = "Tau-b Fixed",
        ["ERW"] = "ERW",
        ["CEN_DEFAULT"] = "CEN Default", ["EQ6.10"] = "Eq. 6.10", ["CLASS_2"] = "Class 2", ["PROGRAMDETERMINED"] = "Program Determined", ["METHOD1"] = "Method 1",
    };

    // ---- design preferences: one row per table, the table named by the section's CODE ----

    private sealed record Preferences(string Heading, string Keyword, string Table, IReadOnlyDictionary<string, IReadOnlyDictionary<string, Field>> ByCode);

    private static Dictionary<string, Field> F(params (string Word, string Key, As How)[] f) =>
        f.ToDictionary(x => x.Word, x => new Field(x.Key, x.How), StringComparer.OrdinalIgnoreCase);

    private static readonly (string, string, As)[] SteelCommonEnd =
    [
        ("CONSIDERDEFLECTION", "CheckDefl", As.Word), ("DLDEFLECTIONLIMIT", "DLRat", As.Number), ("SLDEFLECTIONLIMIT", "SDLAndLLRat", As.Number),
        ("LLDEFLECTIONLIMIT", "LLRat", As.Number), ("TLDEFLECTIONLIMIT", "TotalRat", As.Number), ("TLMCDEFLECTIONLIMIT", "TotalCamber", As.Number),
        ("PATTERNLLF", "PatLLF", As.Number), ("SRLIMIT", "DCLimit", As.Number), ("MAXITERATION", "MaxIter", As.Number),
    ];

    private static readonly (string, string, As)[] Aisc360Members =
    [
        ("PROVISION", "DesProv", As.Word), ("ANALYSISMETHOD", "AnalMethod", As.Word), ("SECONDORDERMETHOD", "SOM", As.Word),
        ("STIFFNESSREDUCTIONMETHOD", "SRedMethod", As.Word),
        ("PHIBAISC05", "PhiBend", As.Number), ("PHICAISC05", "PhiComp", As.Number), ("PHITYAISC05", "PhiTY", As.Number), ("PHITFAISC05", "PhiTF", As.Number),
        ("PHIVAISC05", "PhiShear", As.Number), ("PHIVROLLEDIAISC05", "PhiShSWRI", As.Number), ("PHITORSIONAISC05", "PhiTors", As.Number),
        ("IGNORESEISMICCODE", "SeismicCode", As.Word), ("IGNORESPECIALSEISMICLOAD", "SpSeisLoad", As.Word), ("ISDOUBLERPLATEPLUGWELDED", "PlugWelded", As.Word),
        ("HSSWELDINGTYPE", "WeldingType", As.Word), ("REDUCEHSSTHICKNESS", "RHSSSThick", As.Word),
    ];

    private static readonly Preferences[] PreferenceTables =
    [
        new("STEEL DESIGN PREFERENCES", "STEELPREFERENCE", "Steel Frame Design Preferences - ", new Dictionary<string, IReadOnlyDictionary<string, Field>>(StringComparer.OrdinalIgnoreCase)
        {
            ["AISC 360-10"] = F([("THDESIGN", "MultiMethod", As.Word), ("FRAMETYPE", "FrameType", As.Word), ("SDC", "SDC", As.Text),
                ("IMPORTANCEFACTOR", "ImpFactor", As.Number), ("SYSTEMRHO", "Rho", As.Number), ("SYSTEMSDS", "Sds", As.Number), ("SYSTEMR", "R", As.Number),
                ("OMEGA0", "Omega0", As.Number), ("SYSTEMCD", "Cd", As.Number), .. Aisc360Members, ("AANOTIONALTOLATERALCOMBOS", "AddNotional", As.Word),
                ("BETA", "Beta", As.Number), ("BETAOMEGA", "BetaOmega", As.Number), .. SteelCommonEnd]),
            ["AISC LRFD 93"] = F([("THDESIGN", "MultiMethod", As.Word), ("FRAMETYPE", "FrameType", As.Word),
                ("PHIBLRFD", "PhiBend", As.Number), ("PHICLRFD", "PhiComp", As.Number), ("PHITLRFD", "PhiTension", As.Number), ("PHIVLRFD", "PhiShear", As.Number),
                ("PHICANGLELRFD", "PhiCompAng", As.Number), .. SteelCommonEnd]),
        }),
        new("CONCRETE DESIGN PREFERENCES", "CONCRETEPREFERENCE", "Concrete Frame Design Preferences - ", new Dictionary<string, IReadOnlyDictionary<string, Field>>(StringComparer.OrdinalIgnoreCase)
        {
            ["ACI 318-14"] = F([("THDESIGN", "MultiMethod", As.Word), ("NUMINTERCURVES", "NumCurves", As.Number), ("NUMINTERPOINTS", "NumPoints", As.Number),
                ("CONSIDERMINECCENTRICITY", "MinEcc", As.Word), ("DESIGNFORBCCR", "Design4BCCR", As.Word), ("IGNOREBENEFICIALPUINBEAMDESIGN", "IgnorePu", As.Word),
                ("SDC", "SDC", As.Text), ("OMEGA0", "Omega0", As.Number), ("RHO", "Rho", As.Number), ("SDS", "Sds", As.Number), ("CONSIDERICC_ESR2017", "ConsiderICCESR2017", As.Word),
                ("PHITENSIONCTRL", "PhiTen", As.Number), ("PHICOMPRESSIONCTRLTIED", "PhiCompTied", As.Number), ("PHICOMPRESSIONCTRLSPIRAL", "PhiCompSpir", As.Number),
                ("PHISHEARTORSION", "PhiShrTor", As.Number), ("PHISHEARSEISMIC", "PhiShrSeis", As.Number), ("PHISHEARJOINT", "PhiShrJnt", As.Number),
                ("PATTERNLLF", "PatLLF", As.Number), ("UFLIMIT", "DCLimit", As.Number)]),
            ["BS 8110-97"] = F([("THDESIGN", "MultiMethod", As.Word), ("NUMINTERCURVES", "NumCurves", As.Number), ("NUMINTERPOINTS", "NumPoints", As.Number),
                ("CONSIDERMINECCENTRICITY", "MinEcc", As.Word), ("IGNOREBENEFICIALPUINBEAMDESIGN", "IgnorePu", As.Word),
                ("GAMMASBRITISH", "GammaS", As.Number), ("GAMMACBRITISH", "GammaC", As.Number), ("GAMMAMBRITISH", "GammaM", As.Number),
                ("PATTERNLLF", "PatLLF", As.Number), ("UFLIMIT", "DCLimit", As.Number)]),
        }),
        new("COMPOSITE COLUMN DESIGN PREFERENCES", "COMPOSITECOLUMNPREFERENCE", "Composite Column Design Preferences - ", new Dictionary<string, IReadOnlyDictionary<string, Field>>(StringComparer.OrdinalIgnoreCase)
        {
            ["AISC 360-10"] = F([("THDESIGN", "MultiMethod", As.Word), .. Aisc360Members,
                ("PATTERNLLF", "PatLLF", As.Number), ("SRLIMIT", "DCLimit", As.Number), ("MAXITERATION", "MaxIter", As.Number)]),
        }),
        new("WALL DESIGN PREFERENCES", "WALLPREFERENCE", "Shear Wall Design Preferences - ", new Dictionary<string, IReadOnlyDictionary<string, Field>>(StringComparer.OrdinalIgnoreCase)
        {
            ["ACI 318-14"] = F([("THDESIGN", "MultiMethod", As.Word), ("REBARMATERIAL", "RebarMat", As.Text), ("REBARSHEARMATERIAL", "RebarShrMat", As.Text),
                ("RHO", "Rho", As.Number), ("SDS", "Sds", As.Number), ("I", "ImpFactor", As.Number), ("CD", "Cd", As.Number),
                ("PHI-TCTRL", "PhiTen", As.Number), ("PHI-CCTRL", "PhiCompTied", As.Number), ("PHI-SHEAR", "PhiShrTor", As.Number), ("PHI-SHEARSEIS", "PhiShrSeis", As.Number),
                ("PMAXFACTOR", "PMax", As.Number), ("NUMCURVES", "NumCurves", As.Number), ("NUMPOINTS", "NumPoints", As.Number),
                ("PTMAX", "PTMax", As.Number), ("PCMAX", "PCMax", As.Number), ("IPMAX", "IPMax", As.Number), ("IPMIN", "IPMin", As.Number), ("UFLIMIT", "DCLimit", As.Number)]),
            ["BS 8110-97"] = F([("THDESIGN", "MultiMethod", As.Word), ("REBARMATERIAL", "RebarMat", As.Text), ("REBARSHEARMATERIAL", "RebarShrMat", As.Text),
                ("GAMMASBRITISH", "GammaS", As.Number), ("GAMMACBRITISH", "GammaC", As.Number), ("GAMMAMBRITISH", "GammaM", As.Number),
                ("NUMCURVES", "NumCurves", As.Number), ("NUMPOINTS", "NumPoints", As.Number),
                ("PTMAX", "PTMax", As.Number), ("PCMAX", "PCMax", As.Number), ("IPMAX", "IPMax", As.Number), ("IPMIN", "IPMin", As.Number), ("UFLIMIT", "DCLimit", As.Number)]),
        }),
        new("CONCRETE SLAB DESIGN PREFERENCES", "CONCRETESLABPREFERENCE", "Concrete Slab Design Preferences - ", new Dictionary<string, IReadOnlyDictionary<string, Field>>(StringComparer.OrdinalIgnoreCase)
        {
            ["ACI 318-14"] = F([("PHITENACI", "PhiTen", As.Number), ("PHICOMPACI", "PhiComp", As.Number), ("PHISHEARACI", "PhiShear", As.Number),
                ("IGNOREBENEFICIALPUINSLABDESIGN", "IgnorePu", As.Word), ("PATTERNLLF", "PatLLF", As.Number),
                ("COVERTOP", "CoverTop", As.Number), ("COVERBOT", "CoverBot", As.Number), ("BARSIZE", "BarSize", As.Text), ("INNERLAYER", "InnerLayer", As.Word),
                ("PTCGSTOP", "PTCGSTop", As.Number), ("PTCGSBOTEXT", "PTCGSBotExt", As.Number), ("PTCGSBOTINT", "PTCGSBotInt", As.Number),
                ("SLABTYPE", "SlabType", As.Text), ("USERSTRESS", "UserStress", As.Word), ("INITCONCRAT", "InitConcRat", As.Number), ("LLFRACTION", "LLFraction", As.Number)]),
        }),
    ];

    /// <summary>Words of a single field, where they differ from <see cref="Words"/> (each seen in the pairs).</summary>
    private static readonly Dictionary<(string Table, string Key), Dictionary<string, string>> FieldWords = new()
    {
        // CONCRETESLABPREFERENCE INNERLAYER "B" is "Layer B" (Model-C, Model-A).
        [("Concrete Slab Design Preferences - ", "InnerLayer")] = new(StringComparer.OrdinalIgnoreCase) { ["B"] = "Layer B" },
    };

    /// <summary>The model's rows of ETABS 23.2's design tables, by table key; each row by field key. With
    /// <paramref name="names"/> (the open model's unique names, <see cref="EtabsTableRows.UniqueNames"/>) the tables of
    /// objects are given too.</summary>
    public static Dictionary<string, List<Dictionary<string, string>>> Of(StructuralModel m, EtabsTableRows.Names? names = null)
    {
        var t = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        void Add(string table, Dictionary<string, string> row) { if (!t.TryGetValue(table, out var rows)) t[table] = rows = []; rows.Add(row); }

        var pendingPolygon = new Dictionary<(string, string), Dictionary<string, string>>();
        foreach (var p in PreferenceTables)
        {
            var lines = Section(m, p.Heading).Where(w => w.Count > 0 && w[0] == p.Keyword).ToList();
            var code = Value(lines, "CODE");
            if (code is null || !p.ByCode.TryGetValue(code, out var fields)) continue;
            var row = Row(lines, fields, p.Table);
            if (row.Count > 0) Add(p.Table + code, row);
        }
        if (Shell(m) is { } shell) Add(shell.Table, shell.Row);

        // ---- design combinations of each kind: COMBO "ULS01" DESIGN "Concrete" COMBOTYPE "Strength" ----
        foreach (var c in m.Combos)
            foreach (var l in c.Lines)
            {
                if (Value([l], "DESIGN") is not { } kind) continue;
                if (ComboTables.TryGetValue(kind, out var table)) foreach (var type in DesignChoices.UsesIn(l)) Add(table, new() { ["ComboType"] = type, ["ComboName"] = c.Name });
                else if (SteelDesigns.TryGetValue(kind, out var design)) foreach (var type in DesignChoices.UsesIn(l)) Add("Steel Design Load Combination Data", new() { ["DesignType"] = design, ["ComboType"] = type, ["ComboName"] = c.Name });
            }

        // ---- pier and spandrel labels (their GUIDs are not in the .e2k) ----
        foreach (var w in Section(m, "PIER/SPANDREL NAMES"))
            if (w.Count >= 2 && w[0] is "PIERNAME" or "SPANDRELNAME")
                Add(w[0] == "PIERNAME" ? "Pier Label Definitions" : "Spandrel Label Definitions", new() { ["Name"] = E2kText.Unquote(w[1]) });

        // ---- pier sections: PIERSECTION "CORE1" BASEMATERIAL "BR18" ----
        foreach (var w in Section(m, "PIER SECTIONS"))
            if (w.Count >= 2 && w[0] == "PIERSECTION" && Value([w], "BASEMATERIAL") is { } baseMaterial)
                Add("Pier Section Definitions - General Pier", new() { ["Name"] = E2kText.Unquote(w[1]), ["Material"] = baseMaterial });

        // ---- section designer shapes: a polygon a row per corner, its material and order on the first; a single bar a row,
        // its area from the bar's REBARDEFINITION (Model-A's pier section CORE1: 1 polygon, 65 bars) ----
        var barArea = Section(m, "REBAR DEFINITIONS").Where(w => w.Count >= 4 && w[0] == "REBARDEFINITION")
            .GroupBy(w => E2kText.Unquote(w[1])).ToDictionary(g => g.Key, g => Number(g, "AREA"));
        var sdTypes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var w in Section(m, "SECTION DESIGNER SECTIONS"))
        {
            if (w.Count < 3 || w[0] != "SDSECTION") continue;
            var sd = E2kText.Unquote(w[1]);
            if (w[2] == "TYPE") { if (SdTypes.TryGetValue(E2kText.Unquote(w[3]), out var st)) sdTypes[sd] = st; continue; }
            if (w[2] != "SHAPE" || !sdTypes.TryGetValue(sd, out var sectionType) || w.Count < 4) continue;
            var shape = "Shape" + w[3];
            var rest = new List<string>(w.Skip(4));
            var r = new Dictionary<string, string> { ["SectionType"] = sectionType, ["SectionName"] = sd, ["ShapeName"] = shape };
            if (Value([rest], "SHAPETYPE") is "POLYGON")
            {
                if (Value([rest], "MATERIAL") is { } mat) r["Material"] = mat;
                r["ZOrder"] = w[3];
                pendingPolygon[(sd, shape)] = r;
            }
            else if (Number([rest], "POLYCORNER") is { } corner && Number([rest], "X") is { } x && Number([rest], "Y") is { } y)
            {
                var row = corner == "1" && pendingPolygon.Remove((sd, shape), out var first) ? first : new Dictionary<string, string> { ["SectionType"] = sectionType, ["SectionName"] = sd, ["ShapeName"] = shape };
                row["X"] = x; row["Y"] = y;
                Add("Section Designer Shapes - Concrete Polygon", row);
            }
            else if (Value([rest], "SHAPETYPE") is "REBAR" && Value([rest], "BARSIZE") is { } bar && Number([rest], "XC") is { } xc && Number([rest], "YC") is { } yc)
            {
                if (Value([rest], "MATERIAL") is { } mat) r["Material"] = mat;
                r["XCenter"] = xc; r["YCenter"] = yc; r["RebarSize"] = bar; r["ZOrder"] = w[3];
                if (barArea.GetValueOrDefault(bar) is { } area) r["Area"] = area;
                Add("Section Designer Shapes - Reinforcing - Single Bar", r);
            }
        }

        // ---- frame hinges of axial P, symmetric, force-displacement: HINGE "Default-P" BEHAVIOR "Deformation Controlled" DOF "P"
        // TYPE "Force-Displacement", its points "B" 0 1 (displacement, force) and their mirror "-B" 0 -1, then IO LS CP. The
        // table gives point A at 0 0 and the positive points (Model-A's 4 hinges) ----
        foreach (var g in Section(m, "FRAME HINGE PROPERTIES").Where(w => w.Count >= 3 && w[0] == "HINGE").GroupBy(w => E2kText.Unquote(w[1])))
        {
            var lines = g.ToList();
            if (Value(lines, "DOF") != "P" || Value(lines, "TYPE") != "Force-Displacement" || Value(lines, "BEHAVIOR") != "Deformation Controlled") continue;
            var points = new Dictionary<string, (double D, double F)>(StringComparer.Ordinal);
            foreach (var w in lines)
                if (w.Count == 5 && w[2].StartsWith('"') && E2kText.TryNumber(w[3], out var d) && E2kText.TryNumber(w[4], out var f)) points[E2kText.Unquote(w[2])] = (d, f);
            var positive = new[] { "B", "C", "D", "E" };
            if (!positive.All(points.ContainsKey) || positive.Any(k => !points.TryGetValue("-" + k, out var n) || n.D != -points[k].D || n.F != -points[k].F)) continue;
            var a = new Dictionary<string, string> { ["Name"] = g.Key, ["IsSymmetric"] = "Yes", ["FDType"] = "Force-Displacement", ["Point"] = "A", ["Force"] = "0", ["Displ"] = "0",
                // The .e2k writes no line for these; every one of Model-A's hinges shows them so.
                ["AddBC"] = "No", ["AddCD"] = "No", ["UseYldForce"] = "Yes", ["UseYldDispl"] = "Yes", ["BeyondE"] = "Drops to Zero", ["HysType"] = "Isotropic" };
            foreach (var (word, key) in new[] { ("IO", "IOPos"), ("LS", "LSPos"), ("CP", "CPPos") })
                if (Number(lines, word) is { } v) a[key] = v;
            Add("Hinge Definitions - Axial P", a);
            foreach (var k in positive)
                Add("Hinge Definitions - Axial P", new() { ["Name"] = g.Key, ["Point"] = k, ["Force"] = E2kText.Number(points[k].F), ["Displ"] = E2kText.Number(points[k].D) });
        }

        // ---- pier design overwrites, under the shear wall code: PIERDATA "W1" "FIRST" PIERTYPE "UNIFORM", then its bars ----
        if (Value(Section(m, "WALL DESIGN PREFERENCES").Where(w => w.Count > 0 && w[0] == "WALLPREFERENCE"), "CODE") is { } wallCode
            && PreferenceTables.First(p => p.Keyword == "WALLPREFERENCE").ByCode.ContainsKey(wallCode))
        {
            var piers = new Dictionary<(string, string), Dictionary<string, string>>();
            var order = new List<(string, string)>();
            foreach (var w in Section(m, "PIER DESIGN OVERWRITES"))
            {
                if (w.Count < 3 || w[0] != "PIERDATA") continue;
                var key = (E2kText.Unquote(w[1]), E2kText.Unquote(w[2]));
                // The fields its lines do not set are at the values both models' tables show for every pier.
                if (!piers.TryGetValue(key, out var r))
                {
                    piers[key] = r = new() { ["Story"] = key.Item2, ["Pier"] = key.Item1, ["DoDesign"] = "Program Determined", ["LLRF"] = "0", ["Seismic"] = "Program Determined", ["Material"] = "Program Determined" };
                    if (wallCode == "ACI 318-14") r["CheckCompBlock"] = "No";
                    order.Add(key);
                }
                var rest = new List<string>(w.Skip(3));
                if (Value([rest], "PIERTYPE") is { } type && PierTypes.TryGetValue(type, out var pt)) r["PierSecType"] = pt;
                if (Value([rest], "ENDCORNERBAR") is { } end) r["EndBar"] = end;
                if (Value([rest], "EDGEBAR") is { } edge) r["EdgeBar"] = edge;
                if (Number([rest], "EDGESPACING") is { } spacing) r["EdgeBarSpc"] = spacing;
                if (Number([rest], "CLEARCOVER") is { } cover) r["ClearCover"] = cover;
                if (Value([rest], "DESIGNCHECK") is { } check && DesignCheck.TryGetValue(check, out var dc)) r["DesignCheck"] = dc;
            }
            foreach (var key in order) Add("Shear Wall Pier Design Overwrites - " + wallCode, piers[key]);
        }

        // ---- slab strip overwrites: SLABSTRIPDESIGNOVERWRITES "CSA1" "GROUND" LAYER "A" DESIGNTYPE "Column" RLLF 1 ... ----
        var layerOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var w in Section(m, SlabDefs.StripOverwrites))
        {
            if (w.Count < 3 || w[0] != "SLABSTRIPDESIGNOVERWRITES") continue;
            var rest = new List<string>(w.Skip(3));
            var r = new Dictionary<string, string> { ["StripName"] = E2kText.Unquote(w[1]) };
            if (Value([rest], "LAYER") is { } layer) { r["StripLayer"] = layer; layerOf.TryAdd(r["StripName"], layer); }
            if (Value([rest], "DESIGNTYPE") is { } dt && StripTypes.TryGetValue(dt, out var st)) r["DesignType"] = st;
            if (Value([rest], "DESIGN") is { } design && Words.TryGetValue(design, out var dd)) r["DoDesign"] = dd;
            if (Value([rest], "IGNOREPT") is { } ipt && Words.TryGetValue(ipt, out var ii)) r["IgnorePT"] = ii;
            if (Value([rest], "REBARMAT") is { } mat) r["RebarMat"] = mat;
            if (Value([rest], "COVERTYPE") is { } ct && CoverTypes.TryGetValue(ct, out var cc)) r["CoverType"] = cc;
            if (Number([rest], "COVERTOP") is { } above) r["TopCov"] = above;
            if (Number([rest], "COVERBOT") is { } below) r["BotCov"] = below;
            if (Number([rest], "RLLF") is { } llrf) r["LLRF"] = llrf;
            Add("Concrete Slab Design Overwrites - Strip Based", r);
        }

        if (names is null) return t;

        // ---- concrete frame overwrites, under the concrete frame code: a row for every beam and column of a concrete section,
        // as ETABS 23.2 lists them (Model-A: 757 beams and 355 columns with no CONCRETEDATA line, all at the defaults below;
        // Model-C: 201, each with CONCRETEDATA "C18" "GROUND" TYPE "INTERMEDIATE") ----
        if (Value(Section(m, "CONCRETE DESIGN PREFERENCES").Where(w => w.Count > 0 && w[0] == "CONCRETEPREFERENCE"), "CODE") is { } concreteCode
            && PreferenceTables.First(p => p.Keyword == "CONCRETEPREFERENCE").ByCode.ContainsKey(concreteCode))
        {
            var given = new Dictionary<(string, string), string>();
            foreach (var w in Section(m, "CONCRETE DESIGN OVERWRITES"))
                if (w.Count >= 5 && w[0] == "CONCRETEDATA" && Value([w.Skip(3).ToList()], "TYPE") is { } type)
                    given[(E2kText.Unquote(w[1]), E2kText.Unquote(w[2]))] = type;
            var concrete = m.Materials.Where(x => x.Type.Equals("Concrete", StringComparison.OrdinalIgnoreCase)).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var concreteSections = m.FrameSections.Where(x => concrete.Contains(x.Material)).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var a in m.LineAssigns)
            {
                if (a.Section is not { Length: > 0 } section || !concreteSections.Contains(section)) continue;
                if (!names.Frames.TryGetValue((a.Label, a.Story), out var u) || m.Line(a.Label) is not { } line || line.Kind == LineKind.Brace) continue;
                var column = line.Kind == LineKind.Column;
                var r = new Dictionary<string, string> { ["UniqueName"] = u, ["DesignSect"] = "Program Determined", ["LLRF"] = "0", ["LMajor"] = "0", ["LMinor"] = "0" };
                if (given.TryGetValue((a.Label, a.Story), out var type)) { if (FrameTypes.TryGetValue(type, out var ft)) r["FrameType"] = ft; }
                else if (concreteCode == "BS 8110-97") r["FrameType"] = "Program Determined"; // the default seen; ACI 318-14's has not been seen
                if (column)
                {
                    foreach (var k in new[] { "KMajor", "KMinor", "CmMajor", "CmMinor", "DnsMajor", "DnsMinor", "DsMajor", "DsMinor" }) r[k] = "0";
                    r["MinEcc"] = "Program Determined";
                }
                else
                {
                    r["IgnorePu"] = "Program Determined";
                    if (concreteCode == "ACI 318-14") r["Torsion"] = "Program Determined";
                }
                Add((column ? "Concrete Column Overwrites - " : "Concrete Beam Overwrites - ") + concreteCode, r);
            }
        }

        // ---- column splice overwrites: LINEASSIGN ... COLSPLICEOVERWRITE "None", or "At Height" COLSPLICEHEIGHT 0 (Model-C: 120 and 43) ----
        foreach (var a in m.LineAssigns)
        {
            if (Value(a.Extra, "COLSPLICEOVERWRITE") is not { } splice || !names.Frames.TryGetValue((a.Label, a.Story), out var u)) continue;
            var r = new Dictionary<string, string> { ["UniqueName"] = u };
            if (splice == "None") r["SpliceOpt"] = "No Splice";
            else if (splice == "At Height" && Number(a.Extra, "COLSPLICEHEIGHT") is { } height) { r["SpliceOpt"] = "User Splice Height"; r["SpliceHt"] = height; }
            else continue;
            Add("Frame Assignments - Column Splice Overwrites", r);
        }

        // ---- finite element slab overwrites: a row for every floor of a slab section, at the values every row of both models
        // shows (Model-C: 71, Model-A: 326; the rebar material the program picks is left out: FY=520 on one, none on the other) ----
        var floorLabels = m.Areas.Where(x => x.Kind == AreaKind.Floor).Select(x => x.Label).ToHashSet(StringComparer.Ordinal);
        var slabSections = m.ShellSections.Where(x => !x.IsWall && !x.IsDeck).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var a in m.AreaAssigns)
            if (floorLabels.Contains(a.Label) && a.Section is { Length: > 0 } section && slabSections.Contains(section) && names.Areas.TryGetValue((a.Label, a.Story), out var u))
                Add("Concrete Slab Design Overwrites - Finite Element Based", new() { ["UniqueName"] = u, ["CoverType"] = "From Preferences", ["LLRF"] = "1", ["DoDesign"] = "Yes", ["IgnorePT"] = "No" });

        // ---- punching shear overwrites, at a point: PUNCHINGSHEAROVERWRITES "63" "ROOF" CHECK ... EFFDEPTH "User" USERDEPTH 0.42 ----
        foreach (var w in Section(m, SlabDefs.PunchingOverwrites))
        {
            if (w.Count < 3 || w[0] != "PUNCHINGSHEAROVERWRITES") continue;
            if (!names.Points.TryGetValue((E2kText.Unquote(w[1]), E2kText.Unquote(w[2])), out var u)) continue;
            // ETABS lists a punching overwrite only at a point it checks for punching; the .e2k keeps the overwrite of a
            // point that is no longer one (Model-C: 19 lines, 17 rows). The open model's table says which points those are.
            if (Listed(names, "Concrete Slab Design Overwrites - Punching Shear - General") is { } listed && !listed.Contains(u)) continue;
            var rest = new List<string>(w.Skip(3));
            var r = new Dictionary<string, string> { ["UniqueName"] = u };
            if (Value([rest], "CHECK") is { } check && check == "Program Determined") r["CheckPunchingShear"] = check;
            if (Value([rest], "LOCTYPE") is "Auto") r["LocationType"] = "Auto";
            if (Value([rest], "PERIMETER") is "Auto") r["Perimeter"] = "Auto";
            if (Value([rest], "EFFDEPTH") is { } depth && EffDepth.TryGetValue(depth, out var ed))
            {
                r["EffDepthType"] = ed;
                if (ed == "Specified" && Number([rest], "USERDEPTH") is { } d) r["EffDepth"] = d;
            }
            if (Value([rest], "REINFTYPE") is "None") r["RebarType"] = "None";
            Add("Concrete Slab Design Overwrites - Punching Shear - General", r);
        }

        // ---- strips of one segment: STRIP "CSA1" STORY "GROUND" NUMSEGS 1 POINT "41" WALEFT 0.5 WARIGHT 0.5 AUTOWIDEN "No",
        // then STRIP "CSA1" STORY "GROUND" POINT "90" WBLEFT 0.5 WBRIGHT 0.5 (a strip of more segments has not been seen) ----
        var strips = Section(m, SlabDefs.StripGeometry).Where(w => w.Count >= 2 && w[0] == "STRIP").GroupBy(w => (E2kText.Unquote(w[1]), Value([w], "STORY") ?? ""));
        foreach (var g in strips)
        {
            var lines = g.ToList();
            if (lines.Count != 2 || Value([lines[0]], "NUMSEGS") != "1") continue;
            var (name, story) = g.Key;
            if (Value([lines[0]], "POINT") is not { } a || Value([lines[1]], "POINT") is not { } b
                || !names.Points.TryGetValue((a, story), out var ua) || !names.Points.TryGetValue((b, story), out var ub)) continue;
            var r = new Dictionary<string, string> { ["Name"] = name, ["Story"] = story, ["StartPoint"] = ua, ["EndPoint"] = ub };
            foreach (var (word, key, at) in new[] { ("WALEFT", "WStartLeft", 0), ("WARIGHT", "WStartRight", 0), ("WBLEFT", "WEndLeft", 1), ("WBRIGHT", "WEndRight", 1) })
                if (Number([lines[at]], word) is { } v) r[key] = v;
            if (Value([lines[0]], "AUTOWIDEN") is { } aw && Words.TryGetValue(aw, out var awd)) r["AutoWiden"] = awd;
            if (layerOf.TryGetValue(name, out var layer)) r["Layer"] = layer;
            Add("Strip Object Connectivity", r);
        }
        return t;
    }

    /// <summary>The unique names the open model lists in a table, or null when it does not hold that table.</summary>
    private static HashSet<string>? Listed(EtabsTableRows.Names names, string table) =>
        names.Open?.FirstOrDefault(kv => kv.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value is { } rows
            ? rows.Select(r => r.GetValueOrDefault("UniqueName", "")).ToHashSet(StringComparer.Ordinal) : null;

    /// <summary>ETABS 23.2's design kinds of a combination as its design combination tables (Model-C, Model-A).</summary>
    private static readonly Dictionary<string, string> ComboTables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Concrete"] = "Concrete Frame Design Load Combination Data",
        ["Wall"] = "Shear Wall Design Load Combination Data",
        ["Slab"] = "Concrete Slab Design Load Combination Data",
    };

    /// <summary>The designs of ETABS's one table of the steel designs' combinations, by the .e2k's word (Ahmed 2026-12-30).</summary>
    private static readonly Dictionary<string, string> SteelDesigns = new(StringComparer.OrdinalIgnoreCase) { ["Steel"] = "Steel Frame", ["Composite"] = "Composite Beam", ["Composite Column"] = "Composite Column", ["Joist"] = "Steel Joist", ["Steel Joist"] = "Steel Joist" };

    private static readonly Dictionary<string, string> SdTypes = new(StringComparer.OrdinalIgnoreCase) { ["PIER"] = "Pier" };

    // Words of the overwrite tables, each seen in the Model-C and Model-A pairs.
    private static readonly Dictionary<string, string> PierTypes = new(StringComparer.OrdinalIgnoreCase) { ["UNIFORM"] = "Uniform Reinforcing Section" };
    /// <summary>PIERDATA DESIGNCHECK: "DESIGN" shows as Design; "CHECK" shows as Program Determined in both models' tables.</summary>
    private static readonly Dictionary<string, string> DesignCheck = new(StringComparer.OrdinalIgnoreCase) { ["DESIGN"] = "Design", ["CHECK"] = "Program Determined" };
    private static readonly Dictionary<string, string> StripTypes = new(StringComparer.OrdinalIgnoreCase) { ["Column"] = "Column Strip" };
    private static readonly Dictionary<string, string> CoverTypes = new(StringComparer.OrdinalIgnoreCase) { ["Preferences"] = "From Preferences", ["User"] = "User Specified" };
    private static readonly Dictionary<string, string> FrameTypes = new(StringComparer.OrdinalIgnoreCase) { ["INTERMEDIATE"] = "Sway Intermediate" };
    private static readonly Dictionary<string, string> EffDepth = new(StringComparer.OrdinalIgnoreCase) { ["User"] = "Specified", ["Auto"] = "Auto" };

    /// <summary>The concrete shell preferences. Their .e2k section names no code; the Eurocode 2-2004 words (EUROGAMMAS04 and
    /// the others) are the ones both models' "Concrete Shell Preferences - Eurocode 2-2004" rows hold, so only those are read.</summary>
    private static (string Table, Dictionary<string, string> Row)? Shell(StructuralModel m)
    {
        var lines = Section(m, "CONCRETE SHELL DESIGN PREFERENCES").Where(w => w.Count > 0 && w[0] == "CONCRETESHELLPREFERENCE").ToList();
        if (lines.Count == 0 || Value(lines, "EUROGAMMAS04") is null) return null;
        const string table = "Concrete Shell Preferences - Eurocode 2-2004";
        var row = Row(lines, F([("COUNTRY", "Country", As.Word), ("COMBOSFROM", "CombEqn", As.Word), ("RELCLASS", "RelClass", As.Word),
            ("EUROGAMMAS04", "GammaS", As.Number), ("EUROGAMMAC04", "GammaC", As.Number), ("EUROALPHACC04", "AlphaCC", As.Number), ("EUROALPHACT04", "AlphaCT", As.Number),
            ("CRACKCONDITION", "CrackCond", As.Word), ("SHEARDESIGNMETHOD", "ShrDesMet", As.Word), ("COTTHETA", "CotTheta", As.Number),
            ("ADDTENSILEFORCEDUETOSHEAR", "AddTenForce", As.Word), ("CONSIDERSHEARDESIGN", "CShrDes", As.Word)]), table);
        return (table, row);
    }

    private static Dictionary<string, string> Row(List<List<string>> lines, IReadOnlyDictionary<string, Field> fields, string table)
    {
        var row = new Dictionary<string, string>();
        foreach (var w in lines)
            for (var i = 1; i + 1 < w.Count; i += 2)
            {
                if (!fields.TryGetValue(w[i], out var f)) continue;
                var v = E2kText.Unquote(w[i + 1]);
                switch (f.How)
                {
                    case As.Number: if (E2kText.TryNumber(v, out var d)) row[f.Key] = E2kText.Number(d); break;
                    case As.Text: row[f.Key] = v; break;
                    default:
                        if (FieldWords.TryGetValue((table, f.Key), out var own) && own.TryGetValue(v, out var o)) row[f.Key] = o;
                        else if (Words.TryGetValue(v, out var word)) row[f.Key] = word;
                        break;
                }
            }
        return row;
    }

    /// <summary>The composite beams' pattern live load factor in the model's text; null for a code whose factor is fixed, which has none there.</summary>
    public static double? CompositePattern(StructuralModel m) =>
        Value(Section(m, "COMPOSITE DESIGN PREFERENCES").Where(w => w.Count > 0 && w[0] == "COMPOSITEPREFERENCE"), "PATTERNLLF") is { } v
        && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : null;

    /// <summary>The lines of an .e2k section the model keeps as read, as words.</summary>
    private static IEnumerable<List<string>> Section(StructuralModel m, string heading)
    {
        var lines = m.Passthrough.Find(x => x.Heading.Trim().Equals(heading, StringComparison.OrdinalIgnoreCase))?.Lines
            ?? m.UnparsedLines.FirstOrDefault(kv => kv.Key.Trim().Equals(heading, StringComparison.OrdinalIgnoreCase)).Value
            ?? [];
        return lines.Select(E2kText.Tokenize);
    }

    private static string? Value(IEnumerable<List<string>> lines, string key)
    {
        foreach (var l in lines)
            for (var i = 0; i + 1 < l.Count; i++)
                if (l[i].Equals(key, StringComparison.OrdinalIgnoreCase)) return E2kText.Unquote(l[i + 1]);
        return null;
    }

    private static string? Number(IEnumerable<List<string>> lines, string key) =>
        Value(lines, key) is { } v && E2kText.TryNumber(v, out var d) ? E2kText.Number(d) : null;
}
