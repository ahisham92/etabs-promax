using System.Globalization;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>Every design code of SAP2000 26.3 in a .SDB: the code changed, its preferences and overwrites changed, the file saved and read
/// again (Ahmed 2026-12-24). CPM_SAP_DESIGN = the .sdb to try them on (Model-B has steel and concrete frames with overwrites); without it only the list of codes and items is checked.
/// CPM_SAP_DESIGN_ONLY = a regular expression on the kind and code (a large model); CPM_SAP_DESIGN_LIST = a file for the count of what is written and what is refused.</summary>
static class SdbDesignTests
{
    static readonly (string Kind, string Field)[] CodeFields = [("Steel", "SteelCode"), ("Concrete", "ConcCode"), ("Aluminum", "AlumCode"), ("Cold Formed", "ColdCode"), ("Concrete Shell", "ConcSCode")];

    static Dictionary<string, List<Dictionary<string, string>>> Rows(string file) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(file)).Text);

    /// <summary>The item has a place in the file, and a choice its words.</summary>
    static bool Known(string kind, char part, string code, string item) => SapDesign.InFile(kind, part, code, item);

    static string Other(string[] words, SapDesign.Place p, string now, int seq) => p.Type switch
    {
        'D' or 'U' => (0.41 + 0.013 * (seq + 1)).ToString("0.####", CultureInfo.InvariantCulture),
        'I' => (int.Parse(now, CultureInfo.InvariantCulture) + 4).ToString(CultureInfo.InvariantCulture),
        'B' => "#6",
        _ => words.Last(w => w.Length > 0 && !w.Equals(now, StringComparison.OrdinalIgnoreCase)),
    };

    static void That(bool right, string what) { if (!right) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        // What the clean-up of 0.4.130 and older left: unused sections deleted, and the design sections still on the places of before. Made here from a small model of ours.
        yield return ("sdb design: a file an older clean-up left with its design sections on the wrong place is found on opening, said, run from a mended copy and mended by a save (the pile model C4, 2027-01-01)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-astray-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-sap-slant.zip"), folder);
                var file = Directory.GetFiles(folder, "*.sdb", SearchOption.AllDirectories).Single();
                var model = ProgramModel.Open(file);
                var e = new SdbEdits(model);
                That(e.Mended is null && SdbEdits.DesignSectionsAstray(ProgramFile.Read(file)) is null, "a file SAP2000 saved has none");
                e.ClearResults();
                var root = model.Section(1);
                var (frames, sections) = (root.Field("Frames")!.Items!, root.Field("FrameSections")!.Items!);
                e.SetFrameOverwrites("Concrete", frames[0].Field("Name")!.Text, new Dictionary<string, string> { ["RLLF"] = "0.8" });
                e.CompleteFrameOverwrites();
                static IEnumerable<Value> Records(Value v) => v.Class == "S_ConcreteData" ? [v] : (v.Items ?? []).SelectMany(Records);
                var records = Records(root).ToList();
                That(records.Count > 2, $"{records.Count} records of design overwrites");
                // all one place too far; the second's was chosen by the engineer and is past the last section, the third's chosen and may be right
                for (var k = 0; k < records.Count; k++)
                {
                    var raw = records[k].Items![0]; raw.Bytes = (byte[])raw.Bytes.Clone();
                    BitConverter.GetBytes(k == 1 ? -(sections.Count + 1) : k == 2 ? -1 : BitConverter.ToInt32(raw.Bytes, 4) + 1).CopyTo(raw.Bytes, 4);
                }
                string Frame(int k) => frames[BitConverter.ToInt32(records[k].Items![0].Bytes, 0) - 1].Field("Name")!.Text;
                File.WriteAllBytes(file, model.Write());
                var faulty = File.ReadAllBytes(file);

                var opened = ProgramModelOpen.ReadItself(file) ?? throw new Exception("not read");
                var said = opened.Notes[0];
                That(said.Contains($"{records.Count - 1:N0} frames' design sections") && said.Contains("can't be trusted") && said.Contains($"chosen for frame {Frame(1)} can't be known") && said.Contains($"check the design section chosen for frame {Frame(2)}"), "said: " + said);
                That(EngineRun.SourceToRunFrom(opened.Model, CsiProgram.Sap2000) is null && EngineRun.EditedSource(opened.Model, CsiProgram.Sap2000) == Path.GetFullPath(file), "a run never takes the file as it is");
                var copy = Path.Combine(folder, "run copy.sdb");
                That(EngineRun.EditIntoCopy(CsiProgram.Sap2000, file, opened.Model, copy).Path == copy && SdbEdits.DesignSectionsAstray(ProgramFile.Read(copy)) is null, "the run's copy is right");
                That(File.ReadAllBytes(file).SequenceEqual(faulty), "the engineer's file is as it was until a save");

                var engine = new OfflineEtabs();
                engine.Replace(opened.Model, "");
                engine.SaveIntoOpenedFile();
                That(SdbEdits.DesignSectionsAstray(ProgramFile.Read(file)) is null && engine.Model.OpenedFrom!.Mended is null, "mended by the save");
                var after = ProgramModelOpen.ReadItself(file)!;
                That(!after.Notes[0].Contains("trusted") && EngineRun.SourceToRunFrom(after.Model, CsiProgram.Sap2000) is not null, "opened again it is a file like any other");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("sdb design: the design results SAP2000 saves after the concrete overwrites are read only when its preferences say so (DR save, 2026-12-24)", () =>
        {
            var layouts = RecordLayouts.Parse("Section@1: o:ConcretePreferences Z(L(b):Overwrites) D(L(o)):Results b:Next\nS_ConcretePreferences@17: x2\nS_ConcreteEnvelopes@1: r");
            static byte[] Record(string name, int format, params byte[] body) => [1, (byte)name.Length, .. System.Text.Encoding.ASCII.GetBytes(name), .. BitConverter.GetBytes(format), .. body];
            byte[] envelopes = [1, 2, 0, 0, 0, .. Record("S_ConcreteEnvelopes", 1, 5, 6, 7), .. Record("S_ConcreteEnvelopes", 1, 8)];
            byte[] none = [.. Record("S_ConcretePreferences", 17, 9, 0), 0, 4];
            byte[] designed = [.. Record("S_ConcretePreferences", 17, 9, 1), 0, .. envelopes];
            var section = new RecordReader(none, layouts).ReadSection(1, 0, none.Length);
            That(section.Items![2].Items is null && section.Items[3].Number == 4 && new RecordReader(none, layouts).CheckSection(1, 0, none.Length), "not designed: nothing between");
            var whole = RecordLayouts.Parse("Section@1: o:ConcretePreferences Z(L(b):Overwrites) D(L(o)):Results\nS_ConcretePreferences@17: x2\nS_ConcreteEnvelopes@1: r");
            section = new RecordReader(designed, whole).ReadSection(1, 0, designed.Length);
            That(section.Items![2].Items?[0].Items?.Count == 2 && new RecordReader(designed, whole).CheckSection(1, 0, designed.Length), "designed: a record a frame, written back the same");
        });
        // The older versions' layout of 2026-12-30 took the version blocks away, and a model's first design overwrite, cable section and
        // tendon section were refused; only a real file showed it.
        yield return ("sdb design: the places of a model's first design overwrites, cable and tendon sections are found, in a version block or not", () =>
        {
            static Value V(RecordLayouts.Kind kind, string? name = null, params Value[] items) => new() { Kind = kind, Name = name, Items = [.. items] };
            foreach (var inBlock in new[] { false, true })
            {
                Value[] Block(params Value[] of) => inBlock ? [V(RecordLayouts.Kind.Group, null, of)] : of;
                var (cables, tendons, first, results) = (V(RecordLayouts.Kind.Present), V(RecordLayouts.Kind.Present), V(RecordLayouts.Kind.Present), V(RecordLayouts.Kind.Present));
                var model = V(RecordLayouts.Kind.Group, null, [.. Block(V(RecordLayouts.Kind.List, "LinkProperties"), V(RecordLayouts.Kind.List, "FDLinkProperties"), cables, tendons, V(RecordLayouts.Kind.List, "NamedFrameModifiers")),
                    V(RecordLayouts.Kind.Record, "SteelPreferences"), .. Block(first, results), V(RecordLayouts.Kind.Record, "ConcretePreferences")]);
                That(SdbEdits.PlacesAfter(model, "LinkProperties") is [var c, var t] && ReferenceEquals(c, cables) && ReferenceEquals(t, tendons), $"the sections' places, in a block: {inBlock}");
                That(SdbEdits.PlacesAfter(model, "SteelPreferences") is [var o, _] && ReferenceEquals(o, first), $"the overwrites' place, in a block: {inBlock}");
                That(SdbEdits.PlacesAfter(model, "ConcretePreferences").Count == 0 && SdbEdits.PlacesAfter(model, "AluminumPreferences").Count == 0, "a place the model does not have");
            }
            // The shipped layout has them where the code looks: right after the record, by the list's own name.
            var fields = RecordLayouts.Shipped("SAP2000").OfSection(1)!.SelectMany(f => f.Kind is RecordLayouts.Kind.Group or RecordLayouts.Kind.Since ? f.Items! : [f]).ToList();
            List<string?> After(string name) => [.. fields.Skip(fields.FindIndex(f => f.Name == name) + 1).SkipWhile(f => f.Name == "FDLinkProperties").TakeWhile(f => f.Name is null).Where(f => f.Kind == RecordLayouts.Kind.Present).Select(f => f.Items![0].Name)];
            That(After("LinkProperties") is ["CableSections", "TendonSections"], "the layout's cable and tendon sections: " + string.Join(", ", After("LinkProperties")));
            foreach (var kind in new[] { "Steel", "Concrete", "Aluminum", "ColdFormed" })
                That(After(kind + "Preferences").FirstOrDefault() == kind + "Overwrites", $"the layout's {kind} overwrites: {string.Join(", ", After(kind + "Preferences"))}");
        });
        // A small .sdb of our own saved after a concrete design (not in the repo): it opens, is written back the same, and a change drops the results.
        if (Environment.GetEnvironmentVariable("CPM_SAP_DESIGNED") is { Length: > 0 } after)
            yield return ("sdb design: a file saved after a concrete design opens, and a change drops the design with the analysis", () =>
            {
                static bool Has(byte[] data) => data.AsSpan().IndexOf("S_ConcreteEnvelopes"u8) >= 0;
                var file = ProgramFile.Read(after);
                That(Has(file.Data) && ProgramFile.Read(ProgramModel.Open(file).Write()).Data.AsSpan().SequenceEqual(file.Data), "written back the same");
                var model = ProgramModel.Open(ProgramFile.Read(after));
                new SdbEdits(model).ClearResults();
                var cleared = ProgramFile.Read(model.Write());
                That(!Has(cleared.Data), "the design results are gone");
                var (before, now) = (CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(after)).Text), CsiTableText.Parse(SdbModel.S2k(cleared).Text));
                That(before.Count > 20 && before.Keys.Any(k => k.Contains("ALUMINUM DESIGN - AA 2015", StringComparison.OrdinalIgnoreCase)) && before.Keys.Any(k => k.Contains("COLD FORMED DESIGN - AISI-16", StringComparison.OrdinalIgnoreCase)) && before.Keys.All(k => now.TryGetValue(k, out var rows) && rows.Count == before[k].Count), "every table is still there");
            });
        if (Environment.GetEnvironmentVariable("CPM_SAP_BIG_MODELB") is { Length: > 0 } designed)
            yield return ("sdb design: a frame added to a model with design overwrites gets its record, or SAP2000 drops them all", () =>
            {
                var model = ProgramModel.Open(ProgramFile.Read(designed));
                var edits = new SdbEdits(model);
                edits.ClearResults();
                var t = Rows(designed);
                var ends = t["CONNECTIVITY - FRAME"].ToDictionary(r => r["Frame"]);
                var used = t["FRAME SECTION ASSIGNMENTS"].GroupBy(r => r["AnalSect"]).Select(g => (Section: g.Key, Ends: ends[g.First()["Frame"]])).ToList();
                foreach (var (section, at) in used) edits.AddFrame(at["JointI"], at["JointJ"], section, "CPM-" + section);
                edits.CompleteFrameOverwrites();
                var frames = ProgramModel.Open(ProgramFile.Read(model.Write())).Section(1).Field("Frames")!.Items!;
                foreach (var (list, design) in new[] { ("SteelOverwrites", 1), ("ConcreteOverwrites", 2) })
                    That(frames.Where(x => x.Items![52].Number == design) is var of && of.Any() && of.All(x => x.Items![53].Number > 0) && of.Select(x => x.Items![53].Number).Distinct().Count() == of.Count(), $"{list}: a record of its own for each frame");
            });
        // SAP2000's own saves of each code with every setting given a value of its own through its tables (PC script DS; not in the repo):
        // each value SAP2000 said it took is read at the same setting, or not shown at all where no place is known.
        if (Environment.GetEnvironmentVariable("CPM_SAP_DESIGN_SAVES") is { Length: > 0 } saves)
            yield return ("sdb design saves: every setting SAP2000 took reads as SAP2000 said", () =>
            {
                var faults = new List<string>();
                int right = 0, unread = 0;
                static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase) || double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var g) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && Math.Abs(g - s) <= 1e-5 * Math.Max(1e-3, Math.Abs(s));
                foreach (var folder in Directory.GetDirectories(saves).Where(f => File.Exists(Path.Combine(f, "log.txt")) && File.Exists(Path.Combine(f, Path.GetFileName(f) + "-1.sdb"))).Order())
                {
                    var name = Path.GetFileName(folder);
                    var log = File.ReadAllLines(Path.Combine(folder, "log.txt"));
                    if (log.Select(l => System.Text.RegularExpressions.Regex.Match(l, @"PLAN (.+?) \| (.+)$")).FirstOrDefault(m => m.Success) is not { } plan) continue;
                    // "kind | the code's name for SetCode", then its name in the tables when that is another one.
                    var (kind, code) = (plan.Groups[1].Value, plan.Groups[2].Value.Split(" | ")[^1].Trim());
                    var read = new Dictionary<int, Dictionary<string, List<Dictionary<string, string>>>>();
                    var missing = new List<string>();
                    // What a code starts with (file 0): " WAS item=value | item=value"; an item SAP2000 shows empty (the ASD factors of an LRFD model) is left out.
                    if (log.LastOrDefault(l => l.Contains(" WAS ")) is { } was && File.Exists(Path.Combine(folder, name + "-0.sdb")))
                    {
                        var first = Rows(Path.Combine(folder, name + "-0.sdb")).GetValueOrDefault(SapDesign.Table('P', kind, code))?.FirstOrDefault();
                        foreach (var pair in was[(was.IndexOf(" WAS ", StringComparison.Ordinal) + 5)..].Split(" | ").Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[1].Trim().Length > 0))
                            if (first?.GetValueOrDefault(pair[0]) is not { } shown) { unread++; missing.Add(pair[0]); }
                            else if (Same(shown, pair[1].Trim())) right++;
                            // SAP2000's own table says Yes for TS 500's seismic zone and takes no other word; the record holds 5, Zone 4, as AASHTO's does.
                            // SAP2000's table says Program Determined for ACI 350-20's durability whatever its form and its file have (D9, 2026-12-31).
                            else if (pair[0] == "CDurability" && pair[1].Trim() == "Program Determined") unread++;
                            else if (pair[0] == "Zone" && pair[1].Trim() == "Yes" && code.StartsWith("TS 500", StringComparison.Ordinal)) unread++;
                            else faults.Add($"{name} {kind} {code} file 0 {pair[0]}: SAP2000 {pair[1]}, read {shown}");
                    }
                    foreach (var line in log)
                    {
                        if (System.Text.RegularExpressions.Regex.Match(line, @" TAKEN (?:bit (\d+) )?(?:overwrite (\S+) )?(\S+) sent .* now (.*)$") is not { Success: true } m) continue;
                        var file = m.Groups[1].Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) + 2 : 1;
                        var path = Path.Combine(folder, $"{name}-{file}.sdb");
                        if (!File.Exists(path)) continue;
                        if (!read.TryGetValue(file, out var t)) t = read[file] = Rows(path);
                        var (frame, item, said) = (m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value.Trim());
                        var row = t.GetValueOrDefault(SapDesign.Table(frame.Length > 0 ? 'O' : 'P', kind, code))?.FirstOrDefault(r => frame.Length == 0 || r["Frame"] == frame);
                        if (row?.GetValueOrDefault(item) is not { } got) { unread++; missing.Add(item); }
                        else if (Same(got, said)) right++;
                        else faults.Add($"{name} {kind} {code} file {file} {frame} {item}: SAP2000 {said}, read {got}");
                    }
                    if (missing.Count > 0) Console.WriteLine($"      {name} {kind} {code}: not read {string.Join(", ", missing.Distinct())}");
                }
                Console.WriteLine($"      {right} settings read as SAP2000 said, {faults.Count} differ, {unread} not read");
                if (faults.Count > 0) throw new Exception(string.Join("\n", faults.Take(40)));
            });
        // The Engine's files for the one check in SAP2000 (Ahmed 2026-12-30: one check for everything): settings that go in at the Run, a row in each
        // design table kept beside the file, and settings at an inferred place. CPM_SAP_CHECK_FROM = a model of ours saved after its analysis
        // and design (DR.sdb), so a new design code on an analysed model is checked too; CPM_SAP_CHECK_OUT = the folder to write.
        if (Environment.GetEnvironmentVariable("CPM_SAP_CHECK_OUT") is { Length: > 0 } kout)
            yield return ("sdb design: the files of the one SAP2000 check", () =>
            {
                void Make(string name, string steel, string conc, string alum, string cold, string shell, Action<Dictionary<string, List<Dictionary<string, string>>>, Action<string, string, string, string[]>> put)
                {
                    var from = Environment.GetEnvironmentVariable("CPM_SAP_CHECK_FROM")!;
                    string one = Path.Combine(kout, name + "-code.sdb"), to = Path.Combine(kout, name + ".sdb");
                    var now = Rows(from); var pc = now["PROGRAM CONTROL"][0];
                    (pc["SteelCode"], pc["ConcCode"], pc["AlumCode"], pc["ColdCode"], pc["ConcSCode"]) = (steel, conc, alum, cold, shell);
                    var s1 = SdbSave.Save(from, now, one); That(s1.Refused.Count == 0, name + ": " + string.Join("; ", s1.Refused));
                    if (!File.Exists(one)) File.Copy(from, one);
                    now = Rows(one); var sent = new List<string>();
                    void Row(string table, string key, string obj, string[] kv)
                    {
                        table = table.ToUpperInvariant();
                        if (!now.TryGetValue(table, out var rows)) rows = now[table] = [];
                        var row = key == "" ? rows.FirstOrDefault() : key == "+" ? null : rows.FirstOrDefault(r => r.GetValueOrDefault(key) == obj);
                        if (row is null) { rows.Add(row = new(StringComparer.OrdinalIgnoreCase)); if (key.Length > 1) row[key] = obj; }
                        for (var i = 0; i < kv.Length; i += 2) { row[kv[i]] = kv[i + 1]; sent.Add($"{table}|{obj}|{kv[i]}|{kv[i + 1]}"); }
                    }
                    put(now, Row);
                    var s2 = SdbSave.Save(one, now, to); That(s2.Refused.Count == 0, name + ": " + string.Join("; ", s2.Refused));
                    if (!File.Exists(to)) File.Copy(one, to); // everything beside the file, nothing in it
                    if (s2.Kept.Count > 0) SapKept.Write(s2.Kept, to);
                    File.WriteAllLines(Path.Combine(kout, name + ".txt"), sent.Concat(s2.NotProven.Select(x => "not proven: " + x)).Append("kept: " + SapKept.Names(s2.Kept)));
                    Console.WriteLine("      " + name + " kept " + SapKept.Names(s2.Kept) + " | " + string.Join(" | ", s2.NotProven).Replace("\n", " "));
                    File.Delete(one);
                }
                Make("K1", "AISC-ASD89", "Indian IRC 112-2020", "AA 2015", "AISI-16", "ACI 350-20", (now, row) =>
                {
                    row("Preferences - Steel Design - AISC-ASD89", "", "", ["CmTol", "0.21", "CbTol", "0.13"]);
                    row("Overwrites - Concrete Design - Indian IRC 112-2020", "Frame", "DSC1", ["Phief", "1.7"]);
                    row("Overwrites - Cold Formed Design - AISI-16", "Frame", "DSF1", ["WithHole", "Yes"]);
                    row("Overwrites - Concrete Shell Design - ACI 350-20", "Area", now["CONNECTIVITY - AREA"][0]["Area"], ["CoverTop1", "0.041", "CoverTop2", "0.052"]);
                    row("Frame Design Bracing - Point", "+", "DSS1", ["Frame", "DSS1", "Type", "Top", "DistType", "RelDist", "RelDist", "0.4"]);
                    row("Frame Design Bracing - Uniform", "+", "DSS2", ["Frame", "DSS2", "Type", "Bottom", "DistType", "RelDist", "RelDistA", "0.2", "RelDistB", "0.7"]);
                    row("Area Design Requests", "+", "1", ["Request", "1", "Group", "ALL", "LoadCombo", now["COMBINATION DEFINITIONS"].First()["ComboName"]]);
                    row("Steel Frame Design Lateral Displacement Targets", "+", "DEAD", ["StaticCase", "DEAD", "PointObj", "5", "MaxDispl", "0.011", "Active", "Yes"]);
                    row("Steel Frame Design Time Period Targets", "+", "MODAL", ["ModalCase", "MODAL", "ModeNum", "1", "Period", "0.9", "Active", "Yes"]);
                });
                Make("K2", "EN 1993-1-1:2005", "Eurocode 2-2004", "EN 1999:2007", "Eurocode 3 1-3 2006", "Eurocode 2-2004", (now, row) =>
                {
                    row("Overwrites - Steel Design - EN 1993-1-1:2005", "Frame", "DSS1", ["ZaProgDet", "No", "Za", "0.11", "ZsProgDet", "No", "Zs", "0.07"]);
                    row("Overwrites - Concrete Design - Eurocode 2-2004", "Frame", "DSC1", ["BracedMajor", "Yes", "BracedMinor", "Yes"]);
                    row("Overwrites - Aluminum Design - EN 1999:2007", "Frame", "DSA1", ["C1C2C3Option", "Method 2"]);
                    row("Overwrites - Cold Formed Design - Eurocode 3 1-3 2006", "Frame", "DSF1", ["ZaProgDet", "No", "Za", "0.05"]);
                });
                Make("K3", "Chinese 2010", "Chinese 2010", "AA 2015", "AISI-16", "Eurocode 2-2004", (now, row) =>
                {
                    row("Overwrites - Steel Design - Chinese 2010", "Frame", "DSS1", ["FictShear", "Yes"]);
                });
            });
        // A shell section's reinforcement for concrete shell design (2026-12-30). CPM_SAP_SHELL = a .sdb with a shell section and a rebar
        // material (pc-captures/sap-vars/v021.sdb): two layers with four covers, back to Default, and a new section with one layer.
        if (Environment.GetEnvironmentVariable("CPM_SAP_SHELL") is { Length: > 0 } shells)
            yield return ("sdb design: a shell section's reinforcing layers and covers go into the .sdb", () =>
            {
                const string table = "AREA SECTION PROPERTY DESIGN PARAMETERS", sections = "AREA SECTION PROPERTIES";
                var folder = Directory.CreateTempSubdirectory("cpm-shell").FullName;
                try
                {
                    string At(string n) => Path.Combine(folder, n + ".sdb");
                    var now = Rows(shells);
                    var name = now[table][0]["Section"];
                    foreach (var (k, v) in new[] { ("RebarOpt", "Two Layers"), ("CoverTop1", "0.041"), ("CoverTop2", "0.052"), ("CoverBot1", "0.063"), ("CoverBot2", "0.074") }) now[table][0][k] = v;
                    var saved = SdbSave.Save(shells, now, At("a"));
                    That(saved.Refused.Count == 0, "two layers: " + string.Join("; ", saved.Refused.Concat(saved.Edits)));
                    That(!saved.NotProven.Any(x => x.Contains("Two Layers", StringComparison.Ordinal) || x.Contains("Cover", StringComparison.Ordinal)), "two layers and covers are proven (SAP2000's own save, 2026-12-30): " + string.Join("; ", saved.NotProven));
                    var a = Rows(At("a"));
                    var row = a[table].First(r => r["Section"] == name);
                    That(row["RebarOpt"] == "Two Layers" && row["CoverTop1"] == "0.041" && row["CoverTop2"] == "0.052" && row["CoverBot1"] == "0.063" && row["CoverBot2"] == "0.074", "two layers read back: " + string.Join(" ", row));
                    // Back to Default as the Engine's form leaves it: no row at all.
                    a[table].RemoveAll(r => r["Section"] == name);
                    saved = SdbSave.Save(At("a"), a, At("b"));
                    That(saved.Refused.Count == 0, "back to Default: " + string.Join("; ", saved.Refused));
                    var b = Rows(At("b"));
                    row = b[table].First(r => r["Section"] == name);
                    That(row["RebarOpt"] == "Default" && row["RebarMat"] == "None" && !row.ContainsKey("CoverTop1"), "Default read back: " + string.Join(" ", row));
                    // A new section with one layer.
                    b[sections].Add(new(b[sections].First(r => r["Section"] == name), StringComparer.OrdinalIgnoreCase) { ["Section"] = "CPM-SH" });
                    b[table].Add(new(StringComparer.OrdinalIgnoreCase) { ["Section"] = "CPM-SH", ["RebarOpt"] = "One Layer", ["CoverTop1"] = "0.05", ["CoverTop2"] = "0.06" });
                    saved = SdbSave.Save(At("b"), b, At("c"));
                    That(saved.Refused.Count == 0, "a new section: " + string.Join("; ", saved.Refused));
                    row = Rows(At("c"))[table].First(r => r["Section"] == "CPM-SH");
                    // A brace and a target: beside the file, shown again when it is opened.
                    var c = Rows(At("c"));
                    c["FRAME DESIGN BRACING - POINT"] = [new() { ["Frame"] = c["CONNECTIVITY - FRAME"][0]["Frame"], ["Type"] = "Top", ["DistType"] = "RelDist", ["RelDist"] = "0.5" }];
                    saved = SdbSave.Save(At("c"), c, At("d"));
                    That(saved.Refused.Count == 0 && saved.Kept.Count == 4, "a brace kept: " + string.Join("; ", saved.Refused) + " " + SapKept.Names(saved.Kept));
                    That(SdbModel.Read(ProgramFile.Read(At("c")), "c", saved.Kept).DefinitionTables?.GetValueOrDefault("Frame Design Bracing - Point") is [var brace] && brace["RelDist"] == "0.5", "a brace shown again");
                    That(row["RebarOpt"] == "One Layer" && row["CoverTop1"] == "0.05" && row["CoverTop2"] == "0.06" && !row.ContainsKey("CoverBot1"), "a new section read back: " + string.Join(" ", row));
                }
                finally { Directory.Delete(folder, true); }
            });
        if (Environment.GetEnvironmentVariable("CPM_SAP_NPW") is { Length: > 0 } words1)
            yield return ("sdb design: six choices set in the Engine are the record SAP2000 26.3 saved for the same word, byte for byte (NPW 2026-12-31, CPM_SAP_NPW)", () =>
            {
                foreach (var (first, field, table, record, sent) in new[] { ("AM", "AnalysisMethod", "PREFERENCES - STEEL DESIGN - EN 1993-1-1:2022", "SteelPreferences", "EM~M0~M1~M2~M3~M4~M5"), ("NS", "NSInteractionMethod", "PREFERENCES - STEEL DESIGN - NORSOK N-004 2013", "SteelPreferences", "Method A~Method B"),
                    ("PD", "PDelta", "PREFERENCES - COLD FORMED DESIGN - EUROCODE 3 1-3 2006", "ColdFormedPreferences", "No~Yes"), ("MB", "MemberBucklingInteractionEquation", "PREFERENCES - COLD FORMED DESIGN - EUROCODE 3 1-3 2006", "ColdFormedPreferences", "6.61/6.62 & 6.36 Biaxial~6.61/6.62~6.36 Uniaxial~6.36 Biaxial~6.61/6.62 & 6.36 Uniaxial"),
                    ("CO", "Country", "PREFERENCES - CONCRETE DESIGN - EUROCODE 2-2023", "ConcretePreferences", "CEN Default~United Kingdom~Slovenia~Norway~Germany~Ireland"), ("CD", "CDurability", "PREFERENCES - CONCRETE DESIGN - ACI 350-20", "ConcretePreferences", "No~Yes") })
                {
                    string At(int n) => Path.Combine(words1, $"W-{first}{n}.sdb");
                    static string Bytes(string file, string name) { using var ms = new MemoryStream(); RecordReader.Write(ProgramModel.ReadOnly(ProgramFile.Read(file)).Section(1).Field(name)!, ms); return Convert.ToHexString(ms.ToArray()); }
                    var list = sent.Split('~');
                    for (var i = 1; i <= list.Length; i++)
                    {
                        var t = CsiTableText.Parse(CsiProMax.S2k.S2kWriter.Write(SdbSave.Open(At(i))).Text);
                        That(t[table][0][field] == list[i - 1], $"{first}{i} read as {t[table][0][field]}, not {list[i - 1]}");
                        if (i == 1) continue;
                        var o = Path.Combine(Path.GetTempPath(), $"cpm-npw-{first}{i}-{Environment.ProcessId}.sdb");
                        try
                        {
                            t = CsiTableText.Parse(CsiProMax.S2k.S2kWriter.Write(SdbSave.Open(At(1))).Text);
                            t[table][0][field] = list[i - 1];
                            var saved = SdbSave.Save(At(1), t, o);
                            That(saved.Refused.Count == 0 && saved.Kept.Count == 0 && saved.NotProven is not { Count: > 0 }, $"{first}{i}: {string.Join("; ", saved.Refused)} {SapKept.Names(saved.Kept)} {string.Join("; ", saved.NotProven ?? [])}");
                            That(Bytes(o, record) == Bytes(At(i), record), $"{first}{i}: {record} is not SAP2000's");
                        }
                        finally { File.Delete(o); }
                    }
                }
            });
        yield return ("sdb design: a setting SAP2000's file has no known place for is kept beside it and shown again (Ahmed 2026-12-24)", () =>
        {
            Dictionary<string, List<Dictionary<string, string>>> tables = new(StringComparer.OrdinalIgnoreCase)
            {
                ["PROGRAM CONTROL"] = [new() { ["SteelCode"] = "Norsok N-004 2013", ["ConcCode"] = "Indian IRC 112-2020", ["ConcSCode"] = "ACI 350-20" }],
                ["PREFERENCES - STEEL DESIGN - NORSOK N-004 2013"] = [new() { ["PatLLF"] = "0.75", ["NSInteractionMethod"] = "Method B" }],
                ["OVERWRITES - CONCRETE DESIGN - INDIAN IRC 112-2020"] = [new() { ["Frame"] = "7", ["Phief"] = "0.5", ["XLMajor"] = "0.9" }, new() { ["Frame"] = "8", ["Phief"] = "0.5" }],
                ["OVERWRITES - CONCRETE SHELL DESIGN - ACI 350-20"] = [new() { ["Area"] = "3", ["CoverTop1"] = "0.05" }],
            };
            var kept = SapKept.TakeOut(tables);
            That(string.Join("; ", kept.Select(k => $"{k.Object} {k.Field} {k.Value}").Order()) == "3 CoverTop1 0.05; 7 Phief 0.5; 8 Phief 0.5", "kept: " + SapKept.Names(kept));
            // A table kept whole: every brace of a frame a row, one of a frame that is gone left out, and shown again beside the file's own tables.
            Dictionary<string, List<Dictionary<string, string>>> braced = new(StringComparer.OrdinalIgnoreCase)
            {
                ["CONNECTIVITY - FRAME"] = [new() { ["Frame"] = "7" }],
                ["FRAME DESIGN BRACING - POINT"] = [new() { ["Frame"] = "7", ["Type"] = "Top", ["DistType"] = "RelDist", ["RelDist"] = "0.25" }, new() { ["Frame"] = "7", ["Type"] = "Top", ["DistType"] = "RelDist", ["RelDist"] = "0.75" }, new() { ["Frame"] = "9", ["Type"] = "Top" }],
            };
            var rows = SapKept.TakeOut(braced);
            That(rows.TrueForAll(k => k is { WholeRow: true, Key: "#Frame" }) && rows.Where(k => k.Field == "RelDist").Select(k => k.Object + " " + k.Value).SequenceEqual(["1 0.25", "2 0.75"]) && !braced.ContainsKey("FRAME DESIGN BRACING - POINT"), "braces kept row by row: " + SapKept.Names(rows));
            That(SapKept.Names(rows) == "frame design bracing - point 7", SapKept.Names(rows));
            That(tables["OVERWRITES - CONCRETE DESIGN - INDIAN IRC 112-2020"].Count == 1 && !tables.ContainsKey("OVERWRITES - CONCRETE SHELL DESIGN - ACI 350-20") && tables["PREFERENCES - STEEL DESIGN - NORSOK N-004 2013"][0].Count == 2, "the rest stays for the file");
            var folder = Directory.CreateTempSubdirectory("cpm-kept").FullName;
            try
            {
                var sdb = Path.Combine(folder, "a.sdb");
                File.WriteAllText(sdb, "one");
                SapKept.Write(kept, sdb);
                That(!SapKept.Changed(kept, sdb) && SapKept.Changed([], sdb) && SapKept.Read(sdb) is { Items.Count: 3, Said: "" }, "read again");
                File.WriteAllText(sdb, "saved in SAP2000 since");
                That(SapKept.Read(sdb) is { Items.Count: 0, Said.Length: > 0 } && File.Exists(SapKept.AsideFor(sdb)), "not put into another file");
                SapKept.Write([], sdb);
                That(!File.Exists(SapKept.FileFor(sdb)), "nothing to keep, no file");
            }
            finally { Directory.Delete(folder, true); }
            // At the Run: what SAP2000 shows after it was sent is taken, the rest is named; a code set again goes in with its own row.
            var missing = CsiProMax.Assistant.Sap2000.SapDesignAtRun.Missing([new(StringComparer.OrdinalIgnoreCase) { ["Frame"] = "7", ["Phief"] = "0.5" }], kept.Where(k => k.Key == "Frame").ToList());
            That(missing.Count == 1 && missing[0].Object == "8", "the one not taken is named");
            // What goes into the file at a sister code's or ETABS's place is laid beside what SAP2000 reads there; the program's own is no question.
            Dictionary<string, List<Dictionary<string, string>>> inferred = new(StringComparer.OrdinalIgnoreCase)
            {
                ["PROGRAM CONTROL"] = [new() { ["SteelCode"] = "Italian NTC 2008" }],
                ["OVERWRITES - STEEL DESIGN - ITALIAN NTC 2008"] = [new() { ["Frame"] = "7", ["C1C2C3Option"] = "Method 2 - General", ["Ly"] = "0.9" }, new() { ["Frame"] = "8", ["C1C2C3Option"] = "Program Determined" }],
            };
            That(SapKept.TakeOut(inferred).Count == 0 && !CsiProMax.Assistant.Sap2000.SapDesignAtRun.InferredItems(inferred, new HashSet<string>()).Any(), "none of a listed code is inferred any more (D9C)");
            foreach (var code in new[] { "Italian NTC 2008", "Italian NTC 2018" }) That(SapDesign.Words("Steel", 'O', code, "C1C2C3Option").SequenceEqual(["Method 1 - ENV 1993-1-1:1992", "Method 2 - General", "Method 3 - User Defined"]) && !SapDesign.Inferred("Steel", 'O', code, "C1C2C3Option"), code + "'s C1, C2, C3 option");
            That(CsiProMax.Assistant.Sap2000.SapDesignAtRun.SameCode("Concrete", "CSA A23.3-19", "CSA-A233-19") && !CsiProMax.Assistant.Sap2000.SapDesignAtRun.SameCode("Concrete", "ACI 318-99", "Chinese 2010"), "a code by either name");
            That(CsiProMax.Assistant.Sap2000.SapDesignAtRun.ToPut(tables, new HashSet<string> { "Steel" }).Select(i => i.Field).SequenceEqual(["PatLLF", "NSInteractionMethod"]), "a code set again: its preferences");
        });
        // SAP2000 26.3 asked for the preferences of a code the model does not have lists 10 tables after the next analysis, and no result can be read (COD2, 2026-12-31).
        yield return ("sdb design codes: a design table SAP2000 does not list now is never asked for, by the Run or the chat's tables", () =>
        {
            var api = new OneDesignTable();
            var link = new SafeMemory(new CsiProMax.Assistant.Etabs.MemoryEtabs(), new object(), CsiProMax.Assistant.Etabs.CsiProgram.Sap2000) { Api = api };
            That(CsiProMax.Assistant.Sap2000.SapDesignAtRun.Rows(link, "Preferences - Steel Design - AISC-LRFD99").Count == 0 && api.DatabaseTables.Asked.Count == 0, "the Run asked for it");
            That(CsiProMax.Assistant.Sap2000.SapDesignAtRun.Rows(link, OneDesignTable.Has).Single()["THDesign"] == "Envelopes", "the one it has");
            try { CsiProMax.Assistant.Etabs.EditableTables.Put(link, "Preferences - Steel Design - AISC-LRFD99", "", [], "test"); throw new Exception("it was sent"); }
            catch (CsiProMax.Assistant.Etabs.EtabsException ex) { That(ex.Message.Contains("Set the design code first") && api.DatabaseTables.Asked.Count == 1, ex.Message); }
        });
        // SAP2000 26.3 opens a file of these two steel codes as "False" and gives no result tables from it, so the Run's copy opens under another one (CODE3's Run and COD4, 2026-12-31).
        yield return ("sdb design codes: a model of steel code AASHTO LRFD 2007 or 2020 goes to the Run under a code SAP2000 opens, and its own is set with its settings after that", () =>
        {
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            int given = run.IndexOf("SapDesignAtRun.UnderACodeItOpens(meshed)", StringComparison.Ordinal), opened = run.IndexOf("window = meshed is not null ? ScratchProgram.Start(", StringComparison.Ordinal);
            That(given > 0 && given < opened, "before SAP2000 opens it");
            // CPM_SAP_CODE3: the Engine's file CODE3.sdb (pc-captures/one-check/results/CODERUNS, SAP2000 26.3's model K1 with this code).
            if (Environment.GetEnvironmentVariable("CPM_SAP_CODE3") is not { Length: > 0 } own) return;
            var copy = Path.Combine(Path.GetTempPath(), "cpm-code3.sdb");
            try
            {
                File.Copy(own, copy, true);
                Dictionary<string, List<Dictionary<string, string>>> Of(string path) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text);
                That(Of(copy)["PROGRAM CONTROL"][0]["SteelCode"] == "AASHTO LRFD 2020", "the file's own");
                CsiProMax.Assistant.Sap2000.SapDesignAtRun.UnderACodeItOpens(copy);
                That(Of(copy)["PROGRAM CONTROL"][0]["SteelCode"] == "AISC 360-16", "the copy's");
                var put = CsiProMax.Assistant.Sap2000.SapDesignAtRun.ToPut(Of(own), new HashSet<string> { "Steel" });
                That(put.Exists(i => i is { Field: "PatLLF", Value: "0.74" }) && put.Exists(i => i is { Field: "SRatioLimit", Value: "0.89" }) && put.Exists(i => i is { Field: "XLMajor", Object: "DSS1", Value: "0.86" }), "its settings go in after the code");
            }
            finally { File.Delete(copy); }
        });
        yield return ("sdb design codes: what the Run puts in goes on after bracing that is all there, and AASHTO LRFD preferences are not sent but named", () =>
        {
            var api = new BracedAashto();
            var link = new SafeMemory(new CsiProMax.Assistant.Etabs.MemoryEtabs(), new object(), CsiProMax.Assistant.Etabs.CsiProgram.Sap2000) { Api = api, Listed = [.. BracedAashto.Tables.Keys.Select(k => new CsiProMax.Assistant.Etabs.TableName(k, k, false))] };
            var said = new List<string>();
            CsiProMax.Assistant.Sap2000.SapDesignAtRun.Put(link, [new("FRAME DESIGN BRACING - POINT", "#Frame", "DSS1", "Frame", "DSS1"), new("FRAME DESIGN BRACING - POINT", "#Frame", "DSS1", "RelDist", "0.4"),
                new("PREFERENCES - STEEL DESIGN - AASHTO-LRFD-2020", "", "", "PatLLF", "0.74"), new("PREFERENCES - STEEL DESIGN - AASHTO-LRFD-2020", "", "", "PhiC", "0.95")], said);
            That(said.Count == 2 && said[0].Contains("did not keep") && said[0].Contains("PatLLF 0.74") && !said[0].Contains("PhiC") && said[1].StartsWith("2 "), string.Join(" / ", said));
        });
        // A row of them sent through the table damaged the model open in SAP2000 26.3 ("System memory preserve error for OptimizationD!", PC check 2026-12-30).
        yield return ("sdb design targets: never sent to SAP2000, by the Run, the chat's tables or the .s2k, and named", () =>
        {
            Dictionary<string, List<Dictionary<string, string>>> Made() => new(StringComparer.OrdinalIgnoreCase)
            {
                ["LOAD CASE DEFINITIONS"] = [new() { ["Case"] = "DEAD" }, new() { ["Case"] = "MODAL" }], ["JOINT COORDINATES"] = [new() { ["Joint"] = "5" }], ["CONNECTIVITY - FRAME"] = [new() { ["Frame"] = "7" }],
                ["STEEL FRAME DESIGN LATERAL DISPLACEMENT TARGETS"] = [new() { ["StaticCase"] = "DEAD", ["PointObj"] = "5", ["MaxDispl"] = "0.011", ["Active"] = "Yes" }],
                ["STEEL FRAME DESIGN TIME PERIOD TARGETS"] = [new() { ["ModalCase"] = "MODAL", ["ModeNum"] = "1", ["Period"] = "0.7", ["Active"] = "Yes" }],
                ["FRAME DESIGN BRACING - POINT"] = [new() { ["Frame"] = "7", ["Type"] = "Top", ["DistType"] = "Relative", ["RelDist"] = "0.5" }],
            };
            var made = Made();
            var put = CsiProMax.Assistant.Sap2000.SapDesignAtRun.ToPut(made, new HashSet<string>());
            That(put.Count > 0 && put.TrueForAll(i => i.Table.StartsWith("FRAME DESIGN BRACING", StringComparison.OrdinalIgnoreCase)), "sent: " + string.Join(", ", put.Select(i => i.Table).Distinct()));
            // Both go into the .sdb since 2026-12-31, so nothing of them is left to keep or to send.
            That(SapKept.ForTheRun(Made()).TrueForAll(k => !SapKept.IsDesignTarget(k.Table)), "for the Run");
            var link = new SafeMemory(new CsiProMax.Assistant.Etabs.MemoryEtabs(), new object(), CsiProMax.Assistant.Etabs.CsiProgram.Sap2000);
            foreach (var table in new[] { DesignSelections.SapDisplacementTargets, DesignSelections.SapPeriodTargets })
            {
                try { CsiProMax.Assistant.Etabs.EditableTables.Put(link, table, "StaticCase", [], "test"); throw new Exception(table + " was sent"); }
                catch (CsiProMax.Assistant.Etabs.EtabsException ex) when (ex.Message.Contains("was not sent")) { }
                try { CsiProMax.Assistant.Tools.LiveBridge.PutTables(link, new() { [table] = "" }); throw new Exception(table + " was sent live"); }
                catch (CsiProMax.Assistant.Etabs.EtabsException ex) when (ex.Message.Contains("was not sent")) { }
            }
            var m = new StructuralModel { Target = "sap2000", DefinitionTables = new(StringComparer.OrdinalIgnoreCase) { [DesignSelections.SapDisplacementTargets] = Made().First(t => t.Key.Contains("DISPLACEMENT")).Value } };
            var file = Path.Combine(Path.GetTempPath(), "cpm-" + Guid.NewGuid().ToString("N") + ".s2k");
            try
            {
                CsiProMax.S2k.S2kWriter.WriteFile(m, file);
                That(!File.ReadAllText(file).Contains("TABLE:  \"STEEL FRAME DESIGN LATERAL", StringComparison.OrdinalIgnoreCase), "the .s2k has the table");
                That(CsiProMax.S2k.S2kWriter.Write(m).Text.Contains("END TABLE DATA", StringComparison.OrdinalIgnoreCase) && File.ReadAllText(file).Contains("END TABLE DATA", StringComparison.OrdinalIgnoreCase), "the .s2k ends as it should");
                Console.WriteLine("      in the text without the guard: " + CsiProMax.S2k.S2kWriter.Write(m).Text.Contains("LATERAL DISPLACEMENT TARGETS", StringComparison.OrdinalIgnoreCase));
            }
            finally { File.Delete(file); }
        });
        // A model with a point brace and a braced length, as SAP2000 26.3 saved it (K1, 2026-12-30): each record of one is shorter, and the file did not open.
        // SAP2000 26.3's own save after a target in each of its two forms (2026-12-31): case PX, the fourth, joint 6, 0.0173; then mode 1 of MODAL, the second, 0.73 s.
        yield return ("sdb design targets: SAP2000's record is read and written as it saved it", () =>
        {
            foreach (var (hex, kind, at, point, mode) in new[] { ("010000000400000006000000" + "6519E25817B7913F" + new string('0', 32) + "00000000" + new string('0', 32) + "01", 1, 4, 6, 0),
                ("020000000200000000000000" + new string('0', 48) + "01000000" + "5C8FC2F5285CE73F" + new string('0', 16) + "01", 2, 2, 0, 1) })
            {
                var bytes = Convert.FromHexString("010E" + Convert.ToHexString("S_Optimization"u8) + "01000000" + hex);
                var t = RecordLayouts.Shipped("SAP2000").ReadRecord(bytes);
                That(t.Field("Kind")!.Number == kind && t.Field("Case")!.Number == at && t.Field("Point")!.Number == point && t.Field("Mode")!.Number == mode && t.Field("Active")!.Number == 1, "fields of " + kind);
                That(kind == 1 ? t.Field("Displacement")!.Double is > 0.01729 and < 0.0174 : t.Field("Period")!.Double == 0.73, "value of " + kind);
            }
        });
        // Define Design Requests of concrete shell design (NPQ8's R1, SAP2000 26.3, 2026-12-31): its table's rows make one request each, and the notes, which that table has not,
        // go into the file and never into a table SAP2000 reads.
        yield return ("sdb design: a shell design request's rows are one request, and its notes stay out of SAP2000's table", () =>
        {
            const string table = "AREA DESIGN REQUESTS";
            Dictionary<string, List<Dictionary<string, string>>> Made(string version) => new(StringComparer.OrdinalIgnoreCase)
            {
                ["PROGRAM CONTROL"] = [new() { ["Version"] = version }], ["GROUPS 1 - DEFINITIONS"] = [new() { ["GroupName"] = "QG0" }, new() { ["GroupName"] = "QG1" }], ["COMBINATION DEFINITIONS"] = [new() { ["ComboName"] = "ULT" }],
                [table] = [new() { ["Request"] = "QR2", ["Group"] = "QG1", ["LoadCombo"] = "ULT", ["Notes"] = "note one" }, new() { ["Request"] = "QR2", ["Group"] = "QG0", ["LoadCombo"] = "gone" }],
            };
            var t = Made("26.3.0");
            That(SapKept.ForTheRun(t).Count == 0, "SAP2000 26's file has a place for them, so nothing goes through the table");
            t = Made("24.0.0");
            That(SapKept.ForTheRun(t).Count == 7, "an older file has no list for them: " + SapKept.ForTheRun(Made("24.0.0")).Count);
            const string text = "TABLE:  \"AREA DESIGN REQUESTS\"\r\n   Request=QR2   Group=QG1   LoadCombo=ULT   Notes=\"note one\"\r\n \r\nTABLE:  \"X\"\r\n   A=1   Notes=kept\r\n";
            That(CsiProMax.S2k.S2kWriter.ForProgram(text) == text.Replace("   Notes=\"note one\"", ""), "the notes in the program's table");
        });
        // CPM_SAP_REQUESTS = the folder of NPQ8's saves (R1-requests-0, -1 and -2, npq8-b.zip).
        if (Environment.GetEnvironmentVariable("CPM_SAP_REQUESTS") is { Length: > 0 } requestFolder)
            yield return ("sdb design requests: written as SAP2000 saved them, changed, renamed with their group and combination, and taken away (real files)", () =>
            {
                const string R = "AREA DESIGN REQUESTS";
                string One(int n) => Path.Combine(requestFolder, $"R1-requests-{n}.sdb");
                static string Text(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("; ", (t.GetValueOrDefault(R) ?? []).Select(r => string.Join(" ", r.Select(k => k.Key + "=" + k.Value))));
                static string Whole(Value v) => v.Name == "Guid" ? "" : $"{v.Kind} {v.Number} {Convert.ToHexString(v.Bytes ?? [])} [{string.Join(",", (v.Items ?? []).Select(Whole))}]";
                static string Records(string f) => Whole(ProgramModel.ReadOnly(ProgramFile.Read(File.ReadAllBytes(f))).Section(1).Field("ConcreteShellACI")!);
                const string two = "Request=QR1 Group=QG0 LoadCombo=ULT; Request=QR2 Group=QG1 LoadCombo=ult 2; Request=QR2 Group=QG0 LoadCombo=SERV";
                That(Text(Rows(One(0))) == "" && Text(Rows(One(1))) == "Request=QR1 Group=QG0 LoadCombo=ULT" && Text(Rows(One(2))) == two, "read: " + Text(Rows(One(2))));
                var folder = Directory.CreateTempSubdirectory("cpm-requests").FullName;
                try
                {
                    string At(string n) => Path.Combine(folder, n + ".sdb");
                    void Save(string from, string to, Action<Dictionary<string, List<Dictionary<string, string>>>> change, string want)
                    {
                        var t = Rows(from); change(t);
                        var saved = SdbSave.Save(from, t, At(to));
                        That(saved.Written && Text(Rows(At(to))) == want && !File.Exists(SapKept.FileFor(At(to))), to + ": " + string.Join("; ", saved.Refused.Concat(saved.Edits)) + " | " + (saved.Written ? Text(Rows(At(to))) : ""));
                    }
                    Save(One(0), "one", t => t[R] = Rows(One(1))[R], "Request=QR1 Group=QG0 LoadCombo=ULT");
                    That(Records(At("one")) == Records(One(1)), "not SAP2000's own record: " + Records(At("one")) + " / " + Records(One(1)));
                    Save(One(0), "two", t => t[R] = Rows(One(2))[R], two);
                    Save(At("two"), "notes", t => t[R][1]["Notes"] = "note one", two.Replace("ult 2;", "ult 2 Notes=note one;"));
                    Save(At("notes"), "less", t => t[R].RemoveAll(r => r["Request"] == "QR1"), "Request=QR2 Group=QG1 LoadCombo=ult 2 Notes=note one; Request=QR2 Group=QG0 LoadCombo=SERV");
                    Save(At("less"), "none", t => t.Remove(R), "");
                    That(Records(At("none")) == Records(One(0)), "not as a file without any");
                }
                finally { Directory.Delete(folder, true); }
            });
        // CPM_SAP_AUTOCOMBOS = the folder of R1-note.sdb and R1-auto.sdb (r1-saves.zip): SAP2000 26.3 before and after a request's Create Automatic Design Load Combination Data.
        if (Environment.GetEnvironmentVariable("CPM_SAP_AUTOCOMBOS") is { Length: > 0 } autoFolder)
            yield return ("sdb design requests: the automatic combination of a request is written as SAP2000 saved it (real files)", () =>
            {
                string note = Path.Combine(autoFolder, "R1-note.sdb"), auto = Path.Combine(autoFolder, "R1-auto.sdb"), made = Path.Combine(Path.GetTempPath(), "cpm-" + Guid.NewGuid().ToString("N") + ".sdb");
                try
                {
                    var (t, want) = (Rows(note), Rows(auto));
                    foreach (var table in new[] { "COMBINATION DEFINITIONS", "AREA DESIGN REQUESTS" }) t[table] = want[table];
                    var saved = SdbSave.Save(note, t, made);
                    That(saved.Written && !File.Exists(SapKept.FileFor(made)), string.Join("; ", saved.Refused.Concat(saved.Edits)));
                    static string Whole(Value v, string at) => v.Name == "Guid" || v.Name == "GUID" ? "" : $"\n{at} {v.Kind} {v.Number} {Convert.ToHexString(v.Bytes ?? [])}{string.Concat((v.Items ?? []).Select((x, i) => Whole(x, at + "." + (x.Name ?? i.ToString()))))}";
                    static string[] Lines(string f, string field) => Whole(ProgramModel.ReadOnly(ProgramFile.Read(File.ReadAllBytes(f))).Section(1).Field(field)!, field).Split('\n');
                    void Same(string how) { foreach (var field in new[] { "Combinations", "ConcreteShellACI" })
                    {
                        var (a, b) = (Lines(made, field), Lines(auto, field));
                        That(a.SequenceEqual(b), how + field + ": " + string.Join(" / ", a.Except(b).Take(8)) + " instead of " + string.Join(" / ", b.Except(a).Take(8)));
                    } }
                    Same("");
                    // The same through the Engine's own form: define_combination and the request's rows.
                    File.Copy(note, made, true);
                    var engine = new OfflineEtabs();
                    engine.Replace((ProgramModelOpen.ReadItself(made) ?? throw new Exception("not read")).Model, "");
                    void Say(string tool, object o) => HandModel.Tools[tool].Invoke(System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(o)).RootElement, engine);
                    Say("define_combination", new { name = "QR1_DCONS1", type = "Linear Add", notes = "Dead Only; Strength", auto = true, cases = new[] { new { @case = "DEAD", factor = 1.35 } } });
                    Say("define_table_rows", new { table = "Area Design Requests", name = "QR1", rows = new[] { new { Request = "QR1", Group = "QG0", LoadCombo = "QR1_DCONS1", Notes = "note one" }, new { Request = "QR1", Group = "", LoadCombo = "ULT", Notes = "" } } });
                    var said = engine.SaveIntoOpenedFile() ?? "";
                    That(said.StartsWith("Saved", StringComparison.Ordinal), said);
                    Same("by the form: ");
                }
                finally { File.Delete(made); }
            });
        // SAP2000's Chinese 2010 concrete has one word for the column design procedure (its exports of 2026-12-31): shown as SAP2000 shows it, with nothing to keep or to send.
        yield return ("sdb design: a choice of one word is shown and neither kept nor sent", () =>
        {
            const string table = "PREFERENCES - CONCRETE DESIGN - CHINESE 2010";
            That(SapDesign.OnlyWord("Concrete", 'P', "Chinese 2010", "ColDesign") == "Appendix E" && SapDesign.Choices('P', table)["ColDesign"] is ["Appendix E"], "the form's list");
            That(SapDesign.OnlyWord("Concrete", 'P', "Chinese 2010", "SeisGrade") is null, "a choice of more words");
            var t = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase) { ["PROGRAM CONTROL"] = [new() { ["ConcCode"] = "Chinese 2010" }], [table] = [new() { ["ImpFactor"] = "1", ["ColDesign"] = "Appendix E" }] };
            That(SapKept.TakeOut(t).Count == 0 && t[table][0].Count == 1, "nothing kept");
        });
        // What SAP2000 26.3 does itself (PC script G3, 2026-12-31): it keeps no area whose edges cross, turns a lane's span choice off as it opens a file but takes it in the open model,
        // and puts its own values in TCVN 9386's vertical spectrum.
        yield return ("sdb save: an area whose edges cross goes off, a lane's span goes in at the Run, and TCVN 9386's vertical values are SAP2000's own", () =>
        {
            static Dictionary<string, string> J(string n, string x, string y) => new() { ["Joint"] = n, ["CoordSys"] = "GLOBAL", ["CoordType"] = "Cartesian", ["XorR"] = x, ["Y"] = y, ["Z"] = "5" };
            static Dictionary<string, string> A(string n, params string[] j) => new() { ["Area"] = n, ["NumJoints"] = "4", ["Joint1"] = j[0], ["Joint2"] = j[1], ["Joint3"] = j[2], ["Joint4"] = j[3] };
            Dictionary<string, List<Dictionary<string, string>>> Made(params Dictionary<string, string>[] areas) => new(StringComparer.OrdinalIgnoreCase)
            {
                ["JOINT COORDINATES"] = [J("1", "0", "0"), J("2", "2", "0"), J("3", "2", "2"), J("4", "0", "2")], ["CONNECTIVITY - AREA"] = [.. areas],
                ["AREA LOADS - UNIFORM"] = [new() { ["Area"] = "BOW", ["UnifLoad"] = "1" }], ["GROUPS 2 - ASSIGNMENTS"] = [new() { ["GroupName"] = "G", ["ObjectType"] = "Area", ["ObjectLabel"] = "BOW" }, new() { ["GroupName"] = "G", ["ObjectType"] = "Frame", ["ObjectLabel"] = "BOW" }],
            };
            var now = Made(A("OK", "1", "2", "3", "4"), A("BOW", "1", "2", "4", "3"));
            var edits = new List<string>();
            SdbSave.CrossedAreas(Made(A("OK", "1", "2", "3", "4")), now, edits);
            That(now["CONNECTIVITY - AREA"].Count == 1 && !now.ContainsKey("AREA LOADS - UNIFORM") && now["GROUPS 2 - ASSIGNMENTS"].Count == 1 && now["JOINT COORDINATES"].Count == 4 && edits is [var said] && said.Contains("area BOW is taken off"), "the crossed area: " + string.Join("; ", edits));
            var lanes = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase) { ["LANE DEFINITION DATA"] = [new() { ["Lane"] = "L1", ["DiscSpan"] = "Yes", ["DiscSpanFac"] = "5" }, new() { ["Lane"] = "L2", ["DiscSpan"] = "No" }] };
            That(string.Join(";", CsiProMax.Assistant.Sap2000.SapDesignAtRun.ToPut(lanes, new HashSet<string>()).Select(i => $"{i.Object} {i.Field} {i.Value}")) == "L1 DiscSpan Yes;L1 DiscSpanFac 5", "the lane's span");
            var m = new StructuralModel { Target = "sap2000" };
            const string tcvn = "Function - Response Spectrum - TCVN 9386-2012";
            foreach (var way in new[] { "Vertical", "Horizontal" }) SapFunctions.Set(m, tcvn, way, new Dictionary<string, string> { ["Direction"] = way, ["Ag"] = "0.37", ["Tb"] = "0.07", ["Tc"] = "0.19", ["Td"] = "1.3", ["LBFact"] = "0.27", ["BehaveFact"] = "1.7" }, [(0, 0.2), (1, 0.1)]);
            string Of(string name) => m.DefinitionTables![tcvn].First(r => r["Name"] == name) is var r ? string.Join(" ", new[] { "AvgOverAg", "Tb", "Tc", "Td", "LBFact", "BehaveFact" }.Select(k => r.GetValueOrDefault(k))) : "";
            That(Of("Vertical") == "0.9 0.05 0.15 1 0.2 1.7" && Of("Horizontal") == " 0.07 0.19 1.3 0.27 1.7", Of("Vertical") + " / " + Of("Horizontal"));
        });
        if (Environment.GetEnvironmentVariable("CPM_SAP_G3") is { Length: > 0 } g3)
            yield return ("sdb design: what SAP2000's own tables set is read from its saves (PC script G3, real files)", () =>
            {
                List<string?> All(string file, string table, string field) => [.. (Rows(Path.Combine(g3, file + ".sdb")).GetValueOrDefault(table) ?? []).Where(r => r.ContainsKey(field)).Select(r => r[field]).Distinct()];
                const string steel = "OVERWRITES - STEEL DESIGN - CHINESE 2018", colours = "OPTIONS - COLORS - OUTPUT";
                foreach (var (file, table, field, value) in new[] { ("G4-fict", steel, "FictShear", "Yes"), ("G4-elem", steel, "ElemType", "Beam"), ("G4-truss", steel, "ElemType", "Truss"), ("G6-5", "LANE DEFINITION DATA", "DiscSpanFac", "5") })
                    That(All(file, table, field).Where(v => v is not ("Program Determined" or "0")).SequenceEqual([value]), $"{file} {field}: {string.Join(", ", All(file, table, field))}");
                That(Rows(Path.Combine(g3, "G5-1.sdb"))[colours][0]["DFillRNeg"] == "Red", "the negative range colour set alone");
            });
        if (Environment.GetEnvironmentVariable("CPM_SAP_TARGETS") is { Length: > 0 } targetFile)
            yield return ("sdb design targets: taken away and given again they are SAP2000's own records, and they follow their case and joint (real file)", () =>
            {
                const string D = "STEEL FRAME DESIGN LATERAL DISPLACEMENT TARGETS", P = "STEEL FRAME DESIGN TIME PERIOD TARGETS";
                static string Text(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("; ", new[] { D, P }.SelectMany(n => t.GetValueOrDefault(n) ?? []).Select(r => string.Join(" ", r.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + "=" + k.Value))));
                static string Whole(Value v) => $"{v.Kind} {v.Number} {Convert.ToHexString(v.Bytes ?? [])} [{string.Join(",", (v.Items ?? []).Select(Whole))}]";
                static string Records(string f) => ProgramModel.ReadOnly(ProgramFile.Read(File.ReadAllBytes(f))).Section(1) is var m ? Whole(m.Field("DisplacementTargets")!) + Whole(m.Field("PeriodTargets")!) : "";
                var rows = Rows(targetFile);
                const string want = "Active=Yes MaxDispl=0.0173 PointObj=6 StaticCase=PX; Active=Yes ModalCase=MODAL ModeNum=1 Period=0.73";
                That(Text(rows) == want, "read: " + Text(rows));
                var folder = Directory.CreateTempSubdirectory("cpm-target").FullName;
                try
                {
                    string At(string n) => Path.Combine(folder, n + ".sdb");
                    var none = Rows(targetFile); none.Remove(D); none.Remove(P);
                    var saved = SdbSave.Save(targetFile, none, At("a"));
                    That(saved.Written && saved.Edits.Contains("no steel design target") && saved.Kept.Count == 0, "taken away: " + string.Join("; ", saved.Refused.Concat(saved.Edits)));
                    That(Text(Rows(At("a"))) == "", "none left");
                    var again = Rows(At("a")); again[D] = rows[D]; again[P] = rows[P];
                    saved = SdbSave.Save(At("a"), again, At("b"));
                    That(saved.Written && Text(Rows(At("b"))) == want && !File.Exists(SapKept.FileFor(At("b"))), "given again: " + string.Join("; ", saved.Refused.Concat(saved.Edits)));
                    That(Records(At("b")) == Records(targetFile), "not SAP2000's own records: " + Records(At("b")));
                    // The rebar diagram's two range colours: two places, though SAP2000's own export gives the first for both.
                    const string C = "OPTIONS - COLORS - OUTPUT";
                    var paint = Rows(targetFile);
                    That(paint[C][0]["DFillRPos"] == "9498256" && paint[C][0]["DFillRNeg"] == "9109504", $"SAP2000's own range colours: {paint[C][0]["DFillRPos"]}, {paint[C][0]["DFillRNeg"]}");
                    paint[C][0]["DFillRNeg"] = "4210752";
                    saved = SdbSave.Save(targetFile, paint, At("c"));
                    That(saved.Written && Rows(At("c"))[C][0] is var painted && painted["DFillRPos"] == "9498256" && painted["DFillRNeg"] == "4210752", "the negative colour alone: " + string.Join("; ", saved.Refused.Concat(saved.Edits)));
                    // A case of their own before theirs goes, and one of theirs goes: each stays on its own case or goes with it.
                    foreach (var (gone, left) in new[] { ("LIVE", want), ("PX", "Active=Yes ModalCase=MODAL ModeNum=1 Period=0.73") })
                    {
                        var fewer = Rows(targetFile);
                        foreach (var t in fewer.Keys.Where(k => k.StartsWith("CASE - ", StringComparison.Ordinal) || k == "LOAD CASE DEFINITIONS").ToList()) { fewer[t].RemoveAll(r => r.GetValueOrDefault("Case") == gone); if (fewer[t].Count == 0) fewer.Remove(t); }
                        // The combinations it is in go with it, and those that hold one of them.
                        var combos = new HashSet<string>(StringComparer.Ordinal) { gone };
                        while ((fewer.GetValueOrDefault("COMBINATION DEFINITIONS") ?? []).Any(r => combos.Contains(r.GetValueOrDefault("CaseName") ?? "") && combos.Add(r["ComboName"]))) { }
                        foreach (var t in fewer.Keys.ToList()) { fewer[t].RemoveAll(r => new[] { "ComboName", "CaseName", "LoadCombo", "Combo" }.Any(k => combos.Contains(r.GetValueOrDefault(k) ?? ""))); if (fewer[t].Count == 0) fewer.Remove(t); }
                        saved = SdbSave.Save(targetFile, fewer, At(gone));
                        That(saved.Written && Text(Rows(At(gone))) == left, $"without {gone}: " + string.Join("; ", saved.Refused.Concat(saved.Edits)) + " | " + (saved.Written ? Text(Rows(At(gone))) : ""));
                    }
                }
                finally { Directory.Delete(folder, true); }
            });
        if (Environment.GetEnvironmentVariable("CPM_SAP_BRACED") is { Length: > 0 } bracedFile)
            yield return ("sdb design: a steel frame's lateral bracing is read from the .sdb and written into it, as SAP2000 saved it (real file)", () =>
            {
                var bytes = File.ReadAllBytes(bracedFile);
                var file = ProgramFile.Read(bytes);
                That(ProgramModel.Open(file).Write().Length > 0, "the file opens for a change");
                var rows = Rows(bracedFile);
                static string Text(Dictionary<string, List<Dictionary<string, string>>> t, string table) => string.Join("; ", (t.GetValueOrDefault(table) ?? []).Select(r => string.Join(" ", r.Where(k => k.Key != "GUID").Select(k => k.Value))));
                That(Text(rows, "FRAME DESIGN BRACING - POINT") == "DSS1 Top RelDist 0.4" && Text(rows, "FRAME DESIGN BRACING - UNIFORM") == "DSS2 Bottom RelDist 0.2 0.7", "read: " + Text(rows, "FRAME DESIGN BRACING - POINT") + " / " + Text(rows, "FRAME DESIGN BRACING - UNIFORM"));
                var folder = Directory.CreateTempSubdirectory("cpm-brace").FullName;
                try
                {
                    string At(string n) => Path.Combine(folder, n + ".sdb");
                    // Taken away, and given again: the two records are SAP2000's own, byte for byte.
                    var none = Rows(bracedFile); none.Remove("FRAME DESIGN BRACING - POINT"); none.Remove("FRAME DESIGN BRACING - UNIFORM");
                    var saved = SdbSave.Save(bracedFile, none, At("a"));
                    That(saved.Refused.Count == 0 && saved.Edits.Count(e => e.Contains("lateral bracing: left to the program", StringComparison.Ordinal)) == 2, "taken away: " + string.Join("; ", saved.Refused.Concat(saved.Edits)));
                    That(!Rows(At("a")).ContainsKey("FRAME DESIGN BRACING - POINT"), "none left");
                    var again = Rows(At("a"));
                    again["FRAME DESIGN BRACING - POINT"] = [new() { ["Frame"] = "DSS1", ["Type"] = "Top", ["DistType"] = "RelDist", ["RelDist"] = "0.4" }, new() { ["Frame"] = "DSC1", ["Type"] = "Top", ["DistType"] = "RelDist", ["RelDist"] = "0.5" }];
                    again["FRAME DESIGN BRACING - UNIFORM"] = [new() { ["Frame"] = "DSS2", ["Type"] = "Bottom", ["DistType"] = "Relative", ["RelDistA"] = "0.2", ["RelDistB"] = "0.7" }];
                    saved = SdbSave.Save(At("a"), again, At("b"));
                    That(saved.Refused.Count == 0 && saved.Kept.All(k => !k.Table.Contains("BRACING", StringComparison.Ordinal)), "given again, a concrete frame's too: " + string.Join("; ", saved.Refused) + " " + SapKept.Names(saved.Kept));
                    static List<Value> Steel(string f) => [.. ProgramModel.ReadOnly(ProgramFile.Read(File.ReadAllBytes(f))).Section(1).All("S_SteelData")];
                    var (own, ours) = (Steel(bracedFile), Steel(At("b")));
                    That(own.Count == ours.Count && own.Zip(ours).All(p => p.First.Items!.Zip(p.Second.Items!).All(x => x.First.Number == x.Second.Number && (x.First.Bytes ?? []).SequenceEqual(x.Second.Bytes ?? [])
                        && (x.First.Items?.Count ?? 0) == (x.Second.Items?.Count ?? 0) && (x.First.Items ?? []).Zip(x.Second.Items ?? []).All(y => (y.First.Bytes ?? []).SequenceEqual(y.Second.Bytes ?? [])))), "the same records as SAP2000's: " + string.Join("; ", own.Zip(ours).Select((p, i) => (i, p.First.Items!.Zip(p.Second.Items!).Select((x, k) => (k, x)).Where(x => x.x.First.Number != x.x.Second.Number || !(x.x.First.Bytes ?? []).SequenceEqual(x.x.Second.Bytes ?? [])).Select(x => x.k).ToList())).Where(x => x.Item2.Count > 0).Take(3).Select(x => $"{x.i}: {string.Join(",", x.Item2)}")));
                    static string Whole(Value? v) => v is null ? "none" : $"{v.Kind} {v.Number} {Convert.ToHexString(v.Bytes ?? [])} [{string.Join(",", (v.Items ?? []).Select(Whole))}]";
                    static Value? Braces(string f) => ProgramModel.ReadOnly(ProgramFile.Read(File.ReadAllBytes(f))).Section(1).Field("BR")?.Field("LateralBraces");
                    That(Braces(At("b"))!.Items!.Where(x => x.Field("Frame")!.Number != 71).Select(Whole).SequenceEqual(Braces(bracedFile)!.Items!.Select(Whole)) && Braces(At("a")) is { Items: null }, "the model's own list is SAP2000's: " + Whole(Braces(At("b"))) + " / " + Whole(Braces(bracedFile)));
                    // A frame before them deleted: the braces stay on their frames.
                    var fewer = Rows(bracedFile);
                    foreach (var rows2 in fewer.Values) rows2.RemoveAll(r => r.GetValueOrDefault("Frame") == fewer["CONNECTIVITY - FRAME"][0]["Frame"] && !ReferenceEquals(rows2, fewer["CONNECTIVITY - FRAME"]));
                    fewer["CONNECTIVITY - FRAME"].RemoveAt(0);
                    saved = SdbSave.Save(bracedFile, fewer, At("d"));
                    That(saved.Refused.Count == 0 && Braces(At("d"))!.Items!.Select(x => x.Field("Frame")!.Number).SequenceEqual(Braces(bracedFile)!.Items!.Select(x => x.Field("Frame")!.Number - 1)) && Text(Rows(At("d")), "FRAME DESIGN BRACING - POINT") == "DSS1 Top RelDist 0.4", "after a delete: " + string.Join("; ", saved.Refused));
                    var b = Rows(At("b"));
                    That(Text(b, "FRAME DESIGN BRACING - UNIFORM") == "DSS2 Bottom RelDist 0.2 0.7", "read back");
                    // By a distance and on both flanges: a part of the 3 m length, and one brace on each.
                    b["FRAME DESIGN BRACING - POINT"] = [new() { ["Frame"] = "DSS1", ["Type"] = "All", ["DistType"] = "AbsDist", ["AbsDist"] = "1.5" }];
                    saved = SdbSave.Save(At("b"), b, At("c"));
                    That(saved.Refused.Count == 0 && Text(Rows(At("c")), "FRAME DESIGN BRACING - POINT") == "DSS1 Top RelDist 0.5; DSS1 Bottom RelDist 0.5", "both flanges: " + string.Join("; ", saved.Refused) + Text(Rows(At("c")), "FRAME DESIGN BRACING - POINT"));
                }
                finally { Directory.Delete(folder, true); }
            });
        // The one PC check, 2026-12-30 (RMEC, SAP2000 26.3): the Run sent C1C2C3Option for every frame though nobody had set it.
        yield return ("sdb design: a choice SAP2000 names otherwise is not sent as the user's, a word is tried once, and bracing has SAP2000's words", () =>
        {
            That(CsiProMax.Assistant.Sap2000.SapDesignAtRun.SameChoice("Method 1 - EC3", "Method 1 - ENV 1993-1-1:1992") && CsiProMax.Assistant.Sap2000.SapDesignAtRun.SameChoice("Method 1 - ENV 1993-1-1:1992", "Method 1"), "one choice, two names");
            That(!CsiProMax.Assistant.Sap2000.SapDesignAtRun.SameChoice("Method 1 - EC3", "Method 2") && !CsiProMax.Assistant.Sap2000.SapDesignAtRun.SameChoice("Yes", "No") && !CsiProMax.Assistant.Sap2000.SapDesignAtRun.SameChoice("0.5", "0.5"), "other choices, and numbers");
            foreach (var (kind, code) in new[] { ("Aluminum", "EN 1999:2007"), ("Cold Formed", "Eurocode 3 1-3 2006") }) That(SapDesign.Words(kind, 'O', code, "C1C2C3Option")[0] == "Method 1 - ENV 1993-1-1:1992", kind + "'s own word");
            SapKept.Item At(int frame, string field, string value) => new("OVERWRITES", "Frame", frame.ToString(CultureInfo.InvariantCulture), field, value);
            var words = CsiProMax.Assistant.Sap2000.SapDesignAtRun.Words([.. Enumerable.Range(1, 60).SelectMany(f => new[] { At(f, "C1C2C3Option", f < 31 ? "Method 1" : "Method 2"), At(f, "Za", "0.1") })]);
            That(words.Count == 2 && words[0] is { Object: "1", Value: "Method 1" } && words[1] is { Object: "31", Value: "Method 2" }, "each word once: " + string.Join("; ", words));
            That(SapDesign.OwnWord("Aluminum", "C1C2C3Option", 1) == "Method 1 - EC9" && SapDesign.OwnWord("Cold Formed", "C1C2C3Option", 1) is null && SapDesign.PlaceOf("Concrete", 'O', "Eurocode 2-2004", "BracedMinor") is { At: 826 } && SapDesign.InFile("Cold Formed", 'O', "AISI-16", "WithHole"), "the places and words of the PC check");
            That(SapDesign.ShowsOwnWord("SP 16-13330-2017", "TopLoaded") && !SapDesign.ShowsOwnWord("Chinese 2018", "TopLoaded") && SapDesign.Words("Steel", 'O', "EN 1993-1-1:2005", "C1C2C3Option")[2] == "Method 3 - User Defined"
                && SapDesign.Words("Steel", 'O', "Italian NTC 2008", "C1C2C3Option")[2] == "Method 3 - User Defined", "SAP2000's words of 2026-12-31");
            Dictionary<string, List<Dictionary<string, string>>> braced = new(StringComparer.OrdinalIgnoreCase)
            {
                ["CONNECTIVITY - FRAME"] = [new() { ["Frame"] = "7" }], ["FRAME DESIGN BRACING - POINT"] = [new() { ["Frame"] = "7", ["Type"] = "Top", ["DistType"] = "Relative", ["RelDist"] = "0.25" }],
            };
            That(CsiProMax.Assistant.Sap2000.SapDesignAtRun.ToPut(braced, new HashSet<string>()).Single(k => k.Field == "DistType").Value == "RelDist", "an earlier brace goes in by SAP2000's word");
            var m = Templates.ConcreteFrame("Bracing", [6], [4], 1, 3); m.Target = "sap2000";
            DesignSelections.SetAlong(m, m.LineAssigns[0], DesignSelections.SapBracingPoint, [new() { ["Type"] = "Top", ["DistType"] = "Absolute", ["AbsDist"] = "1" }]);
            That(DesignSelections.Along(m, m.LineAssigns[0], DesignSelections.SapBracingPoint).Single()["DistType"] == "AbsDist", "a new brace has SAP2000's word");
            That(CsiProMax.Assistant.Tools.MeshedDelta.NeverWritten(CsiProMax.Assistant.Etabs.CsiProgram.Sap2000, DesignSelections.SapDisplacementTargets), "a target never goes in with a mesh kept");
        });
        // The Design menu's own way in (2026-12-31): the Engine calls a frame of the file 5_Story1, and an overwrite set on it was left out of the save without a word.
        yield return ("sdb design: a design's overwrites name the file's own frame and area, and each table has SAP2000's lists", () =>
        {
            var kindOf = typeof(SourceTables).GetMethod("KindOf", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            string Kind(string table, string field) => kindOf.Invoke(null, [table, field, System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(kindOf.GetParameters()[2].ParameterType)])?.ToString() ?? "";
            foreach (var (kind, _) in CodeFields)
                That(kind == "Concrete Shell" ? Kind(SapDesign.Table('O', kind, SapDesign.Codes(kind).First()).ToUpperInvariant(), "Area") == "Area" : Kind(SapDesign.Table('O', kind, SapDesign.Codes(kind).First()).ToUpperInvariant(), "Frame") == "Frame", kind + ": the overwrites' object is no object of the file");
            That(Kind("PREFERENCES - STEEL DESIGN - AISC 360-16", "Frame").Length == 0, "preferences name no frame");
            var asd = SapDesign.Choices('P', SapDesign.Table('P', "Steel", "AISC-ASD89"));
            That(asd["CmOption"].SequenceEqual(["Program Determined", "Ignore Small Lateral Loads", "Ignore All Lateral Loads"]) && SapDesign.Choices('P', "No such table").Count == 0, "the lists of a table");
            // What SAP2000 26.3 exported for each number the Engine wrote (2026-12-31): TS 500 starts at Zone 1, Italian NTC 2008 and Eurocode 2-2004 have no XD3; the Cm and Cb options of ASD89 have their place.
            That(SapDesign.Choices('P', SapDesign.Table('P', "Concrete", "TS 500-2000"))["Zone"].SequenceEqual(["Zone 1", "Zone 2", "Zone 3", "Zone 4"]), "TS 500's zones");
            That(!SapDesign.Choices('O', SapDesign.Table('O', "Concrete", "Italian NTC 2008"))["ExposureClass"].Contains("XD3") && !SapDesign.Choices('O', SapDesign.Table('O', "Concrete", "Eurocode 2-2004"))["ExposureClass"].Contains("XD3") && SapDesign.Choices('O', SapDesign.Table('O', "Concrete", "Eurocode 2-2023"))["ExposureClass"].Contains("XD3"), "the exposure classes of two codes");
            That(SapDesign.Choices('P', SapDesign.Table('P', "Concrete", "Eurocode 2-2004"))["Country"] is [.., "Poland", "Ireland"], "Eurocode 2-2004's countries end at Ireland");
            foreach (var item in new[] { "CmOption", "CmTol", "CbOption", "CbTol" }) That(!SapDesign.Inferred("Steel", 'P', "AISC-ASD89", item) && SapDesign.PlaceOf("Steel", 'P', "AISC-ASD89", item) is not null, item + " has its place in the file");
            That(!SapDesign.Inferred("Concrete", 'O', "Eurocode 2-2023", "BracedMajor") && !SapDesign.NotShown(SapDesign.Table('P', "Steel", "EN 1993-1-1:2005"), "RelClass", "Class 2"), "what came back from SAP2000 is proven");
            // Where SAP2000 26.3's own saves have six choices no save had shown, a word a save (NPW, 2026-12-31).
            foreach (var (kind, code, item, at, words) in new[] { ("Steel", "EN 1993-1-1:2022", "AnalysisMethod", 1200, 7), ("Steel", "Norsok N-004 2013", "NSInteractionMethod", 794, 2), ("Cold Formed", "Eurocode 3 1-3 2006", "PDelta", 400, 2),
                ("Cold Formed", "Eurocode 3 1-3 2006", "MemberBucklingInteractionEquation", 476, 5), ("Concrete", "Eurocode 2-2023", "Country", 461, 13), ("Concrete", "ACI 350-20", "CDurability", 1087, 2) })
                That(SapDesign.PlaceOf(kind, 'P', code, item)?.At == at && !SapDesign.Inferred(kind, 'P', code, item) && SapDesign.Words(kind, 'P', code, item).Length == words, $"{code} {item}: {SapDesign.PlaceOf(kind, 'P', code, item)}, {string.Join("~", SapDesign.Words(kind, 'P', code, item))}");
        });
        yield return ("sdb design: AA 2015's and AA 2020's K1, B1 and B2 are where SAP2000's own saves have them, and their demand limit is shown as SAP2000 shows it", () =>
        {
            foreach (var code in new[] { "AA 2015", "AA 2020" })
                foreach (var (item, at) in new[] { ("CmMajor", 216), ("CmMinor", 224), ("Za", 420), ("K1Major", 456), ("K1Minor", 464), ("B1Major", 580), ("B1Minor", 588), ("B2Major", 596), ("B2Minor", 604) })
                    That(SapDesign.PlaceOf("Aluminum", 'O', code, item)?.At == at && !SapDesign.Inferred("Aluminum", 'O', code, item), $"{code} {item}: {SapDesign.PlaceOf("Aluminum", 'O', code, item)}");
            That(SapDesign.ShowsOwnNumber("Aluminum", "AA 2015", "SRLimit") && !SapDesign.ShowsOwnNumber("Aluminum", "AA 2015", "LLRF") && !SapDesign.ShowsOwnNumber("Cold Formed", "AISI-16", "SRLimit"), "the demand limit");
            // Script D9B set each through SAP2000's table: No for the shear check is the last number of ACI 350-20's shell record, No for the durability the first.
            foreach (var (item, at) in new[] { ("CDurability", 0), ("ShrDesMet", 4), ("CotTheta", 8), ("AddTenForce", 16), ("CShrDes", 20) }) That(SapDesign.PlaceOf("Concrete Shell", 'P', "ACI 350-20", item) is { Block: 1 } p && p.At == at && !SapDesign.Inferred("Concrete Shell", 'P', "ACI 350-20", item), "ACI 350-20 shell " + item);
            foreach (var (code, item) in new[] { ("Indian IS 456-2000", "TopLeftAs"), ("SP 63-13330-2012", "a-crc-ult"), ("Italian NTC 2008", "RebarBot"), ("ACI 350-20", "RebarTop") }) That(!SapDesign.Inferred("Concrete", 'O', code, item), code + " " + item);
            foreach (var (code, item) in new[] { ("Italian NTC 2008", "AlphaLCC"), ("Italian NTC 2008", "RebarTop"), ("SP 63-13330-2012", "Reliability"), ("SP 63-13330-2012", "RibbedBar") }) That(!SapDesign.Inferred("Concrete", 'P', code, item), code + " " + item);
        });
        // SAP2000's own saves with each design item set through its API (PC scripts D9 and D9B, 2026-12-31; not in the repo, a folder each with ; between): log.txt has SAP2000's own table row after each step.
        if (Environment.GetEnvironmentVariable("CPM_SAP_D9") is { Length: > 0 } folders)
            yield return ("sdb design D9: every setting put by SAP2000's design API reads as SAP2000's own table has it, and is written as SAP2000 writes it", () =>
            {
                static Dictionary<string, string> Pairs(string s) => s.Split(" | ").Select(x => x.Split('=', 2)).Where(x => x.Length == 2 && x[0].Trim().Length > 0).ToDictionary(x => x[0].Trim(), x => x[1].Trim(), StringComparer.OrdinalIgnoreCase);
                static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase) || double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-6 * Math.Max(1, Math.Abs(y));
                // SAP2000's table names a beam's bar with a word of another list under NTC 2008 and SP 63 (#7 typed comes back as Heavily Welded, its number in the file is #7's), has one word for ACI 350-20's durability whatever its form has, and the plain word for an item it was told to free.
                static bool Own(string code, string item, string has) => item is "RebarTop" or "RebarBot" && has is "Hot Rolled" or "Hot Finished" or "Cold Formed" or "Stress Relieved" or "Lightly Welded" or "Heavily Welded" ||  item == "CDurability" && has == "Program Determined" || SapDesign.ShowsOwnWord(code, item) || item == "B2Minor" && code == "AA 2015" && has == "1";
                foreach (var d9 in folders.Split(';')) {
                string pt = "", ot = ""; var prefs = new Dictionary<string, string>(); var frames = new Dictionary<string, Dictionary<string, string>>(); var faults = new List<string>(); int right = 0, files = 0;
                foreach (var line in File.ReadLines(Path.Combine(d9, "log.txt")).Select(l => l.TrimEnd()))
                {
                    string? After(string word) => line.IndexOf(word, StringComparison.Ordinal) is > 0 and var i ? line[(i + word.Length)..] : null;
                    if (line.Contains(" PART ")) { pt = ot = ""; prefs = []; frames = []; }
                    if (After(" fields Preferences - ") is { } f) { pt = "Preferences - " + f[..f.LastIndexOf(" (", StringComparison.Ordinal)]; prefs = []; }
                    if (After(" fields Overwrites - ") is { } g) { ot = "Overwrites - " + g[..g.LastIndexOf(" (", StringComparison.Ordinal)]; frames = []; }
                    if (After(" HAS Preferences ") is { } h) prefs = Pairs(h);
                    if (After(" HAS Overwrites ") is { } w && Pairs(w) is var row && row.TryGetValue("Frame", out var on)) frames[on] = row;
                    if (After(" save ") is not { } save || save.Contains("-0.sdb", StringComparison.Ordinal) || prefs.Count == 0 && frames.Count == 0) continue;
                    var name = save[(save.LastIndexOf('\\') + 1)..save.IndexOf(".sdb", StringComparison.Ordinal)]; var path = Path.Combine(d9, name + ".sdb");
                    if (!File.Exists(path)) continue;
                    files++; var rows = Rows(path);
                    void Compare(string table, string who, Dictionary<string, string> has, Dictionary<string, string>? got)
                    {
                        var code = table[(table.IndexOf(" Design - ", StringComparison.Ordinal) + 10)..];
                        foreach (var (item, value) in has.Where(kv => kv.Value.Length > 0 && kv.Key is not ("Frame" or "DesignSect")))
                            if (got?.GetValueOrDefault(item) is { } ours && Same(ours, value)) right++; else if (!Own(code, item, value)) faults.Add($"{name} {who} {item}: SAP2000 {value}, ours {got?.GetValueOrDefault(item)}");
                    }
                    if (prefs.Count > 0) Compare(pt, "", prefs, rows.GetValueOrDefault(pt.ToUpperInvariant())?.FirstOrDefault());
                    foreach (var (frame, has) in frames) Compare(ot, frame, has, rows.GetValueOrDefault(ot.ToUpperInvariant())?.FirstOrDefault(r => r["Frame"] == frame));
                }
                That(files > 0 && faults.Count == 0, $"{faults.Count} different of {right + faults.Count}: " + string.Join("; ", faults.Take(8)));
                Console.WriteLine($"      {files} saves, {right} values the same");
                // ACI 350-20's shell, one choice turned at a time: the Engine's record is SAP2000's.
                if (File.Exists(Path.Combine(d9, "H350-tab-4.sdb")) && File.Exists(Path.Combine(d9, "H350-tab-5.sdb")))
                    foreach (var (n, item, word) in new[] { (1, "CShrDes", "No"), (2, "ShrDesMet", "Method 2"), (3, "AddTenForce", "No"), (4, "CDurability", "No") })
                    {
                        var from = Path.Combine(d9, "H350-tab-0.sdb"); var to = Path.Combine(Path.GetTempPath(), $"cpm-shell-{n}.sdb"); var now = Rows(from);
                        now["PREFERENCES - CONCRETE SHELL DESIGN - ACI 350-20"][0][item] = word;
                        var said = SdbSave.Save(from, now, to); That(said.Refused.Count == 0, item + ": " + string.Join("; ", said.Refused));
                        static string Shell(string f) => Convert.ToHexString(ProgramModel.Open(ProgramFile.Read(f)).Section(1).Field("ConcreteShellACI")!.Items![0].Bytes);
                        That(Shell(to) == Shell(Path.Combine(d9, $"H350-tab-{n}.sdb")), $"{item} {word}: {Shell(to)}"); File.Delete(to);
                    }
                // The values SAP2000 put on one frame, put on another one by the Engine: the two records are the same but for the frame.
                foreach (var (file, code) in new[] { ("AA15-api-DSA2-1", "AA 2015"), ("AA20-api-DSA2-1", "AA 2020") }.Where(x => File.Exists(Path.Combine(d9, x.Item1 + ".sdb"))))
                {
                    var model = ProgramModel.Open(ProgramFile.Read(Path.Combine(d9, file + ".sdb")));
                    var set = Rows(Path.Combine(d9, file + ".sdb"))[SapDesign.Table('O', "Aluminum", code)].First(r => r["Frame"] == "DSA2").Where(kv => kv.Key != "Frame").ToDictionary();
                    new SdbEdits(model).SetFrameOverwrites("Aluminum", "DSA3", set);
                    static Value? In(Value v, string name) => v.Name == name ? v : (v.Items ?? []).Where(x => x.Items is not null).Select(x => In(x, name)).FirstOrDefault(x => x is not null);
                    var after = ProgramModel.Open(ProgramFile.Read(model.Write())).Section(1);
                    byte[] Of(string frame) => In(after, "AluminumOverwrites")!.Items!.First(x => x.Items![0].Number == after.Field("Frames")!.Items!.FindIndex(y => y.Items![0].Text == frame) + 1).Items![1].Bytes;
                    var differ = Enumerable.Range(0, 628).Where(k => Of("DSA2")[k] != Of("DSA3")[k]).ToList();
                    That(differ.Count == 0, $"{file}: bytes {string.Join(",", differ)}");
                }
                }
            });
        yield return ("sdb design: SAP2000's Design and Analyze menus have its items in its order (pictures, 2026-12-31), and a changed design section keeps the frame's other overwrites", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            void Order(string function, params string[] items)
            {
                var at = page.IndexOf("function " + function + "(", StringComparison.Ordinal);
                That(at > 0, function);
                foreach (var item in items) { var next = page.IndexOf(item, at, 6000, StringComparison.Ordinal); That(next > 0, $"{function}: {item} is missing or out of its place"); at = next; }
            }
            Order("sapDesignMenu", "View/Revise Preferences...", "View/Revise Overwrites...", "Select Design Groups...", "Select Design Combos...", "Set Displacement Targets...", "Set Time Period Targets...", "Start Design/Check of Structure", "Display Design Info...",
                "Make Auto Select Section Null...", "Change Design ", "Reset Design ", "Verify Analysis vs Design ", "Verify All Members Passed...", "Reset All ", "Delete ");
            Order("sapAnalyzeMenu", "Set Analysis Options...", "Design and Response Recovery Options...", "Analysis Model for Nonlinear Hinges...", "Create Analysis Model", "Set Load Cases to Run...", "Run Analysis", "Model Alive", "Merge Analysis Results", "Modify Undeformed Geometry...",
                "Show Analysis Messages...", "Show Last Run Details...");
            // The tool names an object by "object"; read by "name" the frame had no overwrites, and the change wrote its row without them.
            That(!page.Contains("(pd.objects || []).map(o => [o.name", StringComparison.Ordinal), "an object read by a name it does not have");
        });
        if (Environment.GetEnvironmentVariable("CPM_SAP_DESIGN") is { Length: > 0 } unused)
            yield return ("sdb design: deleting the sections nothing uses and changing a frame's keep every design overwrite's section (the pile model C4 SAP2000 could not analyse, 2026-12-31)", () =>
            {
                var model = ProgramModel.Open(unused);
                var e = new SdbEdits(model);
                var root = model.Section(1);
                var (frames, sections) = (root.Field("Frames")!.Items!, root.Field("FrameSections")!.Items!);
                string Name(long place) => sections[(int)place - 1].Field("Name")!.Text;
                // The concrete overwrites: the frame's place, then its design section's.
                static IEnumerable<Value> Records(Value v) => v.Class == "S_ConcreteData" ? [v] : (v.Items ?? []).SelectMany(Records);
                var records = Records(root).ToList();
                That(records.Count > 0, "a model with concrete design overwrites");
                List<string> Wrong() => records.Select(r => (Frame: frames[BitConverter.ToInt32(r.Items![0].Bytes, 0) - 1], Section: BitConverter.ToInt32(r.Items![0].Bytes, 4)))
                    .Where(r => r.Section > 0 && r.Section != r.Frame.Field("Section")!.Number).Select(r => $"{r.Frame.Field("Name")!.Text}: {r.Section}").ToList();
                That(Wrong().Count == 0, "as SAP2000 saved it" + ": " + string.Join(", ", Wrong().Take(3)));
                var before = frames.Select(f => Name(f.Field("Section")!.Number)).ToList();
                var gone = 0;
                foreach (var name in sections.Select(s => s.Field("Name")!.Text).Except(before).ToList())
                    try { e.DeleteFrameSection(name); gone++; } catch (Exception ex) when (ex is NotSupportedException or InvalidDataException) { /* something else uses it */ }
                That(gone > 0, "a section nothing uses");
                That(frames.Select(f => Name(f.Field("Section")!.Number)).SequenceEqual(before), "each frame has its section");
                That(Wrong().Count == 0, "after the deletes" + ": " + string.Join(", ", Wrong().Take(3)));
                if (Environment.GetEnvironmentVariable("CPM_SAP_CLEANED") is { Length: > 0 } to)
                {
                    foreach (var name in root.Field("ShellSections")!.Items!.Select(m => m.Field("Name")!.Text).ToList())
                        try { e.DeleteShellSection(name); } catch (Exception ex) when (ex is NotSupportedException or InvalidDataException) { }
                    foreach (var name in root.Field("Materials")!.Items!.Select(m => m.Field("Name")!.Text).ToList())
                        try { e.DeleteMaterial(name); } catch (Exception ex) when (ex is NotSupportedException or InvalidDataException) { }
                    model.Write(to);
                }
                if (sections.Count > 1)
                {
                    var frame = frames[BitConverter.ToInt32(records[0].Items![0].Bytes, 0) - 1];
                    e.SetFrameSection(frame.Field("Name")!.Text, Name(frame.Field("Section")!.Number == 1 ? 2 : 1));
                    That(Wrong().Count == 0, "after a frame's own change" + ": " + string.Join(", ", Wrong().Take(3)));
                }
            });
        if (Environment.GetEnvironmentVariable("CPM_SAP_DESIGN") is { Length: > 0 } menus)
            yield return ("sdb design: what the Design and Analyze menus set is in the saved .sdb", () =>
            {
                var folder = Directory.CreateTempSubdirectory("cpm-menus").FullName;
                try
                {
                    var file = Path.Combine(folder, "a.sdb");
                    File.Copy(menus, file);
                    var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(file)!.Model);
                    void Call(string tool, object args)
                    {
                        var r = new CsiProMax.Tools.ModelTool(HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(engine), new CsiProMax.Tools.ToolArgs(
                            System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, System.Text.Json.JsonElement>>(System.Text.Json.JsonSerializer.Serialize(args))!));
                        That(!r.IsError, tool + ": " + r.Text);
                    }
                    var was = Rows(file);
                    var concrete = was["PROGRAM CONTROL"][0]["ConcCode"];
                    var table = SapDesign.Table('O', "Concrete", concrete);
                    var materials = was["MATERIAL PROPERTIES 01 - GENERAL"].Where(r => r["Type"] == "Concrete").Select(r => r["Material"]).ToHashSet();
                    var sections = was["FRAME SECTION PROPERTIES 01 - GENERAL"].Where(r => materials.Contains(r.GetValueOrDefault("Material") ?? "")).Select(r => r["SectionName"]).ToHashSet();
                    var beam = was["FRAME SECTION ASSIGNMENTS"].First(r => sections.Contains(r["AnalSect"]))["Frame"];
                    var assign = engine.Model.LineAssigns.First(l => l.Label == beam || l.Label.StartsWith(beam + "_", StringComparison.Ordinal));
                    Call("assign_frame_data", new { objects = new[] { assign.Label + "@" + assign.Story }, tables = new Dictionary<string, object> { [table] = new[] { new { RLLF = "0.77" } } } });
                    // A code tried, its preferences typed, and another taken after it: the first one's do not stop the save.
                    Call("set_program_form", new { design = "steel", code = "BS5950 2000", table = SapDesign.Table('P', "Steel", "BS5950 2000"), values = new { SRatioLimit = "0.9" } });
                    Call("set_program_form", new { design = "steel", code = "Eurocode 3-2005" is var other && SapDesign.Codes("Steel").Contains(other) ? other : "AISC 360-10" });
                    Call("set_program_form", new { table = "Analysis Options", values = new { Solver = "Multithreaded", SolverProc = "Separate Process", NumParallel = "4", HingeOpt = "As Links", HingeLnkOpt = "Mixed", LinkF0 = "0.3", NumDThreads = "3", UseMMFiles = "No", StiffCase = "DEAD" } });
                    Call("define_table_rows", new { table = "Auto Combination Option Data 01 - General", name = "Concrete", rows = new[] { new { DesignType = "Concrete", AutoGen = "No" } } });
                    engine.Save();
                    That(engine.LastSave.StartsWith("Saved", StringComparison.Ordinal) && !File.Exists(Path.ChangeExtension(file, ".s2k")), "the save: " + engine.LastSave);
                    // SAP2000 26.3 opened and kept every one of these (the hinges' mixed damping last, NPQ12 T7 and T8, 2026-12-31): none is named as not proven.
                    That(!engine.LastSave.Contains("not proven", StringComparison.OrdinalIgnoreCase), "nothing is left to name: " + engine.LastSave);
                    var now = Rows(file);
                    That(now[table.ToUpperInvariant()].First(r => r["Frame"] == beam)["RLLF"] == "0.77", "the overwrite of " + beam);
                    var o = now["ANALYSIS OPTIONS"][0];
                    That(o["Solver"] == "Multithreaded" && o["SolverProc"] == "Analysis Process" && o["NumParallel"] == "4" && o["HingeOpt"] == "As Links" && o["HingeLnkOpt"] == "Mixed" && o["LinkF0"] == "0.3" && o["NumDThreads"] == "3" && o["UseMMFiles"] == "No" && o["StiffCase"] == "DEAD", "the analysis options: " + string.Join(" ", o));
                    That(now["AUTO COMBINATION OPTION DATA 01 - GENERAL"].Any(r => r["DesignType"] == "Concrete" && r["AutoGen"] == "No"), "the automatic combinations");
                    // Back to what SAP2000 starts with: the ones not in use leave the row.
                    engine = new(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(file)!.Model);
                    Call("set_program_form", new { table = "Analysis Options", values = new { SolverProc = "Auto", HingeOpt = "In Elements" } });
                    engine.Save();
                    o = Rows(file)["ANALYSIS OPTIONS"][0];
                    That(o["HingeOpt"] == "In Elements" && !o.ContainsKey("NumParallel") && !o.ContainsKey("HingeLnkOpt") && !o.ContainsKey("LinkF0"), "not in use: " + string.Join(" ", o));
                }
                finally { Directory.Delete(folder, true); }
            });
        yield return ("sdb design: every code of SAP2000 is written, with every preference and overwrite whose place is known, and reads back", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-design").FullName;
            try
            {
                int codes = 0, prefs = 0, noPrefs = 0, overs = 0, noOvers = 0;
                var list = new List<string>();
                var faults = new System.Collections.Concurrent.ConcurrentBag<string>();
                foreach (var (kind, field) in CodeFields)
                    foreach (var code in SapDesign.Codes(kind))
                    {
                        codes++;
                        var known = SapDesign.Items(kind, 'P', code).Where(i => Known(kind, 'P', code, i.Name)).ToList();
                        var knownOver = SapDesign.Items(kind, 'O', code).Where(i => Known(kind, 'O', code, i.Name)).ToList();
                        noPrefs += SapDesign.Items(kind, 'P', code).Length - known.Count; noOvers += SapDesign.Items(kind, 'O', code).Length - knownOver.Count;
                        prefs += known.Count; overs += knownOver.Count;
                        list.Add($"{kind}\t{code}\t{known.Count}\t{string.Join(",", SapDesign.Items(kind, 'P', code).Except(known).Select(i => i.Name))}\t{knownOver.Count}\t{string.Join(",", SapDesign.Items(kind, 'O', code).Except(knownOver).Select(i => i.Name))}");
                    }
                if (codes != 96 || prefs < 1500 || overs < 2550) throw new Exception($"the design list has {codes} codes, {prefs} preferences and {overs} overwrites with a place");
                if (Environment.GetEnvironmentVariable("CPM_SAP_DESIGN") is not { Length: > 0 } model) return;
                var only = Environment.GetEnvironmentVariable("CPM_SAP_DESIGN_ONLY") is { Length: > 0 } text ? new System.Text.RegularExpressions.Regex(text) : null;
                // The first frame, or the one of the kind's own material in the model SAP2000's saves were made from (DSS1 steel, DSC1 concrete, DSA1 aluminum, DSF1 cold formed).
                var frames = Rows(model)["CONNECTIVITY - FRAME"].Select(r => r["Frame"]).ToList();
                string FrameOf(string kind) => frames.Find(f => f == (kind switch { "Steel" => "DSS1", "Concrete" => "DSC1", "Aluminum" => "DSA1", _ => "DSF1" })) ?? frames[0];
                // CPM_SAP_DESIGN_KEEP = a folder that keeps each written file with the values it should show, to open them in SAP2000.
                var keep = Environment.GetEnvironmentVariable("CPM_SAP_DESIGN_KEEP") is { Length: > 0 } to2 ? Directory.CreateDirectory(to2).FullName : null;
                Parallel.ForEach(CodeFields.SelectMany(k => SapDesign.Codes(k.Kind).Select(c => (k.Kind, k.Field, Code: c))).Where(c => only is null || only.IsMatch(c.Kind + " " + c.Code)), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount) }, x =>
                {
                    var (kind, field, code) = x;
                    string name = Path.Combine(folder, string.Concat((kind + code).Where(char.IsLetterOrDigit))), one = name + "-1.sdb", two = name + "-2.sdb";
                    try
                    {
                        // The code alone.
                        var now = Rows(model);
                        now["PROGRAM CONTROL"][0][field] = code;
                        var saved = SdbSave.Save(model, now, one);
                        // An older edition SAP2000 26.3 has tables for and does not take: refused by name.
                        if (SapDesign.NoLonger(kind, code)) { if (saved.Refused.Count == 0) faults.Add($"{kind} {code}: written, and SAP2000 does not take it"); return; }
                        if (saved.Refused.Count > 0) { faults.Add($"{kind} {code}: {saved.Refused[0]}"); return; }
                        if (!File.Exists(one)) File.Copy(model, one); // the model's own code: nothing to write
                        var back = Rows(one);
                        if (back["PROGRAM CONTROL"][0][field] != SapDesign.FileCode(kind, code)) { faults.Add($"{kind} {code}: the file says {back["PROGRAM CONTROL"][0][field]}"); return; }
                        // Every preference and overwrite with a place.
                        var sent = new List<(string Table, string Field, string Value)>();
                        var table = SapDesign.Table('P', kind, code);
                        var seq = 0;
                        if (back.GetValueOrDefault(table)?.FirstOrDefault() is { } row)
                            foreach (var item in SapDesign.Items(kind, 'P', code))
                                // The provision (LRFD or ASD) changes which factors the table shows: it stays here.
                                if (item.Name != "Provision" && SapDesign.PlaceOf(kind, 'P', code, item.Name) is { } p && row.TryGetValue(item.Name, out var v)) { row[item.Name] = Other(SapDesign.Words(kind, 'P', code, item.Name), p, v, seq++); sent.Add((table, item.Name, row[item.Name])); }
                        var over = SapDesign.Table('O', kind, code);
                        var placed = SapDesign.Items(kind, 'O', code).Where(i => Known(kind, 'O', code, i.Name) && i.Name != "DesignSect").ToList();
                        if (placed.Count > 0)
                        {
                            var rows = back.TryGetValue(over, out var had) ? had : back[over] = [];
                            // A frame's overwrites are of the design it has: one of the kind, or the first frame of a model with none.
                            var own = rows.FirstOrDefault();
                            if (own is null) rows.Add(own = new(StringComparer.OrdinalIgnoreCase) { ["Frame"] = FrameOf(kind) });
                            foreach (var item in placed) { own[item.Name] = Other(SapDesign.Words(kind, 'O', code, item.Name), SapDesign.PlaceOf(kind, 'O', code, item.Name)!.Value, "", seq++); sent.Add((over, item.Name, own[item.Name])); }
                        }
                        if (sent.Count == 0) return;
                        saved = SdbSave.Save(one, back, two);
                        if (saved.Refused.Count > 0) { faults.Add($"{kind} {code}: {string.Join(" / ", saved.Refused.Take(2))}"); return; }
                        if (keep is not null)
                        {
                            File.Copy(two, Path.Combine(keep, Path.GetFileName(name) + ".sdb"), true);
                            File.WriteAllLines(Path.Combine(keep, Path.GetFileName(name) + ".txt"), sent.Select(x => $"{x.Table}|{x.Field}|{x.Value}").Prepend($"PROGRAM CONTROL|{field}|{SapDesign.FileCode(kind, code)}"));
                        }
                        // A record for every frame of the design, or SAP2000 drops them all on opening (its own message, 2026-12-24): field 52 is the design, 53 the record.
                        if (placed.Count > 0 && ProgramModel.Open(ProgramFile.Read(two)).Section(1).Field("Frames")!.Items!.Count(x => x.Items![52].Number == (kind switch { "Steel" => 1, "Concrete" => 2, "Aluminum" => 7, _ => 8 }) && x.Items[53].Number == 0) is > 0 and var bare)
                            faults.Add($"{kind} {code}: {bare} frames with no design record");
                        var read = Rows(two);
                        foreach (var (t, f, v) in sent)
                            if ((read.GetValueOrDefault(t) ?? []).All(r => r.GetValueOrDefault(f) != v)) faults.Add($"{t} {f}: {v} reads back as {read.GetValueOrDefault(t)?.FirstOrDefault()?.GetValueOrDefault(f)}");
                    }
                    catch (Exception e) { faults.Add($"{kind} {code}: {e.GetType().Name} {e.Message}"); }
                });
                var line = $"{codes} codes, {prefs} preferences and {overs} overwrites written; no place yet: {noPrefs} preferences, {noOvers} overwrites";
                Console.WriteLine("      " + line);
                if (Environment.GetEnvironmentVariable("CPM_SAP_DESIGN_LIST") is { Length: > 0 } to) File.WriteAllLines(to, new[] { line, "kind\tcode\tpreferences written\tpreferences refused\toverwrites written\toverwrites refused" }.Concat(list).Concat(faults.Select(f => "FAULT\t" + f)));
                if (!faults.IsEmpty) throw new Exception($"{faults.Count} faults: " + string.Join("; ", faults.Order().Select(f => f.Length > 260 ? f[..260] : f).Take(12)));
            }
            finally { Directory.Delete(folder, true); }
        });
    }
}

    /// <summary>A SAP2000 with steel code AASHTO LRFD 2020 and one bracing; it has no call that applies a table, so sending one fails.</summary>
    public sealed class BracedAashto
    {
        public static readonly Dictionary<string, (string[] Fields, string[] Data)> Tables = new()
        {
            ["Frame Design Bracing - Point"] = (["Frame", "RelDist"], ["DSS1", "0.4"]), ["Preferences - Steel Design - AASHTO-LRFD-2020"] = (["PatLLF", "PhiC"], ["0.75", "0.95"]),
        };
        public TablesOf DatabaseTables { get; } = new();
        public sealed class TablesOf
        {
            public int GetAvailableTables(ref int n, ref string[] keys, ref string[] names, ref int[] import) { keys = names = [.. Tables.Keys]; (n, import) = (keys.Length, new int[keys.Length]); return 0; }
            public int CancelTableEditing() => 0;
            public int GetTableForEditingArray(string key, string group, ref int version, ref string[] fields, ref int records, ref string[] data) { (fields, data) = Tables[key]; records = 1; return 0; }
        }
    }

    /// <summary>A SAP2000 with one design table, which remembers what it was asked for.</summary>
    public sealed class OneDesignTable
    {
        public const string Has = "Preferences - Steel Design - AISC 360-16";
        public TablesOf DatabaseTables { get; } = new();
        public sealed class TablesOf
        {
            public List<string> Asked { get; } = [];
            public int GetAvailableTables(ref int n, ref string[] keys, ref string[] names, ref int[] import) { (n, keys, names, import) = (1, [Has], [Has], [2]); return 0; }
            public int CancelTableEditing() => 0;
            public int GetTableForEditingArray(string key, string group, ref int version, ref string[] fields, ref int records, ref string[] data)
            {
                Asked.Add(key);
                if (key != Has) return 1;
                (fields, records, data) = (["THDesign"], 1, ["Envelopes"]);
                return 0;
            }
        }
    }
