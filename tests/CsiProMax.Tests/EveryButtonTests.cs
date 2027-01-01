using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The faults found by opening every form of the three programs' menus in the Engine's page and pressing every button
/// (Ahmed 2026-12-30: "enhance the options we have if something needs fixed"). Each case sends what the form's OK sends.
/// </summary>
static class EveryButtonTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static JsonObject Do(ICsiLink link, string tool, string args) =>
        HandModel.Handle(link, JsonDocument.Parse($$"""{"tool":"{{tool}}","args":{{args}}}""").RootElement);

    static JsonObject Ok(ICsiLink link, string tool, string args)
    {
        var a = Do(link, tool, args);
        Check(a["ok"]!.GetValue<bool>(), $"{tool} failed: {a["error"]}");
        return a;
    }

    static string Samples => Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples");

    /// <summary>The steps on a copy of the file, saved into it and read again.</summary>
    static StructuralModel Saved(string file, params (string Tool, string Args)[] steps)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-button-" + Guid.NewGuid().ToString("N") + Path.GetExtension(file));
        File.Copy(file, work); File.SetAttributes(work, FileAttributes.Normal);
        try
        {
            var link = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model, work);
            foreach (var (tool, args) in steps) Ok(link, tool, args);
            var r = EdbSave.Save(work, link.Model, work);
            Check(r.Written, "not saved: " + string.Join("; ", r.Refused));
            return ProgramModelOpen.ReadItself(work)!.Model;
        }
        finally { File.Delete(work); }
    }

    static OfflineEtabs Frame(string target)
    {
        var link = new OfflineEtabs(Templates.ConcreteFrame("Buttons", [6, 5], [4], 2, 3.2));
        link.Model.Target = target;
        return link;
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        var safe = Path.Combine(Samples, "safe201-analysed-soil.FDB");

        yield return ("every button: SAFE's Edit Grid Systems, Reference Points, Draw Dimension Lines and Project Information are saved into the .FDB", () =>
        {
            var back = Saved(safe,
                ("define_grid_system", """{"name":"CPM-G","type":"Cartesian","origin_x":5,"origin_y":6,"rotation":10,"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"B","direction":"X","coordinate":4},{"label":"1","direction":"Y","coordinate":0}]}"""),
                ("add_dimension_lines", """{"lines":[[0,0,3,0]],"offset":1}"""),
                ("set_reference_geometry", """{"points":[{"x":1,"y":2,"visible":true}],"planes":[{"z":0.5,"label":"CPM-RP","visible":true}]}"""),
                ("set_project_information", """{"fields":{"Client Name":"CPM client"}}"""));
            Check(back.Grids.Count(g => g.System == "CPM-G") == 3, "the grid system's three lines");
            Check((back.DimensionLines ?? []).Any(d => d.DefaultSystem is null), "the dimension line");
            Check(back.ReferencePoints is { Count: 1 } && back.ReferencePlanes is { Count: 1 } p && p[0].Label == "CPM-RP", "the reference point and plane");
        });

        yield return ("every button: a SAFE shell uniform load set is defined, given to a slab and saved into the .FDB", () =>
        {
            var model = EdbSave.Open(safe);
            var slab = model.AreaAssigns.First(a => model.Areas.Find(x => x.Label == a.Label)?.Kind == AreaKind.Floor); var pattern = model.LoadPatterns[0].Name;
            var back = Saved(safe,
                ("define_table_rows", $$"""{"table":"Shell Uniform Load Sets","name":"CPM-SET","rows":[{"LoadPattern":{{JsonSerializer.Serialize(pattern)}},"LoadValue":"0.5"}]}"""),
                ("assign_shell_load_set", $$"""{"set":"CPM-SET","objects":["{{slab.Label}}@{{slab.Story}}"]}"""));
            Check(back.AreaLoads.Any(l => l.Object == slab.Label && LoadSets.SetOf(l) == "CPM-SET"), "the slab has the set");
        });

        yield return ("every button: SAFE's Load Cases arrows are saved, and a table set's cases keep their names", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-button-" + Guid.NewGuid().ToString("N") + ".FDB");
            File.Copy(safe, work); File.SetAttributes(work, FileAttributes.Normal);
            try
            {
                string[] Cases(ProgramModel f) => [.. f.Section(6).All("LoadCase").Select(c => c.Field("Name")!.Text)];
                List<Value>[] Shown(ProgramModel f) => [.. f.Section(10).All("S_DBTableNamedSet").Select(t => t.Items![3].Items!)];
                var file = ProgramModel.Open(work);
                var cases = Cases(file);
                Check(cases.Length >= 2, "two load cases");
                if (Shown(file).Length == 0) new EdbEdits(file).AddTableSet("CPM-DB", [], [cases[0]], [], [], new EdbEdits.TableSetOptions(false, 0, 0, 0, true, 1, 1, true, 1, 1, "Envelopes", "Envelopes", false, false));
                else { var list = Shown(file)[0]; list.Clear(); list.Add(new Value { Kind = RecordLayouts.Kind.Int32, Number = 1 }); }
                file.Write(work);
                var model = EdbSave.Open(work); var link = new OfflineEtabs(model, work); model.Target = "safe";
                Ok(link, "order_load_cases", $$"""{"order":{{JsonSerializer.Serialize(model.LoadCases.Select(c => c.Name).Reverse())}}}""");
                var r = EdbSave.Save(work, link.Model, work);
                Check(r.Written, "not saved: " + string.Join("; ", r.Refused));
                var back = ProgramModel.Open(work);
                Check(!Cases(back).SequenceEqual(cases), "the order did not change");
                Check(Cases(back)[(int)Shown(back)[0][0].Number - 1] == cases[0], "the table set shows another case now");
            }
            finally { File.Delete(work); }
        });

        yield return ("every button: what is not saved into SAFE's file says .FDB", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-button-" + Guid.NewGuid().ToString("N") + ".FDB");
            File.Copy(safe, work); File.SetAttributes(work, FileAttributes.Normal);
            try
            {
                var model = EdbSave.Open(work); var story = model.Stories[^1];
                (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Load Pattern Definitions - Auto Wind - ASCE 7-16"] = [new() { ["Name"] = "NONE", ["WindSpeed"] = "1" }];
                var r = EdbSave.Save(work, model, work);
                Check(!r.Refused.Any(x => x.Contains("the .EDB", StringComparison.Ordinal)), string.Join("; ", r.Refused));
            }
            finally { File.Delete(work); }
        });

        foreach (var target in new[] { "etabs", "sap2000", "safe" })
            yield return ($"every button: Merge Joints takes the joints as the page names them, with their story ({target})", () =>
            {
                var link = Frame(target); var m = link.Model;
                var on = m.Stories[^1].Name; var a = m.Points[0]; var b = m.Points.First(p => p != a && p.Y == a.Y);
                Ok(link, "merge_joints", $$"""{"joints":["{{a.Name}}@{{on}}","{{b.Name}}@{{on}}","{{a.Name}}@{{m.Stories[0].Name}}"],"tolerance":{{Math.Abs(a.X - b.X) + 0.01}}}""");
                Check(!m.Lines.Exists(l => l.PointI == b.Name || l.PointJ == b.Name), "nothing holds the joint merged away");
                Check(Do(link, "merge_joints", """{"joints":["1@NoStory","2"],"tolerance":1}""")["ok"]!.GetValue<bool>() == false, "a story that is not there was taken");
            });

        yield return ("every button: a group takes every colour of the form's palette and a mixed one, and an unknown word is refused", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            var at = page.IndexOf("const matColors = [", StringComparison.Ordinal);
            var palette = page[at..page.IndexOf(']', at)].Split('"').Where((_, i) => i % 2 == 1).ToList();
            Check(palette.Count > 8, "the palette");
            foreach (var target in new[] { "etabs", "sap2000", "safe" })
            {
                var link = Frame(target);
                foreach (var c in palette.Append("10504778"))
                {
                    Check(EdbEdits.ColourNumber(c) is not null, $"the program's file has no colour {c}");
                    Ok(link, "define_group", $$"""{"name":"CPM-C","color":"{{c}}"}""");
                    Check(link.Model.Passthrough.Where(r => r.Heading == GroupDefs.Heading).SelectMany(r => r.Lines).Any(l => l.Contains($"COLOR \"{c}\"", StringComparison.Ordinal) || l.Contains($"COLOR  \"{c}\"", StringComparison.Ordinal)), $"{target}: the group is not {c}");
                }
                Check(Do(link, "define_group", """{"name":"CPM-C","color":"Puce"}""")["ok"]!.GetValue<bool>() == false, "Puce was taken");
            }
        });

        yield return ("every button: SAP2000's Define Grid System Data keeps GLOBAL as its name, and another name is refused", () =>
        {
            var link = Frame("sap2000");
            const string grids = "\"grids\":[{\"label\":\"A\",\"direction\":\"X\",\"coordinate\":0},{\"label\":\"B\",\"direction\":\"X\",\"coordinate\":7},{\"label\":\"1\",\"direction\":\"Y\",\"coordinate\":0}]";
            Ok(link, "define_grids", "{\"system_name\":\"GLOBAL\"," + grids + "}");
            Check(link.Model.Grids.Exists(g => g.Label == "B" && Math.Abs(g.Coordinate - 7) < 1e-9), "the grid lines");
            Check(Do(link, "define_grids", "{\"system_name\":\"G9\"," + grids + "}")["ok"]!.GetValue<bool>() == false, "SAP2000 took a grid system name");
        });

        yield return ("every button: the Analyze and Options forms open on the model's own values and save what is picked (SAFE)", () =>
        {
            var model = ProgramModelOpen.ReadItself(safe)!.Model;
            var held = ProgramForms.Values(model, "Analysis Options - SAPFire Options").ToDictionary(v => v.Field.Key, v => v.Value);
            Check(held.GetValueOrDefault("SolverOpt") is { Length: > 0 } && held.GetValueOrDefault("AnalysisPro") is { Length: > 0 }, "the solver of the file");
            Check(ProgramForms.Values(model, "Preferences - Tolerance").Any(v => v.Field.Key == "MaxInclHorzBmFlr" && v.Value.Length > 0), "the tolerance of the file");
            var bars = EdbModel.BarNames(ProgramModel.Open(ProgramFile.Read(safe)).Section(2));
            var (top, bottom) = (bars[1], bars[3]);
            var back = Saved(safe, ("set_program_form", $$$"""{"table":"Analysis Options - Cracking Analysis Options","values":{"ReinfSource":"Quick","TopBarSize":{{{JsonSerializer.Serialize(top)}}},"TopSpacing":"0.2","BotBarSize":{{{JsonSerializer.Serialize(bottom)}}},"BotSpacing":"0.25","MinTenRat":"0.002","MinCompRat":"0.001"}}"""));
            var quick = ProgramForms.Values(back, "Analysis Options - Cracking Analysis Options").ToDictionary(v => v.Field.Key, v => v.Value);
            Check(quick["ReinfSource"] == "Quick" && quick["TopBarSize"] == top && quick["BotBarSize"] == bottom && quick["TopSpacing"] == "0.2" && quick["MinCompRat"] == "0.001", "the cracking options: " + string.Join(", ", quick));
        });

        yield return ("every button: Load Case Data's results saved, nonlinear parameters, mass source, staged and modal options go into the .FDB, the rest beside it (SAFE, 2027-01-01)", () =>
        {
            const string more = SafeKept.Prefix + SafeKept.CaseMore, stagedTable = "Load Case Definitions - Nonlinear Staged Construction";
            static string Row(string name, string row) => $$"""{"table":"{{more}}","name":"{{name}}","rows":[{{row}}]}""";
            var work = Path.Combine(Path.GetTempPath(), "cpm-case-" + Guid.NewGuid().ToString("N") + ".FDB");
            File.Copy(safe, work); File.SetAttributes(work, FileAttributes.Normal);
            try
            {
                var at = ProgramModelOpen.ReadItself(work)!.Model; var pattern = at.LoadPatterns[0].Name; var source = CsiProMax.Lateral.MassSource.Of(at).Name;
                StructuralModel Step(string what, params (string Tool, string Args)[] steps)
                {
                    var link = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model, work);
                    foreach (var (tool, args) in steps) Ok(link, tool, args);
                    var r = EdbSave.Save(work, link.Model, work);
                    Check(r.Written, what + " not saved: " + string.Join("; ", r.Refused));
                    Check(r.Unproven is { Count: > 0 }, what + " is not said to be not proven");
                    SafeKept.Write(link.Model, work);
                    return ProgramModelOpen.ReadItself(work)!.Model;
                }
                Dictionary<string, string> Of(StructuralModel m, string name) => m.DefinitionTables?.GetValueOrDefault(more)?.Find(r => r["Name"] == name) ?? [];
                void Has(StructuralModel m, string name, params (string Field, string Value)[] all) { foreach (var (f, v) in all) Check(EdbSafeValues.Equal(Of(m, name).GetValueOrDefault(f), v), $"{name}: {f} is {Of(m, name).GetValueOrDefault(f) ?? "not there"}, not {v}"); }
                var back = Step("new cases",
                    ("define_load_case", $$"""{"name":"NL","type":"Nonlinear Static","loads":[{"pattern":"{{pattern}}","factor":1}]}"""),
                    ("define_table_rows", Row("NL", $$"""{"Mass Source":"{{source}}","Results Type":"Multiple States","Min States":"5","Max States":"50","Max Total Steps":"400","Max Null Steps":"60","Max CS Iterations":"12","Max NR Iterations":"45","Iteration Tolerance":"0.0002","Line Search?":"Yes","Max Searches":"15","Search Tolerance":"0.2","Search Factor":"1.5","Design Type":"User Defined","User Design Type":"Live"}""")),
                    ("define_load_case", $$"""{"name":"RZ","type":"Modal - Ritz","loads":[{"accel":"U1","factor":1},{"pattern":"{{pattern}}","factor":1}]}"""),
                    ("define_table_rows", Row("RZ", $$"""{"Target Mass Participation Ratios":"UX=95; {{pattern}}=90","Maximum Cycles":"UX=4"}""")),
                    ("define_load_case", """{"name":"EI","type":"Modal - Eigen","eigen_shift":0.5,"eigen_cutoff":2,"eigen_tolerance":1e-7}"""),
                    ("define_table_rows", Row("EI", """{"Auto Shift?":"No"}""")),
                    ("define_table_rows", $$"""{"table":"{{stagedTable}}","name":"ST","rows":[{"Stage":"1","StageName":"S1","Operation":"Add Structure","ObjectType":"Group","ObjectName":"All"}]}"""),
                    ("define_table_rows", Row("ST", """{"Geometric Nonlinearity":"P-Delta","Results Type":"Two or More Times In Each Stage","Min Instantaneous":"3","Min Time Dependent":"4","Max NR Iterations":"30"}""")));
                Has(back, "NL", ("Mass Source", source), ("Results Type", "Multiple States"), ("Min States", "5"), ("Max States", "50"), ("Max Total Steps", "400"), ("Max Null Steps", "60"), ("Max CS Iterations", "12"), ("Max NR Iterations", "45"),
                    ("Iteration Tolerance", "0.0002"), ("Line Search?", "Yes"), ("Max Searches", "15"), ("Search Tolerance", "0.2"), ("Search Factor", "1.5"), ("Design Type", "User Defined"), ("User Design Type", "Live"));
                Has(back, "RZ", ("Target Mass Participation Ratios", $"UX=95; {pattern}=90"), ("Maximum Cycles", "UX=4"));
                Has(back, "EI", ("Auto Shift?", "No"));
                Has(back, "ST", ("Geometric Nonlinearity", "P-Delta"), ("Results Type", "Two or More Times In Each Stage"), ("Min Instantaneous", "3"), ("Min Time Dependent", "4"), ("Max NR Iterations", "30"));
                Check(AnalysisDefs.ReadCase(back.LoadCases.Find(c => c.Name == "EI")!) is { EigenShift: 0.5, EigenCutoff: 2, EigenTolerance: 1e-7 }, "the modal case's own frequencies");
                var file = EdbCaseMore.Rows(ProgramModel.Open(ProgramFile.Read(work))).ToDictionary(r => r.Name, r => r.Values);
                Check(file["NL"].ContainsKey("Max States") && !file["NL"].ContainsKey("Design Type") && !file["RZ"].ContainsKey("Maximum Cycles"), "what the file itself holds: " + string.Join(", ", file["NL"]));
                // Into the .f2k, on the case's own row.
                var f2k = CsiProMax.CsiTables.CsiTableText.Parse(CsiProMax.F2k.F2kWriter.Write(back).Text);
                var nl = f2k["LOAD CASE DEFINITIONS - NONLINEAR STATIC"].First(r => r["Name"] == "NL");
                Check(nl["Max States"] == "50" && nl["Design Type"] == "User Defined" && nl["User Design Type"] == "Live" && nl["Load Name"] == pattern, "the .f2k's row: " + string.Join(", ", nl));
                Check(f2k["MODAL CASE DEFINITIONS - RITZ"].First(r => r["Load Name"] == "U1")["Target Ratio"] == "95" && !f2k.ContainsKey("LOAD CASE DATA"), "the .f2k's Ritz loads");
                // Put back to the form's defaults, renamed, and nothing of it left.
                back = Step("defaults", ("define_table_rows", Row("NL", """{"Max Total Steps":"300"}""")), ("define_table_rows", Row("ST", "")), ("define_load_case", """{"name":"EJ","was":"EI","type":"Modal - Eigen","max_modes":6}"""));
                Has(back, "NL", ("Max Total Steps", "300"), ("Mass Source", source)); Has(back, "EJ", ("Auto Shift?", "No"));
                Check(Of(back, "NL").Keys.All(k => k is "Name" or "Mass Source" or "Max Total Steps") && !Of(back, "ST").ContainsKey("Results Type") && !Of(back, "ST").ContainsKey("Geometric Nonlinearity"), "a value taken off is still there: " + string.Join(", ", Of(back, "NL").Concat(Of(back, "ST"))));
                Check(AnalysisDefs.ReadCase(back.LoadCases.Find(c => c.Name == "EJ")!) is { EigenShift: 0.5, EigenCutoff: 2, MaxModes: 6 }, "a modal case defined again lost its own frequencies");
            }
            finally { File.Delete(work); File.Delete(SafeKept.FileFor(work)); }
        });

        yield return ("every button: a table named set is saved, changed and deleted (SAFE)", () =>
        {
            static string Set(string name, string end) => $$"""{"section":"DATABASE TABLE NAMED SETS","name":"{{name}}","lines":["DBTABLESET \"{{name}}\"  ISUSERBASEREAC  \"No\"  ISALLMODES  \"No\"  STARTMODE  1 ENDMODE  {{end}} ISALLBUCKLINGMODES  \"Yes\"  STARTBUCKLINGMODE  1 ENDBUCKLINGMODE  6 MULTISTEP  \"Envelopes\"  NLSTATIC  \"Envelopes\"  MODALHIST  \"Envelopes\"  DIRECTHIST  \"Envelopes\"  LOADCOMBO  \"Envelopes\"  UNFORMATTED  \"No\"  EXPOSEALL  \"Yes\"","DBTABLESETTABLEKEY \"{{name}}\"  \"Program Control\""]}""";
            var work = Path.Combine(Path.GetTempPath(), "cpm-set-" + Guid.NewGuid().ToString("N") + ".FDB");
            File.Copy(safe, work); File.SetAttributes(work, FileAttributes.Normal);
            try
            {
                foreach (var (tool, args, has) in new[] { ("define_e2k_item", Set("CPM-DB", "12"), "ENDMODE  12"), ("define_e2k_item", Set("CPM-DB", "5").Replace("\"name\":", "\"was\":\"CPM-DB\",\"name\":"), "ENDMODE  5"), ("define_e2k_item", """{"section":"DATABASE TABLE NAMED SETS","name":"CPM-DB","lines":[]}""", "") })
                {
                    var link = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model, work);
                    Ok(link, tool, args);
                    var r = EdbSave.Save(work, link.Model, work);
                    Check(r.Written, "not saved: " + string.Join("; ", r.Refused));
                    var line = E2kWriter.Write(ProgramModelOpen.ReadItself(work)!.Model).Split('\n').FirstOrDefault(l => E2kText.Tokenize(l.Trim()) is ["DBTABLESET", "\"CPM-DB\"", ..]);
                    Check(has.Length == 0 ? line is null : line is not null && string.Join(" ", E2kText.Tokenize(line)).Contains(string.Join(" ", E2kText.Tokenize(has)), StringComparison.Ordinal), $"after {args[..60]}: {line}");
                }
            }
            finally { File.Delete(work); }
        });

        yield return ("every button: a form's OK keeps what the program's form keeps (page)", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains("v.UseMMFiles = mm || \"Program Determined\"", StringComparison.Ordinal), "memory-mapped files back to Program Determined");
            Check(page.Contains("o.name = names[i]", StringComparison.Ordinal), "an object's rows are found by its name: a wall hinge, added frame hinges, turned shells");
            var link = Frame("etabs");
            var one = link.Model.LineAssigns[0];
            Ok(link, "assign_frame_data", $$$"""{"objects":["{{{one.Label}}}@{{{one.Story}}}"],"offset_i":0.2,"offset_j":0.1,"rigid_zone":0.5,"tables":{"Frame Assignments - End Length Offsets":[{"OffsetOpt":"User","OffsetI":"0.2","OffsetJ":"0.1","RigidFact":"0.5","SelfWtOpt":"Clear Length"}]}}""");
            var shown = AssignTables.Shown(one)[AssignTables.EndOffsets][0];
            Check(PropertyDefs.Value(one.Extra, "LENGTHOFFI") == "0.2" && shown["SelfWtOpt"] == "Clear Length" && shown["RigidFact"] == "0.5", "the end length offsets form's row");
            Ok(link, "assign_frame_data", $$$"""{"objects":["{{{one.Label}}}@{{{one.Story}}}"],"tables":{"Frame Assignments - End Length Offsets":[{"OffsetOpt":"Auto","OffsetI":"0","OffsetJ":"0","RigidFact":"0","SelfWtOpt":"Auto"}]}}""");
            Check(PropertyDefs.Value(one.Extra, "LENGTHOFFI") is null && one.Tables?.ContainsKey(AssignTables.EndOffsets) != true, "back to automatic");
            Check(page.Contains("IceThick: String(+(+ice / per)", StringComparison.Ordinal), "the ice thickness is typed in mm or in and sent in the model's own unit");
        });

        yield return ("every button: a line or area spring's form sends no point spring's fields", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains("if (kind !== \"point\") for (const f of [\"Nonlinearity Specification\"", StringComparison.Ordinal), "the point spring's fields go with a line or area spring");
            var link = Frame("etabs");
            Ok(link, "define_spring", """{"kind":"line","name":"LS","values":{"U2":5},"extras":{"Color":"Blue","Notes":"n","Stiffness Option":"User","NonlinOpt2":"None","NonlinOpt3":"None","Link Property":""}}""");
            Ok(link, "define_spring", """{"kind":"area","name":"AS","values":{"U3":5},"extras":{"Color":"Blue","Notes":"","Stiffness Option":"User","NonlinOpt3":"None","Compression Stiffness":"","Link Property":""}}""");
        });

        var etabs = new[] { Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL"), "/tmp/models/etabs-small-00-base.EDB" }.FirstOrDefault(f => f is not null && File.Exists(f) && f.EndsWith(".EDB", StringComparison.OrdinalIgnoreCase));
        if (etabs is null) yield break;
        yield return ("every button: ETABS's spring forms save their options, colour and notes into the .EDB (real file)", () =>
        {
            var back = Saved(etabs,
                ("define_spring", """{"kind":"line","name":"CPM-LS","values":{"U2":5},"extras":{"Color":"Blue","Notes":"line note","Stiffness Option":"User","NonlinOpt2":"Tension Only","NonlinOpt3":"None"}}"""),
                ("define_spring", """{"kind":"area","name":"CPM-AS","values":{"U3":5},"extras":{"Color":"10504778","Notes":"n","Stiffness Option":"User","NonlinOpt3":"Elasto-Plastic","Compression Stiffness":"3","Compression Strength":"4","Tension Stiffness":"5","Tension Strength":"6"}}"""),
                ("define_spring", """{"kind":"point","name":"CPM-PS","values":{"UZ":5},"extras":{"Color":"Red","Notes":"p","Stiffness Option":"User","Nonlinearity Specification":"Quick","NonlinOpt":"Compression Only"}}"""));
            string? Of(string kind, string name, string field) => StructureExtras.Get(back, StructureExtras.SpringTable(kind), name).GetValueOrDefault(field);
            Check(Of("line", "CPM-LS", "NonlinOpt2") == "Tension Only" && Of("line", "CPM-LS", "Notes") == "line note" && Of("line", "CPM-LS", "Color") == "Blue", "the line spring");
            Check(Of("area", "CPM-AS", "NonlinOpt3") == "Elasto-Plastic" && Of("area", "CPM-AS", "Tension Strength") == "6" && Of("area", "CPM-AS", "Color") == "10504778", "the area spring");
            Check(Of("point", "CPM-PS", "NonlinOpt") == "Compression Only" && Of("point", "CPM-PS", "Notes") == "p", "the point spring");
        });

        yield return ("every button: ETABS's named sets, wind parameters, damping, link and function deletes are saved (real file)", () =>
        {
            const string wind = "Frame Loads Assignments - Open Structure Wind Parameters";
            static string Item(string section, string name, params string[] lines) => JsonSerializer.Serialize(new { section, name, lines });
            var back = Saved(etabs,
                ("assign_frame_data", $$$"""{"objects":["C1@Story1"],"tables":{"{{{wind}}}":[{"IsLoaded":"Yes","IceThick":"10","CoeffType":"User","UserCoeff":"1.4"}]}}"""),
                ("assign_frame_data", $$$"""{"objects":["C2@Story1"],"tables":{"{{{wind}}}":[{"IsLoaded":"No","IceThick":"0","CoeffType":"Program Calculated","UserCoeff":""}]}}"""),
                ("assign_frame_data", $$$"""{"objects":["C3@Story1"],"tables":{"{{{wind}}}":[{"IsLoaded":"Yes","IceThick":"0","CoeffType":"Program Calculated","UserCoeff":""}]}}"""),
                ("assign_frame_data", """{"objects":["C4@Story1"],"tables":{"Frame Assignments - End Length Offsets":[{"OffsetOpt":"User","OffsetI":"0.2","OffsetJ":"0.1","RigidFact":"0.5","SelfWtOpt":"Clear Length"}]}}"""),
                ("assign_frame_data", """{"objects":["B1@Story1"],"tables":{"Frame Assignments - End Length Offsets":[{"OffsetOpt":"Auto","OffsetI":"0","OffsetJ":"0","RigidFact":"0","SelfWtOpt":"Full Length"}]}}"""),
                ("define_table_rows", """{"table":"Load Case Definitions - Damping - Modal","name":"Live","rows":[{"DampType":"Constant","ConstDamp":"0.05"}]}"""),
                ("define_e2k_item", Item("NAMED FRAME RELEASES", "CPM-FR", "NAMEDFRELEASE \"CPM-FR\" RELEASE \"M2I M3I M3J\"", "NAMEDFRELEASE \"CPM-FR\"")),
                ("define_e2k_item", Item("NAMED FRAME MODIFIERS", "CPM-FM", "NAMEDFMODIFIER \"CPM-FM\" PROPMODI33 0.35")),
                ("define_e2k_item", Item("WALKING VIBRATIONS", "CPM-W", "WALKINGVIBRATION \"CPM-W\"  STORY \"Story2\"  RITZMODESPERSTEP 2  MODALDAMPING 0.03  PERSONWEIGHT 733.957  PEAKLOADFACTOR 1.4  WALKINGFREQUENCY 2  FORWARDSPEED 1524  DURATIONOFIMPACT 0.45  PEAKACCELTHRESHHOLDOPTION \"Office\"", "WALKINGVIBRATIONPOINT \"CPM-W\"  0  3000", "WALKINGVIBRATIONPOINT \"CPM-W\"  6000  3000")),
                ("delete_definition", """{"kind":"function","name":"UnifTH"}"""),
                ("set_program_form", """{"table":"Analysis Options - Design and Response Recovery Options","values":{"UseMMFiles":"No"}}"""));
            Dictionary<string, string> Wind(string label) => EdbModel.MeaningOf(back.LineAssigns.First(a => a.Label == label && a.Story == "Story1"), wind);
            Dictionary<string, string> Ends(string label) => AssignTables.Shown(back.LineAssigns.First(a => a.Label == label && a.Story == "Story1"))[AssignTables.EndOffsets][0];
            Check(Ends("C4")["SelfWtOpt"] == "Clear Length" && Ends("C4")["OffsetI"] == "0.2" && Ends("C4")["RigidFact"] == "0.5", "a column's end length offsets");
            Check(Ends("B1") is { } b1 && b1["SelfWtOpt"] == "Full Length" && b1["OffsetOpt"] == "Auto", "a beam's self weight option alone");
            Check(Wind("C1").GetValueOrDefault("IceThick") == "10" && Wind("C1").GetValueOrDefault("UserCoeff") == "1.4", "the ice and the coefficient");
            Check(Wind("C2").GetValueOrDefault("IsLoaded") == "No" && Wind("C3").Count == 0, "a frame not loaded, and one with the program's own");
            var text = E2kWriter.Write(back);
            Check(text.Contains("\"CPM-FR\"", StringComparison.Ordinal) && text.Contains("\"CPM-FM\"", StringComparison.Ordinal) && text.Contains("\"CPM-W\"", StringComparison.Ordinal), "the named sets");
            Check(!text.Contains("FUNCTION \"UnifTH\"", StringComparison.Ordinal), "the function is gone");
        });
    }
}
