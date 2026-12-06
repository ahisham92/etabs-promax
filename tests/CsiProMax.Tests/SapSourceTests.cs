using System.Text.RegularExpressions;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>A SAP2000 file opened in CSI ProMax and written again keeps every table, row and field (SourceTables).</summary>
static class SapSourceTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", name));

    /// <summary>A file as SAP2000 itself writes one: its own joint and frame names ("J7", "305"), fields CSI ProMax has no
    /// place for (S33, S22, GUIDs, notes), a column drawn top to bottom, and a table no form holds.</summary>
    static string AsSap2000Writes(string text)
    {
        var table = "";
        var frames = new Dictionary<string, string>();
        string F(string n) => frames.TryGetValue(n, out var f) ? f : frames[n] = (301 + frames.Count).ToString();
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = raw;
            if (line.StartsWith("TABLE:")) table = line[6..].Trim().Trim('"');
            else if (line.StartsWith("   "))
            {
                var jointTable = table.StartsWith("JOINT") || table.StartsWith("CONNECTIVITY") || table.StartsWith("CONSTRAINT")
                    || table.StartsWith("GROUPS 2") && line.Contains("ObjectType=Joint");
                if (jointTable) line = Regex.Replace(line, @"\b(Joint\w*|ObjectLabel)=(\d+)\b", "$1=J$2");
                if (table.StartsWith("FRAME") || table == "CONNECTIVITY - FRAME") line = Regex.Replace(line, @"\bFrame=(\S+)", m => "Frame=" + F(m.Groups[1].Value));
                if (table.StartsWith("GROUPS 2") && line.Contains("ObjectType=Frame")) line = Regex.Replace(line, @"\bObjectLabel=(\S+)", m => "ObjectLabel=" + F(m.Groups[1].Value));
                if (table == "FRAME SECTION PROPERTIES 01 - GENERAL") line += "   S33=0.0123456789   S22=0.004567   GUID=1b2c-77   Notes=\"from the steel catalogue\"";
                if (table == "CONNECTIVITY - FRAME") line += "   Length=3.25   GUID=f-" + lines.Count;
                if (table == "JOINT COORDINATES") line += "   GUID=j-" + lines.Count;
            }
            if (line.StartsWith("END TABLE DATA"))
            {
                lines.Add("TABLE:  \"OVERWRITES - CONCRETE DESIGN 1 - ACI 318-19\"");
                lines.Add("   Frame=301   DesignSect=C1   DesignType=Column   RLLF=0.8   XLMajor=0");
                lines.Add("");
            }
            lines.Add(line);
        }
        return string.Join("\r\n", lines);
    }

    /// <summary>Every difference of two files' tables: a table gone or added, a row count, a field's value.</summary>
    static List<string> Differences(string a, string b)
    {
        var ta = CsiTableText.Parse(a); var tb = CsiTableText.Parse(b);
        var out_ = new List<string>();
        foreach (var (name, rows) in ta)
        {
            if (!tb.TryGetValue(name, out var other)) { out_.Add($"{name}: gone"); continue; }
            if (rows.Count != other.Count) { out_.Add($"{name}: {other.Count} rows, not {rows.Count}"); continue; }
            for (var i = 0; i < rows.Count; i++)
            {
                foreach (var (k, v) in rows[i])
                    if (!other[i].TryGetValue(k, out var w) || w != v) out_.Add($"{name} row {i + 1} {k}: '{w}', not '{v}'");
                foreach (var k in other[i].Keys.Where(k => !rows[i].ContainsKey(k))) out_.Add($"{name} row {i + 1}: field {k} added");
            }
        }
        foreach (var name in tb.Keys.Where(k => !ta.ContainsKey(k))) out_.Add($"{name}: added");
        return out_;
    }

    static List<Dictionary<string, string>> Rows(string text, string table) => CsiTableText.Parse(text).GetValueOrDefault(table) ?? [];

    public static IEnumerable<(string Name, Action Body)> All()
    {
        var sap = AsSap2000Writes(Sample("sap2000-test-frame.s2k"));

        // Every-command test on P01 and D19011 (2026-12-06): a concrete whose Fc changed takes the new eFc unless eFc was set apart.
        yield return ("SAP2000 material: a changed Fc moves eFc with it, an eFc set apart stays", () =>
        {
            Material Concrete(string efc) => new() { Name = "C", Lines = [["TYPE", "Concrete", "FC", "45000"]], Tables = new() { ["Concrete Data"] = [new() { ["Fc"] = "40000", ["eFc"] = efc }] } };
            Check(ProgramTables.MaterialData(Concrete("40000"))["Concrete Data"][0]["eFc"] == "45000", "eFc did not follow Fc");
            Check(ProgramTables.MaterialData(Concrete("48000"))["Concrete Data"][0]["eFc"] == "48000", "an eFc set apart changed");
        });
        // add_walls on D19011 (2026-12-06): a new corner at the file's joint 12942 within rounding is that joint, one row.
        yield return ("SAP2000 .SDB save: one joint at the file's place within rounding is one row; two places stay two", () =>
        {
            Dictionary<string, string> J(string n, string y) => new() { ["Joint"] = n, ["XorR"] = "12", ["Y"] = y, ["Z"] = "11.6" };
            var t = new Dictionary<string, List<Dictionary<string, string>>> { ["JOINT COORDINATES"] = [J("12942", "-2.7220892E-11"), J("12942", "0"), J("7", "0"), J("7", "1")] };
            CsiProMax.ProgramFiles.SdbSave.OneRowPerJoint(t);
            Check(t["JOINT COORDINATES"].Count == 3 && t["JOINT COORDINATES"][0]["Y"] == "-2.7220892E-11", "rows: " + t["JOINT COORDINATES"].Count);
        });
        yield return ("SAP2000 file: opened and written again, every table, row and field is the same (names, S33/S22, GUIDs, notes, tables with no form)", () =>
        {
            var read = S2kReader.Read(sap, "Real");
            Check(!read.Exact && read.Model.Source is { Program: "sap2000" }, "the file is kept with the model");
            var back = S2kWriter.Write(read.Model).Text;
            var lost = Differences(sap, back);
            Check(lost.Count == 0, $"{lost.Count} difference(s): " + string.Join(" | ", lost.Take(15)));
            // And through the .cpm (saved, opened again) and the file the Modeler writes (opened again, carried model).
            var reopened = ModelFile.FromJson(ModelFile.ToJson(read.Model));
            lost = Differences(sap, S2kWriter.Write(reopened).Text);
            Check(lost.Count == 0, "after the .cpm: " + string.Join(" | ", lost.Take(10)));
            var carried = S2kReader.Read(EmbeddedModel.Attach(back, read.Model), "Again");
            Check(carried.Exact, "the written file opens as the model it carries");
            lost = Differences(sap, S2kWriter.Write(carried.Model).Text);
            Check(lost.Count == 0, "a second round trip: " + string.Join(" | ", lost.Take(10)));
        });

        yield return ("SAP2000 file: CSI ProMax's own .s2k round trip is the same too (every sample table, the derived section values kept)", () =>
        {
            var own = Sample("sap2000-test-frame.s2k");
            var lost = Differences(own, S2kWriter.Write(S2kReader.Read(own, "Own").Model).Text);
            Check(lost.Count == 0, string.Join(" | ", lost.Take(15)));
        });

        // Every-command test on D19011 S00-26 (2026-12-06): define_stories raising the top story and align_joints made every
        // moved frame, area and joint a new one in the file, their releases and local axes "taken off" the old ones.
        static CsiProMax.Tools.ToolResult Tool(CsiProMax.Assistant.Etabs.OfflineEtabs e, string tool, string json) =>
            new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(e), new CsiProMax.Tools.ToolArgs(System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, System.Text.Json.JsonElement>>(json)!));
        static HashSet<string> Names(string text, string table, string key) => Rows(text, table).Select(r => r[key]).ToHashSet();
        yield return ("SAP2000 file: the top story raised keeps every joint, frame and area name of the file (the joints move)", () =>
        {
            var m = S2kReader.Read(sap, "Raise").Model;
            var e = new CsiProMax.Assistant.Etabs.OfflineEtabs(m);
            var last = m.Stories[^1].Name;
            var stories = string.Join(",", m.Stories.Skip(1).Select(x => $$"""{"name":"{{x.Name}}","height":{{CsiProMax.E2k.E2kText.Number(x.Name == last ? x.Height + 0.5 : x.Height)}},"was":"{{x.Name}}"}"""));
            var r = Tool(e, "define_stories", $$"""{"stories":[{{stories}}]}""");
            Check(!r.IsError, r.Text);
            var back = S2kWriter.Write(e.Model).Text;
            foreach (var (table, key) in new[] { ("JOINT COORDINATES", "Joint"), ("CONNECTIVITY - FRAME", "Frame"), ("CONNECTIVITY - AREA", "Area"), ("FRAME RELEASE ASSIGNMENTS 1 - GENERAL", "Frame") })
                Check(Names(back, table, key).SetEquals(Names(sap, table, key)), $"{table}: new {string.Join(" ", Names(back, table, key).Except(Names(sap, table, key)).Take(5))}, gone {string.Join(" ", Names(sap, table, key).Except(Names(back, table, key)).Take(5))}");
            var top = Rows(sap, "JOINT COORDINATES").Max(x => double.Parse(x["Z"], System.Globalization.CultureInfo.InvariantCulture));
            var moved = Rows(back, "JOINT COORDINATES").Where(x => Rows(sap, "JOINT COORDINATES").First(o => o["Joint"] == x["Joint"])["Z"] != x["Z"]).ToList();
            Check(moved.Count > 0 && moved.All(x => Math.Abs(double.Parse(x["Z"], System.Globalization.CultureInfo.InvariantCulture) - top - 0.5) < 1e-9), "the top joints did not move up 0.5 by name: " + moved.Count);
        });
        yield return ("SAP2000 file: align_joints moves one joint by name; its frames and areas keep their names and their other ends", () =>
        {
            // Each area its own name, as SAP2000 names them (the sample's F1_Story1 and F1_Story2 read as one label).
            var own = string.Join("\n", sap.Split('\n').Select(l => l.Contains("Area=") || l.Contains("ObjectType=Area") ? Regex.Replace(l, @"\b(Area|ObjectLabel)=(\w+)_(\w+)", "$1=A$2$3") : l));
            var m = S2kReader.Read(own, "Align").Model;
            var e = new CsiProMax.Assistant.Etabs.OfflineEtabs(m);
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam);
            var p = m.Point(m.Line(beam.Label)!.PointI)!;
            var r = Tool(e, "align_joints", $$"""{"mode":"y","joints":[[{{CsiProMax.E2k.E2kText.Number(p.X)}},{{CsiProMax.E2k.E2kText.Number(p.Y)}},"{{beam.Story}}"]],"value":{{CsiProMax.E2k.E2kText.Number(p.Y + 0.25)}}}""");
            Check(!r.IsError, r.Text);
            var back = S2kWriter.Write(e.Model).Text;
            foreach (var (table, key) in new[] { ("JOINT COORDINATES", "Joint"), ("CONNECTIVITY - FRAME", "Frame"), ("CONNECTIVITY - AREA", "Area") })
                Check(Names(back, table, key).SetEquals(Names(own, table, key)), $"{table}: new {string.Join(" ", Names(back, table, key).Except(Names(own, table, key)).Take(5))}, gone {string.Join(" ", Names(own, table, key).Except(Names(back, table, key)).Take(5))}");
            var moved = Rows(back, "JOINT COORDINATES").Where(x => Rows(own, "JOINT COORDINATES").First(o => o["Joint"] == x["Joint"]) is var o && (o["XorR"] != x["XorR"] || o["Y"] != x["Y"] || o["Z"] != x["Z"])).ToList();
            Check(moved.Count == 1, $"{moved.Count} joints moved, not 1");
            Check(Rows(back, "CONNECTIVITY - FRAME").Select(x => x["JointI"] + x["JointJ"]).SequenceEqual(Rows(own, "CONNECTIVITY - FRAME").Select(x => x["JointI"] + x["JointJ"])), "a frame changed its joints");
        });
        // merge_joints on S00-26 (2026-12-06): an area with both merged joints named one joint twice, which SAP2000 takes from no one.
        yield return ("SAP2000 merge_joints: an area with both merged corners keeps its name, section and loads with three corners; a frame on both goes", () =>
        {
            var m = S2kReader.Read(sap, "Merge").Model;
            var area = m.AreaAssigns.First(a => m.Area(a.Label)!.PointNames.Count == 4);
            var (p0, p1) = (m.Point(m.Area(area.Label)!.PointNames[0])!, m.Point(m.Area(area.Label)!.PointNames[1])!);
            m.AreaLoads.Add(new AreaLoad { Object = area.Label, Story = area.Story, Tokens = ["TYPE", "UNIFF", "DIR", "Gravity", "LC", m.LoadPatterns[0].Name, "FVAL", "1.5"] });
            var edge = m.LineAssigns.FirstOrDefault(a => m.Line(a.Label) is { } l && new[] { l.PointI, l.PointJ }.ToHashSet().SetEquals([p0.Name, p1.Name]));
            var (merged, removed) = ModelOps.MergePoints(m, [p0.Name, p1.Name], Math.Sqrt(Math.Pow(p0.X - p1.X, 2) + Math.Pow(p0.Y - p1.Y, 2)) + 0.001);
            Check(merged == 1, "merged " + merged);
            var a = m.Area(area.Label)!;
            Check(a.PointNames.Count == 3 && a.PointNames.Distinct().Count() == 3 && a.StoriesBelow.Count == 3, "corners: " + string.Join(" ", a.PointNames));
            Check(m.AreaAssigns.Exists(x => x.Label == area.Label && x.Story == area.Story && x.Section == area.Section), "the area's section went");
            Check(m.AreaLoads.Exists(l => l.Object == area.Label && l.Story == area.Story && l.Tokens.Contains("1.5")), "the area's load went");
            if (edge is not null) Check(removed.Any(o => o.Line && o.Label == edge.Label) && !m.LineAssigns.Exists(x => x.Label == edge.Label), "the frame on both joints stayed");
            foreach (var row in Rows(S2kWriter.Write(m).Text, "CONNECTIVITY - AREA"))
            {
                var corners = row.Where(kv => System.Text.RegularExpressions.Regex.IsMatch(kv.Key, @"^Joint\d+$")).Select(kv => kv.Value).ToList();
                Check(corners.Distinct().Count() == corners.Count && corners.Count == int.Parse(row["NumJoints"]), "an area names a joint twice: " + string.Join(" ", row.Select(kv => kv.Key + "=" + kv.Value)));
            }
        });
        yield return ("SAP2000 merge_joints: two corners that are not next to each other are refused, and the model stays as it was", () =>
        {
            var m = S2kReader.Read(sap, "Fold").Model;
            var area = m.AreaAssigns.First(a => m.Area(a.Label)!.PointNames.Count == 4);
            var (p0, p2) = (m.Point(m.Area(area.Label)!.PointNames[0])!, m.Point(m.Area(area.Label)!.PointNames[2])!);
            var before = ModelFile.ToJson(m);
            try { ModelOps.MergePoints(m, [p0.Name, p2.Name], Math.Sqrt(Math.Pow(p0.X - p2.X, 2) + Math.Pow(p0.Y - p2.Y, 2)) + 0.001); throw new Exception("not refused"); }
            catch (ArgumentException ex) { Check(ex.Message.Contains("fold", StringComparison.OrdinalIgnoreCase), ex.Message); }
            Check(ModelFile.ToJson(m) == before, "the refusal changed the model");
        });
        yield return ("SAP2000 file: a changed section changes only that frame's row; the file's names and other fields stay", () =>
        {
            var m = S2kReader.Read(sap, "Edit").Model;
            var sections = m.FrameSections.Select(s => s.Name).ToList();
            Check(sections.Count >= 2, "two sections to swap between");
            var assign = m.LineAssigns.First(a => a.Section is { Length: > 0 });
            var was = assign.Section!;
            assign.Section = sections.First(s => s != was);
            var back = S2kWriter.Write(m).Text;
            var lost = Differences(sap, back);
            Check(lost.Count > 0 && lost.All(d => d.StartsWith("FRAME SECTION ASSIGNMENTS row ") && (d.Contains(" AnalSect:") || d.Contains(" SectionType:"))) && lost.Select(d => d.Split(' ')[4]).Distinct().Count() == 1,
                "only the one frame's section (and its shape) changes: " + string.Join(" | ", lost.Take(10)));
        });

        yield return ("SAP2000 file: a frame taken away goes from every table that names it, nothing else does", () =>
        {
            var m = S2kReader.Read(sap, "Delete").Model;
            var gone = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam);
            m.LineAssigns.Remove(gone);
            var back = S2kWriter.Write(m).Text;
            int Count(string t, string text) => Rows(text, t).Count;
            Check(Count("CONNECTIVITY - FRAME", back) == Count("CONNECTIVITY - FRAME", sap) - 1, "one connectivity row less");
            Check(Count("FRAME SECTION ASSIGNMENTS", back) == Count("FRAME SECTION ASSIGNMENTS", sap) - 1, "one section assignment less");
            var lost = Differences(sap, back).Where(d => !d.StartsWith("CONNECTIVITY - FRAME") && !d.StartsWith("FRAME SECTION ASSIGNMENTS") && !d.StartsWith("GROUPS 2")).ToList();
            Check(lost.Count == 0, "nothing else changes: " + string.Join(" | ", lost.Take(10)));
            var names = Rows(back, "CONNECTIVITY - FRAME").Select(r => r["Frame"]).ToHashSet();
            Check(Rows(back, "FRAME SECTION ASSIGNMENTS").All(r => names.Contains(r["Frame"])), "no section assignment for a frame that is gone");
            Check(Rows(back, "CONNECTIVITY - FRAME").All(r => r.ContainsKey("GUID") && r.ContainsKey("Length")), "the frames left keep the fields SAP2000 gave them");
        });

        yield return ("SAP2000 file: a new beam joins the file's own joints, and gets a name no other frame has", () =>
        {
            var m = S2kReader.Read(sap, "Add").Model;
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam);
            var line = m.Line(beam.Label)!;
            var otherStory = m.Stories[^1].Name == beam.Story ? m.Stories[1].Name : m.Stories[^1].Name;
            if (!m.LineAssigns.Exists(a => a.Label == beam.Label && a.Story == otherStory))
                m.LineAssigns.Add(new LineAssign { Label = beam.Label, Story = otherStory, Section = beam.Section, Extra = [ModelEdit.LineAssignDefaults(LineKind.Beam)] });
            else
            {
                m.Lines.Add(new LineObject { Label = "NEWB", Kind = LineKind.Beam, PointI = line.PointJ, PointJ = line.PointI });
                m.LineAssigns.Add(new LineAssign { Label = "NEWB", Story = beam.Story, Section = beam.Section, Extra = [ModelEdit.LineAssignDefaults(LineKind.Beam)] });
            }
            var back = S2kWriter.Write(m).Text;
            var before = Rows(sap, "CONNECTIVITY - FRAME"); var after = Rows(back, "CONNECTIVITY - FRAME");
            Check(after.Count == before.Count + 1, $"one frame more: {after.Count} vs {before.Count}");
            var joints = Rows(back, "JOINT COORDINATES").Select(r => r["Joint"]).ToHashSet();
            Check(after.All(r => joints.Contains(r["JointI"]) && joints.Contains(r["JointJ"])), "every frame joins joints the file has: " + string.Join(", ", after.Where(r => !joints.Contains(r["JointI"]) || !joints.Contains(r["JointJ"])).Select(r => r["Frame"] + " " + r["JointI"] + "-" + r["JointJ"])));
            Check(after.Select(r => r["Frame"]).Distinct().Count() == after.Count, "no two frames share a name");
            var added = after.Single(r => !before.Exists(b => b["Frame"] == r["Frame"]));
            Check(Rows(back, "FRAME SECTION ASSIGNMENTS").Exists(r => r["Frame"] == added["Frame"]), "the new frame has its section");
            Check(before.All(b => after.Exists(a => a["Frame"] == b["Frame"] && a["JointI"] == b["JointI"] && a["GUID"] == b["GUID"])), "the file's frames are as they were");
        });

        yield return ("SAP2000 .sdb with no .$2k: its database tables are written as its .s2k, and that goes round with nothing lost", () =>
        {
            var tables = CsiTableText.Parse(sap).Where(t => t.Key != "PROGRAM CONTROL").Select(t =>
            {
                var fields = t.Value.SelectMany(r => r.Keys).Distinct().ToList();
                var title = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t.Key.ToLowerInvariant());
                return (title, new CsiProMax.Assistant.Etabs.TableData(fields, t.Value.Select(r => fields.Select(f => r.GetValueOrDefault(f) ?? "").ToArray()).ToList()));
            }).ToList();
            var text = CsiProMax.Assistant.Sap2000.SapTablesText.Write(new("C:/real/Tower.sdb", "26.3.0", "KN", "m", "C", false), tables);
            Check(Rows(text, "PROGRAM CONTROL").Single()["CurrUnits"] == "KN, m, C", "the units the tables were read in");
            var lost = Differences(sap, text).Where(d => !d.StartsWith("PROGRAM CONTROL")).ToList();
            Check(lost.Count == 0, "the tables as SAP2000 gave them: " + string.Join(" | ", lost.Take(10)));
            lost = Differences(text, S2kWriter.Write(S2kReader.Read(text, "Tower").Model).Text);
            Check(lost.Count == 0, "round trip: " + string.Join(" | ", lost.Take(10)));
        });

        yield return ("SAP2000 file: a large model (tens of thousands of rows) goes round in seconds, and a change in it stays small", () =>
        {
            var big = Templates.ConcreteFrame("Big", Enumerable.Repeat(6.0, 15).ToArray(), Enumerable.Repeat(5.0, 15).ToArray(), 20, 3.2);
            big.Target = "sap2000";
            var text = AsSap2000Writes(S2kWriter.WriteOwn(big).Text);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var m = S2kReader.Read(text, "Big").Model;
            var back = S2kWriter.Write(m).Text;
            var took = clock.Elapsed.TotalSeconds;
            var lost = Differences(text, back);
            Check(lost.Count == 0, string.Join(" | ", lost.Take(10)));
            Check(took < 60, $"took {took:0.0} s");
            m.LineAssigns.RemoveAt(0);
            lost = Differences(text, S2kWriter.Write(m).Text);
            Check(lost.Count > 0 && lost.All(d => d.StartsWith("CONNECTIVITY - FRAME") || d.StartsWith("FRAME SECTION ASSIGNMENTS") || d.StartsWith("GROUPS 2")), "one frame less, nothing else: " + string.Join(" | ", lost.Where(d => !d.StartsWith("CONNECTIVITY - FRAME") && !d.StartsWith("FRAME SECTION ASSIGNMENTS") && !d.StartsWith("GROUPS 2")).Take(10)));
            Console.WriteLine($"      ({Rows(text, "CONNECTIVITY - FRAME").Count:N0} frames, {text.Length / 1024:N0} KB, read and written in {took:0.0} s)");
        });

        yield return ("SAP2000 file: a kept table's changed row keeps the file's joint names, though the writer uses the same names for other joints", () =>
        {
            // The file's joints are numbered as CSI ProMax's writer numbers others: joint n is "n+1" (the last is "1").
            var count = Rows(sap, "JOINT COORDINATES").Count;
            var shifted = Regex.Replace(sap, @"=J(\d+)\b", m => "=" + (int.Parse(m.Groups[1].Value) % count + 1));
            shifted = shifted.Replace("END TABLE DATA", "TABLE:  \"CONNECTIVITY - CABLE\"\r\n   Cable=C1   JointI=3   JointJ=4   IsCurved=No\r\n\r\nEND TABLE DATA");
            var m = S2kReader.Read(shifted, "Cable").Model;
            var kept = m.Kept!.First(k => k.Key.EndsWith("CONNECTIVITY - CABLE", StringComparison.OrdinalIgnoreCase)).Value;
            kept[0]["IsCurved"] = "Yes";
            kept.Add(new Dictionary<string, string> { ["Cable"] = "C2", ["JointI"] = "5", ["JointJ"] = "6", ["IsCurved"] = "No" });
            var back = S2kWriter.Write(m).Text;
            var cables = Rows(back, "CONNECTIVITY - CABLE");
            Check(cables.Count == 2 && cables[1]["JointI"] == "5" && cables[1]["JointJ"] == "6", "the new cable on the joints it names: " + string.Join(" | ", cables.Select(c => string.Join(" ", c.Select(kv => kv.Key + "=" + kv.Value)))));
            var cable = cables[0];
            Check(cable["JointI"] == "3" && cable["JointJ"] == "4" && cable["IsCurved"] == "Yes", "the cable as edited, on the file's joints: " + string.Join(" ", cable.Select(kv => kv.Key + "=" + kv.Value)));
            var lost = Differences(shifted, back);
            Check(lost.Count == 1 && lost[0] == "CONNECTIVITY - CABLE: 2 rows, not 1", "only the cable table: " + string.Join(" | ", lost.Take(10)));
        });

        yield return ("SAP2000 file: a joint load lands on the file's joint where its place rounds the other way (D19011, 19.524395000000002)", () =>
        {
            // SAP2000 keeps 19.524395000000002; the Engine writes 19.524395, which rounds to 19.52439 where the file's rounds
            // to 19.5244. The load must still name the file's joint, never a new joint SAP2000 does not have
            // (set_lateral_load on D19011, every-command test 2026-12-06).
            var odd = Regex.Replace(sap, @"(?<=\s(Y|GlobalY)=)5(?=\s)", "19.524395000000002");
            var m = S2kReader.Read(odd, "Odd").Model;
            var p = m.Points.First(q => Math.Abs(q.Y - 19.524395000000002) < 1e-9);
            var story = m.Stories[^1].Name;
            m.LoadPatterns.Add(new LoadPattern { Name = "CPM-EQ", Type = "Quake" });
            m.PointLoads.Add(new PointLoad { Object = p.Name, Story = story, Tokens = ["TYPE", "\"FORCE\"", "LC", "\"CPM-EQ\"", "FX", "10"] });
            var back = S2kWriter.Write(m).Text;
            var joints = Rows(back, "JOINT COORDINATES");
            Check(joints.Count == Rows(odd, "JOINT COORDINATES").Count, $"no joint added: {joints.Count} vs {Rows(odd, "JOINT COORDINATES").Count}");
            var load = Rows(back, "JOINT LOADS - FORCE").Single(r => r["LoadPat"] == "CPM-EQ");
            var at = joints.Find(r => r["Joint"] == load["Joint"]) ?? throw new Exception($"the load is on joint {load["Joint"]}, which the file does not have");
            Check(at["Y"] == "19.524395000000002", "the file's joint keeps its own place: " + at["Y"]);
        });

        yield return ("SAP2000 file: a model with no file behind it is written as before", () =>
        {
            var m = Templates.ConcreteFrame("Plain", [6], [5], 2, 3);
            m.Target = "sap2000";
            Check(m.Source is null && S2kWriter.Write(m).Text == S2kWriter.WriteOwn(m).Text, "no source, the writer's own tables");
        });
    }
}
