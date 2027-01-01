using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Edit > Add/Edit Design Strips, Slab Panels, Support Lines and Tendons, Trim and Extend, and the Tendon Vertical Profile (Ahmed 2026-12-31).
/// The strips are checked against ETABS 23.2's own (ULT4-rebar-strips.e2k: CSA1, MSA1, CSA2).
/// </summary>
static class SlabLayoutTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static JsonObject Do(ICsiLink link, string tool, string args) => HandModel.Handle(link, JsonDocument.Parse($$"""{"tool":"{{tool}}","args":{{args}}}""").RootElement);
    internal static JsonNode Ok(ICsiLink link, string tool, string args) { var a = Do(link, tool, args); Check(a["ok"]!.GetValue<bool>(), $"{tool} {args}: {a["error"]}"); return a["result"] ?? a; }
    static string No(ICsiLink link, string tool, string args) { var a = Do(link, tool, args); Check(!a["ok"]!.GetValue<bool>(), $"{tool} {args} should be refused"); return a["error"]!.GetValue<string>(); }
    static string Num(double v) => Math.Round(v, 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
    static string Plan(IEnumerable<double[]> p) => string.Join(" ", p.Select(x => $"{Num(x[0])},{Num(x[1])}"));

    /// <summary>Bays of 6, 6 and 8 m by 6 m, columns, beams and a 0.2 m slab, with a tendon section and prestress patterns.</summary>
    static OfflineEtabs Slab()
    {
        HandModel.Reset();
        var e = new OfflineEtabs(Templates.ConcreteFrame("Layout", [6, 6, 8], [6], 1, 3));
        Ok(e, "define_material_data", """{"name":"Strand","type":"Tendon","values":{"E":196500000,"FY":1675000,"FU":1862000}}""");
        Ok(e, "define_tendon_section", """{"name":"T15","material":"Strand","strand_area":0.00015}""");
        return e;
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("slab layout: design strips along the grid lines are ETABS's own, names, widths and ends (ULT4)", () =>
        {
            var e = Slab();
            Ok(e, "lay_out_slab", """{"what":"strips","story":"Story1","direction":"X","layer":"A","middle":true}""");
            var s = SlabDefs.Strips(e.Model);
            var said = string.Join("; ", s.Select(x => $"{x.Name} {x.DesignType} {Plan(x.Plan)} {Num(x.WidthLeft)}/{Num(x.WidthRight)}"));
            Check(said == "CSA1 Column 0,0 20,0 1.5/1.5; MSA1 Middle 0,3 20,3 1.5/1.5; CSA2 Column 0,6 20,6 1.5/1.5", said);
            Ok(e, "lay_out_slab", """{"what":"strips","story":"Story1","direction":"Y","layer":"B"}""");
            said = string.Join("; ", SlabDefs.Strips(e.Model).Where(x => x.Layer == "B").Select(x => $"{x.Name} {Num(x.Plan[0][0])} {Num(x.WidthLeft)}/{Num(x.WidthRight)}"));
            Check(said == "CSB1 0 3/3; CSB2 6 3/3; CSB3 12 3/4; CSB4 20 4/4", "unequal spans, each side by its own: " + said);
            Check(No(e, "lay_out_slab", """{"what":"strips","story":"Base","direction":"X"}""").Contains("floor's story"), "the base has no strips");
        });

        yield return ("slab layout: strips of a fixed width, the middle ones filling between, and strip widths given or by the neighbours", () =>
        {
            var e = Slab();
            Ok(e, "lay_out_slab", """{"what":"strips","story":"Story1","direction":"X","layer":"A","middle":true,"width":2}""");
            Check(string.Join(" ", SlabDefs.Strips(e.Model).Select(x => $"{x.Name}:{Num(x.WidthLeft + x.WidthRight)}")) == "CSA1:2 MSA1:2 CSA2:2", "2 m each, the middle one too, as ETABS's E2");
            Ok(e, "lay_out_slab", """{"what":"strip_widths","strips":["CSA1"],"widths":[0.5,0.6,0.7,0.8]}""");
            var one = SlabDefs.Strips(e.Model).First(x => x.Name == "CSA1");
            Check((one.WidthLeft, one.WidthRight, one.AtEndLeft, one.AtEndRight) == (0.5, 0.6, 0.7, 0.8), "the four widths");
            Ok(e, "lay_out_slab", """{"what":"strip_widths","strips":["CSA1","MSA1"]}""");
            Check(SlabDefs.Strips(e.Model).Where(x => x.Name != "CSA2").All(x => Num(x.WidthLeft) == "1.5" && Num(x.AtEndRight) == "1.5"), "Auto is half way to the strip beside it");
        });

        yield return ("slab layout: support lines along the grid lines both ways, panels and strips from them, none made twice", () =>
        {
            var e = Slab();
            Ok(e, "lay_out_slab", """{"what":"support_lines","story":"Story1","direction":"X","layer":"A"}""");
            Ok(e, "lay_out_slab", """{"what":"support_lines","story":"Story1","direction":"Y","layer":"B"}""");
            var lines = PanelObjects.All(e.Model, PanelObjects.Of("support_line"));
            Check(lines.Count == 6 && lines.Count(l => l.Layer == "B") == 4, $"{lines.Count} support lines");
            Check(No(e, "lay_out_slab", """{"what":"support_lines","story":"Story1","direction":"X","layer":"A"}""").Contains("already"), "not twice");
            var names = string.Join(",", lines.Select(l => $"\"{l.Name}\""));
            Ok(e, "lay_out_slab", $$"""{"what":"panels","support_lines":[{{names}}]}""");
            var panels = PanelObjects.All(e.Model, PanelObjects.Of("slab_panel"));
            Check(string.Join("; ", panels.Select(p => Plan(p.Points))) == "0,0 6,0 6,6 0,6; 6,0 12,0 12,6 6,6; 12,0 20,0 20,6 12,6", "one panel a bay: " + string.Join("; ", panels.Select(p => Plan(p.Points))));
            Check(No(e, "lay_out_slab", """{"what":"panels","story":"Story1"}""").Contains("already"), "the grid gives the same panels");
            Ok(e, "lay_out_slab", $$"""{"what":"strips","support_lines":[{{string.Join(",", lines.Where(l => l.Layer == "B").Select(l => $"\"{l.Name}\""))}}]}""");
            Check(SlabDefs.Strips(e.Model) is { Count: 4 } s && s.All(x => x.Layer == "B"), "strips on the lines' own layer");
        });

        yield return ("slab layout: tendons banded and distributed along strips, high over the columns and low between, and a profile reset, copied and pasted", () =>
        {
            var e = Slab();
            Ok(e, "lay_out_slab", """{"what":"strips","story":"Story1","direction":"X","layer":"A","middle":true}""");
            Ok(e, "lay_out_slab", """{"what":"tendons","strips":["MSA1"],"number":3,"band":0.6,"top":0.03,"bottom":0.04,"section":"T15","strands":4}""");
            var t = SlabDefs.Tendons(e.Model);
            Check(string.Join(" ", t.Select(x => Num(x.Plan[0][1]))) == "2.8 3 3.2", "banded: " + string.Join(" ", t.Select(x => Num(x.Plan[0][1]))));
            Check(string.Join(" ", t[1].Spans.Select(s => $"{Num(s.Length)}:{Num(t[1].Datum - s.ZL)},{Num(t[1].Datum - s.ZC)},{Num(t[1].Datum - s.ZR)}")) is var said && said == "6:0.1,0.16,0.03 6:0.03,0.16,0.03 8:0.03,0.16,0.1", "the profile: " + said);
            Ok(e, "lay_out_slab", """{"what":"tendons","strips":["CSA1"],"number":3,"top":0.03,"bottom":0.04,"section":"T15","strands":2,"profile":"Parabola"}""");
            Check(string.Join(" ", SlabDefs.Tendons(e.Model).Skip(3).Select(x => Num(x.Plan[0][1]))) is var edge && edge == "0.25 0.75 1.25", "distributed over the part of the edge strip that has a slab: " + edge);
            Ok(e, "draw_tendon", """{"name":"T9","story":"Story1","points":[[0,5],[10,5]],"section":"T15","spans":[{"type":"Linear","depth_left":0.05,"depth_right":0.15,"a":0.2,"b":0.3}]}""");
            var nine = SlabDefs.Tendons(e.Model).First(x => x.Name == "T9");
            Check(nine.Spans[0].Type == "Linear" && Num(nine.Datum - nine.ZAt(1)) == "0.05" && Num(nine.Datum - nine.ZAt(4.5)) == "0.1" && Num(nine.Datum - nine.ZAt(8)) == "0.15", "a linear span: level, straight, level");
            Ok(e, "lay_out_slab", """{"what":"paste_profile","tendons":["T9"],"from":"2"}""");
            Check(string.Join(" ", SlabDefs.Tendons(e.Model).First(x => x.Name == "T9").Spans.Select(s => Num(s.Length))) == "3 3 4", "pasted in proportion");
            Ok(e, "lay_out_slab", """{"what":"reset_profile","tendons":["2"],"top":0.05,"bottom":0.05}""");
            Check(Num(SlabDefs.Tendons(e.Model).First(x => x.Name == "2") is var two ? two.Datum - two.Spans[1].ZL : 0) == "0.05", "reset");
            Check(Ok(e, "lay_out_slab", """{"what":"default_spans","tendons":["2"],"top":0.05,"bottom":0.05}""")["spans"]!.AsArray().Count == 3, "the form's Reset asks for the spans");
        });

        yield return ("slab layout: ETABS's Quick Tendon Layout along strips: five tendons a band, two strands, jacked at the end (its save QT1-banded, 2026-12-31)", () =>
        {
            void Laid(IReadOnlyList<SlabDefs.Tendon> t, double line, double mm, double force)
            {
                Check(t.Count == 5 && string.Join(" ", t.Select(x => Num((x.Plan[0][1] - line) * mm))) is "0 304.8 609.6 -304.8 -609.6", "places: " + string.Join(" ", t.Select(x => Num((x.Plan[0][1] - line) * mm))));
                foreach (var x in t)
                    Check(x.Strands == 2 && !x.Bonded && x.Jack is { End: "J" } j && Num(j.Stress * force) == "1488" && x.Loss is { Method: "Fixed" } l && Num(l.Stressing * force) == "186" && Num(l.LongTerm * force) == "93"
                        && x.Spans.Count == 1 && x.Spans[0].Type == "Linear" && Num(x.Spans[0].A) == "0.1" && Num((x.Datum - x.Spans[0].ZL) * mm) == "100" && Num((x.Datum - x.Spans[0].ZR) * mm) == "100", $"{x.Name}: {x.Strands} strands, {x.Jack}, {x.Loss}, {string.Join(" ", x.Spans)}");
            }
            const string Asked = "\"what\":\"tendons\",\"quick\":\"Banded\",\"band\":1.524,\"section\":\"T1\",\"profile\":\"Parabola\",\"max_precompression\":1900,\"min_precompression\":860,\"max_balance\":0.8,\"min_balance\":0.6";
            var e = Slab();
            Ok(e, "define_tendon_section", """{"name":"T1","material":"Strand","strand_area":0.00009870948}""");
            Ok(e, "lay_out_slab", """{"what":"strips","story":"Story1","direction":"X","layer":"A","width":3,"middle":true}""");
            Ok(e, "lay_out_slab", "{" + Asked + ",\"strips\":[\"MSA1\"]}");
            Laid(SlabDefs.Tendons(e.Model), 3, 1000, 0.001);
            // over a column strip that crosses, the tendon is high, with the picked profile between two of them
            Ok(e, "lay_out_slab", """{"what":"strips","story":"Story1","direction":"Y","layer":"B"}""");
            Ok(e, "lay_out_slab", "{" + Asked + ",\"strips\":[\"MSA1\"]}");
            var over = SlabDefs.Tendons(e.Model)[5];
            Check(string.Join(" ", over.Spans.Select(s => $"{s.Type} {Num(s.Length)}")) == "Parabola 6 Parabola 6 Parabola 8" && string.Join(" ", over.Spans.SelectMany(s => new[] { s.ZL, s.ZC, s.ZR }).Select(z => Num((over.Datum - z) * 1000))) == "100 160 25 25 175 25 25 160 100", string.Join(" ", over.Spans));
            Check(No(e, "lay_out_slab", "{" + Asked.Replace("860", "2000") + ",\"strips\":[\"CSA2\"]}").Contains("minimum"), "a minimum over its maximum");
            // ETABS's own model, its tendons taken off and laid again (CPM_QUICK_TENDONS = QT1-banded.e2k)
            if (Environment.GetEnvironmentVariable("CPM_QUICK_TENDONS") is not { Length: > 0 } own) return;
            var m = CsiProMax.E2k.E2kReader.Read(string.Join("\n", File.ReadLines(own).Where(l => !l.TrimStart().StartsWith("TENDON ") && !System.Text.RegularExpressions.Regex.IsMatch(l, "^\\s*TENDON(HL|VP|ASSIGN|LOAD) "))));
            HandModel.Reset(); e = new OfflineEtabs(m);
            Check(SlabDefs.Tendons(e.Model).Count == 0, "taken off");
            Ok(e, "lay_out_slab", "{" + Asked.Replace("1.524", "1524").Replace("1900", "1.9").Replace("860", "0.86").Replace("T1", "Tendon1") + ",\"strips\":[\"CSA1\",\"MSA1\",\"CSA2\"]}");
            var all = SlabDefs.Tendons(e.Model);
            for (var k = 0; k < 3; k++) Laid([.. all.Skip(5 * k).Take(5)], 3000 * k, 1, 1);
        });

        yield return ("slab layout: quick tendons along support lines, distributed ones and a tendon in beams, and a strip's widths segment by segment, by the rules of ETABS's saves (LAYOUT, 2026-12-31)", () =>
        {
            const string Asked = "\"what\":\"tendons\",\"section\":\"T1\",\"max_precompression\":1900,\"min_precompression\":862,\"max_balance\":0.8,\"min_balance\":0.6";
            var e = Slab();
            Ok(e, "define_tendon_section", """{"name":"T1","material":"Strand","strand_area":0.00009870948}""");
            var beams = string.Join(",", Physical.Frames(e.Model).Where(f => f.Kind == LineKind.Beam && Math.Abs(f.I.Y - f.J.Y) < 1e-9).Select(f => $"\"{f.Label}@{f.Story}\""));
            Ok(e, "lay_out_slab", $$"""{"what":"tendons","quick":"Beams","beams":[{{beams}}]}""");
            var t = SlabDefs.Tendons(e.Model);
            Check(t.Count == 2 && t.All(x => x.Plan.Count == 4 && x.Layer == "Other" && x.Strands == 1 && x.Section == "Tendon1" && x.Spans is [{ Type: "Linear", A: 0, B: 0 }]), "one tendon a run of beams: " + string.Join("; ", t.Select(x => $"{Plan(x.Plan)} {x.Layer} {x.Section} {string.Join(" ", x.Spans)}")));
            Ok(e, "lay_out_slab", """{"what":"support_lines","story":"Story1","direction":"X","layer":"A"}""");
            Ok(e, "lay_out_slab", """{"what":"support_lines","story":"Story1","direction":"Y","layer":"B"}""");
            Ok(e, "lay_out_slab", """{"what":"strips","support_lines":["1","2","3","4","5","6"]}""");
            var strips = SlabDefs.Strips(e.Model);
            Check(string.Join(" ", strips.Select(s => s.Name)) == "CSA1 CSA2 CSB1 CSB2 CSB3 CSB4", string.Join(" ", strips.Select(s => s.Name)));
            string Widths(string n) => string.Join(" ", SlabDefs.Strips(e.Model).First(s => s.Name == n).Parts().Select(w => $"{Num(w.Left)}/{Num(w.Right)}-{Num(w.EndLeft)}/{Num(w.EndRight)}"));
            Check(Widths("CSA1") == "3/3-3/3 3/3-3/3.5 3/3.5-3/4", "the outer side by the line's own spans: " + Widths("CSA1"));
            Ok(e, "lay_out_slab", """{"what":"strip_widths","strips":["CSA1"],"segment":2,"widths":[1,1.1,1.2,1.3]}""");
            Check(Widths("CSA1") == "3/3-3/3 1/1.1-1.2/1.3 3/3.5-3/4", "one segment: " + Widths("CSA1"));
            Ok(e, "define_strip", """{"name":"CSA1","story":"Story1","points":[[0,0],[6,0],[12,0],[20,0]],"width_left":3,"width_right":3,"end_width_left":3,"end_width_right":4,"ignore_pt":true}""");
            Check(Widths("CSA1") == "3/3-3/3 1/1.1-1.2/1.3 3/3.5-3/4", "kept with another setting: " + Widths("CSA1"));
            Check(No(e, "lay_out_slab", """{"what":"strip_widths","strips":["CSA1"],"segment":4,"widths":[1,1,1,1]}""").Contains("3 segments"), "no fourth segment");
            Ok(e, "lay_out_slab", "{" + Asked + ",\"quick\":\"Distributed\",\"spacing\":0.9144,\"strips\":[\"CSB3\"]}");
            t = [.. SlabDefs.Tendons(e.Model).Skip(2)];
            Check(t.Count == 10 && t.All(x => x.Layer == "B" && x.Strands == 1 && x.Spans is [{ Type: "Parabola" }]) && string.Join(" ", t.Take(5).Select(x => Num(x.Plan[0][0]))) == "12 11.3333 10.6667 10 9.3333", $"{t.Count}: " + string.Join(" ", t.Select(x => Num(x.Plan[0][0]))));
            Ok(e, "lay_out_slab", "{" + Asked + ",\"quick\":\"Banded\",\"band\":1.5,\"support_lines\":[\"1\",\"2\",\"3\",\"4\",\"5\",\"6\"]}");
            t = [.. SlabDefs.Tendons(e.Model).Skip(12)];
            Check(t.Count == 30 && t.Take(10).All(x => x.Layer == "A" && x.Spans.Count == 3) && SlabDefs.SupportTypes(e.Model, t[0].Name, "Story1") is { Count: 4 } s0 && s0.All(x => x == "ColumnStripSpine"), $"{t.Count} tendons along six lines");
            Check(No(e, "lay_out_slab", "{" + Asked + ",\"quick\":\"Banded\",\"band\":1.5,\"beams\":[" + beams + "]}").Contains("strips or support lines"), "a band has no place in a beam");
        });

        // CPM_ETABS_LAYOUT = the unpacked saves of LAYOUT (pc-captures/one-check/results): LAY0, and what ETABS 23.2 made of it with each form.
        if (Environment.GetEnvironmentVariable("CPM_ETABS_LAYOUT") is { Length: > 0 } saves)
        {
            const string Quick = "\"what\":\"tendons\",\"section\":\"Tendon1\",\"max_precompression\":1.9,\"min_precompression\":0.862,\"max_balance\":0.8,\"min_balance\":0.6", All = ",\"strips\":[\"CSA1\",\"MSA1\",\"CSA2\",\"CSA3\",\"MSA2\",\"CSA4\",\"MSA3\",\"CSA5\",\"MSA4\",\"CSA6\",\"MSA5\",\"CSA7\",\"MSA6\",\"CSA8\"]}";
            foreach (var (from, to, ask) in new[]
            {
                ("LAY0", "E1", """{"what":"strips","story":"L2","direction":"Y","layer":"A","middle":true}"""), ("LAY0", "E2", """{"what":"strips","story":"L2","direction":"Y","layer":"A","middle":true,"width":3000}"""),
                ("LAY0", "E3", """{"what":"strips","story":"L2","direction":"Y","layer":"A"}"""), ("C2", "E4", """{"what":"strips","support_lines":[@LINES]}"""), ("E1", "E5", """{"what":"strip_widths","strips":["MSA3"],"segment":1,"widths":[1100,1200,1300,1400]}"""),
                ("LAY0", "C1", """{"what":"support_lines","story":"L2","direction":"X","layer":"A"}"""), ("C1", "C2", """{"what":"support_lines","story":"L2","direction":"Y","layer":"B"}"""),
                ("LAY0", "D1", """{"what":"panels","story":"L2"}"""), ("C2", "D2", """{"what":"panels","support_lines":[@LINES]}"""),
                ("E1", "B1", "{" + Quick + ",\"quick\":\"Banded\",\"band\":1524" + All), ("E1", "B1-distributed", "{" + Quick + ",\"quick\":\"Distributed\",\"spacing\":914.4" + All),
                ("C2", "B2", "{" + Quick + ",\"quick\":\"Banded\",\"band\":1524,\"support_lines\":[@LINES]}"), ("LAY0", "B3", """{"what":"tendons","quick":"Beams","beams":[@BEAMS]}"""),
            })
                yield return ($"slab layout: {to} laid out by the Engine and saved is ETABS 23.2's own (CPM_ETABS_LAYOUT)", () =>
                {
                    static List<string> Lines(StructuralModel m)
                    {
                        var at = m.Points.ToDictionary(x => x.Name, x => $"({x.X:0.#},{x.Y:0.#})");
                        return [.. CsiProMax.E2k.E2kWriter.Write(m, null, []).Split('\n').Select(CsiProMax.E2k.E2kText.Tokenize).Where(w => w.Count > 2 && w[0] is "STRIP" or "SUPPORTLINE" or "SLABPANEL" or "TENDON" or "TENDONHL" or "TENDONSP" or "TENDONVP" or "TENDONASSIGN" or "TENDONLOAD").Select(w =>
                        {
                            var said = w.TakeWhile(x => x != "DATUMOFFSET").Select((x, i) => i > 1 && x[0] == '"' && w[0] is not ("TENDONASSIGN" or "TENDONLOAD") && at.TryGetValue(x.Trim('"'), out var q) ? q : CsiProMax.E2k.E2kText.TryNumber(x, out var v) ? v.ToString("G5", System.Globalization.CultureInfo.InvariantCulture) : x).ToList();
                            // ETABS numbers the lines of each direction from 1 again, the Engine gives each its own number; a tendon's least radius is given it with the save; a panel's corners may start at another one.
                            if (w[0] == "SUPPORTLINE") said[1] = "";
                            if (w[0] == "SLABPANEL") said = [.. said.Take(3), .. said.Skip(3).Order(StringComparer.Ordinal)];
                            return string.Join(" ", said);
                        })];
                    }
                    string Path(string n) => System.IO.Path.Combine(saves, n + ".EDB");
                    HandModel.Reset(); var e = new OfflineEtabs(EdbSave.Open(Path(from)));
                    static string Names(IEnumerable<string> n) => string.Join(",", n.Select(x => $"\"{x}\""));
                    Ok(e, "lay_out_slab", ask.Replace("@LINES", Names(PanelObjects.All(e.Model, PanelObjects.Of("support_line")).Select(l => l.Name)))
                        .Replace("@BEAMS", Names(Physical.Frames(e.Model).Where(f => f.Kind == LineKind.Beam).OrderBy(f => (f.Label == "B19", f.Story)).Select(f => f.Label + "@" + f.Story))));
                    var theirs = Lines(EdbSave.Open(Path(to)));
                    void Same(List<string> ours, string what) => Check(!theirs.Except(ours).Concat(ours.Except(theirs)).Any() && ours.Count == theirs.Count,
                        $"{what}: {ours.Count} lines, ETABS {theirs.Count}; ETABS " + string.Join(" | ", theirs.Except(ours).Take(4)) + "; the Engine " + string.Join(" | ", ours.Except(theirs).Take(4)));
                    Same(Lines(e.Model), "laid out");
                    var file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cpm-lay-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
                    try
                    {
                        var r = EdbSave.Save(Path(from), e.Model, file);
                        Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join("; ", r.Refused));
                        Same(Lines(EdbSave.Open(file)), "saved");
                    }
                    finally { File.Delete(file); }
                });
        }

        yield return ("trim and extend: only the end picked goes, to the nearest of several beams and floor edges; strips and tendons at both ends", () =>
        {
            var e = new OfflineEtabs(); HandModel.Reset();
            Ok(e, "define_stories", """{"stories":[{"name":"L1","height":3}]}""");
            Ok(e, "define_material", """{"name":"C","fc":40000,"elastic_modulus":35000000}""");
            Ok(e, "define_frame_section", """{"name":"B","kind":"beam","depth":0.6,"width":0.3,"material":"C"}""");
            Ok(e, "define_shell_section", """{"name":"S20","kind":"slab","thickness":0.2,"material":"C"}""");
            string Beam(string line) => Ok(e, "add_beams", $$"""{"lines":[{{line}}],"stories":["L1"],"section":"B"}""") is var r ? e.Model.LineAssigns[^1].Label + "@L1" : "";
            string b = Beam("[0,0,10,0]"), x3 = Beam("[3,-2,3,2]"), x7 = Beam("[7,-2,7,2]"), far = Beam("[12,-2,12,2]"), aside = Beam("[14,1,14,5]");
            string At(string n) => Physical.Frames(e.Model).First(f => f.Label + "@L1" == n) is var f ? $"{Num(f.I.X)},{Num(f.I.Y)} {Num(f.J.X)},{Num(f.J.Y)}" : "";
            var all = $"\"{b}\",\"{x3}\",\"{x7}\",\"{far}\",\"{aside}\"";
            Ok(e, "align_joints", $$"""{"mode":"trim","objects":[{{all}}],"ends":[[10,0,3]]}""");
            Check(At(b) == "0,0 7,0", "the J end goes to the nearest line from it: " + At(b));
            Ok(e, "align_joints", $$"""{"mode":"trim","objects":["{{b}}","{{x3}}","{{far}}"],"ends":[[7,0,3]]}""");
            Check(At(b) == "0,0 3,0", "cut again: " + At(b));
            var r1 = Ok(e, "align_joints", $$"""{"mode":"extend","objects":["{{b}}","{{far}}","{{aside}}"],"ends":[[3,0,3]]}""");
            Check(At(b) == "0,0 12,0" && r1["frames"]!.GetValue<int>() == 1, "extended to the first line ahead: " + At(b));
            Check(No(e, "align_joints", $$"""{"mode":"extend","objects":["{{b}}","{{aside}}"],"ends":[[12,0,3]]}""").Contains("extended"), "a line that the beam passes beside is no boundary");
            Check(No(e, "align_joints", $$"""{"mode":"trim","objects":["{{b}}"],"ends":[[12,0,3]]}""").Contains("Also select"), "something to trim at");
            Ok(e, "add_slabs", """{"outlines":[[[0,10],[10,10],[10,16],[0,16]]],"stories":["L1"],"section":"S20"}""");
            var floor = e.Model.AreaAssigns[^1].Label + "@L1";
            Ok(e, "define_strip", """{"name":"S1","story":"L1","points":[[-1,13],[5,13],[12,13]],"width_left":1,"width_right":1.2}""");
            Ok(e, "align_joints", $$"""{"mode":"trim","objects":["{{floor}}"],"strips":["S1"]}""");
            var s1 = SlabDefs.Strips(e.Model).Single();
            Check(Plan(s1.Plan) == "0,13 5,13 10,13" && s1.WidthRight == 1.2, "the strip ends on the floor's edges: " + Plan(s1.Plan));
            Ok(e, "define_material_data", """{"name":"Strand","type":"Tendon","values":{"E":196500000,"FY":1675000,"FU":1862000}}"""); Ok(e, "define_tendon_section", """{"name":"T15","material":"Strand","strand_area":0.00015}""");
            Ok(e, "draw_tendon", """{"name":"T1","story":"L1","points":[[1,14],[9,14]],"section":"T15","spans":[{"length":4,"depth_left":0.1,"depth_low":0.16,"depth_right":0.04},{"length":4,"depth_left":0.04,"depth_low":0.16,"depth_right":0.1}]}""");
            Ok(e, "align_joints", $$"""{"mode":"extend","objects":["{{floor}}"],"tendons":["T1"]}""");
            var t1 = SlabDefs.Tendons(e.Model).Single();
            Check(Plan(t1.Plan) == "0,14 10,14" && string.Join(" ", t1.Spans.Select(s => Num(s.Length))) == "5 5" && Num(t1.Datum - t1.ZAt(5)) == "0.04" && Num(t1.Datum - t1.ZAt(3)) == "0.16", "the tendon grows at its ends and keeps its support and low points");
            var x5 = Beam("[4,12,4,15]"); Ok(e, "align_joints", $$"""{"mode":"trim","objects":["{{x5}}"],"tendons":["T1"]}""");
            t1 = SlabDefs.Tendons(e.Model).Single();
            Check(Plan(t1.Plan) == "4,14 10,14" && Num(t1.Datum - t1.ZAt(1)) == "0.04", "only the shorter part is cut off: " + Plan(t1.Plan));
        });

        yield return ("trim and extend: a brace whose new end would be between two levels stays and is named", () =>
        {
            HandModel.Reset(); var e = new OfflineEtabs(Templates.ConcreteFrame("Brace", [6], [6], 2, 3));
            var r = TrimExtend.Run(e.Model, [.. e.Model.LineAssigns.Where(a => a.Story == "Story1").Select(a => new ModelOps.Obj(true, a.Label, a.Story))], [[0, 0, 3]], [], [], true);
            Check(r.Frames == 0 && r.OffLevel.Count == 0, "nothing ahead of a frame's corner on its own story");
        });

        yield return ("tendon profile: the form's curve is the Core's, a point dragged stays in the slab and keeps the tendon in one piece, a support added and taken away", () =>
        {
            var spans = """[{"type":"Reverse Parabola","length":6,"depth_left":0.1,"depth_low":0.16,"depth_right":0.03,"a":0.1,"b":0.1,"c":0.5},{"type":"Parabola","length":8,"depth_left":0.03,"depth_low":0.15,"depth_right":0.1,"a":0,"b":0,"c":0.4},{"type":"Linear","length":2,"depth_left":0.1,"depth_low":0.09,"depth_right":0.08,"a":0.2,"b":0.3,"c":0.5}]""";
            var js = SapTableFormatTests.Node(HistorySpectraTests.Const("tvCalc") + $$"""

                const s = {{spans}}, sum = v => v.reduce((t, x) => t + x.length, 0), lim = {top: 0.02, low: 0.18}, joined = v => v.every((x, i) => !i || x.depth_left === v[i - 1].depth_right);
                const right = tvCalc.move(s, {i: 0, k: "right"}, 7, 0.5, lim), low = tvCalc.move(s, {i: 0, k: "low"}, 0.1, -1, lim), cut = tvCalc.split(s, 1, 3), back = tvCalc.join(cut, 1);
                console.log(JSON.stringify({z: [0, 0.3, 1.5, 3, 5.8, 6, 8, 11, 14, 14.2, 15, 15.6].map(x => tvCalc.at(s, x)), right: [right[0].length, right[1].length, right[0].depth_right, joined(right)], low: [low[0].c, low[0].depth_low], cut: [cut.length, sum(cut), joined(cut)], back: [back.length, sum(back), joined(back)], n: tvCalc.nodes(s).map(n => n.k).join(" ")}));
                """);
            if (js.Length == 0) return;
            var r = JsonDocument.Parse(js).RootElement;
            var core = JsonDocument.Parse(spans).RootElement.EnumerateArray().Select(x => new SlabDefs.TendonSpan(x.GetProperty("length").GetDouble(), x.GetProperty("a").GetDouble(), x.GetProperty("b").GetDouble(), x.GetProperty("c").GetDouble(),
                -x.GetProperty("depth_left").GetDouble(), -x.GetProperty("depth_low").GetDouble(), -x.GetProperty("depth_right").GetDouble(), "", x.GetProperty("type").GetString()!)).ToList();
            var t = new SlabDefs.Tendon("T", "S", [], [[0, 0], [16, 0]], 0, core, "", 1, false, null, null); var at = 0;
            foreach (var x in new[] { 0, 0.3, 1.5, 3, 5.8, 6, 8, 11, 14, 14.2, 15, 15.6 }) Check(Math.Abs(-t.ZAt(x) - r.GetProperty("z")[at++].GetDouble()) < 1e-9, $"at {x}: the form {r.GetProperty("z")[at - 1]}, the Core {-t.ZAt(x)}");
            Check(r.GetProperty("right").GetRawText() == "[7,7,0.18,true]", "a support dragged: " + r.GetProperty("right").GetRawText());
            Check(r.GetProperty("low").GetRawText() == "[0.1,0.02]", "a low point stops at the inflection point and the cover: " + r.GetProperty("low").GetRawText());
            Check(r.GetProperty("cut").GetRawText() == "[4,16,false]" && r.GetProperty("back").GetRawText() == "[3,16,true]", "a support added and taken away");
            Check(r.GetProperty("n").GetString() == "left low a b right low right a b right", "the points that move: " + r.GetProperty("n"));
        });
    }
}
