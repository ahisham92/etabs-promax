using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>The design overwrites in an exported .e2k (Ahmed 2026-12-24): a model opened from ETABS's .EDB says them in the
/// words ETABS's own .e2k of the same model has, and what has no word is named.</summary>
static class DesignOverwriteTextTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    /// <summary>The words of a text's design overwrites: "STEELDATA B6 BASE FY" and its value.</summary>
    static Dictionary<string, string> Words(IEnumerable<string> lines)
    {
        var words = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
            if (E2kText.Tokenize(line) is { Count: > 4 } t && (t[0] is "STEELDATA" or "CONCRETEDATA" or "COMPOSITEDATA" or "COMPOSITECOLUMNDATA" or "COMPOSITECOLUMNLDATA" or "PIERDATA" or "SPANDRELDATA" or "SLABFEMDESIGNOVERWRITES"))
                for (var i = 3; i + 1 < t.Count; i += 2) words[$"{t[0]} {E2kText.Unquote(t[1])} {E2kText.Unquote(t[2])} {t[i]}"] = E2kText.Unquote(t[i + 1]);
        return words;
    }

    static bool Same(string a, string b) => E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) ? Math.Abs(x - y) <= 2e-5 * Math.Max(Math.Abs(x), 1e-6) : a == b;

    static StructuralModel Small()
    {
        var m = new StructuralModel { Target = "etabs" };
        m.Stories.AddRange([new() { Name = "Base" }, new() { Name = "Story1", Height = 3 }]);
        m.LineAssigns.Add(new() { Label = "B1", Story = "Story1", Section = "S" });
        m.LineAssigns[0].Tables = new() { ["Concrete Beam Overwrites - ACI 318-19"] = [new() { ["UniqueName"] = "1", ["FrameType"] = "Sway Ordinary", ["LLRF"] = "0.8", ["LMajor"] = "Program Determined" }] };
        return m;
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("e2k export: a frame's own overwrites go in ETABS's words, after its preferences, and the others of its line stay", () =>
        {
            var m = Small();
            m.Passthrough.Add(new() { Heading = "CONCRETE DESIGN PREFERENCES", After = "", Lines = ["  CONCRETEPREFERENCE  CODE \"ACI 318-19\""] });
            m.Passthrough.Add(new() { Heading = "CONCRETE DESIGN OVERWRITES", After = "CONCRETE DESIGN PREFERENCES", Lines = ["  CONCRETEDATA  \"B1\"  \"Story1\"  LLRF 0.5  KMAJOR 2", "  CONCRETEDATA  \"B2\"  \"Story1\"  LLRF 0.5"] });
            var left = new List<string>();
            var words = Words(E2kWriter.Write(m, null, left).Split('\n'));
            Check(left.Count == 0, string.Join(" | ", left));
            Check(words["CONCRETEDATA B1 Story1 LLRF"] == "0.8" && words["CONCRETEDATA B1 Story1 TYPE"] == "ORDINARY" && words["CONCRETEDATA B1 Story1 KMAJOR"] == "2" && words["CONCRETEDATA B2 Story1 LLRF"] == "0.5" && words.Count == 4, string.Join(" | ", words));
            Check(Words(E2kWriter.Write(m).Split('\n'))["CONCRETEDATA B1 Story1 LLRF"] == "0.5", "the Engine's own text changed");
        });

        yield return ("e2k export: the word that puts a code's other values at ETABS's defaults comes before them, as in ETABS's own text (2026-12-31)", () =>
        {
            var words = EdbModel.InEtabsOrder("COMPOSITEPREFERENCE", ["MIN%COMPOSITE", "REACTIONFACTOR", "COUNTRY", "OURS", "COMBOSFROM"]);
            Check(string.Join(" ", words) == "COUNTRY COMBOSFROM REACTIONFACTOR MIN%COMPOSITE OURS", string.Join(" ", words));
            Check(string.Join(" ", EdbModel.InEtabsOrder("STEELPREFERENCE", ["LLDEFLECTIONLIMIT", "FRAMETYPE"])) == "FRAMETYPE LLDEFLECTIONLIMIT", "the frame type of a steel code");
            Check(EdbModel.InEtabsOrder("NOTHING", ["B", "A"]) is ["B", "A"], "words of no known line stay as they are");
        });

        yield return ("e2k export: the two words ETABS writes and doesn't read back are written as the ones it reads (OW16 and OW39, 2027-01-01)", () =>
        {
            var m = Small();
            m.LineAssigns[0].Tables = new() { ["Composite Column Design Overwrites - AISC 360-16"] = [new() { ["UniqueName"] = "1", ["LLRF"] = "0.8", ["KLTB"] = "0.5", ["HSSWeld"] = "SAW" }],
                ["Steel Frame Design Overwrites - EN 1993-1-1-2005"] = [new() { ["UniqueName"] = "1", ["FrameType"] = "DCM CBF" }] };
            m.Passthrough.Add(new() { Heading = "STEEL DESIGN OVERWRITES", After = "", Lines = ["  STEELDATA  \"B2\"  \"Story1\"  FRAMETYPE \"DCMCBFF\""] });
            var left = new List<string>();
            var text = E2kWriter.Write(m, null, left);
            var words = Words(text.Split('\n'));
            Check(left.Count == 0 && words["COMPOSITECOLUMNDATA B1 Story1 KLTB"] == "0.5" && words["COMPOSITECOLUMNDATA B1 Story1 HSSWELDINGTYPE"] == "SAW" && words["COMPOSITECOLUMNDATA B1 Story1 LLRF"] == "0.8"
                && words["STEELDATA B1 Story1 FRAMETYPE"] == "DCMCBF" && words["STEELDATA B2 Story1 FRAMETYPE"] == "DCMCBF" && !text.Contains("COLUMNLDATA"), string.Join(" | ", left) + string.Join(" | ", words));
        });

        yield return ("e2k export: a Eurocode 3 column's two buckling curves are said in ETABS's own words (DS07 and DS17, 2026-12-31)", () =>
        {
            foreach (var code in new[] { "EN 1993-1-1-2005", "EN 1993-1-1-2022" })
            {
                var m = Small();
                m.LineAssigns[0].Tables = new() { ["Steel Frame Design Overwrites - " + code] = [new() { ["UniqueName"] = "1", ["BCurveYY"] = "a0", ["BCurveZZ"] = "b" }] };
                var left = new List<string>();
                var words = Words(E2kWriter.Write(m, null, left).Split('\n'));
                Check(left.Count == 0 && words["STEELDATA B1 Story1 COLUMNCURVEMAJOR"] == "A0" && words["STEELDATA B1 Story1 COLUMNCURVEMINOR"] == "B", string.Join(" | ", left) + string.Join(" | ", words));
            }
        });

        yield return ("e2k export: an overwrite ETABS's text has no known word for is named with its frame", () =>
        {
            var m = Small();
            m.LineAssigns[0].Tables!["Concrete Beam Overwrites - ACI 318-19"][0]["FrameType"] = "Sway Special";
            var left = new List<string>();
            var words = Words(E2kWriter.Write(m, null, left).Split('\n'));
            Check(left is [var said] && said.Contains("B1 at Story1") && said.Contains("FrameType Sway Special"), string.Join(" | ", left));
            Check(words.Count == 1 && words["CONCRETEDATA B1 Story1 LLRF"] == "0.8", string.Join(" | ", words));
        });

        yield return ("engine run: a design overwrite goes into ETABS with the rest of its frame's row, which ETABS gives by the group All alone (Run on the PC, 2026-12-31)", () =>
        {
            const string beams = "Composite Beam Design Overwrites - AISC 360-16";
            var m = Small();
            foreach (var shown in new[] { false, true })
            {
            m.LineAssigns[0].Tables = new() { [beams] = [new() { ["DeckLeftWidthCond"] = "User Defined", ["DeckWidthLeft"] = "900" }] };
            var link = System.Reflection.DispatchProxy.Create<ICsiLink, FrameStandInTests.StuckOn>();
            var stuck = (FrameStandInTests.StuckOn)(object)link;
            stuck.Table = "none"; stuck.Names = [new TableName(beams, beams, false)];
            var api = new OverwriteTable { DisplayAlone = shown };
            stuck.Api = api;
            var report = EtabsDesignAtRun.PutInto(link, m);
            Check(report.Count == 1 && !report[0].Contains("did not take"), string.Join(" | ", report));
            Check(string.Join(" ", api.Rows.Select(r => string.Join(",", r))) == "6,0,Program Determined,0 7,0.8,User Defined,900", string.Join(" ", api.Rows.Select(r => string.Join(",", r))));
            }
        });

        yield return ("engine run: the design values an .EDB has no place for go into the program as rows of its own tables, each checked as it is read back", () =>
        {
            const string beams = "Composite Beam Design Overwrites - AISC 360-16", piers = "Shear Wall Pier Design Overwrites - Chinese 2010";
            var m = Small();
            m.LineAssigns[0].Tables = new() { [beams] = [new() { ["phiB"] = "0.9", ["DeckLeftWidthCond"] = "User Defined", ["DeckWidthLeft"] = "1.5" }] };
            m.DefinitionTables = new() { [piers] = [new() { ["Pier"] = "P1", ["Story"] = "Story1", ["LLRF"] = "0.8", ["EndDepth"] = "0.4" }] };
            ProgramForms.SetCode(m, "shear_wall", "Chinese 2010");
            var rows = DesignKept.Rows(m);
            Check(EtabsDesignAtRun.InUnits(beams, rows[0].Values, "m", new() { ["DeckWidthLeft"] = "mm" }) is var mm && mm["DeckWidthLeft"] == "1500" && mm["DeckLeftWidthCond"] == "User Defined"
                && EtabsDesignAtRun.InUnits(beams, rows[0].Values, "m", [])["DeckWidthLeft"] == "1.5", "a length goes in the unit the program's table is in");
            Check(rows is [{ Table: beams, Kind: "Label", Name: "B1", Story: "Story1", Values.Count: 2 }, { Table: piers, Kind: "Pier", Name: "P1", Story: "Story1", Values.Count: 1 }] && rows[1].Values["EndDepth"] == "0.4",
                "a pier's end column goes in as a row, as no save shows a place for it, and its LLRF, which has one, does not: " + string.Join(" | ", rows));
            Check(EtabsDesignAtRun.KeyOf(rows[0], "7") is { Count: 1 } frame && frame["UniqueName"] == "7" && EtabsDesignAtRun.KeyOf(rows[0], null) is null, "a frame goes by its unique name, and not at all when the program has none");
            Check(EtabsDesignAtRun.KeyOf(new DesignKept.Row(piers, "Pier", "P1", "Story1", []), null) is { Count: 2 } wall && wall["Pier"] == "P1" && wall["Story"] == "Story1", "a pier goes by its name and story");
            List<Dictionary<string, string>> read = [new() { ["UniqueName"] = "6", ["DeckWidthLeft"] = "1.5" }, new() { ["UniqueName"] = "7", ["DeckLeftWidthCond"] = "User Defined", ["DeckWidthLeft"] = "0" }];
            Check(EtabsDesignAtRun.Missing(read, new() { ["UniqueName"] = "7" }, rows[0].Values) is { Count: 1 } gone && gone.ContainsKey("DeckWidthLeft"), "only the value the program did not take is named");
        });

        // The build thread, 2026-12-24: 80 kN stayed 80 in a text file exported in N, mm.
        yield return ("design units: an overwrite or preference with a unit is converted with the model, in ETABS's, SAP2000's and SAFE's tables and in an opened .e2k's own lines", () =>
        {
            Units knm = new() { Force = "kN", Length = "m", Temperature = "C" }, nmm = new() { Force = "N", Length = "mm", Temperature = "C" };
            var m = Small();
            m.Units = knm;
            const string beams = "Composite Beam Design Overwrites - AISC 360-16";
            m.LineAssigns[0].Tables = new()
            {
                [beams] = [new() { ["StudCapacity"] = "80", ["PlWidth"] = "0.2", ["PlThick"] = "0.012", ["PlateFy"] = "355000", ["DrivingForce"] = "65", ["LLRF"] = "0.8" }],
                ["Steel Frame Design Overwrites - EN 1993-1-1-2005"] = [new() { ["za"] = "0.15", ["zs"] = "0.1", ["Iw"] = "0.000001", ["Ry"] = "1.25" }],
                ["Steel Frame Design Overwrites - SP 16-13330-2017"] = [new() { ["Ry"] = "345000" }],
            };
            m.DefinitionTables = new()
            {
                ["OVERWRITES - STEEL DESIGN - AS 4100-2020"] = [new() { ["Frame"] = "1", ["Ns"] = "500", ["Ms3"] = "120", ["NetAbs"] = "0.03", ["Vv2"] = "90" }],
                ["OVERWRITES - COLD FORMED DESIGN - AISI-16"] = [new() { ["Frame"] = "1", ["HoleSpacing"] = "0.6", ["Mn33LTB"] = "12" }],
                ["Composite Beam Design Preferences - AISC 360-16"] = [new() { ["CamAbsMax"] = "0.1524", ["MinBmSpan"] = "7.2" }],
                ["Concrete Slab Design Preferences - ACI 318-19"] = [new() { ["CoverTop"] = "0.02", ["PTCGSTop"] = "0.025", ["PhiTen"] = "0.9" }],
            };
            m.Passthrough.Add(new() { Heading = "COMPOSITE DESIGN OVERWRITES", After = "", Lines = ["  COMPOSITEDATA  \"B2\"  \"Story1\"  STUDSTRENGTH 80  CPLATEWIDTH 0.2  P0 65  LLRF 0.8"] });
            m.Passthrough.Add(new() { Heading = "STEEL DESIGN OVERWRITES", After = "", Lines = ["  STEELDATA  \"B2\"  \"Story1\"  za 0.15  RY 1.1"] });
            var now = ModelUnits.Convert(m, nmm);
            string Said(Dictionary<string, List<Dictionary<string, string>>>? tables) => string.Join(" ", tables!.SelectMany(t => t.Value).SelectMany(r => r).Select(f => $"{f.Key}={f.Value}"));
            var (frame, rows, lines) = (Said(now.LineAssigns[0].Tables), Said(now.DefinitionTables), string.Join(" ", now.Passthrough.SelectMany(r => r.Lines)));
            Check(frame == "StudCapacity=80000 PlWidth=200 PlThick=12 PlateFy=355 DrivingForce=65 LLRF=0.8 za=0.15 zs=0.1 Iw=1000000000000 Ry=1.25 Ry=345", frame);
            Check(rows == "Frame=1 Ns=500000 Ms3=120000000 NetAbs=30 Vv2=90000 Frame=1 HoleSpacing=600 Mn33LTB=12000000 CamAbsMax=152.4 MinBmSpan=7200 CoverTop=20 PTCGSTop=25 PhiTen=0.9", rows);
            Check(lines.Contains("STUDSTRENGTH 80000  CPLATEWIDTH 200  P0 65  LLRF 0.8") && lines.Contains("za 0.15  RY 1.1"), lines);
            var there = Said(ModelUnits.Convert(now, knm).LineAssigns[0].Tables);
            Check(there.Split(' ').Zip(Said(m.LineAssigns[0].Tables).Split(' ')).All(p => Same(p.First[(p.First.IndexOf('=') + 1)..], p.Second[(p.Second.IndexOf('=') + 1)..])), "not the same there and back: " + there);
            Check(Words(E2kWriter.Write(now, null, []).Split('\n'))["COMPOSITEDATA B1 Story1 STUDSTRENGTH"] == "80000", "the text has the old number");
        });

        yield return ("save as .e2k: the text is the one File > Export writes, and what it leaves out is named", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "cpm-saveas-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var m = Small();
                m.LineAssigns.Add(new() { Label = "B2", Story = "Story1", Section = "S", Tables = new() { ["Concrete Beam Overwrites - ACI 318-19"] = [new() { ["FrameType"] = "Sway Special" }] } });
                var link = new OfflineEtabs(m);
                var text = File.ReadAllLines(link.SaveAs(Path.Combine(dir, "A.e2k")));
                Check(Words(text)["CONCRETEDATA B1 Story1 LLRF"] == "0.8", "Save As left the overwrites out");
                Check(link.LeftOut is [var left] && left.Contains("B2 at Story1"), "Save As did not name what it left out: " + string.Join(" | ", link.LeftOut));
                link.Save();
                Check(link.LastSave.Contains("B2 at Story1"), "Save did not say it: " + link.LastSave);
                E2kWriter.ExportFile(link.ForText(), Path.Combine(dir, "B.e2k"));
                Check(text.Skip(1).SequenceEqual(File.ReadAllLines(Path.Combine(dir, "B.e2k")).Skip(1)), "Save As and Export are not the same text");
            }
            finally { Directory.Delete(dir, true); }
        });

        yield return ("design values with no place in the .EDB: carried as lines of the Comments and Log, read back in the file's units, and not mixed with the engineer's own", () =>
        {
            const string table = "Composite Beam Design Overwrites - AISC 360-16";
            StructuralModel Model(string length)
            {
                var m = new StructuralModel { Target = "etabs", Units = new Units { Force = "kN", Length = length, Temperature = "C" } };
                m.Passthrough.Add(new RawSection { Heading = "STEEL DESIGN PREFERENCES", Lines = [] });
                m.LineAssigns.Add(new LineAssign { Label = "B1", Story = "Roof | upper" });
                ProgramForms.SetCode(m, "composite", "AISC 360-16");
                return m;
            }
            var m = Model("m");
            ProjectInformation.SetLog(m, "Checked by the office");
            AssignTables.Set(m.LineAssigns[0], new Dictionary<string, List<Dictionary<string, string>>> { [table] = [new() { ["DeckLeftWidthCond"] = "User Defined", ["DeckWidthLeft"] = "0.5" }] });
            DesignKept.IntoLog(m);
            DesignKept.IntoLog(m);
            var line = ProjectInformation.KeptLine + "[m]: " + table + " | B1@Roof | upper | DeckLeftWidthCond = User Defined; DeckWidthLeft = 0.5";
            Check(ProjectInformation.LogLines(m).SequenceEqual(["Checked by the office", line]), string.Join("\n", ProjectInformation.LogLines(m)));
            Check(ProjectInformation.Log(m) == "Checked by the office", "the form shows: " + ProjectInformation.Log(m));
            // The engineer's own comments change: the line stays.
            ProjectInformation.SetLog(m, "Checked twice");
            Check(ProjectInformation.LogLines(m).SequenceEqual(["Checked twice", line]), string.Join("\n", ProjectInformation.LogLines(m)));
            // The same file saved in millimetres by the program since, with a line someone broke by hand.
            var back = Model("mm");
            back.Passthrough.Add(new RawSection { Heading = ProjectInformation.LogHeading, Lines = ["  STARTCOMMENTS", line, ProjectInformation.KeptLine + "of last week", "  ENDCOMMENTS", "  END"] });
            Check(DesignKept.Read(back, "none.EDB").Contains("DeckWidthLeft 500") && back.LineAssigns[0].Tables![table][0]["DeckLeftWidthCond"] == "User Defined", DesignKept.Read(back, "none.EDB"));
        });

        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } folder) yield break;
        var saves = Path.Combine(Path.GetDirectoryName(folder)!, "tonight", "sapsaves26", "results");
        if (!Directory.Exists(saves)) yield break;
        var lists = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder)!)!, "live-bridge", "program-tables");
        if (Directory.Exists(lists))
            yield return ("design units: every design field ETABS 23.2 and SAP2000 26.3 give a unit has it in the Engine", () =>
            {
                var (wrong, count) = (new List<string>(), 0);
                foreach (var list in new[] { "etabs23", "sap26" })
                    foreach (var line in File.ReadLines(Path.Combine(lists, list + "-editable-fields.txt")))
                    {
                        if (line.Split(" | ") is not { Length: >= 6 } f || f[^2].Trim() is not { Length: > 0 } unit || !System.Text.RegularExpressions.Regex.IsMatch(f[0], "Design (Overwrites|Preferences)|(Beam|Column|Shell) (Overwrites|Preferences) - |^(Overwrites|Preferences) - .* Design - ")) continue;
                        // Kept as they are: a frequency, an angle and a percentage; a factor ETABS gives a stress's unit (Italian NTC 2018); Chinese and SP 16 strengths called forces.
                        if (unit is "cyc/sec" or "%" or "deg" || f[1] is "GammaOV" || f[1] is "Fv" or "Ry" or "Rs" or "Ru") continue;
                        var dim = DesignUnits.FieldDim(f[0], f[1]) ?? ModelUnits.Dim.None;
                        var theirs = unit.ToLowerInvariant().Replace("tonf", "F").Replace("kn", "F") switch { "m" => (0, 1), "m2" => (0, 2), "m6" => (0, 6), "F" => (1, 0), "F-m" => (1, 1), "F/m2" => (1, -2), _ => (9, 9) };
                        count++;
                        if ((dim.F, dim.L) != theirs) wrong.Add($"{f[0]}: {f[1]} is in {unit}");
                    }
                Check(count > 1000 && wrong.Count == 0, $"{wrong.Count} of {count}: {string.Join(" | ", wrong.Take(12))}");
            });

        yield return ("design units: an overwrite typed while the model is shown in other units is saved in the .EDB in the file's own", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "cpm-typed-" + Guid.NewGuid().ToString("N") + ".EDB");
            try
            {
                File.Copy(Path.Combine(saves, "PREFS2", "OW01", "OW01.EDB"), path);
                var link = new OfflineEtabs(ProgramModelOpen.Open(path).Model);
                Check(link.Model.Units.Force.Equals("LB", StringComparison.OrdinalIgnoreCase), "OW01 is not in lb, in");
                Dictionary<string, string> Row(StructuralModel m) => m.LineAssigns.SelectMany(a => a.Tables ?? []).Where(t => t.Key.StartsWith("Composite Beam", StringComparison.Ordinal)).Select(t => t.Value[0]).First(r => r.ContainsKey("StudCapacity"));
                link.ShowIn(new Units { Force = "kN", Length = "m", Temperature = "C" });
                var row = Row(link.Model);
                (row["StudCapacity"], row["CoverPlate"], row["PlWidth"], row["PlThick"]) = ("80", "Yes", "0.254", "0.0127");
                row.Remove("BottomTee"); // a beam has the one or the other
                link.ClearSelection(); // counts as a change
                link.Save();
                var back = Row(EdbSave.Open(path)!);
                Check(back.ContainsKey("PlWidth") && back.ContainsKey("PlThick"), "the cover plate was not saved: " + link.LastSave);
                Check(Same(back["StudCapacity"], "17984.72") && Same(back["PlWidth"], "10") && Same(back["PlThick"], "0.5"), $"stud {back["StudCapacity"]} lb, plate {back["PlWidth"]} x {back["PlThick"]} in");
            }
            finally { File.Delete(path); }
        });

        foreach (var set in new[] { "PREFS", "PREFS2", "PREFSOV" })
            yield return ($"e2k export: every design overwrite of ETABS's saves {set} is said as ETABS's own .e2k of the model says it", () =>
            {
                var (wrong, missing, unnamed, same) = (new List<string>(), new List<string>(), new List<string>(), 0);
                foreach (var one in Directory.GetDirectories(Path.Combine(saves, set)).Select(d => Path.Combine(d, Path.GetFileName(d))).Where(f => File.Exists(f + ".EDB") && File.Exists(f + ".e2k")).Order())
                {
                    var left = new List<string>();
                    var ours = Words(E2kWriter.Write(EdbSave.Open(one + ".EDB"), null, left).Split('\n'));
                    var theirs = Words(File.ReadLines(one + ".e2k"));
                    foreach (var (word, value) in ours)
                        if (!theirs.TryGetValue(word, out var own) && value == "0") continue; // nothing added, which ETABS does not write out
                        else if (own is null) wrong.Add($"{Path.GetFileName(one)} {word} {value} is not in ETABS's");
                        else if (Same(value, own)) same++;
                        else wrong.Add($"{Path.GetFileName(one)} {word} {value}, ETABS {own}");
                    missing.AddRange(theirs.Where(t => !ours.ContainsKey(t.Key)).Select(t => $"{Path.GetFileName(one)} {t.Key} {t.Value}"));
                    unnamed.AddRange(left.Select(l => Path.GetFileName(one) + " " + l));
                }
                Console.WriteLine($"      {set}: {same} words as ETABS's, {missing.Count} only in ETABS's, {unnamed.Count} objects with something left out");
                if (Environment.GetEnvironmentVariable("CPM_SAY") is not null) { foreach (var x in wrong) Console.WriteLine("W " + x); foreach (var x in missing) Console.WriteLine("M " + x); foreach (var x in unnamed) Console.WriteLine("L " + x); }
                Check(same >= (set == "PREFS2" ? 2300 : set == "PREFS" ? 700 : 200), $"only {same} words");
                Check(wrong.Count == 0, $"{wrong.Count} not as ETABS says: {string.Join(" | ", wrong.Take(8))}");
            });
    }
}

/// <summary>ETABS 23.2's table of a frame design's overwrites: no row without a group, all of them by "All", and a row that lacks a field is refused.</summary>
public sealed class OverwriteTable
{
    static readonly string[] Fields = ["UniqueName", "LLRF", "DeckLeftWidthCond", "DeckWidthLeft"];
    public List<string[]> Rows = [["6", "0", "Program Determined", "0"], ["7", "0.8", "Program Determined", "0"]];
    List<string[]> staged = [];
    public OverwriteTable DatabaseTables => this;
    public OverwriteTable FrameObj => this;
    public int GetNameFromLabel(string label, string story, ref string name) { name = "7"; return 0; }
    public int GetAllFieldsInTable(string key, ref int version, ref int n, ref string[] keys, ref string[] names, ref string[] about, ref string[] units, ref bool[] importable)
    { keys = names = about = Fields; units = [.. Fields.Select(_ => "")]; importable = [.. Fields.Select(_ => true)]; n = Fields.Length; return 0; }
    public int GetTableForEditingArray(string key, string group, ref int version, ref string[] fields, ref int records, ref string[] data)
    {
        // A table opened with no rows is given again as it was opened, until its editing is cancelled.
        opened ??= group == "All" && !DisplayAlone ? Rows : [];
        fields = Fields; records = opened.Count; data = [.. opened.SelectMany(r => r)]; return 0;
    }
    public bool DisplayAlone;
    List<string[]>? opened;
    public int GetTableForDisplayArray(string key, ref string[] ask, string group, ref int version, ref string[] fields, ref int records, ref string[] data)
    { fields = Fields; records = group == "All" ? Rows.Count : 0; data = group == "All" ? [.. Rows.SelectMany(r => r)] : []; return 0; }
    public int SetTableForEditingArray(string key, ref int version, ref string[] fields, int records, ref string[] data)
    { staged = fields.SequenceEqual(Fields) ? [.. data.Chunk(Fields.Length)] : []; return 0; }
    public int ApplyEditedTables(bool fill, ref int fatal, ref int errors, ref int warnings, ref int info, ref string log)
    { if (staged.Count == 0) { errors = 17; log = "Record: 1"; return 0; } Rows = staged; opened = null; return 0; }
    public int CancelTableEditing() { staged = []; opened = null; return 0; }
}
