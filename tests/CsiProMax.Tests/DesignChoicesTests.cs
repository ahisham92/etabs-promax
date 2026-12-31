using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>What the Design menu's forms pick beside preferences and overwrites (Ahmed 2026-12-30): the combinations and groups of each
/// design, a frame's own design procedure and the general pier sections, against ETABS's own .EDB and .e2k of the same model.</summary>
static class DesignChoicesTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    /// <summary>The words a text says of them, one line each.</summary>
    static HashSet<string> Said(IEnumerable<string> lines)
    {
        var said = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in lines)
            if (E2kText.Tokenize(line) is { Count: > 3 } t)
                if (t[0] == "COMBO" && t[2] == "DESIGN" || t[0] == "PIERSECTION") said.Add(string.Join(" ", t.Take(6)));
                else if (t[0] == "LINEASSIGN" && t.IndexOf("DESIGN", 3) is > 0 and var at) said.Add($"{t[1].ToUpperInvariant()} {t[2].ToUpperInvariant()} DESIGN {t[at + 1]}");
        return said;
    }

    static StructuralModel Small()
    {
        var m = new StructuralModel { Target = "etabs" };
        m.Materials.AddRange([new() { Name = "S", Lines = [["TYPE", "\"Steel\""]] }, new() { Name = "C", Lines = [["TYPE", "\"Concrete\""]] }]);
        m.FrameSections.AddRange([new() { Name = "W", Lines = [["MATERIAL", "\"S\""]] }, new() { Name = "R", Lines = [["MATERIAL", "\"C\""]] }]);
        m.LineAssigns.AddRange([new() { Label = "B1", Story = "Story1", Section = "W" }, new() { Label = "B2", Story = "Story1", Section = "R" }]);
        foreach (var n in new[] { "U1", "U2" }) m.Combos.Add(new() { Name = n, Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"Dead\"", "SF", "1"]] });
        m.Passthrough.Add(new() { Heading = GroupDefs.Heading, After = "", Lines = ["  GROUP \"All\"", "  GROUP \"G1\"", "  GROUP \"G1\" STEELDESIGN", "  GROUP \"G2\""] });
        return m;
    }

    static void Set(StructuralModel m, string kind, string item, string value) => ProgramForms.SetPreferenceItems(m, kind, new Dictionary<string, string> { ["kept:" + item] = value });

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("design choices: combinations and groups picked for a design are the model's own lines, not the Engine's alone", () =>
        {
            var m = Small();
            Set(m, "steel", "Design Combinations", "U1;U2"); Set(m, "concrete", "Design Combinations", "U1"); Set(m, "steel", "Deflection Combinations", "U2");
            Check(m.Kept is not { Count: > 0 }, "kept in the Engine alone");
            Check(string.Join(" ", m.Combos[0].Lines.SelectMany(l => l)) == "TYPE \"Linear Add\" DESIGN \"Steel\" COMBOTYPE \"Strength\" DESIGN \"Concrete\" COMBOTYPE \"Strength\" LOADCASE \"Dead\" SF 1", string.Join(" ", m.Combos[0].Lines.SelectMany(l => l)));
            var steel = ProgramForms.PreferenceExtras(m, "steel");
            Check(steel["Design Combinations"] == "U1;U2" && steel["Deflection Combinations"] == "U2" && steel["Design Groups"] == "G1", string.Join("; ", steel));
            Set(m, "steel", "Design Groups", "All;G2");
            Check(ProgramForms.PreferenceExtras(m, "steel")["Design Groups"] == "All;G2", "the groups");
            Set(m, "steel", "Design Combinations", "");
            Check(!ProgramForms.PreferenceExtras(m, "steel").ContainsKey("Design Combinations"), "not taken out");
            try { Set(m, "steel", "Design Combinations", "U9"); } catch (ArgumentException) { return; }
            throw new Exception("a combination that is not there was taken");
        });

        yield return ("design choices: a frame's procedure is refused for a section it can't design, and goes into the text in ETABS's own words", () =>
        {
            var m = Small();
            Set(m, "procedure", "B1@Story1", "Composite Beam Design");
            Check(Said(E2kWriter.Write(m).Split('\n')).Contains("\"B1\" \"STORY1\" DESIGN \"COMPOSITE\""), "the word");
            // The word ETABS Ultimate writes (ULT4, 2026-12-30).
            Set(m, "procedure", "B2@Story1", "No Design");
            Check(Said(E2kWriter.Write(m).Split('\n')).Contains("\"B2\" \"STORY1\" DESIGN \"NODESIGN\""), "ETABS's word for no design");
            Set(m, "procedure", "B2@Story1", "Concrete Frame Design");
            var left = new List<string>();
            var text = E2kWriter.Write(m, null, left);
            Check(Said(text.Split('\n')).Contains("\"B2\" \"STORY1\" DESIGN \"CONCRETE\"") && left.Count == 0, "ETABS's word for concrete (EX1, 2026-12-31): " + string.Join("; ", left));
            Set(m, "procedure", "B1@Story1", "");
            Check(ProgramForms.PreferenceExtras(m, "procedure").Count == 1, "not put back");
            foreach (var (frame, to) in new[] { ("B1@Story1", "Concrete Frame Design"), ("B2@Story1", "Steel Frame Design") })
                try { Set(m, "procedure", frame, to); throw new Exception($"{frame} took {to}"); } catch (ArgumentException) { }
        });

        yield return ("design choices: a composite design group an older version kept in the log comes back; it, bracing and stud rows go to the Run only with a text file", () =>
        {
            var m = Small();
            var rows = new Dictionary<string, List<Dictionary<string, string>>>
            {
                ["Steel Frame Lateral Bracing - Point"] = [new() { ["Type"] = "Top", ["DistType"] = "RelDist", ["RelDist"] = "0.25" }, new() { ["Type"] = "All", ["DistType"] = "AbsDist", ["AbsDist"] = "2" }],
                ["Composite Beam Additional Sections With Studs"] = [new() { ["DistType"] = "RelDist", ["RelDistS"] = "0", ["RelDistE"] = "0.5", ["NumStuds"] = "12" }],
            };
            AssignTables.Set(m.LineAssigns[0], rows);
            Set(m, "composite", "Design Groups", "G2");
            Check(DesignKept.Rows(m).Count == 0, "the .EDB has the bracing and the group itself (2026-12-31)");
            Check(CsiProMax.E2k.E2kWriter.Write(m).Contains("GROUP \"G2\" COMPOSITEDESIGN", StringComparison.Ordinal), "the group's word in the text");
            Check(DesignKept.Rows(m, fromText: true).Count == 4, "a text file has no bracing: the Run puts it in");
            var back = Small();
            back.Units = new Units { Force = m.Units.Force, Length = "mm", Temperature = "C" }; m.Units = new Units { Force = m.Units.Force, Length = "m", Temperature = "C" };
            back.Passthrough.Add(new RawSection { Heading = ProjectInformation.LogHeading, Lines = ["  STARTCOMMENTS", ProjectInformation.KeptLine + "[m]: Group Definitions | G2 | Composite = Yes", "  ENDCOMMENTS", "  END"] });
            Check(DesignKept.Read(back, "/nowhere.EDB").Length > 0, "nothing read");
            Check(ProgramForms.PreferenceExtras(back, "composite")["Design Groups"] == "G2", "the group");
        });

        yield return ("design choices: the settings ETABS's file loses can be put into a model open in the program with no Engine Run, and only when asked", () =>
        {
            var tool = CsiProMax.Assistant.Etabs.EtabsDesignAtRun.PutBack;
            var chat = CsiProMax.Assistant.Tools.ProgramTools.Chat(CsiProMax.Assistant.Etabs.CsiProgram.Etabs);
            Check(chat.Any(t => t.Name == tool.Name) && tool.Ask == CsiProMax.Assistant.Tools.Ask.Changes, "not offered in ETABS, or not asked for");
            Check(!CsiProMax.Assistant.Tools.ProgramTools.Chat(CsiProMax.Assistant.Etabs.CsiProgram.Safe).Any(t => t.Name == tool.Name), "offered in SAFE, whose file is another");
        });

        yield return ("design choices: the Design menu has ETABS's slab and concrete shell items, and none of them only sends to ETABS", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Concrete Shell Design\", shell]", "\"m:etg:stories:slab\"", "kept:Design Stories", "kept:Design Requests", "async function etgRows(", "case \"resetOver\"", "case \"stripOver\"" })
                Check(html.Contains(part), "viewer.html lost " + part);
        });

        yield return ("design choices: codes ETABS has tables for but does not list are not offered and are refused; the model's own stays", () =>
        {
            foreach (var (kind, code) in new[] { ("steel", "Chinese 2018"), ("concrete", "Chinese 2010"), ("composite", "CSA S16-09"), ("slab", "Eurocode 2-2023") })
            {
                var m = Small();
                Check(ProgramForms.Codes(m.Target, kind).Contains(code) && !ProgramForms.CodesFor(m, kind).Contains(code), kind + " offers " + code);
                var refused = false;
                try { ProgramForms.NeedsCode(m, kind, code); } catch (ArgumentException) { refused = true; }
                Check(refused, kind + " takes " + code);
                ProgramForms.SetCode(m, kind, code);
                Check(ProgramForms.CodesFor(m, kind).Contains(code), "the model's own code is not in its list");
            }
        });

        yield return ("design choices: a SAP2000 model is offered the codes of SAP2000 26.3's own lists, no more and no fewer; the model's own stays", () =>
        {
            // The number of codes in each list of its preference forms (pictures of 2026-12-31).
            foreach (var (kind, count, code) in new[] { ("steel", 29, "Chinese 2018"), ("concrete", 24, "AASHTO Concrete 07"), ("aluminum", 3, "AA-ASD 2000"), ("cold_formed", 4, ""), ("shell", 2, "") })
            {
                var m = new StructuralModel { Target = ProgramOptions.Sap2000 };
                Check(ProgramForms.CodesFor(m, kind) is var codes && codes.Count == count && !codes.Contains(code), $"{kind}: {codes.Count} codes: {string.Join(", ", codes)}");
                if (code.Length == 0) continue;
                var refused = false;
                try { ProgramForms.NeedsCode(m, kind, code); } catch (ArgumentException) { refused = true; }
                Check(refused, kind + " takes " + code);
                ProgramForms.SetCode(m, kind, code);
                Check(ProgramForms.CodesFor(m, kind).Contains(code), "the model's own code is not in its list");
            }
        });

        yield return ("design choices: SAP2000's own Design Code lists are offered whole and nothing beside them; the model's own code stays", () =>
        {
            string N(string c) => new string([.. c.ToLowerInvariant().Where(char.IsLetterOrDigit)]).Replace("nzs31012006", "nzs310106").Replace("en1993112005a12014", "en1993112005");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var lists = html[html.IndexOf("const sapCodes = {", StringComparison.Ordinal)..]; lists = lists[..lists.IndexOf("};", StringComparison.Ordinal)];
            StructuralModel Sap() { var m = Small(); m.Target = ProgramOptions.Sap2000; return m; }
            foreach (var kind in new[] { "steel", "concrete", "aluminum", "cold_formed", "shell" })
            {
                var from = lists[(lists.IndexOf(kind + ": [", StringComparison.Ordinal) + kind.Length + 3)..];
                var shown = from[..from.IndexOf(']')].Split('"').Where((_, i) => i % 2 == 1).Select(N).Order().ToList(); // the lists as the pictures of 2026-12-31 have them
                var offered = ProgramForms.CodesFor(Sap(), kind).Select(N).Order().ToList();
                Check(shown.SequenceEqual(offered), $"{kind}: only shown {string.Join(", ", shown.Except(offered))}; only offered {string.Join(", ", offered.Except(shown))}");
            }
            foreach (var (kind, code) in new[] { ("steel", "AASHTO-LRFD-2020"), ("steel", "AISC-ASD01"), ("concrete", "Indian IRC 112-2020"), ("concrete", "ACI 318-99"), ("aluminum", "AA-ASD 2000") })
            {
                var (m, refused) = (Sap(), "");
                try { ProgramForms.NeedsCode(m, kind, code); } catch (ArgumentException ex) { refused = ex.Message; }
                Check(refused.Contains("SAP2000 26.3"), kind + " takes " + code);
                ProgramForms.SetCode(m, kind, code);
                Check(ProgramForms.CodesFor(m, kind).Contains(code), "the model's own code is not in its list");
                ProgramForms.NeedsCode(m, kind, code);
            }
        });

        yield return ("design choices: one combination in several lists of a design is one line of the text, as ETABS writes it, and reads back", () =>
        {
            var m = Small();
            Set(m, "slab", "Service Sustained Combinations", "U1"); Set(m, "slab", "Design Combinations", "U1"); Set(m, "steel", "Design Combinations", "U1"); Set(m, "steel", "Deflection Combinations", "U1"); Set(m, "joist", "Design Combinations", "U2");
            var text = E2kWriter.Write(m);
            var said = text.Split('\n').Select(l => string.Join(" ", E2kText.Tokenize(l))).ToList();
            foreach (var line in new[] { "COMBO \"U1\" DESIGN \"Steel\" COMBOTYPE \"Strength\" COMBOTYPE \"Deflection\"", "COMBO \"U1\" DESIGN \"Slab\" COMBOTYPE \"Strength\" COMBOTYPE \"Service Sustained\"", "COMBO \"U2\" DESIGN \"Joist\" COMBOTYPE \"Strength\"" })
                Check(said.Contains(line), "not in the text: " + line);
            Set(m, "steel", "Design Combinations", "");
            var steel = DesignChoices.Read(m, "steel");
            Check(!steel.ContainsKey("Design Combinations") && steel["Deflection Combinations"] == "U1" && DesignChoices.Read(m, "slab")["Service Sustained Combinations"] == "U1", "taking it out of one list took it out of another");
        });

        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } folder) yield break;
        var saves = Path.Combine(Path.GetDirectoryName(folder)!, "tonight", "sapsaves26", "results");
        if (!Directory.Exists(saves)) yield break;

        // ETABS keeps its own default combinations out of the .e2k, so the test takes that mark off a copy in memory to see how they are read.
        foreach (var version in new[] { "20.1", "22.5" })
            yield return ($"design choices: the combinations ETABS {version} picked for composite beams are read as picked", () =>
            {
                var saved = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder)!)!, "older-versions", "floor-load", $"etabs{version}-composite-as-saved.EDB");
                if (!File.Exists(saved)) return;
                var file = ProgramModel.Open(saved);
                var combos = file.Section(6).Items!.SelectMany(x => x.Items ?? []).Where(x => x.Class == "Combo").ToList();
                foreach (var c in combos) c.Items![c.Format == 8 ? 53 : 48].Number = 0;
                var text = EdbModel.E2k("ETABS", version, file.Section(1), file.Section(2), file.Section(5), file.Section(6), file.Section(7), file.Section(8));
                foreach (var use in new[] { "D", "S" })
                    Check(System.Text.RegularExpressions.Regex.IsMatch(text, $"COMBO +\"DCmp{use}1\" +DESIGN +\"Composite\" +COMBOTYPE +\"{(use == "D" ? "Deflection" : "Strength")}\""), $"DCmp{use}1: " + string.Join(" | ", text.Split('\n').Where(l => l.Contains($"\"DCmp{use}1\"")).Take(3)));
            });

        yield return ("design choices: bracing, studs, combinations in several lists and the settings ETABS saved on 2026-12-31 are written and read back", () =>
        {
            var source = Path.Combine(Path.GetDirectoryName(folder)!, "one-check", "design-more", "walls-composite.EDB");
            if (!File.Exists(source)) return;
            var temp = Path.Combine(Path.GetTempPath(), "cpm-design-rows-" + Guid.NewGuid().ToString("N") + ".EDB");
            try
            {
                var m = EdbSave.Open(source);
                string Mark(LineAssign a) => DesignChoices.FrameName(a);
                bool Steel(LineAssign a) => a.Label.StartsWith('B') && m.Materials.Find(x => x.Name == E2kText.Unquote(PropertyDefs.Value(m.FrameSections.Find(f => f.Name == a.Section)?.Lines ?? [], "MATERIAL") ?? ""))?.Lines.Exists(l => string.Join(" ", l).Contains("\"Steel\"", StringComparison.Ordinal)) == true;
                var beams = m.LineAssigns.Where(Steel).Take(2).ToList();
                Check(beams.Count == 2, "no steel beams");
                var one = new Dictionary<string, List<Dictionary<string, string>>>
                {
                    ["Steel Frame Lateral Bracing - Point"] = [new() { ["Type"] = "Top", ["DistType"] = "RelDist", ["RelDist"] = "0.13" }, new() { ["Type"] = "Bottom", ["DistType"] = "RelDist", ["RelDist"] = "0.37" }],
                    ["Steel Frame Lateral Bracing - Uniform"] = [new() { ["Type"] = "All", ["DistType"] = "RelDist", ["RelDistS"] = "0.52", ["RelDistE"] = "0.71" }],
                };
                AssignTables.Set(beams[0], one);
                foreach (var n in new[] { "CPM-U1", "CPM-U2" }) m.Combos.Add(new() { Name = n, Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", E2kText.Quote(m.LoadPatterns[0].Name), "SF", "1"]] });
                Set(m, "steel", "Design Combinations", "CPM-U1;CPM-U2"); Set(m, "steel", "Deflection Combinations", "CPM-U2");
                Set(m, "slab", "Design Combinations", "CPM-U1"); Set(m, "slab", "Service Initial Combinations", "CPM-U1;CPM-U2"); Set(m, "slab", "Service Sustained Combinations", "CPM-U2"); Set(m, "concrete", "Crack Width Combinations", "CPM-U1");
                ProgramForms.Set(m, "Composite Beam Design Preferences - " + ProgramForms.Code(m, "composite"), new Dictionary<string, string> { ["StudPos"] = "Weak Position" });
                ProgramForms.Set(m, "Concrete Slab Design Preferences - " + ProgramForms.Code(m, "slab"), new Dictionary<string, string> { ["IncreaseFlexRebar"] = "Yes" });
                var r = EdbSave.Save(source, m, temp);
                Check(r.Written, string.Join("; ", r.Refused));
                var back = EdbSave.Open(temp);
                Check(!File.ReadAllText(temp, System.Text.Encoding.Latin1).Contains("Lateral Bracing - Point", StringComparison.Ordinal), "still in the Comments and Log");
                foreach (var (table, rows) in one)
                    Check(back.LineAssigns.Single(a => Mark(a) == Mark(beams[0])).Tables?.GetValueOrDefault(table) is { } got && got.Count == rows.Count && got.Zip(rows).All(x => x.Second.All(f => x.First.GetValueOrDefault(f.Key) == f.Value)), table);
                foreach (var kind in new[] { "steel", "slab", "concrete" })
                    foreach (var (item, value) in DesignChoices.Read(m, kind).Where(x => x.Key.EndsWith("Combinations", StringComparison.Ordinal)))
                        Check(DesignChoices.Read(back, kind).GetValueOrDefault(item) == value, $"{kind} {item}: {value}, read {DesignChoices.Read(back, kind).GetValueOrDefault(item)}");
                Check(ProgramForms.Values(back, "Composite Beam Design Preferences - " + ProgramForms.Code(m, "composite")).First(v => v.Field.Key == "StudPos").Value.StartsWith("Weak", StringComparison.Ordinal)
                    && ProgramForms.Values(back, "Concrete Slab Design Preferences - " + ProgramForms.Code(m, "slab")).First(v => v.Field.Key == "IncreaseFlexRebar").Value == "Yes", "the settings");
                // ETABS shows a combination as picked only with the mark beside its number (TW1, 2026-12-31).
                foreach (var c in ProgramModel.Open(temp).Section(6).Items![5].Items!.Where(c => c.Class == "Combo" && c.Format != 8))
                    for (var k = 0; k < 9; k++) Check(c.Items![16 + k].Number > 0 == c.Items[7 + k].Number > 0, $"{c.Items[0].Text}: the mark of design {k}");
            }
            finally { File.Delete(temp); }
        });

        yield return ("design choices: a pier section's drawn shape goes into the model with its material, comes back line for line, and goes with the section", () =>
        {
            var m = Small();
            Set(m, "pier_sections", "PS1", "C");
            var plain = DesignChoices.Read(m, "pier_sections")["PS1"];
            Check(plain == "C", "a section with no drawing: " + plain);
            var refused = false;
            try { Set(m, "pier_sections", "PS1", "C\nTYPE \"I\" NUMSHAPES 1"); } catch (ArgumentException) { refused = true; }
            Check(refused && DesignChoices.Read(m, "pier_sections")["PS1"] == "C", "a drawing that is no pier's is refused and leaves the section");
            Set(m, "pier_sections", "PS1", "");
            Check(!DesignChoices.Read(m, "pier_sections").ContainsKey("PS1"), "deleted");
        });

        yield return ("design choices: the forms of the 2026-12-31 pictures are in the page with ETABS's own words", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var words in new[] { "Overwrite Shear Lambdas to One for Mats and Footings?", "Minimum Cover for Slabs", "Punch check results are available. Results for selected points will be deleted. Do you want to continue?",
                "detailing results are not available.", "\"Metric (ISO)\", \"ANSI Engineering\", \"ANSI Architectural\"", "Show Area Loads", "Wind Press Coefficient Contours", "CSI Calculator", "Angles Used in Trig Functions", "Punching Shear Specified Perimeter" })
                Check(html.Contains(words, StringComparison.Ordinal), "the page lacks " + words);
            // A button whose third part is true leaves its form open: the question's Yes and the calculator's OK close it.
            Check(html.Contains("draw(); go(); }], [\"No\"]]", StringComparison.Ordinal), "the punching question closes on Yes");
        });

        yield return ("design choices: ETABS's own saves say the same combinations, procedures and pier sections in their .EDB as in the .e2k beside it", () =>
        {
            var (count, wrong) = (0, new List<string>());
            foreach (var edb in new[] { "PREFS", "PREFS2" }.SelectMany(s => Directory.GetFiles(Path.Combine(saves, s), "*.EDB", SearchOption.AllDirectories)))
            {
                var e2k = Path.ChangeExtension(edb, ".e2k");
                if (!File.Exists(e2k)) continue;
                var (theirs, ours) = (Said(File.ReadLines(e2k)), Said(E2kWriter.Write(EdbSave.Open(edb)).Split('\n')));
                count += theirs.Count;
                wrong.AddRange(theirs.Except(ours).Take(3).Select(x => $"{Path.GetFileName(edb)} lacks {x}").Concat(ours.Except(theirs).Take(3).Select(x => $"{Path.GetFileName(edb)} has {x}")));
            }
            Console.WriteLine($"    {count} lines the same");
            Check(count > 80 && wrong.Count == 0, $"{wrong.Count} of {count}: {string.Join(" | ", wrong.Take(12))}");
        });

        yield return ("design choices: the concrete shell preferences are ETABS's own text, change in its .EDB and go back; an area's overwrites go with the file", () =>
        {
            const string table = "Concrete Shell Preferences - Eurocode 2-2004", overwrites = "Concrete Shell Overwrites - Eurocode 2-2004";
            var count = 0;
            foreach (var e2k in Directory.GetFiles(Path.Combine(saves, "PREFS"), "*.e2k", SearchOption.AllDirectories))
            {
                var edb = Path.ChangeExtension(e2k, ".EDB");
                if (!File.Exists(edb)) continue;
                var (theirs, ours) = (ShellWords(File.ReadLines(e2k)), ShellWords(E2kWriter.Write(EdbSave.Open(edb)).Split('\n')));
                Check(theirs.Count == 14 && theirs.Count == ours.Count && theirs.All(w => ours[w.Key] == w.Value), Path.GetFileName(e2k) + ": " + string.Join(" ", ours));
                count += theirs.Count;
            }
            Console.WriteLine($"    {count} words the same");
            Check(count > 100, "too few saves");
            var source = Path.Combine(saves, "PREFS", "PR00", "PR00.EDB");
            var temp = Path.Combine(Path.GetTempPath(), "cpm-shell-" + Guid.NewGuid().ToString("N"));
            try
            {
                var m = EdbSave.Open(source);
                var was = ProgramForms.Values(m, table).ToDictionary(v => v.Field.Key, v => v.Value);
                Check(was["GammaC"] == "1.5" && was["GammaS"] == "1.15" && was["Country"] == "CEN Default" && was["RelClass"] == "Class 2" && was["CombEqn"] == "Eq. 6.10" && was["RebarMaterial"] == "A615Gr60" && was["CShrDes"] == "Yes", string.Join(" ", was));
                var want = new Dictionary<string, string> { ["MultiMethod"] = "Last Step", ["RebarMaterial"] = "A992Fy50", ["Country"] = "Norway", ["RelClass"] = "Class 3", ["CombEqn"] = "Max of Eq. 6.10a/6.10b", ["GammaC"] = "1.45", ["GammaS"] = "1.1", ["AlphaCC"] = "0.85",
                    ["AlphaCT"] = "0.9", ["CrackCond"] = "Cracked", ["ShrDesMet"] = "Method 2", ["CotTheta"] = "1.5", ["AddTenForce"] = "No", ["CShrDes"] = "No" };
                ProgramForms.Set(m, table, want);
                var shell = m.AreaAssigns[0];
                AssignTables.Set(shell, new Dictionary<string, List<Dictionary<string, string>>> { [overwrites] = [new() { ["LongBarLayer"] = "Two", ["CoverTop1"] = "0.05" }] });
                var combo = m.Combos.FirstOrDefault()?.Name ?? "";
                if (combo.Length == 0) { m.Combos.Add(new() { Name = combo = "CPM-U1", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"Dead\"", "SF", "1"]] }); }
                Set(m, "slab", "Service Normal Combinations", combo); Set(m, "concrete", "Crack Width Combinations", combo);
                var r = EdbSave.Save(source, m, temp + ".EDB");
                Check(r.Written, string.Join("; ", r.Refused.Take(6)));
                var back = EdbSave.Open(temp + ".EDB");
                DesignKept.Read(back, temp + ".EDB");
                var got = ProgramForms.Values(back, table).ToDictionary(v => v.Field.Key, v => v.Value);
                Check(want.All(w => got[w.Key] == w.Value), "read back: " + string.Join(" ", got.Where(g => want[g.Key] != g.Value)));
                var area = back.AreaAssigns.Find(a => a.Label == shell.Label && a.Story == shell.Story)!;
                Check(area.Tables?.GetValueOrDefault(overwrites) is [{ } row] && row["CoverTop1"] == "0.05" && row["LongBarLayer"] == "2", "the area's overwrites");
                Check(!DesignKept.Rows(back).Exists(x => x.Kind == "Area" || x.Table == table), "the Run's rows: only what the file has no place for");
                Check(ProgramForms.PreferenceExtras(back, "slab").GetValueOrDefault("Service Normal Combinations") == combo && ProgramForms.PreferenceExtras(back, "concrete").GetValueOrDefault("Crack Width Combinations") == combo && !DesignKept.Rows(back).Exists(x => x.Kind == "Combo"), "the service combinations, in the .EDB itself since 2026-12-31");
                Set(back, "slab", "Service Normal Combinations", ""); Set(back, "concrete", "Crack Width Combinations", "");
                AssignTables.Set(area, new Dictionary<string, List<Dictionary<string, string>>> { [overwrites] = [] });
                ProgramForms.Set(back, table, was);
                var again = EdbSave.Save(temp + ".EDB", back, temp + "b.EDB");
                Check(again.Written, "back: " + string.Join("; ", again.Refused.Take(6)));
                Check(Flat(ProgramModel.Open(ProgramFile.Read(source)).Section(8)).SequenceEqual(Flat(ProgramModel.Open(ProgramFile.Read(temp + "b.EDB")).Section(8))), "section 8 is not as it was");
            }
            finally { File.Delete(temp + ".EDB"); File.Delete(temp + "b.EDB"); }
        });

        yield return ("design choices: a material deleted before one a pier section or the design preferences name leaves them on their own; one they name is not deleted", () =>
        {
            string[] Named(ProgramModel m)
            {
                var materials = m.Section(2).Field("Materials")!.Items!.Select(x => x.Field("Name")!.Text).ToList();
                return [.. m.Section(2).Field("PierSections")!.Items!.Select(p => materials[(int)p.Items![3].Number - 1]),
                    .. m.Section(8).All("WallPreferences").Where(w => w.Class == "WallPreferences").Take(1).SelectMany(w => new[] { w.Items![2], w.Items[3] }).Concat(m.Section(8).All("S_ConcreteShellPreferences").Where(w => w.Class == "S_ConcreteShellPreferences").Select(w => w.Items![1])).Select(v => v.Number > 0 ? materials[(int)v.Number - 1] : "")];
            }
            var bytes = File.ReadAllBytes(Path.Combine(saves, "PREFS2", "OW03", "OW03.EDB"));
            var names = ProgramModel.Open(ProgramFile.Read(bytes)).Section(2).Field("Materials")!.Items!.Select(x => x.Field("Name")!.Text!).ToList();
            var concrete = EdbSave.Open(Path.Combine(saves, "PREFS2", "OW03", "OW03.EDB")).Materials.Last(x => x.Type == "Concrete").Name;
            var (deleted, refused) = (0, new List<string>());
            foreach (var name in names)
            {
                var m = ProgramModel.Open(ProgramFile.Read(bytes));
                var e = new EdbEdits(m);
                e.AddPierSection("CPM-PS", concrete);
                var before = Named(m);
                try { e.DeleteMaterial(name); } catch (Exception ex) when (ex is not NullReferenceException) { refused.Add(ex.Message); continue; }
                deleted++;
                Check(!before[..^1].Contains(name) && (before[^1] == name ? Named(m)[..^1] : Named(m)).SequenceEqual(before[^1] == name ? before[..^1] : before), $"{name} deleted: {string.Join(",", before)} are {string.Join(",", Named(m))}");
            }
            Console.WriteLine($"    {deleted} of {names.Count} deleted");
            Check(deleted > 0 && refused.Count > 0, $"{deleted}: " + string.Join(" | ", refused));
        });

        yield return ("design choices: each one set in ETABS's .EDB is read back, and put back leaves the file's own", () =>
        {
            foreach (var name in new[] { "OW00", "OW03", "OW10" })
            {
                var source = Path.Combine(saves, "PREFS2", name, name + ".EDB");
                var temp = Path.Combine(Path.GetTempPath(), "cpm-choices-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var m = EdbSave.Open(source);
                    var own = Said(E2kWriter.Write(m).Split('\n'));
                    string combo = m.Combos.FirstOrDefault()?.Name ?? "", concrete = m.Materials.First(x => x.Type == "Concrete").Name;
                    var was = DesignChoices.Combinations.Where(k => k.Kind != "connection").ToDictionary(k => k.Kind, k => ProgramForms.PreferenceExtras(m, k.Kind));
                    foreach (var kind in combo.Length == 0 ? [] : was.Keys.ToList()) { Set(m, kind, "Deflection Combinations", kind == "slab" ? "" : combo); if (kind == "slab") Set(m, kind, "Design Combinations", combo); }
                    var frames = m.LineAssigns.Where(a => m.FrameSections.Find(s => s.Name == a.Section)?.Material is { } mat && m.Materials.Exists(x => x.Name == mat && x.Type == "Steel")).Take(5).ToList();
                    var procedures = DesignChoices.Procedures.Where(p => p.Number != 2).Select(p => p.Name).ToList();
                    var had = frames.ToDictionary(DesignChoices.FrameName, a => ProgramForms.PreferenceExtras(m, "procedure").GetValueOrDefault(DesignChoices.FrameName(a)) ?? "");
                    for (var i = 0; i < frames.Count; i++) Set(m, "procedure", DesignChoices.FrameName(frames[i]), procedures[i]);
                    Set(m, "pier_sections", "CPM-PS1", concrete); Set(m, "pier_sections", "CPM-PS2", concrete);
                    if (frames.Count > 0) AssignTables.Set(frames[0], new Dictionary<string, List<Dictionary<string, string>>> { ["Steel Frame Lateral Bracing - Uniform"] = [new() { ["Type"] = "Top", ["DistType"] = "RelDist", ["RelDistS"] = "0.1", ["RelDistE"] = "0.4" }, new() { ["Type"] = "Bottom", ["DistType"] = "RelDist", ["RelDistS"] = "0.5", ["RelDistE"] = "1" }] });
                    var wanted = Said(E2kWriter.Write(m).Split('\n'));
                    var r = EdbSave.Save(source, m, temp + ".EDB");
                    Check(r.Written, name + ": " + string.Join("; ", r.Refused.Take(6)));
                    var back = EdbSave.Open(temp + ".EDB");
                    DesignKept.Read(back, temp + ".EDB");
                    var braced = frames.Count == 0 ? null : back.LineAssigns.Find(a => DesignChoices.FrameName(a) == DesignChoices.FrameName(frames[0]))!;
                    Check(braced is null || braced.Tables?.GetValueOrDefault("Steel Frame Lateral Bracing - Uniform") is [_, { } second] && second["RelDistE"] == "1", name + ": the bracing");
                    if (braced is not null) AssignTables.Set(braced, new Dictionary<string, List<Dictionary<string, string>>> { ["Steel Frame Lateral Bracing - Uniform"] = [] });
                    var got = Said(E2kWriter.Write(back).Split('\n'));
                    Check(got.SetEquals(wanted) && wanted.Count > own.Count, $"{name}: {string.Join(" | ", wanted.Except(got).Concat(got.Except(wanted)).Take(6))}");
                    foreach (var (kind, items) in was)
                        foreach (var item in new[] { "Deflection Combinations", "Design Combinations" }) Set(back, kind, item, items.GetValueOrDefault(item) ?? "");
                    foreach (var (frame, procedure) in had) Set(back, "procedure", frame, procedure);
                    Set(back, "pier_sections", "CPM-PS1", ""); Set(back, "pier_sections", "CPM-PS2", "");
                    var again = EdbSave.Save(temp + ".EDB", back, temp + "b.EDB");
                    Check(again.Written, name + " back: " + string.Join("; ", again.Refused.Take(6)));
                    var (a, b) = (ProgramModel.Open(ProgramFile.Read(source)), ProgramModel.Open(ProgramFile.Read(temp + "b.EDB")));
                    foreach (var section in new[] { 1, 2, 6 }) Check(Flat(a.Section(section)).SequenceEqual(Flat(b.Section(section))), $"{name}: section {section} is not as it was");
                    Check(Said(E2kWriter.Write(EdbSave.Open(temp + "b.EDB")).Split('\n')).SetEquals(own), name + ": not as it was");
                }
                finally { File.Delete(temp + ".EDB"); File.Delete(temp + "b.EDB"); }
            }
        });
    }

    static Dictionary<string, string> ShellWords(IEnumerable<string> lines)
    {
        var words = new Dictionary<string, string>();
        foreach (var t in lines.Select(E2kText.Tokenize).Where(t => t.Count > 2 && t[0] == "CONCRETESHELLPREFERENCE"))
            for (var i = 1; i + 1 < t.Count; i += 2) words[t[i]] = E2kText.Unquote(t[i + 1]);
        return words;
    }

    static IEnumerable<string> Flat(Value v)
    {
        yield return $"{v.Kind} {v.Class} {v.Number} {v.Double} {v.Text}";
        foreach (var x in v.Items ?? []) foreach (var y in Flat(x)) yield return y;
    }
}
