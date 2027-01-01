using CsiProMax.Model;

/// <summary>An opening's line (AREA "x" AREA 4 ...) keeps its corner count when the model's units change: the count is not
/// an area. On 00-base (mm) shown in m, draw_opening's count went to 4000000 and the .EDB save refused the opening
/// (every-option test draw_opening delete, 2026-12-16).</summary>
static class OpeningUnitsTests
{
    public static IEnumerable<(string, Action)> All()
    {
        yield return ("units: an opening's AREA line keeps its corner count from m to mm and back", () =>
        {
            var m = CsiProMax.E2k.E2kReader.Read("$ CONTROLS\n  UNITS  \"KN\"  \"M\"  \"C\"\n$ STORIES - IN SEQUENCE FROM TOP\n  STORY \"L1\"  HEIGHT 3\n  STORY \"Base\"  ELEV 0\n");
            SlabDefs.SetOpening(m, "CPM-OPD", "L1", [[6600, 6600], [6601, 6600], [6601, 6601], [6600, 6601]]);
            var mm = ModelUnits.Convert(m, new Units { Force = "kN", Length = "mm", Temperature = "C" });
            var o = SlabDefs.Openings(mm).Find(x => x.Name == "CPM-OPD") ?? throw new Exception("the opening is gone in mm: " + string.Join(" | ", CsiProMax.E2k.E2kWriter.Write(mm).Split('\n').Where(l => l.Contains("CPM-OPD"))));
            if (o.Plan.Count != 4 || o.Plan[1][0] != 6601000) throw new Exception($"{o.Plan.Count} corners, second at {o.Plan.ElementAtOrDefault(1)?[0]}");
            var back = ModelUnits.Convert(mm, m.Units);
            if (CsiProMax.E2k.E2kWriter.Write(back) != CsiProMax.E2k.E2kWriter.Write(m)) throw new Exception("m -> mm -> m not the same");
        });

        yield return ("units: a response spectrum's factor is an acceleration, so it changes with the length (RS1P of 2026-12-31, whose 4000 mm/s2 were shown as 4000 m/s2)", () =>
        {
            var m = CsiProMax.E2k.E2kReader.Read("$ CONTROLS\n  UNITS  \"N\"  \"MM\"  \"C\"\n$ LOAD CASES\n  LOADCASE \"SPX\"  TYPE \"Response Spectrum\"  MODALCASE \"Modal\"\n  LOADCASE \"SPX\"  ACCEL \"U1\"  FUNC \"RSF\"  SF 4000\n  LOADCASE \"LIN\"  TYPE \"Linear Static\"\n  LOADCASE \"LIN\"  LOADPAT \"Dead\"  SF 4000\n");
            double Factor(StructuralModel of, string name) => AnalysisDefs.ReadCase(of.LoadCases.First(c => c.Name == name)).Loads[0].Factor;
            var shown = ModelUnits.Convert(m, new Units { Force = "kN", Length = "m", Temperature = "C" });
            if (Math.Abs(Factor(shown, "SPX") - 4) > 1e-9 || Factor(shown, "LIN") != 4000) throw new Exception($"{Factor(shown, "SPX")} and {Factor(shown, "LIN")}");
            var back = ModelUnits.Convert(shown, m.Units);
            if (Math.Abs(Factor(back, "SPX") - 4000) > 1e-6) throw new Exception("back: " + Factor(back, "SPX"));
        });

        yield return ("units: links, springs, hinges and every other table's values change with the units shown, by the programs' own lists of their fields", () =>
        {
            var m = CsiProMax.E2k.E2kReader.Read("$ CONTROLS\n  UNITS  \"KN\"  \"M\"  \"C\"\n$ LINK PROPERTIES\n  LINKPROP  \"K 5\"  TYPE \"LINEAR\"\n  LINKPROP  \"K 5\"  U1STIFF 1000 R3STIFF 7 U1DAMP 2\n  LINKPROP  \"DMP\"  TYPE \"DAMPER\"\n  LINKPROP  \"DMP\"  DOF \"U1\"  KE 30 NONLIN \"Yes\"  K 500 C 10 EXP 0.5\n"
                + "  LINKPROP  \"ML\"  TYPE \"MULTILINEAR ELASTIC\"\n  LINKPROP  \"ML\"  DOF \"R2\"  KE 4 NONLIN \"Yes\"\n  LINKPROPFORCEDISPL  \"ML\"  DISPL 0.01 FORCE 6\n$ POINT SPRING PROPERTIES\n  POINTSPRING  \"P1\"  UX 1000 UZ 50000 RX 3\n$ LINE SPRING PROPERTIES\n  LINESPRING  \"L1\"  U3 2000 R1 5\n$ AREA SPRING PROPERTIES\n  AREASPRING  \"A1\"  U3 20000\n");
            m.Kept = new(StringComparer.OrdinalIgnoreCase)
            {
                // SAP2000's, then SAFE's and ETABS's: the factor of an acceleration, a link, a damper's own unit, and fields that share a name with a strength.
                ["Case - Response Spectrum 2 - Load Assignments"] = [new() { ["Case"] = "RS", ["LoadType"] = "Acceleration", ["LoadName"] = "U1", ["TransAccSF"] = "9.80665", ["Angle"] = "30" }],
                ["Load Case Definitions - Response Spectrum"] = [new() { ["Name"] = "RS", ["TransAccSF"] = "9.80665", ["EccenRatio"] = "0.05" }],
                ["Link Property Definitions 04 - Damper"] = [new() { ["Link"] = "D", ["DOF"] = "U1", ["TransC"] = "10", ["CExp"] = "0.5", ["TransKE"] = "30" }],
                ["Auto Wind - ASCE 7-16"] = [new() { ["LoadPat"] = "W", ["e1"] = "0.15", ["WindSpeed"] = "85" }],
                ["Case - Static 1 - Load Assignments"] = [new() { ["Case"] = "S", ["LoadSF"] = "1.4" }],
            };
            var n = ModelUnits.Convert(m, new Units { Force = "N", Length = "mm", Temperature = "C" });
            var text = string.Join("\n", n.Passthrough.SelectMany(r => r.Lines)) + "\n";
            foreach (var want in new[] { "\"K 5\"  U1STIFF 1000 R3STIFF 7000000 U1DAMP 2", "KE 30 NONLIN \"Yes\"  K 500 C 316.22776601683", "DOF \"R2\"  KE 4000000 ", "DISPL 0.01 FORCE 6000000", "UX 1000 UZ 50000 RX 3000000", "U3 2 R1 5000", "U3 0.02" })
                if (!text.Contains(want, StringComparison.Ordinal)) throw new Exception("no " + want + " in\n" + text);
            string V(string table, string field) => n.Kept![table][0][field];
            foreach (var (table, field, want) in new[] { ("Case - Response Spectrum 2 - Load Assignments", "TransAccSF", 9806.65), ("Case - Response Spectrum 2 - Load Assignments", "Angle", 30), ("Load Case Definitions - Response Spectrum", "TransAccSF", 9806.65), ("Load Case Definitions - Response Spectrum", "EccenRatio", 0.05),
                ("Link Property Definitions 04 - Damper", "TransC", 316.227766016838), ("Link Property Definitions 04 - Damper", "TransKE", 30), ("Auto Wind - ASCE 7-16", "e1", 0.15), ("Auto Wind - ASCE 7-16", "WindSpeed", 85), ("Case - Static 1 - Load Assignments", "LoadSF", 1.4) })
                if (Math.Abs(double.Parse(V(table, field), System.Globalization.CultureInfo.InvariantCulture) / want - 1) > 1e-12) throw new Exception($"{table} {field}: {V(table, field)}, not {want}");
            var back = ModelUnits.Convert(n, m.Units);
            if (string.Join("|", back.Passthrough.SelectMany(r => r.Lines)) != string.Join("|", m.Passthrough.SelectMany(r => r.Lines))) throw new Exception("back: " + string.Join("\n", back.Passthrough.SelectMany(r => r.Lines)));
        });
    }
}
