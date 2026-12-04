using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;

/// <summary>
/// EtabsDesignRows: the Engine's design settings as rows of ETABS 23.2's own design tables (Ahmed 2026-12-04, step 1).
///
/// The first tests always run, on .e2k lines copied from ETABS 23.2's own export of A36-Part4 and P0155, against the row
/// ETABS 23.2's own table dump holds for the same file. The last runs where that dump is at hand (CPM_ETABS_TABLES, the
/// folder with etabs23-editable-fields.txt, csv/etabs23/&lt;model&gt;/*.csv and the models' .e2k): every row given must
/// match ETABS's own row field by field, and the report says per table how many of ETABS's rows were given. The
/// engineers' models stay out of this public repo.
/// </summary>
static class EtabsDesignRowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Dictionary<string, string> Single(Dictionary<string, List<Dictionary<string, string>>> t, string table)
    {
        Check(t.TryGetValue(table, out var rows) && rows.Count == 1, $"one row in {table}: {string.Join(", ", t.Keys)}");
        return rows![0];
    }

    static void Same(Dictionary<string, string> ours, string header, string values, string what)
    {
        // ETABS's own CSV row with its field keys in place of names: header holds the field keys here.
        var keys = header.Split(',');
        var vals = values.Split(',');
        for (var i = 0; i < keys.Length; i++)
            if (ours.TryGetValue(keys[i], out var v))
                Check(SameValue(v, vals[i]), $"{what} {keys[i]}: ours '{v}', ETABS '{vals[i]}'");
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("etabs design rows: steel, concrete, wall, composite column and slab preferences of A36-Part4 as ETABS 23.2's own tables", () =>
        {
            var m = E2kReader.Read(string.Join("\n",
                "$ STEEL DESIGN PREFERENCES",
                "  STEELPREFERENCE  CODE \"AISC 360-10\"  THDESIGN \"EVERYSTEP-ALL\"  FRAMETYPE \"SMF\"  ",
                "  STEELPREFERENCE  SDC \"D\"  IMPORTANCEFACTOR 1 SYSTEMRHO 1 SYSTEMSDS 1 ",
                "  STEELPREFERENCE  SYSTEMR 8 OMEGA0 3 SYSTEMCD 5.5 ",
                "  STEELPREFERENCE  PROVISION \"LRFD\"  ANALYSISMETHOD \"DIRECT ANALYSIS\"  SECONDORDERMETHOD \"GENERAL 2ND ORDER\"  STIFFNESSREDUCTIONMETHOD \"TAU-B FIXED\"  AANOTIONALTOLATERALCOMBOS \"NO\"  BETA 1.3 BETAOMEGA 1.6 ",
                "  STEELPREFERENCE  PHIBAISC05 0.9 PHICAISC05 0.9 PHITYAISC05 0.9 PHITFAISC05 0.75 ",
                "  STEELPREFERENCE  PHIVAISC05 0.9 PHIVROLLEDIAISC05 1 PHITORSIONAISC05 0.9 ",
                "  STEELPREFERENCE  IGNORESEISMICCODE \"NO\"  IGNORESPECIALSEISMICLOAD \"NO\"  ISDOUBLERPLATEPLUGWELDED \"YES\"  ",
                "  STEELPREFERENCE  HSSWELDINGTYPE \"ERW\"   REDUCEHSSTHICKNESS \"NO\"  ",
                "  STEELPREFERENCE  CONSIDERDEFLECTION \"YES\"  ",
                "  STEELPREFERENCE  DLDEFLECTIONLIMIT 120 SLDEFLECTIONLIMIT 120 LLDEFLECTIONLIMIT 360 TLDEFLECTIONLIMIT 240 TLMCDEFLECTIONLIMIT 240 ",
                "  STEELPREFERENCE  PATTERNLLF 0.75 MAXITERATION 1 SRLIMIT 0.95 ",
                "",
                "$ CONCRETE DESIGN PREFERENCES",
                "  CONCRETEPREFERENCE  CODE \"ACI 318-14\" THDESIGN \"EVERYSTEP-ALL\"    CONSIDERMINECCENTRICITY \"YES\"    DESIGNFORBCCR \"YES\"  ",
                "  CONCRETEPREFERENCE  IGNOREBENEFICIALPUINBEAMDESIGN \"NO\"  ",
                "  CONCRETEPREFERENCE  NUMINTERCURVES 24  NUMINTERPOINTS 11  PATTERNLLF 0.75  UFLIMIT 0.95",
                "  CONCRETEPREFERENCE  SDC \"C\"    OMEGA0 2.5  RHO 1  SDS 0.2133  CONSIDERICC_ESR2017 \"NO\"  ",
                "  CONCRETEPREFERENCE  PHITENSIONCTRL 0.9  PHICOMPRESSIONCTRLTIED 0.65  PHICOMPRESSIONCTRLSPIRAL 0.75",
                "  CONCRETEPREFERENCE  PHISHEARTORSION 0.75  PHISHEARSEISMIC 0.75  PHISHEARJOINT 0.85",
                "  CONCRETEPREFERENCE  USERSTRESS \"NO\"  INITCONCRAT 0.8  LLFRACTION 0.5",
                "",
                "$ WALL DESIGN PREFERENCES",
                "  WALLPREFERENCE  CODE \"ACI 318-14\"  THDESIGN \"EVERYSTEP-ALL\"  ",
                "  WALLPREFERENCE  REBARMATERIAL \"FY=420\"  REBARSHEARMATERIAL \"FY=420\"",
                "  WALLPREFERENCE  RHO 1  SDS 0.2133  I 1.25  CD 4.5  PHI-TCTRL 0.9  PHI-CCTRL 0.65  PHI-SHEAR 0.75  PHI-SHEARSEIS 0.75  PMAXFACTOR 0.8",
                "  WALLPREFERENCE  NUMCURVES 24  NUMPOINTS 11",
                "  WALLPREFERENCE  PTMAX 0.06  PCMAX 0.04  IPMAX 0.04  IPMIN 0.0025",
                "  WALLPREFERENCE  UFLIMIT 0.95",
                "",
                "$ CONCRETE SLAB DESIGN PREFERENCES",
                "  CONCRETESLABPREFERENCE  CODE \"ACI 318-14\"  PHITENACI 0.9  PHICOMPACI 0.65  PHISHEARACI 0.75",
                "  CONCRETESLABPREFERENCE  IGNOREBENEFICIALPUINSLABDESIGN \"YES\"    PATTERNLLF 0.75",
                "  CONCRETESLABPREFERENCE  COVERTOP 0.025  COVERBOT 0.025  BARSIZE \"16\"  INNERLAYER \"B\"    PTCGSTOP 0.025  PTCGSBOTEXT 0.04  PTCGSBOTINT 0.025  SLABTYPE \"Two Way\"  ",
                "  CONCRETESLABPREFERENCE  USERSTRESS \"No\"  INITCONCRAT 0.8  LLFRACTION 0.5",
                "",
                "$ CONCRETE SHELL DESIGN PREFERENCES",
                "  CONCRETESHELLPREFERENCE  PATTERNLLF 0.75  UFLIMIT 1",
                "  CONCRETESHELLPREFERENCE  COUNTRY \"CEN_DEFAULT\"    COMBOSFROM \"EQ6.10\"    RELCLASS \"CLASS_2\"  ",
                "  CONCRETESHELLPREFERENCE  EUROGAMMAS04 1.15  EUROGAMMAC04 1.5",
                "  CONCRETESHELLPREFERENCE  EUROALPHACC04 1  EUROALPHACT04 1",
                "  CONCRETESHELLPREFERENCE CRACKCONDITION \"PROGRAMDETERMINED\"   SHEARDESIGNMETHOD \"METHOD1\"    COTTHETA 1  ADDTENSILEFORCEDUETOSHEAR \"YES\"  ",
                "  CONCRETESHELLPREFERENCE  CONSIDERSHEARDESIGN \"YES\"  ", ""));
            var t = EtabsDesignRows.Of(m);
            // ETABS 23.2's own rows of A36-Part4 (GetTableForEditingCSVString), headers turned into field keys.
            var steel = Single(t, "Steel Frame Design Preferences - AISC 360-10");
            Same(steel, "MultiMethod,FrameType,SDC,ImpFactor,Rho,Sds,R,Omega0,Cd,DesProv,AnalMethod,SOM,SRedMethod,AddNotional,Beta,BetaOmega,PhiBend,PhiComp,PhiTY,PhiTF,PhiShear,PhiShSWRI,PhiTors,SeismicCode,SpSeisLoad,PlugWelded,WeldingType,RHSSSThick,CheckDefl,DLRat,SDLAndLLRat,LLRat,TotalRat,TotalCamber,PatLLF,DCLimit,MaxIter",
                "Step-by-Step - All,SMF,D,1,1,1,8,3,5.5,LRFD,Direct Analysis,General 2nd Order,Tau-b Fixed,No,1.3,1.6,0.9,0.9,0.9,0.75,0.9,1,0.9,No,No,Yes,ERW,No,Yes,120,120,360,240,240,0.75,0.95,1", "steel");
            Check(steel.Count == 37, "every steel field the .e2k carries is given: " + steel.Count);
            var concrete = Single(t, "Concrete Frame Design Preferences - ACI 318-14");
            Same(concrete, "MultiMethod,NumCurves,NumPoints,MinEcc,Design4BCCR,IgnorePu,SDC,Omega0,Rho,Sds,ConsiderICCESR2017,PhiTen,PhiCompTied,PhiCompSpir,PhiShrTor,PhiShrSeis,PhiShrJnt,PatLLF,DCLimit",
                "Step-by-Step - All,24,11,Yes,Yes,No,C,2.5,1,0.2133,No,0.9,0.65,0.75,0.75,0.75,0.85,0.75,0.95", "concrete");
            Check(concrete.Count == 19, "every concrete field: " + concrete.Count);
            var wall = Single(t, "Shear Wall Design Preferences - ACI 318-14");
            Same(wall, "MultiMethod,RebarMat,RebarShrMat,Rho,Sds,ImpFactor,Cd,PhiTen,PhiCompTied,PhiShrTor,PhiShrSeis,PMax,NumCurves,NumPoints,PTMax,PCMax,IPMax,IPMin,DCLimit",
                "Step-by-Step - All,FY=420,FY=420,1,0.2133,1.25,4.5,0.9,0.65,0.75,0.75,0.8,24,11,0.06,0.04,0.04,0.0025,0.95", "wall");
            Check(wall.Count == 19, "every wall field: " + wall.Count);
            var slab = Single(t, "Concrete Slab Design Preferences - ACI 318-14");
            Same(slab, "PhiTen,PhiComp,PhiShear,IgnorePu,PatLLF,CoverTop,CoverBot,BarSize,InnerLayer,PTCGSTop,PTCGSBotExt,PTCGSBotInt,SlabType,UserStress,InitConcRat,InitTopTen,InitBotTen,InitExComp,FinTopTen,FinBotTen,FinExComp,SusExComp,LLFraction",
                "0.9,0.65,0.75,Yes,0.75,0.025,0.025,16,Layer B,0.025,0.04,0.025,Two Way,No,0.8,,,,,,,,0.5", "slab");
            Check(slab.Count == 16, "every slab field the .e2k carries: " + slab.Count);
            var shell = Single(t, "Concrete Shell Preferences - Eurocode 2-2004");
            Same(shell, "MultiMethod,RebarMaterial,Country,RelClass,CombEqn,GammaC,GammaS,AlphaCC,AlphaCT,CrackCond,ShrDesMet,CotTheta,AddTenForce,CShrDes",
                "Step-by-Step - All,Fcp =40,CEN Default,Class 2,Eq. 6.10,1.5,1.15,1,1,Program Determined,Method 1,1,Yes,Yes", "shell");
            Check(shell.Count == 12, "every shell field the .e2k carries: " + shell.Count);
        });

        yield return ("etabs design rows: P0155's BS 8110-97 and AISC LRFD 93 preferences as ETABS 23.2's own tables", () =>
        {
            var m = E2kReader.Read(string.Join("\n",
                "$ STEEL DESIGN PREFERENCES",
                "  STEELPREFERENCE  CODE \"AISC LRFD 93\"  THDESIGN \"EVERYSTEP\"  FRAMETYPE \"MOMENT FRAME\"  ",
                "  STEELPREFERENCE  PHIBLRFD 0.9 PHICLRFD 0.85 PHITLRFD 0.9 PHIVLRFD 0.9 PHICANGLELRFD 0.9 ",
                "  STEELPREFERENCE  CONSIDERDEFLECTION \"YES\"  ",
                "  STEELPREFERENCE  DLDEFLECTIONLIMIT 120 SLDEFLECTIONLIMIT 120 LLDEFLECTIONLIMIT 360 TLDEFLECTIONLIMIT 240 TLMCDEFLECTIONLIMIT 240 ",
                "  STEELPREFERENCE  PATTERNLLF 0.75 MAXITERATION 1 SRLIMIT 0.95 ",
                "",
                "$ CONCRETE DESIGN PREFERENCES",
                "  CONCRETEPREFERENCE  CODE \"BS 8110-97\" THDESIGN \"EVERYSTEP\"    CONSIDERMINECCENTRICITY \"YES\"  ",
                "  CONCRETEPREFERENCE  IGNOREBENEFICIALPUINBEAMDESIGN \"NO\"  ",
                "  CONCRETEPREFERENCE  NUMINTERCURVES 24  NUMINTERPOINTS 11  PATTERNLLF 0.75  UFLIMIT 0.9",
                "  CONCRETEPREFERENCE  GAMMASBRITISH 1.15  GAMMACBRITISH 1.5  GAMMAMBRITISH 1.25",
                "  CONCRETEPREFERENCE  USERSTRESS \"NO\"  INITCONCRAT 0.8  LLFRACTION 0",
                "",
                "$ WALL DESIGN PREFERENCES",
                "  WALLPREFERENCE  CODE \"BS 8110-97\"  THDESIGN \"EVERYSTEP\"  ",
                "  WALLPREFERENCE  REBARMATERIAL \"Rebars Gr 500 - Columns\"  REBARSHEARMATERIAL \"Rebars Gr 500 - Shear\"",
                "  WALLPREFERENCE  GAMMASBRITISH 1.15  GAMMACBRITISH 1.5  GAMMAMBRITISH 1.25",
                "  WALLPREFERENCE  NUMCURVES 24  NUMPOINTS 11",
                "  WALLPREFERENCE  PTMAX 0.06  PCMAX 0.04  IPMAX 0.02  IPMIN 0.0025",
                "  WALLPREFERENCE  UFLIMIT 0.85",
                "",
                "$ PIER/SPANDREL NAMES ",
                "  PIERNAME  \"P1\"  ", "  SPANDRELNAME  \"SP01\"  ",
                "",
                "$ PIER DESIGN OVERWRITES",
                "  PIERDATA  \"152-CW 01-A\"  \"5th_Roof\"  PIERTYPE \"UNIFORM\"",
                "  PIERDATA  \"152-CW 01-A\"  \"5th_Roof\"  ENDCORNERBAR \"22d\"  EDGEBAR \"22d\"  EDGESPACING 0.2  CLEARCOVER 0.04  DESIGNCHECK \"CHECK\"", ""));
            var t = EtabsDesignRows.Of(m);
            var steel = Single(t, "Steel Frame Design Preferences - AISC LRFD 93");
            Same(steel, "MultiMethod,FrameType,PhiBend,PhiComp,PhiTension,PhiShear,PhiCompAng,CheckDefl,DLRat,SDLAndLLRat,LLRat,TotalRat,TotalCamber,PatLLF,DCLimit,MaxIter",
                "Step-by-Step,Moment Frame,0.9,0.85,0.9,0.9,0.9,Yes,120,120,360,240,240,0.75,0.95,1", "steel");
            Check(steel.Count == 16, "every LRFD 93 field: " + steel.Count);
            var concrete = Single(t, "Concrete Frame Design Preferences - BS 8110-97");
            Same(concrete, "MultiMethod,NumCurves,NumPoints,MinEcc,IgnorePu,GammaS,GammaC,GammaM,PatLLF,DCLimit", "Step-by-Step,24,11,Yes,No,1.15,1.5,1.25,0.75,0.9", "concrete");
            Check(concrete.Count == 10, "every BS 8110-97 field: " + concrete.Count);
            var wall = Single(t, "Shear Wall Design Preferences - BS 8110-97");
            Same(wall, "MultiMethod,RebarMat,RebarShrMat,GammaS,GammaC,GammaM,NumCurves,NumPoints,PTMax,PCMax,IPMax,IPMin,DCLimit",
                "Step-by-Step,Rebars Gr 500 - Columns,Rebars Gr 500 - Shear,1.15,1.5,1.25,24,11,0.06,0.04,0.02,0.0025,0.85", "wall");
            Check(wall.Count == 13, "every wall field: " + wall.Count);
            var pier = Single(t, "Shear Wall Pier Design Overwrites - BS 8110-97");
            Same(pier, "Story,Pier,DoDesign,LLRF,Seismic,PierSecType,PierSecBot,PierSecTop,EndBar,EdgeBar,EdgeBarSpc,ClearCover,DesignCheck",
                "5th_Roof,152-CW 01-A,Program Determined,0,Program Determined,Uniform Reinforcing Section,,,22d,22d,0.2,0.04,Program Determined", "pier");
            Check(Single(t, "Pier Label Definitions")["Name"] == "P1" && Single(t, "Spandrel Label Definitions")["Name"] == "SP01", "pier and spandrel labels");
        });

        yield return ("etabs design rows: a code or word not seen in ETABS's own tables gives no row and no field", () =>
        {
            var m = E2kReader.Read(string.Join("\n",
                "$ STEEL DESIGN PREFERENCES", "  STEELPREFERENCE  CODE \"Eurocode 3-2005\"  THDESIGN \"EVERYSTEP\"  ", "",
                "$ CONCRETE DESIGN PREFERENCES", "  CONCRETEPREFERENCE  CODE \"ACI 318-14\" THDESIGN \"ENVELOPES\"  NUMINTERCURVES 24", ""));
            var t = EtabsDesignRows.Of(m);
            Check(!t.Keys.Any(k => k.StartsWith("Steel Frame", StringComparison.Ordinal)), "no row for a code not seen");
            var concrete = Single(t, "Concrete Frame Design Preferences - ACI 318-14");
            Check(!concrete.ContainsKey("MultiMethod") && concrete["NumCurves"] == "24", "a word not seen leaves its field out: " + string.Join(", ", concrete));
        });

        foreach (var t in FromEdb()) yield return t;
        yield return ("etabs design rows: every row matches ETABS 23.2's own design table rows of the same model (CPM_ETABS_TABLES)", () =>
        {
            var root = Environment.GetEnvironmentVariable("CPM_ETABS_TABLES");
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            var report = Compare(root);
            if (Environment.GetEnvironmentVariable("CPM_ETABS_TABLES_REPORT") is { Length: > 0 } file) File.WriteAllLines(Path.ChangeExtension(file, ".design.txt"), report);
            var bad = report.Where(r => r.StartsWith("DIFF", StringComparison.Ordinal)).ToList();
            Check(bad.Count == 0, $"{bad.Count} differences:\n" + string.Join("\n", bad.Take(40)));
        });
    }

    /// <summary>The same check on the model read from the .edb without the program.</summary>
    public static IEnumerable<(string, Action)> FromEdb()
    {
        yield return ("etabs design rows: the .edb read without the program gives ETABS 23.2's own design table rows of the same file (CPM_ETABS_TABLES)", () =>
        {
            var root = Environment.GetEnvironmentVariable("CPM_ETABS_TABLES");
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            var report = Compare(root, fromEdb: true);
            if (Environment.GetEnvironmentVariable("CPM_ETABS_TABLES_REPORT") is { Length: > 0 } file) File.WriteAllLines(Path.ChangeExtension(file, ".design.edb.txt"), report);
            var bad = report.Where(r => r.StartsWith("DIFF", StringComparison.Ordinal)).ToList();
            Check(bad.Count == 0, $"{bad.Count} differences:\n" + string.Join("\n", bad.Take(40)));
        });
    }

    /// <summary>The id of a design table's row: its object or name, and the other fields that make rows of one object differ.</summary>
    static string Id(Dictionary<string, string> r)
    {
        foreach (var k in new[] { "UniqueName", "StripName", "ComboName" })
            if (r.TryGetValue(k, out var v)) return v;
        if (r.TryGetValue("SectionName", out var sd)) return sd + "|" + r.GetValueOrDefault("ShapeName", "") + "|" + r.GetValueOrDefault("X", "") + "|" + r.GetValueOrDefault("Y", "");
        if (r.TryGetValue("Point", out var point)) return r.GetValueOrDefault("Name", "") + "|" + point;
        if (r.TryGetValue("Pier", out var pier)) return r.GetValueOrDefault("Story", "") + "|" + pier;
        if (r.TryGetValue("Name", out var name)) return name + "|" + r.GetValueOrDefault("Story", "");
        return "";
    }

    /// <summary>Compares EtabsDesignRows of each model's .e2k with ETABS's own CSV rows of the same model.</summary>
    static List<string> Compare(string root, bool fromEdb = false)
    {
        var keyOf = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadLines(Path.Combine(root, "etabs23-editable-fields.txt")))
        {
            var p = line.Split(" | ");
            if (p.Length < 3) continue;
            if (!keyOf.TryGetValue(p[0], out var map)) keyOf[p[0]] = map = new(StringComparer.Ordinal);
            map.TryAdd(p[2], p[1]);
        }
        var report = new List<string>();
        foreach (var dir in Directory.GetDirectories(Path.Combine(root, "csv", "etabs23")))
        {
            var model = Path.GetFileName(dir);
            var e2k = Directory.GetFiles(root, fromEdb ? "*.edb" : "*.e2k", new EnumerationOptions { RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseInsensitive })
                .FirstOrDefault(f => model.StartsWith(Path.GetFileNameWithoutExtension(f)[..Math.Min(5, Path.GetFileNameWithoutExtension(f).Length)], StringComparison.OrdinalIgnoreCase));
            if (e2k is null) { report.Add($"SKIP {model}: no {(fromEdb ? ".edb" : ".e2k")}"); continue; }
            var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
            foreach (var csv in Directory.GetFiles(dir, "*.csv"))
            {
                var table = Path.GetFileNameWithoutExtension(csv);
                var lines = Csv(File.ReadAllText(csv));
                if (lines.Count == 0) continue;
                var map = keyOf.GetValueOrDefault(table);
                var head = Header(lines[0], map, lines.Count > 1 ? lines[1].Count : lines[0].Count).Select(h => map?.GetValueOrDefault(h) ?? h).ToList();
                open[table] = lines.Skip(1).Select(l => head.Zip(l).GroupBy(x => x.First).ToDictionary(g => g.Key, g => g.First().Second)).ToList();
            }
            var m = fromEdb ? CsiProMax.ProgramFiles.EdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(e2k)) : E2kReader.Read(File.ReadAllText(e2k));
            var names = EtabsTableRows.UniqueNames(m, open);
            foreach (var (table, rows) in EtabsDesignRows.Of(m, names).OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (!open.TryGetValue(table, out var theirs)) { report.Add($"DIFF {model} / {table}: ETABS has no rows in this table ({rows.Count} given)"); continue; }
                var byId = theirs.GroupBy(Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                var same = 0;
                var fields = new HashSet<string>(StringComparer.Ordinal);
                foreach (var r in rows)
                {
                    if (!byId.TryGetValue(Id(r), out var t)) { report.Add($"DIFF {model} / {table} / {Id(r)}: no such row in ETABS"); continue; }
                    var diffs = r.Where(kv => !SameValue(kv.Value, t.GetValueOrDefault(kv.Key))).Select(kv => $"{kv.Key} ours '{kv.Value}' ETABS '{t.GetValueOrDefault(kv.Key)}'").ToList();
                    if (diffs.Count > 0) report.Add($"DIFF {model} / {table} / {Id(r)}: " + string.Join("; ", diffs));
                    else same++;
                    fields.UnionWith(r.Keys);
                }
                // The fields ETABS fills that no row here gives: values the .e2k does not carry.
                var left = theirs.SelectMany(r => r.Where(kv => kv.Value.Length > 0).Select(kv => kv.Key)).Distinct().Where(k => !fields.Contains(k)).ToList();
                var complete = same == rows.Count && rows.Count == theirs.Count && left.Count == 0;
                report.Add($"{(complete ? "DONE" : "ok  ")} {model} / {table}: {same} of {rows.Count} rows match; ETABS has {theirs.Count}" + (left.Count > 0 ? "; not given: " + string.Join(", ", left) : ""));
            }
            foreach (var table in open.Keys.Where(k => IsDesign(k) && !EtabsDesignRows.Of(m, names).ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal))
                report.Add($"todo {model} / {table}: ETABS has {open[table].Count} rows, none given");
        }
        return report;
    }

    /// <summary>ETABS's CSV does not quote a field name holding a comma ("Phi (Compression, Angle)", "Min. Camber, abs"), so
    /// such a name comes as two cells; they are joined again where the joined name is one of the table's own.</summary>
    static List<string> Header(List<string> cells, Dictionary<string, string>? map, int count)
    {
        var head = new List<string>();
        for (var i = 0; i < cells.Count; i++)
            if (map is not null && cells.Count - (i + 1 - head.Count) >= count && i + 1 < cells.Count && map.ContainsKey(cells[i] + "," + cells[i + 1]) && !map.ContainsKey(cells[i]))
            { head.Add(cells[i] + "," + cells[i + 1]); i++; }
            else head.Add(cells[i]);
        return head;
    }

    /// <summary>The design tables of brief 1b, by ETABS's own table names.</summary>
    static bool IsDesign(string table) =>
        table.Contains("Design", StringComparison.Ordinal) || table.Contains("Overwrites", StringComparison.Ordinal) || table.Contains("Preferences - ", StringComparison.Ordinal) && !table.StartsWith("Preferences", StringComparison.Ordinal)
        || table.StartsWith("Pier ", StringComparison.Ordinal) || table.StartsWith("Spandrel ", StringComparison.Ordinal) || table.StartsWith("Section Designer", StringComparison.Ordinal)
        || table.StartsWith("Hinge", StringComparison.Ordinal) || table.StartsWith("Strip", StringComparison.Ordinal);

    static bool SameValue(string ours, string? theirs)
    {
        if (theirs is null) return false;
        if (string.Equals(ours, theirs, StringComparison.Ordinal)) return true;
        if (double.TryParse(ours, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(theirs, NumberStyles.Float, CultureInfo.InvariantCulture, out var b))
            return a == b || Math.Abs(a - b) <= 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b));
        return false;
    }

    /// <summary>RFC 4180 CSV: quoted fields may hold commas, quotes and line breaks.</summary>
    static List<List<string>> Csv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString()); cell.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = [];
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row); }
        return rows;
    }
}
