using CsiProMax.E2k;
using CsiProMax.Lateral;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The every-button test's last ETABS refusals on Ahmed's run copy (2026-12-05): code loads on patterns
/// (set_lateral_load), P-Delta, the mass source and a frame temperature in a new pattern, each saved straight into the
/// .EDB and read back. Needs the big-test folder (CPM_BIG_TEST), which is not in the public repo.
/// </summary>
static class EdbSaveLateralTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");

        (StructuralModel Back, EdbSave.Result Result, string File) Written(string name, Action<StructuralModel> change, string? from = null)
        {
            var model = EdbSave.Open(from ?? copy);
            change(model);
            var output = Path.Combine(Path.GetTempPath(), "cpm-lateral-" + name + ".EDB");
            var r = EdbSave.Save(from ?? copy, model, output);
            Check(r.Written, name + " not written: " + string.Join(" | ", r.Refused));
            if (Environment.GetEnvironmentVariable("CPM_LATERAL_KEEP") is { Length: > 0 } keep) File.Copy(output, Path.Combine(keep, name + ".EDB"), overwrite: true);
            return (EdbSave.Open(output), r, output);
        }
        static string Auto(StructuralModel m, string pattern) =>
            string.Join(" / ", m.UnparsedLines.Values.SelectMany(l => l).Where(l => l.Contains('"' + pattern + '"') && (l.TrimStart().StartsWith("SEISMIC") || l.TrimStart().StartsWith("WIND")))
                .Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")));

        yield return ("edb save lateral: P-Delta non-iterative from the mass, then iterative with the Engine's factors", () =>
        {
            var (back, _, file) = Written("pdelta-noniter", m => AnalysisDefs.SetPDelta(m, "non-iterative", []));
            Check(AnalysisDefs.PDelta(back).Method == "non-iterative", "non-iterative: " + AnalysisDefs.PDelta(back).Method);
            var (again, _, _) = Written("pdelta-iter", m => AnalysisDefs.SetPDelta(m, "iterative", [("Dead", 1), ("Live", 0.25)], 5, 0.002), file);
            var pd = AnalysisDefs.PDelta(again);
            Check(pd.Method == "iterative" && pd.Tolerance == 0.002 && pd.Loads.Count == 2 && pd.Loads.Contains(("Live", 0.25)), "iterative: " + string.Join(",", pd.Loads));
        });

        yield return ("edb save lateral: the mass source as the Engine sets it, elements and a quarter of Live", () =>
        {
            var (back, _, _) = Written("mass", m => (MassSource.Of(m) with { Elements = true, Loads = [("Live", 0.25)] }).WriteTo(m));
            var ms = MassSource.Of(back);
            Check(ms.Elements && ms.Loads.Count == 1 && ms.Loads[0] == ("Live", 0.25), $"mass source: {ms}");
        });

        yield return ("edb save lateral: a frame temperature in a new temperature pattern, in ETABS's own word T", () =>
        {
            var (back, _, _) = Written("temperature", m =>
            {
                m.AddLoadPattern("CPM-TEMP", "Temperature", 0);
                var beam = m.LineAssigns.First(a => m.Line(a.Label)?.Kind == LineKind.Beam);
                m.LineLoads.Add(new LineLoad { Object = beam.Label, Story = beam.Story, Tokens = AnalysisDefs.LoadTokens("frame_temperature", "CPM-TEMP", new Dictionary<string, double> { ["temperature"] = 20 }, "") });
            });
            Check(back.LineLoads.Any(l => l.Pattern == "CPM-TEMP" && E2kText.Value(l.Tokens, "T") == "20"), "the temperature did not read back");
        });

        yield return ("edb save lateral: code loads on new patterns as ETABS's own automatic loads, then taken off", () =>
        {
            var (back, r, file) = Written("seismic", m =>
            {
                m.AddLoadPattern("CPM-UC", "Seismic", 0).Auto = new LateralDef { Kind = LateralCodes.Seismic, Code = "User Coefficient", Values = new() { ["Dir"] = "Y+Ecc", ["C"] = "0.12", ["K"] = "1.5" } };
                m.AddLoadPattern("CPM-EQ", "Seismic", 0).Auto = new LateralDef { Kind = LateralCodes.Seismic, Code = "ASCE 7-16" };
                LateralLoads.Refresh(m);
            });
            Check(Auto(back, "CPM-UC").Contains("\"User Coefficient\"") && Auto(back, "CPM-UC").Contains("SHEARCOEFF 0.12") && Auto(back, "CPM-UC").Contains("HEIGHTEXPONENT 1.5") && Auto(back, "CPM-UC").Contains("\"Y+ECC\""), Auto(back, "CPM-UC"));
            Check(Auto(back, "CPM-EQ").Contains("\"ASCE 7-16\"") && Auto(back, "CPM-EQ").Contains("PERIODTYPE \"APPROXIMATE\" CTTYPE 1") && Auto(back, "CPM-EQ").Contains("SITECLASS \"D\""),
                "CPM-EQ: " + Auto(back, "CPM-EQ") + string.Join(" | ", r.Edits.Where(e => e.Contains("CPM-EQ"))));
            Check(!back.PointLoads.Any(l => l.Pattern is "CPM-UC" or "CPM-EQ"), "the Engine's story forces were written");
            // The same model saved again: nothing to write.
            var model = EdbSave.Open(file);
            Check(EdbSave.Save(file, model, file + ".again") is { Written: false, Refused.Count: 0 }, "a second save wrote something");
            // set_lateral_load None: the last one is taken off.
            var (off, _, _) = Written("seismic-off", m => EtabsLoadTables.ClearCode(m, "CPM-EQ"), file);
            Check(Auto(off, "CPM-EQ").Length == 0 && Auto(off, "CPM-UC").Length > 0, "taking off: " + Auto(off, "CPM-EQ"));
        });

        yield return ("edb save lateral: every Engine seismic code ETABS lists, as that code's own record", () =>
        {
            var codes = new (string Engine, string Etabs, Dictionary<string, string> Values)[]
            {
                ("ASCE 7-10", "ASCE 7-10", new() { ["System"] = "Steel moment frame" }), ("ASCE 7-05", "ASCE 7-05", new() { ["Period"] = "User", ["UserT"] = "1.2" }),
                ("ASCE 7-22", "ASCE 7-22", new() { ["SDS"] = "1", ["SD1"] = "0.6" }), ("KBC 2016", "KBC 2016", new() { ["SiteClass"] = "C" }),
                ("UBC 97", "UBC 97", new()), ("Eurocode 8 2004", "EUROCODE8 2004", new() { ["Ground"] = "B" }), ("IS 1893:2016", "IS 1893:2016", new()),
                ("IS 1893:2002", "IS1893 2002", new()), ("NBCC 2005", "NBCC 2005", new()), ("NBCC 2010", "NBCC 2010", new()), ("NBCC 2015", "NBCC 2015", new()), ("NBCC 2020", "NBCC 2020", new()),
            };
            var (back, r, file) = Written("seismic-codes", m =>
            {
                for (var i = 0; i < codes.Length; i++)
                    m.AddLoadPattern("CPM-S" + i, "Seismic", 0).Auto = new LateralDef { Kind = LateralCodes.Seismic, Code = codes[i].Engine, Values = codes[i].Values };
                LateralLoads.Refresh(m);
            });
            for (var i = 0; i < codes.Length; i++) Check(Auto(back, "CPM-S" + i).Contains($"\"{codes[i].Etabs}\""), codes[i].Engine + ": " + Auto(back, "CPM-S" + i));
            Check(Auto(back, "CPM-S0").Contains("CTTYPE 0") && Auto(back, "CPM-S1").Contains("USERT 1.2") && Auto(back, "CPM-S4").Contains("CT 0.0299"), Auto(back, "CPM-S0") + " / " + Auto(back, "CPM-S1") + " / " + Auto(back, "CPM-S4"));
            Check(EdbSave.Save(file, EdbSave.Open(file), file + ".again") is { Written: false, Refused.Count: 0 }, "a second save wrote something");
            // A code ETABS does not list is refused, not stood in for by another.
            var model = EdbSave.Open(copy);
            model.AddLoadPattern("CPM-IBC", "Seismic", 0).Auto = new LateralDef { Kind = LateralCodes.Seismic, Code = "IBC 2018" };
            LateralLoads.Refresh(model);
            Check(EdbSave.Save(copy, model, Path.Combine(Path.GetTempPath(), "cpm-lateral-ibc.EDB")) is { Written: false } ibc && ibc.Refused.Any(x => x.Contains("IBC 2018")), "IBC 2018 was not refused");
        });

        yield return ("edb save lateral: ETABS's other 14 seismic and 20 wind codes, each as ETABS's own record (L03, L04)", () =>
        {
            var codes = LateralCodes.All.Where(c => c.Family == LateralCodes.ProgramFamily).ToList();
            Check(codes.Count(c => c.Kind == LateralCodes.Seismic) == 16 && codes.Count(c => c.Kind == LateralCodes.Wind) == 20, "the program codes: " + codes.Count);
            // A changed input in some: a user period, an option and a number, as an engineer gives them.
            var values = new Dictionary<string, Dictionary<string, string>>
            {
                ["Seismic|NZS 1170 2004"] = new() { ["PERIODTYPE"] = "USER", ["USERT"] = "0.9", ["SITECLASS"] = "d", ["Z"] = "0.30" },
                ["Seismic|TSC-2018"] = new() { ["SITECLASS"] = "ZC", ["CTTYPE"] = "2" },
                ["Wind|AS/NZS 1170.2:2021"] = new() { ["TERRAIN"] = "TC3", ["VR"] = "45", ["Angle"] = "90" },
            };
            var (back, _, file) = Written("program-codes", m =>
            {
                for (var i = 0; i < codes.Count; i++)
                    m.AddLoadPattern("CPM-P" + i, codes[i].Kind == LateralCodes.Wind ? "Wind" : "Seismic", 0).Auto =
                        new LateralDef { Kind = codes[i].Kind, Code = codes[i].Name, Values = values.GetValueOrDefault(codes[i].Kind + "|" + codes[i].Name) ?? new() };
                LateralLoads.Refresh(m);
            });
            for (var i = 0; i < codes.Count; i++)
            {
                var line = Auto(back, "CPM-P" + i);
                var tail = LateralCodes.ProgramWords(codes[i]).Split('|')[^1].Trim();
                var changed = values.ContainsKey(codes[i].Kind + "|" + codes[i].Name);
                Check(line.Contains($"\"{codes[i].Name}\"") && (changed || line.Contains(System.Text.RegularExpressions.Regex.Replace(tail, @"\s+", " "))), codes[i].Name + ": " + line);
            }
            var nzs = Auto(back, "CPM-P" + codes.FindIndex(c => c.Name == "NZS 1170 2004"));
            Check(nzs.Contains("PERIODTYPE \"USER\" USERT 0.9 SITECLASS D Z 0.3"), nzs);
            var tsc = Auto(back, "CPM-P" + codes.FindIndex(c => c.Name == "TSC-2018"));
            Check(tsc.Contains("CTTYPE 2") && tsc.Contains("SITECLASS \"ZC\""), tsc);
            var asnzs = Auto(back, "CPM-P" + codes.FindIndex(c => c.Name == "AS/NZS 1170.2:2021" && c.Kind == LateralCodes.Wind));
            Check(asnzs.Contains("VR 45 TERRAIN \"TC3\""), asnzs);
            Check(EdbSave.Save(file, EdbSave.Open(file), file + ".again") is { Written: false, Refused.Count: 0 }, "a second save wrote something");
        });

        // The every-button test's last lateral refusals (0.4.112, 2026-12-06): Italian NTC as ETABS's own words, User Loads
        // set before any force, the form's auto seismic rows for a pattern that is not there, then patterns deleted with
        // their code loads on.
        yield return ("edb save lateral: NTC, empty user loads, rows for a missing pattern, then patterns deleted with their codes", () =>
        {
            var (back, _, file) = Written("last-lateral", m =>
            {
                m.AddLoadPattern("CPM-EQ", "Seismic", 0).Auto = new LateralDef { Kind = LateralCodes.Seismic, Code = "TSC-2018" };
                m.AddLoadPattern("CPM-WIND", "Wind", 0).Auto = new LateralDef { Kind = LateralCodes.Wind, Code = "Turkish TS 498-97" };
                m.AddLoadPattern("CPM-NTC", "Seismic", 0).Auto = new LateralDef { Kind = LateralCodes.Seismic, Code = "Italian NTC 2018" };
                m.AddLoadPattern("CPM-UL", "Seismic", 0).Auto = new LateralDef { Kind = LateralCodes.Seismic, Code = "User Loads" };
                m.AddLoadPattern("CPM-ULW", "Wind", 0).Auto = new LateralDef { Kind = LateralCodes.Wind, Code = "User Loads" };
                var (top, bottom) = (m.Stories[^1].Name, m.Stories[0].Name);
                var form = CsiProMax.Assistant.Etabs.EtabsFormRoundTrip.Forms(top, bottom).First(f => f.Table.EndsWith("ASCE 7-22"));
                m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
                m.DefinitionTables[form.Table] = form.Rows.Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal) { ["Name"] = form.Name }).ToList();
                LateralLoads.Refresh(m);
            });
            Check(Auto(back, "CPM-NTC").Contains("\"Italian NTC 2018\"") && Auto(back, "CPM-NTC").Contains("PGA 0.1972"), Auto(back, "CPM-NTC"));
            Check(Auto(back, "CPM-UL").Contains("USERLOAD") && Auto(back, "CPM-ULW").Contains("USERLOAD"), Auto(back, "CPM-UL") + " / " + Auto(back, "CPM-ULW"));
            Check(back.LoadPatterns.Exists(p => p.Name == "CPM-EQ22") && Auto(back, "CPM-EQ22").Contains("\"ASCE 7-22\""), "CPM-EQ22: " + Auto(back, "CPM-EQ22"));
            var model = EdbSave.Open(file);
            foreach (var name in new[] { "CPM-EQ", "CPM-WIND" })
            {
                model.LoadPatterns.RemoveAll(p => p.Name == name);
                model.LoadCases.RemoveAll(c => c.Name == name);
                EtabsLoadTables.Drop(model, "pattern", name); EtabsLoadTables.Drop(model, "case", name);
                EtabsLoadTables.ClearCode(model, name);
            }
            var gone = EdbSave.Save(file, model, file + ".deleted");
            Check(gone.Written, "deleting patterns with codes: " + string.Join(" | ", gone.Refused));
            var after = EdbSave.Open(file + ".deleted");
            Check(!after.LoadPatterns.Exists(p => p.Name is "CPM-EQ" or "CPM-WIND") && Auto(after, "CPM-EQ").Length == 0 && Auto(after, "CPM-WIND").Length == 0, "the codes are still there");
        });

        // The every-button recount on PR 599 (2026-12-06): a wind code on a pattern that held User Loads (its record has no
        // exposure set), and a code load the Engine holds only as text lines (after edit_model_text) changed from the file's.
        yield return ("edb save lateral: a wind code after User Loads, and a code load changed as text lines", () =>
        {
            var (_, _, file) = Written("text-lines", m =>
            {
                m.AddLoadPattern("CPM-EQ", "Seismic", 0).Auto = new LateralDef { Kind = LateralCodes.Seismic, Code = "TSC-2007" };
                m.AddLoadPattern("CPM-WIND", "Wind", 0).Auto = new LateralDef { Kind = LateralCodes.Wind, Code = "User Loads" };
                LateralLoads.Refresh(m);
            });
            var (back, _, _) = Written("text-lines-2", m =>
            {
                m.LoadPatterns.Find(p => p.Name == "CPM-WIND")!.Auto = new LateralDef { Kind = LateralCodes.Wind, Code = "Turkish TS 498-97", Values = new() { ["Angle"] = "90" } };
                EtabsLoadTables.ClearCode(m, "CPM-WIND");
                foreach (var list in m.UnparsedLines.Values)
                    for (var i = 0; i < list.Count; i++)
                        if (list[i].Contains("\"CPM-EQ\"")) list[i] = list[i].Replace("R  8", "R  6");
                LateralLoads.Refresh(m);
            }, file);
            Check(Auto(back, "CPM-WIND").Contains("Turkish TS 498-97") && Auto(back, "CPM-WIND").Contains("ANGLE 90"), Auto(back, "CPM-WIND"));
            Check(Auto(back, "CPM-EQ").Contains("TSC-2007") && Auto(back, "CPM-EQ").Contains("R 6"), Auto(back, "CPM-EQ"));
        });

        // set_live_load_reduction on a model read from the .EDB: its RLLF line is replaced, not doubled (0.4.112).
        yield return ("edb save lateral: the live load reduction line set again as the file has it writes nothing", () =>
        {
            var model = EdbSave.Open(copy);
            model.Controls.Add("  RLLF  METHOD \"ASCE7-10\"  USEDEFAULTMIN \"YES\"  ");
            model.UnparsedLines["CONTROLS"].RemoveAll(l => l.TrimStart().StartsWith("RLLF", StringComparison.Ordinal));
            Check(EdbSave.Save(copy, model, Path.Combine(Path.GetTempPath(), "cpm-lateral-rllf.EDB")) is { Written: false, Refused.Count: 0 } r, "refused or written");
        });

        yield return ("edb save lateral: User Loads, seismic and wind, as ETABS's own save (L05)", () =>
        {
            var l05 = Path.Combine(folder, "etabs-saves", "run-copy", "L05-user-loads.EDB");
            static List<string> UserLines(string text) => text.Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " "))
                .Where(l => l.StartsWith("SEISMIC \"SU\"") || l.StartsWith("WIND \"WU\"")).ToList();
            var etabs = UserLines(EdbModel.E2k(ProgramFile.Read(l05)));
            Check(etabs.Count == 6 && etabs.Contains("WIND \"WU\" \"USERLOAD\" SET \"1\" \"LVL 04-TOC\" \"D-L4-01\" FX 200 FY 50 MZ 10 XLOC 0 YLOC 0"), "ETABS's save reads as " + string.Join(" | ", etabs));
            var model = ProgramModel.Open(copy);
            var e = new EdbEdits(model);
            e.AddLoadPattern("SU", 5);
            e.AddLoadPattern("WU", 6);
            e.SetUserLoads("SU", etabs.Where(l => l.StartsWith("SEISMIC")).Select(l => (IReadOnlyList<string>)E2kText.Tokenize(l)).ToList());
            e.SetUserLoads("WU", etabs.Where(l => l.StartsWith("WIND")).Select(l => (IReadOnlyList<string>)E2kText.Tokenize(l)).ToList());
            var ours = UserLines(EdbModel.E2k(ProgramFile.Read(model.Write())));
            Check(ours.SequenceEqual(etabs), string.Join(" | ", ours));
        });

        yield return ("edb save lateral: seismic User Loads at a point of their own, and with no row left, as ETABS keeps them (U24b, U25b)", () =>
        {
            var model = ProgramModel.Open(copy);
            var e = new EdbEdits(model);
            e.AddLoadPattern("SP", 5);
            var m = EdbSave.Open(copy);
            string[] lines = ["SEISMIC \"SP\" \"User Loads\"", $"SEISMIC \"SP\" USERLOAD SET 1 \"{m.Stories[^1].Name}\" \"{m.Diaphragms[0].Name}\" FX 200 FY 50 MZ 10 XLOC 3 YLOC 4"];
            List<string> Now(IEnumerable<string> give)
            {
                e.SetUserLoads("SP", give.Select(l => (IReadOnlyList<string>)E2kText.Tokenize(l)).ToList());
                return EdbModel.E2k(ProgramFile.Read(model.Write())).Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")).Where(l => l.StartsWith("SEISMIC \"SP\"")).ToList();
            }
            var at = Now(lines);
            Check(at.SequenceEqual(lines), string.Join(" | ", at));
            var none = Now(lines.Take(1));
            Check(none.SequenceEqual(lines.Take(1)), string.Join(" | ", none));
        });

        yield return ("edb save lateral: the Engine's user loads on a story of two diaphragms, one row each", () =>
        {
            var (back, r, _) = Written("user-loads-diaphragms", m =>
            {
                m.AddLoadPattern("CPM-UL", "Seismic", 0).Auto = new LateralDef { Kind = LateralCodes.Seismic, Code = "User Loads", Values = new() { ["Loads"] = "ROOF-TOC 100 0 0" } };
                LateralLoads.Refresh(m);
            });
            var rows = back.UnparsedLines.Values.SelectMany(l => l).Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " "))
                .Where(l => l.StartsWith("SEISMIC \"CPM-UL\" USERLOAD")).ToList();
            Check(rows.Count == 2 && rows.All(x => x.Contains("\"ROOF-TOC\"")) && rows.Any(x => x.Contains("\"D-RF-01\"")) && rows.Any(x => x.Contains("\"D-RF-02\"")), string.Join(" | ", rows) + string.Join(" | ", r.Edits.Where(e => e.Contains("CPM-UL"))));
            var fx = rows.Sum(x => double.Parse(System.Text.RegularExpressions.Regex.Match(x, @"FX (\S+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            Check(Math.Abs(fx - 100) < 1e-6, "the rows add up to " + fx);
        });

        yield return ("edb save lateral: wind codes ETABS has, as its own automatic wind loads at the Engine's angle", () =>
        {
            var codes = new[] { "ASCE 7-22", "ASCE 7-16", "ASCE 7-10", "ASCE 7-05", "Eurocode 1 2005", "IS 875:2015", "IS 875:1987" };
            var (back, r, file) = Written("wind", m =>
            {
                for (var i = 0; i < codes.Length; i++)
                    m.AddLoadPattern("CPM-W" + i, "Wind", 0).Auto = new LateralDef { Kind = LateralCodes.Wind, Code = codes[i], Values = new() { ["Angle"] = i == 1 ? "90" : "0" } };
                LateralLoads.Refresh(m);
            });
            for (var i = 0; i < codes.Length; i++) Check(Auto(back, "CPM-W" + i).Length > 0, codes[i] + ": no WIND line");
            Check(Auto(back, "CPM-W1").Contains("SPEED 115") && Auto(back, "CPM-W1").Contains("EXPOSURE \"C\"") && Auto(back, "CPM-W1").Contains("CASE ALL"), Auto(back, "CPM-W1"));
            Check(back.UnparsedLines.Values.SelectMany(l => l).Any(l => l.Contains("\"CPM-W1\"") && l.Contains("WINDEXPOSURE") && System.Text.RegularExpressions.Regex.IsMatch(l, @"ANGLE\s+90")), "the angle of CPM-W1");
            Check(EdbSave.Save(file, EdbSave.Open(file), file + ".again") is { Written: false, Refused.Count: 0 }, "a second save wrote something");
        });
    
        // ETABS 23.2's own saves of the same changes (request 12, 2026-12-05): L08 notional and prestress patterns, L09 a
        // ground displacement at joint 12.
        var saves = Path.Combine(folder, "etabs-saves", "run-copy");
        static List<string> Lines(string file, string word) => EdbModel.E2k(ProgramFile.Read(file)).Split('\n')
            .Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")).Where(l => l.StartsWith(word) && l.Contains("CPM-") || word == "POINTLOAD" && l.Contains("GROUNDDISP")).ToList();

        yield return ("edb save lateral: notional, prestress-transfer and prestress-final patterns as ETABS's own save (L08)", () =>
        {
            var (_, _, file) = Written("patterns", m =>
            {
                m.AddLoadPattern("CPM-NOTX", "Notional", 0).Extra.AddRange(["NOTIONALLOAD", "\"Dead\"", "NOTIONALFACTOR", "0.002", "NOTIONALDIR", "\"X\""]);
                m.AddLoadPattern("CPM-PTT", "Prestress-Transfer", 0);
                m.AddLoadPattern("CPM-PTF", "Prestress-Final", 0);
            });
            var (ours, etabs) = (Lines(file, "LOADPATTERN"), Lines(Path.Combine(saves, "L08-patterns.EDB"), "LOADPATTERN"));
            Check(ours.SequenceEqual(etabs), string.Join(" | ", ours) + " against " + string.Join(" | ", etabs));
            Check(Lines(file, "LOADCASE").SequenceEqual(Lines(Path.Combine(saves, "L08-patterns.EDB"), "LOADCASE")), "the cases differ");
            Check(ours[0].Contains("NOTIONALLOAD \"Dead\" NOTIONALFACTOR 0.002 NOTIONALDIR \"X\""), ours[0]);
        });

        yield return ("edb save lateral: a joint ground displacement as ETABS's own save (L09)", () =>
        {
            var etabs = Lines(Path.Combine(saves, "L09-joint-disp.EDB"), "POINTLOAD");
            Check(etabs.SequenceEqual(["POINTLOAD \"12\" \"LVL 05-TOC\" TYPE \"GROUNDDISP\" LC \"Dead\" UX 0.01"]), "ETABS's save reads as " + string.Join(" | ", etabs));
            var (_, _, file) = Written("joint-disp", m => m.PointLoads.Add(new PointLoad { Object = "12", Story = "LVL 05-TOC", Tokens = ["TYPE", "\"GROUNDDISP\"", "LC", "\"Dead\"", "UX", "0.01"] }));
            Check(Lines(file, "POINTLOAD").SequenceEqual(etabs), string.Join(" | ", Lines(file, "POINTLOAD")));
            // Byte for byte but the GUID: the joint's record of ETABS's save and of ours.
            static string Joint(string f) => string.Join(",", ProgramModel.Open(f).Section(4).All("JointGroundDisplacementLoad").Select(r => string.Join(" ", r.Items!.Take(7).Select(v => v.Kind is RecordLayouts.Kind.List ? string.Join(";", v.Items!.Select(x => x.Double)) : v.Bytes.Length > 0 ? Convert.ToHexString(v.Bytes) : v.Number.ToString()))));
            Check(Joint(file) == Joint(Path.Combine(saves, "L09-joint-disp.EDB")), Joint(file) + " against " + Joint(Path.Combine(saves, "L09-joint-disp.EDB")));
        });
}
}
