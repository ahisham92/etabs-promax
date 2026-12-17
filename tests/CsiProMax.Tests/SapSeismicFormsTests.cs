using System.Text.RegularExpressions;
using CsiProMax.Lateral;
using CsiProMax.Model;

/// <summary>SAP2000 26.3's Define > Load Patterns and its Auto Seismic forms in the Engine, as pictured on Ahmed's PC on
/// 2026-12-17 (field/reference-forms/sap2000/Define/Load Patterns and its Auto Seismic folder): each form's title, group
/// boxes and labels, and the codes the Engine keeps as its own going in through set_lateral_load, so the .SDB save
/// writes SAP2000's own record.</summary>
static class SapSeismicFormsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Html() => File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));

    // The form's code (SAP2000's table name) and its pictured title.
    static readonly (string Code, string Title)[] Titles =
    [
        ("UBC94", "1994 UBC Seismic Load Pattern"), ("UBC97", "1997 UBC Seismic Load Pattern"), ("UBC97 Isolated", "1997 UBC Isolated Seismic Load Pattern"),
        ("BOCA96", "1996 BOCA Seismic Load Pattern"), ("NBCC95", "1995 NBCC Seismic Load Pattern"), ("NBCC 2005", "2005 NBCC Seismic Load Pattern"),
        ("NBCC 2010", "2010 NBCC Seismic Load Pattern"), ("NBCC 2015", "2015 NBCC Seismic Load Pattern"), ("NBCC 2020", "2020 NBCC Seismic Load Pattern"),
        ("ASCE 7-22", "ASCE 7-22 Seismic Load Pattern"), ("ASCE 7-16", "ASCE 7-16 Seismic Load Pattern"), ("IBC2003", "IBC 2003 Seismic Load Pattern"),
        ("NEHRP97", "NEHRP 97 Seismic Load Pattern"), ("Chinese 2010", "Chinese 2010 Seismic Load Pattern"), ("Eurocode8 2004", "2004 Eurocode8 Seismic Load Pattern"),
        ("AS 1170 2007", "2007 AS 1170 Seismic Load Pattern"), ("NZS 1170 2004", "2004 NZS 1170 Seismic Load Pattern"), ("TCVN 9386-2012", "2012 TCVN 9386 Seismic Load Pattern"),
        ("TSC-2018", "TSC-2018 Seismic Load Pattern"), ("TSC 2007", "TSC-2007 Seismic Load Pattern"), ("KDS 41 17 00-2019", "KDS 41 17 00-2019 Seismic Load Pattern"),
        ("Dominican Republic R-001", "Dominican Republic R-001 Seismic Load Pattern"), ("User Coefficient", "User Defined Seismic Load Pattern"),
    ];

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("sap seismic forms: every pictured Auto Seismic form has SAP2000's own title and a table of SAP2000 26.3 (Ahmed 2026-12-17)", () =>
        {
            var html = Html();
            foreach (var (code, title) in Titles)
            {
                Check(Regex.IsMatch(html, "\"" + Regex.Escape(code) + "\": \\{[^\n]*title: \"" + Regex.Escape(title) + "\""), $"viewer.html has no {code} form titled {title}");
                Check(SapLoadTables.Fields.ContainsKey("Auto Seismic - " + code), $"SAP2000 26.3 has no table Auto Seismic - {code}");
            }
            // The forms made by a helper: IBC 2006/2009/2012, IS 1893, Italian NTC, KBC.
            foreach (var part in new[] { "title: `IBC ${year} Seismic Load Pattern`", "\"IBC2006\": sapSeisIbc(2006), \"IBC2009\": sapSeisIbc(2009), \"IBC2012\": sapSeisIbc(2012)",
                "year === 2002 ? \"IS1893:2002\" : \"IS 1893:2016\"} Seismic Load Pattern`", "title: `${year} Italian NTC ${year} Seismic Load Pattern`",
                "\"ITALIAN NTC 2018\": sapSeisItalian(2018), \"ITALIAN NTC 2008\": sapSeisItalian(2008)", "sapSeisKorean(\"KBC 2009 Seismic Load Pattern\", false)", "sapSeisKorean(\"KBC 2016 Seismic Load Pattern\", true)" })
                Check(html.Contains(part), "viewer.html lost " + part);
            foreach (var code in new[] { "IBC2006", "IBC2009", "IBC2012", "IS1893:2002", "IS 1893:2016", "ITALIAN NTC 2018", "ITALIAN NTC 2008", "KBC 2009", "KBC 2016" })
                Check(SapLoadTables.Fields.ContainsKey("Auto Seismic - " + code), $"SAP2000 26.3 has no table Auto Seismic - {code}");
        });
        yield return ("sap seismic forms: the group boxes and labels are SAP2000's words as pictured", () =>
        {
            var html = Html();
            foreach (var part in new[] { "Load Direction and Diaphragm Eccentricity", "Global X Direction", "Global Y Direction", "Ecc. Ratio (All Diaph.)", "Override Diaph. Eccen.",
                "Lateral Load Elevation Range", "Program Calculated", "User Specified", "Reset Defaults", "\"Max Z\"", "\"Min Z\"", "Time Period", "\"Prog Calc\"", "User Defined",
                "Numerical Coeff, Rw", "Seismic Zone Factor, Z", "Site Coefficient, S", "Overstrength Factor, R", "Near Source Factor", "Seismic Source Type", "Dist. to Source (km)",
                "Overstrength Factors, Ri", "Coeff for Damping, Bd", "Effec. Peak Accel, Aa", "Accel-Related  Zone, Za", "Zonal Velocity Ratio, V",
                "Ss and S1 from USGS - by Lat./Long.", "Ss and S1 from USGS - by Zip Code", "Ss and S1 User Specified", "SDS = (2/3) * Fa * Ss", "SD1 = (2/3) * Fv * S1", "Update Data",
                "Method for Computing Seismic Coefficients", "Parameters - Method 2", "Short-Period Design Spectral Accel, Sds", "1 Sec Design Spectral Accel for Site Class B, S1",
                "Response Modification, R", "System Overstrength, Omega", "Deflection Amplification, Cd", "Occupancy Importance, I",
                "Max Influence Factor, AlphaMax", "Characteristic Ground Period, Tg", "Response Reduction, R", "Ground Acceleration, ag/g", "Lower Bound Factor, Beta", "Behavior Factor, q",
                "Correction Factor, Lambda", "Site Subsoil Class", "Probability Factor, kp", "Consider Site Period", "Consider as Single-Story Structure",
                "Parameters ag, F0, T*c  by", "Magnification Factor, F0", "Reference Period, Tc*", "SDS = Fs * Ss", "Acceleration, Ao",
                "Depth to MR >20m and S-Wave Velocity >=360m/s", "SDS = (2/3) * 2.5 * Fa * S", "The depth to the common rock", "Base Shear Coefficient, C", "Building Height exp., K",
                "Ductility Modifier, Rd", "OverStrength Modifier, R0", "Spectral Accel, " })
                Check(html.Contains(part), "viewer.html lost " + part);
        });
        yield return ("sap seismic forms: User Loads keeps SAP2000's own message where no rigid diaphragm about Z can take them", () =>
        {
            var html = Html();
            Check(html.Contains("Auto seismic user load patterns only apply to rigid diaphragm constraints whose associated coordinate system is Global, and whose associated axis is Z. There are no constraints defined that fit this criteria. Therefore no auto seismic user load patterns can be defined."),
                "viewer.html lost SAP2000's User Loads message");
            Check(html.Contains("if (p.type === \"Quake\" && p.auto === \"User Loads\" && !await sapUserLoadsOk()) return;"), "Modify Lateral Load Pattern does not check User Loads");
            Check(html.Contains("await vehicleOk() && await userLoadsOk()"), "Define Load Patterns does not check User Loads");
        });
        yield return ("sap seismic forms: a code the Engine keeps goes in through set_lateral_load, so the .SDB save writes SAP2000's record (table rows alone were only in the Engine, F2 2026-12-17)", () =>
        {
            var html = Html();
            var m = Regex.Match(html, @"const sapSeisEngine = \{(.*?)\};", RegexOptions.Singleline);
            Check(m.Success, "viewer.html lost sapSeisEngine");
            var pairs = Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\": \"([^\"]+)\"").Select(x => (Sap: x.Groups[1].Value, Engine: x.Groups[2].Value)).ToList();
            Check(pairs.Count == LateralCodes.Sap2000.Keys.Count(k => k.StartsWith("Seismic|")), $"sapSeisEngine has {pairs.Count} codes, LateralCodes.Sap2000 has {LateralCodes.Sap2000.Keys.Count(k => k.StartsWith("Seismic|"))} seismic");
            foreach (var (sap, engine) in pairs)
            {
                Check(LateralCodes.Sap2000.ContainsKey("Seismic|" + engine), $"{engine} is not one of the Engine's SAP2000 codes");
                Check(SapLoadTables.Fields.ContainsKey("Auto Seismic - " + sap), $"SAP2000 26.3 has no table Auto Seismic - {sap}");
            }
            foreach (var part in new[] { "hmRun(\"set_lateral_load\", {name: p.name, kind: \"seismic\", code: engine, values}, true)",
                "hmRun(\"set_lateral_load\", {name, kind: \"seismic\", code: engine, values: {Ecc: \"0.05\"}}, true)", "hmRun(\"set_lateral_load\", {name, kind: \"seismic\", code: \"None\"}, true)",
                "if (p.type === \"Quake\" && sapSeisForms[p.auto]) return sapSeisFramed(p, table, p.auto," })
                Check(html.Contains(part), "viewer.html lost " + part);
        });
        yield return ("sap seismic forms: they are SAP2000's only, ETABS's Define Load Patterns keeps its own forms", () =>
        {
            var html = Html();
            var calls = Regex.Matches(html, @"sapSeisFramed\(").Count;
            Check(calls == 2, $"sapSeisFramed is named {calls} times (its definition and hmSapLateral's call)");
            var etabs = html.IndexOf("async function hmEtabsAuto(", StringComparison.Ordinal);
            var end = html.IndexOf("\nfunction hmEtabsEcc(", etabs, StringComparison.Ordinal);
            Check(etabs > 0 && end > etabs && !html[etabs..end].Contains("sapSeis"), "ETABS's lateral load form uses SAP2000's");
        });
    }
}
