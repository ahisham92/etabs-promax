using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Checks.Stability;
using CsiProMax.Model;

/// <summary>
/// CSI ProMax Engine's Run Monitor and Run Report (Ahmed 2026-11-27: a live view of the run, like ETABS's Analysis
/// Monitor, and never stuck without knowing why when the model has a problem in ETABS, SAP2000 or SAFE).
/// </summary>
static class RunMonitorTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    // SAPFire's own words, as ETABS 23 and SAP2000 26 write them in the model's .LOG.
    static readonly string[] Unstable =
    [
        " B E G I N   A N A L Y S I S                           2026/11/27  12:40:01",
        " E L E M E N T   F O R M A T I O N                     12:40:01",
        " L I N E A R   E Q U A T I O N   S O L U T I O N       12:40:02",
        "  FORMING STIFFNESS AT ZERO (UNSTRESSED) INITIAL CONDITIONS",
        " TOTAL NUMBER OF WARNINGS = 0",
        " CONVERGENCE TOLERANCE, RELATIVE  =  1.000E-04",
        " LINEAR STATIC CASES                                    12:40:02",
        "     CASE: DEAD",
        "     CASE: LIVE",
        " WARNING: NUMERICAL PROBLEMS ENCOUNTERED. LOSS OF ACCURACY AT JOINT 23",
        " *** WARNING: STRUCTURE IS UNSTABLE OR ILL-CONDITIONED !!",
        "     CHECK THE MODEL CAREFULLY FOR:",
        "     - INADEQUATE SUPPORT CONDITIONS, OR",
        "     - ONE OR MORE INTERNAL MECHANISMS, OR",
        " E I G E N   M O D A L   A N A L Y S I S               12:40:03",
        "     CASE: MODAL",
        " A N A L Y S I S   C O M P L E T E                     2026/11/27  12:40:05",
    ];

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("run monitor: how closely the modes fit is no error, unless it is far off", () =>
        {
            foreach (var v in new[] { "  -6.25E-15", "   9.74E-07" })
                if (RunLog.Kind("  RELATIVE ERROR (AS STIFFNESS NORM)        = " + v) is not null) throw new Exception(v + " is said as an error");
            if (RunLog.Kind("  RELATIVE ERROR (AS STIFFNESS NORM)        =    2.50E-01") is null) throw new Exception("a large one is not said");
        });
        yield return ("run version: every installed version of a program is found, newest first, and Run takes the one asked, else the last picked, else the newest", () =>
        {
            var root = Path.Combine(Path.GetTempPath(), "cpm-installs-" + Guid.NewGuid().ToString("N"));
            try
            {
                void Make(string folder, params string[] files) { Directory.CreateDirectory(Path.Combine(root, folder)); foreach (var f in files) File.WriteAllText(Path.Combine(root, folder, f), ""); }
                Make("ETABS 22", "ETABS.exe", "ETABSv1.dll");
                Make("ETABS 23", "ETABS.exe", "CSiAPIv1.dll");          // the common API file only
                Make("ETABS 21", "ETABSv1.dll");                         // no program file: not installed
                Make("ETABS Report Viewer 1", "ETABS.exe", "ETABSv1.dll"); // another product
                Make("SAP2000 26", "SAP2000.exe", "SAP2000v1.dll");
                var etabs = CsiInstalls.Of(CsiProgram.Etabs, root);
                Check(etabs.Select(i => i.Name).SequenceEqual(["ETABS 23", "ETABS 22"]), "ETABS versions: " + string.Join(", ", etabs.Select(i => i.Name)));
                Check(etabs[0].ApiFile.EndsWith("CSiAPIv1.dll", StringComparison.Ordinal) && etabs[1].ApiFile.EndsWith("ETABSv1.dll", StringComparison.Ordinal), "each version's own API file");
                Check(etabs[0].Exe == Path.Combine(root, "ETABS 23", "ETABS.exe"), "the program file of the version");
                Check(CsiInstalls.Of(CsiProgram.Sap2000, root).Count == 1 && CsiInstalls.Of(CsiProgram.Safe, root).Count == 0, "other programs apart");
                Check(CsiInstalls.Pick(etabs, Path.Combine(root, "ETABS 22") + "\\", null)?.Name == "ETABS 22", "the version asked");
                Check(CsiInstalls.Pick(etabs, null, Path.Combine(root, "ETABS 22"))?.Name == "ETABS 22", "the last one picked");
                Check(CsiInstalls.Pick(etabs, null, Path.Combine(root, "ETABS 19"))?.Name == "ETABS 23", "the newest when the last one is gone");
                Check(CsiInstalls.Pick([], null, null) is null, "nothing found by folder");
            }
            finally { try { Directory.Delete(root, true); } catch (IOException) { } }
        });

        yield return ("run version: a copy saved by another version is not opened again, and another version than the model's is said, newer or older", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-version-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var v23 = new CsiInstall("ETABS 23", "C:/CSI/ETABS 23", "C:/CSI/ETABS 23/ETABS.exe", "C:/CSI/ETABS 23/ETABSv1.dll", new Version(23, 2, 0));
                var v22 = new CsiInstall("ETABS 22", "C:/CSI/ETABS 22", "C:/CSI/ETABS 22/ETABS.exe", "C:/CSI/ETABS 22/ETABSv1.dll", new Version(22, 1, 0));
                Check(EngineRun.SavedByOther(folder, "m", v22) is null, "no note: nothing to say");
                EngineRun.KeepVersion(folder, "m", v23);
                Check(EngineRun.SavedByOther(folder, "m", v22) == "ETABS 23", "an ETABS 23 copy is not opened in ETABS 22");
                Check(EngineRun.SavedByOther(folder, "m", v23) is null, "the same version opens it");
                Check(EngineRun.SavedByOther(folder, "m", null) is null, "one version installed: as before");
                EngineRun.KeepVersion(folder, "m", v22);
                Check(EngineRun.SavedByOther(folder, "m", v23) == "ETABS 22", "an ETABS 22 copy is not opened in ETABS 23 either: the text file goes in");
                EngineRun.KeepVersion(folder, "m", null);
                Check(!File.Exists(EngineRun.VersionFile(folder, "m")), "no version chosen: no note");
                Check(EngineRun.Differs(v22, "23.2.0") is { } down && down.Contains("23.2.0") && down.Contains("ETABS 22") && down.Contains("text file"), "an older version than the model is said");
                Check(EngineRun.Differs(v23, "22.0.0") is { } up && up.Contains("text file"), "a newer one too");
                Check(EngineRun.Differs(v23, "23.2.0") is null && EngineRun.Differs(null, "23.2.0") is null, "the same version: nothing said");
                // The only version on the PC (nothing is picked): an older one never gets the newer file, a newer one opens it as before (Ahmed 2026-12-30).
                Check(EngineRun.AsText(null, v22, "23.2.0") && !EngineRun.AsText(null, v23, "22.1.0") && EngineRun.AsText(v23, v23, "22.1.0") && !EngineRun.AsText(null, v23, "23.2.0") && !EngineRun.AsText(null, null, "23.2.0"), "when the text file goes in");
                CsiInstall Safe(int major, int minor) => new($"SAFE {major}", "C:/CSI/S", "C:/CSI/S/SAFE.exe", "C:/CSI/S/SAFEv1.dll", new Version(major, minor, 0));
                Check(EngineRun.AsText(null, Safe(20, 1), "20.3.0") && !EngineRun.AsText(null, Safe(23, 1), "20.3.0"), "a SAFE 20.3 model in SAFE 20.1 and in SAFE 23");
                Check(EngineRun.Differs(Safe(22, 7), "23.01") is null && EngineRun.Differs(Safe(20, 1), "23.01") is { } old && old.Contains("22.7.0"), "SAFE 22.7's own file says 23.01, its file format");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("run version: the Run form offers the versions, and the chosen one starts from its own program file", () =>
        {
            var root = SourceText.Root();
            var page = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains("enginePost({status: true, installs: true})") && page.Contains("${engineVersions(st, name)}") && page.Contains("install: ver.value"), "the Run form asks and sends the version");
            var scratch = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Field/ScratchProgram.cs"));
            Check(scratch.Contains("CsiInstalls.Chosen(_program)") && scratch.Contains("GetMethod(\"CreateObject\", [typeof(string)])!.Invoke(helper, [chosen.Exe])"), "the window starts the chosen version");
            var bridge = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Plugin/ApiBridge.cs"));
            Check(bridge.Contains("progId.EndsWith(\".exe\"") && bridge.Contains("GetMethod(\"CreateObject\""), "older programs through PowerShell start the chosen version too");
            Check(page.Contains("function engineNoticeShow(st)") && page.Contains("last = st; if (!st.done) engineWaits(st.waiting); paint(); engineNoticeShow(st);"), "the Run Monitor shows the notice of another version");
            var run = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            Check(run.Contains("[\"notice\"] = _notice?.DeepClone()") && run.Contains("so it goes in as its text file"), "the run goes on and says so, with the import messages");
            var field = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/FieldTest.cs"));
            Check(field.Contains("VersionPickerField.Run(ctx, program, file)"), "the field test tries each installed version");
            Check(ApiPipe.HostCommand("p.dll", "a.dll", "C:/CSI/ETABS 22/ETABS.exe", "pipe", "start", 0).Contains("'C:/CSI/ETABS 22/ETABS.exe'"), "the program file goes to the bridge");
        });

        yield return ("run monitor: the program's log of an unstable model is said in plain words, with what to do and the joint it names", () =>
        {
            var t = RunLog.Trouble(Unstable);
            var kinds = t.Select(x => x!["kind"]!.GetValue<string>()).ToList();
            Check(kinds.Contains("unstable") && kinds.Contains("accuracy"), "the unstable and accuracy messages were not found: " + string.Join(", ", kinds));
            Check(!kinds.Contains("error"), "a line saying 0 warnings, or a tolerance, was taken for an error: " + t.ToJsonString());
            Check(kinds.IndexOf("unstable") < kinds.IndexOf("accuracy"), "errors are not listed before warnings");
            var unstable = t.First(x => x!["kind"]!.GetValue<string>() == "unstable")!;
            Check((unstable["todo"]?.GetValue<string>() ?? "").Contains("support", StringComparison.Ordinal), "no advice on what to do");
            var accuracy = t.First(x => x!["kind"]!.GetValue<string>() == "accuracy")!;
            Check(accuracy["objects"]!.AsArray().Any(o => o!["kind"]!.GetValue<string>() == "joint" && o["name"]!.GetValue<string>() == "23"), "the joint the log names was not taken for Show on model: " + accuracy.ToJsonString());
            Check(RunLog.Complete(Unstable), "ANALYSIS COMPLETE was not seen");
            Check(RunLog.Trouble(Unstable.Where(l => !l.Contains("WARNING", StringComparison.Ordinal) && !l.TrimStart().StartsWith('-') && !l.Contains("CHECK THE MODEL", StringComparison.Ordinal)).ToList()).Count == 0, "a clean log has trouble");
        });

        yield return ("run monitor: ETABS's own stability check and a modal case that found every mode are not trouble (Ahmed's real model, 2026-11-28)", () =>
        {
            string[] clean =
            [
                " BASIC STABILITY CHECK FOR LINEAR LOAD CASES:",
                "    NUMBER OF NEGATIVE STIFFNESS EIGENVALUES SHOULD BE ZERO FOR STABILITY.",
                "    (NOTE: FURTHER CHECKS SHOULD BE CONSIDERED AS DEEMED NECESSARY,",
                "     SUCH AS REVIEWING EIGEN MODES FOR MECHANISMS AND RIGID-BODY MOTION)",
                "    NUMBER OF NEGATIVE EIGENVALUES         =           0,  OK.",
                "    NUMBER FOUND AT FINAL CONVERGED STATE  =           0,  OK.",
                " MAXIMUM NUMBER OF RITZ MODES SOUGHT       =          30",
                " MINIMUM NUMBER OF RITZ MODES SOUGHT       =           1",
                " NUMBER OF RITZ MODES FOUND                =          30",
                " NUMBER OF NON-ZERO STIFFNESS TERMS        =    20104753",
                " A N A L Y S I S   C O M P L E T E                          2026/11/28  22:18:17",
            ];
            Check(RunLog.Trouble(clean).Count == 0, "a clean run has trouble: " + RunLog.Trouble(clean).ToJsonString());
            var fewer = clean.Select(l => l.Replace("FOUND                =          30", "FOUND                =          12")).ToList();
            var t = RunLog.Trouble(fewer);
            Check(t.Count == 1 && t[0]!["kind"]!.GetValue<string>() == "modes" && t[0]!["said"]![0]!.GetValue<string>().Contains("sought 30"), "fewer modes than sought is said: " + t.ToJsonString());
            var negative = clean.Select(l => l.Replace("=           0,  OK.", "=           2")).ToList();
            Check(RunLog.Trouble(negative).Any(x => x!["kind"]!.GetValue<string>() == "mechanism"), "negative eigenvalues found are still a mechanism");
        });

        yield return ("run report: a Run our own check stopped is told as that, not as a licence message (the PC's test, 2027-01-02)", () =>
        {
            var told = RunLog.Plain("The instability check found 1 error(s) that would stop the analysis or make it unstable, so SAP2000 was not started (no licence was used). Fix them (Show on model), or press Run anyway.")!;
            Check(told["kind"]!.GetValue<string>() == "check" && !told["meaning"]!.GetValue<string>().Contains("licence", StringComparison.Ordinal), told.ToJsonString());
            Check(!RunLog.OfLicence("The instability check found 1 error(s), so SAP2000 was not started (no licence was used)."), "the headline blames a licence");
            Check(RunLog.Plain("There is no licence free.")!["kind"]!.GetValue<string>() == "licence", "a real licence message is no longer told as one");
        });

        yield return ("run monitor: the case the solver is on, one count per case, and the steps with their times", () =>
        {
            Check(RunLog.CaseOf("     CASE: DEAD") == "DEAD" && RunLog.CaseOf("  ITERATING FOR CASE PDELTA") == "PDELTA" && RunLog.CaseOf(" LINEAR STATIC CASES") is null, "case lines are not read");
            var now = new DateTime(2026, 11, 27, 12, 0, 0);
            var mon = new RunMonitor(CsiProgram.Etabs, () => now) { CaseCount = 3 };
            mon.Begin("check"); now = now.AddSeconds(2); mon.End("check");
            mon.Begin("start"); now = now.AddSeconds(20); mon.End("start");
            mon.Begin("analysis");
            mon.Log(Unstable.Take(9));
            mon.Log(["     CASE: DEAD"]);
            Check(mon.Case == "LIVE" && mon.CaseNumber == 2, $"the case is {mon.Case} ({mon.CaseNumber})");
            now = now.AddSeconds(7);
            var j = mon.Json();
            Check(j["elapsed"]!.GetValue<double>() == 29 && j["last_heard"]!.GetValue<double>() == 7, "elapsed or last heard: " + j.ToJsonString());
            var steps = j["steps"]!.AsArray();
            Check(steps[0]!["state"]!.GetValue<string>() == "done" && steps[0]!["seconds"]!.GetValue<double>() == 2 && steps[2]!["state"]!.GetValue<string>() == "running", "steps: " + steps.ToJsonString());
            Check(steps[1]!["name"]!.GetValue<string>().Contains("ETABS", StringComparison.Ordinal), "the program is not named in its step");
            mon.Stop("the analysis did not run");
            var after = mon.All;
            Check(after.First(s => s.Key == "analysis").State == "failed" && after.First(s => s.Key == "design").State == "skipped" && after.First(s => s.Key == "close").State == "waiting", "a stop does not mark the step failed and the rest not run (closing still to come)");
        });

        yield return ("run monitor: the log is read as the program writes it, a part line kept until its end, a new log read from its start", () =>
        {
            var file = Path.Combine(Path.GetTempPath(), "cpm-tail-" + Guid.NewGuid().ToString("N")[..6] + ".LOG");
            try
            {
                long offset = 0; var part = "";
                Check(RunLog.Tail(file, ref offset, ref part).Count == 0, "a log not there yet gave lines");
                File.WriteAllText(file, "LINE 1\r\nLINE 2\r\nLI");
                var a = RunLog.Tail(file, ref offset, ref part);
                Check(a.SequenceEqual(["LINE 1", "LINE 2"]) && part == "LI", "first read: " + string.Join("|", a) + " / " + part);
                File.AppendAllText(file, "NE 3\r\n");
                var b = RunLog.Tail(file, ref offset, ref part);
                Check(b.SequenceEqual(["LINE 3"]), "second read: " + string.Join("|", b));
                File.WriteAllText(file, "NEW\n");
                var c = RunLog.Tail(file, ref offset, ref part);
                Check(c.SequenceEqual(["NEW"]), "a new, shorter log was not read from its start: " + string.Join("|", c));
                Check(RunLog.FileOf(Path.ChangeExtension(file, ".EDB")) == file, "the log beside the model is not found");
            }
            finally { File.Delete(file); }
        });

        yield return ("run monitor: the design's members that do not pass, and their messages, are in the Run Report", () =>
        {
            var tables = new JsonObject
            {
                ["Steel Frame Design Summary - AISC 360-16"] = new JsonObject
                {
                    ["fields"] = new JsonArray("Story", "Label", "Status", "Ratio", "ErrMsg", "WarnMsg"),
                    ["rows"] = new JsonArray(new JsonArray("Story1", "B1", "No Messages", "0.5", "No Messages", "No Messages"),
                        new JsonArray("Story1", "B3", "No Message", "0.4", "No Message", "No Message"), // ETABS 23.2's own words (2026-12-24)
                        new JsonArray("Story1", "B2", "Overstressed", "1.3", "No Messages", "No Messages"),
                        new JsonArray("Story1", "C1", "No Messages", "0.7", "Section is slender", "No Messages")),
                },
                ["Joint Displacements"] = new JsonObject { ["fields"] = new JsonArray("Status"), ["rows"] = new JsonArray(new JsonArray("Error")) },
            };
            var d = RunLog.DesignTrouble(tables);
            Check(d.Count == 1, "not one design table with trouble: " + d.ToJsonString());
            Check(d[0]!["failing"]!.GetValue<int>() == 1 && d[0]!["errors"]!.GetValue<int>() == 1, "counts: " + d.ToJsonString());
            var objects = d[0]!["examples"]!.AsArray().Select(x => x!["object"]!.GetValue<string>()).ToList();
            Check(objects.SequenceEqual(["B2", "C1"]), "the members named: " + string.Join(", ", objects));
        });

        yield return ("run monitor: after a large model's Run the Display menus, keys and forms go by the results kept to be read, not by those read (grey from 0.4.88 to 0.5.2)", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var item in new[] { "dlg:deformed", "dlg:reactions", "dlg:forces", "dlg:shells", "dlg:contour", "dlg:modes", "edl:energy" })
                foreach (var line in page.Split('\n').Where(l => l.Contains($"\"{item}\"", StringComparison.Ordinal)))
                    foreach (var at in System.Text.RegularExpressions.Regex.Matches(line, $"\"{item}\", \"(?:F[0-9]+)?\", (.{{0,40}})").Select(m => m.Groups[1].Value))
                        Check(at.StartsWith("!resCan(", StringComparison.Ordinal) || at.StartsWith("!modesCan(", StringComparison.Ordinal), $"{item} is greyed by what was read: {at}");
            Check(page.Contains("""[["deformed", "deformed"], ["contour", "contour"], ["forces", "forces"], ["reactions", "reactions"], ["shells", "shell"]]""", StringComparison.Ordinal), "a result form no longer reads a first load case when none is read");
        });

        yield return ("run monitor: a member that fails is named once though ETABS has it in four tables, and the program's own bars are no question (2027-01-01)", () =>
        {
            System.Text.Json.Nodes.JsonObject Table(string beam, string result) => (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse($$"""{"fields":["Story","Label","Status"],"rows":[["L2","{{beam}}","{{result}}"],["L2","B1","Passed"]]}""")!;
            var d = RunLog.DesignTrouble(new System.Text.Json.Nodes.JsonObject
            {
                ["Composite Beam Design Envelope"] = Table("B12", "Failed"), ["Composite Beam Design Envelope - AISC 360-16"] = Table("B12", "Failed"), ["Composite Beam Design Summary - AISC 360-16"] = Table("B12", "Failed"),
                ["Steel Frame Design Summary - AISC 360-16"] = Table("B12", "Failed"), ["Composite Beam Design Summary - Castellated"] = Table("B13", "Failed"),
            });
            Check(d.Count == 3, "B12 as composite, B12 as steel and B13 are three, not: " + d.ToJsonString());
            Check(!CsiProMax.Assistant.ScratchProgram.Asks([(false, ""), (false, ""), (false, " (not answering)")], false), "the main window and the drawing bars are taken for a question");
            Check(CsiProMax.Assistant.ScratchProgram.Asks([(false, ""), (true, "")], true), "a message box over the analysis is not a question");
            Check(CsiProMax.Assistant.ScratchProgram.Asks([(false, " (cannot be clicked: the program has it disabled)"), (false, "")], false) && !CsiProMax.Assistant.ScratchProgram.Asks([(false, " (cannot be clicked: the program has it disabled)")], true), "a form that holds the program, and the analysis window that does, are not told apart");
        });

        yield return ("run monitor: CSI ProMax's own failures (licence, program hung, not finished) say what to do", () =>
        {
            Check(RunLog.Plain("ETABS did not start within 4 minutes")?["kind"]?.GetValue<string>() == "licence", "a program that did not start is not told as a licence wait");
            Check(RunLog.Plain("the scratch ETABS window stopped answering earlier")?["kind"]?.GetValue<string>() == "hung", "a hung program is not told");
            Check(RunLog.Plain("ETABS was asked to run the analysis and answered, but did not finish it: the model is not analysed (not locked).")?["kind"]?.GetValue<string>() == "not-finished", "an analysis that did not finish is not told");
            Check(RunLog.Plain("") is null, "an empty error has a meaning");
        });

        yield return ("run monitor: Open in the program opens a copy of the model as it ran, with its results files, never the run's own", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-inspect-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            try
            {
                foreach (var ext in new[] { ".EDB", ".LOG", ".Y$$" }) File.WriteAllText(Path.Combine(folder, "cpm-field-test-abc" + ext), ext);
                File.WriteAllText(Path.Combine(folder, "other.EDB"), "x");
                var copy = EngineRun.CopyForInspection(Path.Combine(folder, "cpm-field-test-abc.EDB"));
                var dir = Path.GetDirectoryName(copy)!;
                Check(dir != folder && Path.GetFileName(dir).StartsWith("inspect ", StringComparison.Ordinal), "the copy is not in an inspect folder: " + copy);
                Check(File.Exists(copy) && File.Exists(Path.Combine(dir, "cpm-field-test-abc.LOG")) && File.Exists(Path.Combine(dir, "cpm-field-test-abc.Y$$")), "the results files were not copied with the model");
                Check(!File.Exists(Path.Combine(dir, "other.EDB")), "another model was copied too");
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("run monitor: a model the instability check finds errors in is stopped before the program starts, with the findings in the Run Report", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-stop-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            try
            {
                var broken = BrokenModels.All.First(c => c.Name == "no-supports");
                var model = new OfflineEtabs(broken.Build(), "");
                model.SaveAs(Path.Combine(folder, "Broken.e2k"));
                var api = Path.Combine(folder, "ETABSv1.dll");
                File.WriteAllText(api, "");
                var started = EngineRun.Start(model, analyse: true, kinds: [], apiFile: _ => api, stopOnErrors: true);
                Check(started["ok"]?.GetValue<bool>() == true, "the run did not start: " + started.ToJsonString());
                var until = DateTime.UtcNow.AddSeconds(60);
                while (EngineRun.Status(false)["done"]?.GetValue<bool>() != true && DateTime.UtcNow < until) Thread.Sleep(100);
                var st = EngineRun.Status(true);
                Check(st["done"]?.GetValue<bool>() == true, "the run did not end: " + st.ToJsonString());
                Check((st["error"]?.GetValue<string>() ?? "").Contains("instability check found", StringComparison.Ordinal), "the run was not stopped by the check: " + st["error"]);
                var mon = st["monitor"]!.AsObject();
                var steps = mon["steps"]!.AsArray().ToDictionary(s => s!["key"]!.GetValue<string>(), s => s!["state"]!.GetValue<string>());
                Check(steps["check"] == "failed" && steps["start"] == "skipped" && steps["close"] == "skipped", "steps: " + string.Join(", ", steps));
                var report = mon["report"]!.AsObject();
                Check(report["ok"]?.GetValue<bool>() == false && (report["headline"]?.GetValue<string>() ?? "").Contains("Check the model for instabilities", StringComparison.Ordinal), "the report does not name the step: " + report["headline"]);
                Check(report["instabilities"]?["findings"]?.AsArray().Any(f => f!["check"]!.GetValue<string>() == "supports") == true, "the report does not list the missing supports");
                Check(st["closed"]?.GetValue<bool>() == true, "no program was started, yet the licence is not said to be free");
                Check(EngineRun.Cancel()["ok"]?.GetValue<bool>() == false, "Cancel with no run going answered yes");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("run window: ETABS's own Analyzing window is told apart from its boxes, and its log box is read line by line (Ahmed 2026-11-28)", () =>
        {
            Check(CsiProMax.Assistant.ScratchDialogs.IsRunWindow("Analyzing ( 95%):  Case ( 51%) MODAL"), "ETABS's run window");
            Check(CsiProMax.Assistant.ScratchDialogs.IsRunWindow("Analysis Complete"), "the window after the run");
            Check(!CsiProMax.Assistant.ScratchDialogs.IsRunWindow("Analysis Messages"), "the messages box is not the run window");
            Check(!CsiProMax.Assistant.ScratchDialogs.IsRunWindow("ETABS Ultimate 23.2.0 - cpm-field-test-8362c3"), "the main window is not the run window");
            var lines = CsiProMax.Assistant.ScratchDialogs.LogLines("  8212  1.22E-14\r\n\r\n     CASE: MODAL\r\n  8213  -9.68E-14\n");
            Check(lines.Count == 3 && lines[1].Trim() == "CASE: MODAL", "log lines: " + string.Join("|", lines));
        });
        yield return ("run window: what the program's run window shows is in the monitor, with the case it is on and the engineer's own file", () =>
        {
            var mon = new RunMonitor(CsiProgram.Etabs) { SourceFile = @"C:\m\FIXED 05.cpme", ModelFile = @"C:\m\run\cpm-field-test-1.EDB" };
            mon.Screen("Analyzing ( 40%): Case ( 10%) MODAL", [" B E G I N   A N A L Y S I S", "     CASE: MODAL"]);
            mon.Windows("ETABS Ultimate 23.2.0");
            var j = mon.Json();
            Check(j["screen_title"]!.GetValue<string>().StartsWith("Analyzing"), "title");
            Check(j["screen"]!.AsArray().Count == 2, "screen lines");
            Check(j["source_file"]!.GetValue<string>().EndsWith("FIXED 05.cpme"), "own file");
            Check(j["windows"]!.GetValue<string>() == "ETABS Ultimate 23.2.0", "windows");
            Check(mon.Case == "MODAL", "case from the screen: " + mon.Case);
        });
        yield return ("run copy: an Engine run's copy is named after the engineer's file and is still the run's own; a label is never taken for the log (Ahmed 2026-11-28)", () =>
        {
            var name = CsiProMax.Assistant.ScratchProgram.RunCopyName("FIXED 05-CHECK COLUMNS-00 1");
            Check(name == "FIXED 05-CHECK COLUMNS-00 1 (CSI ProMax run)", name);
            Check(CsiProMax.Assistant.ScratchProgram.IsOwnCopy("ETABS Plus v23.2.0 - " + name), "the run's ETABS window is its own");
            Check(CsiProMax.Assistant.ScratchProgram.IsOwnCopy("ETABS Plus v23.2.0 - cpm-field-test-da0d92"), "a field test's window is its own");
            Check(!CsiProMax.Assistant.ScratchProgram.IsOwnCopy("ETABS Plus v23.2.0 - FIXED 05-CHECK COLUMNS-00 1"), "the engineer's own ETABS is never the run's");
            Check(CsiProMax.Assistant.ScratchProgram.MayEnd(DateTime.Now, DateTime.Now.AddSeconds(-5), ["ETABS Plus v23.2.0 - " + name]), "the run's copy may be ended by the run");
            Check(CsiProMax.Assistant.ScratchDialogs.IsLogBox("WindowsForms10.EDIT.app.0.141b42a_r6_ad1", 0x0004 | 0x00200000), "a multi-line text box is the log");
            Check(!CsiProMax.Assistant.ScratchDialogs.IsLogBox("WindowsForms10.EDIT.app.0.141b42a_r6_ad1", 0x0080), "a one-line field is not");
            Check(!CsiProMax.Assistant.ScratchDialogs.IsLogBox("WindowsForms10.STATIC.app.0.141b42a_r6_ad1", 0x0004), "a label is not");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-run-copy-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            try
            {
                foreach (var f in new[] { name + ".EDB", name + ".$et", name + ".LOG", "FIXED 05-CHECK COLUMNS-00 1.e2k", "FIXED 05-CHECK COLUMNS-00 1.cpme" }) File.WriteAllText(Path.Combine(folder, f), "x");
                EngineRun.ClearCopy(folder, name);
                var left = Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(x => x).ToList();
                Check(left.SequenceEqual(new[] { "FIXED 05-CHECK COLUMNS-00 1.cpme", "FIXED 05-CHECK COLUMNS-00 1.e2k" }), "only the old copy's files go: " + string.Join(", ", left));
                EngineRun.ClearCopy(folder, "FIXED 05-CHECK COLUMNS-00 1");
                Check(Directory.GetFiles(folder).Length == 2, "a name without the run's mark is never cleared");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("run: no wait for steel connections ETABS said it has no combinations for, and a short one for a small model; the finished run's window goes with its model (the Run of W78r at the PC, 2027-01-02)", () =>
        {
            Check(EngineRun.NoConnectionCombos("ETABS: No design load combinations have been selected for steel connection design."), "ETABS's own words");
            Check(!EngineRun.NoConnectionCombos("No design load combinations have been selected for steel frame design."), "another design's box");
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            Check(!run.Contains("copy = window.Link.Info().File;", StringComparison.Ordinal) && CsiTools.ModelFileOf("/r/W78s (CSI ProMax run).$et", CsiProgram.Etabs).EndsWith("run).EDB", StringComparison.OrdinalIgnoreCase), "the program's working file is taken for the saved model");
            var pick = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Etabs/MenuCommand.cs"));
            Check(!pick.Contains("RootElement.FindAll", StringComparison.Ordinal), "the menu is looked for through every window of the desktop");
            Check(EngineRun.Designed(JsonNode.Parse("""{"designed":["steel","concrete"]}"""), "concrete") && EngineRun.Designed(JsonNode.Parse("""{"ran":["connection"]}"""), "connection")
                && !EngineRun.Designed(JsonNode.Parse("""{"designed":["steel"]}"""), "concrete"), "a design SAP2000 ran is not seen, and its interaction surfaces are not read");
            Check(EngineRun.ConnectionWait("/no/such file.EDB").TotalSeconds == 30, "a small model");
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            var load = page[page.IndexOf("async function workspaceLoad() {", StringComparison.Ordinal)..];
            Check(load.IndexOf("ran.win.close()", StringComparison.Ordinal) is > 0 and < 600, "the window of the run before stays open over the next model");
        });
        yield return ("run copy: one that someone saved after the run is kept under another name, never written over or removed (Ahmed works in one himself, 2027-01-02)", () =>
        {
            foreach (var ext in new[] { ".EDB", ".sdb", ".fdb" })
            {
                var folder = Path.Combine(Path.GetTempPath(), "cpm-run-theirs-" + Guid.NewGuid().ToString("N")[..6]);
                Directory.CreateDirectory(folder);
                try
                {
                    var name = CsiProMax.Assistant.ScratchProgram.RunCopyName("Tower");
                    var copy = Path.Combine(folder, name + ext);
                    string[] Files() => [.. Directory.GetFiles(folder).Select(f => Path.GetFileName(f)!)];
                    void Left() { File.WriteAllText(copy, "the run's"); File.WriteAllText(Path.ChangeExtension(copy, ".Y"), "results"); File.WriteAllText(EngineRun.AnalysedStampFile(folder, name), "s"); EngineRun.NoteLeft(copy); }
                    Check(EngineRun.KeepTheirs(copy, out var said) && said == "", "no copy yet");
                    Left();
                    Check(EngineRun.KeepTheirs(copy, out said) && said == "" && File.Exists(copy) && Files().Length == 4, "as the run left it: nothing is kept, and it is read again: " + said);
                    for (var turn = 1; turn <= 2; turn++) // twice within a minute: each has a name of its own
                    {
                        Left();
                        File.WriteAllText(copy, "work of turn " + turn);
                        Check(EngineRun.SavedSince(copy) is true, "another size is someone's save");
                        Check(EngineRun.KeepTheirs(copy, out said) && said.StartsWith("Someone saved Tower (CSI ProMax run)", StringComparison.Ordinal), said);
                        EngineRun.ClearCopy(folder, name);
                        var kept = Directory.GetFiles(folder, "Tower (kept *" + ext);
                        Check(kept.Length == turn && kept.Count(f => File.ReadAllText(f) == "work of turn " + turn) == 1 && kept.All(f => File.Exists(Path.ChangeExtension(f, ".Y"))), "kept with its results: " + string.Join(", ", Files()));
                        Check(!File.Exists(copy) && EngineRun.AnalysedStampOf(folder, name) is null && !CsiProMax.Assistant.ScratchProgram.IsOwnCopy(Path.GetFileName(kept[0])), "the run starts anew, and the kept file is never taken for the run's");
                    }
                    Left();
                    File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddMinutes(1));
                    Check(EngineRun.SavedSince(copy) is true, "the same size at another time is someone's save");
                    // Left by a version to 0.5.2, which noted nothing.
                    Left(); File.Delete(EngineRun.LeftFile(copy));
                    var had = Files().Length;
                    Check(EngineRun.SavedSince(copy) is null && EngineRun.KeepTheirs(copy, out said) && said.Contains("earlier version", StringComparison.Ordinal) && File.Exists(copy) && Files().Length == had + 1, "a copy is kept and the analysis stays: " + said);
                    File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddHours(1));
                    Check(EngineRun.SavedSince(copy) is true, "written an hour after the run's last note: someone's");
                    var own = Path.Combine(folder, "Tower" + ext); File.WriteAllText(own, "x");
                    Check(EngineRun.KeepTheirs(own, out said) && said == "" && File.Exists(own), "a file without the run's mark is not looked at");
                }
                finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
            }
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            var guard = run.IndexOf("if (!KeepTheirs(runCopy", StringComparison.Ordinal);
            Check(guard > 0 && guard < run.IndexOf("KeepAsBase(Path.Combine(folder, copyName!", StringComparison.Ordinal) && guard < run.IndexOf("in ClearCopy(", StringComparison.Ordinal), "looked at before the run moves or clears anything");
        });
        yield return ("run copy: the copy an earlier run of the same model left with its mesh is opened again, not imported anew (Ahmed's real model, 2026-11-28: 12.5 min of meshing)", () =>
        {
            var name = CsiProMax.Assistant.ScratchProgram.RunCopyName("FIXED 05-CHECK COLUMNS-00 1");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-run-mesh-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            try
            {
                var e2k = Path.Combine(folder, "FIXED 05-CHECK COLUMNS-00 1.e2k");
                File.WriteAllText(e2k, "$ File A saved 11/28/2026 5:10:06 PM\n$ STORIES\n  STORY \"L1\" HEIGHT 3\n");
                var model = new OfflineEtabs();
                var stamp = EngineRun.MeshStamp(e2k, model)!;
                File.WriteAllText(e2k, "$ File A saved 11/28/2026 6:00:00 PM\n$ STORIES\n  STORY \"L1\" HEIGHT 3\n");
                Check(EngineRun.MeshStamp(e2k, model) == stamp, "the file's saved-at line does not change the stamp");
                var copy = Path.Combine(folder, name + ".EDB");
                Check(EngineRun.MeshedCopy(folder, name, stamp, ".EDB") is null, "no copy yet");
                var started = DateTime.UtcNow;
                foreach (var f in new[] { name + ".EDB", name + ".Y07", name + ".msh" }) File.WriteAllText(Path.Combine(folder, f), "x");
                EngineRun.KeepMeshStamp(folder, name, stamp, copy, started);
                Check(!File.Exists(EngineRun.MeshStampFile(folder, name)), "no stamp before the program has started the analysis log");
                File.WriteAllText(Path.Combine(folder, name + ".LOG"), "B E G I N   A N A L Y S I S");
                EngineRun.KeepMeshStamp(folder, name, stamp, copy, started);
                Check(EngineRun.MeshedCopy(folder, name, stamp, ".EDB") == copy, "the meshed copy is found for the same model");
                File.WriteAllText(e2k, "$ File A saved\n$ STORIES\n  STORY \"L1\" HEIGHT 4\n");
                Check(EngineRun.MeshedCopy(folder, name, EngineRun.MeshStamp(e2k, model)!, ".EDB") is null, "a changed model is imported afresh");
                EngineRun.ClearCopy(folder, name, [copy, EngineRun.MeshStampFile(folder, name)]);
                var left = Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToList();
                Check(left.SequenceEqual(new[] { name + ".EDB", name + ".cpm-mesh", "FIXED 05-CHECK COLUMNS-00 1.e2k" }), "only the old results go: " + string.Join(", ", left));
                EngineRun.ClearCopy(folder, name);
                Check(Directory.GetFiles(folder).Length == 1, "a fresh copy clears the stamp with the rest");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("run copy: a model opened from the engineer's .EDB and not changed starts its run from a copy of that file, with its mesh (Ahmed 2026-11-28)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-run-seed-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            try
            {
                var edb = Path.Combine(folder, "Tower.EDB");
                File.WriteAllText(edb, "edb");
                var model = new CsiProMax.Model.StructuralModel { Title = "Tower" };
                model.OpenedFrom = new CsiProMax.Model.OpenedFromFile { Path = edb, WrittenUtc = File.GetLastWriteTimeUtc(edb), Stamp = CsiProMax.Model.ModelFile.Stamp(model) };
                Check(EngineRun.SourceToRunFrom(model, CsiProgram.Etabs) == edb, "unchanged: the .EDB is the start");
                var cpme = Path.Combine(folder, "Tower.cpme");
                CsiProMax.Model.ModelFile.Save(model, cpme);
                var back = CsiProMax.Model.ModelFile.Load(cpme);
                Check(EngineRun.SourceToRunFrom(back, CsiProgram.Etabs) == edb, "saved as .cpme and opened again: still the same model");
                Check(EngineRun.SourceToRunFrom(back, CsiProgram.Sap2000) is null, "never another program's file");
                back.Title = "Tower B";
                Check(EngineRun.SourceToRunFrom(back, CsiProgram.Etabs) is null, "a changed model goes in from its text file");
                File.SetLastWriteTimeUtc(edb, DateTime.UtcNow.AddHours(1));
                Check(EngineRun.SourceToRunFrom(model, CsiProgram.Etabs) is null, "an .EDB written since is not the model that was opened");
                Check(EngineRun.WhyAsText(model, CsiProgram.Etabs, []) is { } said && said.Contains("written by something else"), "and the run says why it goes in as text");
                // Two stamps at once never leave the model without its file (an unchanged .EDB went in as text, 2027-01-01).
                var from = model.OpenedFrom;
                var seen = 0;
                {
                    var stamps = Enumerable.Range(0, 2).Select(_ => Task.Run(() => { for (var n = 0; n < 40; n++) CsiProMax.Model.ModelFile.Stamp(model); })).ToArray();
                    while (!Task.WaitAll(stamps, 0)) if (!ReferenceEquals(model.OpenedFrom, from)) seen++;
                }
                Check(seen == 0 && ReferenceEquals(model.OpenedFrom, from), $"a stamp never takes the model's file off it, not even for a moment ({seen})");
                var copy = EngineRun.SeedCopy(edb, Path.Combine(folder, "Tower (CSI ProMax run).EDB"));
                Check(copy is not null && File.ReadAllText(copy) == "edb" && File.Exists(edb), "the run works on a copy; the engineer's file stays");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("run copy: an edited model goes into the meshed copy of the earlier state only where its tables differ, checked line by line (Ahmed 2026-11-28, Build it, with a check)", () =>
        {
            var target = new Dictionary<string, string> { ["Frame Assignments - Sections"] = "a,b\r\n1,W14\r\n", ["Area Assignments"] = "x\n1\n", ["Load Patterns"] = "p\nDEAD\n" };
            var old = new Dictionary<string, string> { ["Frame Assignments - Sections"] = "a,b\n1,W12\n", ["Area Assignments"] = "x\n1\n2\n", ["Load Patterns"] = "p\r\nDEAD\r\n" };
            var changed = MeshedDelta.Changed(target, old);
            Check(changed.SequenceEqual(["Area Assignments", "Frame Assignments - Sections"]), "only the changed tables: " + string.Join(", ", changed));
            Check(MeshedDelta.Changed(target, target).Count == 0, "nothing changed, nothing written");
            Check(MeshedDelta.Changed(target, new Dictionary<string, string>(target) { ["Joint Masses"] = "m\n" }).Contains("Joint Masses"), "a table only one of them has counts as changed");
            Check(MeshedDelta.NeverWritten(CsiProgram.Sap2000, "Load Pattern Definitions") && !MeshedDelta.NeverWritten(CsiProgram.Etabs, "Load Pattern Definitions"), "SAP2000's pattern table is never written back");
            var a = "$ File C:\\a\\x.e2k saved 11/28/2026 9:00:00 PM\r\nSTORY \"L1\"  HEIGHT 3\r\n\r\nLINE \"B1\" BEAM \"1\" \"2\"\r\n";
            var b = "$ File C:\\b\\y.e2k saved 11/28/2026 9:05:00 PM\nSTORY \"L1\"  HEIGHT 3  \nLINE \"B1\" BEAM \"1\" \"2\"\n";
            Check(MeshedDelta.Normal(a) == MeshedDelta.Normal(b), "the file line, line ends and blank lines do not count");
            var c = b.Replace("HEIGHT 3", "HEIGHT 3.5");
            Check(MeshedDelta.Normal(a) != MeshedDelta.Normal(c), "a changed value does");
            var said = MeshedDelta.Differences(a, c);
            Check(said.Any(l => l.Contains("HEIGHT 3.5") && l.StartsWith("meshed copy only")), "the report names the line: " + string.Join(" / ", said));
            Check(MeshedDelta.BaseFile("F", "Tower (CSI ProMax run)", ".EDB").EndsWith("Tower (CSI ProMax run) mesh base.EDB"), "the base is never the copy's own name");
        });
        yield return ("run results: a large model's joint and member results are read for its envelope combinations only, the rest for every case and combination (Ahmed 2026-11-29)", () =>
        {
            var env = new CsiProMax.Model.LoadCombo { Name = "ULS ENV", Lines = [["TYPE", "\"Envelope\""], ["LOADCOMBO", "\"ULS1\"", "SF", "1"]] };
            var add = new CsiProMax.Model.LoadCombo { Name = "ULS1", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"Dead\"", "SF", "1.4"]] };
            Check(Pack.IsEnvelope(env) && !Pack.IsEnvelope(add), "an envelope combination is told from its TYPE");
            var link = new MemoryEtabs { ModelFile = @"C:\Jobs\Tower\Tower.EDB" };
            link.AddFrame(0, 0, 0, 0, 0, 3.2, "C500x500");
            link.ResultTables["Story Drifts"] = new(["Story", "Output Case", "Drift"], [["Story1", "Dead", "0.001"]]);
            link.ResultTables["Joint Displacements"] = new(["Story", "Label", "UniqueName", "Output Case", "Ux", "Uy", "Uz"], [["Story1", "1", "1", "ULS ENV", "0.1", "0", "0"]]);
            var asked = new AskedFor(link);
            var built = Pack.Build(asked, [], [], [], null, null, objectCombos: ["ULS ENV"]);
            var tables = (JsonObject)built.Content["tables"]!;
            Check(tables.ContainsKey("Joint Displacements") && tables.ContainsKey("Story Drifts"), "both are in the pack");
            Check(asked.Asked.TryGetValue("Joint Displacements", out var j) && j == "|ULS ENV", "the joint table for the envelope combination only: " + j);
            Check(asked.Asked.TryGetValue("Story Drifts", out var d) && d == string.Join(",", link.LoadCases()) + "|" + string.Join(",", link.Combos()), "the story table for every case and combination: " + d);
            Check((built.Content["manifest"]!["object_results_for"] as JsonArray)!.Single()!.GetValue<string>() == "ULS ENV", "the pack says which");
            var none = new AskedFor(link);
            var bare = Pack.Build(none, [], [], [], null, null, objectCombos: []);
            Check(!((JsonObject)bare.Content["tables"]!).ContainsKey("Joint Displacements") && !none.Asked.ContainsKey("Joint Displacements"), "no envelope combination: no joint and member tables, never all of them");
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            // Ahmed 2026-11-29 14:19: the Engine run reads joint and member results for the load cases only (by the
            // numeric results calls); the combinations are built from them next.
            var cases = new AskedFor(link);
            var byCases = Pack.Build(cases, [], [], [], null, null, objectCasesOnly: true);
            Check(cases.Asked.TryGetValue("Joint Displacements", out var c) && c == string.Join(",", link.LoadCases()) + "|", "the joint table for the load cases only: " + c);
            Check(byCases.Content["manifest"]!["object_results_for"]!.GetValue<string>() == "load cases", "the pack says so");
            Check(run.Contains("objectCasesOnly: need > 0 && !CheckLoss") && run.Contains("new NumericResults.Writer("), "the Engine run of a large model reads the load cases by numbers");
        });

        yield return ("run results: the run's packs, one after the other, take the same review comments (\"The node already has a parent\" stopped the timed Run, 2026-12-23)", () =>
        {
            var m = new MemoryEtabs();
            m.AddFrame(0, 0, 0, 0, 0, 3, "C1");
            foreach (var comments in new[] { new System.Text.Json.Nodes.JsonArray(), new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["text"] = "Check this column" }) })
                for (var i = 0; i < 3; i++)
                    Check(((System.Text.Json.Nodes.JsonArray)Pack.Build(m, [], [], [], null, comments, zip: false).Content["comments"]!).Count == comments.Count, "each pack has the comments");
        });
        yield return ("numeric results: the program's numbers are asked for in its units set again, never a thousand times too small (a model opened after another, the large Run of 2027-01-01)", () =>
        {
            var model = new ETABSv1.NumFakeModel();
            model.Results.Scale = 0.001;
            var link = new WrappedApi(new MemoryEtabs(), new CsiProMax.Assistant.Etabs.EtabsApi(model, typeof(ETABSv1.cNumSapModel)));
            var u1 = NumericResults.Call(link, "JointDispl", "DEAD").Numbers.First(n => n.Name == "U1").Values;
            Check(u1[0] == 0.5 && u1[1] == -0.25, "the program's own displacements: " + string.Join(", ", u1));
            var com = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Etabs/ComEtabs.cs"));
            Check(com.Contains("UnitsAgain(m); done.SetResult(body(m))") && com.Contains("IsLong(what) ||"), "and every other call to the program, the first after an opening too");
            // Not before a table, which has units of its own: 2.3 s of the large building's every table (Ahmed 2027-01-01).
            foreach (var (what, by) in new[] { ("read a table", false), ("list the tables", false), ("read the fields of a table", false), ("list the load cases", false), ("list the load combinations", false), ("read JointDispl for DEAD", false), ("read a table for editing", true), ("read the joints", true), ("change a section", true), ("open the model", true) })
                Check(CsiProMax.Assistant.Etabs.ComEtabs.ByUnits(what) == by, what);
        });
        yield return ("numeric results: results an older version kept a thousand times too small are known by the frames' stations and not shown (2027-01-01)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-numeric-small-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                void Of(string name, double length, string units)
                {
                    var at = Path.Combine(folder, name);
                    Directory.CreateDirectory(at);
                    var read = new NumericResults.Read { Rows = 2 };
                    read.Texts.Add(("Obj", ["1", "1"])); read.Texts.Add(("Elm", ["1", "1"])); read.Texts.Add(("StepType", ["", ""]));
                    foreach (var n in new[] { "ObjSta", "ElmSta", "StepNum", "P", "V2", "V3", "T", "M2", "M3" }) read.Numbers.Add((n, n.EndsWith("Sta") ? [0, length] : [1, 2]));
                    NumericResults.Keep(at, "FrameForce", 0, read);
                    File.WriteAllText(Path.Combine(at, NumericResults.ReadingFile), "{\"stamp\":\"S\"," + units + "\"cases\":[\"DEAD\"]}");
                    File.WriteAllText(Path.Combine(at, "index.json"), "{\"stamp\":\"S\",\"cases\":[\"DEAD\"],\"calls\":[\"FrameForce\"],\"complete\":true}");
                }
                Of("wrong", 0.0058, ""); Of("large", 5800, ""); Of("right", 5.8, ""); Of("new", 0.0058, "\"units\":\"set again\",");
                Check(NumericResults.Thousandth(Path.Combine(folder, "wrong"), 6), "a 6 m frame whose furthest station is 0.0058");
                Check(NumericResults.Thousandth(Path.Combine(folder, "large"), 6), "and one at 5,800");
                Check(!NumericResults.Thousandth(Path.Combine(folder, "right"), 6), "the right ones are shown");
                Check(!NumericResults.Thousandth(Path.Combine(folder, "new"), 6), "what this version reads is not doubted");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("numeric results: a call the program is too slow for is left, and the others wait until it answers again (the large Run of 2027-01-01 lost 432 reads to one)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-numeric-slow-" + Guid.NewGuid().ToString("N")[..6]);
            var had = NumericResults.Writer.AskAgain;
            try
            {
                NumericResults.Writer.AskAgain = TimeSpan.FromMilliseconds(1);
                var link = new SlowOnce(new MemoryEtabs(), new CsiProMax.Assistant.Etabs.EtabsApi(new ETABSv1.NumFakeModel(), typeof(ETABSv1.cNumSapModel)), "JointDispl", "LIVE");
                string[] cases = ["DEAD", "LIVE", "WX", "WY"];
                var w = new NumericResults.Writer(folder, "S", cases, _ => { });
                w.Probe(link, ["JointDispl", "AreaForceShell"]);
                var said = new List<string>();
                w.Finish(link, said);
                Check(link.Asked == 1, "the slow call is asked once: " + link.Asked);
                Check(Enumerable.Range(0, cases.Length).All(i => File.Exists(Path.Combine(folder, "AreaForceShell", i + ".bin"))), "the other call is read for every load case: " + string.Join(" / ", said));
                Check(said.Any(s => s.Contains("JointDispl was not asked again")), "the report says so: " + string.Join(" / ", said));
            }
            finally { NumericResults.Writer.AskAgain = had; try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("run results: a large model's story, modal and design tables come first and are shown while its joint and member tables are read (Ahmed 2026-11-28)", () =>
        {
            Check(Pack.Quick("Story Drifts") && Pack.Quick("Modal Participating Mass Ratios") && Pack.Quick("Base Reactions"), "a row a story, mode or case: first");
            Check(!Pack.Quick("Joint Displacements") && !Pack.Quick("Element Forces - Columns"), "a row a joint or member: after");
            Check(!Pack.Quick("Story Stiffness") && Pack.UsualTables.Contains("Story Stiffness"), "the slow one of the story tables: after, but still read");
            var pack = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/Pack.cs"));
            Check(pack.Contains("if (withTables && !quick) AddEverything(") && pack.Contains("if (quick) manifest[\"partial\"] = true;"), "the first pack reads only the quick tables and says it is partial");
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            Check(run.Contains("quick: true);") && run.Contains("o[\"first_pack\"] = Pack.ForWindow(_first)"), "the run hands the first results to the page while it reads the rest");
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains("if (st.first_pack && !st.done && !st.model_changed)"), "the page shows them at once");
            // Both run windows, ETABS's own too: it took the first results and showed nothing of them until 2026-12-31.
            foreach (var window in new[] { "async function engineMonitor(", "async function etnMonitor(" })
                Check(page[page.IndexOf(window)..][..page[page.IndexOf(window)..].IndexOf("engineFinish(st, ask, what);")].Contains("engineFirst(st, what);"), window + " shows the first results");
            Check(run.Contains("Pack.Reading = what => mon.Progress(\"results\", what);") && run.Contains("finally { oneRead?.Dispose(); Pack.Reading = null;"), "the run window names the table being read");
            var mon = new RunMonitor(CsiProgram.Etabs);
            mon.Begin("results");
            mon.Progress("results", "reading Joint Displacements (12 tables read in 3.0 min)");
            Check(mon.All.First(s => s.Key == "results").Detail.Contains("Joint Displacements"), "the step says the table");
            mon.End("results");
            mon.Progress("results", "late");
            Check(mon.All.First(s => s.Key == "results").Detail != "late", "an ended step keeps its own detail");
        });
        yield return ("run results: a large model's joint and member results are read when they are shown, a load case at a time, so the program closes and frees its licence after the analysis (Ahmed 2026-11-28)", () =>
        {
            Check(Pack.Later(new TableName("Joint Displacements", "Joint Displacements", false)) && Pack.Later(new TableName("Element Forces - Area Shells", "Element Forces - Area Shells", false))
                && Pack.Later(new TableName("Element Forces - Columns", "Element Forces - Columns", false)), "a row a joint, member or element: read when shown");
            Check(!Pack.Later(new TableName("Story Drifts", "Story Drifts", false)) && !Pack.Later(new TableName("Base Reactions", "Base Reactions", false))
                && !Pack.Later(new TableName("Modal Participating Mass Ratios", "Modal Participating Mass Ratios", false)), "story, base and modal tables come with the run");
            Check(!Pack.Later(new TableName("Concrete Column PMM Envelope - ACI 318-19", "Concrete Column PMM Envelope - ACI 318-19", false)) && !Pack.Later(new TableName("Objects and Elements - Shells", "Objects and Elements - Shells", false))
                && !Pack.Later(new TableName("Joint Loads Assignments - Force", "Joint Loads Assignments - Force", false)), "design, the mesh and load inputs come with the run");
            var link = new MemoryEtabs { ModelFile = @"C:\Jobs\Tower\Tower.EDB" };
            link.AddFrame(0, 0, 0, 0, 0, 3.2, "C500x500");
            link.Locked = true;
            link.ResultTables["Story Drifts"] = new(["Story", "Output Case", "Drift"], [["Story1", "Dead", "0.001"]]);
            link.ResultTables["Joint Displacements"] = new(["Story", "Label", "UniqueName", "Output Case", "Ux", "Uy", "Uz"], [["Story1", "1", "1", "Dead", "0.1", "0", "0"]]);
            var built = Pack.Build(link, [], [], [], null, null, later: Pack.Later);
            var tables = (JsonObject)built.Content["tables"]!;
            Check(!tables.ContainsKey("Joint Displacements") && tables.ContainsKey("Story Drifts"), "the joint table is not read with the run; the story table is");
            Check((built.Content["manifest"]!["deferred"] as JsonArray)!.Any(n => n!.GetValue<string>() == "Joint Displacements"), "the pack names it, for the Viewer to ask for");
            var notes = new List<string>();
            var later = Pack.ReadLater(link, ["Joint Displacements"], ["Dead"], [], notes);
            Check((later["Joint Displacements"]!["rows"] as JsonArray)!.Count == 1, "read for the case shown");
            var whole = Pack.Build(link, [], [], [], null, null);
            Check(((JsonObject)whole.Content["tables"]!).ContainsKey("Joint Displacements") && whole.Content["manifest"]!["deferred"] is null, "without it, everything is read as before");
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            Check(run.Contains("var readLater = need > 0 && LaterOnLarge && !CheckLoss && WhileOpen is null;") && run.Contains("later: numericCalls.Count > 0 ? ByNumbers : readLater ? Pack.Later : null") && run.Contains("if (need > 0 && !CheckLoss && copyName is not null"), "a large model's run reads them later only when turned on; the field test's completeness check still reads everything");
            Check(run.Contains("public static bool LaterOnLarge { get; set; }\n"), "off: every result is read with the run (Ahmed 2026-11-29)");
            Check(run.Contains("if (need > 0 && !readLater &&"), "no helper windows (each a copy of the run's files) when they are read later");
            Check(run.Contains("_laterIdle.Change(LaterIdle, Timeout.InfiniteTimeSpan);") && run.Contains("CloseLater();\n            if (!Check("), "the program opened to read them closes when idle, and before a new run");
            var host = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Panel/Host/ModelView.cs"));
            Check(host.Contains("EngineRun.Later(model, names, cases, Flag(\"kept\"), columns)"), "the page asks through POST run {\"later\"}");
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains(": {later: names, cases: [c], columns: true})") && page.Contains("function laterEnsure()") && page.Contains("laterEnsure();\n  if (waiting) return;"), "the page asks for the case it shows");
            Check(page.Contains("{later: names, cases: [c], kept: true, columns: true}") && page.Contains("later.rows + later.largest > laterRowsMost") && run.Contains("if (live && keptOnly && _early is null) return") && run.IndexOf("if (keptOnly) return", StringComparison.Ordinal) is > 0 and var ahead && ahead < run.IndexOf("LaterWork(program, model, folder, copyName, copy, names, cases)", StringComparison.Ordinal), "the other load cases are read ahead, within a limit, and no program is opened for it (Ahmed 2026-12-31)");
            Check(page.Contains("\" - no results: \" + laterWhy(res.mode, res.case)"), "a load case the run kept no results of says why in the view's title (Ahmed 2026-12-31)");
            Check(page.Contains("program === \"sap2000\" ? sapOpt(\"Sound\") : etoMisc(\"AniSound\")") && page.Contains("moving = true; animSound(now);"), "a mode shape's animation has its sound when the option is on");
            Check(run.Contains("var oneRead = need > 0 ? CsiProMax.Assistant.Etabs.PackSession.Start(window.Link) : null;") && run.Contains("finally { oneRead?.Dispose();"), "the first tables are read once, not again for the full pack (Ahmed's run 2026-11-29)");
            Check(page.Contains("const modelLocked = () => !!engine.res || !!engine.running || !!hm.userLock;") && page.Contains("on('[data-act=\"eng:clear\"]', modelLocked());")
                && page.Contains("engineWaits(j.waiting);") && page.Contains("const on = !waiting;") && page.Contains("engine.running = on;") && page.Contains("if (!(hm.userLock || engine.running) || !etnChanges(tool, args)) return false;"), "the model shows locked while it runs and with its results (Ahmed 2026-11-29)");
        });
        yield return ("save: a model is saved beside the window's thread, nothing else starts meanwhile, and the window closes after it (F126, 2027-01-02)", () =>
        {
            string Host(string name) => File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Panel/Host", name)).Replace("\r\n", "\n");
            Check(Host("ModelView.cs").Contains("tool is \"save_model\" or \"save_model_as\" ? dispatcher.InvokeAsideAsync(Do) : dispatcher.InvokeAsync(Do)"), "the page's save goes beside the window's thread");
            Check(Host("EtabsDispatcher.cs").Split("if (_aside) { _behind.Enqueue(Turn); return; }").Length == 3, "every other piece of work waits for it");
            Check(Host("MainWindow.cs").Contains("if (!CsiProMax.App.Dispatcher.IsAside) return; e.Cancel = true;"), "the window waits for the save before it closes");
        });
        yield return ("run results: F6 and the other result forms begin with a case that was run, in SAP2000, ETABS and SAFE (F127, 2027-01-02)", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            var from = page.IndexOf("function casesNotRun() {", StringComparison.Ordinal); var to = page.IndexOf("const laterLike = ", from, StringComparison.Ordinal);
            var said = SpectrumFormCurveTests.Node("let P; const allCombos = () => [\"C1\"], later = {modes: new Set()};\n" + page[from..to] + """
                const cases = ["MODAL", "DEAD", "Live"], row = (c, s) => [c, s], table = s => ({"Load Case Definitions": {fields: ["Case", "CaseStatus"], rows: [row("MODAL", s), row("DEAD", "Finished"), row("Live", "Finished")]}});
                const out = []; for (const p of [{tables: table("Not Run"), manifest: {}}, {tables: table("Finished"), manifest: {}}, {tables: {}, manifest: {cases_without_results: ["MODAL"]}}, {tables: {}, manifest: {cases_without_results: cases}}]) { P = {...p, model: {load_cases: cases}}; out.push(laterCases().join(",")); }
                console.log(out.join("|"));
                """);
            Check(said.Trim() == "DEAD,Live,C1|MODAL,DEAD,Live,C1|DEAD,Live,C1|MODAL,DEAD,Live,C1", said);
        });
        yield return ("run results: Save As gives the new name without results, as ETABS does, and the first file keeps its own (Ahmed 2027-01-02)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-run-saveas-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            try
            {
                StructuralModel Made() => Templates.ConcreteFrame("Tower", [6, 6], [5, 5], 3, 3.2, 2, 3);
                string At(string name) => Path.Combine(folder, name + ".e2k");
                bool Has(string name) => File.Exists(Path.Combine(folder, name + ".cpmx"));
                var o = new OfflineEtabs();
                string? Shown() => EngineRun.Saved(o, () => CsiProMax.Model.ModelFile.Stamp(o.Model))["pack_file"]?.ToString() is { } f ? Path.GetFileNameWithoutExtension(f) : null;
                o.Replace(Made(), At("A"));
                File.WriteAllBytes(Path.Combine(folder, "A.cpmx"), Pack.ZipOf(new System.Text.Json.Nodes.JsonObject
                {
                    ["manifest"] = new System.Text.Json.Nodes.JsonObject { ["model_stamp"] = CsiProMax.Model.ModelFile.Stamp(o.Model) }, ["model"] = new System.Text.Json.Nodes.JsonObject(),
                    ["comments"] = new System.Text.Json.Nodes.JsonArray(), ["tables"] = new System.Text.Json.Nodes.JsonObject(),
                }));
                Check(Shown() == "A", "A has its results");
                o.SaveAs(At("D"));
                var said = EngineRun.Changed(o);
                Check(!said["kept"]!.GetValue<bool>() && said["removed"]!.ToString() == "" && Shown() is null && Has("A") && !Has("D"), $"D is open without results, and nothing is removed ({said.ToJsonString()})");
                Check(!EngineRun.Changed(o)["kept"]!.GetValue<bool>(), "and stays so");
                o.Replace(Made(), At("A")); Check(Shown() == "A", "A is opened again with its own");
                EngineRun.Unlock(o);
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        // The PC's test of 2027-01-02: a copy of the open model, with a run of its own, lost its results when it was opened.
        yield return ("run results: opening another file never removes a result file, also when it is a copy of the open one and a slow look at the first is still going; a change removes its own only", () =>
        {
            foreach (var target in new[] { "etabs", "sap2000", "safe" })
            {
                var folder = Path.Combine(Path.GetTempPath(), "cpm-run-copies-" + Guid.NewGuid().ToString("N")[..6]);
                Directory.CreateDirectory(folder);
                try
                {
                    StructuralModel Made(string title) { var m = Templates.ConcreteFrame(title, [6, 6], [5, 5], 3, 3.2, 2, 3); m.Target = target; return m; }
                    string At(string name) => Path.Combine(folder, name + ".e2k");
                    void Pack_(string name, StructuralModel m)
                    {
                        var made = new System.Text.Json.Nodes.JsonObject
                        {
                            ["manifest"] = new System.Text.Json.Nodes.JsonObject { ["model_stamp"] = CsiProMax.Model.ModelFile.Stamp(m), ["of"] = name }, ["model"] = new System.Text.Json.Nodes.JsonObject(),
                            ["comments"] = new System.Text.Json.Nodes.JsonArray(), ["tables"] = new System.Text.Json.Nodes.JsonObject(),
                        };
                        File.WriteAllBytes(Path.Combine(folder, name + ".cpmx"), Pack.ZipOf(made)); File.WriteAllText(Path.Combine(folder, name + " viewer.html"), "page");
                    }
                    bool Has(string name) => File.Exists(Path.Combine(folder, name + ".cpmx")) && File.Exists(Path.Combine(folder, name + " viewer.html"));
                    Pack_("A", Made("Tower")); Pack_("B", Made("Tower")); Pack_("C", Made("Other"));
                    var o = new OfflineEtabs();
                    string? Shown() => EngineRun.Saved(o, () => CsiProMax.Model.ModelFile.Stamp(o.Model))["pack_file"]?.ToString() is { } f ? Path.GetFileNameWithoutExtension(f) : null;
                    // one after the other
                    o.Replace(Made("Tower"), At("A")); Check(Shown() == "A", target + ": A opens with its results");
                    o.Replace(Made("Tower"), At("B"));
                    var said = EngineRun.Changed(o);
                    Check(!said["kept"]!.GetValue<bool>() && said["opened"]!.GetValue<bool>(), target + ": A's results are not left on its copy: " + said.ToJsonString());
                    Check(EngineRun.Changed(o)["opened"]!.GetValue<bool>(), target + ": the page, asking after the window did, is told the same");
                    Check(Shown() == "B" && EngineRun.Changed(o)["kept"]!.GetValue<bool>(), target + ": B's own are shown");
                    // looks at the model still going while the next file is opened, as the window and its page ask at once
                    for (var i = 0; i < 40; i++)
                    {
                        var name = i % 3 == 0 ? "C" : i % 2 == 0 ? "A" : "B";
                        var looks = Enumerable.Range(0, 3).Select(_ => Task.Run(() => EngineRun.Changed(o))).ToArray();
                        o.Replace(Made(name == "C" ? "Other" : "Tower"), At(name));
                        looks = [.. looks, Task.Run(() => EngineRun.Changed(o))];
                        var shown = Shown();
                        Task.WaitAll(looks);
                        Check(Has("A") && Has("B") && Has("C"), $"{target}: opening {name} ({i}) removed {(Has("A") ? Has("B") ? "C" : "B" : "A")}");
                        Check((shown ?? Shown()) == name, $"{target}: {name} ({i}) shows its own results, not {shown}");
                    }
                    // opened again after a change outside: nothing is removed either
                    o.Replace(Made("Tower"), At("A")); Check(Shown() == "A", "A again");
                    o.Replace(Made("Changed outside"), At("A")); EngineRun.Changed(o);
                    Check(Has("A") && Shown() is null, target + ": a file changed elsewhere keeps its result file and is shown without it");
                    // A change takes the results off the model and leaves their files; Undo shows them again, and a design setting leaves the analysis's (F21, 2027-01-02).
                    o.Replace(Made("Tower"), At("B")); Check(Shown() == "B", "B again");
                    o.Edit(m => m.Stories[^1].Height += 1);
                    Check(EngineRun.Changed(o)["aside"]!.GetValue<bool>() && Has("B") && Shown() is null, target + ": a changed model has no results, and their files stay");
                    o.GoSteps(true, 1);
                    Check(Shown() == "B" && EngineRun.Changed(o)["kept"]!.GetValue<bool>(), target + ": Undo shows them again");
                    o.Edit(m => (m.LineAssigns[0].Tables ??= [])["Concrete Beam Overwrites - ACI 318-19"] = [new() { ["DesignSect"] = "X" }]);
                    Check(EngineRun.Changed(o) is var set && set["kept"]!.GetValue<bool>() && set["design_changed"]!.GetValue<bool>(), target + ": a design section leaves the analysis's results");
                    o.Edit(m => m.Stories[^1].Height += 1); EngineRun.Changed(o); o.GoSteps(true, 1);
                    Check(EngineRun.Saved(o, () => null) is var back && back["pack_file"]!.ToString().EndsWith("B.cpmx") && back["design_changed"]!.GetValue<bool>(), target + ": shown again without the design's");
                    // Saved with the change: they are of no model any more, and no other file's go with them.
                    o.Edit(m => m.Stories[^1].Height += 1); EngineRun.Changed(o); o.SaveAs(At("B"));
                    Check(!Has("B") && Has("A") && Has("C"), target + ": a save over the file takes only B's");
                    EngineRun.Unlock(o);
                }
                finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
            }
        });
        yield return ("run results: a Run takes away the earlier analysis of its own model only, never that of the model run before it in the window (the PC's test, 2027-01-02)", () =>
        {
            const string copy = @"/models/S1w run/S1w (CSI ProMax run).sdb";
            Check(!EngineRun.SameRun(copy, false) && EngineRun.SameRun(copy, true) && EngineRun.SameRun("/t/cpm-field-test-1.EDB", false), "another model's analysis stays");
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            Check(!run.Contains("before = _analysedFile;") && run.Split("before = Replaced(); _analysedModel = _model; _analysedOpens = _startOpens; _analysedOf = _startFile;").Length == 3
                && run.Contains("_analysedOpens == _startOpens && string.Equals(_analysedOf, _startFile"), "asked before both of the places that take files away: the same opening and the same file");
        });
        yield return ("run results: an analysed copy of the same model is read again with no new analysis, and the pack keeps the model's stamp so the model opens again locked with its results (Ahmed 2026-11-28)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-run-kept-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            try
            {
                const string copy = "Tower (CSI ProMax run)";
                Check(EngineRun.AnalysedStampOf(folder, copy) is null, "no analysis said yet");
                EngineRun.KeepAnalysedStamp(folder, copy, "ABC");
                Check(EngineRun.AnalysedStampOf(folder, copy) == "ABC", "the finished analysis is said with its model's stamp");
                EngineRun.ForgetAnalysed(folder, copy);
                Check(EngineRun.AnalysedStampOf(folder, copy) is null, "Unlock or a failed analysis forgets it");

                var pack = Path.Combine(folder, "Tower.cpmx");
                var content = new System.Text.Json.Nodes.JsonObject
                {
                    ["manifest"] = new System.Text.Json.Nodes.JsonObject { ["model_stamp"] = "S1" }, ["model"] = new System.Text.Json.Nodes.JsonObject(),
                    ["comments"] = new System.Text.Json.Nodes.JsonArray(), ["tables"] = new System.Text.Json.Nodes.JsonObject(),
                };
                File.WriteAllBytes(pack, Pack.ZipOf(content));
                Check(EngineRun.PackStamp(pack) == "S1", "the pack's stamp is read from its manifest alone");
                content["manifest"] = new System.Text.Json.Nodes.JsonObject();
                File.WriteAllBytes(pack, Pack.ZipOf(content));
                Check(EngineRun.PackStamp(pack) is null, "a pack with no stamp is of no known state of the model");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }

            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            Check(run.Contains("modelStamp: _startStamp"), "the run's pack keeps the stamp of the model that ran");
            Check(run.Contains("var analysedCopy = meshed is not null && stamp is not null && AnalysedStampOf(folder, copyName!) == stamp;")
                && run.Contains("if (copyName is not null && !analysedCopy) foreach (var line in ClearCopy("), "an analysed copy keeps its result files");
            Check(run.Contains("if (analysedCopy && mustAnalyse && Locked(window.Link))"), "read again only while the program still has it locked");
            Check(run.Contains("try { ForgetAnalysed(folder, copyName); }"), "Unlock Model analyses afresh next time");
            Check(run.Contains("if (now is not null && now == was)"), "a save of the model that ran keeps its results");
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains("if (!engine.res) { engineAskSaved(pack); return pack; }") && page.Contains("enginePost({saved: true})"), "the page asks for the kept results when the model has none on it");
            // The Engine's menus were grey after a large Run: the model's own manifest stood in place of the run's list (PC, 2027-01-01, faults 15 and 16).
            Check(page.Contains("deferred: (engine.res.manifest || {}).deferred"), "the results read when they are shown are named on the model too");
            Check(page.Contains("enginePost({changed: true}).then(j => {") && page.Contains("if (!(j && j.kept)) return gone(!!(j && j.opened));"), "the page keeps them when the model is still the one that ran");
            Check(File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Panel/Host/ModelView.cs")).Contains("EngineRun.Saved(model,"), "the window answers it");
        });
        yield return ("run copy: SAP2000's edited model goes in whole, never by changed tables into the earlier run's file (SAP2000 24 lost every result, issue #802, 2026-12-23)", () =>
        {
            Check(!MeshedDelta.For(CsiProgram.Sap2000), "SAP2000 takes no base");
            Check(MeshedDelta.For(CsiProgram.Etabs) && MeshedDelta.For(CsiProgram.Safe), "ETABS and SAFE keep theirs");
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            var off = run.IndexOf("if (!MeshedDelta.For(program)) meshBase = null;", StringComparison.Ordinal);
            Check(off > 0 && off < run.IndexOf("KeepAsBase(Path.Combine(folder, copyName!", StringComparison.Ordinal), "asked before the earlier copy is kept aside");
        });
        yield return ("run copy: the meshed copy of an edited model is kept aside as the base, and an edited .EDB-opened model takes its .EDB as the base (Ahmed 2026-11-28)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-run-base-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            try
            {
                var copy = Path.Combine(folder, "Tower (CSI ProMax run).EDB");
                var stamp = EngineRun.MeshStampFile(folder, "Tower (CSI ProMax run)");
                var baseFile = MeshedDelta.BaseFile(folder, "Tower (CSI ProMax run)", ".EDB");
                File.WriteAllText(copy, "meshed");
                Check(!EngineRun.KeepAsBase(copy, stamp, baseFile) && File.Exists(copy), "a copy with no stamp (its run never finished meshing) is not a base");
                File.WriteAllText(stamp, "old");
                Check(EngineRun.KeepAsBase(copy, stamp, baseFile) && File.ReadAllText(baseFile) == "meshed" && !File.Exists(copy), "moved aside");
                foreach (var line in EngineRun.ClearCopy(folder, "Tower (CSI ProMax run)")) { }
                Check(File.Exists(baseFile), "clearing the copy's files leaves the base");
                File.WriteAllText(Path.Combine(folder, "Tower (CSI ProMax run) mesh base.LOG"), "log");
                MeshedDelta.Remove(baseFile);
                Check(!Directory.EnumerateFiles(folder, "*mesh base*").Any(), "the base and its files go after the run");

                var edb = Path.Combine(folder, "Tower.EDB");
                File.WriteAllText(edb, "edb");
                var model = new CsiProMax.Model.StructuralModel { Title = "Tower" };
                model.OpenedFrom = new CsiProMax.Model.OpenedFromFile { Path = edb, WrittenUtc = File.GetLastWriteTimeUtc(edb), Stamp = CsiProMax.Model.ModelFile.Stamp(model) };
                Check(EngineRun.EditedSource(model, CsiProgram.Etabs) is null, "unchanged: not an edit");
                model.Title = "Tower B";
                Check(EngineRun.EditedSource(model, CsiProgram.Etabs) == edb, "edited: its .EDB is the base");
                Check(EngineRun.EditedSource(model, CsiProgram.Sap2000) is null, "never another program's file");
                File.SetLastWriteTimeUtc(edb, DateTime.UtcNow.AddHours(1));
                Check(EngineRun.EditedSource(model, CsiProgram.Etabs) is null, "an .EDB written since is not the one opened");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("run speed: the run's program and every process below it (its solver) are told not to be slowed by Windows (Ahmed's real model, 2026-11-28: every stage about twice as slow minimised)", () =>
        {
            var tree = new List<(int Id, int Parent)> { (10, 1), (20, 10), (30, 20), (40, 99), (50, 10), (10, 10) };
            var below = CsiProMax.Assistant.Field.FullSpeed.Descendants(10, tree);
            Check(below.OrderBy(x => x).SequenceEqual([20, 30, 50]), "children and grandchildren, nothing else: " + string.Join(",", below));
            Check(CsiProMax.Assistant.Field.FullSpeed.Descendants(40, tree).Count == 0, "no children");
            var (control, state) = CsiProMax.Assistant.Field.FullSpeed.Settings;
            Check((control & 0x1) != 0 && state == 0, "speed throttling taken in hand and turned off, not left to Windows");
            Check(CsiProMax.Assistant.Field.FullSpeed.Tree(0).Count == 0, "no process, nothing told");
            Check(CsiProMax.Assistant.Field.FullSpeed.Priority == System.Diagnostics.ProcessPriorityClass.AboveNormal, "the run gets above-normal priority, never High (Ahmed 2026-11-28 23:34)");
            var engine = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            Check(System.Text.RegularExpressions.Regex.Matches(engine, "FullSpeedLines\\(").Count >= 3, "told at the start and as each new process appears");
            Check(CsiProMax.Assistant.Field.FullSpeed.AwakeFlags == 0x80000003u, "the run holds the PC and its screen awake, as a video player does (Ahmed 2026-11-28 23:37)");
            using (CsiProMax.Assistant.Field.FullSpeed.Awake()) { }
            Check(engine.Contains("using var awake = CsiProMax.Assistant.Field.FullSpeed.Awake();"), "held for the whole run");
        });
        yield return ("run window: the program's status bar is shown and counts as hearing from it, before any log (Ahmed's real model, 2026-11-28)", () =>
        {
            var at = new DateTime(2026, 11, 28, 12, 0, 0);
            var mon = new RunMonitor(CsiProgram.Etabs, () => at);
            at = at.AddMinutes(5);
            mon.Status("Creating Analysis Model - elements - shells - LVL 02-TOC");
            var j = mon.Json();
            Check(j["status_text"]!.GetValue<string>().StartsWith("Creating Analysis Model"), "status text");
            Check(j["last_heard"]!.GetValue<double>() == 0, "heard when the status bar changes: " + j["last_heard"]);
            Check(CsiProMax.Assistant.Etabs.StatusBarText.Words(["Creating Analysis Model - elements", "", "Creating Analysis Model - elements", " Global "]) == "Creating Analysis Model - elements  |  Global", "status words");
        });
        yield return ("run copy: the same model opened again from its .cpme keeps its mesh stamp, and a copy stamped the old way is taken (Ahmed 2026-11-29: 0.4.90 meshed his model again)", () =>
        {
            var name = CsiProMax.Assistant.ScratchProgram.RunCopyName("FIXED 05-CHECK COLUMNS-00 1");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-run-stamp-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            try
            {
                var e2k = Path.Combine(folder, "model.e2k");
                File.WriteAllText(e2k, "$ File A saved\n$ STORIES\n  STORY \"L1\" HEIGHT 3\n");
                var inMemory = new CsiProMax.Model.StructuralModel
                {
                    OpenedFrom = new CsiProMax.Model.OpenedFromFile { Path = @"C:\\x\\model.EDB", Stamp = "S" },
                    WorkPlanes = [new CsiProMax.Model.WorkPlane { Name = "P1", Points = [[0, 0, 0]] }],
                };
                var a = new OfflineEtabs(inMemory);
                var stamp = EngineRun.MeshStamp(e2k, a)!;
                var opened = new OfflineEtabs(CsiProMax.Model.ModelFile.FromJson(CsiProMax.Model.ModelFile.ToJson(new CsiProMax.Model.StructuralModel())));
                Check(EngineRun.MeshStamp(e2k, opened) == stamp, "the model opened again without the file it came from and its work planes gives the same stamp");
                Check(a.Model.WorkPlanes is { Count: 1 } && a.Model.OpenedFrom is not null, "the stamp leaves the model as it was");
                var old = EngineRun.OldMeshStamp(e2k, a)!;
                Check(old != stamp, "the old stamp is another");
                File.WriteAllText(Path.Combine(folder, name + ".EDB"), "x");
                File.WriteAllText(EngineRun.MeshStampFile(folder, name), old);
                EngineRun.KeepAnalysedStamp(folder, name, old);
                var said = EngineRun.AdoptOldStamps(folder, name, stamp, old);
                Check(said.Count == 2, "both stamps taken: " + string.Join(" / ", said));
                Check(EngineRun.MeshedCopy(folder, name, stamp, ".EDB") is not null && EngineRun.AnalysedStampOf(folder, name) == stamp, "stamped again the new way");
                Check(EngineRun.AdoptOldStamps(folder, name, stamp, "OTHER").Count == 0, "another model's stamp is not taken");
                Check(EngineRun.WhyNotReused(folder, name, ".EDB")!.Contains("changed since"), "a copy meshed for another model says why it is not opened");
                File.Delete(EngineRun.MeshStampFile(folder, name));
                Check(EngineRun.WhyNotReused(folder, name, ".EDB")!.Contains("not saved with its mesh"), "a copy without its mesh says why");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("numeric results: the call is made on the program's object inside the link's wrapper (0.4.91 on Ahmed's model, 2026-11-29: every call was 'not there')", () =>
        {
            var model = new ETABSv1.NumFakeModel();
            var link = new WrappedApi(new MemoryEtabs(), new CsiProMax.Assistant.Etabs.EtabsApi(model, typeof(ETABSv1.cNumSapModel)));
            var read = NumericResults.Call(link, "JointDispl", "DEAD");
            Check(model.Results.Asked == "DEAD", "the load case is selected for output: " + model.Results.Asked);
            Check(read.Rows == 2 && read.Texts.Any(t => t.Name == "Obj" && t.Values[1] == "2") && read.Numbers.Any(n => n.Name == "U1" && n.Values[0] == 0.5), "the rows come back by the call's own names");
        });
        yield return ("numeric results: what an earlier run of the same analysis read is kept, not read again (Ahmed 2026-11-29: 0.4.92 read it all, then could not finish)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-numeric-keep-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var model = new ETABSv1.NumFakeModel();
                var link = new WrappedApi(new MemoryEtabs(), new CsiProMax.Assistant.Etabs.EtabsApi(model, typeof(ETABSv1.cNumSapModel)));
                string[] cases = ["DEAD", "LIVE", "WX"];
                var first = new NumericResults.Writer(folder, "S", cases, _ => { });
                Check(first.Probe(link, ["JointDispl"]).Contains("JointDispl"), "read");
                first.Finish(link, []);
                Check(model.Results.Calls == 3 && File.Exists(Path.Combine(folder, NumericResults.ReadingFile)), "three load cases read: " + model.Results.Calls);
                File.Delete(Path.Combine(folder, "index.json"));
                File.Delete(Path.Combine(folder, "JointDispl", "2.bin"));
                var again = new NumericResults.Writer(folder, "S", cases, _ => { });
                again.Probe(link, ["JointDispl"]);
                again.Finish(link, []);
                Check(model.Results.Calls == 4, "only the missing load case is read again: " + model.Results.Calls);
                Check(NumericResults.Index(folder) is { } i && i.Calls.Contains("JointDispl"), "the folder is finished");
                var other = new NumericResults.Writer(folder, "OTHER", cases, _ => { });
                other.Probe(link, ["JointDispl"]);
                other.Finish(link, []);
                Check(model.Results.Calls == 7, "another analysis reads everything afresh: " + model.Results.Calls);
                // A folder of a version that did not set the units again is read again (2027-01-01).
                var said = Path.Combine(folder, NumericResults.ReadingFile);
                Check(NumericResults.KeepsFor(folder, "OTHER", cases), "this version's folder is kept");
                File.WriteAllText(said, File.ReadAllText(said).Replace("\"units\":\"set again\",", ""));
                Check(!NumericResults.KeepsFor(folder, "OTHER", cases), "an older version's is read again");
                // A folder 0.4.92 wrote, with no reading file, may hold the same: read again too.
                File.Delete(Path.Combine(folder, NumericResults.ReadingFile));
                File.Delete(Path.Combine(folder, "index.json"));
                Check(!NumericResults.KeepsFor(folder, "OTHER", cases), "0.4.92's is read again");
                Check(!Directory.EnumerateFiles(folder, "*.part", SearchOption.AllDirectories).Any(), "no part-written file is left");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("numeric results: the disk the rest of the read needs is said against what is free, and a full disk stops the writing with every load case not kept named (gap list 2026-12-02)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-numeric-disk-" + Guid.NewGuid().ToString("N")[..6]);
            var oldFree = NumericResults.FreeBytes;
            try
            {
                var model = new ETABSv1.NumFakeModel();
                var link = new WrappedApi(new MemoryEtabs(), new CsiProMax.Assistant.Etabs.EtabsApi(model, typeof(ETABSv1.cNumSapModel)));
                string[] cases = ["DEAD", "LIVE", "WX"];
                NumericResults.FreeBytes = _ => 100L << 30;
                var w = new NumericResults.Writer(folder, "S", cases, _ => { });
                w.Probe(link, ["JointDispl"]);
                var first = new FileInfo(Path.Combine(folder, "JointDispl", "0.bin")).Length;
                var said = w.Space();
                Check(said is not null && said.Contains("100.0 GB is free") && !said.StartsWith("Not enough", StringComparison.Ordinal), "room enough is said plainly: " + said);
                NumericResults.FreeBytes = _ => NumericResults.DiskReserve + first;
                said = w.Space();
                Check(said is not null && said.StartsWith("Not enough disk space", StringComparison.Ordinal), "too little room is said before the read: " + said);
                NumericResults.FreeBytes = _ => NumericResults.DiskReserve - 1;
                var lines = new List<string>();
                w.Finish(link, lines);
                Check(model.Results.Calls == 1, "nothing more is read onto a full disk: " + model.Results.Calls);
                Check(w.Missing.Count == 2 && w.Missing.All(m => m.Contains("the disk is full", StringComparison.Ordinal)), "each load case not kept is named with why: " + string.Join("; ", w.Missing));
                Check(!File.Exists(Path.Combine(folder, "JointDispl", "1.bin")), "no file is written past the reserve");
                var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
                Check(run.Contains("if (numeric.Space() is { } space)"), "the run says the disk it needs before the long read");
            }
            finally { NumericResults.FreeBytes = oldFree; try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("numeric results: the tables map to the program's results calls, and what is kept reads back in the Viewer's shape (Ahmed 2026-11-29)", () =>
        {
            Check(NumericResults.CallFor("Joint Displacements") == "JointDispl", "joints");
            Check(NumericResults.CallFor("Element Forces - Beams") == "FrameForce" && NumericResults.CallFor("Element Forces - Columns") == "FrameForce", "frames");
            Check(NumericResults.CallFor("Element Forces - Area Shells") == "AreaForceShell", "shells");
            Check(NumericResults.CallFor("Story Drifts") is null, "a small table stays a table");
            // Ahmed 2026-12-02: "without missing anything": the shell strains and the shells' joint forces are read too.
            Check(NumericResults.CallFor("Element Strains - Area Shells") == "AreaStrainShell" && NumericResults.CallFor("Element Joint Forces - Areas") == "AreaJointForceShell", "strains and shell joint forces");
            // 0.4.92 on Ahmed's model: the minimised helper read the shell forces at about a minute a load case.
            var helpersText = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Packs/PackHelpers.cs"));
            Check(helpersText.Contains("Field.FullSpeed.Tree(fast.ProcessId)"), "the helper window runs at full speed");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-numeric-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var read = new NumericResults.Read { Rows = 2 };
                read.Texts.Add(("Obj", ["1", ""]));
                read.Texts.Add(("Elm", ["1", "~5"]));
                read.Texts.Add(("LoadCase", ["DEAD", "DEAD"]));
                read.Numbers.Add(("StepNum", [0, 0]));
                read.Numbers.Add(("U1", [0.001, -2.5]));
                NumericResults.Keep(folder, "JointDispl", 0, read);
                var back = NumericResults.Load(folder, "JointDispl", 0);
                Check(back.Rows == 2 && back.Texts[1].Values[1] == "~5" && Math.Abs(back.Numbers[1].Values[1] + 2.5) < 1e-6, "kept and read back");
                File.WriteAllText(Path.Combine(folder, "index.json"), new JsonObject { ["stamp"] = "S", ["cases"] = new JsonArray("DEAD"), ["calls"] = new JsonArray("JointDispl") }.ToJsonString());
                var notes = new List<string>();
                Check(NumericResults.Tables(folder, "OTHER", ["Joint Displacements"], ["DEAD"], notes) is null, "another model's results are not shown");
                var t = NumericResults.Tables(folder, "S", ["Joint Displacements"], ["DEAD", "COMB1"], notes)!["Joint Displacements"]!;
                var fields = t["fields"]!.AsArray().Select(f => f!.GetValue<string>()).ToList();
                Check(fields.SequenceEqual(["UniqueName", "Element", "OutputCase", "U1"]), "fields: " + string.Join(",", fields));
                var rows = t["rows"]!.AsArray();
                Check(rows.Count == 2 && rows[1]![0]!.GetValue<string>() == "~5" && rows[1]![2]!.GetValue<string>() == "DEAD", "a mesh joint is named by its element joint");
                Check(notes.Count == 1 && notes[0].Contains("COMB1"), "a combination is said, not read");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("numeric results: shells are read ten load cases a call and split by load case, exact to the program's double, names kept once (Ahmed 2026-12-02: 'without missing anything')", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-numeric-batch-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var model = new ETABSv1.NumFakeModel();
                var link = new WrappedApi(new MemoryEtabs(), new CsiProMax.Assistant.Etabs.EtabsApi(model, typeof(ETABSv1.cNumSapModel)));
                string[] cases = ["DEAD", "LIVE", "SDL", "WX", "WY", "EX", "SPEC", "EY", "W1", "W2", "W3", "W4", "W5"];
                var w = new NumericResults.Writer(folder, "S", cases, _ => { });
                Check(w.Probe(link, ["AreaForceShell"]).Contains("AreaForceShell"), "read by numbers");
                w.Finish(link, []);
                Check(model.Results.Sizes.SequenceEqual([1, 10, 2]), "the first load case alone, then ten a call: " + string.Join(",", model.Results.Sizes));
                for (var i = 0; i < cases.Length; i++)
                {
                    var back = NumericResults.Load(folder, "AreaForceShell", i);
                    var f11 = back.Numbers.First(n => n.Name == "F11").Values;
                    var obj = back.Texts.First(t => t.Name == "Obj").Values;
                    Check(back.Rows == 2 && obj.SequenceEqual(["A1", "A2"]), $"{cases[i]}: its own two rows");
                    Check(f11.All(v => Math.Abs(v - Math.Floor(v) - 0.123456789012) < 1e-9), $"{cases[i]}: the program's double kept whole: " + string.Join(" ", f11));
                }
                var keys = Directory.EnumerateFiles(Path.Combine(folder, "AreaForceShell"), "keys-*.bin").Count();
                Check(keys == 2, "the names kept once for the static cases and once for the spectrum's max rows: " + keys);
                var notes = new List<string>();
                var served = new List<string>();
                var t = NumericResults.Tables(folder, "S", ["Element Forces - Area Shells"], ["SPEC"], notes, served)!["Element Forces - Area Shells"]!;
                var fields = t["fields"]!.AsArray().Select(f => f!.GetValue<string>()).ToList();
                Check(fields.Contains("StepType") && fields.Contains("StepNum"), "a spectrum's or a modal case's step is kept: " + string.Join(",", fields));
                Check(served.SequenceEqual(["SPEC"]), "the load case given");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("numeric results: a load case that fails is tried again on its own and then named, never dropping the others; a lost window never stalls the run (Ahmed 2026-12-02)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-numeric-fail-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var model = new ETABSv1.NumFakeModel();
                var link = new WrappedApi(new MemoryEtabs(), new CsiProMax.Assistant.Etabs.EtabsApi(model, typeof(ETABSv1.cNumSapModel)));
                string[] cases = ["DEAD", "LIVE", "BAD", "WX", "WY", "EX"];
                model.Results.Refuses = "BAD";
                var w = new NumericResults.Writer(folder, "S", cases, _ => { });
                w.Probe(link, ["AreaForceShell", "JointDispl"]);
                var said = new List<string>();
                w.Finish(link, said);
                Check(w.Missing.Count == 2 && w.Missing.All(m => m.Contains("for BAD")), "only the refused load case is not read: " + string.Join(" / ", w.Missing));
                Check(Enumerable.Range(0, cases.Length).Where(i => i != 2).All(i => NumericResults.Have(folder, "AreaForceShell", i) && NumericResults.Have(folder, "JointDispl", i)), "every other load case is in");
                Check(said.Any(l => l.Contains("2 not read")), "said in the run report: " + string.Join(" / ", said));
                var index = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "index.json")))!;
                Check(index["complete"]!.GetValue<bool>() && index["missing"]!["AreaForceShell"]![0]!.GetValue<string>() == "BAD", "the folder names it");
                var notes = new List<string>();
                var served = new List<string>();
                NumericResults.Tables(folder, "S", ["Element Forces - Area Shells"], ["DEAD", "BAD"], notes, served);
                Check(served.SequenceEqual(["DEAD"]) && notes.Any(n => n.Contains("BAD") && n.Contains("could not be read")), "the Viewer is told: " + string.Join(" / ", notes));

                // The window that ran the model goes away in the middle: the run ends and names what was left.
                var gone = new GoneAfter(link, 3);
                var other = new NumericResults.Writer(folder + " 2", "S", cases, _ => { });
                other.Probe(gone, ["JointDispl"]);
                var left = new List<string>();
                var done = Task.Run(() => other.Finish(gone, left));
                Check(done.Wait(TimeSpan.FromSeconds(20)), "never waits for ever");
                Check(other.Missing.Count > 0 && other.Missing.All(m => m.Contains("went away")), "named: " + string.Join(" / ", other.Missing));
            }
            finally { foreach (var f in new[] { folder, folder + " 2" }) try { Directory.Delete(f, true); } catch (IOException) { } }
        });
        yield return ("numeric results: a folder 0.4.92 to 0.4.95 wrote still reads, and a load case not in yet is said as still being read (Ahmed 2026-12-02: 'see things fast')", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-numeric-old-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                Directory.CreateDirectory(Path.Combine(folder, "JointDispl"));
                using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "JointDispl", "0.bin"))))
                {
                    w.Write(1); w.Write(2); w.Write("Obj"); w.Write("7"); w.Write("LoadCase"); w.Write("DEAD");
                    w.Write(1); w.Write("U1"); w.Write(0.25f);
                }
                Check(NumericResults.Have(folder, "JointDispl", 0) && !NumericResults.Have(folder, "JointDispl", 1), "an old file is whole");
                var old = NumericResults.Load(folder, "JointDispl", 0);
                Check(old.Rows == 1 && old.Texts[0].Values[0] == "7" && old.Numbers[0].Values[0] == 0.25, "read as it was written");
                File.WriteAllText(Path.Combine(folder, "index.json"), new JsonObject { ["stamp"] = "S", ["cases"] = new JsonArray("DEAD", "LIVE"), ["calls"] = new JsonArray("JointDispl"), ["complete"] = false }.ToJsonString());
                var notes = new List<string>();
                var served = new List<string>();
                var t = NumericResults.Tables(folder, "S", ["Joint Displacements"], ["DEAD", "LIVE"], notes, served)!;
                Check(served.SequenceEqual(["DEAD"]) && notes.Any(n => n.Contains("LIVE") && n.Contains("still being read")), "LIVE is still being read: " + string.Join(" / ", notes));
                Check(t["Joint Displacements"]!["rows"]!.AsArray().Count == 1, "what is in is shown");
                // a combination that holds LIVE, one combination deep, waits for it too; one of DEAD alone is shown (the large SAP2000 model C4, 2027-01-01)
                var sums = new Dictionary<string, Combos.Def> { ["SVC"] = new("SVC", "linear", [("DEAD", false, 1), ("LIVE", false, 1)]), ["ULT"] = new("ULT", "linear", [("SVC", true, 1.4)]), ["D14"] = new("D14", "linear", [("DEAD", false, 1.4)]) };
                notes.Clear(); served.Clear();
                NumericResults.Tables(folder, "S", ["Joint Displacements"], ["ULT", "D14"], notes, served, combos: sums);
                Check(served.SequenceEqual(["D14"]) && notes.Any(n => n.Contains("ULT waits for its load case LIVE") && n.Contains("still being read")), "the combination waits: " + string.Join(" / ", notes));
                // The table with the joints of the analysis mesh is the same rows (m5's, every value the same as ETABS's own table, 2026-12-24).
                const string mesh = "Joint Displacements (Including Internal Mesh Joints)";
                var both = NumericResults.Tables(folder, "S", ["Joint Displacements", mesh], ["DEAD"], [], [])!;
                Check(both.Count == 2 && both[mesh]!["name"]!.GetValue<string>() == mesh && JsonNode.DeepEquals(both[mesh]!["rows"], t["Joint Displacements"]!["rows"]), "both names: " + both.ToJsonString());
                Check(Pack.Later(new TableName(mesh, mesh, false)) && NumericResults.Tables(folder, "S", [mesh], ["DEAD"], [], [])![mesh] is not null, "the mesh joints' table alone");
                notes.Clear();
                NumericResults.Tables(folder, "S", ["Joint Displacements"], ["DEAD", "LIVE"], notes, [], reading: false);
                Check(notes.Count == 1 && !notes[0].Contains("still being read"), "once the run has ended nothing is still being read: " + string.Join(" / ", notes));
                var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
                Check(run.Contains("live = _running && ReferenceEquals(_model, model)"), "the Engine shows a load case while the run reads the others");
                Check(run.Contains("ResultsCheck.Run(") && run.Contains("ResultsCheck.ReadCutForCases("), "every run checks what came back and reads again what the time limit ended");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("open: a file the program did not open is said, not taken for the model still in it (ETABS showed its Open Model File box in the timed run of 2026-12-23)", () =>
        {
            var was = CsiTools.InFile;
            var model = new StuckModel();
            var link = new WrappedApi(new MemoryEtabs(), model);
            int frames = link.Frames().Count, areas = link.Areas().Count;
            try
            {
                CsiTools.InFile = _ => (frames + 5, areas);
                var said = "";
                try { CsiTools.OpenFile(link, "open the copy", "/models/other.EDB"); } catch (EtabsException ex) { said = ex.Message; }
                Check(model.File.Asked == 1 && said.Contains("did not open other.EDB") && said.Contains("Do not save it"), "said: " + said);
                CsiTools.InFile = _ => (frames, areas);
                CsiTools.OpenFile(link, "open the copy", "/models/other.EDB"); // a copy of the same model has as many
                CsiTools.InFile = _ => null;
                CsiTools.OpenFile(link, "open the copy", "/models/other.EDB"); // a file that cannot be read is not judged
                model.FrameObj.N = 3; model.File.Opens = () => model.FrameObj.N = 9;
                CsiTools.InFile = _ => throw new Exception("the file is not read when the objects changed");
                CsiTools.OpenFile(link, "open the copy", "/models/other.EDB");
            }
            finally { CsiTools.InFile = was; }
        });
        yield return ("a file is never opened in a minimised program window: ETABS 23.2 opened the model by half and later calls hung (the large timed run of 2026-12-24)", () =>
        {
            var model = new StuckModel();
            var link = new WrappedApi(new MemoryEtabs(), model);
            var (was, inFile) = (CsiTools.WindowUp, CsiTools.InFile);
            var seen = new List<string>();
            try
            {
                CsiTools.InFile = _ => null;
                CsiTools.WindowUp = _ => { seen.Add("up"); return new AtEnd(() => seen.Add("down")); };
                model.File.Opens = () => seen.Add("open");
                CsiTools.OpenFile(link, "open the copy", "/models/other.EDB");
                Check(string.Join(", ", seen) == "up, open, down", "the window while a file is opened: " + string.Join(", ", seen));
            }
            finally { (CsiTools.WindowUp, CsiTools.InFile) = (was, inFile); }
        });
        yield return ("the Run keeps ETABS's and SAFE's window up behind the others and minimises SAP2000's: ETABS 23.2 stopped at a display error when its analysis ended minimised (2027-01-01)", () =>
        {
            var window = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Field/ScratchProgram.cs"));
            Check(window.Contains("DrawsAfterAnalysis(CsiProgram program) => program != CsiProgram.Sap2000;", StringComparison.Ordinal), "the wrong program is minimised");
            // The front given back (the PC's Runs 52v to 52z, 2027-01-01): only by the input of both windows' threads, and never to a window of the program itself.
            var look = window[window.IndexOf("private void Look()", StringComparison.Ordinal)..window.IndexOf("private bool Goes(", StringComparison.Ordinal)];
            Check(!window.Contains("_rested", StringComparison.Ordinal) && look.Contains("if (!again && (_theirs |= _went)) return;", StringComparison.Ordinal), "a pointer that only moved leaves the program in front (the Run of W78r at the PC, 2027-01-02)");
            Check(look.IndexOf("AttachThreadInput(mine, other, true)", StringComparison.Ordinal) is > 0 and var both && look.IndexOf("BringWindowToTop(_before)", StringComparison.Ordinal) > both, "the front is asked back without the input of both windows");
            Check(look.Contains("if (front == _before || front != _main && !_its((int)of)) { _before = front;", StringComparison.Ordinal), "a window of the program is taken for the engineer's");
            Check(look.Contains("else SetWindowPos(front, 1 /* HWND_BOTTOM */, 0, 0, 0, 0, 0x4213);", StringComparison.Ordinal), "a splash goes behind, asked and not waited for");
            Check(window.Contains("_focus = ScratchDialogs.KeepFocus(", StringComparison.Ordinal) && window.Contains("scratch.LetFocus();", StringComparison.Ordinal), "the focus is not kept while the program starts (fault 13 of the test of 0.5.2)");
            Check(look.Contains("== \"#32770\") return;", StringComparison.Ordinal), "a box that asks something at the start is put behind");
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            int up = run.IndexOf("using var behind = window is ScratchProgram up", StringComparison.Ordinal), down = run.IndexOf("Say(sp.Minimise()", StringComparison.Ordinal);
            Check(up > 0 && down > up && run[up..down].Contains("else if (window is ScratchProgram sp)", StringComparison.Ordinal), "the Run minimises the program before it asks whether it may");
        });
        yield return ("numeric results: the program's own hidden load cases are not read, and a program that stops answering near the end leaves the results already shown (the large timed run of 2026-12-23)", () =>
        {
            var cases = NumericResults.Shown(["Dead", "~P-Delta", "Live", "~LLRF", "~mine"], ["Dead", "Live", "~MINE"]);
            Check(cases.SequenceEqual(["Dead", "Live", "~mine"]), string.Join(", ", cases));
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            Check(run.Contains("NumericResults.Shown(window.Link.LoadCases()", StringComparison.Ordinal), "the run reads the hidden load cases");
            var build = run.IndexOf("try { built = Pack.Build(window.Link", StringComparison.Ordinal);
            var again = run.IndexOf("ResultsCheck.ReadCutForCases(window.Link", StringComparison.Ordinal);
            var check = run.IndexOf("var whole = ResultsCheck.Run(", StringComparison.Ordinal);
            Check(build > 0 && again > build && check > again, "the results step is not laid out as this test knows it");
            Check(run[build..again].Contains("built = back!.Zip.Length > 0 ? back : back with { Zip = Pack.ZipOf(back.Content) };", StringComparison.Ordinal), "a read that stops half way throws the first results away");
            Check(run[again..check].Contains("catch (Exception ex) when (!_cancel && ex is (EtabsException or InvalidOperationException))", StringComparison.Ordinal), "a table that cannot be read again throws the results away");
        });

        yield return ("numeric results: a results file the Engine has open is replaced as soon as it is free, and the run does not give the results up (the timed run of 2026-12-23)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-numeric-held-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            var was = NumericResults.HeldTime;
            try
            {
                var file = Path.Combine(folder, "index.json");
                File.WriteAllText(file, "old");
                File.WriteAllText(file + ".part", "new");
                // Windows refuses to replace a file that is open; a folder in its place is refused on every system.
                var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                var free = Task.Run(() => { Thread.Sleep(400); held.Dispose(); });
                NumericResults.MoveIn(file + ".part", file);
                free.Wait();
                Check(File.ReadAllText(file) == "new", "replaced once the reader was done");
                var other = Path.Combine(folder, "0.bin");
                Directory.CreateDirectory(other);
                File.WriteAllText(other + ".part", "case");
                free = Task.Run(() => { Thread.Sleep(400); Directory.Delete(other); });
                NumericResults.MoveIn(other + ".part", other);
                free.Wait();
                Check(File.ReadAllText(other) == "case", "tried again until its place was free");
                NumericResults.HeldTime = TimeSpan.FromMilliseconds(100);
                Directory.CreateDirectory(other + "2");
                File.WriteAllText(other + "2.part", "case");
                var refused = false;
                try { NumericResults.MoveIn(other + "2.part", other + "2"); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { refused = true; }
                Check(refused, "one that never comes free is said, not waited for without end");
            }
            finally { NumericResults.HeldTime = was; try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("combinations: built from the load cases as the program builds them, linear, envelope, absolute, SRSS and range, a spectrum plus or minus (Ahmed 2026-11-29: '100% the same')", () =>
        {
            static NumericResults.Read Case(string name, double u, string step = "")
            {
                var r = new NumericResults.Read { Rows = 2 };
                r.Texts.Add(("Obj", ["1", "2"])); r.Texts.Add(("Elm", ["1", "2"])); r.Texts.Add(("LoadCase", [name, name])); r.Texts.Add(("StepType", [step, step]));
                r.Numbers.Add(("StepNum", [0, 0])); r.Numbers.Add(("U1", [u, -u]));
                return r;
            }
            var cases = new Dictionary<string, NumericResults.Read> { ["DEAD"] = Case("DEAD", 1), ["LIVE"] = Case("LIVE", 2), ["SPEC"] = Case("SPEC", 0.5, "Max") };
            var model = new List<CsiProMax.Model.LoadCombo>
            {
                new() { Name = "U1", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1.2"], ["LOADCASE", "\"LIVE\"", "SF", "1.6"]] },
                new() { Name = "E1", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1"], ["LOADCASE", "\"SPEC\"", "SF", "-1"]] },
                new() { Name = "ENV", Lines = [["TYPE", "\"Envelope\""], ["LOADCOMBO", "\"U1\"", "SF", "1"], ["LOADCOMBO", "\"E1\"", "SF", "1"]] },
                new() { Name = "ABS", Lines = [["TYPE", "\"Absolute Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1"], ["LOADCASE", "\"LIVE\"", "SF", "-1"]] },
                new() { Name = "SRSS", Lines = [["TYPE", "\"SRSS\""], ["LOADCASE", "\"DEAD\"", "SF", "3"], ["LOADCASE", "\"LIVE\"", "SF", "2"]] },
                new() { Name = "RANGE", Lines = [["TYPE", "\"Range Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1"], ["LOADCASE", "\"LIVE\"", "SF", "-1"]] },
            };
            var defs = Combos.Of(model);
            Check(defs["ENV"].Type == "envelope" && defs["ENV"].Parts.All(p => p.IsCombo) && defs["U1"].Parts[1].Factor == 1.6, "the definitions read");
            double[] U(string combo) => Combos.Build("JointDispl", combo, defs, c => cases[c]).Numbers.First(n => n.Name == "U1").Values;
            string[] Steps(string combo) => Combos.Build("JointDispl", combo, defs, c => cases[c]).Texts.First(t => t.Name == "StepType").Values;
            Check(U("U1").SequenceEqual([1.2 + 3.2, -1.2 - 3.2]) && Steps("U1").All(x => x == ""), "linear add of single values: one row an object: " + string.Join(",", U("U1")));
            Check(U("E1").SequenceEqual([1.5, 0.5, -0.5, -1.5]) && Steps("E1").SequenceEqual(["Max", "Min", "Max", "Min"]), "a spectrum is plus or minus: " + string.Join(",", U("E1")));
            Check(U("ENV").SequenceEqual([4.4, 0.5, -0.5, -4.4]), "the envelope's largest and smallest: " + string.Join(",", U("ENV")));
            Check(U("ABS").SequenceEqual([3, -3, 3, -3]), "absolute add, plus or minus: " + string.Join(",", U("ABS")));
            Check(U("SRSS").SequenceEqual([5, -5, 5, -5]), "SRSS, plus or minus: " + string.Join(",", U("SRSS")));
            Check(U("RANGE").SequenceEqual([1, -2, 2, -1]), "range add: " + string.Join(",", U("RANGE")));
            try { Combos.Build("JointDispl", "U1", defs, c => c == "LIVE" ? throw new KeyNotFoundException("not read") : cases[c]); Check(false, "built without a load case"); }
            catch (Combos.NotBuilt ex) { Check(ex.Message.Contains("LIVE"), ex.Message); }

            // Shell principal values from the combined components.
            var shell = new NumericResults.Read { Rows = 1 };
            shell.Texts.Add(("Obj", ["A1"])); shell.Texts.Add(("LoadCase", ["DEAD"])); shell.Texts.Add(("StepType", [""]));
            foreach (var (n, v) in new[] { ("F11", 3.0), ("F22", 1.0), ("F12", 1.0), ("FMax", 0.0), ("FMin", 0.0), ("FAngle", 0.0), ("FVM", 0.0), ("V13", 3.0), ("V23", 4.0), ("VMax", 0.0) }) shell.Numbers.Add((n, [v]));
            var sc = Combos.Build("AreaForceShell", "C", Combos.Of([new() { Name = "C", Lines = [["LOADCASE", "\"DEAD\"", "SF", "2"]] }]), _ => shell);
            double V(string n) => sc.Numbers.First(x => x.Name == n).Values[0];
            Check(Math.Abs(V("FMax") - (4 + Math.Sqrt(8))) < 1e-12 && Math.Abs(V("FMin") - (4 - Math.Sqrt(8))) < 1e-12 && Math.Abs(V("FAngle") - 22.5) < 1e-9 && Math.Abs(V("VMax") - 10) < 1e-12, "principal values from the combined forces");
            Check(Math.Abs(V("FVM") - Math.Sqrt(36 - 12 + 4 + 12)) < 1e-12, "von Mises");
            var cmp = Combos.Compare(Combos.Build("JointDispl", "U1", defs, c => cases[c]), Combos.Build("JointDispl", "U1", defs, c => cases[c]));
            Check(cmp.Single().Rows == 2 && Combos.Same(cmp.Single().Diff, cmp.Single().Scale), "the same is the same");
            Check(!Combos.Same(0.01, 100) && Combos.Same(1e-5, 100), "a millionth of the largest value");
        });
        yield return ("combinations: the Engine shows a combination built from the results folder, and the run checks one of each kind against the program (Ahmed 2026-11-29: '100% the same')", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-combos-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var model = new ETABSv1.NumFakeModel();
                var link = new WrappedApi(new MemoryEtabs(), new CsiProMax.Assistant.Etabs.EtabsApi(model, typeof(ETABSv1.cNumSapModel)));
                string[] cases = ["DEAD", "LIVE"];
                var w = new NumericResults.Writer(folder, "S", cases, _ => { });
                w.Probe(link, ["JointDispl"]);
                w.Finish(link, []);
                // The fake program gives 0.5 for the first thing asked: DEAD alone is the same, twice DEAD is not.
                var defs = Combos.Of([new() { Name = "SAME", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1"]] },
                                      new() { Name = "ENV", Lines = [["TYPE", "\"Envelope\""], ["LOADCASE", "\"DEAD\"", "SF", "2"]] }]);
                var lines = Combos.Check(link, folder, defs, new HashSet<string> { "JointDispl" }, null);
                Check(lines.Count == 2 && lines[0].Contains("SAME") && lines[0].Contains("the same as") && lines[1].Contains("differs"), string.Join(" / ", lines));
                var notes = new List<string>();
                var served = new List<string>();
                var t = NumericResults.Tables(folder, "S", ["Joint Displacements"], ["DEAD", "SAME", "ENV"], notes, served, defs)!["Joint Displacements"]!;
                Check(served.SequenceEqual(["DEAD", "SAME", "ENV"]), "the load case and both combinations are given: " + string.Join(",", served));
                var rows = t["rows"]!.AsArray();
                var fields = t["fields"]!.AsArray().Select(f => f!.GetValue<string>()).ToList();
                var oc = fields.IndexOf("OutputCase");
                Check(rows.Count(r => r![oc]!.GetValue<string>() == "ENV") == 4 && rows.Count(r => r![oc]!.GetValue<string>() == "SAME") == 2, "an envelope has a max and a min row an object");
                Check(notes.Any(n => n.Contains("ENV") && n.Contains("differed")), "a kind that differed in the run's check is said beside it: " + string.Join(" / ", notes));
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("combinations: story, base and diaphragm forces are read for the load cases and their combinations built (Ahmed's model, 2026-11-29: Diaphragm Forces 2 h 27 min with 497 combinations)", () =>
        {
            var cases = new TableData(["Story", "OutputCase", "CaseType", "StepType", "Location", "P", "VX"],
            [
                ["L2", "DEAD", "LinStatic", "", "Top", "10", "1"], ["L2", "DEAD", "LinStatic", "", "Bottom", "20", "2"],
                ["L2", "LIVE", "LinStatic", "", "Top", "5", "-1"], ["L2", "LIVE", "LinStatic", "", "Bottom", "6", "-2"],
                ["L2", "SPEC", "LinRespSpec", "Max", "Top", "1", "3"], ["L2", "SPEC", "LinRespSpec", "Max", "Bottom", "2", "4"],
            ]);
            var defs = Combos.Of([new() { Name = "U1", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1.2"], ["LOADCASE", "\"LIVE\"", "SF", "1.6"]] },
                                  new() { Name = "E1", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1"], ["LOADCASE", "\"SPEC\"", "SF", "1"]] },
                                  new() { Name = "BAD", Lines = [["LOADCASE", "\"NONE\"", "SF", "1"]] }]);
            Check(Combos.IsSumTable("Story Forces") && Combos.IsSumTable("Diaphragm Forces") && !Combos.IsSumTable("Story Drifts"), "which tables are sums");
            var notes = new List<string>();
            // ETABS's own Diaphragm Forces of the m5 model (2026-12-23): the place of the joint is not added up, and the combination's
            // maximum row has the smallest values.
            string[] at1 = ["Story2", "1", "9", "0", "0", "6"], at3 = ["Story1", "3", "6", "6", "0", "3"];
            string[] dia = ["Story", "Label", "UniqueName", "X-Coor", "Y-Coor", "Z-Coor", "OutputCase", "CaseType", "StepType", "StepNumber", "FXA", "FYA", "FXR", "FYR", "FXDia", "FYDia"];
            static string[] Row(string[] at, string c, string type, string step, params string[] v) => [.. at, c, type, step, "", .. v];
            var held = new TableData(dia, [
                Row(at1, "Dead", "LinStatic", "", "0", "0", "21.9217", "19.8057", "21.9217", "19.8057"), Row(at1, "PX", "LinStatic", "", "20", "0", "-10.0096", "-0.3352", "9.9904", "-0.3352"),
                Row(at3, "Dead", "LinStatic", "", "21.9217", "-19.8057", "-7.5356", "7.1639", "14.3861", "-12.6418"), Row(at3, "PX", "LinStatic", "", "9.9904", "-0.34", "-14.9662", "0.1979", "-4.9758", "-0.142")]);
            var etabs = new TableData(dia, [
                Row(at1, "ENV", "Combination", "Max", "0", "0", "-10.0096", "-0.3352", "9.9904", "-0.3352"), Row(at1, "ENV", "Combination", "Min", "20", "0", "21.9217", "19.8057", "21.9217", "19.8057"),
                Row(at3, "ENV", "Combination", "Max", "9.9904", "-19.8057", "-14.9662", "0.1979", "-4.9758", "-12.6418"), Row(at3, "ENV", "Combination", "Min", "21.9217", "-0.34", "-7.5356", "7.1639", "14.3861", "-0.142")]);
            var diaDefs = Combos.Of([new() { Name = "ENV", Lines = [["TYPE", "\"Envelope\""], ["LOADCASE", "\"Dead\"", "SF", "1"], ["LOADCASE", "\"PX\"", "SF", "1"]] }, new() { Name = "LIN", Lines = [["LOADCASE", "\"Dead\"", "SF", "1.2"], ["LOADCASE", "\"PX\"", "SF", "1"]] }]);
            var diaBuilt = Combos.WithCombos(held, diaDefs, ["ENV", "LIN"], [], "Diaphragm Forces").Rows;
            var off = Combos.CompareRows(dia, diaBuilt.Where(r => r[6] == "ENV").ToList(), etabs);
            Check(off.Rows == 4 && Combos.Same(off.Diff, off.Scale), $"Diaphragm Forces of an envelope are ETABS's: {off}");
            Check(diaBuilt.Where(r => r[6] == "LIN").Select(r => r[3]).SequenceEqual(["0", "6"]), "the joint stays where it is in a sum");
            var all = Combos.WithCombos(cases, defs, ["U1", "E1", "BAD"], notes, "Story Forces");
            var u1 = all.Rows.Where(r => r[1] == "U1").ToList();
            Check(u1.Count == 2 && u1[0][5] == "20" && u1[1][5] == "33.6" && u1[0][2] == "Combination" && u1[0][4] == "Top", "linear: " + string.Join(" | ", u1.Select(r => string.Join(",", r))));
            var e1 = all.Rows.Where(r => r[1] == "E1").ToList();
            Check(e1.Count == 4 && e1[0][3] == "Max" && e1[0][5] == "11" && e1[1][3] == "Min" && e1[1][5] == "9", "a spectrum plus or minus: " + string.Join(" | ", e1.Select(r => string.Join(",", r))));
            Check(notes.Count == 1 && notes[0].Contains("BAD") && notes[0].Contains("NONE"), "a combination not built is said: " + string.Join(" / ", notes));
            var program = new TableData(["Story", "OutputCase", "CaseType", "StepType", "Location", "P", "VX"], [["L2", "U1", "Combination", "", "Top", "20", "-0.4"], ["L2", "U1", "Combination", "", "Bottom", "33.6", "-0.8"]]);
            var (diff, scale, _, rows, _) = Combos.CompareRows(all.Fields, u1, program);
            Check(rows == 2 && Combos.Same(diff, scale), $"the same as the program's: {diff} of {scale}");
            var wrong = new TableData(program.Fields, [["L2", "U1", "Combination", "", "Top", "21", "-0.4"]]);
            var (d2, s2, field, _, _) = Combos.CompareRows(all.Fields, u1, wrong);
            Check(!Combos.Same(d2, s2) && field == "P", "a difference is found: " + field);
            var pack = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            Check(pack.Contains("Combos.CheckTables(window.Link, built.Content"), "the run checks them against the program");
        });
        yield return ("combinations: SAFE's strip forces and soil pressures and SAP2000's section cuts are read for the load cases and built; where a resultant acts is never added up (gap list 2026-12-02)", () =>
        {
            Check(Combos.IsSumTable("Strip Forces") && Combos.IsSumTable("Soil Pressures") && Combos.IsSumTable("Section Cut Forces - Analysis") && Combos.IsSumTable("Section Cut Forces - Design"), "the slab and cut tables are sums");
            Check(!Combos.IsSumTable("Strip Forces Summary") && !Combos.IsSumTable("Soil Pressures Summary"), "the program's own summaries over the combinations stay as the program gives them");
            var defs = Combos.Of([new() { Name = "U1", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1.2"], ["LOADCASE", "\"LIVE\"", "SF", "1.6"]] }]);
            // SAFE 20+ "Strip Forces" (fields from the program's own Table and Field Keys): station and cut width are where the row is.
            var strips = new TableData(["Story", "StripObject", "Station", "Location", "OutputCase", "CaseType", "StepType", "StepNumber", "StepLabel", "P", "V2", "T", "M3", "CutWidth", "GlobalX", "GlobalY", "GlobalZ"],
            [
                ["S1", "CSA1", "0", "Before", "DEAD", "LinStatic", "", "", "", "0", "10", "0", "-5", "2.5", "0", "1", "0"],
                ["S1", "CSA1", "3", "Before", "DEAD", "LinStatic", "", "", "", "0", "-2", "0", "7", "2.5", "3", "1", "0"],
                ["S1", "CSA1", "0", "Before", "LIVE", "LinStatic", "", "", "", "0", "4", "0", "-2", "2.5", "0", "1", "0"],
                ["S1", "CSA1", "3", "Before", "LIVE", "LinStatic", "", "", "", "0", "-1", "0", "3", "2.5", "3", "1", "0"],
            ]);
            var notes = new List<string>();
            var built = Combos.WithCombos(strips, defs, ["U1"], notes, "Strip Forces").Rows.Where(r => r[4] == "U1").ToList();
            Check(built.Count == 2 && built[0][2] == "0" && built[0][10] == "18.4" && built[0][12] == "-9.2" && built[0][13] == "2.5" && built[1][2] == "3" && built[1][12] == "13.2" && built[0][5] == "Combination",
                "strip forces built at each station, the cut width kept: " + string.Join(" | ", built.Select(r => string.Join(",", r))));
            var soil = new TableData(["Story", "AreaObject", "UniqueName", "ShellElm", "Joint", "OutputCase", "CaseType", "StepType", "StepNumber", "StepLabel", "SoilPressure", "GlobalX", "GlobalY", "GlobalZ"],
            [["Base", "F1", "12", "F1-1", "~5", "DEAD", "LinStatic", "", "", "", "-50", "1", "2", "0"], ["Base", "F1", "12", "F1-1", "~5", "LIVE", "LinStatic", "", "", "", "-20", "1", "2", "0"]]);
            var p = Combos.WithCombos(soil, defs, ["U1"], notes, "Soil Pressures").Rows.Single(r => r[5] == "U1");
            Check(p[10] == "-92" && p[4] == "~5" && p[11] == "1", "soil pressure built at its joint: " + string.Join(",", p));
            // SAP2000 26.3 "Base Reactions": where each resultant acts is not a sum.
            var sapBase = new TableData(["OutputCase", "CaseType", "StepType", "StepNum", "StepLabel", "GlobalFX", "GlobalFZ", "GlobalX", "GlobalY", "GlobalZ", "XCentroidFX"],
            [["DEAD", "LinStatic", "", "", "", "0", "100", "0", "0", "0", "4"], ["LIVE", "LinStatic", "", "", "", "10", "30", "0", "0", "0", "6"]]);
            notes.Clear();
            var b = Combos.WithCombos(sapBase, defs, ["U1"], notes, "Base Reactions").Rows.Single(r => r[0] == "U1");
            Check(b[6] == "168" && b[5] == "16" && b[10] == "", "forces added, the centroid left blank: " + string.Join(",", b));
            Check(notes.Any(n => n.Contains("XCentroidFX") && n.Contains("blank")), "and said: " + string.Join(" / ", notes));
            var sapCut = new TableData(["SectionCut", "OutputCase", "CaseType", "StepType", "StepNum", "StepLabel", "F1", "F3", "GlobalX", "DirCos1X"],
            [["SC1", "DEAD", "LinStatic", "", "", "", "5", "1", "2", "1"], ["SC1", "LIVE", "LinStatic", "", "", "", "1", "1", "2", "1"]]);
            var c = Combos.WithCombos(sapCut, defs, ["U1"], notes, "Section Cut Forces - Analysis").Rows.Single(r => r[1] == "U1");
            Check(c[6] == "7.6" && c[9] == "1" && c[8] == "2", "section cut forces added, its axes kept: " + string.Join(",", c));
            var program = new TableData(sapCut.Fields, [["SC1", "U1", "Combination", "", "", "", "7.6", "2.8", "2", "1"]]);
            var (diff, scale, _, rows, _) = Combos.CompareRows(sapCut.Fields, [c], program);
            Check(rows == 1 && Combos.Same(diff, scale), $"the same as SAP2000's: {diff} of {scale}");
        });
        yield return ("results: a table read a few load cases at a time keeps each value under its own column (Diaphragm Forces of the large timed run, 2026-12-23)", () =>
        {
            // ETABS's own columns of that run: the modes have a step, a plain load case has none, and its table then has two columns less.
            var all = new TablePieces();
            all.Add(new TableData(["UniqueName", "OutputCase", "CaseType", "StepType", "StepNumber", "FXA", "FXR"], [["4474", "Modal", "LinModRitz", "Mode", "1", "0", "22.3219"]]));
            all.Add(new TableData(["UniqueName", "OutputCase", "CaseType", "FXA", "FXR"], [["4474", "Dead", "LinStatic", "0.5", "16.1663"], ["4474", "Live", "LinStatic", "0", "-2.0437"]]));
            var t = all.Whole();
            Check(string.Join("|", t.Rows[1]) == "4474|Dead|LinStatic|||0.5|16.1663", "the plain load case: " + string.Join("|", t.Rows[1]));
            var made = Combos.WithCombos(t, Combos.Of([new() { Name = "C", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"Dead\"", "SF", "2"], ["LOADCASE", "\"Live\"", "SF", "1"]] }]), ["C"], [], "Diaphragm Forces");
            Check(made.Rows.Count == 4 && made.Rows[3][6] == "30.2889" && made.Rows[3][3] == "", "the combination is built: " + string.Join("|", made.Rows[^1]));
            // the other way round: a column only a later piece has goes in its place, and the rows before are blank there
            var back = new TablePieces();
            back.Add(new TableData(["Case", "F"], [["Dead", "1"]]));
            back.Add(new TableData(["Case", "Step", "F"], [["Modal", "2", "3"]]));
            back.Add(new TableData([], []));
            Check(string.Join(" / ", back.Whole().Rows.Prepend(back.Whole().Fields.ToArray()).Select(r => string.Join(",", r))) == "Case,Step,F / Dead,,1 / Modal,2,3", "a later column");
        });

        yield return ("run report: a design's trouble is counted by members, not by rows, one a story (the test of 0.5.3, F12, 2027-01-02)", () =>
        {
            var rows = new JsonArray();
            foreach (var story in new[] { "Story1", "Story2" }) foreach (var c in new[] { "C1", "C2" }) for (var at = 0; at < 3; at++) rows.Add(new JsonArray(story, c, at.ToString(), c == "C1" ? "O/S #2" : "No Message", ""));
            var said = RunLog.DesignTrouble(new JsonObject { ["Concrete Column Design Summary - ACI 318-19"] = new JsonObject { ["fields"] = new JsonArray("Story", "Label", "Station", "Status", "WarnMsg"), ["rows"] = rows } });
            Check(said.Count == 1 && said[0]!["failing"]!.GetValue<int>() == 2, said.ToJsonString());
        });

        yield return ("engine run: a design picked in ETABS's menu is left out when the model has nothing of it, so its window stays behind (F11, 2027-01-02)", () =>
        {
            string[] every = ["steel", "concrete", "composite", "composite_column", "joist", "shear_wall", "slab", "shell", "connection"];
            var m = Templates.ConcreteFrame("F", [6, 6], [6], 2, 3);

            if (!m.Materials.Exists(x => x.Type == "Steel")) m.Materials.Add(new Material { Name = "A992Fy50", Lines = [["TYPE", "\"Steel\""]] }); // every new ETABS model has one, used or not
            Check(EngineRun.NothingFor(CsiProgram.Etabs, m, every).SequenceEqual(["joist", "shear_wall", "shell", "connection"]), string.Join(",", EngineRun.NothingFor(CsiProgram.Etabs, m, every)));
            Check(EngineRun.NothingFor(CsiProgram.Safe, m, every).Count == 0, "only ETABS has them in its menu alone");
            m.LineAssigns[0].Extra.Add(["PIER", "P1"]);
            m.Materials.Add(new Material { Name = "A992" }); m.FrameSections.Add(new FrameSection { Name = "J", }); m.LineAssigns[1].Section = "J";
            Check(EngineRun.NothingFor(CsiProgram.Etabs, m, every).SequenceEqual(["shell"]), "a label, a material and a section whose kind is not known are left to ETABS");
        });

        yield return ("large table: the program's rows are held as text and come back value for value, in a fraction of the memory (2027-01-02)", () =>
        {
            const int width = 24, count = 40_000;
            string V(int r, int c) => c switch { 0 => "Story" + r % 7, 1 => "", 2 => "Böden ° ✓ " + r % 3, _ => (r * 31 + c * 1.37).ToString("R", System.Globalization.CultureInfo.InvariantCulture) };
            var all = new string[count * width];
            for (var r = 0; r < count; r++) for (var c = 0; c < width; c++) all[r * width + c] = V(r, c);
            var before = GC.GetTotalMemory(true);
            var rows = new CsiProMax.Assistant.Etabs.TableRows(width);
            for (var r = 0; r < count; r++) rows.Add(all, r * width);
            rows.Done();
            var held = (GC.GetTotalMemory(true) - before) / 1048576.0;
            Check(rows.Count == count && held < 14, $"{held:0} MB for {count} rows");
            var n = 0;
            foreach (var row in rows) { for (var c = 0; c < width; c++) if (row[c] != V(n, c)) throw new Exception($"row {n}, column {c}: {row[c]}"); n++; row[3] = "changed"; }
            Check(n == count && rows[count - 1].SequenceEqual(Enumerable.Range(0, width).Select(c => V(count - 1, c))) && rows[17][3] == V(17, 3), "every value as given, and a row given is the reader's own");
        });
        yield return ("pack: large tables handed to the window stand on the disk, and come back row for row, by load case and by name (Ahmed 2027-01-02)", () =>
        {
            var (least, part) = (LaterRows.LeastValues, LaterRows.PartBytes);
            try
            {
                LaterRows.LeastValues = 1000; LaterRows.PartBytes = 2000;
                var rows = Enumerable.Range(0, 900).Select(i => new[] { "Étage\n" + i % 7, (i % 50).ToString(), i % 3 == 0 ? "Dead" : "Modal", i % 3 == 0 ? "" : "Mode", i % 3 == 0 ? "" : (i % 3).ToString(), (i * 0.5).ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList();
                var pack = new JsonObject { ["tables"] = new JsonObject { ["Big"] = MadeTables.Json("Big", new(["Story", "UniqueName", "OutputCase", "StepType", "StepNum", "F1"], rows), null), ["Small"] = MadeTables.Json("Small", new(["A"], [["1"]]), null) } };
                var was = pack.ToJsonString(); var held = LaterRows.Held;
                var given = LaterRows.Given(new JsonObject { ["pack"] = JsonNode.Parse(was) })["pack"]!["tables"]!;
                Check(given["Small"]!["rows"]!.AsArray().Count == 1 && given["Big"]!["rows"] is null && LaterRows.Held == held + 1, "only the large table stands on the disk");
                var late = given["Big"]!["late"]!; var key = late["key"]!.ToString();
                JsonArray Ask(string what) => JsonNode.Parse(LaterRows.Answer($"?key={key}&{what}") ?? throw new Exception("no answer to " + what))!.AsArray();
                Check((int)late["count"]! == 900 && late["head"]!.AsArray().Count == 300 && late["kinds"]!.AsArray().Count == 3 && (int)late["by"]! == 2, late.ToJsonString()[..200]);
                var back = new string[900][];
                foreach (var p in Ask("part=" + string.Join(",", Enumerable.Range(0, (int)late["parts"]!)))) for (var k = 0; k < p!["r"]!.AsArray().Count; k++) back[(int)p["i"]![k]!] = p["r"]![k]!.AsArray().Select(v => v!.ToString()).ToArray();
                Check(Enumerable.Range(0, 900).All(i => back[i].SequenceEqual(rows[i])), "every row in its place");
                var second = Ask("part=" + string.Join(",", late["of"]![1]!.AsArray())).SelectMany(p => p!["r"]!.AsArray()).ToList();
                Check(second.Count == 300 && second.All(r => r![4]!.ToString() == "1"), "one mode's rows alone");
                var named = Ask("with=" + Uri.EscapeDataString("7") + ",nobody").Select(r => string.Join("|", r!.AsArray())).ToList();
                Check(named.Count == 18 && named.SequenceEqual(rows.Where(r => r[1] == "7").Select(r => string.Join("|", r))), "an object's rows by its name, in their order: " + named.Count);
                Check(LaterRows.Answer($"?key={key}&part=9999") is null && LaterRows.Answer("?free=" + key) is not null && LaterRows.Answer($"?key={key}&part=0") is null, "let go of when the page has");
            }
            finally { (LaterRows.LeastValues, LaterRows.PartBytes) = (least, part); }
        });

        yield return ("pack: a table's rows held as their text are the rows they were, value for value, in less than half the memory (Ahmed 2027-01-02)", () =>
        {
            string[] odd = ["", "a \"quoted\" name", "back\\slash", "Étage 1 طابق", "line\nbreak", "-0.", "1.5E-05", "<b>&'", "\u0001"];
            var rows = Enumerable.Range(0, 60000).Select(i => new[] { "Story" + i / 9000, odd[i % odd.Length], i.ToString(System.Globalization.CultureInfo.InvariantCulture), (i * 0.37).ToString(System.Globalization.CultureInfo.InvariantCulture), null! }).ToList();
            static JsonArray Before(IEnumerable<string[]> r) => new(r.Select(x => (JsonNode)new JsonArray(x.Select(v => (JsonNode)v).ToArray())).ToArray());
            // Eight of them, as the reader's own room, which .NET keeps for the next, would count against one.
            var none = GC.GetTotalMemory(true); var old = Before(rows); var was = GC.GetTotalMemory(true) - none;
            var eight = Enumerable.Range(0, 8).Select(_ => PackRows.Of(rows)).ToList(); var takes = (GC.GetTotalMemory(true) - none - was) / 8; var now = eight[0];
            if (takes * 2 > was) throw new Exception($"{takes:N0} bytes against {was:N0} before");
            if (old.ToJsonString() != now.ToJsonString()) throw new Exception("the rows are written otherwise");
            if (old.ToJsonString() != System.Text.Encoding.UTF8.GetString(PackRows.Utf8(now))) throw new Exception("the page is given other rows");
            foreach (var (held, what) in new[] { (now, "text"), (old, "objects"), (PackRows.Of(rows, 70), "the first 70"), (PackRows.Of(rows, 5), "the first 5") })
            {
                var k = 0;
                foreach (var r in PackRows.Each(held)) { if (!r.SequenceEqual(rows[k].Select(v => v ?? ""))) throw new Exception($"row {k} of {what} is {string.Join("|", r)}"); k++; }
                if (k != held.Count) throw new Exception($"{k} rows of {what}");
            }
            // A row changed or joined as the pack does it is changed in what is written and read.
            ((JsonArray)now[3]!)[0] = "other"; now.Add(new JsonArray("x", 2.5, true, null));
            var all = PackRows.Texts(JsonNode.Parse(PackRows.Utf8(now)) as JsonArray);
            if (all[3][0] != "other" || string.Join("|", all[^1]) != "x|2.5|true|" || all.Count != rows.Count + 1) throw new Exception(string.Join("|", all[^1]));
            GC.KeepAlive(old); GC.KeepAlive(eight);
        });

        yield return ("engine: what the page's answers leave behind goes back to Windows once it has been quiet, and the page asking every second doesn't put it off (Ahmed 2027-01-02)", () =>
        {
            var quiet = SpareMemory.Quiet;
            try
            {
                SpareMemory.Quiet = TimeSpan.FromMilliseconds(600);
                SpareMemory.Now(); var start = GC.CollectionCount(GC.MaxGeneration);
                for (var i = 0; i < 80; i++) GC.KeepAlive(new byte[1 << 20]);
                start = GC.CollectionCount(GC.MaxGeneration);
                SpareMemory.Soon();
                for (var i = 0; i < 40 && GC.CollectionCount(GC.MaxGeneration) == start; i++) { Thread.Sleep(100); SpareMemory.Soon(); }
                if (GC.CollectionCount(GC.MaxGeneration) == start) throw new Exception("nothing was cleared in 4 s");
                Thread.Sleep(200); start = GC.CollectionCount(GC.MaxGeneration);
                for (var i = 0; i < 10; i++) { SpareMemory.Soon(); Thread.Sleep(100); }
                if (GC.CollectionCount(GC.MaxGeneration) != start) throw new Exception("it was cleared again with nothing made since");
            }
            finally { SpareMemory.Quiet = quiet; }
        });

        yield return ("engine: with much in use, the room of what is gone is given back too at the second clearing (4.9 GB kept for 8 minutes after a mode, 2027-01-02)", () =>
        {
            var (quiet, most, kept) = (SpareMemory.Quiet, SpareMemory.Most, SpareMemory.Kept);
            static void Gone() { var all = new List<double[]>(); for (var i = 0; i < 40; i++) { var a = new double[1_250_000]; Array.Fill(a, i); all.Add(a); } GC.KeepAlive(all); }
            try
            {
                (SpareMemory.Quiet, SpareMemory.Most, SpareMemory.Kept) = (TimeSpan.FromMilliseconds(300), 1 << 20, 100L << 20);
                OutOfMemory.Free(); var before = GC.GetGCMemoryInfo().TotalCommittedBytes;
                Gone(); SpareMemory.Now();
                for (var i = 0; i < 50 && GC.GetGCMemoryInfo().TotalCommittedBytes > before + (100L << 20) || i < 10; i++) Thread.Sleep(100);
                var after = GC.GetGCMemoryInfo().TotalCommittedBytes;
                if (after > before + (100L << 20)) throw new Exception($"{after >> 20} MB held, {before >> 20} before");
            }
            finally { (SpareMemory.Quiet, SpareMemory.Most, SpareMemory.Kept) = (quiet, most, kept); }
        });

        yield return ("engine run: a Run's memory is given back once its work has returned, not from inside it (23 GB after the large Run, error 48, 2027-01-02)", () =>
        {
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Tools", "EngineRun.cs")).Replace("\r\n", "\n");
            var work = run.IndexOf("    private static void Work(", StringComparison.Ordinal);
            var end = run.IndexOf("\n    }\n", work, StringComparison.Ordinal);
            Check(work > 0 && end > work && !run[work..end].Contains("GiveBack("), "all that Work has read is still held while it runs, so nothing would go back");
            Check(run.Contains("Post(() => { try { Work(") && run.Contains("finally { turn?.Dispose(); GiveBack(folder); } });"), "the worker gives it back after Work");
            Check(run.Contains("lock (Gate) if (!_running) _made = new();"), "the tables made from the files are let go too");
        });

        yield return ("run report: results that did not come back are named, never \"no warnings\" (large timed run, 2026-12-23)", () =>
        {
            Check(EngineRun.ResultsMissing([], "ETABS") is null, "nothing missing, nothing said");
            var one = EngineRun.ResultsMissing(Enumerable.Range(1, 8).Select(i => $"Not read: AreaForceShell for Case {i}").ToList(), "ETABS")!;
            Check(one["level"]!.GetValue<string>() == "warning" && one["said"]!.AsArray().Count == 7 && one["said"]![6]!.GetValue<string>().Contains("2 more"), one.ToJsonString());
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Tools", "EngineRun.cs"));
            int At(string words) => run.IndexOf(words, StringComparison.Ordinal);
            Check(At("CutTables(slow: false)") > 0 && At("Combos.CheckTables(") > At("CutTables(slow: false)") && At("numeric.ProveModes(") > At("Combos.CheckTables(")
                && At("CutTables(slow: true)") > At("numeric.ProveModes(") && At("ResultsCheck.Run(") > At("CutTables(slow: true)")
                && At("numeric.ProveWhole(") > At("ResultsCheck.Run(") && At("numeric.ProveWhole(") > At("Saving the run copy to read the steel connection design"), "the tables the program may not come back from are read after the combinations and the modes are checked");
            Check(run.Contains("ResultsMissing(missing, program.Name) is { } few) trouble.Add(few);") && run.Contains("Lines.Clear(); _short.Clear();"), "the report has them, and each run starts anew");
        });

        yield return ("results check: a program that lists no result table of a model it analysed does not answer any more, and is said so (SAP2000, 2026-12-31)", () =>
        {
            var link = new Listing(new MemoryEtabs(), [new TableName("Base Reactions", "Base Reactions", true, 0), new TableName("Joint Displacements", "Joint Displacements", true, 0)]);
            var r = ResultsCheck.Run(link, new JsonObject { ["tables"] = new JsonObject(), ["manifest"] = new JsonObject() }, [], [], new HashSet<string>());
            Check(!r.Whole && r.Gaps == 1 && r.Lines[1].Contains("does not answer its tables any more"), "not whole: " + string.Join(" / ", r.Lines));
        });

        yield return ("run: ETABS's wall design is done at its first answer with the design's tables, never half of it, and the wait ends when it never answers (gap 78, 2027-01-02)", () =>
        {
            static TimeSpan Ms(int n) => TimeSpan.FromMilliseconds(n);
            string[] whole = ["Pier", "Spandrel"];
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // Still: one that uses no processor time. Busy: one that uses all the time there is, until it is over.
            bool Shown(Func<IReadOnlyList<string>> tables, Func<TimeSpan?> used, int most = 20000, int silent = 5000) => CsiProMax.Assistant.Etabs.MenuCommand.Shown(tables, used, Ms(40), Ms(most), Ms(silent));
            var asks = 0;
            Check(Shown(() => { asks++; if (asks == 2) Thread.Sleep(200); return asks < 2 ? [] : whole; }, () => Ms(0)) && asks == 3, "the answer that came back with the tables, and the same once more: " + asks);
            // an answer in the middle of the design: the piers alone, and ETABS at work again
            var began = clock.Elapsed; asks = 0;
            Check(Shown(() => { asks++; return clock.Elapsed - began < Ms(600) ? ["Pier"] : whole; }, () => clock.Elapsed - began < Ms(600) ? clock.Elapsed - began : Ms(600)) && clock.Elapsed - began >= Ms(600), "not half a design");
            // the same when it was quiet just then: the second answer has more
            asks = 0;
            Check(Shown(() => ++asks < 2 ? ["Pier"] : whole, () => Ms(0)) && asks == 4, "asked again until two answers are the same: " + asks);
            asks = 0;
            Check(!Shown(() => { asks++; return []; }, () => Ms(0)) && asks == 8, "a design that gives no tables is not waited for: " + asks);
            using var never = new ManualResetEventSlim();
            began = clock.Elapsed;
            Check(!Shown(() => { never.Wait(); return whole; }, () => Ms(0), silent: 300) && clock.Elapsed - began < Ms(5000), "it does nothing and never answers");
            began = clock.Elapsed;
            Check(!Shown(() => { never.Wait(); return whole; }, () => clock.Elapsed, most: 500) && clock.Elapsed - began < Ms(5000), "the time is over");
            never.Set();
            Check(!Shown(() => whole, () => null), "a program that ended");
            Check(!Shown(() => throw new EtabsException("gone"), () => Ms(0)), "a call that failed");
            // Tables that are there before the start are an earlier design's: then it is waited for as before.
            var design = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/DesignResults.cs"));
            Check(design.Contains("walls = WallDesign(e).Count == 0;", StringComparison.Ordinal) && design.IndexOf("walls = WallDesign(e).Count == 0;", StringComparison.Ordinal) < design.IndexOf("var why = PickMenu(pid, path);", StringComparison.Ordinal), "looked for before the menu is picked");
            Check(CsiProMax.Assistant.Etabs.ComEtabs.IsLong("start of the wall design: wait for its tables"), "a large design's answer may take longer than three minutes");
        });

        yield return ("run: a design started from the menu is waited for until the program is quiet, and a slow call is not called a licence message (2026-12-31)", () =>
        {
            // Busy for five looks, quiet for one, busy again, then quiet: done only after three quiet looks in a row.
            var steps = new Queue<int>([50, 50, 50, 50, 50, 0, 50, 0, 0, 0, 50]); var total = 0; var looks = 0;
            Check(CsiProMax.Assistant.Etabs.MenuCommand.Idle(() => { looks++; if (looks > 1) total += steps.Dequeue(); return TimeSpan.FromMilliseconds(total); }, TimeSpan.FromMilliseconds(20), 3, TimeSpan.FromMinutes(1)), "it became quiet");
            Check(steps.Count == 1, "looks left: " + steps.Count);
            Check(CsiProMax.Assistant.Etabs.MenuCommand.Idle(() => null, TimeSpan.FromMilliseconds(1), 3, TimeSpan.FromMinutes(1)), "a program that ended is not waited for");
            const string slow = "ETABS did not come back from \"read JointDispl for Modal\" within 3 minutes. A message may be waiting in ETABS's window (such as \"Analysis Complete\" or a licence notice): answer or close it there, then try again.";
            Check(RunLog.Plain(slow)?["kind"]?.GetValue<string>() == "hung", "a slow call");
            Check(RunLog.Plain(slow + " Open there now: CSI Licensing.")?["kind"]?.GetValue<string>() == "licence", "with a licence window seen");
            var api = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Etabs/ComEtabs.cs"));
            Check(api.Contains("(such as \\\"Analysis Complete\\\" or a licence notice)"), "the words left out are the link's own");
        });

        yield return ("run: a copy with its finished analysis is opened a second time before it is given up (2026-12-31)", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-analysed").FullName;
            try
            {
                var copy = Path.Combine(folder, "a (CSI ProMax run).EDB");
                File.WriteAllText(copy, "");
                Check(!EngineRun.Analysed(copy), "no result files, no analysis");
                File.WriteAllText(Path.ChangeExtension(copy, ".Y"), "");
                Check(EngineRun.Analysed(copy), "the program's result file beside it");
            }
            finally { Directory.Delete(folder, true); }
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            Check(run.IndexOf("&& Analysed(meshed))", StringComparison.Ordinal) is > 0 and var again && again < run.IndexOf("so the model goes in from its text file and the mesh is built again", StringComparison.Ordinal), "tried again before the copy is cleared");
        });

        yield return ("results check: every table the program lists with data is in the results, or named (Ahmed 2026-12-02: 'without missing anything')", () =>
        {
            var link = new Listing(new MemoryEtabs(), [new TableName("Story Forces", "Story Forces", false, 0), new TableName("Diaphragm Forces", "Diaphragm Forces", false, 0),
                new TableName("Joint Displacements", "Joint Displacements", false, 0), new TableName("Base Reactions", "Base Reactions", false, 0), new TableName("Pier Forces", "Pier Forces", false, 0)]);
            var content = new JsonObject
            {
                ["tables"] = new JsonObject
                {
                    ["Story Forces"] = new JsonObject { ["rows"] = new JsonArray(new JsonArray("a"), new JsonArray("b")) },
                    ["Base Reactions"] = new JsonObject { ["rows"] = new JsonArray(new JsonArray("a")) },
                },
                ["manifest"] = new JsonObject
                {
                    ["read_rows"] = new JsonObject { ["Story Forces"] = 2, ["Base Reactions"] = 3, ["Pier Forces"] = 0 },
                    ["left_out_for_time"] = new JsonArray("Diaphragm Forces"),
                },
            };
            var r = ResultsCheck.Run(link, content, ["JointDispl for LIVE: refused"], [], new HashSet<string> { "JointDispl" });
            Check(!r.Whole && r.Gaps == 3, "three gaps: " + string.Join(" / ", r.Lines));
            Check(r.Lines.Any(l => l.Contains("'Diaphragm Forces'") && l.Contains("time limit")), "a table the time limit ended");
            Check(r.Lines.Any(l => l.Contains("'Base Reactions': 1 of 3")), "rows fewer than given");
            Check(r.Lines.Any(l => l.Contains("JointDispl for LIVE")), "a load case not read by numbers");
            Check(!r.Lines.Any(l => l.Contains("Pier Forces") || l.Contains("'Joint Displacements'")), "an empty table, and one kept by numbers, are not gaps");
            content["tables"]!["Base Reactions"]!["rows"]!.AsArray().Add(new JsonArray("b"));
            content["tables"]!["Base Reactions"]!["rows"]!.AsArray().Add(new JsonArray("c"));
            content["tables"]!["Diaphragm Forces"] = new JsonObject { ["rows"] = new JsonArray() };
            Check(ResultsCheck.Run(link, content, [], [], new HashSet<string> { "JointDispl" }).Whole, "whole: " + string.Join(" / ", ResultsCheck.Run(link, content, [], [], new HashSet<string> { "JointDispl" }).Lines));
        });

        yield return ("results check: a large model's Run never asks for the forces its beams, columns and braces are designed for, and says so (large Run of 2027-01-01)", () =>
        {
            string[] slow = ["Design Forces - Beams", "Design Forces - Columns", "Design Forces - Braces"];
            TableName[] list = [.. slow.Append("Design Forces - Piers").Append("Story Forces").Select(n => new TableName(n, n, false, 0))];
            var link = new AskedFor(new Listing(new MemoryEtabs(), list));
            JsonObject Content() => new() { ["tables"] = new JsonObject { ["Base Reactions"] = new JsonObject { ["rows"] = new JsonArray(new JsonArray("a")) } }, ["manifest"] = new JsonObject { ["left_out_for_time"] = new JsonArray([.. list.Select(t => (JsonNode)t.Name)]) } };
            var content = Content();
            ResultsCheck.ReadCutForCases(link, content);
            Check(link.Asked.ContainsKey("Design Forces - Piers") && link.Asked.ContainsKey("Story Forces") && !slow.Any(link.Asked.ContainsKey), "asked: " + string.Join(", ", link.Asked.Keys));
            var lines = ResultsCheck.Run(link, content, [], [], new HashSet<string>()).Lines;
            Check(slow.All(n => lines.Any(l => l.Contains($"'{n}'") && l.Contains("open the run copy"))), "each is named: " + string.Join(" / ", lines));
            // The first read of the same Run leaves them too, with time left; a Run without a time limit (a small model) reads them.
            var was = Pack.ResultsBudget;
            try
            {
                foreach (var limit in new TimeSpan?[] { TimeSpan.FromMinutes(6), null })
                {
                    Pack.ResultsBudget = limit;
                    link.Asked.Clear();
                    Pack.Build(link, [], [], [], null, null, zip: false);
                    Check(slow.All(n => link.Asked.ContainsKey(n) == (limit is null)) && link.Asked.ContainsKey("Design Forces - Piers"), $"{limit}: {string.Join(", ", link.Asked.Keys)}");
                }
            }
            finally { Pack.ResultsBudget = was; }
        });
    }
}

/// <summary>A link that notes the load cases and combinations each table was read for ("cases|combos").</summary>
sealed class AskedFor(ICsiLink inner) : TesterBugTests.Forward(inner)
{
    public Dictionary<string, string> Asked { get; } = new(StringComparer.OrdinalIgnoreCase);
    public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
    {
        Asked[key] = string.Join(",", cases ?? []) + "|" + string.Join(",", combos ?? []);
        return base.ReadTable(key, cases, combos);
    }
}

/// <summary>A link with the table list given.</summary>
sealed class Listing(ICsiLink inner, IReadOnlyList<TableName> tables) : TesterBugTests.Forward(inner)
{
    public override IReadOnlyList<TableName> Tables() => tables;
}

/// <summary>A link whose program goes away after some calls (the program's window closed under the run).</summary>
sealed class GoneAfter(ICsiLink inner, int calls) : TesterBugTests.Forward(inner)
{
    private int _calls;
    public override object? Raw(string what, Func<dynamic, object?> work) => ++_calls > calls ? throw new InvalidOperationException("the program went away") : inner.Raw(what, work);
}

/// <summary>A link whose program objects come wrapped, as ComEtabs hands ETABS 23's (EtabsApi).</summary>
/// <summary>A program that answers an open with 0 and keeps the model it had, unless told otherwise.</summary>
public sealed class StuckModel
{
    public sealed class Counted { public int N; public int Count() => N; }
    public sealed class Files { public int Asked; public Action? Opens; public int OpenFile(string FileName) { Asked++; Opens?.Invoke(); return 0; } }
    public Counted FrameObj { get; } = new();
    public Counted AreaObj { get; } = new();
    public Counted PointObj { get; } = new();
    public Files File { get; } = new();
}

sealed class AtEnd(Action end) : IDisposable { public void Dispose() => end(); }

sealed class WrappedApi(ICsiLink inner, object api) : TesterBugTests.Forward(inner)
{
    public override object? Raw(string what, Func<dynamic, object?> work) => work(api);
}

/// <summary>A program that does not come back in time from one call for one load case, and refuses the next few things asked of it.</summary>
sealed class SlowOnce(ICsiLink inner, object api, string call, string loadCase) : TesterBugTests.Forward(inner)
{
    private int _busy;
    public int Asked;
    public override object? Raw(string what, Func<dynamic, object?> work)
    {
        if (_busy > 0) { _busy--; throw new EtabsException("still has not come back") { NoAnswer = true }; }
        if (!what.Contains(call) || !what.Contains(loadCase)) return work(api);
        Asked++;
        _busy = 3;
        throw new EtabsException("did not come back in time") { NoAnswer = true };
    }
}

namespace ETABSv1
{
    public enum eNumItemTypeElm { ObjectElm = 0, Element = 1, GroupElm = 2, SelectionElm = 3 }
    public interface cNumResultsSetup
    {
        int DeselectAllCasesAndCombosForOutput();
        int SetCaseSelectedForOutput(string name, bool selected);
        int SetComboSelectedForOutput(string name, bool selected);
        int SetOptionMultiStepStatic(int value);
        int GetOptionModeShape(ref int first, ref int last, ref bool all) => 0;
        int SetOptionModeShape(int first, int last, bool all) => 0;
    }
    public interface cNumResults
    {
        cNumResultsSetup Setup { get; }
        int JointDispl(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] Obj, ref string[] Elm, ref string[] LoadCase, ref string[] StepType, ref double[] StepNum, ref double[] U1);
        int AreaForceShell(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] Obj, ref string[] Elm, ref string[] PointElm, ref string[] LoadCase, ref string[] StepType, ref double[] StepNum, ref double[] F11);
    }
    public enum eNumUnits { kN_m_C = 6 }
    public interface cNumSapModel { cNumResults Results { get; } eNumUnits GetPresentUnits(); int SetPresentUnits(eNumUnits Units); }
    public sealed class NumFakeResults : cNumResults, cNumResultsSetup
    {
        public string Asked = "";
        public List<string> Selected = [];
        public int Calls;
        /// <summary>What the numbers are given times: a thousandth after another model was open, until the units are set again.</summary>
        public double Scale = 1;
        /// <summary>A load case the fake program refuses (answer 1) whenever it is asked for.</summary>
        public string Refuses = "";
        /// <summary>The calls each load case was read in, by how many were asked at once.</summary>
        public List<int> Sizes = [];
        public cNumResultsSetup Setup => this;
        public int DeselectAllCasesAndCombosForOutput() { Asked = ""; Selected = []; return 0; }
        public int SetCaseSelectedForOutput(string name, bool selected) { Asked = name; Selected.Add(name); return 0; }
        public int SetComboSelectedForOutput(string name, bool selected) { Asked = name; Selected.Add(name); return 0; }
        public int SetOptionMultiStepStatic(int value) => 0;
        public int JointDispl(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] Obj, ref string[] Elm, ref string[] LoadCase, ref string[] StepType, ref double[] StepNum, ref double[] U1)
        {
            if (Name != "All" || ItemTypeElm != eNumItemTypeElm.GroupElm) return 1;
            Calls++;
            if (Selected.Contains(Refuses)) return 1;
            var n = Selected.Count;
            NumberResults = 2 * n; Obj = [.. Selected.SelectMany(_ => new[] { "1", "2" })]; Elm = Obj; LoadCase = [.. Selected.SelectMany(c => new[] { c, c })];
            StepType = [.. Selected.SelectMany(_ => new[] { "", "" })]; StepNum = new double[2 * n]; U1 = [.. Selected.SelectMany((_, k) => new[] { (0.5 + k) * Scale, -0.25 * Scale })];
            return 0;
        }
        public int AreaForceShell(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] Obj, ref string[] Elm, ref string[] PointElm, ref string[] LoadCase, ref string[] StepType, ref double[] StepNum, ref double[] F11)
        {
            Calls++;
            Sizes.Add(Selected.Count);
            if (Selected.Contains(Refuses)) return 1;
            // Rows of the load cases come mixed, as the program gives them by object: the split goes by the load case.
            var rows = Selected.SelectMany(c => new[] { (c, "A1", 1.0), (c, "A2", 2.0) }).OrderBy(r => r.Item2).ToList();
            NumberResults = rows.Count; Obj = [.. rows.Select(r => r.Item2)]; Elm = Obj; PointElm = [.. rows.Select(_ => "~1")]; LoadCase = [.. rows.Select(r => r.c)];
            StepType = [.. rows.Select(r => r.c == "SPEC" ? "Max" : "")]; StepNum = new double[rows.Count];
            F11 = [.. rows.Select(r => r.Item3 * 1000 + Selected.IndexOf(r.c) + 0.123456789012)];
            return 0;
        }
    }
    public sealed class NumFakeModel : cNumSapModel
    {
        public NumFakeResults Results { get; } = new();
        cNumResults cNumSapModel.Results => Results;
        public eNumUnits GetPresentUnits() => eNumUnits.kN_m_C;
        public int SetPresentUnits(eNumUnits Units) { Results.Scale = 1; return 0; }
    }
}
