namespace CsiProMax.Lateral;

/// <summary>How a code parameter is entered on the form.</summary>
public enum ParamKind { Number, Choice, Text, Story }

/// <summary>One input of a code, the way the CSI programs' Modify Lateral Load form asks for it. Default "" means
/// optional: left blank, the code's own value is used (Fa from the site class, the period from the height).</summary>
public sealed record CodeParam(string Key, string Label, string Default, ParamKind Kind = ParamKind.Number, string[]? Choices = null, string Help = "");

/// <summary>A seismic or wind code the Modeler computes story forces for. <see cref="Family"/> is the method behind it
/// (several editions share one), <see cref="Programs"/> the CSI programs that list it.</summary>
public sealed record LateralCode(string Name, string Kind, string Family, IReadOnlyList<CodeParam> Params, string About, string Programs = "ETABS, SAP2000");

/// <summary>
/// Every seismic and wind method the Modeler gives: the codes the CSI programs list in their Define > Load Patterns
/// auto lateral menu, grouped by the method each follows, plus user coefficients, user loads, a user spectrum and a user
/// pressure profile, through which any other code's numbers can be given. Each computes forces at the stories.
/// </summary>
public static class LateralCodes
{
    public const string Seismic = "Seismic";
    public const string Wind = "Wind";

    private static readonly string[] Dirs = ["X", "X+Ecc", "X-Ecc", "Y", "Y+Ecc", "Y-Ecc"];
    private static readonly string[] Systems = ["Concrete moment frame", "Steel moment frame", "Steel braced frame (eccentric)", "All other"];

    private static IEnumerable<CodeParam> Range() =>
    [
        new("TopStory", "Top story", "", ParamKind.Story, Help: "Blank: the top story."),
        new("BottomStory", "Bottom story", "", ParamKind.Story, Help: "Blank: the base. Forces go on the stories above it."),
    ];

    /// <param name="ecc">The code's accidental eccentricity: 0.05 in most codes, 0.10 in NBCC (4.1.8.11).</param>
    private static IEnumerable<CodeParam> Direction(string ecc = "0.05") =>
    [
        new("Dir", "Direction", "X", ParamKind.Choice, Dirs, "X+Ecc and X-Ecc move the force by the eccentricity across the building."),
        new("Ecc", "Eccentricity ratio", ecc, Help: "Of the plan size across the force."),
    ];

    private static IEnumerable<CodeParam> Period(string ct, string x) =>
    [
        new("Period", "Period", "Approximate", ParamKind.Choice, ["Approximate", "User"], "Approximate: Ct h^x. The Modeler has no analysis, so a program-calculated period is given as User."),
        new("System", "Structural system (for Ct)", "Concrete moment frame", ParamKind.Choice, Systems),
        new("Ct", "Ct (m)", "", Help: $"Blank: from the system (a concrete moment frame: {ct})."),
        new("x", "x", "", Help: $"Blank: from the system (a concrete moment frame: {x})."),
        new("UserT", "User period T (s)", ""),
    ];

    private static List<CodeParam> P(params IEnumerable<CodeParam>[] parts) => parts.SelectMany(p => p).ToList();

    private static IEnumerable<CodeParam> Asce(bool cu) =>
    [
        new("R", "Response modification R", "8"), new("Omega", "Overstrength Ω0", "3"), new("Cd", "Deflection amplification Cd", "5.5"),
        new("I", "Importance factor Ie", "1"), new("Ss", "Ss (g)", "1.5"), new("S1", "S1 (g)", "0.6"), new("TL", "Long period TL (s)", "8"),
        new("SiteClass", "Site class", "D", ParamKind.Choice, ["A", "B", "C", "D", "E"]),
        new("Fa", "Fa", "", Help: "Blank: from the site class table of the code's edition."), new("Fv", "Fv", "", Help: "Blank: from the site class table of the code's edition."),
        new("SDS", "SDS (g)", "", Help: "Blank: 2/3 Fa Ss."), new("SD1", "SD1 (g)", "", Help: "Blank: 2/3 Fv S1."),
        .. cu ? new[] { new CodeParam("CuCap", "Cap T at Cu Ta", "Yes", ParamKind.Choice, ["Yes", "No"]) } : [],
    ];

    /// <summary>ASCE 7-22 (11.4): no Fa and Fv tables. SDS and SD1 are the USGS geodatabase's for the site class (with BC,
    /// CD and DE); S1 stays for the minimum Cs of 12.8-6.</summary>
    private static IEnumerable<CodeParam> Asce722() =>
    [
        new("R", "Response modification R", "8"), new("Omega", "Overstrength Ω0", "3"), new("Cd", "Deflection amplification Cd", "5.5"),
        new("I", "Importance factor Ie", "1"), new("S1", "S1 (g)", "0.6"), new("TL", "Long period TL (s)", "8"),
        new("SiteClass", "Site class", "D", ParamKind.Choice, ["A", "B", "BC", "C", "CD", "D", "DE", "E"]),
        new("SDS", "SDS (g)", "", Help: "Needed: from the USGS Seismic Design Geodatabase for the site class (ASCE 7-22 has no Fa and Fv tables)."),
        new("SD1", "SD1 (g)", "", Help: "Needed: from the USGS Seismic Design Geodatabase for the site class."),
        new("CuCap", "Cap T at Cu Ta", "Yes", ParamKind.Choice, ["Yes", "No"]),
    ];

    private static IEnumerable<CodeParam> Ubc() =>
    [
        new("Z", "Seismic zone factor Z", "0.4", ParamKind.Choice, ["0.075", "0.15", "0.2", "0.3", "0.4"]),
        new("SoilType", "Soil profile", "SD", ParamKind.Choice, ["SA", "SB", "SC", "SD", "SE"]),
        new("Ca", "Ca", "", Help: "Blank: from Z and the soil."), new("Cv", "Cv", "", Help: "Blank: from Z and the soil."),
        new("Na", "Near source Na", "1"), new("Nv", "Near source Nv", "1"),
        new("R", "R", "8.5"), new("I", "Importance factor I", "1"),
    ];

    private static IEnumerable<CodeParam> Ec8(bool ecp) =>
    [
        new("ag", "Design ground acceleration agR (g)", ecp ? "0.15" : "0.25"),
        new("GammaI", "Importance factor γI", "1"),
        new("Ground", "Ground type", "C", ParamKind.Choice, ecp ? ["A", "B", "C", "D"] : ["A", "B", "C", "D", "E"]),
        new("SpectrumType", "Spectrum type", "1", ParamKind.Choice, ["1", "2"]),
        new("q", "Behaviour factor q", ecp ? "5" : "3.9"),
        new("Beta", "Lower bound β", "0.2"),
        new("Lambda", "Correction λ", "", Help: "Blank: 0.85 when T ≤ 2 TC and the building has more than two stories, else 1."),
        new("S", "Soil factor S", "", Help: "Blank: from the ground type."), new("TB", "TB (s)", ""), new("TC", "TC (s)", ""), new("TD", "TD (s)", ""),
    ];

    private static IEnumerable<CodeParam> Nbcc() =>
    [
        new("Sa02", "S(0.2) (g)", "0.6"), new("Sa05", "S(0.5) (g)", "0.4"), new("Sa10", "S(1.0) (g)", "0.2"), new("Sa20", "S(2.0) (g)", "0.1"),
        new("Sa50", "S(5.0) (g)", "0.03"), new("Sa100", "S(10.0) (g)", "0.01"),
        new("Mv", "Higher mode factor Mv", "1"), new("IE", "Importance factor IE", "1"), new("Rd", "Ductility Rd", "4"), new("Ro", "Overstrength Ro", "1.7"),
    ];

    private static IEnumerable<CodeParam> Is1893() =>
    [
        new("Z", "Zone factor Z", "0.24", ParamKind.Choice, ["0.10", "0.16", "0.24", "0.36"]),
        new("Soil", "Soil type", "II", ParamKind.Choice, ["I", "II", "III"]),
        new("I", "Importance factor I", "1"), new("R", "Response reduction R", "5"),
    ];

    private static IEnumerable<CodeParam> UserSpectrum() =>
    [
        new("Spectrum", "Spectrum points: T Sa ...", "0 0.4 0.2 1 0.6 1 2 0.3 4 0.15", ParamKind.Text, Help: "Periods (s) and Sa (g) in pairs, as in a code spectrum."),
        new("R", "Reduction R (or q)", "1"), new("I", "Importance factor", "1"), new("K", "Height exponent k", "", Help: "Blank: 1 up to 0.5 s, 2 from 2.5 s."),
        new("Min", "Minimum Cs", "0"),
    ];

    private static IEnumerable<CodeParam> UserLoads(bool wind) =>
    [
        new("Loads", wind ? "Story forces: story Fx Fy Mz; ..." : "Story forces: story Fx Fy Mz; ...", "", ParamKind.Text,
            Help: "One story per item, in the model's units, e.g. \"Story1 100 0 0; Story2 200 0 0\". Applied at each story's mass center."),
        .. wind ? [] : new[] { new CodeParam("Ecc", "Eccentricity ratio", "0") },
    ];

    private static IEnumerable<CodeParam> WindCommon(string speed, string unit) =>
    [
        new("Angle", "Wind direction (degrees from X)", "0"),
        new("Speed", "Basic wind speed", speed), new("SpeedUnit", "Speed unit", unit, ParamKind.Choice, ["m/s", "km/h", "mph"]),
        new("Cpw", "Windward coefficient", "0.8"), new("Cpl", "Leeward coefficient", "0.5"),
        new("Width", "Exposure width", "", Help: "Blank: the plan size across the wind, from the model."),
    ];

    private static readonly string[] AsceExposure = ["B", "C", "D"];

    // Built on first use, after every static list below it (ProgramCodes, FixedWords) is set.
    private static readonly Lazy<IReadOnlyList<LateralCode>> all = new(Build);

    public static IReadOnlyList<LateralCode> All => all.Value;

    private static List<LateralCode> Build()
    {
        var list = new List<LateralCode>
        {
            new("User Coefficient", Seismic, "user-coefficient", P(Direction(), Range(), [new("C", "Base shear coefficient C", "0.1"), new("K", "Height exponent K", "1")]),
                "V = C W, spread up the height by w h^K."),
            new("User Loads", Seismic, "user-loads", P(UserLoads(false), Range()), "Story forces you give, at each story's mass center."),
            new("User Spectrum", Seismic, "user-spectrum", P(Direction(), Range(), Period("0.0466", "0.9"), UserSpectrum()),
                "Any code: V = Sa(T) I / R W from the spectrum points you give, spread by w h^k."),
        };
        list.Add(new("ASCE 7-22", Seismic, "asce7", P(Direction(), Range(), Period("0.0466", "0.9"), Asce722()),
            "Equivalent lateral force (ASCE 7-22 12.8): Cs = SDS / (R/Ie), capped by SD1/T and SD1 TL/T², at least 0.044 SDS Ie and 0.01; k from T. SDS and SD1 from the USGS geodatabase."));
        // Each takes Fa and Fv from its own ASCE 7 edition (SiteCoefficients): 7-05 and 7-10 for IBC 2006 to 2015, 7-16 after.
        foreach (var (code, cu) in new[] { ("ASCE 7-16", true), ("ASCE 7-10", true), ("ASCE 7-05", true), ("IBC 2021", true), ("IBC 2018", true),
                     ("IBC 2015", true), ("IBC 2012", true), ("IBC 2009", true), ("IBC 2006", true), ("SBC 301-2018", true), ("KBC 2016", true) })
            list.Add(new(code, Seismic, "asce7", P(Direction(), Range(), Period("0.0466", "0.9"), Asce(cu)),
                "Equivalent lateral force (ASCE 7 12.8): Cs = SDS / (R/Ie), capped by SD1/T and SD1 TL/T², at least 0.044 SDS Ie and 0.01; k from T."));
        // NSCP 2015 (section 208) is the UBC 97 static force procedure: Z, Ca, Cv, Na, Nv.
        foreach (var code in new[] { "UBC 97", "NSCP 2015", "UBC 94", "BOCA 96", "NBC 97" })
            list.Add(new(code, Seismic, "ubc97", P(Direction(), Range(), Period("0.0731", "0.75"), Ubc()),
                "UBC 97 1630.2: V = Cv I W / (R T), at most 2.5 Ca I W / R, at least 0.11 Ca I W (and 0.8 Z Nv I W / R in zone 4), with Ft at the top."));
        // For an ETABS model Italian NTC 2008 and 2018 are ETABS's own words instead (ProgramCodes): its record takes PGA,
        // F0 and Tc*, which the Eurocode 8 inputs have no place for (every-button test 2026-12-06).
        foreach (var code in new[] { "Eurocode 8 2004", "Italian NTC 2018", "Italian NTC 2008" })
            list.Add(new(code, Seismic, "ec8", P(Direction(), Range(), Period("0.075", "0.75"), Ec8(false)),
                "Lateral force method (EN 1998-1 4.3.3.2): Fb = Sd(T1) λ W, design spectrum 3.2.2.5, spread by z m."));
        list.Add(new("ECP 201-2012", Seismic, "ec8", P(Direction(), Range(), Period("0.075", "0.75"), Ec8(true)),
            "Egyptian code ECP 201: the Eurocode 8 lateral force method with the Egyptian zone values; check S, TB, TC and TD against its tables.", "Modeler"));
        foreach (var code in new[] { "NBCC 2020", "NBCC 2015", "NBCC 2010", "NBCC 2005" })
            list.Add(new(code, Seismic, "nbcc", P(Direction("0.10"), Range(), Period("0.075", "0.75"), Nbcc()),
                "NBCC 4.1.8.11: V = S(Ta) Mv IE W / (Rd Ro), at least S(4.0) or S(2.0), for Rd ≥ 1.5 at most 2/3 S(0.2) (2015 and 2020: or S(0.5) if larger), with Ft at the top; accidental eccentricity 0.10 Dn."));
        foreach (var code in new[] { "IS 1893:2016", "IS 1893:2002" })
            list.Add(new(code, Seismic, "is1893", P(Direction(), Range(), Period("0.075", "0.75"), Is1893()),
                "IS 1893 7.2: Ah = Z/2 · I/R · Sa/g, spread by W h²."));

        list.Add(new("User Loads", Wind, "user-loads", P(UserLoads(true), Range()), "Story wind forces you give."));
        list.Add(new("User Pressure", Wind, "user-pressure", P(WindCommon("0", "m/s").Where(p => p.Key is "Angle" or "Width"), Range(),
            [new("Profile", "Design pressure by height: z p ...", "0 1 10 1.2 30 1.5", ParamKind.Text, Help: "Heights (model length) and net pressure (force per area), in pairs; any code's pressures."),
             new("Factor", "Factor", "1")]),
            "Any code: the net pressure you give at each height, times the story's exposed area."));
        foreach (var code in new[] { "ASCE 7-22", "ASCE 7-16", "ASCE 7-10", "ASCE 7-05", "IBC 2021", "IBC 2018", "IBC 2015", "IBC 2012", "SBC 301-2018" })
            list.Add(new(code, Wind, "asce7-wind", P(WindCommon(code.EndsWith("05") ? "90" : "115", "mph"), Range(),
                [new("Exposure", "Exposure", "C", ParamKind.Choice, AsceExposure), new("Kzt", "Topographic Kzt", "1"), new("Kd", "Directionality Kd", "0.85"),
                 new("Ke", "Ground elevation Ke", "1"), new("G", "Gust factor G", "0.85"), new("Iw", "Importance (ASCE 7-05)", "1"),
                 // Named as SAP2000's Set call names them, so a live program takes the same case.
                 new("ASCECase", "Wind load case (Fig. 27.3-8)", "5", ParamKind.Choice, ["1", "2", "3", "4", "5"],
                     "5: all four cases, as CSI makes them (the Modeler's pattern holds case 1 and lists the others' shear and torsion). 1 to 4: that case only, one pattern each."),
                 new("ASCEe1", "Eccentricity e1 (of the width)", "0.15", Help: "Cases 2 and 4: ±0.15 of the width across the wind; give -0.15 for the other side."),
                 new("ASCEe2", "Eccentricity e2 (of the 90° width)", "0.15", Help: "Case 4: ±0.15 of the width across the 90° wind.")]),
                "MWFRS directional procedure (ASCE 7 27.3): qz = 0.613 Kz Kzt Kd Ke V², p = q G Cp, windward at qz, leeward at qh."));
        foreach (var code in new[] { "Eurocode 1 2005", "ECP 201-2012" })
            list.Add(new(code, Wind, "ec1-wind", P(WindCommon("28", "m/s"), Range(),
                [new("Terrain", "Terrain category", "II", ParamKind.Choice, ["0", "I", "II", "III", "IV"]), new("Co", "Orography co", "1"),
                 new("CsCd", "Structural factor cs cd", "1"), new("Rho", "Air density (kg/m³)", "1.25")]),
                code.StartsWith("ECP") ? "Egyptian wind loading through the EN 1991-1-4 profile: qp(z) = [1 + 7 Iv] ½ ρ vm²; check the factors against the Egyptian code." : "EN 1991-1-4: qp(z) = [1 + 7 Iv(z)] ½ ρ vm(z)², vm = cr co vb, F = cs cd cf qp A.",
                code.StartsWith("ECP") ? "Modeler" : "ETABS, SAP2000"));
        foreach (var code in new[] { "IS 875:2015", "IS 875:1987" })
            list.Add(new(code, Wind, "is875-wind", P(WindCommon("44", "m/s"), Range(),
                [new("Category", "Terrain category", "2", ParamKind.Choice, ["1", "2", "3", "4"]), new("k1", "Risk k1", "1"), new("k3", "Topography k3", "1"), new("k4", "Importance k4", "1")]),
                "IS 875 Part 3: Vz = Vb k1 k2 k3 k4, pz = 0.6 Vz², with k2 from the terrain category and height."));
        foreach (var (kind, name, words) in ProgramCodes)
            list.Add(new(name, kind, ProgramFamily, ProgramParams(kind, name, words),
                $"{name} as ETABS 23.2 defines it: ETABS works the story forces out itself when it analyses the model.", "ETABS"));
        return list;
    }

    /// <summary>The family of ETABS's own codes the Engine has no method of its own for: their inputs are ETABS's own
    /// words, written into the model file as ETABS's record of the code, and ETABS works the forces out when it analyses
    /// (house rule: results come from the program).</summary>
    public const string ProgramFamily = "program";

    /// <summary>ETABS 23.2's other codes (Define > Load Patterns, the Auto Lateral Load lists; coordinator 2026-12-05: the
    /// Engine offers exactly ETABS's 31 seismic and 28 wind codes), each with the words of ETABS's own record at its
    /// defaults, as ETABS saved it (request 11, L03 seismic and L04 wind, read back from the saved .EDB). In a wind code
    /// "|" stands where the stories go.</summary>
    internal static readonly (string Kind, string Name, string Words)[] ProgramCodes =
    [
        (Seismic, "AS 1170.4:2024", "PERIODTYPE \"PROGCALC\" KT 0.075 SITECLASS C KP 1.3 Z 0.09 SP 0.77 MU 2"),
        (Seismic, "AS 1170 2007", "PERIODTYPE \"PROGCALC\" KT 0.075 SITECLASS C KP 1.3 Z 0.09 SP 0.77 MU 2"),
        (Seismic, "ASCE 7-02", "PERIODTYPE \"PROGCALC\" CT 0.035 SEISMICGROUP \"I\" SITECLASS \"C\" Ss 1 S1 0.4 R 8"),
        (Seismic, "Dominican Republic R-001", "PERIODTYPE \"PROGCALC\" Ss 1.55 S1 0.75 Fa 1 Fv 1.3 U 1 R 5.5"),
        (Seismic, "KBC 2009", "PERIODTYPE \"PROGCALC\" CTTYPE 0 R 8 OMEGA 3 CD 5.5 I 1 SITECLASS \"SB\" Ss 2.29 S1 0.869"),
        (Seismic, "KDS 41 17 00:2019", "PERIODTYPE \"PROGCALC\" CTTYPE 0 R 8 OMEGA 3 CD 5.5 I 1 SWAVE \"YES\" SITECLASS \"S2\" ZONE \"I\" S 1.55 TL 8"),
        (Seismic, "KDS 41 17 00:2024", "PERIODTYPE \"PROGCALC\" CTTYPE 0 R 8 OMEGA 3 CD 5.5 I 1 SWAVE \"YES\" SITECLASS \"S2\" ZONE \"I\" S 1.55 TL 8"),
        (Seismic, "NBCC 2025", "PERIODTYPE \"PROGCALC\" CTTYPE 0 STRUCTURETYPE \"SMF\" Rd 5 Ro 1.5 IE 1 Mv 1 S02 1 S05 0.68 S1 0.34 S2 0.18 S5 0.025 S10 0.0083"),
        (Seismic, "NBCC 95", "TYPE \"MOMFRAME\" PERIODTYPE \"PROGCALC\" Za 4 Zv 4 I 1 F 1.3 R 4"),
        (Seismic, "NEHRP 97", "PERIODTYPE \"PROGCALC\" CT 0.035 SEISMICGROUP \"I\" SITECLASS \"C\" Ss 1 S1 0.4 R 8"),
        (Seismic, "NZS 1170 2004", "PERIODTYPE \"PROGCALC\" SITECLASS C Z 0.4 R 1.3 D 20 SP 0.7 MU 3 CONSIDERSP NO CONSSSTORY NO"),
        (Seismic, "TCVN 9386:2012", "PERIODTYPE \"PROGCALC\" AG 0.4 GROUNDTYPE B Q 2 LAMBDA 1"),
        (Seismic, "TSC-2007", "PERIODTYPE \"PROGCALC\" Ct 0.05 SEISMICZONE \"Zone 1\" SITECLASS \"Z2\" AO 0.4 I 1 R 8"),
        (Seismic, "Italian NTC 2018", NtcWords),
        (Seismic, "Italian NTC 2008", NtcWords),
        (Seismic, "TSC-2018", "PERIODTYPE \"PROGCALC\" CTTYPE 0 R 8 D 3 I 1 SITECLASS \"ZB\" Ss 2.29 S1 0.869 TL 8"),
        (Wind, "AS/NZS 1170.2:2021", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VR 50 TERRAIN \"TC2\" MD 1 MC 1 MZ 1 MS 1 MT 1 CDYN 1 KA 1 KC 1 KL 1 KP 1 CASE 1"),
        (Wind, "AS/NZS 1170.2:2011", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VR 50 TERRAIN \"TC2\" MD 1 MZ 1 MS 1 MT 1 CDYN 1 KA 1 KC 1 KL 1 KP 1 CASE 1"),
        (Wind, "AS/NZS 1170.2:2002", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VR 50 TERRAIN \"3\" MD 1 MZ 1 MS 1 MT 1 CDYN 1 KA 1 KC 1 KL 1 KP 1"),
        (Wind, "ASCE 7-02", "EXPOSUREFROM \"DIAPHRAGMS\" USERCP \"No\" | SPEED 85 EXPOSURE \"B\" I 1 KZT 1 GUSTFACTOR 0.85 KD 0.85 CASE 1 E1 0.15 E2 0.15"),
        (Wind, "ASCE 7-95", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | SPEED 85 EXPOSURE \"B\" I 1 KZT 1 GUSTFACTOR 0.85"),
        (Wind, "ASCE 7-88", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | SPEED 85 EXPOSURE \"B\" I 1 GUSTFACTOR 0.85"),
        (Wind, "BS 6399-95", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.3 | VE 30 CA 1 CR 0.25"),
        (Wind, "Italian NTC 2018", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VB 35 TERRAIN \"III\" TOP 1 DYN 1"),
        (Wind, "Italian NTC 2008", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VB 35 TERRAIN \"III\" TOP 1 DYN 1"),
        (Wind, "KBC 2016", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | V0 35 EXPOSURE \"C\" GUSTFACTOR 1 KZT 1 IW 1"),
        (Wind, "Mexican", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VELOCITY 35"),
        (Wind, "NBCC 2025", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VELOCITYPRESSURE 0.7 CG 2 CT 1 IW 1 TERRAINTYPE \"OPEN\" CASE 1 E1 0.15 E2 0.15"),
        (Wind, "NBCC 2020", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VELOCITYPRESSURE 0.7 CG 2 CT 1 IW 1 TERRAINTYPE \"OPEN\" CASE 1 E1 0.15 E2 0.15"),
        (Wind, "NBCC 2015", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VELOCITYPRESSURE 0.7 CG 2 CT 1 IW 1 TERRAINTYPE \"OPEN\" CASE 1 E1 0.15 E2 0.15"),
        (Wind, "NBCC 2010", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VELOCITYPRESSURE 0.7 GUSTFACTOR 2 IW 1 TERRAINTYPE \"OPEN\""),
        (Wind, "NBCC 2005", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VELOCITYPRESSURE 0.7 GUSTFACTOR 2 IW 1"),
        (Wind, "NBCC 95", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | VELOCITYPRESSURE 0.7 GUSTFACTOR 2"),
        (Wind, "TCVN 2737:2023", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | WPRESSURE 0.45 TERRAIN \"C\" Gf 0.85"),
        (Wind, "TCVN 2737:1995", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.6 | WPRESSURE 0.45 TERRAIN \"B\" XI 1.31 ZETA 0.44 V 0.6"),
        (Wind, "Turkish TS 498-97", "EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.8 LEEWARDCP 0.5 | V 30 CR 1"),
    ];

    // L03 S13/S14: Italian NTC 2008 and 2018 at ETABS's defaults (the same words in both).
    private const string NtcWords = "PERIODTYPE \"PROGCALC\" CT 0.035 OPTION USER PGA 0.1972 F0 2.4438 TCS 0.3332 LIMITSTATE \"SLV\" USAGECLASS \"II\" NOMINALLIFE 50 "
        + "SPECTYPE \"DH\" SOILTYPE \"B\" TOPOGRAPHY \"T1\" HOVERHRATIO 1 XI 5 Q 1 LAMBDA 0.85";

    /// <summary>The words of ETABS's record of one of <see cref="ProgramCodes"/>, at its defaults.</summary>
    public static string ProgramWords(LateralCode code) => ProgramCodes.First(c => c.Kind == code.Kind && c.Name == code.Name).Words;

    /// <summary>Words a program code writes as they are, not as inputs.</summary>
    public static readonly string[] FixedWords = ["EXPOSUREFROM", "USERCP", "OPTION"];

    /// <summary>The words that give the period other than the user's: left out when PERIODTYPE is USER.</summary>
    public static readonly string[] PeriodWords = ["CT", "Ct", "CTTYPE", "KT"];

    /// <summary>The inputs of a program code: direction (or wind angle) and stories, then each word of ETABS's record with
    /// its default, an option word with the values ETABS's own files have shown for it (the reader's word list), and the
    /// user period when the code takes one.</summary>
    private static List<CodeParam> ProgramParams(string kind, string name, string words)
    {
        var spec = SpecOf(kind, name);
        var tokens = spec.Replace("[", " ").Replace("]", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string[]? Options(string key)
        {
            var t = tokens.FirstOrDefault(x => x.StartsWith(key + ":", StringComparison.Ordinal) && x.IndexOfAny(['\'', '^']) > 0);
            return t?[(t.IndexOfAny(['\'', '^']) + 1)..].Split(',').Where(o => o != "_").Select(o => o.Replace('~', ' ')).ToArray();
        }
        var list = new List<CodeParam>();
        if (kind == Seismic) list.AddRange(Direction());
        else list.Add(new("Angle", "Wind direction (degrees from X)", "0"));
        list.AddRange(Range());
        var w = E2k.E2kText.Tokenize(words.Replace("|", " "));
        for (var i = 0; i + 1 < w.Count; i += 2)
        {
            var key = w[i];
            if (FixedWords.Contains(key)) continue;
            var value = E2k.E2kText.Unquote(w[i + 1]);
            list.Add(Options(key) is { Length: > 0 } options ? new(key, key, value, ParamKind.Choice, options)
                : E2k.E2kText.TryNumber(value, out _) ? new(key, key, value) : new(key, key, value, ParamKind.Text));
            if (key == "PERIODTYPE" && UserPeriodWord(spec) is { } user) list.Add(new(user, user, "", Help: "The period when PERIODTYPE is USER."));
        }
        return list;
    }

    /// <summary>The reader's word list of an ETABS code (EdbModel.Writer), "" when it has none.</summary>
    public static string SpecOf(string kind, string name) =>
        (kind == Seismic ? ProgramFiles.EdbModel.Writer.SeismicSpecs : ProgramFiles.EdbModel.Writer.WindSpecs).Values.FirstOrDefault(v => v.Code == name).Words ?? "";

    /// <summary>The word of a code's user period (USERT, or USERT1 in Chinese 2010 and Dominican R-001).</summary>
    public static string? UserPeriodWord(string spec) => spec.Contains("USERT1:", StringComparison.Ordinal) ? "USERT1" : spec.Contains("USERT:", StringComparison.Ordinal) ? "USERT" : null;

    /// <summary>The group box of the programs' Modify Lateral Load Pattern form a code input sits in (ETABS 23.2, SAP2000
    /// 26.3: Direction and Eccentricity, Time Period, Story Range, Factors, Seismic Coefficients; for wind Exposure and
    /// Pressure Coefficients, Exposure Height, Wind Coefficients, Wind Case), so the Engine's form is laid out as theirs.</summary>
    public static string Group(LateralCode code, CodeParam p)
    {
        var wind = code.Kind == Wind;
        return p.Key switch
        {
            "Dir" or "Ecc" => wind ? "Exposure and Pressure Coefficients" : "Direction and Eccentricity",
            "Period" or "System" or "Ct" or "x" or "UserT" or "CuCap" or "PERIODTYPE" or "USERT" or "USERT1" or "CT" or "CTTYPE" or "KT" => "Time Period",
            "TopStory" or "BottomStory" => wind ? "Exposure Height" : "Story Range",
            "Angle" or "Width" or "Cpw" or "Cpl" => "Exposure and Pressure Coefficients",
            "ASCECase" or "ASCEe1" or "ASCEe2" => "Wind Case",
            "Loads" => wind ? "User Wind Loads" : "User Loads",
            "Spectrum" => "Spectrum",
            "Profile" or "Factor" => "Pressure",
            "R" or "Omega" or "Cd" or "I" or "IE" or "GammaI" or "q" or "Beta" or "Lambda" or "Mv" or "Rd" or "Ro" or "K" or "Min" or "C" => "Factors",
            _ => wind ? "Wind Coefficients" : "Seismic Coefficients",
        };
    }

    /// <summary>The codes of one kind (Seismic or Wind).</summary>
    public static IEnumerable<LateralCode> Of(string kind) => All.Where(c => c.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase));

    /// <summary>The codes ETABS 23.2 itself lists, by the Engine's names: every one saved by ETABS in request 11 (L03 seismic,
    /// L04 wind, L05 user loads; run copy, 2026-12-05). Ahmed 2026-12-05: "Remove any codes the ETABS doesn't have, we
    /// need to have exactly the ETABS input as is": an ETABS model offers these only.</summary>
    private static readonly HashSet<string> Etabs = new(StringComparer.Ordinal)
    {
        "Seismic|User Coefficient", "Seismic|User Loads", "Seismic|ASCE 7-22", "Seismic|ASCE 7-16", "Seismic|ASCE 7-10", "Seismic|ASCE 7-05", "Seismic|KBC 2016",
        "Seismic|UBC 97", "Seismic|Eurocode 8 2004", "Seismic|NBCC 2020", "Seismic|NBCC 2015",
        "Seismic|NBCC 2010", "Seismic|NBCC 2005", "Seismic|IS 1893:2016", "Seismic|IS 1893:2002",
        "Wind|User Loads", "Wind|ASCE 7-22", "Wind|ASCE 7-16", "Wind|ASCE 7-10", "Wind|ASCE 7-05", "Wind|Eurocode 1 2005", "Wind|IS 875:2015", "Wind|IS 875:1987",
    };

    /// <summary>The Engine's codes SAP2000 26.3 itself lists, each by the name of its own table ("Auto Seismic - IBC2006",
    /// "Auto Wind - ASCE7-10": SapLoadTables, SAP2000 26.3's tables, PR 281 2026-11-27). Ehab 2026-12-07 (SAP2000 bug 1 of
    /// the 0.4.113 test): a SAP2000 model offers only the codes SAP2000 has. SAP2000 26.3 has no ASCE 7-10 or 7-05 seismic,
    /// no IBC 2015 to 2021, SBC 301, NSCP, NBC 97, ECP 201 or user spectrum, and no IBC, SBC or ECP wind or user pressure.
    /// UBC 94, BOCA 96 and Italian NTC 2018 and 2008 are SAP2000 codes too, but the Engine's inputs for them are another
    /// code's (UBC 97's Ca, Cv, Na and Nv; Eurocode 8's ag and q), which SAP2000's own tables have no place for (UBC94: Rw,
    /// Z, S, I; BOCA96: R, Aa, Av, S; NTC: ag/g, F0, Tc*), so they are not offered: one code never stands in for another.</summary>
    public static readonly IReadOnlyDictionary<string, string> Sap2000 = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Seismic|User Coefficient"] = "User Coefficient", ["Seismic|User Loads"] = "User Loads", ["Seismic|ASCE 7-22"] = "ASCE 7-22",
        ["Seismic|ASCE 7-16"] = "ASCE 7-16", ["Seismic|IBC 2012"] = "IBC2012", ["Seismic|IBC 2009"] = "IBC2009", ["Seismic|IBC 2006"] = "IBC2006",
        ["Seismic|KBC 2016"] = "KBC 2016", ["Seismic|UBC 97"] = "UBC97", ["Seismic|Eurocode 8 2004"] = "Eurocode8 2004",
        ["Seismic|NBCC 2020"] = "NBCC 2020", ["Seismic|NBCC 2015"] = "NBCC 2015", ["Seismic|NBCC 2010"] = "NBCC 2010", ["Seismic|NBCC 2005"] = "NBCC 2005",
        ["Seismic|IS 1893:2016"] = "IS 1893:2016", ["Seismic|IS 1893:2002"] = "IS1893:2002",
        ["Wind|User Loads"] = "User", ["Wind|ASCE 7-22"] = "ASCE 7-22", ["Wind|ASCE 7-16"] = "ASCE 7-16", ["Wind|ASCE 7-10"] = "ASCE7-10", ["Wind|ASCE 7-05"] = "ASCE7-05",
        ["Wind|Eurocode 1 2005"] = "Eurocode1 2005", ["Wind|IS 875:2015"] = "IS 875-2015", ["Wind|IS 875:1987"] = "IS875-1987",
    };

    /// <summary>The Engine's inputs SAP2000 26.3's own table of the code has no field for (SapLoadTables.Fields, SAP2000
    /// 26.3's tables): not offered on a SAP2000 model, so the code is SAP2000's as it has it (Ehab 2026-12-07, SAP2000 bug 1
    /// of the 0.4.113 test). The cap of T at Cu Ta is no switch in SAP2000 (its tables have PeriodCalc, CtAndX and UserT
    /// only); "Auto Wind - ASCE 7-16", "ASCE7-10" and "ASCE7-05" have no Ke and "ASCE 7-22" no I; "Eurocode8 2004" has no
    /// importance factor; "NBCC 2010" and "NBCC 2005" stop at S(4.0) and S(2.0); "KBC 2016" has no TL; "IS875-1987" no k4.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Sap2000Lacks = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Seismic|ASCE 7-22"] = ["CuCap"], ["Seismic|ASCE 7-16"] = ["CuCap"], ["Seismic|IBC 2012"] = ["CuCap"], ["Seismic|IBC 2009"] = ["CuCap"],
        ["Seismic|IBC 2006"] = ["CuCap"], ["Seismic|KBC 2016"] = ["CuCap", "TL"], ["Seismic|Eurocode 8 2004"] = ["GammaI"],
        ["Seismic|NBCC 2010"] = ["Sa50", "Sa100"], ["Seismic|NBCC 2005"] = ["Sa50", "Sa100"],
        ["Wind|ASCE 7-22"] = ["Iw"], ["Wind|ASCE 7-16"] = ["Ke"], ["Wind|ASCE 7-10"] = ["Ke"], ["Wind|ASCE 7-05"] = ["Ke"], ["Wind|IS 875:1987"] = ["k4"],
    };

    /// <summary>SAP2000 26.3's own defaults where they are not the Engine's: what its Load Patterns form gives each code,
    /// as its P1 save of 2026-12-14 kept them (pc-captures/tonight/results/P1, the "Auto Seismic - ..." rows of P1.$2k).
    /// A SAP2000 model offers these, so a code left at its defaults is SAP2000's own record (SdbEdits.SetAutoSeismicSaved).
    /// SAP2000's "0.028ft, 0.8" (and KBC's "0.085m, 0.75", NBCC's "Steel MF") is the steel moment frame; KBC's SB is B.</summary>
    public static readonly IReadOnlyDictionary<string, KeyValuePair<string, string>[]> SapDefaults = new Dictionary<string, KeyValuePair<string, string>[]>(StringComparer.Ordinal)
    {
        // ASCE 7-22: P18b's row at the form's defaults (pc-captures/sap-forms/P18, 2026-12-16), site class SAP2000's DEFAULT.
        ["Seismic|ASCE 7-22"] = Kv(("System", "Steel moment frame"), ("SDS", "1.93"), ("SD1", "1.45"), ("S1", "0.869"), ("TL", "1"), ("SiteClass", "DEFAULT")),
        ["Seismic|ASCE 7-16"] = Kv(("System", "Steel moment frame"), ("Ss", "2.29"), ("S1", "0.869"), ("SiteClass", "B")),
        ["Seismic|IBC 2012"] = Kv(("System", "Steel moment frame"), ("Ss", "2.29"), ("S1", "0.869"), ("SiteClass", "B")),
        ["Seismic|IBC 2009"] = Kv(("System", "Steel moment frame"), ("Ss", "2.29"), ("S1", "0.869"), ("SiteClass", "B")),
        ["Seismic|IBC 2006"] = Kv(("System", "Steel moment frame"), ("Ss", "2.29"), ("S1", "0.869"), ("SiteClass", "B")),
        ["Seismic|KBC 2016"] = Kv(("System", "Steel moment frame"), ("Ss", "2.29"), ("S1", "0.869"), ("SiteClass", "B")),
        ["Seismic|UBC 97"] = Kv(("SoilType", "SC")),
        ["Seismic|Eurocode 8 2004"] = Kv(("ag", "0.4"), ("Ground", "B"), ("q", "2")),
        ["Seismic|NBCC 2020"] = Kv(("System", "Steel moment frame"), ("Sa02", "1"), ("Sa05", "0.68"), ("Sa10", "0.34"), ("Sa20", "0.18"), ("Sa50", "0.1"), ("Sa100", "0.1"), ("Rd", "5"), ("Ro", "1.5")),
        ["Seismic|NBCC 2015"] = Kv(("System", "Steel moment frame"), ("Sa02", "1"), ("Sa05", "0.68"), ("Sa10", "0.34"), ("Sa20", "0.18"), ("Sa50", "0.1"), ("Sa100", "0.1"), ("Rd", "5"), ("Ro", "1.5")),
        ["Seismic|NBCC 2010"] = Kv(("System", "Steel moment frame"), ("Sa02", "1"), ("Sa05", "0.68"), ("Sa10", "0.34"), ("Sa20", "0.18"), ("Rd", "5"), ("Ro", "1.5")),
        ["Seismic|NBCC 2005"] = Kv(("System", "Steel moment frame"), ("Sa02", "1"), ("Sa05", "0.68"), ("Sa10", "0.34"), ("Sa20", "0.18"), ("Rd", "5"), ("Ro", "1.5")),
        // IS 875-2015 wind: SAP2000's importance factor 1.15 (P12, P14 2026-12-14: "Auto Wind - IS 875-2015" ImportanceFac).
        ["Wind|IS 875:2015"] = Kv(("k4", "1.15")),
        ["Seismic|IS 1893:2016"] = Kv(("Z", "0.36")),
        ["Seismic|IS 1893:2002"] = Kv(("Z", "0.36")),
    };

    private static KeyValuePair<string, string>[] Kv(params (string Key, string Value)[] pairs) => pairs.Select(p => KeyValuePair.Create(p.Key, p.Value)).ToArray();

    /// <summary>A code's inputs on a model made for <paramref name="target"/>: on SAP2000 without those SAP2000 lacks
    /// (<see cref="Sap2000Lacks"/>); a left-out input keeps its default in the Engine's own forces.</summary>
    /// <remarks>
    /// SAP2000's period has a third choice the Engine's own has not, Program Calc (its tables' PeriodCalc "Prog Calc", the
    /// default of its form: every SAP2000 26.3 save has it); SAP2000 works the period out when it runs, and the Engine's
    /// own story forces take Ct h^x meanwhile (Ehab 2026-12-07).</remarks>
    public static IEnumerable<CodeParam> Params(LateralCode code, string target)
    {
        if (!target.Equals("sap2000", StringComparison.OrdinalIgnoreCase)) return code.Params;
        var lacks = Sap2000Lacks.GetValueOrDefault(code.Kind + "|" + code.Name) ?? [];
        var own = SapDefaults.GetValueOrDefault(code.Kind + "|" + code.Name);
        return code.Params.Where(p => !lacks.Contains(p.Key, StringComparer.OrdinalIgnoreCase))
            .Select(p => p.Key == "Period" && p.Kind == ParamKind.Choice ? p with { Default = SapProgramCalc, Choices = [SapProgramCalc, .. p.Choices ?? []],
                Help = "Program Calc: SAP2000 works the period out when it runs (its default); the Engine's own story forces take Ct h^x meanwhile. " + p.Help } : p)
            // A SAP2000 default that is not one of the Engine's choices is SAP2000's own (ASCE 7-22's site class DEFAULT, P18b).
            .Select(p => own?.FirstOrDefault(o => o.Key == p.Key) is { Key: not null } o
                ? p with { Default = o.Value, Choices = p.Choices is { } c && !c.Contains(o.Value, StringComparer.OrdinalIgnoreCase) ? [o.Value, .. c] : p.Choices } : p);
    }

    /// <summary>SAP2000's program-calculated period, as a SAP2000 model offers it.</summary>
    public const string SapProgramCalc = "Program Calc";

    /// <summary>The codes a model made for <paramref name="target"/> offers: for ETABS only ETABS's own, for SAP2000 only
    /// SAP2000's own (<see cref="Sap2000"/>); SAFE keeps the whole list.</summary>
    public static IEnumerable<LateralCode> Of(string kind, string target) =>
        Of(kind).Where(c => target.Equals("etabs", StringComparison.OrdinalIgnoreCase) ? Etabs.Contains(c.Kind + "|" + c.Name) || c.Family == ProgramFamily
            : target.Equals("sap2000", StringComparison.OrdinalIgnoreCase) ? Sap2000.ContainsKey(c.Kind + "|" + c.Name) && c.Family != ProgramFamily
            : c.Family != ProgramFamily);

    private static string Norm(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    public static LateralCode? Find(string kind, string name) =>
        Of(kind).FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Of(kind).FirstOrDefault(c => Norm(c.Name) == Norm(name));

    /// <summary>A code by its name among those <paramref name="target"/> offers.</summary>
    public static LateralCode? Find(string kind, string name, string target) =>
        Of(kind, target).FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Of(kind, target).FirstOrDefault(c => Norm(c.Name) == Norm(name));
}
