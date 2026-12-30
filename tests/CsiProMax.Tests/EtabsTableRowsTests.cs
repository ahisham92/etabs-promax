using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>
/// EtabsTableRows: the Engine's model as rows of ETABS 23.2's editable tables, for saving into the model open in ETABS
/// through its tables (Ahmed 2026-12-04: no second licence, no loss).
///
/// The first test always runs: it finds a template model's objects by place in connectivity tables built the way ETABS
/// lays them out. The second runs where ETABS 23.2's own table dump is at hand (CPM_ETABS_TABLES, the folder with
/// etabs23-editable-fields.txt, csv/etabs23/&lt;model&gt;/*.csv and &lt;model&gt;.e2k from the same ETABS): every row
/// EtabsTableRows gives must match ETABS's own row field by field. The engineers' models stay out of this public repo.
/// </summary>
static class EtabsTableRowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("etabs table rows: a linear link with two directions gives one row (no same-key crash on DOF)", () =>
        {
            // Every-command test 2026-12-05: the save of a model with such a link crashed on "same key: DOF".
            var whole = E2kWriter.Write(Templates.ConcreteFrame("T", [6], [5], 1, 3));
            var at = whole.IndexOf("$ LOG", StringComparison.Ordinal) is var i and >= 0 ? i : whole.LastIndexOf("END", StringComparison.Ordinal);
            var text = whole[..at] + "$ LINK PROPERTIES\n"
                + "  LINKPROP  \"L2\"  TYPE \"LINEAR\"  \n  LINKPROP  \"L2\"  DOF \"U1\"  \n  LINKPROP  \"L2\"  DOF \"U2\"  \n"
                + "  LINKPROP  \"L2\"  U1STIFF 1 U2STIFF 2 \n\n" + whole[at..];
            var rows = EtabsTableRows.Of(E2kReader.Read(text));
            var link = rows.GetValueOrDefault("Link Property Definitions - Linear")?.Find(r => r["Name"] == "L2");
            Check(link is not null, "no linear link row");
            Check(link!["U1Status"] == "Active" && link["U2Status"] == "Active" && link["U3Status"] == "Inactive", "directions");
            Check(link["StiffU1"] == "1" && link["StiffU2"] == "2", "stiffness " + link["StiffU1"] + " " + link["StiffU2"]);
        });
        yield return ("etabs table rows: objects are found by place in the open model's connectivity tables", () =>
        {
            var m = E2kReader.Read(E2kWriter.Write(Templates.ConcreteFrame("T", [6, 6], [5], 2, 3)));
            var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
            var id = 100;
            var pointName = new Dictionary<string, string>();
            string Pt(Xyz p)
            {
                var key = $"{Math.Round(p.X, 3)}|{Math.Round(p.Y, 3)}|{Math.Round(p.Z, 3)}";
                if (pointName.TryGetValue(key, out var u)) return u;
                u = (id++).ToString(CultureInfo.InvariantCulture);
                pointName[key] = u;
                (open.TryGetValue("Point Object Connectivity", out var rows) ? rows : open["Point Object Connectivity"] = []).Add(new()
                {
                    ["UniqueName"] = u, ["X"] = E2kText.Number(p.X), ["Y"] = E2kText.Number(p.Y), ["Z"] = E2kText.Number(p.Z),
                });
                return u;
            }
            foreach (var f in Physical.Frames(m))
                (open.TryGetValue("Beam Object Connectivity", out var rows) ? rows : open["Beam Object Connectivity"] = []).Add(new()
                {
                    ["UniqueName"] = (id++).ToString(CultureInfo.InvariantCulture), ["UniquePtI"] = Pt(f.J), ["UniquePtJ"] = Pt(f.I),
                });
            foreach (var a in Physical.Areas(m))
            {
                var row = new Dictionary<string, string> { ["UniqueName"] = (id++).ToString(CultureInfo.InvariantCulture) };
                var i = 1;
                foreach (var c in a.Corners.Reverse()) row["UniquePt" + i++] = Pt(c);
                (open.TryGetValue("Floor Object Connectivity", out var rows) ? rows : open["Floor Object Connectivity"] = []).Add(row);
            }
            var names = EtabsTableRows.UniqueNames(m, open);
            Check(names.Frames.Count == Physical.Frames(m).Count(), $"frames found: {names.Frames.Count} of {Physical.Frames(m).Count()}");
            Check(names.Areas.Count == Physical.Areas(m).Count(), $"areas found: {names.Areas.Count} of {Physical.Areas(m).Count()}");
            var rows2 = EtabsTableRows.Of(m, names);
            Check(rows2.TryGetValue("Frame Assignments - Section Properties", out var sect) && sect.Count == names.Frames.Count, "every frame has its section row");
            Check(rows2.ContainsKey("Joint Assignments - Restraints"), "the supports have their restraint rows");
        });

        yield return ("etabs table rows: an area of more than four corners is found from its rows joined (the program writes four corners a row)", () =>
        {
            var m = E2kReader.Read(string.Join("\n",
                "$ STORIES - IN SEQUENCE FROM TOP", "  STORY \"S1\" HEIGHT 3", "  STORY \"Base\" ELEV 0",
                "$ POINT COORDINATES", "  POINT \"1\" 0 0", "  POINT \"2\" 6 0", "  POINT \"3\" 6 4", "  POINT \"4\" 3 6", "  POINT \"5\" 0 4",
                "$ AREA CONNECTIVITIES", "  AREA \"F1\" FLOOR 5 \"1\" \"2\" \"3\" \"4\" \"5\" 0 0 0 0 0",
                "$ AREA ASSIGNS", "  AREAASSIGN \"F1\" \"S1\" SECTION \"Slab1\"", ""));
            var points = new List<Dictionary<string, string>>();
            var at = new[] { (0, 0), (6, 0), (6, 4), (3, 6), (0, 4) };
            for (var i = 0; i < at.Length; i++)
                points.Add(new() { ["UniqueName"] = (i + 1).ToString(CultureInfo.InvariantCulture), ["X"] = E2kText.Number(at[i].Item1), ["Y"] = E2kText.Number(at[i].Item2), ["Z"] = "3" });
            var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["Point Object Connectivity"] = points,
                // As Model-C's floor 117: the name again on the next row, with the next corners and no GUID.
                ["Floor Object Connectivity"] =
                [
                    new() { ["UniqueName"] = "9", ["UniquePt1"] = "1", ["UniquePt2"] = "2", ["UniquePt3"] = "3", ["UniquePt4"] = "4", ["GUID"] = "g" },
                    new() { ["UniqueName"] = "9", ["UniquePt1"] = "5", ["UniquePt2"] = "", ["UniquePt3"] = "", ["UniquePt4"] = "", ["GUID"] = "" },
                ],
            };
            var names = EtabsTableRows.UniqueNames(m, open);
            Check(names.Areas.TryGetValue(("F1", "S1"), out var u) && u == "9", "the five-corner floor is found: " + string.Join(", ", names.Areas));
        });

        yield return ("etabs table rows: an opening is found in the Null Area table, its section is None, and a floor with no diaphragm has a None row", () =>
        {
            // As Model-A's 51 openings: AREA "A1" AREA 4 ... and AREAASSIGN "A1" "B02" OPENING "Yes", which ETABS 23.2
            // lists as section "None" with the floors' temperature loads.
            var m = E2kReader.Read(string.Join("\n",
                "$ STORIES - IN SEQUENCE FROM TOP", "  STORY \"S2\" HEIGHT 3", "  STORY \"S1\" HEIGHT 3", "  STORY \"Base\" ELEV 0",
                "$ POINT COORDINATES", "  POINT \"1\" 0 0", "  POINT \"2\" 6 0", "  POINT \"3\" 6 4", "  POINT \"4\" 0 4",
                "$ AREA CONNECTIVITIES", "  AREA \"F1\" FLOOR 4 \"1\" \"2\" \"3\" \"4\" 0 0 0 0", "  AREA \"A1\" AREA 4 \"1\" \"2\" \"3\" \"4\" 0 0 0 0",
                "$ AREA ASSIGNS", "  AREAASSIGN \"F1\" \"S1\" SECTION \"Slab1\"", "  AREAASSIGN \"A1\" \"S1\" OPENING \"Yes\"",
                // The floor above has a diaphragm, so ETABS lists the one without as "None" (a model with none has no rows).
                "  AREAASSIGN \"F1\" \"S2\" SECTION \"Slab1\" DIAPH \"D1\"",
                "$ AREA OBJECT LOADS", "  AREALOAD \"A1\" \"S1\" TYPE \"TEMP\" LC \"T\" T 22", ""));
            var points = new List<Dictionary<string, string>>();
            var at = new[] { (0, 0), (6, 0), (6, 4), (0, 4) };
            for (var i = 0; i < at.Length; i++)
                points.Add(new() { ["UniqueName"] = (i + 1).ToString(CultureInfo.InvariantCulture), ["X"] = E2kText.Number(at[i].Item1), ["Y"] = E2kText.Number(at[i].Item2), ["Z"] = "3" });
            var corners = new Dictionary<string, string> { ["UniquePt1"] = "1", ["UniquePt2"] = "2", ["UniquePt3"] = "3", ["UniquePt4"] = "4" };
            var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["Point Object Connectivity"] = points,
                ["Floor Object Connectivity"] = [new(corners) { ["UniqueName"] = "7" }],
                ["Null Area Object Connectivity"] = [new(corners) { ["UniqueName"] = "8" }],
            };
            var names = EtabsTableRows.UniqueNames(m, open);
            Check(names.Areas.TryGetValue(("A1", "S1"), out var u) && u == "8", "the opening is found: " + string.Join(", ", names.Areas));
            var rows = EtabsTableRows.Of(m, names);
            var sections = rows["Area Assignments - Section Properties"];
            Check(sections.Any(r => r["UniqueName"] == "8" && r["SectProp"] == "None"), "the opening's section is None: " + string.Join("; ", sections.Select(r => string.Join(",", r))));
            Check(rows["Area Load Assignments - Temperature"].Any(r => r["UniqueName"] == "8"), "the opening's temperature load has its row");
            var diaphragms = rows["Area Assignments - Diaphragms"];
            Check(diaphragms.Any(r => r["UniqueName"] == "7" && r["Diaphragm"] == "None"), "the floor with no diaphragm has a None row");
            Check(!diaphragms.Any(r => r["UniqueName"] == "8"), "the opening's diaphragm is not in the .e2k, so it has no row");
            // From an .edb (EdbModel.Facts) the opening's diaphragm is known, and a joint the file places off its label keeps
            // the file's own place (Model-A's opening rows and its joint 2206, 0.7 mm off label 825, 2026-12-04).
            var pt = m.Points[0].Name;
            names.File = new EtabsTableRows.FileFacts(new Dictionary<(string, string), string> { [("A1", "S1")] = "D1" },
                new Dictionary<(string, string), Xyz> { [(pt, "S1")] = new Xyz(0.0007, -0.0004, 3) });
            rows = EtabsTableRows.Of(m, names);
            Check(rows["Area Assignments - Diaphragms"].Any(r => r["UniqueName"] == "8" && r["Diaphragm"] == "D1"), "the opening's diaphragm from the .edb");
            var joint = rows["Point Object Connectivity"].Single(r => r["UniqueName"] == "1");
            Check(joint["X"] == "0.0007" && joint["Y"] == "-0.0004", $"the joint's own place from the .edb: {joint["X"]} {joint["Y"]}");
        });

        yield return ("etabs table rows: a user stress-strain curve is given as typed, from the normalised points ETABS's .e2k writes (tables-b b13)", () =>
        {
            // b13 (ETABS 23.2, N mm, 2026-12-04): steel points over Fy/E and Fy, concrete over fc/E and fc, Other strain times E.
            var m = E2kReader.Read(string.Join("\r\n",
                "$ MATERIAL PROPERTIES",
                "  MATERIAL  \"A992Fy50\"    TYPE \"Steel\"    GRADE \"Grade 50\"    WEIGHTPERVOLUME 7.6972865E-05",
                "  MATERIAL  \"A992Fy50\"    SYMTYPE \"Isotropic\"  E 199947.98  U 0.3  A 1.1699999959091656E-05",
                "  MATERIAL  \"A992Fy50\"  FY 344.73788  FU 448.15927 FYE 379.21167  FUE 492.9752",
                "  MATERIAL  \"A992Fy50\"  STRAIN -11.6 STRESS -1.1603018 ", "  MATERIAL  \"A992Fy50\"  STRAIN 0 STRESS 0 POINTID \"A\"  ",
                "  MATERIAL  \"A992Fy50\"  STRAIN 11.6 STRESS 1.3053396 ",
                "  MATERIAL  \"4000Psi\"    TYPE \"Concrete\"    GRADE \"f'c 4000 psi\"    WEIGHTPERVOLUME 2.3563121E-05",
                "  MATERIAL  \"4000Psi\"    SYMTYPE \"Isotropic\"  E 24855.578  U 0.2  A 9.899999895424116E-06", "  MATERIAL  \"4000Psi\"    FC 27.579031",
                "  MATERIAL  \"4000Psi\"  STRAIN -3.154372 STRESS -1.4503772 ", "  MATERIAL  \"4000Psi\"  STRAIN 0 STRESS 0 POINTID \"A\"  ",
                "  MATERIAL  \"OTH2\"    TYPE \"Other\"    GRADE \"Grade 50\"    WEIGHTPERVOLUME 2.3563121E-05",
                "  MATERIAL  \"OTH2\"    SYMTYPE \"Isotropic\"  E 150000  U 0.3  A 1.1699999959091656E-05",
                "  MATERIAL  \"OTH2\"  STRAIN -300 STRESS -300 ", "  MATERIAL  \"OTH2\"  STRAIN 0 STRESS 0 POINTID \"A\"  ", ""));
            var rows = EtabsTableRows.Of(m)["Material Properties - User Stress-Strain Curves"];
            void Point(string material, int point, double strain, double stress, string id)
            {
                var r = rows.Single(x => x["Material"] == material && x["Point"] == point.ToString(CultureInfo.InvariantCulture));
                var (e, f) = (double.Parse(r["Strain"], CultureInfo.InvariantCulture), double.Parse(r["Stress"], CultureInfo.InvariantCulture));
                Check(Math.Abs(e - strain) <= 1e-6 * Math.Abs(strain) + 1e-12 && Math.Abs(f - stress) <= 1e-6 * Math.Abs(stress) + 1e-9 && r["PointID"] == id,
                    $"{material} point {point}: {r["Strain"]} {r["Stress"]} {r["PointID"]}, not {strain} {stress} {id}");
            }
            Point("A992Fy50", 1, -0.02, -400, ""); Point("A992Fy50", 2, 0, 0, "A"); Point("A992Fy50", 3, 0.02, 450, "");
            Point("4000Psi", 1, -0.0035, -40, ""); Point("OTH2", 1, -0.002, -300, ""); Point("OTH2", 2, 0, 0, "A");
            Check(rows.Count == 7, $"{rows.Count} rows, not 7");
        });

        yield return ("material edits: a changed fc and modulus win over the rows kept from the file, in SAP2000's .s2k and ETABS's table rows", () =>
        {
            // The live-link thread on Ahmed's SAP2000 model, 2026-12-04: define_material changed E1 but "03b - Concrete Data"
            // kept the file's old Fc.
            var m = S2kReader.Read(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", "sap2000-test-frame.s2k"))).Model;
            Check(m.Materials.Find(x => x.Name == "C30/37")?.Tables?.ContainsKey("Concrete Data") == true, "the sample keeps SAP2000's Concrete Data row");
            var link = new CsiProMax.Assistant.Etabs.OfflineEtabs(m);
            CsiProMax.Assistant.Tools.HandTools.All.Single(t => t.Name == "define_material")
                .Run(System.Text.Json.JsonDocument.Parse("""{"name":"C30/37","was":"C30/37","fc":45000,"elastic_modulus":34000000}""").RootElement, link);
            var text = CsiProMax.S2k.S2kWriter.Write(link.Model).Text;
            var concrete = text.Split('\n').First(l => l.Contains("Material=C30/37") && l.Contains("Fc="));
            Check(concrete.Contains("Fc=45000 "), "SAP2000's Concrete Data has the new Fc: " + concrete.Trim());
            var basic = text.Split('\n').First(l => l.Contains("Material=C30/37") && l.Contains("E1="));
            Check(basic.Contains("E1=34000000 "), "SAP2000's Basic Mechanical Properties has the new E1: " + basic.Trim());
            var rows = ProgramTables.MaterialRows(link.Model);
            foreach (var (table, field, want) in new[] { ("Material Properties - Concrete Data", "Fc", 45000.0), ("Material Properties - Basic Mechanical Properties", "E1", 34000000.0) })
                if (rows.TryGetValue(table, out var list) && list.Find(r => r["Material"] == "C30/37") is { } r && r.TryGetValue(field, out var v))
                    Check(E2kText.TryNumber(v, out var d) && d == want, $"ETABS's {table} row: {field} {v}, not {want}");
        });

        yield return ("etabs table rows: definitions, cases and analysis options as ETABS 23.2's own tables hold them (Model-C, Model-A)", () =>
        {
            // Lines as ETABS 23.2 wrote them in the two models' .e2k; the rows wanted are those models' own table rows.
            var m = E2kReader.Read(string.Join("\n",
                "$ CONTROLS", "  UNITS  \"TONF\"  \"M\"  \"C\"  ", "  PREFERENCE  MERGETOL 0.001",
                "$ STORIES - IN SEQUENCE FROM TOP", "  STORY \"ROOF\" HEIGHT 3.6", "  STORY \"Base\" ELEV 0",
                "$ GRIDS", "  GRIDSYSTEM \"G2\"  TYPE \"CARTESIAN\"  BUBBLESIZE 1.25 TOPSTORY \"ROOF\"  BOTTOMSTORY \"Base\"  ",
                "$ MATERIAL PROPERTIES",
                "  MATERIAL  \"Fcp =40\"    TYPE \"Concrete\"    WEIGHTPERVOLUME 2.54929", "  MATERIAL  \"Fcp =40\"    FC 4078.865", "  MATERIAL  \"Fcp =40\"  MODALRATIO 0.05 ",
                "  MATERIAL  \"FY=420\"    TYPE \"Rebar\"    WEIGHTPERVOLUME 7.849047",
                "  MATERIAL  \"FY=420\"  HYSTYPE \"Kinematic\"  SSTYPE \"Simple\"  STRAINATHARDENING 0.01 STRAINATULTIMATE 0.09 FINALSLOPE -0.1 IOTENSION 0.01 LSTENSION 0.02 CPTENSION 0.05 IOCOMPRESSION 0.005 LSCOMPRESSION 0.01 CPCOMPRESSION 0.02 ",
                "  MATERIAL  \"A416Gr270\"    TYPE \"Tendon\"    GRADE \"Grade 270\"    WEIGHTPERVOLUME 7.849048", "  MATERIAL  \"A416Gr270\"  FY 172322.4  FU 189828.8",
                "  MATERIAL  \"A416Gr270\"  HYSTYPE \"Kinematic\"  SSTYPE \"270ksi\"  FINALSLOPE -0.1 ",
                "$ REBAR DEFINITIONS", "  REBARDEFINITION  \"10\"  AREA  7.85E-05 DIA  0.01 ", "  REBARDEFINITION  \"20\"  AREA  0.0003142 DIA  0.02 ",
                "$ CONCRETE SECTIONS",
                "  CONCRETESECTION  \"C300X600 (14T20)\"  LONGBARMATERIAL \"FY=420\"  CONFINEBARMATERIAL \"FY=420\"  TYPE \"Column\"  PATTERN \"R-6-3\"  TRANSREINF \"TIES\"  DESIGNCHECK \"CHECK\"  COVER 0.04 LONGBARAREA 0.0003142 CONFINEBARAREA 7.85E-05 CONFINEBARSPACING 0.15 NUMCONFINEBARS3 3 NUMCONFINEBARS2 3 ",
                "  CONCRETESECTION  \"B700x1000\"  LONGBARMATERIAL \"FY=420\"  CONFINEBARMATERIAL \"FY=420\"  TYPE \"Beam\"  COVERTOP 0.06 COVERBOTTOM 0.06 ATI 0 ABI 0 ATJ 0 ABJ 0 ",
                "$ TENDON SECTIONS", "  TENDONSECTION  \"Tendon1\"  MATERIAL  \"A416Gr270\"  STRANDAREA  9.870948E-05",
                "$ LINK PROPERTIES", "  LINKPROP  \"GAPLINK\"  TYPE \"GAP\"  ",
                "  LINKPROP  \"GAPLINK\"  DOF \"U1\"  FIXED \"Yes\"  ", "  LINKPROP  \"GAPLINK\"  DOF \"U2\"  FIXED \"Yes\"  ", "  LINKPROP  \"GAPLINK\"  DOF \"U3\"  FIXED \"Yes\"  ",
                "  LINKPROP  \"GAPLINK\"  DOF \"R1\"  FIXED \"Yes\"  ", "  LINKPROP  \"GAPLINK\"  DOF \"R2\"  FIXED \"Yes\"  ", "  LINKPROP  \"GAPLINK\"  DOF \"R3\"  FIXED \"Yes\"  ",
                "$ PANEL ZONE PROPERTIES", "  PANELZONE  \"PZone1\"  PZENDOFFSETSRIGID  \"No\"  PZACTIVEDIRECTIONS  \"Both\"  PZTYPE  \"From Column\"  ", "  PANELZONE  \"PZone1\"  PZDOUBLER  0 ",
                "$ POINT SPRING PROPERTIES", "  POINTSPRING  \"PC\"  NONLINEARSPECOPTION  \"LINKS\"  UZ  0 ", "  POINTSPRING  \"PC\"  LINKPROP \"GAPLINK\"  AXIALDIR \"+Z\"  ANGLE  0 ",
                "$ AREA SPRING PROPERTIES", "  AREASPRING  \"K600\"  U1  120 U2  120 U3  600 ",
                "$ PIER/SPANDREL NAMES ", "  PIERNAME  \"P1\"  ", "  SPANDRELNAME  \"S1\"  ",
                "$ GROUPS", "  GROUP \"DXFIN1\"  ",
                "$ FUNCTIONS", "  FUNCTION \"RampTH\"  FUNCTYPE \"HISTORY\"  HISTTYPE \"USER\"  ", "  FUNCTION \"RampTH\"  TIMEVAL \"0  0  1  1  4  1\"  ",
                "  FUNCTION \"Response ASCE 7-10 New\"  FUNCTYPE \"SPECTRUM\"  DAMPRATIO 0.05  SPECTYPE \"ASCE710\"    OPTION USER  SS 0.163  S1 0.047  TL 6  SITECLASS C",
                "  FUNCTION \"EGY - Type 1 - VL\"  FUNCTYPE \"SPECTRUM\"  DAMPRATIO 0.05  SPECTYPE \"EUROCODE8-2004\"  COUNTRY \"CEN Default\"  DIRECTION \"Vertical\"  AG 0.125 SPECTRUMTYPE \"2\"  ACCRATIO 0.45 Q 5 ",
                "$ LOAD PATTERNS", "  LOADPATTERN \"OW\"  TYPE  \"Dead\"  SELFWEIGHT  1", "  LOADPATTERN \"LL\"  TYPE  \"Live\"  SELFWEIGHT  0",
                "$ SHELL UNIFORM LOAD SETS", "  SHELLUNIFORMLOADSET \"Cinema Loads\"  LOADPAT \"OW\"  VALUE 0.14",
                "$ ANALYSIS OPTIONS", "  ACTIVEDOF \"UX UY UZ RX RY RZ\"  ", "  MODELHINGESINLINKS \"No\"  ", "  PDELTA  METHOD \"ITERATIVE\"  TOL 0.0001",
                "  PDELTA  LOAD \"OW\"  FACTOR 1.2", "  PDELTA  LOAD \"LL\"  FACTOR 0.25",
                "  AUTOMESHOPTIONS  MESHTYPE  \"RECTANGULAR\"  LOCALIZEDFLOORMESHING  \"Yes\"  FLOORMESHMERGEJOINTS  \"No\"  FLOORMESHMAXSIZE  1 WALLMESHMAXSIZE  1 ",
                "$ LOAD CASES",
                "  LOADCASE \"Modal\"  TYPE  \"Modal - Ritz\"  INITCOND  \"PRESET\"  ", "  LOADCASE \"Modal\"  ACCEL  \"UX\"  ", "  LOADCASE \"Modal\"  ACCEL  \"UY\"  ", "  LOADCASE \"Modal\"  MAXMODES  100 MINMODES  31 ",
                "  LOADCASE \"OW\"  TYPE  \"Nonlinear Static Staged Construction\"  INITCOND  \"NONE\"  MASSSOURCE  \"Previous\"  ",
                "  LOADCASE \"OW\"  STAGE  \"Stage1\"  PROVIDEOUTPUT  \"Yes\"  ",
                "  LOADCASE \"OW\"  STAGE  \"Stage1\"  OPERATION  \"Add Structure\"  OBJECTTYPE  \"Story\"  OBJECTNAME  \"ROOF\"  AGE  1 ",
                "  LOADCASE \"OW\"  STAGE  \"Stage1\"  OPERATION  \"Load Objects\"  OBJECTTYPE  \"Story\"  OBJECTNAME  \"ROOF\"  LOADTYPE  \"Load Pattern\"  LOADNAME  \"OW\"  SF  1 ",
                "  LOADCASE \"OW\"  RESULTSSAVEDSTAGED  \"FinalStageEnd\"  ", "  LOADCASE \"OW\"  SOLUTIONSCHEME  \"Iterative Events\"  MAXTOTALSTEPS  200 MAXNULLSTEPS  50 MAXEVENTSPERSTEP  24 ",
                "  LOADCASE \"SPECX\"  TYPE  \"Response Spectrum\"  MODALCASE  \"Modal\"  ", "  LOADCASE \"SPECX\"  ACCEL  \"U1\"  FUNC  \"Response ASCE 7-10 New\"  SF  3.0625 ",
                "  LOADCASE \"SPECX\"  ACCEL  \"U2\"  FUNC  \"Response ASCE 7-10 New\"  SF  3.0625 ",
                "  LOADCASE \"SPECX\"  MODALDAMPTYPE  \"Constant\"  CONSTDAMP  0.05 ", "  LOADCASE \"SPECX\"  ECCENRATIOTYPICAL  0.05 ",
                "$ PROJECT INFORMATION", "  PROJECTINFO    COMPANYNAME \"DMA\"    MODELNAME \"CHALET C\"  ", ""));
            var t = EtabsTableRows.Of(m);
            void Row(string table, int index, params (string Key, string Value)[] want)
            {
                Check(t.TryGetValue(table, out var rows) && rows.Count > index, $"{table}: no row {index + 1}");
                foreach (var (k, v) in want) Check(rows![index].GetValueOrDefault(k) == v, $"{table} row {index + 1}: {k} '{rows[index].GetValueOrDefault(k)}', not '{v}'");
            }
            Row("Preferences - Tolerance", 0, ("MergeTol", "0.001"));
            Row("Grid Definitions - General", 0, ("Tower", "T1"), ("Name", "G2"), ("StoryRange", "User"), ("TopStory", "ROOF"), ("BotStory", "Base"), ("BubbleSize", "1.25"));
            Row("Material Properties - Damping Parameters", 0, ("Material", "Fcp =40"), ("ModalRatio", "0.05"), ("VisMass", "0"));
            Row("Material Properties - Acceptance Criteria", 0, ("Material", "FY=420"), ("IOTens", "0.01"), ("IOComp", "-0.005"), ("CPComp", "-0.02"));
            Row("Material Properties - Tendon Data", 0, ("Fy", "172322.4"), ("SSCurveOpt", "270 ksi"), ("SSHysType", "Kinematic"), ("FinalSlope", "-0.1"));
            Row("Reinforcing Bar Sizes", 1, ("Name", "20"), ("Diameter", "0.02"), ("Area", "0.0003142"));
            Row("Frame Section Property Definitions - Concrete Column Reinforcing", 0, ("NumBars3Dir", "3"), ("NumBars2Dir", "6"), ("BarSizeLong", "20"), ("BarSizeConf", "10"), ("IsDesigned", "No"), ("SpacingConf", "0.15"));
            Row("Frame Section Property Definitions - Concrete Beam Reinforcing", 0, ("TopCover", "0.06"), ("BotJEndArea", "0"));
            Row("Tendon Section Properties", 0, ("Material", "A416Gr270"), ("StrandArea", E2kText.Number(9.870948E-05)));
            Check(t["Link Property Definitions - Gap"].Count == 6, "a gap link has a row for each direction");
            Row("Link Property Definitions - Gap", 0, ("Direction", "U1"), ("Fixed", "Yes"), ("DefLength", "1"), ("StiffDFact", "1"));
            Row("Link Property Definitions - Gap", 1, ("Direction", "U2"), ("DefLength", ""));
            Row("Panel Zone Property Definitions", 0, ("Source", "Column"), ("ActiveDir", "Both"), ("OffsetRigid", "No"), ("DblPlThick", "0"), ("AcceptType", "None"));
            Row("Spring Property Definitions - Point Springs", 0, ("StiffUZ", "0"), ("NonlinSpecOpt", "From Links"), ("LinkProp", "GAPLINK"), ("AxialDir", "+Z"));
            Row("Spring Property Definitions - Area Springs", 0, ("StiffU3", "600"), ("NonlinOpt3", "None"));
            Row("Pier Label Definitions", 0, ("Name", "P1"));
            Row("Spandrel Label Definitions", 0, ("Name", "S1"), ("MultiStory", "No"));
            Row("Group Definitions", 0, ("Name", "All"));
            Row("Group Definitions", 1, ("Name", "DXFIN1"), ("Steel", "No"));
            Check(t["Functions - Time History - User Defined"].Count == 3, "a time history has a row for each point");
            Row("Functions - Time History - User Defined", 2, ("Name", "RampTH"), ("Time", "4"), ("Value", "1"));
            Row("Functions - Response Spectrum - ASCE7-10", 0, ("SsAndS1From", "User Defined"), ("Ss", "0.163"), ("SiteClass", "C"), ("DampRatio", "0.05"));
            Row("Functions - Response Spectrum - Eurocode8-2004", 0, ("Direction", "Vertical"), ("SpecType", ""), ("GroundType", ""), ("AvgOverAg", "0.45"), ("q", "5"));
            Row("Shell Uniform Load Sets", 0, ("Name", "Cinema Loads"), ("LoadPattern", "OW"), ("LoadValue", "0.14"));
            Row("Analysis Options - Active Degrees of Freedom", 0, ("UX", "Yes"), ("RZ", "Yes"));
            Row("Analysis Options - Analysis Model for Nonlinear Hinges", 0, ("ModelOpt", "WithinElements"));
            Row("Analysis Options - Automatic Mesh Settings for Floors", 0, ("MeshOpt", "Rectangular"), ("Localized", "Yes"), ("MergeJoints", "No"), ("MaxMeshSize", "1"));
            Row("Analysis Options - Automatic Rectangular Mesh Options for Walls", 0, ("MaxMeshSize", "1"));
            Row("P-Delta Option Definition", 0, ("LoadPattern", "OW"), ("ScaleFactor", "1.2"), ("RelConTol", "0.0001"), ("AutoMethod", "Iterative Based on Loads"));
            Row("P-Delta Option Definition", 1, ("LoadPattern", "LL"), ("ScaleFactor", "0.25"), ("AutoMethod", ""));
            Row("Modal Case Definitions - Ritz", 0, ("Group", "None"), ("StiffType", "P-Delta"), ("LoadName", "Accel UX"), ("TargetRatio", "99"), ("MaxModes", "100"), ("MinModes", "31"));
            Row("Modal Case Definitions - Ritz", 1, ("LoadName", "Accel UY"), ("MaxModes", ""), ("StiffType", ""));
            Row("Load Case Definitions - Response Spectrum", 0, ("LoadName", "U1"), ("TransAccSF", "3.0625"), ("ModalCase", "Modal"), ("ModalCombo", "CQC"), ("DirCombo", "SRSS"), ("EccenRatio", "0.05"), ("DesignType", "Program Determined"));
            Row("Load Case Definitions - Response Spectrum", 1, ("LoadName", "U2"), ("ModalCase", ""), ("Angle", "0"));
            Row("Load Case Definitions - Damping - Modal", 0, ("DampType", "Constant"), ("ConstDamp", "0.05"));
            Row("Load Case Definitions - Nonlinear Staged Construction", 0, ("MassSource", "Previous"), ("InitialCond", "Unstressed"), ("Stage", "1"), ("StageName", "Stage1"), ("Output", "Yes"),
                ("Operation", "Add Structure"), ("ObjectName", "ROOF"), ("AgeAtAdd", "1"), ("ResultsType", "End Final Stage"), ("MaxTotal", "200"), ("MaxEvents", "24"));
            Row("Load Case Definitions - Nonlinear Staged Construction", 1, ("Operation", "Load Objects"), ("ItemType", "Load Pattern"), ("ItemName", "OW"), ("LoadSF", "1"), ("StageName", ""), ("MassSource", ""));
            Row("Project Information", 0, ("CompanyName", "DMA"), ("ModelName", "CHALET C"), ("RevisionNum", "0"));
        });

        yield return ("etabs table rows: each object's connectivity and own assignments as ETABS 23.2's tables hold them", () =>
        {
            var m = E2kReader.Read(string.Join("\n",
                "$ STORIES - IN SEQUENCE FROM TOP", "  STORY \"S1\" HEIGHT 3", "  STORY \"Base\" ELEV 0",
                "$ DIAPHRAGM NAMES", "  DIAPHRAGM \"D1\"    TYPE SEMIRIGID",
                "$ POINT COORDINATES", "  POINT \"1\" 0 0", "  POINT \"2\" 6 0", "  POINT \"3\" 6 4", "  POINT \"4\" 3 6", "  POINT \"5\" 0 4",
                "$ LINE CONNECTIVITIES", "  LINE  \"C1\"  COLUMN  \"1\"  \"1\"  1", "  LINE  \"B1\"  BEAM  \"1\"  \"2\"  0",
                "$ AREA CONNECTIVITIES", "  AREA \"F1\" FLOOR 5 \"1\" \"2\" \"3\" \"4\" \"5\" 0 0 0 0 0",
                "$ POINT ASSIGNS", "  POINTASSIGN  \"1\"  \"Base\"  RESTRAINT \"UX UY UZ RX RY RZ\"  INCLUDEINANALYSISMESH  \"Yes\"", "  POINTASSIGN  \"2\"  \"S1\"  INCLUDEINANALYSISMESH  \"Yes\"",
                "$ CONCRETE SECTIONS",
                "  CONCRETESECTION  \"C500\"  LONGBARMATERIAL \"FY=420\"  CONFINEBARMATERIAL \"FY=420\"  TYPE \"Column\"  PATTERN \"R-5-5\"  TRANSREINF \"TIES\"  DESIGNCHECK \"CHECK\"  COVER 0.04 LONGBARAREA 0.0002011 CONFINEBARAREA 7.85E-05 CONFINEBARSPACING 0.15 NUMCONFINEBARS3 3 NUMCONFINEBARS2 3 ",
                "$ LINE ASSIGNS",
                "  LINEASSIGN  \"C1\"  \"S1\"  SECTION \"C500\"  MINNUMSTA 3 AUTOMESH \"YES\"  MESHATINTERSECTIONS \"YES\"",
                "  LINEASSIGN  \"B1\"  \"S1\"  SECTION \"B300\"  CARDINALPT 8  MAXSTASPC 0.5 AUTOMESH \"YES\"  MESHATINTERSECTIONS \"YES\"  REBARRATIOUSER 0.0137",
                "$ AREA ASSIGNS", "  AREAASSIGN  \"F1\"  \"S1\"  SECTION \"S300\"  DIAPH  \"D1\"  ADDRESTRAINT \"Yes\"  CARDINALPOINT \"TOP\"  TRANSFORMSTIFFNESSFOROFFSETS \"No\"",
                "$ GROUPS", "  GROUP \"B2\"  LINE \"B1\"  \"S1\"", ""));
            var points = new List<Dictionary<string, string>>();
            var at = new[] { (0, 0), (6, 0), (6, 4), (3, 6), (0, 4) };
            for (var i = 0; i < at.Length; i++)
                points.Add(new() { ["UniqueName"] = (i + 1).ToString(CultureInfo.InvariantCulture), ["X"] = E2kText.Number(at[i].Item1), ["Y"] = E2kText.Number(at[i].Item2), ["Z"] = "3" });
            points.Add(new() { ["UniqueName"] = "6", ["X"] = "0", ["Y"] = "0", ["Z"] = "0" });
            var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["Point Object Connectivity"] = points,
                ["Column Object Connectivity"] = [new() { ["UniqueName"] = "20", ["UniquePtI"] = "6", ["UniquePtJ"] = "1" }],
                ["Beam Object Connectivity"] = [new() { ["UniqueName"] = "21", ["UniquePtI"] = "1", ["UniquePtJ"] = "2" }],
                ["Floor Object Connectivity"] =
                [
                    new() { ["UniqueName"] = "9", ["UniquePt1"] = "1", ["UniquePt2"] = "2", ["UniquePt3"] = "3", ["UniquePt4"] = "4", ["GUID"] = "g" },
                    new() { ["UniqueName"] = "9", ["UniquePt1"] = "5", ["UniquePt2"] = "", ["UniquePt3"] = "", ["UniquePt4"] = "", ["GUID"] = "" },
                ],
            };
            var t = EtabsTableRows.Of(m, EtabsTableRows.UniqueNames(m, open));
            Dictionary<string, string> One(string table, string unique) =>
                t.TryGetValue(table, out var rows) && rows.Find(r => r["UniqueName"] == unique) is { } r ? r : throw new Exception($"{table}: no row for {unique}");
            Check(t["Floor Object Connectivity"].Count == 2 && t["Floor Object Connectivity"][1]["UniquePt1"] == "5" && t["Floor Object Connectivity"][1]["UniquePt2"] == "", "a floor of five corners takes two rows, four corners a row");
            Check(One("Column Object Connectivity", "20")["UniquePtI"] == "6" && One("Beam Object Connectivity", "21")["UniquePtJ"] == "2", "frames are given by their ends' unique names");
            Check(t["Point Object Connectivity"].Count == 6 && One("Point Object Connectivity", "6")["Z"] == "0" && One("Point Object Connectivity", "6")["IsAuto"] == "No", "each joint the model uses is given once, at its place");
            Check(One("Joint Assignments - Diaphragms", "2")["Diaphragm"] == "From Shell Object", "a joint takes its diaphragm from its floors (a model with a semi-rigid diaphragm)");
            Check(One("Joint Assignments - Floor Meshing Option", "2")["IncludeInMesh"] == "Yes", "the joint's meshing option");
            Check(One("Frame Assignments - Insertion Point", "20")["CardinalPt"] == "10 (Centroid)" && One("Frame Assignments - Insertion Point", "21")["CardinalPt"] == "8 (Top Center)", "cardinal points 10 and 8");
            Check(One("Frame Assignments - Output Stations", "20")["MinStations"] == "3" && One("Frame Assignments - Output Stations", "21")["MaxSpacing"] == "0.5", "output stations by number and by spacing");
            Check(One("Frame Assignments - Frame Auto Mesh Options", "21")["AtIntersect"] == "Yes", "frame auto mesh");
            // A column whose section's rebar is checked lists "From Design"; a frame with a user ratio lists it (tables-b b3).
            Check(One("Frame Assignments - Rebar Ratio For Creep Analysis", "20")["RebarOpt"] == "From Design", "creep rebar ratio from design for a checked column");
            Check(One("Frame Assignments - Rebar Ratio For Creep Analysis", "21") is { } userCreep && userCreep["RebarOpt"] == "User Specified" && userCreep["UserRatio"] == "0.0137", "a user creep rebar ratio on a beam");
            Check(One("Frame Loads Assignments - Open Structure Wind Parameters", "21")["CoeffType"] == "Program Calculated", "open structure wind for every frame");
            Check(One("Area Assignments - Insertion Point", "9")["CardinalPt"] == "Top" && One("Area Assignments - Floor Auto Mesh Options", "9")["Restraints"] == "Yes", "a floor's insertion point and mesh restraints");
            Check(One("Area Assignments - Auto Edge Constraints", "9")["Constraint"] == "Yes", "auto edge constraints");
            Check(One("Group Assignments", "21")["GroupName"] == "B2" && One("Group Assignments", "21")["ObjectType"] == "Line", "a frame in a group");
        });

        yield return ("etabs table rows: a cookie-cut floor, hinges in links and staged durations as the analysis-options capture holds them (ETABS 23.2, 2026-12-04)", () =>
        {
            // Lines from ao-1 and ao-2 (edb-older-versions/samples/analysis-options), with the table values set there.
            var m = E2kReader.Read(string.Join("\n",
                "$ STORIES - IN SEQUENCE FROM TOP", "  STORY \"Story2\" HEIGHT 3", "  STORY \"Base\" ELEV 0",
                "$ POINT COORDINATES", "  POINT \"1\" 0 0", "  POINT \"2\" 6 0", "  POINT \"3\" 6 6", "  POINT \"4\" 0 6",
                "$ AREA CONNECTIVITIES", "  AREA \"F1\" FLOOR 4 \"1\" \"2\" \"3\" \"4\" 0 0 0 0",
                "$ AREA ASSIGNS", "  AREAASSIGN  \"F1\"  \"Story2\"  SECTION \"SLAB200\"  OBJMESHTYPE \"AUTOMESH\"  MESHAT \"BEAMS\"  MESHAT \"WALLS\"  MAXMESHSIZE 0.37 ADDRESTRAINT \"Yes\"  CARDINALPOINT \"MIDDLE\"  TRANSFORMSTIFFNESSFOROFFSETS \"No\"  ",
                "$ ANALYSIS OPTIONS", "  MODELHINGESINLINKS \"Yes\"  HINGEDAMPINGOPTION \"KT\"  ", "  PDELTA  METHOD \"NONITERATIVE\"  ",
                "$ LOAD CASES",
                "  LOADCASE \"SC\"  TYPE  \"Nonlinear Static Staged Construction\"  INITCOND  \"NONE\"  MASSSOURCE  \"Previous\"  ",
                "  LOADCASE \"SC\"  STAGE  \"Stage 1\"  DURATION  5 PROVIDEOUTPUT  \"Yes\"  USERCOMMENT  \"Story 1\"  ",
                "  LOADCASE \"SC\"  STAGE  \"Stage 1\"  OPERATION  \"Add Structure\"  OBJECTTYPE  \"Group\"  OBJECTNAME  \"ST1\"  AGE  0 ",
                "  LOADCASE \"SC\"  RESULTSSAVEDSTAGED  \"FinalStageEnd\"  ",
                "  LOADCASE \"SC\"  SOLUTIONSCHEME  \"Iterative Events\"  MAXTOTALSTEPS  200 MAXNULLSTEPS  50 MAXEVENTSPERSTEP  24", ""));
            var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["Point Object Connectivity"] = [.. new[] { (0, 0), (6, 0), (6, 6), (0, 6) }.Select((p, i) => new Dictionary<string, string> { ["UniqueName"] = (i + 1).ToString(CultureInfo.InvariantCulture), ["X"] = p.Item1.ToString(CultureInfo.InvariantCulture), ["Y"] = p.Item2.ToString(CultureInfo.InvariantCulture), ["Z"] = "3" })],
                ["Floor Object Connectivity"] = [new() { ["UniqueName"] = "9", ["UniquePt1"] = "1", ["UniquePt2"] = "2", ["UniquePt3"] = "3", ["UniquePt4"] = "4" }],
            };
            var t = EtabsTableRows.Of(m, EtabsTableRows.UniqueNames(m, open));
            var mesh = t["Area Assignments - Floor Auto Mesh Options"].Single();
            Check(mesh["MeshOption"] == "Auto Cookie Cut" && mesh["AtBeams"] == "Yes" && mesh["AtWalls"] == "Yes" && mesh["AtGrids"] == "No" && mesh["Submesh"] == "Yes" && mesh["SubmeshSize"] == "0.37" && mesh["Restraints"] == "Yes",
                "the cookie-cut floor: " + string.Join(", ", mesh.Select(kv => kv.Key + "=" + kv.Value)));
            Check(t["Analysis Options - Analysis Model for Nonlinear Hinges"][0] is var h && h["ModelOpt"] == "SeparateLink" && h["PropDampOpt"] == "TangentStiff", "hinges in links are SeparateLink, damping KT TangentStiff");
            Check(t["P-Delta Option Definition"].Single() is var pd && pd["AutoMethod"] == "Non-iterative Based on Mass" && pd["LoadPattern"] == "", "non-iterative P-delta is one row with its method");
            var stage = t["Load Case Definitions - Nonlinear Staged Construction"][0];
            Check(stage["Duration"] == "5" && stage["Comments"] == "Story 1" && stage["ObjectType"] == "Group" && stage["AgeAtAdd"] == "0", "the stage's duration and comment: " + string.Join(", ", stage.Select(kv => kv.Key + "=" + kv.Value)));
        });

        yield return ("etabs table rows: frame distributed and non-uniform area loads and pattern rows as the tables-a capture holds them (ETABS 23.2, 2026-12-04)", () =>
        {
            // Lines from tables-a.$et (pc-captures/etabs-tables-a), with the values its table dump holds.
            var m = E2kReader.Read(string.Join("\n",
                "$ STORIES - IN SEQUENCE FROM TOP", "  STORY \"Story2\" HEIGHT 3", "  STORY \"Base\" ELEV 0",
                "$ GRIDS", "  GRIDSYSTEM \"G1\"  TYPE \"CARTESIAN\"  BUBBLESIZE 1250 ", "  GRID \"G1\"  LABEL \"A\"  DIR \"X\"  COORD 0 VISIBLE \"Yes\"  BUBBLELOC \"End\"  ",
                "  GRID \"G1\"  LABEL \"1\"  DIR \"Y\"  COORD 6000 VISIBLE \"Yes\"  BUBBLELOC \"Start\"  ",
                "$ MATERIAL PROPERTIES", "  MATERIAL  \"4000Psi\"    TYPE \"Concrete\"    WEIGHTPERVOLUME 2.3563E-05",
                "  MATERIAL  \"4000Psi\"  HYSTYPE \"Concrete\"  ENERGYDEGFACT 0 SSTYPE \"Mander\"  ",
                "$ POINT COORDINATES", "  POINT \"1\" 0 0", "  POINT \"2\" 6 0", "  POINT \"3\" 6 6", "  POINT \"4\" 0 6",
                "$ LINE CONNECTIVITIES", "  LINE  \"B2\"  BEAM  \"1\"  \"2\"  0",
                "$ AREA CONNECTIVITIES", "  AREA \"F1\" FLOOR 4 \"1\" \"2\" \"3\" \"4\" 0 0 0 0",
                "$ LINE ASSIGNS", "  LINEASSIGN  \"B2\"  \"Story2\"  SECTION \"BM300x500\"",
                "$ AREA ASSIGNS", "  AREAASSIGN  \"F1\"  \"Story2\"  SECTION \"SLAB200\"  DIAPH  \"D1\"",
                "$ LOAD PATTERNS", "  LOADPATTERN \"Dead\"  TYPE  \"Dead\"  SELFWEIGHT  1", "  LOADPATTERN \"EQEC8\"  TYPE  \"Seismic\"  SELFWEIGHT  0",
                "  LOADPATTERN \"EQA710\"  TYPE  \"Seismic\"  SELFWEIGHT  0",
                "  SEISMIC \"EQEC8\"  \"EUROCODE8 2004\"    DIR \"X Y X+ECC Y+ECC X-ECC Y-ECC\"  ECC 0.05  TOPSTORY \"Story2\"    BOTTOMSTORY \"Base\"   PERIODTYPE \"PROGCALC\"    COUNTRY \"CEN Default\"    AG 0.4  SPECTRUMTYPE 1 GROUNDTYPE B  Q 2  LAMBDA 1",
                "  SEISMIC \"EQA710\"  \"ASCE 7-10\"    DIR \"X Y X+ECC Y+ECC X-ECC Y-ECC\"  ECC 0.05  TOPSTORY \"Story2\"    BOTTOMSTORY \"Base\"   PERIODTYPE \"PROGCALC\"   CTTYPE 0  OPTION   USER   R 8  OMEGA 3  CD 5.5  I 1  SITECLASS \"B\"    Ss 2.29  S1 0.869  TL 8",
                "  LOADPATTERN \"WA710\"  TYPE  \"Wind\"  SELFWEIGHT  0", "  LOADPATTERN \"WAREA\"  TYPE  \"Wind\"  SELFWEIGHT  0",
                "  WIND \"WA710\"  \"ASCE 7-10\"  EXPOSUREFROM \"DIAPHRAGMS\"    WINDWARDCP 0.75  LEEWARDCP 0.45  TOPSTORY \"Story2\"  BOTTOMSTORY \"Base\"  SPEED 91  EXPOSURE \"B\"    KZT 1.07  GUSTFACTOR 0.83  KD 0.88  CASE 2  E1 0.12  E2 0.17",
                "  WIND \"WAREA\"  \"ASCE 7-10\"  EXPOSUREFROM \"AREAS\"  TOPSTORY \"Story2\"  BOTTOMSTORY \"Base\"  SPEED 97  EXPOSURE \"D\"    KZT 1.03  GUSTFACTOR 0.86  KD 0.82",
                "$ FUNCTIONS", "  FUNCTION \"UnifRS\"  FUNCTYPE \"SPECTRUM\"  DAMPRATIO 0.05  SPECTYPE \"USER\"  ", "  FUNCTION \"UnifRS\"  TIMEVAL \"0  1  1  1\"  ",
                "  FUNCTION \"UnifSS\"  FUNCTYPE \"STEADYSTATE\"  SSTYPE \"USER\"    FREQUNIT \"HZ\"  ", "  FUNCTION \"UnifSS\"  TIMEVAL \"0  1  1  1\"  ",
                "$ FRAME OBJECT LOADS", "  LINELOAD  \"B2\"  \"Story2\"  TYPE \"TRAPF\"  DIR \"GRAV\"  LC \"Dead\"  FSTART 2.1  FEND 4.3  RDSTART 0.2  RDEND 0.8  ",
                "$ SHELL OBJECT LOADS", "  AREALOAD  \"F1\"  \"Story2\"  TYPE \"NONUNIF\"  DIR \"GRAV\"  LC \"Live\"  A 0.3  B 0.4  C 0  D 1.1  RESTRICTION \"Zero Negative\"  ",
                "$ LOAD CASES", "  LOADCASE \"Modal\"  TYPE  \"Modal - Eigen\"  INITCOND  \"PRESET\"  ", "  LOADCASE \"Modal\"  MAXMODES  12 MINMODES  1 EIGENSHIFTFREQ  0 EIGENCUTOFF  0 EIGENTOL  1E-09 ",
                "  LOADCASE \"SC-C\"  TYPE  \"Nonlinear Static Staged Construction\"  INITCOND  \"NONE\"  MASSSOURCE  \"Previous\"  ", "  LOADCASE \"SC-C\"  STAGE  \"Stage1\"  PROVIDEOUTPUT  \"Yes\"  ",
                "  LOADCASE \"SC-C\"  STAGE  \"Stage1\"  OPERATION  \"Add Structure\"  OBJECTTYPE  \"Story\"  OBJECTNAME  \"Story2\"  AGE  1 ",
                "  LOADCASE \"SC-C\"  RESULTSSAVEDSTAGED  \"EachStageEnd\"  ", "  LOADCASE \"SC-C\"  SOLUTIONSCHEME  \"Events Only\"  MAXTOTALSTEPS  210 MAXNULLSTEPS  55 MAXEVENTSPERSTEP  26 ", ""));
            var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["Point Object Connectivity"] = [.. new[] { (0, 0), (6, 0), (6, 6), (0, 6) }.Select((p, i) => new Dictionary<string, string> { ["UniqueName"] = (i + 1).ToString(CultureInfo.InvariantCulture), ["X"] = p.Item1.ToString(CultureInfo.InvariantCulture), ["Y"] = p.Item2.ToString(CultureInfo.InvariantCulture), ["Z"] = "3" })],
                ["Beam Object Connectivity"] = [new() { ["UniqueName"] = "32", ["UniquePtI"] = "1", ["UniquePtJ"] = "2" }],
                ["Floor Object Connectivity"] = [new() { ["UniqueName"] = "1", ["UniquePt1"] = "1", ["UniquePt2"] = "2", ["UniquePt3"] = "3", ["UniquePt4"] = "4" }],
            };
            var t = EtabsTableRows.Of(m, EtabsTableRows.UniqueNames(m, open));
            var frame = t["Frame Loads Assignments - Distributed"].Single();
            Check(frame["UniqueName"] == "32" && frame["LoadType"] == "Force" && frame["Dir"] == "Gravity" && frame["DistType"] == "Relative" && frame["RelDistA"] == "0.2" && frame["RelDistB"] == "0.8"
                && frame["AbsDistA"] == "1.2" && frame["AbsDistB"] == "4.8" && frame["ForceA"] == "2.1" && frame["ForceB"] == "4.3", "the trapezoid on beam 32: " + string.Join(", ", frame.Select(kv => kv.Key + "=" + kv.Value)));
            var area = t["Area Load Assignments - Non-uniform"].Single();
            Check(area["UniqueName"] == "1" && area["Dir"] == "Gravity" && area["A"] == "0.3" && area["B"] == "0.4" && area["C"] == "0" && area["D"] == "1.1" && area["Restriction"] == "Zero Negative Values", "the non-uniform floor load");
            Check(t["Load Pattern Definitions"].All(r => r["IsAuto"] == "No"), "the user's patterns, auto lateral ones too, are not auto loads");
            var grids = t["Grid Definitions - Grid Lines"];
            Check(grids.Count == 2 && grids[0]["LineType"] == "X (Cartesian)" && grids[0]["BubbleLoc"] == "End" && grids[1]["ID"] == "1" && grids[1]["Ordinate"] == "6000" && grids[1]["Visible"] == "Yes", "grid lines");
            Check(t["Material Properties - Hysteresis Parameters - Concrete"].Single()["EnrgyDegFac"] == "0", "concrete hysteresis");
            Check(t["Functions - Response Spectrum - User Defined"] is [var rs0, var rs1] && rs0["DampRatio"] == "0.05" && rs1["DampRatio"] == "" && rs1["Period"] == "1", "a user spectrum, its damping on the first row");
            Check(t["Functions - Steady State - User Defined"].Count == 2 && t["Functions - Steady State - User Defined"][1]["Frequency"] == "1", "a user steady state function");
            var eigen = t["Modal Case Definitions - Eigen"].Single();
            Check(eigen["MaxModes"] == "12" && double.Parse(eigen["ConvTol"], CultureInfo.InvariantCulture) == 1e-9 && eigen["StiffType"] == "P-Delta" && eigen["AutoShift"] == "Yes", "the eigen modal case: " + string.Join(", ", eigen.Select(kv => kv.Key + "=" + kv.Value)));
            var staged = t["Load Case Definitions - Nonlinear Staged Construction"][0];
            Check(staged["ResultsType"] == "End Each Stage" && staged["SolScheme"] == "Events Only" && staged["MaxTotal"] == "210" && staged["MaxNull"] == "55" && staged["MaxEvents"] == "26", "a staged case saving each stage, events only");
            // The auto seismic patterns' own rows (tables-a: EQA710 ASCE 7-10, EQEC8 Eurocode 8 2004); code-worked values left out.
            void Row(string table, int index, params (string Key, string Value)[] want)
            {
                Check(t.TryGetValue(table, out var rows) && rows.Count > index, $"{table}: no row {index + 1}");
                foreach (var (k, v) in want) Check(rows![index].GetValueOrDefault(k) == v, $"{table} row {index + 1}: {k} '{rows[index].GetValueOrDefault(k)}', not '{v}'");
            }
            Row("Load Pattern Definitions - Auto Seismic - ASCE 7-10", 0, ("Name", "EQA710"), ("IsAuto", "No"), ("XDir", "Yes"), ("YDirMinusE", "Yes"), ("EccRatio", "0.05"),
                ("TopStory", "Story2"), ("BotStory", "Base"), ("PeriodType", "Program Calculated"), ("CtAndX", "0.028; 0.8"), ("SsAndS1From", "User Defined"), ("Ss", "2.29"),
                ("S1", "0.869"), ("TL", "8"), ("SiteClass", "B"), ("R", "8"), ("Omega", "3"), ("Cd", "5.5"), ("I", "1"));
            Check(!t["Load Pattern Definitions - Auto Seismic - ASCE 7-10"][0].ContainsKey("Fa"), "Fa is the code's, left out");
            Row("Load Pattern Definitions - Auto Seismic - Eurocode8 2004", 0, ("Name", "EQEC8"), ("Country", "CEN Default"), ("Ag", "0.4"), ("SpecType", "1"), ("GroundType", "B"),
                ("q", "2"), ("Lambda", "1"), ("Ct", ""));
            // The auto wind patterns' own rows (b11, ETABS 23.2 2026-12-04): user Cp from diaphragms, none from shells.
            Row("Load Pattern Definitions - Auto Wind - ASCE 7-10", 0, ("Name", "WA710"), ("Exposure", "Diaphragms"), ("TopStory", "Story2"), ("BotStory", "Base"),
                ("Parapet", "No"), ("UserCp", "Yes"), ("UserCpw", "0.75"), ("UserCpl", "0.45"), ("ASCECase", "2"), ("e1", "0.12"), ("e2", "0.17"), ("WindSpeed", "91"),
                ("ExpType", "B"), ("kzt", "1.07"), ("GustFact", "0.83"), ("Kd", "0.88"));
            Row("Load Pattern Definitions - Auto Wind - ASCE 7-10", 1, ("Name", "WAREA"), ("Exposure", "Shells"), ("UserCp", ""), ("ASCECase", ""), ("WindSpeed", "97"), ("ExpType", "D"));
        });

        yield return ("etabs table rows: every row matches ETABS 23.2's own table rows of the same model (CPM_ETABS_TABLES)", () =>
        {
            var root = Environment.GetEnvironmentVariable("CPM_ETABS_TABLES");
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            var report = Compare(root);
            var bad = report.Where(r => r.StartsWith("DIFF", StringComparison.Ordinal)).ToList();
            if (Environment.GetEnvironmentVariable("CPM_ETABS_TABLES_REPORT") is { Length: > 0 } file) File.WriteAllLines(file, report);
            Check(bad.Count == 0, $"{bad.Count} differences:\n" + string.Join("\n", bad.Take(40)));
        });

        yield return ("etabs table rows: the .edb read without the program gives ETABS 23.2's own table rows of the same file (CPM_ETABS_TABLES)", () =>
        {
            // The .edb copies the tables were read from sit beside the CSVs (models/etabs23). Every row the .edb's model
            // gives must match ETABS's own; a table the reader does not reach yet gives no rows, and is listed in the report.
            var root = Environment.GetEnvironmentVariable("CPM_ETABS_TABLES");
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            var report = Compare(root, fromEdb: true);
            var bad = report.Where(r => r.StartsWith("DIFF", StringComparison.Ordinal)).ToList();
            if (Environment.GetEnvironmentVariable("CPM_ETABS_TABLES_REPORT") is { Length: > 0 } file) File.WriteAllLines(Path.ChangeExtension(file, ".edb.txt"), report);
            Check(bad.Count == 0, $"{bad.Count} differences:\n" + string.Join("\n", bad.Take(40)));
        });
    }

    /// <summary>Compares EtabsTableRows (of the .e2k's model, or of the .edb's model read without the program when
    /// <paramref name="fromEdb"/>) with ETABS's own CSV rows of each model under the dump folder.</summary>
    static List<string> Compare(string root, bool fromEdb = false)
    {
        // Field names (the CSV headers) to field keys, per table, from ETABS's own GetAllFieldsInTable.
        var keyOf = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadLines(Path.Combine(root, "etabs23-editable-fields.txt")))
        {
            var p = line.Split(" | ");
            if (p.Length < 3) continue;
            if (!keyOf.TryGetValue(p[0], out var map)) keyOf[p[0]] = map = new(StringComparer.Ordinal);
            map.TryAdd(p[2], p[1]);
        }
        var report = new List<string>();
        var completeIn = new List<HashSet<string>>();
        var tablesIn = new List<HashSet<string>>();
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
                var head = lines[0].Select(h => map?.GetValueOrDefault(h) ?? h).ToList();
                open[table] = lines.Skip(1).Select(l => head.Zip(l).GroupBy(x => x.First).ToDictionary(g => g.Key, g => g.First().Second)).ToList();
            }
            var edb = fromEdb ? CsiProMax.ProgramFiles.ProgramFile.Read(e2k) : null;
            var m = edb is not null ? CsiProMax.ProgramFiles.EdbModel.Read(edb) : E2kReader.Read(File.ReadAllText(e2k));
            var names = EtabsTableRows.UniqueNames(m, open);
            // What the .edb holds that its .e2k loses (openings' diaphragms, joints off their label) comes from the file itself.
            if (edb is not null) names.File = CsiProMax.ProgramFiles.EdbModel.Facts(edb);
            foreach (var f in Physical.Frames(m).Where(f => !names.Frames.ContainsKey((f.Label, f.Story))).Take(15)) report.Add($"lost frame {f.Label} {f.Story} {f.I} {f.J}");
            foreach (var a in Physical.Areas(m).Where(a => !names.Areas.ContainsKey((a.Label, a.Story))).Take(15)) report.Add($"lost area {a.Label} {a.Story} {string.Join(" ", a.Corners)}");
            report.Add($"{model}: points {names.Points.Count}, frames {names.Frames.Count} of {Physical.Frames(m).Count()}, areas {names.Areas.Count} of {Physical.Areas(m).Count()}");
            var complete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var given = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            tablesIn.Add(open.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase));
            // Settings the text file has no place for come from the .edb itself (EdbModel.OptionRows).
            var options = edb is not null ? CsiProMax.ProgramFiles.EdbModel.OptionRows(edb) : [];
            foreach (var (table, rows) in EtabsTableRows.Of(m, names).Concat(options))
            {
                given.Add(table);
                if (!open.TryGetValue(table, out var theirs)) { report.Add($"DIFF {model} / {table}: ETABS has no rows in this table"); continue; }
                // ETABS 23.2's editable load pattern table lists only the patterns selected for display: the dump of 2026-12-04
                // did not select them all first and got 1 of Model-A's 15. The live read selects every one first.
                var hidden = table.Equals("Load Pattern Definitions", StringComparison.OrdinalIgnoreCase) && theirs.Count < m.LoadPatterns.Count(p => !p.Name.StartsWith('~'));
                var idKey = rows[0].ContainsKey("UniqueName") ? "UniqueName" : rows[0].ContainsKey("Name") ? "Name" : "Material";
                // Load rows are one per object and pattern.
                string Id(Dictionary<string, string> r) => r.GetValueOrDefault(idKey, "") + (r.TryGetValue("LoadPattern", out var lp) && lp.Length > 0 ? "|" + lp : "") + (r.TryGetValue("LoadName", out var ln) && ln.Length > 0 ? "|" + ln : "");
                // A name with more rows (an area's corners four a row, a function's points, a group's objects) is matched
                // row by row in order.
                var byId = theirs.GroupBy(Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => new Queue<Dictionary<string, string>>(g), StringComparer.OrdinalIgnoreCase);
                var same = 0;
                foreach (var r in rows)
                {
                    if (!byId.TryGetValue(Id(r), out var q) || q.Count == 0) { report.Add($"{(hidden ? "hid " : "DIFF")} {model} / {table} / {Id(r)}: no such row in ETABS"); continue; }
                    var t = q.Dequeue();
                    var diffs = r.Where(kv => !Same(kv.Value, t.GetValueOrDefault(kv.Key))).Select(kv => $"{kv.Key} ours '{kv.Value}' ETABS '{t.GetValueOrDefault(kv.Key)}'").ToList();
                    if (diffs.Count > 0) report.Add($"DIFF {model} / {table} / {Id(r)}: " + string.Join("; ", diffs));
                    else same++;
                }
                var leftOut = theirs.Count == 0 ? [] : theirs[0].Keys.Where(k => k != "GUID" && !rows.Any(r => r.ContainsKey(k))).ToList();
                if (same == rows.Count && rows.Count == theirs.Count) complete.Add(table);
                if (leftOut.Count > 0) report.Add($"left {model} / {table}: fields not given: {string.Join(", ", leftOut)}");
                report.Add($"ok   {model} / {table}: {same} of {rows.Count} rows match; ETABS has {theirs.Count}");
            }
            foreach (var table in open.Keys.Where(k => !given.Contains(k)).Order()) report.Add($"none {model} / {table}: not read yet ({open[table].Count} rows)");
            completeIn.Add(complete);
        }
        // A table is complete when, in every model that has it, each of ETABS's rows is given with every field equal.
        var all = completeIn.SelectMany(c => c).Distinct().Where(t => completeIn.All(c => c.Contains(t) || !tablesIn[completeIn.IndexOf(c)].Contains(t))).Order().ToList();
        report.Add($"COMPLETE {all.Count} of {tablesIn.SelectMany(x => x).Distinct().Count()} tables: " + string.Join("; ", all));
        return report;
    }

    static bool Same(string ours, string? theirs)
    {
        if (theirs is null) return false;
        if (string.Equals(ours, theirs, StringComparison.Ordinal)) return true;
        if (double.TryParse(ours, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(theirs, NumberStyles.Float, CultureInfo.InvariantCulture, out var b))
            return a == b || Math.Abs(a - b) <= 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b)) || (a.ToString("G9", CultureInfo.InvariantCulture) == b.ToString("G9", CultureInfo.InvariantCulture));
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
