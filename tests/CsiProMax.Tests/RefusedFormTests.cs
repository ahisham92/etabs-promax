using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The ETABS and SAFE forms whose change the full test of 0.5.3 still found refused at the save (fault F28, 2027-01-02, Ahmed: no save
/// may be refused): each given as the form gives it, saved into the program's own file and read back; or answered by the form itself
/// where the program has no such thing.
/// </summary>
static class RefusedFormTests
{
    static string E2k(double x) => CsiProMax.E2k.E2kText.Number(x);
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static void On(string sample, Action<Func<OfflineEtabs>, Action<string, string>, Func<string, string, string>, Action<string>> body)
    {
        var folder = Directory.CreateTempSubdirectory("cpm-f28-").FullName;
        try
        {
            var work = Path.Combine(folder, "M" + Path.GetExtension(sample).ToUpperInvariant());
            if (Path.IsPathRooted(sample)) File.Copy(sample, work);
            else { using var from = typeof(EdbSave).Assembly.GetManifestResourceStream(sample)!; using var to = File.Create(work); from.CopyTo(to); }
            OfflineEtabs Open() => new((ProgramModelOpen.ReadItself(work) ?? throw new Exception("the file is not read by CSI ProMax itself")).Model);
            var link = Open();
            void Do(string tool, string json) { try { HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link); } catch (Exception ex) { throw new Exception($"{tool}: {ex.Message}"); } }
            string Fails(string tool, string json) { try { HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link); return ""; } catch (Exception ex) { return ex.Message; } }
            body(() => link, Do, Fails, what =>
            {
                string said; try { said = link.SaveIntoOpenedFile() ?? ""; } catch (Exception ex) { said = ex.Message; }
                Check(said.StartsWith("Saved", StringComparison.Ordinal), $"{what}: {said}");
                var again = Open();
                var differ = EdbSave.Differences(again.Model, link.Model);
                Check(differ.Count == 0, $"{what}, opened again: {string.Join(" | ", differ.Take(4))}");
                link = again;
            });
        }
        finally { Directory.Delete(folder, true); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        // The PANELZONE lines ETABS 23.2 wrote for the properties of forms-054 (P1, P4 to P6, P8, Q1, Q2, 2027-01-02): as the form's rows and back.
        yield return ("refused forms: ETABS's own panel zone lines come back from the form's rows", () =>
        {
            const string etabs = """
            PANELZONE "PZA" PZENDOFFSETSRIGID "Yes" PZACTIVEDIRECTIONS "Major" PZTYPE "From Column" NOTES "my note"
            PANELZONE "PZA" PZDOUBLER 12.5
            PANELZONE "PZD" PZENDOFFSETSRIGID "Yes" PZACTIVEDIRECTIONS "Minor" PZTYPE "Auto ASCE 41-13"
            PANELZONE "PZD" ACCEPTANCETYPE "Auto"
            PANELZONE "PZD" PZDOUBLER 7.5 PZAXIALLOADRATIO 0.35
            PANELZONE "PZE" PZENDOFFSETSRIGID "Yes" PZACTIVEDIRECTIONS "Major" PZTYPE "Link Property" PZLINKPROP "CPM-LINK" PZCONNECT "Beam-Brace" PZANG 15 PZAXIALDIR "+X"
            PANELZONE "PZF" PZENDOFFSETSRIGID "Yes" PZACTIVEDIRECTIONS "Both" PZTYPE "Spring Constants" PZKMAJOR 1.1E+09 PZKMINOR 2.2E+09
            PANELZONE "PZF" ACCEPTANCETYPE "User" USERACCEPTANCETYPE "Moment" IOMOMENTMAJOR 1100000 LSMOMENTMAJOR 1200000 CPMOMENTMAJOR 1300000 IOMOMENTMINOR 2100000 LSMOMENTMINOR 2200000 CPMOMENTMINOR 2300000
            PANELZONE "PZH" PZENDOFFSETSRIGID "Yes" PZACTIVEDIRECTIONS "Both" PZTYPE "User Auto"
            PANELZONE "PZH" PZUSERMAJORNLTYPE "Nonlinear"
            PANELZONE "PZH" "MajorB" 0 1
            PANELZONE "PZH" "MajorC" 0.02 1.25
            PANELZONE "PZH" "MajorD" 0.03 0.3
            PANELZONE "PZH" "MajorE" 0.05 0.3
            PANELZONE "PZH" PZUSERMAJORMOMENTSF 1500000 PZUSERMAJORROTATIONSF 1.5 PZUSERMAJORBEYONDPOINTE "Extrapolate" PZUSERMAJORHYSTYPE "Kinematic"
            PANELZONE "PZH" PZUSERMINORNLTYPE "Linear" PZUSERMINORNLLINEARSTIFFNESS 3.3E+09
            PANELZONE "Z1" PZENDOFFSETSRIGID "Yes" PZACTIVEDIRECTIONS "Major" PZTYPE "User Auto"
            PANELZONE "Z1" PZUSERMAJORNLTYPE "Nonlinear" PZUSERMAJORBCPOINTSEXPOSED "Yes" PZUSERMAJORCDPOINTSEXPOSED "Yes"
            PANELZONE "Z1" "MajorB" 0 1
            PANELZONE "Z1" "MajorBC" 0.01 1.1
            PANELZONE "Z1" "MajorC" 0.02 1.25
            PANELZONE "Z1" "MajorCD" 0.025 0.7
            PANELZONE "Z1" "MajorD" 0.03 0.3
            PANELZONE "Z1" "MajorE" 0.05 0.3
            PANELZONE "Z1" PZUSERMAJORBEYONDPOINTE "Drop" PZUSERMAJORHYSTYPE "Isotropic"
            PANELZONE "Z1" PZDOUBLER 0 PZAXIALLOADRATIO 0.2
            PANELZONE "Z3" PZENDOFFSETSRIGID "Yes" PZACTIVEDIRECTIONS "Major" PZTYPE "User Auto"
            PANELZONE "Z3" PZUSERMAJORNLTYPE "Nonlinear"
            PANELZONE "Z3" "MajorB" 0 1
            PANELZONE "Z3" "MajorC" 0.02 1.25
            PANELZONE "Z3" "MajorD" 0.03 0.3
            PANELZONE "Z3" "MajorE" 0.05 0.3
            PANELZONE "Z3" PZUSERMAJORMOMENTSF 1500000 PZUSERMAJORROTATIONSF 1.5 PZUSERMAJORBEYONDPOINTE "Extrapolate" PZUSERMAJORHYSTYPE "Pivot" PZUSERMAJORALPHA1 11 PZUSERMAJORALPHA2 12 PZUSERMAJORBETA1 0.6 PZUSERMAJORBETA2 0.5 PZUSERMAJORETA 0.1
            PANELZONE "Z5" PZENDOFFSETSRIGID "Yes" PZACTIVEDIRECTIONS "Major" PZTYPE "User Auto"
            PANELZONE "Z5" PZUSERMAJORNLTYPE "Nonlinear"
            PANELZONE "Z5" "MajorB" 0 1
            PANELZONE "Z5" "MajorC" 0.02 1.25
            PANELZONE "Z5" "MajorD" 0.03 0.3
            PANELZONE "Z5" "MajorE" 0.05 0.3
            PANELZONE "Z5" PZUSERMAJORMOMENTSF 1500000 PZUSERMAJORROTATIONSF 1.5 PZUSERMAJORBEYONDPOINTE "Extrapolate" PZUSERMAJORHYSTYPE "BRB Hardening" PZUSERMAJORBRBHARDFACT 1.2 PZUSERMAJORBRBMAXSTRAIN 20 PZUSERMAJORBRBACCUMSTRAIN 40 PZUSERMAJORBRBPROPORTION 0.3
            PANELZONE "Z6" PZENDOFFSETSRIGID "Yes" PZACTIVEDIRECTIONS "Major" PZTYPE "User Auto"
            PANELZONE "Z6" PZUSERMAJORNLTYPE "Nonlinear"
            PANELZONE "Z6" "MajorB" 0 1
            PANELZONE "Z6" "MajorC" 0.02 1.25
            PANELZONE "Z6" "MajorD" 0.03 0.3
            PANELZONE "Z6" "MajorE" 0.05 0.3
            PANELZONE "Z6" PZUSERMAJORMOMENTSF 1500000 PZUSERMAJORROTATIONSF 1.5 PZUSERMAJORBEYONDPOINTE "Extrapolate" PZUSERMAJORHYSTYPE "Degrading" PZUSERMAJORDEGRADINGENERFACTYIELD 0.9 PZUSERMAJORDEGRADINGENERFACTMODDEF 0.8 PZUSERMAJORDEGRADINGENERFACTMAXDEF 0.7 PZUSERMAJORDEGRADINGMODDEFLEVEL 4 PZUSERMAJORDEGRADINGMAXDEFLEVEL 9 PZUSERMAJORDEGRADINGACCDEFWTFACT 0.1 PZUSERMAJORDEGRADINGSTIFFWTFACT 0.2 PZUSERMAJORDEGRADINGLARGESMALLWTFACT 0.3
            PANELZONE "W2" PZENDOFFSETSRIGID "Yes" PZACTIVEDIRECTIONS "Major" PZTYPE "Link Property" PZLINKPROP "CPM-LINK"
            PANELZONE "W2" ACCEPTANCETYPE "From Link"
            """;
            static string Plain(string line) => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(line).Select(t => CsiProMax.E2k.E2kText.TryNumber(t, out var x) ? CsiProMax.E2k.E2kText.Number(x) : t));
            var model = new StructuralModel { Passthrough = { new RawSection { Heading = PanelZoneDefs.Heading, Lines = [.. etabs.Split('\n').Select(l => "  " + l.Trim())] } } };
            var ours = PanelZoneDefs.Of(model).SelectMany(z => PanelZoneDefs.Lines(z.Name, PanelZoneDefs.Row(z.Name, z.Words)!, PanelZoneDefs.NonlinearRows(z.Name, z.Words))).Select(Plain).ToList();
            var theirs = etabs.Split('\n').Select(Plain).ToList();
            Check(ours.SequenceEqual(theirs), "not ETABS's lines: " + string.Join(" / ", ours.Except(theirs)) + " in place of " + string.Join(" / ", theirs.Except(ours)));
        });
        yield return ("refused forms: a link whose .e2k lines hold more than the form reads says so", () =>
        {
            var m = CsiProMax.E2k.E2kReader.Read(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", "etabs23-forms-scratch.e2k")));
            var more = string.Join(" ", PropertyDefs.Links(m).Where(l => PropertyDefs.LinkSaysMore(m, l.Name)).Select(l => l.Name));
            foreach (var name in new[] { "LGap", "LWen", "LRubber", "LMLE" }) if (!more.Split(' ').Contains(name)) throw new Exception($"{name} is not in {more}");
            PropertyDefs.SetLink(m, "CPM-L", "GAP", new Dictionary<string, (double, double)> { ["U1"] = (5, 1), ["R2"] = (3, 0) });
            if (PropertyDefs.LinkSaysMore(m, "CPM-L")) throw new Exception("a link the Engine wrote is said to hold more");
            PropertyDefs.SetLink(m, "CPM-M", "LINEAR", new Dictionary<string, (double, double)> { ["U1"] = (5, 1) });
            if (PropertyDefs.LinkSaysMore(m, "CPM-M")) throw new Exception("a linear link the Engine wrote is said to hold more");
        });
        foreach (var word in new[] { "TYPE13", "TRIPLE PENDULUM ISOLATOR" })
        yield return ($"refused forms: a link of a type the Engine does not read stays as the file has it ({word})", () => On("blank-etabs.edb", (link, Do, Fails, Save) =>
        {
            link().Edit(m => { PropertyDefs.SetLink(m, "CPM-TP", "GAP", new Dictionary<string, (double, double)> { ["U1"] = (5, 0) }); var lines = m.Passthrough.First(r => r.Heading == PropertyDefs.LinkHeading).Lines; for (var i = 0; i < lines.Count; i++) lines[i] = lines[i].Replace("\"GAP\"", $"\"{word}\""); return 0; });
            foreach (var (tool, json) in new[] { ("define_link", """{"name":"CPM-TP","type":"LINEAR","dofs":{"U1":{"stiffness":5}}}"""), ("define_table_rows", """{"table":"Link Property Definitions - Linear","name":"CPM-TP","rows":[{"U1Status":"Active","StiffU1":"7"}]}""") })
                if (!Fails(tool, json).Contains("kept in the file as they are")) throw new Exception(tool + " changed a link the Engine can't read");
            if (PropertyDefs.Links(link().Model).Single(l => l.Name == "CPM-TP").Type != word) throw new Exception("its type changed");
        }));
        // Line 760 of the full test (2027-01-02): a link of the file showed ETABS's default length and area for springs and no nonlinear values, and OK wrote those.
        yield return ("refused forms: the Link Properties form shows what the file holds of a link", () => On("blank-etabs.edb", (link, Do, Fails, Save) =>
        {
            Do("define_table_rows", """{"table":"Link Property Definitions - Isolator - Rubber","name":"CPM-LRUB","rows":[{"Direction":"U1","Fixed":"No","TransKE":"5000","TransCE":"0","DefLength":"1000","DefArea":"1000000","PDM2I":"0","PDM2J":"0"},{"Direction":"U2","Fixed":"No","TransKE":"10","TransCE":"2","TransK":"12","TransYield":"300","TransRatio":"0.1"}]}""");
            Do("define_table_rows", """{"table":"Link Property Definitions - Linear","name":"CPM-LLIN","rows":[{"U1Status":"Active","StiffU1":"7","DampU1":"1","DefLength":"250","DefArea":"40"}]}""");
            var file = Path.Combine(Path.GetTempPath(), "cpm-link-" + Guid.NewGuid().ToString("N") + ".EDB");
            try
            {
                using (var from = typeof(EdbSave).Assembly.GetManifestResourceStream("blank-etabs.edb")!) using (var to = File.Create(file + ".0")) from.CopyTo(to);
                var made = EdbSave.Save(file + ".0", link().Model, file);
                if (!made.Written || made.Refused.Count > 0) throw new Exception("not saved: " + string.Join("; ", made.Refused));
                var open = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model, file);
                string Rows(string table, string name) => string.Join(" ", HandModel.Tools["definition_data"].Invoke(JsonDocument.Parse("""{"file_links":true}""").RootElement, open)!["tables"]![table]!["rows"]!.AsArray().Where(r => (string?)r!["Name"] == name).Select(r => r!.ToJsonString()));
                var rubber = Rows("Link Property Definitions - Isolator - Rubber", "CPM-LRUB"); var linear = Rows("Link Property Definitions - Linear", "CPM-LLIN");
                foreach (var (has, want) in new[] { (rubber, "\"DefLength\":\"1000\""), (rubber, "\"DefArea\":\"1000000\""), (rubber, "\"TransYield\":\"300\""), (linear, "\"DefLength\":\"250\""), (linear, "\"DefArea\":\"40\"") })
                    if (!has.Contains(want)) throw new Exception($"{want} is not in the form's rows: {has}");
            }
            finally { File.Delete(file); File.Delete(file + ".0"); }
        }));
        yield return ("refused forms: ETABS's forms of fault F28 save or answer", () => On("blank-etabs.edb", (link, Do, Fails, Save) =>
        {
            var story = link().Model.Stories[^1].Name;
            string beamSection = link().Model.FrameSections.First(s => s.Shape.Contains("Rectangular")).Name, slab = link().Model.ShellSections.First(s => s.Get("PROPTYPE") == "Slab").Name;
            Do("add_beams", $$"""{"lines":[[0,0,6000,0]],"section":"{{beamSection}}","stories":["{{story}}"]}""");
            Do("add_slabs", $$"""{"outlines":[[[0,0],[6000,0],[6000,5000],[0,5000]]],"section":"{{slab}}","stories":["{{story}}"]}""");
            var (beam, floor) = (link().Model.Lines[^1].Label + "@" + story, link().Model.AreaAssigns[^1].Label + "@" + story);
            Save("a beam and a floor");
            Check(Fails("add_slabs", $$"""{"outlines":[[[0,0],[6000,0],[6000,0],[0,0]]],"section":"{{slab}}","stories":["{{story}}"]}""").Contains("same point twice"), "a slab extruded by nothing");

            // Every source and acceptance of the panel zone form, one with the file's first zone made from our own record, then changed and taken out.
            const string zones = "Panel Zone Property Definitions";
            foreach (var (name, row) in new[]
            {
                ("PZA", """{"Source":"Column","ActiveDir":"Major","OffsetRigid":"Yes","DblPlThick":"12.5","Notes":"my note"}"""),
                ("PZD", """{"Source":"ASCE 41-17","ActiveDir":"Minor","OffsetRigid":"No","DblPlThick":"7.5","AxLoadRatio":"0.35","AcceptType":"Auto"}"""),
                ("PZF", """{"Source":"Spring","ActiveDir":"Both","OffsetRigid":"Yes","SpringMajor":"1100","SpringMinor":"2200","AcceptType":"User","UserAccType":"Rotation","UserIORotMa":"0.011","UserLSRotMa":"0.012","UserCPRotMa":"0.013","UserIORotMi":"0.021","UserLSRotMi":"0.022","UserCPRotMi":"0.023"}"""),
                ("PZA", """{"Source":"Spring","ActiveDir":"Major","OffsetRigid":"Yes","SpringMajor":"500"}"""),
            })
            {
                Do("define_table_rows", $$"""{"table":"{{zones}}","name":"{{name}}","rows":[{{row}}]}""");
                Save($"panel zone property {name} as {row}");
            }
            // The user's own nonlinear data, as the form sends it: the property first, then its rows.
            Do("define_table_rows", $$"""{"table":"{{zones}}","name":"PZH","rows":[{"Source":"User","ActiveDir":"Both","OffsetRigid":"Yes"}]}""");
            Save("a panel zone of the user's own data, at ETABS's default stiffness");
            Do("define_table_rows", $$"""{"table":"{{zones}} - User Nonlinear Data","name":"PZH","rows":[{"Direction":"Major","Type":"Nonlinear","AddBC":"No","AddCD":"No","UseYldForce":"No","UseYldDispl":"No","FDPosForSF":"1500000","FDPosDispSF":"1.5","BeyondE":"Drops To Zero","HysType":"Takeda","Point":"A","Force":"0","Displ":"0"},{"Direction":"Major","Point":"B","Force":"1","Displ":"0"},{"Direction":"Major","Point":"C","Force":"1.25","Displ":"0.02"},{"Direction":"Major","Point":"D","Force":"0.3","Displ":"0.03"},{"Direction":"Major","Point":"E","Force":"0.3","Displ":"0.05"},{"Direction":"Minor","Type":"Linear","LinearStiff":"3300000"}]}""");
            Save("its major direction nonlinear");
            Check(PanelZoneDefs.Rows(link().Model, zones + " - User Nonlinear Data").Count(r => r["Name"] == "PZH") == 5, "the rows of the user's data read back");
            Check(Fails("define_table_rows", $$"""{"table":"{{zones}} - User Nonlinear Data","name":"PZH","rows":[{"Direction":"Major","Type":"Nonlinear","FDPosForSF":"1","FDPosDispSF":"1","Point":"B","Force":"1","Displ":"0"}]}""").Contains("points B to E"), "a curve without its points");
            Do("define_table_rows", $$"""{"table":"{{zones}}","name":"PZH","rows":[]}""");
            Save("the user's own panel zone taken out");
            Do("define_table_rows", $$"""{"table":"{{zones}}","name":"PZA","rows":[]}""");
            Save("a panel zone property taken out");
            Check(PanelZoneDefs.Of(link().Model).Select(z => z.Name).Where(n => n.StartsWith("PZ", StringComparison.Ordinal) && !n.StartsWith("PZone", StringComparison.Ordinal)).SequenceEqual(["PZD", "PZF"]), "the panel zones left");

            // Nonprismatic parameters are a frame's with a nonprismatic section only.
            const string tapered = "Frame Assignments - Advanced Nonprismatic Section Parameters";
            string Own(string row) => $$$"""{"objects":["{{{beam}}}"],"tables":{"{{{tapered}}}":[{{{row}}}]}}""";
            Check(Fails("assign_frame_data", Own("""{"ClearLength":"4500","RelDist":"0.25"}""")).Contains("no nonprismatic section"), "nonprismatic parameters on a plain beam");
            Do("define_frame_shape", $$$"""{"name":"CPM-NP","shape":"Nonprismatic","material":"","rows":[{"StartSect":"{{{beamSection}}}","EndSect":"{{{beamSection}}}","LengthType":"Absolute","Length":"1000","EI33Var":"Linear","EI22Var":"Linear"}]}""");
            Do("set_section", $$"""{"frames":["{{beam}}"],"section":"CPM-NP"}""");
            Save("a nonprismatic section on the beam");
            Do("assign_frame_data", Own("""{"ClearLength":"4500","RelDist":"0.3"}"""));
            Save("its own nonprismatic parameters");
            Check(AssignTables.NonprismaticRow(link().Model.LineAssigns[^1]) is { } kept && kept["ClearLength"] == "4500" && kept["RelDist"] == "0.3", "nonprismatic parameters read back");
            Do("assign_frame_data", Own(""));
            Save("the default ones again");
            Check(AssignTables.NonprismaticRow(link().Model.LineAssigns[^1]) is null, "nonprismatic parameters taken off");

            const string rubber = "Link Property Definitions - Isolator - Rubber";
            string Row(string dof, string more = "") => $$"""{"Direction":"{{dof}}","Fixed":"No","TransKE":"1000","TransCE":"20"{{more}}}""";
            const string yields = ""","NonLinear":"Yes","TransK":"1500","TransYield":"80","TransRatio":"0.1" """;
            Do("define_table_rows", $$"""{"table":"{{rubber}}","name":"RUB0","rows":[{{Row("U1")}},{{Row("U2")}},{{Row("U3")}}]}""");
            Save("a rubber isolator with every direction linear");
            Do("define_table_rows", $$"""{"table":"{{rubber}}","name":"RUB0","rows":[{{Row("U1")}},{{Row("U2", yields.Replace("\"NonLinear\":\"Yes\",", ""))}},{{Row("U3", yields.Replace("\"NonLinear\":\"Yes\",", ""))}}]}""");
            Save("a rubber isolator with U2 and U3 nonlinear");

            Do("define_e2k_item", """{"section":"PERFORMANCE CHECKS NEW","lines":["PERFORMANCECHECKNEW  \"PC1\"  GROUP \"All\"  DEMANDCOMBOMETHOD \"Maximum\"  INCLUDEFRAMEHINGES \"No\""]}""");
            Save("a performance check with no demand set");
            Do("define_e2k_item", $$"""{"section":"WALKING VIBRATIONS","name":"Walk1","lines":["WALKINGVIBRATION \"Walk1\"  STORY \"{{story}}\"  RITZMODESPERSTEP 3  MODALDAMPING 0.03  PERSONWEIGHT 734  PEAKLOADFACTOR 1.4  WALKINGFREQUENCY 2  FORWARDSPEED 1524  DURATIONOFIMPACT 0.45  PEAKACCELTHRESHHOLDOPTION \"Office\"","WALKINGVIBRATIONPOINT \"Walk1\"  0  0","WALKINGVIBRATIONPOINT \"Walk1\"  6000  0"]}""");
            Save("a walking vibration of three Ritz modes a step");

            Do("assign_frame_data", $$$"""{"objects":["{{{beam}}}"],"tables":{"Area Assignments - Slab Line Releases":[{"ShearL":"Yes","MomentL":"No","ShearR":"No","MomentR":"Yes"}]}}""");
            Save("a slab line release on a beam");
            foreach (var (table, row) in new[] { ("Wall Hinge Reinforcement", """{"ReinfOption":"Uniform Rebar Ratio"}"""), ("Wall Auto Mesh Options", """{"MeshOption":"Default","Restraints":"No"}"""), ("Wall Rebar Ratio for Creep Analysis", """{"RebarOption":"User","UserRatio":"0.0025"}""") })
                Check(Fails("assign_shell_data", $$$"""{"objects":["{{{floor}}}"],"tables":{"Area Assignments - {{{table}}}":[{{{row}}}]}}""").Contains("is not a wall"), $"{table} on a floor");

            var sizes = link().Model.FrameSections.Where(s => s.Shape.Contains("Steel I")).Select(s => s.Name).Take(3).ToList();
            if (link().Model.FrameSections.Find(s => s.Shape == "Auto Select") is { } list) sizes = [.. list.Lines.Select(l => CsiProMax.E2k.E2kText.Tokenize(string.Join(" ", l))).Where(t => t.Count > 3).Select(t => t[^1].Trim('"')).Where(n => link().Model.FrameSections.Exists(s => s.Name == n && s.Shape.Contains("Steel I"))).Take(3)];
            Check(sizes.Count > 1, "the blank model has no steel I sections");
            Do("define_frame_shape", $$$"""{"name":"CPM-AUTO","shape":"Auto Select","material":"","extras":{"Color":"Blue","DesignType":"Steel","StartSect":"{{{sizes[0]}}}"},"rows":[{{{string.Join(",", sizes.Select(s => $$"""{"IncludedSec":"{{s}}"}"""))}}}]}""");
            Save("an auto select list with the form's colour");
            // Opened again and OK with nothing but its colour and start size changed: the save stopped on a list, which has no material of its own.
            string List(string type) => $$$"""{"name":"CPM-AUTO","was":"CPM-AUTO","shape":"Auto Select","material":"","extras":{"Color":"Red","DesignType":"{{{type}}}","StartSect":"{{{sizes[1]}}}"},"rows":[{{{string.Join(",", sizes.Select(s => $$"""{"IncludedSec":"{{s}}"}"""))}}}]}""";
            Do("define_frame_shape", List("Steel"));
            Save("the list with another start size");
            Check(Fails("define_frame_shape", List("Concrete")).Contains("is not a concrete section"), "a concrete list of steel sections");
        }));
        yield return ("refused forms: SAFE's forms of fault F28 save", () => On(Path.Combine(AppContext.BaseDirectory, "samples", "safe201-analysed-soil.FDB"), (link, Do, Fails, Save) =>
        {
            var model = link().Model;
            var area = model.AreaAssigns.First(a => model.AreaLoads.Any(l => l.Object == a.Label && l.Tokens.Contains("\"UNIFF\"")));
            var load = model.AreaLoads.First(l => l.Object == area.Label && l.Tokens.Contains("\"UNIFF\""));
            Do("set_loads", $$"""{"areas":["{{area.Label}}@{{area.Story}}"],"pattern":"{{load.Pattern}}","value":7.5}""");
            Save("an area load of the file changed");
            var joint = link().Model.PointAssigns.First(p => p.Story == area.Story);
            Do("assign_joint_data", $$$"""{"objects":["{{{joint.Point}}}@{{{joint.Story}}}"],"tables":{"Joint Assignments - Floor Meshing Option":[{"IncludeInMesh":"Yes"}]}}""");
            Save("a joint in the analysis mesh");
            HashSet<string> had = [.. link().Model.AreaAssigns.Select(x => x.Label)];
            Do("assign_shell_data", $$"""{"objects":["{{area.Label}}@{{area.Story}}"],"opening":true}""");
            var hole = link().Model.AreaAssigns.Find(x => !had.Contains(x.Label))?.Label ?? area.Label;
            Save("a floor made an opening");
            hole = link().Model.AreaAssigns.Exists(x => x.Label == hole) ? hole : link().Model.AreaAssigns.Find(x => !had.Contains(x.Label))!.Label;
            Do("assign_shell_data", $$"""{"objects":["{{hole}}@{{area.Story}}"],"opening":false}""");
            Save("the opening made a floor again");
            Do("assign_shell_data", $$"""{"objects":["{{link().Model.AreaAssigns[^1].Label}}@{{area.Story}}"],"opening":true}""");
            Save("and an opening once more");
        }));
        // The menu sweep of block C (faults F106 to F121, 2027-01-02): each refused or lost at the save, or answered by nothing, before.
        yield return ("menu sweep: ETABS floors cut on two stories, slope and wind loads, user mesh, insertion point, opening and spandrel save", () => On("blank-etabs.edb", (link, Do, Fails, Save) =>
        {
            var (top, under) = (link().Model.Stories[^1].Name, link().Model.Stories[^2].Name);
            var slab = link().Model.ShellSections.First(s => s.Get("PROPTYPE") == "Slab").Name; var wall = link().Model.ShellSections.First(s => s.Get("PROPTYPE") == "Wall").Name;
            string At(string story, double x) => link().Model.AreaAssigns.First(a => a.Story == story && link().Model.Areas.Find(o => o.Label == a.Label) is { Kind: AreaKind.Floor } o && o.PointNames.Min(n => link().Model.Point(n)!.X) == x).Label + "@" + story;
            Do("add_slabs", $$"""{"outlines":[[[20000,0],[26000,0],[26000,5000],[20000,5000]]],"section":"{{slab}}","stories":["{{top}}","{{under}}"]}""");
            Save("a floor on two stories");
            const string halves = "[[[20000,0],[23000,0],[23000,5000],[20000,5000]],[[23000,0],[26000,0],[26000,5000],[23000,5000]]]";
            foreach (var story in new[] { top, under })
            {
                Do("replace_floors", $$"""{"objects":["{{At(story, 20000)}}"],"outlines":{{halves}}}""");
                Save("the floor divided at " + story);
            }
            Check(link().Model.AreaAssigns.Where(a => a.Story == top && a.Label != "F1").Select(a => a.Label).Order().SequenceEqual(link().Model.AreaAssigns.Where(a => a.Story == under).Select(a => a.Label).Order()), "the pieces over each other have one label, as the program's: " + string.Join(" ", link().Model.AreaAssigns.Select(a => a.Label + "@" + a.Story)));
            foreach (var story in new[] { top, under })
            {
                Do("user_mesh", $$"""{"action":"merge","objects":["{{At(story, 20000)}}","{{At(story, 23000)}}"]}""");
                Save("merged into a user mesh at " + story);
            }
            Do("user_mesh", $$"""{"action":"explode","objects":["{{At(top, 20000)}}"]}""");
            Save("the user mesh exploded on one story");

            var floor = At(top, 20000);
            string Table(string name, string rows) => $$$"""{"objects":["{{{floor}}}"],"tables":{"{{{name}}}":[{{{rows}}}]}}""";
            const string slope = "Area Load Assignments - Non-uniform", wind = "Area Load Assignments - Wind Pressure Coefficients", insertion = "Area Assignments - Insertion Point";
            Do("assign_shell_data", Table(slope, """{"LoadPattern":"Dead","Dir":"Gravity","Restriction":"Use All Values","A":"0.000001","B":"0","C":"0","D":"0.002"},{"LoadPattern":"Live","Dir":"Global-X","Restriction":"Zero Negative Values","A":"0","B":"0.000001","C":"0","D":"0.003"}"""));
            Save("two non-uniform loads");
            Check(SurfaceLoads.Rows(link().Model, link().Model.AreaAssigns.First(a => a.Label + "@" + a.Story == floor))[slope].Count == 2, "the non-uniform loads read back as the form's rows");
            Do("assign_shell_data", Table(slope, """{"LoadPattern":"Dead","Dir":"Gravity","Restriction":"Use All Values","A":"0","B":"0","C":"0","D":"0.004"}"""));
            Save("one changed and one taken off");
            Check(Fails("assign_shell_data", Table(wind, """{"LoadPattern":"Dead","Dir":"Windward","Cp":"0.8"}""")).Contains("not a wind load pattern"), "a wind pressure in Dead");
            Do("add_load_pattern", """{"name":"CPM-W","type":"Wind","self_weight":0}""");
            Do("assign_shell_data", Table(wind, """{"LoadPattern":"CPM-W","Dir":"Windward","Cp":"0.8"}"""));
            Save("a wind pressure coefficient");
            Do("assign_shell_data", Table(wind, ""));
            Save("the wind pressure coefficient taken off");
            Do("assign_shell_data", Table(insertion, """{"CardinalPt":"Middle","Transform":"No"}"""));
            Save("a floor at its middle");
            var z = E2k(link().Model.Elevation(link().Model.StoryIndex(top)));
            Do("user_mesh", $$"""{"action":"convert","objects":["{{floor}}"],"meshes":[[[[20000,0,{{z}}],[21500,0,{{z}}],[21500,5000,{{z}}],[20000,5000,{{z}}]],[[21500,0,{{z}}],[23000,0,{{z}}],[23000,5000,{{z}}],[21500,5000,{{z}}]]]]}""");
            Save("the analysis mesh made the user mesh of a floor the file has");

            Do("add_slabs", $$"""{"outlines":[[[20500,500],[21000,500],[21000,1000],[20500,1000]]],"section":"{{slab}}","stories":["{{top}}"]}""");
            Do("assign_shell_data", $$"""{"objects":["{{At(top, 20500)}}"],"opening":true}""");
            Save("a slab made an opening before its first save");
            Do("add_walls", $$"""{"lines":[[20000,0,23000,0]],"section":"{{wall}}","stories":["{{top}}"]}""");
            Save("a wall");
            var w = link().Model.AreaAssigns.First(a => link().Model.Areas.Find(o => o.Label == a.Label)?.Kind == AreaKind.Wall);
            Do("assign_pier_spandrel_data", $$"""{"objects":["{{w.Label}}@{{w.Story}}"],"spandrel":"SPX"}""");
            Do("define_table_rows", $$"""{"table":"Wall Spandrel Force Acceptance Criteria","name":"SPX","rows":[{"SpandName":"SPX","Story":"{{w.Story}}","Type":"Force","IOV2Force":"100","LSV2Force":"200","CPV2Force":"300"}]}""");
            Save("a new spandrel label and its acceptance criteria together");
        }));
        yield return ("menu sweep: SAFE's slope load, quick area and a slab and its opening with a wall save", () => On(Path.Combine(AppContext.BaseDirectory, "samples", "safe201-analysed-soil.FDB"), (link, Do, Fails, Save) =>
        {
            var m = link().Model; var at = m.AreaAssigns.First(a => m.Areas.Find(o => o.Label == a.Label)?.Kind == AreaKind.Floor); var slab = m.ShellSections[0].Name;
            Do("assign_shell_data", $$$"""{"objects":["{{{at.Label}}}@{{{at.Story}}}"],"tables":{"Area Load Assignments - Non-uniform":[{"LoadPattern":"{{{m.LoadPatterns[0].Name}}}","Dir":"Gravity","Restriction":"Use All Values","A":"0.000001","B":"0","C":"0","D":"0.002"}]}}""");
            Save("a non-uniform load");
            var x = E2k(m.Points.Max(p => p.X) + 1000);
            var x2 = E2k(m.Points.Max(p => p.X) + 1500);
            Do("quick_area_around_point", $$"""{"at":[{{E2k(m.Points.Max(p => p.X) + 5000)}},0],"x":1000,"y":1000,"stories":["{{at.Story}}"],"section":"{{slab}}"}""");
            HashSet<string> had = [.. link().Model.AreaAssigns.Select(a => a.Label)];
            Do("add_slabs", $$"""{"outlines":[[[{{x}},0],[{{x2}},0],[{{x2}},500],[{{x}},500]]],"section":"{{slab}}","stories":["{{at.Story}}"]}""");
            Do("assign_shell_data", $$"""{"objects":["{{link().Model.AreaAssigns.First(a => !had.Contains(a.Label)).Label}}@{{at.Story}}"],"opening":true}""");
            Save("a slab drawn round a point and one made an opening");
        }));
        // ETABS's own saves of a wall's hinge reinforcement (WH0 to WH4, Ahmed's PC 2027-01-02): read, and written as ETABS did.
        yield return ("modify undeformed geometry: ETABS's own saves read, and the same made from the original model", () =>
        {
            string At(string name) => Path.Combine(AppContext.BaseDirectory, "samples", "undeformed-geometry", name);
            static StructuralModel Opened(string path) => (ProgramModelOpen.ReadItself(path) ?? throw new Exception("not read")).Model;
            static void Tool(OfflineEtabs link, string tool, object args) => CsiProMax.Assistant.Tools.CaseTools.All.First(t => t.Name == tool).Run(JsonSerializer.SerializeToElement(args), link);
            // The joints, frames, bays and points as the records have them, without Guids and selection marks.
            static string Dump(Value v) => v.Name is "Guid" or "Selected" ? "" : v.Kind == CsiProMax.ProgramFiles.RecordLayouts.Kind.Double ? (Math.Round(v.Double, 6) + 0.0).ToString("R") : $"{v.Class}{(v.Kind == CsiProMax.ProgramFiles.RecordLayouts.Kind.Text ? v.Text : v.Number)}[{string.Join(",", (v.Items ?? []).Select(Dump))}]";
            static List<string> Records(string file)
            {
                var m = ProgramModel.Open(file);
                return [.. m.Section(4).All("Joint").Select(j => "joint " + string.Join(",", j.Items!.Take(13).Select(Dump))), .. m.Section(4).All("Frame").Select(f => "frame " + string.Join(",", f.Items!.Take(21).Where(v => v.Name != "Guid").Select(Dump))),
                    .. m.Section(3).All("PointName").Select(p => "point " + string.Join(",", p.Items!.Skip(1).Where((_, i) => i is 0 or 3 or 4 or 5).Select(Dump))), .. m.Section(3).All("LineBay").Select(b => "bay " + b.Items![1].Text + " " + b.Items[4].Number + " " + b.Items[5].Number), "asked " + Dump(m.Section(6).All("UndeformedGeometryData").First())];
            }
            static void Alike(string ours, string theirs, string what) { var (a, b) = (Records(ours), Records(theirs)); var no = a.Zip(b).Where(p => p.First != p.Second).Select(p => $"ours {p.First} ETABS {p.Second}").ToList(); Check(a.Count == b.Count && no.Count == 0, $"{what}: {a.Count} and {b.Count} records; {string.Join(" / ", no.Take(3))}"); }
            static object[] Moves(StructuralModel moved, double over) => [.. moved.Undeformed!.Joints.Select(j => (j, from: moved.Undeformed.Kind == 1 ? j.Point : ((j.Original[1] > 1 ? 1 : 0) + (j.Original[0] > 1 ? 2 : 0) + 1).ToString())).Select(j => new object[] { j.from + "@" + j.j.Story, (j.j.Now[0] - j.j.Original[0]) * over, (j.j.Now[1] - j.j.Original[1]) * over, (j.j.Now[2] - j.j.Original[2]) * over })];
            var (target, mode) = (Opened(At("MG1.EDB")), Opened(At("MG2.EDB")));
            Check(Opened(At("MG0.EDB")).Undeformed is null && Opened(At("MG3.EDB")).Undeformed is { Kind: 0, Joints.Count: 0 }, "an original geometry says it was changed");
            Check(target.Undeformed is { Kind: 1, Case: "LAT", Factor: 2.5, Joints.Count: 8 } && mode.Undeformed is { Kind: 2, ModeCase: "Modal", Mode: 2, Largest: 12, Direction: 4, Joints.Count: 8 }, "not read as asked");
            var folder = Directory.CreateTempSubdirectory("cpm-ug").FullName;
            try
            {
                string Made(string from, string to, object input)
                {
                    var engine = new OfflineEtabs();
                    engine.Replace(Opened(from), from);
                    Tool(engine, "modify_undeformed_geometry", input);
                    var was = ModelFile.ToJson(engine.Model);
                    var r = EdbSave.Save(from, ModelFile.FromJson(was), Path.Combine(folder, to));
                    Check(r.Refused.Count == 0 && r.Written, $"{to}: {string.Join("; ", r.Refused)}");
                    return Path.Combine(folder, to);
                }
                var t = Made(At("MG0.EDB"), "t.EDB", new { how = "target", @case = "LAT", scale = 2.5, displacements = Moves(target, -1 / 2.5) });
                Alike(t, At("MG1.EDB"), "target displacement");
                Alike(Made(t, "r.EDB", new { how = "reinstate" }), At("MG3.EDB"), "original geometry");
                var s = Made(At("MG0.EDB"), "m.EDB", new { how = "mode", @case = "Modal", mode = 2, max_displacement = 12.0, displacements = Moves(mode, 0.01) });
                Alike(s, At("MG2.EDB"), "mode shape");
                var back = Opened(Made(s, "b.EDB", new { how = "reinstate" }));
                Check(back.Undeformed is { Kind: 0, Joints.Count: 0 } && back.Points.Count == 4 && back.Lines.Count == 8 && back.LineAssigns.Count == 16, $"back from the mode: {back.Points.Count} points, {back.Lines.Count} lines");
                // A floor, a wall and a link (UG1, a mode shape's largest 12 along X): every joint, frame, edge, axis and size as ETABS's; and a wall comes back.
                static List<string> Walls(string file) => [.. ProgramModel.Open(file).Section(4).All("Link").Select(l => "link " + string.Join(",", l.Items!.Where(v => v.Name != "Guid" && v.Text is not { Length: 36 }).Select(Dump))), .. ProgramModel.Open(file).Section(4).All("Shell").SelectMany(w => new[] { 20, 21, 22, 23, 24, 25, 26 }.Select(k => Dump(w.Items![k])).Concat(w.Items![7].Items!.Select(Dump)))];
                var wall = Path.Combine(AppContext.BaseDirectory, "samples", "wall-hinge-bars", "WH0.EDB");
                var plain = Opened(wall);
                var shaken = Opened(At("UG1.EDB"));
                Check(shaken.Undeformed is { Kind: 2, Largest: 12, Direction: 1, Joints.Count: 8 }, "UG1 is not read as asked");
                var ug = Made(At("UG0.EDB"), "g.EDB", new { how = "mode", @case = "Modal", mode = 1, max_displacement = 12.0, direction = "X",
                    // The mode is far larger along Y, where ETABS moves nothing.
                    displacements = Moves(shaken, 0.01).Cast<object[]>().Select(r => new[] { r[0], r[1], 15.0, 0.1 }).ToArray() });
                Alike(ug, At("UG1.EDB"), "mode shape with a floor, a wall and a link");
                // The run's own Dead of UG0 along X, as its table rounds it (values of 2 and 3 thousandths of a millimetre), is the shape ETABS scaled.
                double[] dead = [-0.003, -0.003, 0.002, 0.003, 0.002, 0.002, -0.002, -0.002], theirs = [-12, -10.101546, 7.8543933, 10.067282, 8.3013969, 6.6538555, -7.0227665, -8.1468395];
                var ran = EdbSave.Open(At("UG0.EDB"));
                string[] plan = [.. shaken.Undeformed!.Joints.Select(j => ran.Points.First(p => Math.Abs(p.X - j.Original[0]) < 1 && Math.Abs(p.Y - j.Original[1]) < 1).Name + "@" + j.Story)];
                var asRun = Opened(Made(At("UG0.EDB"), "d.EDB", new { how = "mode", @case = "Modal", mode = 1, shape_case = "Dead", max_displacement = 12.0, direction = "X", displacements = plan.Select((n, i) => new object[] { n, dead[i], 0.0, -0.1 }) })).Undeformed!;
                Check(asRun is { Kind: 2, Case: "Dead", ModeCase: "Modal", Mode: 1 } && asRun.Joints.Select((j, i) => Math.Abs(j.Now[0] - j.Original[0] - theirs[i]) <= 12 * 0.0005 / 0.0025 && j.Now[1] == j.Original[1]).All(x => x), "Dead's shape is not ETABS's: " + string.Join(" ", asRun.Joints.Select(j => j.Now[0] - j.Original[0])));
                var other = Walls(ug).Zip(Walls(At("UG1.EDB"))).Where(w => !Near(w.First, w.Second)).ToList();
                Check(other.Count == 0 && Walls(ug).Count == Walls(At("UG1.EDB")).Count, "floor, wall or link: " + string.Join("; ", other.Take(3)));
                static bool Near(string a, string b) => a == b || double.TryParse(a, System.Globalization.CultureInfo.InvariantCulture, out var x) && double.TryParse(b, System.Globalization.CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-12 * Math.Abs(x);
                object[] up = [.. plain.Areas[0].PointNames.Distinct().Select(p => (object)new object[] { p + "@" + plain.AreaAssigns[0].Story, 3.0, 4.0, 0.0 })];
                var tilted = Made(wall, "w.EDB", new { how = "target", @case = plain.LoadCases.First(c => !AnalysisDefs.CaseType(c).StartsWith("Modal")).Name, scale = -1.0, displacements = up });
                var upright = Made(tilted, "v.EDB", new { how = "reinstate" });
                Check(Opened(tilted).Undeformed!.Joints.Count == 2 && !Walls(tilted).SequenceEqual(Walls(wall)), "the wall did not move");
                var off = Walls(wall).Zip(Walls(upright)).Where(w => !Near(w.First, w.Second)).ToList();
                Check(off.Count == 0, "the wall is not back: " + string.Join("; ", off.Take(2)));
                var once = new OfflineEtabs(); once.Replace(Opened(At("MG0.EDB")), At("MG0.EDB"));
                HandModel.Handle(once, JsonSerializer.SerializeToElement(new { tool = "modify_undeformed_geometry", args = new { how = "mode", @case = "Modal", mode = 2, max_displacement = 12.0, displacements = Moves(mode, 0.01) } }));
                Check(once.Model.Undeformed is { Kind: 2 }, "not changed by hand");
                HandModel.Handle(once, JsonSerializer.SerializeToElement(new { undo = true })); Check(once.Model.Undeformed is null && once.Model.Lines.Count == 8, "undo leaves the change");
            }
            finally { Directory.Delete(folder, true); }
        });
        // Lines 752 and 951 of the full test of 0.5.3 (2027-01-02).
        yield return ("refused saves: a floor with a curved or a split edge under another label, in ETABS's own file", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-rl").FullName;
            try
            {
                var file = Path.Combine(AppContext.BaseDirectory, "samples", "undeformed-geometry", "UG0.EDB");
                StructuralModel Saved(StructuralModel m, string to)
                {
                    var r = EdbSave.Save(file, m, Path.Combine(folder, to));
                    Check(r.Written && r.Refused.Count == 0, $"{to}: {string.Join("; ", r.Refused)}");
                    return EdbSave.Open(file = Path.Combine(folder, to));
                }
                var m = EdbSave.Open(file);
                var (label, story) = m.AreaAssigns.Where(a => m.Area(a.Label)?.Kind == AreaKind.Floor).Select(a => (a.Label, a.Story)).First();
                // Its corners split in the middle of each edge, the label kept.
                var (floor, names) = (m.Area(label)!, new List<string>());
                for (var i = 0; i < 4; i++)
                {
                    var (p, q) = (m.Point(floor.PointNames[i])!, m.Point(floor.PointNames[(i + 1) % 4])!);
                    m.Points.Add(new PlanPoint { Name = "9" + i, X = (p.X + q.X) / 2, Y = (p.Y + q.Y) / 2 });
                    names.AddRange([p.Name, "9" + i]);
                }
                var was = EdbSave.Open(file);
                floor.PointNames = names; floor.StoriesBelow = [.. names.Select(_ => 0)];
                Check(Saved(m, "split.EDB").Area(label)?.PointNames.Count == 8, "the floor is not split");
                // And an edge curved, the floor then under another label.
                file = Path.Combine(AppContext.BaseDirectory, "samples", "undeformed-geometry", "UG0.EDB");
                var (a, b) = (was.Point(was.Area(label)!.PointNames[0])!, was.Point(was.Area(label)!.PointNames[1])!);
                var z = was.Elevation(was.StoryIndex(story));
                (was.Curves ??= []).Add(new CurveData { Kind = "area", Label = label, Story = story, Edge = 1, Type = "Circular Curve", Points = [[a.X, a.Y, z], [b.X, b.Y, z], [(a.X + b.X) / 2 + (a.X == b.X ? 500 : 0), (a.Y + b.Y) / 2 - (a.X == b.X ? 0 : 500), z]] });
                var curved = Saved(was, "curved.EDB");
                Check(curved.Curves is [{ Label: var l }] && l == label, "no curve");
                ModelOps.RenameLabels(curved, new Dictionary<string, string>(), new Dictionary<string, string> { [label] = "F77" });
                Check(Saved(curved, "named.EDB").Curves is [{ Label: "F77", Edge: 1 }], "the curve did not follow the label");
                // The curved edge itself split in its middle, as Split Shell Edges does, its label new or given back by Auto Relabel All; then its
                // first half another curve, and straight (2027-01-02).
                foreach (var relabelled in new[] { false, true })
                {
                    file = Path.Combine(folder, "curved.EDB");
                    var s = EdbSave.Open(file);
                    List<(double, double)> halves = []; var ring = s.Area(label)!.PointNames.Select(n => s.Point(n)!).ToList();
                    for (var i = 0; i < 4; i++) { var (p, q) = (ring[i], ring[(i + 1) % 4]); halves.AddRange([(p.X, p.Y), ((p.X + q.X) / 2, (p.Y + q.Y) / 2)]); }
                    var made = ModelOps.ReplaceFloors(s, [new ModelOps.Obj(false, label, story)], [halves])[0];
                    if (relabelled) { ModelOps.RenameLabels(s, new Dictionary<string, string>(), new Dictionary<string, string> { [made.Label] = label }); made = new ModelOps.Obj(false, label, story); }
                    Check(s.Curves is { Count: 2 } && s.Curves.All(c => c.Label == made.Label && c.Edge is 1 or 2), "the split edge lost its curves");
                    s = Saved(s, $"halves{relabelled}.EDB");
                    Check(s.Curves is { Count: 2 } && s.Area(s.Curves[0].Label)!.PointNames.Count == 8, "the halves are not in the file");
                    var at = s.Curves[0].Label;
                    var (c0, c1) = (s.Curves[0].Points[0], s.Curves[0].Points[1]);
                    foreach (var type in new[] { "Multilinear Curve", "Spline Curve", "Bezier Curve", "Circular Curve" })
                    {
                        EtabsObjects.SetCurve(s, "area", at, story, 1, type, [[(c0[0] + c1[0]) / 2 + 100, (c0[1] + c1[1]) / 2 + 100]]);
                        s = Saved(s, type + relabelled + ".EDB");
                        Check(s.Curves!.Exists(c => c.Edge == 1 && c.Type == type), "not a " + type);
                    }
                    EtabsObjects.SetCurve(s, "area", at, story, 1, "Straight Line", []);
                    Check(Saved(s, $"straight{relabelled}.EDB").Curves is [{ Edge: 2 }], "the edge is not straight");
                }
            }
            finally { Directory.Delete(folder, true); }
        });
        yield return ("refused saves: a frame's wave parameters with a load discretization of 0 are SAP2000's own default, as its save has them", () =>
        {
            if (BlankFiles.For("sap2000") is not { } blank) return;
            var folder = Directory.CreateTempSubdirectory("cpm-wv").FullName;
            try
            {
                string At(string n) => Path.Combine(folder, n);
                File.WriteAllBytes(At("0.sdb"), blank);
                const string Table = "Overwrites - Auto Wave Loads - Frame";
                var m = SdbSave.Open(At("0.sdb"));
                var link = new OfflineEtabs(m);
                link.AddFrame(0, 0, 3, 5, 0, 3, m.FrameSections[0].Name);
                m = link.Model;
                (m.LineAssigns[0].Tables ??= [])[Table] = [new() { ["LoadByWave"] = "Yes", ["LoadDisc"] = "0", ["MarineGrow"] = "0.05", ["Flooded"] = "No", ["LoadByWind"] = "Yes" }];
                var s = SdbSave.Save(At("0.sdb"), m, At("1.sdb"));
                Check(s.Written && s.Refused.Count == 0, string.Join("; ", s.Refused));
                var row = SdbSave.Tables(SdbSave.Open(At("1.sdb"))).First(t => t.Key.Equals(Table, StringComparison.OrdinalIgnoreCase)).Value[0];
                Check(row["LoadDisc"] == "-1" && row["MarineGrow"] == "0.05", "the wave parameters: " + string.Join(" ", row));
            }
            finally { Directory.Delete(folder, true); }
        });
        yield return ("refused saves: a hinge property made force controlled with its old rows beside the new ones, and one made symmetric", () =>
        {
            if (BlankFiles.For("sap2000") is not { } blank) return;
            var folder = Directory.CreateTempSubdirectory("cpm-hg").FullName;
            try
            {
                string At(string n) => Path.Combine(folder, n);
                File.WriteAllBytes(At("0.sdb"), blank);
                const string General = "Hinges Def 02 - Noninteracting - Deform Control - General", Overview = "Hinges Def 01 - Overview", Force = "Hinges Def 05 - Noninteracting - Force Control";
                static Dictionary<string, string> Row(string text) => text.Split('|').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
                const string Own = "AssignHinge=No|DOFType=Moment M3|BeyondE=To Zero|FDType=Moment-Rot|UseYldForce=No|UseYldDispl=No|MRPosMoSF=13|MRNegMoSF=12|MRPosRoSF=0.01|MRNegRoSF=0.02|LengthType=Absolute|SSAbsLen=0.1|HysType=Isotropic|Symmetric=";
                StructuralModel Saved(string from, string to, params (string Table, string Row)[] rows)
                {
                    var m = SdbSave.Open(At(from));
                    foreach (var (t, r) in rows) DefineTables.Set(m, t, "HG", [Row(r)]);
                    var s = SdbSave.Save(At(from), m, At(to));
                    Check(s.Written && s.Refused.Count == 0, $"{to}: {string.Join("; ", s.Refused)}");
                    return SdbSave.Open(At(to));
                }
                string? Of(StructuralModel m, string table, string field) => SdbSave.Tables(m).FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value?.FirstOrDefault(r => r["HingeName"] == "HG")?.GetValueOrDefault(field);
                Check(Of(Saved("0.sdb", "1.sdb", (Overview, "AssignHinge=No|DOFType=Moment M3|Behavior=Deformation Controlled"), (General, Own + "No")), General, "MRNegMoSF") == "12", "the hinge is not as given");
                Check(Of(Saved("1.sdb", "2.sdb", (General, Own + "Yes")), General, "MRNegMoSF") == "13", "the symmetric hinge's negative side");
                var brittle = Saved("1.sdb", "3.sdb", (Overview, "AssignHinge=No|DOFType=Moment M3|Behavior=Force Controlled"), (Force, "AssignHinge=No|DOFType=Moment M3|Symmetric=Yes|DropLoad=No|MaxType=Ratio|RatioPos=0.9|IOPos=0.5|LSPos=0.8|CPPos=1"));
                Check(Of(brittle, Force, "RatioPos") == "0.9" && Of(brittle, General, "Symmetric") is null, "the hinge is not force controlled alone");
                // Each of the five other hysteresis types with values of its own (2027-01-02), then isotropic again.
                var was = "1.sdb";
                foreach (var (type, table, row) in new[]
                {
                    ("Takeda", "", ""), ("Pivot", General, "PivotAlpha1=8|PivotAlpha2=9|PivotBeta1=0.5|PivotBeta2=0.6|PivotEta=0.1"),
                    ("Concrete", "Hinges Def 15 - Hysteresis Parameters - Concrete", "EnrgyDegFac=0.3"),
                    ("BRB Hardening", "Hinges Def 16 - Hysteresis Parameters - BRB Hardening", "IsSymmetric=No|TensHardFac=1.2|TensMaxPdef=20|TensAccPDef=40|TensProAcc=0.4|CompHardFac=1.3|CompMaxPDef=21|CompAccPDef=41|CompProAcc=0.45"),
                    ("Degrading", "Hinges Def 17 - Hysteresis Parameters - Degrading", "IsSymmetric=No|Tensf0=0.9|Tensf1=0.8|Tensf2=0.7|Tensx1=4|Tensx2=9|TensADWtFac=0.1|Compf0=0.95|Compf1=0.85|Compf2=0.75|Compx1=6|Compx2=11|CompADWtFac=0.2|StiffWtFac=0.3|LrgSmlWtFac=0.35"),
                    ("Isotropic", "", ""),
                })
                {
                    var general = (General, Own.Replace("Isotropic", type) + "No" + (table == General ? "|" + row : ""));
                    var m = table.Length > 0 && table != General ? Saved(was, type + ".sdb", general, (table, row)) : Saved(was, type + ".sdb", general);
                    was = type + ".sdb";
                    Check(Of(m, General, "HysType") == type, $"{type}: read as {Of(m, General, "HysType")}");
                    if (table.Length > 0) foreach (var (field, value) in Row(row)) Check(Of(m, table, field.Replace("Pdef", "PDef")) == value, $"{type}: {field} {Of(m, table, field)}, not {value}");
                }
            }
            finally { Directory.Delete(folder, true); }
        });
        yield return ("wall hinge reinforcement: ETABS's own saves read, the same made from the plain wall, and back to From Current Design", () =>
        {
            string At(string name) => Path.Combine(AppContext.BaseDirectory, "samples", "wall-hinge-bars", name);
            static Dictionary<string, string> Row(StructuralModel m) => EdbModel.MeaningOf(m.AreaAssigns[0], WallHingeBars.Table);
            static string Said(Dictionary<string, string> row) => string.Join(" ", row.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + "=" + k.Value));
            static string Dump(Value v) => v.Name is "Guid" ? "" : $"{v.Kind}:{v.Class}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(Dump))}]";
            static StructuralModel Opened(string path) => (ProgramModelOpen.ReadItself(path) ?? throw new Exception("not read")).Model;
            static Value Wall(string file) => ProgramModel.Open(file).Section(4).All("Shell").First();
            var (plain, uniform, layout) = (Opened(At("WH0.EDB")), Opened(At("WH1.EDB")), Opened(At("WH2.EDB")));
            Check(Row(plain).Count == 0 && Row(Opened(At("WH4.EDB"))).Count == 0, "a wall of the current design has a row");
            Check(Said(Row(uniform)) == "HorizRebar=0.004 HorizRebarMat=A706Gr60 ReinfOption=Uniform Ratio VertRebar=0.003 VertRebarMat=A615Gr60", Said(Row(uniform)));
            Check(Row(layout) is var l && l["ClearCover"] == "45" && l["StartZoneSize"] == "1300" && l["EndZoneSize"] == "1200" && l["FlexBarSizeS"] == "25" && l["FlexNumBarsE"] == "10" && l["FlexBarSpacingC"] == "300" && l["ShearBarSpacingS"] == "150"
                && l["ShearRebarConfinedC"] == "No" && l["ShearRebarConfinedE"] == "Yes" && l["RebarMatShear"] == "A706Gr60" && l["AddedBars"] == "A706Gr60;2500;500|;0;1", Said(l));
            var spandrel = Opened(At("WH5.EDB"));
            Check(Said(Row(spandrel)) == "CoverToCenterB=70 CoverToCenterT=80 FlexBarSizeB=26 FlexBarSizeT=25 FlexNumBarsB=6 FlexNumBarsT=8 RebarMatFlex=A615Gr60 RebarMatShear=A706Gr60 ReinfOption=Specified Rebar Layout ShearBarSizeSpand=16 ShearBarSpacingSpand=125 WallDesignType=Spandrel", Said(Row(spandrel)));
            // The text of each: ETABS's own lines, and read back from ours.
            foreach (var m in new[] { uniform, layout, spandrel })
            {
                var text = CsiProMax.E2k.E2kWriter.Write(m, null, []);
                Check(Said(Row(CsiProMax.E2k.E2kReader.Read(text))) == Said(Row(m)), "the .e2k loses the reinforcement: " + string.Join("\n", text.Split('\n').Where(x => x.Contains("AREAWALLHINGEREINF"))) + "\n" + Said(Row(CsiProMax.E2k.E2kReader.Read(text))));
                // ETABS's own line of WH5: the spacing under the cover's word, and two words run together.
                if (m != spandrel) continue;
                var own = System.Text.RegularExpressions.Regex.Replace(text, "FLEXTOPBARSIZE.*", "FLEXTOPBARSIZE \"25\"  FLEXTOPNUMBARS 8  FLEXTOPCOVERCENTROID 149.33333  FLEXBOTBARSIZE \"26\"  FLEXBOTNUMBARS 6FLEXBOTCOVERCENTROID 212.81667");
                Check(text.Contains("FLEXTOPCOVERCENTROID 149.3333") && text.Contains("FLEXBOTCOVERCENTROID 212.8166") && Said(Row(CsiProMax.E2k.E2kReader.Read(own))) == Said(Row(m)), "ETABS's own lines of a spandrel: " + Said(Row(CsiProMax.E2k.E2kReader.Read(own))));
            }
            var folder = Directory.CreateTempSubdirectory("cpm-wh").FullName;
            try
            {
                // A spandrel's (WH5): every number of its layout as ETABS's.
                static List<string> Leg(Value shell) { static IEnumerable<string> All(Value v) => v.Kind == CsiProMax.ProgramFiles.RecordLayouts.Kind.Double ? [v.Name + Math.Round(v.Double, 6).ToString("R")] : [v.Name + v.Number, .. (v.Items ?? []).SelectMany(All)]; return [.. All(shell.Field("LegMaterials")!)]; }
                {
                    var (edits, file) = (new EdbEdits(ProgramModel.Open(At("WH0.EDB"))), Path.Combine(folder, "WH5.EDB"));
                    edits.SetWallHingeBars("1", Row(spandrel));
                    File.WriteAllBytes(file, edits.Model.Write());
                    var (ours, theirs) = (Leg(Wall(file)), Leg(Wall(At("WH5.EDB"))));
                    // ETABS left the area of the form's first size, 25, beside the bottom bars of 26; here each size has its own.
                    Check(ours.Count == theirs.Count && ours.Zip(theirs).Where(p => p.First != p.Second).ToList() is [("530.900024", "490.899994")], $"a spandrel's layout: ours {string.Join(" ", ours.Except(theirs))} ETABS {string.Join(" ", theirs.Except(ours))}");
                }
                foreach (var (name, want) in new[] { ("WH1.EDB", uniform), ("WH2.EDB", layout), ("WH5.EDB", spandrel) })
                {
                    var file = Path.Combine(folder, name);
                    var edits = new EdbEdits(ProgramModel.Open(At("WH0.EDB")));
                    edits.SetWallHingeBars("1", Row(want));
                    File.WriteAllBytes(file, edits.Model.Write());
                    Check(Said(Row(Opened(file))) == Said(Row(want)), name + " made here: " + Said(Row(Opened(file))));
                    foreach (var field in new[] { "WallReinforcement", "Legs" }) Check(Dump(Wall(file).Field(field)!) == Dump(Wall(At(name)).Field(field)!), $"{name}: {field} is not ETABS's");
                    edits = new EdbEdits(ProgramModel.Open(file));
                    edits.SetWallHingeBars("1", new Dictionary<string, string>());
                    foreach (var field in new[] { "WallReinforcement", "Legs", "LegMaterials" }) Check(Dump(edits.Model.Section(4).All("Shell").First().Field(field)!) == Dump(Wall(At("WH4.EDB")).Field(field)!), $"{name} back to the current design: {field}");
                }
            }
            finally { Directory.Delete(folder, true); }
        });
        // Curved objects in SAFE, drawn and saved as ETABS's (Ahmed 2027-01-02).
        yield return ("curved objects: SAFE's curved beam, wall and floor edge save and read back", () => On(Path.Combine(AppContext.BaseDirectory, "samples", "safe201-analysed-soil.FDB"), (link, Do, Fails, Save) =>
        {
            var m = link().Model; var story = m.AreaAssigns.First(a => m.Areas.Find(o => o.Label == a.Label)?.Kind == AreaKind.Floor).Story; var x = m.Points.Max(p => p.X) + 1000;
            var slab = m.ShellSections.First(s => m.AreaAssigns.Any(a => a.Section == s.Name && m.Areas.Find(o => o.Label == a.Label)?.Kind == AreaKind.Floor)).Name;
            string New(string tool, string args) { HashSet<string> had = [.. link().Model.AreaAssigns.Select(a => a.Label), .. link().Model.LineAssigns.Select(a => a.Label)]; Do(tool, args); return link().Model.AreaAssigns.Select(a => a.Label).Concat(link().Model.LineAssigns.Select(a => a.Label)).First(l => !had.Contains(l)); }
            string Beam(double y) => New("add_beams", $$"""{"lines":[[{{E2k(x)}},{{E2k(y)}},{{E2k(x + 6000)}},{{E2k(y)}}]],"section":"{{m.FrameSections[0].Name}}","stories":["{{story}}"]}""");
            var (arc, spline, bezier) = (Beam(0), Beam(3000), Beam(6000));
            var floor = New("add_slabs", $$"""{"outlines":[[[{{E2k(x)}},9000],[{{E2k(x + 6000)}},9000],[{{E2k(x + 6000)}},12000],[{{E2k(x)}},12000]]],"section":"{{slab}}","stories":["{{story}}"]}""");
            Do("set_curve", $$"""{"object":"{{arc}}@{{story}}","type":"Circular Curve","through":[[{{E2k(x + 3000)}},1000]]}""");
            Do("set_curve", $$"""{"object":"{{spline}}@{{story}}","type":"Spline Curve","through":[[{{E2k(x + 2000)}},3500],[{{E2k(x + 4000)}},2500]],"tension":0.5}""");
            Do("set_curve", $$"""{"object":"{{bezier}}@{{story}}","type":"Bezier Curve","through":[[{{E2k(x + 2000)}},7000],[{{E2k(x + 4000)}},7000]]}""");
            Do("set_curve", $$"""{"object":"{{floor}}@{{story}}","edge":1,"type":"Circular Curve","through":[[{{E2k(x + 3000)}},8000]]}""");
            Save("three curved beams and a floor with a curved edge");
            Check(link().Model.Curves?.Count == 4, $"{link().Model.Curves?.Count ?? 0} curves of 4 after the save");
            Do("set_curve", $$"""{"object":"{{arc}}@{{story}}","type":"Straight Line"}""");
            Save("the arc made straight again");
            Check(link().Model.Curves?.Count == 3, $"{link().Model.Curves?.Count ?? 0} curves of 3 after the arc is straight");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(!html.Contains("SAFE keeps no curved") && html.Contains("const edxCurving = () => program !== \"sap2000\""), "the Viewer still keeps curves from SAFE");
        }));
        // The forms the form test found refused (2027-01-02), and a strip over a very wide grid (F24).
        yield return ("form test: ETABS's first restraint, modes, graphics, bar sizes, a link with no direction, overwrites and a wide strip", () => On("blank-etabs.edb", (link, Do, Fails, Save) =>
        {
            var top = link().Model.Stories[^1].Name; var steel = link().Model.FrameSections.First(s => s.Name.Contains("SteelBm", StringComparison.OrdinalIgnoreCase) || s.Name.Contains("Steel", StringComparison.OrdinalIgnoreCase)).Name;
            Do("add_beams", $$"""{"lines":[[0,0,6000,0]],"section":"{{steel}}","stories":["{{top}}"]}""");
            Save("a beam");
            var b = link().Model.LineAssigns[^1]; var joint = link().Model.Line(b.Label)!.PointI;
            Do("assign_joint_data", $$"""{"objects":["{{joint}}@{{top}}"],"restraint":["UX"]}""");
            Save("the model's first restraint");
            Check(Fails("assign_frame_data", $$$"""{"objects":["{{{b.Label}}}@{{{top}}}"],"tables":{"Composite Beam Design Overwrites - AISC 360-16":[{"BeamFy":"390"}]}}""").Contains("give it that design first"), "a beam not designed as composite");
            Do("define_load_case", """{"name":"Modal","was":"Modal","type":"Modal - Eigen","loads":[],"max_modes":13,"min_modes":1,"eigen_shift":0,"eigen_cutoff":0,"eigen_tolerance":1e-9}""");
            Do("define_table_rows", """{"table":"Modal Case Definitions - Eigen","name":"Modal","rows":[{"MassSource":"MsSrc1","StiffType":"Preset P-Delta","NonlinCase":"None","MaxModes":"13","MinModes":"1","FreqShift":"0","CutoffFreq":"0","ConvTol":"1e-9","AutoShift":"Yes","DesignType":"Program Determined","LoadName":"Dead","TargetRatio":"99","StatCorr":"No"}]}""");
            Save("13 modes");
            Do("set_program_form", """{"table":"Preferences - Graphics","values":{"MaxFontSize":"9","ShrinkFactor":"60"}}""");
            Save("graphics preferences");
            List<string> Bars() => DefineTables.RebarSizes(link().Model).ConvertAll(x => x.Name);
            var (bars, one) = (Bars(), DefineTables.RebarSizes(link().Model)[0]);
            Do("define_rebar_size", $$"""{"name":"{{one.Name}}","new_name":"CPM7","area":{{E2k(one.Area)}},"diameter":{{E2k(one.Diameter)}}}""");
            Save("a bar size renamed");
            Check(Bars().SequenceEqual(bars.Skip(1).Prepend("CPM7")), "the bar keeps its place: " + string.Join(" ", Bars()));
            Do("define_rebar_size", """{"name":"CPM7","delete":true}""");
            Save("a bar size deleted before the end");
            Check(Bars().SequenceEqual(bars.Skip(1)), "the others stay: " + string.Join(" ", Bars()));
            Do("define_table_rows", """{"table":"Link Property Definitions - Linear","name":"CPM-L","rows":[{"Mass":"0","Weight":"0","DefLength":"300","DefArea":"90000","StiffDFact":"1","U1Status":"Inactive","U2Status":"Inactive","U3Status":"Inactive","R1Status":"Inactive","R2Status":"Inactive","R3Status":"Inactive"}]}""");
            Save("a link with no direction");
            Do("define_strip", $$"""{"name":"CPM-S","story":"{{top}}","layer":"A","points":[[0,0],[1000000,0]],"width_left":1000,"width_right":1000}""");
            Save("a strip 1 km long");
        }));
        yield return ("menu sweep: the form pages of block C", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(html.Contains("id=\"nDir\""), "the non-uniform form's direction list has its own name (two fields were nD)");
            Check(html.Contains("o === \"c\" && bad(off)"), "No Joint Offsets asks for no offsets");
            Check(html.Contains("y[1] === \"m:umesh\""), "SAFE's Import User Mesh is grey");
        });
    }
}
