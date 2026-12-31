using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// File > Import > .DXF File of Floor Plan with a line on an existing beam: a second frame on the beam's line, written
/// into the .EDB and read back, against ETABS 23.2 Ultimate's own FP1 (2026-12-14; asked again by Ahmed 2026-12-23).
/// </summary>
static class EdbSecondFrameTests
{
    /// <summary>One bay with a beam B1 that has a second frame on its line, as the reader takes FP1's text.</summary>
    static string TwoFrames()
    {
        var m = Templates.ConcreteFrame("Two frames", [6, 6], [5], 1, 3);
        var b1 = m.LineAssigns.First(a => a.Label == "B1");
        b1.Extra = [["LENGTHOFFI", "0.2", "RIGIDZONE", "0.5", "RELEASE", "\"M3I M3J\"", "MAXSTASPC", "0.5"]];
        b1.Seconds = [new SecondFrame { Section = b1.Section, Extra = [["LENGTHOFFI", "0.2", "RIGIDZONE", "0.5", "RELEASE", "\"M3I M3J\"", "MAXSTASPC", "0.5"]] }];
        return E2kWriter.Write(m);
    }

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    const string Base = "/mnt/project-files/pc-captures/tonight/verify/demcbl/VD02-spandrel.EDB";
    const string Saved = "/mnt/project-files/pc-captures/tonight/results/FP1/FP1.EDB";

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("second frame: its longest station spacing and end offsets turn into the new units with the first frame's", () =>
        {
            var m = E2kReader.Read(TwoFrames());
            Check(m.LineAssigns.Single(a => a.Label == "B1") is { Seconds.Count: 1 }, "the second frame is read");
            var mm = ModelUnits.Convert(m, new CsiProMax.Model.Units { Force = m.Units.Force, Length = "MM", Temperature = m.Units.Temperature });
            var b1 = mm.LineAssigns.Single(a => a.Label == "B1");
            foreach (var x in new[] { b1.Extra, b1.Seconds!.Single().Extra })
                Check(PropertyDefs.Value(x, "MAXSTASPC") == "500" && PropertyDefs.Value(x, "LENGTHOFFI") == "200", "in mm: " + string.Join(" ", x.SelectMany(l => l)));
        });
        yield return ("second frame: cutting its beam keeps its releases and offsets at the beam's own ends, reversing turns them, and joining refuses it by name", () =>
        {
            var m = E2kReader.Read(TwoFrames());
            var b1 = m.LineAssigns.Single(a => a.Label == "B1").Story;
            string Ends(string label) => m.LineAssigns.Single(a => a.Label == label) is { Seconds: [var s] } ? $"{PropertyDefs.Value(s.Extra, "RELEASE")} {PropertyDefs.Value(s.Extra, "LENGTHOFFI")}" : "none";
            ModelOps.Reverse(m, new ModelOps.Obj(true, "B1", b1));
            Check(PropertyDefs.Value(m.LineAssigns.Single(a => a.Label == "B1").Seconds![0].Extra, "LENGTHOFFJ") == "0.2", "the second frame's offset is at its other end");
            ModelOps.Reverse(m, new ModelOps.Obj(true, "B1", b1));
            var parts = ModelOps.Divide(m, new ModelOps.Obj(true, "B1", b1), 2);
            Check(Ends(parts[0].Label) == "M3I 0.2" && Ends(parts[1].Label) == "M3J ", $"{Ends(parts[0].Label)} and {Ends(parts[1].Label)}");
            var why = "";
            try { ModelOps.Join(m, parts); } catch (ArgumentException ex) { why = ex.Message; }
            Check(why.Contains("second frame"), "joined: " + why);
        });
        yield return ("second frame: the SAP2000 and SAFE text files say which frame did not go across", () =>
        {
            var m = E2kReader.Read(TwoFrames());
            Check(CsiProMax.S2k.S2kWriter.Write(m, "two.s2k").Notes.Any(n => n.Contains("B1") && n.Contains("second frame")), "the .s2k says nothing");
            Check(CsiProMax.F2k.F2kWriter.Write(m).Notes.Any(n => n.Contains("B1") && n.Contains("second frame")), "the .f2k says nothing");
        });
        yield return ("second frame: ETABS's FP1 is read with both frames on B1 (needs the capture)", () =>
        {
            if (!File.Exists(Saved)) return;
            var b1 = EdbSave.Open(Saved).LineAssigns.Single(a => a.Label == "B1" && a.Story == "Story2");
            Check(b1.Section == "BM300x500" && b1.Seconds is [{ Section: "A-LatBm" } s] && PropertyDefs.Value(s.Extra, "CARDINALPT") == "8", $"{b1.Section}, {b1.Seconds?.Count} more");
        });
        yield return ("auto select list: every frame of ETABS 20.2's default steel model takes its list, as 23.2's own .$et names it, and a beam is given one and a plain size again (needs the capture)", () =>
        {
            const string pair = "/mnt/project-files/edb-older-versions/older-pairs/etabs20.2-Default-saved-23.2";
            if (!File.Exists(pair + ".EDB")) return;
            static Dictionary<string, string?> Sections(StructuralModel m) => m.LineAssigns.ToDictionary(a => a.Label + "@" + a.Story, a => a.Section);
            var model = EdbSave.Open(pair + ".EDB");
            var (ours, theirs) = (Sections(model), Sections(E2kReader.Read(File.ReadAllText(pair + ".$et"))));
            var off = theirs.Where(t => ours.GetValueOrDefault(t.Key) != t.Value).Select(t => $"{t.Key} {ours.GetValueOrDefault(t.Key)} not {t.Value}").ToList();
            Check(theirs.Count == 232 && off.Count == 0, $"{theirs.Count} frames, {off.Count} off: " + string.Join("; ", off.Take(5)));
            var output = Path.Combine(Path.GetTempPath(), "cpm-auto-select.EDB");
            var beam = model.LineAssigns.First(a => a.Section == "A-LatBm");
            beam.Section = "W18X46";
            var r = EdbSave.Save(pair + ".EDB", model, output);
            Check(r.Written, "a plain size: " + string.Join(" | ", r.Refused));
            var back = EdbSave.Open(output).LineAssigns.First(a => a.Label == beam.Label && a.Story == beam.Story);
            Check(back.Section == "W18X46", "read back " + back.Section);
            File.Delete(output);
        });
        const string w32 = "/mnt/project-files/pc-captures/tonight/results/NP1223/W32/W32.EDB", small = "/tmp/models/etabs-small-00-base.EDB";
        if (File.Exists(w32) && File.Exists(small))
            yield return ("dxf import of a 3D model: lines on a column and a beam and a new brace, given twice, are as ETABS's own import (W32; needs the capture)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-dxf-3d.EDB");
                var link = new OfflineEtabs(EdbSave.Open(small));
                var k = link.Model.Elevation(1) / 3;
                double[] L(params double[] v) => [.. v.Select(x => x * k)];
                EtabsObjectTools.All.First(t => t.Name == "add_dxf_model").Invoke(JsonSerializer.SerializeToElement(new { kind = "3d", frames = new[] { L(0, 0, 0, 0, 0, 3), L(6, 0, 6, 0, 0, 6), L(0, 0, 0, 6, 0, 3), L(0, 0, 0, 6, 0, 3) },
                    areas = Array.Empty<double[][]>(), beam = "A-LatBm", column = "A-LatCol", brace = "A-LatCol", floor = "Deck1", wall = "Wall1" }), link);
                var r = EdbSave.Save(small, link.Model, output);
                Check(r.Written && r.Refused.Count == 0, "not written: " + string.Join(" | ", r.Refused));
                static string Say(StructuralModel m) => string.Join("\n", m.LineAssigns.Select(a => $"{a.Label}@{a.Story} {a.Section} {string.Join(" ", a.Extra.SelectMany(l => l))} {a.Seconds?.Count ?? 0}")
                    .Concat(m.PointAssigns.Select(a => $"{a.Point}@{a.Story} {a.Restraint}")).Order(StringComparer.Ordinal));
                var (ours, theirs) = (Say(EdbSave.Open(output)), Say(EdbSave.Open(w32)));
                Check(ours == theirs, string.Join("; ", ours.Split('\n').Except(theirs.Split('\n'))) + " against ETABS's " + string.Join("; ", theirs.Split('\n').Except(ours.Split('\n'))));
                File.Delete(output);
            });
        // F11 (2026-12-31): ETABS 23.2's own import of a floor plan with a joint, columns, beams, a floor, an opening and a strip.
        if (Environment.GetEnvironmentVariable("CPM_DXF_PLAN") is { Length: > 0 } plans)
            yield return ("dxf import of a floor plan is as ETABS's own (F11; CPM_DXF_PLAN = the folder with F00.EDB and F11.EDB)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-dxf-f11.EDB");
                var link = new OfflineEtabs(EdbSave.Open(Path.Combine(plans, "F00.EDB")));
                var z = link.Model.Elevation(link.Model.Stories.FindIndex(s => s.Name == "Story2"));
                double[][] Xy(params double[] v) => [.. v.Chunk(2)];
                EtabsObjectTools.All.First(t => t.Name == "add_dxf_model").Invoke(JsonSerializer.SerializeToElement(new { kind = "plan", story = "Story2", beam = "A-LatBm", column = "A-LatCol", floor = "Deck1",
                    joints = Xy(0, 0, 6000, 0, 6000, 6000, 0, 6000, 3000, 3000), columns = Xy(0, 0, 6000, 0, 6000, 6000, 0, 6000),
                    frames = new[] { new[] { 0, 0, z, 6000, 0, z }, new[] { 0, 6000, z, 6000, 6000, z } },
                    areas = new[] { new[] { new[] { 0, 0, z }, new[] { 6000, 0, z }, new[] { 6000, 6000, z }, new[] { 0, 6000, z } } },
                    openings = new[] { Xy(2000, 2000, 3000, 2000, 3000, 3500, 2000, 3500) },
                    strips = new[] { new { layer = "A", points = Xy(0, 4000, 6000, 4000), left = 1500, right = 1500 } } }), link);
                var r = EdbSave.Save(Path.Combine(plans, "F00.EDB"), link.Model, output);
                Check(r.Written && r.Refused.Count == 0, "not written: " + string.Join(" | ", r.Refused));
                static List<string> Say(string file) => [.. CsiProMax.E2k.E2kWriter.Write(EdbSave.Open(file)).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('$') && !l.StartsWith("TITLE") && !l.StartsWith("PROJECTINFO") && !l.Contains("saved as")
                    // ETABS puts the plan's floor on the one that is there, two on one place; the Engine gives that one the plan's property.
                    && !l.StartsWith("AREAASSIGN  \"F1\"  \"Story2\""))];
                var (ours, theirs) = (Say(output), Say(Path.Combine(plans, "F11.EDB")));
                Check(ours.Order().SequenceEqual(theirs.Order()), string.Join("; ", ours.Except(theirs)) + " against ETABS's " + string.Join("; ", theirs.Except(ours)));
                File.Delete(output);
            });
        // F20, F20X, F20M (2026-12-31): ETABS 23.2's own import of a 3D model with its up direction along Y and X, the short lines left out at
        // 125, 25 and 1 mm; the numbers are what the form sends once it has turned the drawing (a floor of a 3D face, a wall, a three cornered
        // floor and a five cornered one of an older polyline).
        if (Environment.GetEnvironmentVariable("CPM_DXF_PLAN") is { Length: > 0 } solids && File.Exists(Path.Combine(solids, "F20.EDB")))
            foreach (var (save, shortest) in new[] { ("F20", 125), ("F20X", 25), ("F20M", 1) })
                yield return ($"dxf import of a 3D model turned to its up direction is as ETABS's own ({save}; CPM_DXF_PLAN = the folder with F20-0.EDB and {save}.EDB)", () =>
                {
                    var output = Path.Combine(Path.GetTempPath(), $"cpm-dxf-{save}.EDB");
                    var link = new OfflineEtabs(EdbSave.Open(Path.Combine(solids, "F20-0.EDB")));
                    double[][] frames = [[60000, 0, 0, 60000, 0, 3000], [65000, 0, 0, 65000, 0, 3000], [60000, 0, 3000, 65000, 0, 3000], [60000, 0, 3000, 60000, 4000, 3000], [60000, 0, 0, 65000, 0, 3000],
                        [74000, 0, 3000, 74020, 0, 3000], [75000, 0, 3000, 75030, 0, 3000], [76000, 0, 3000, 76200, 0, 3000]];
                    double[][][] areas = [[[60000, 0, 3000], [65000, 0, 3000], [65000, 4000, 3000], [60000, 4000, 3000]], [[68000, 0, 0], [71000, 0, 0], [71000, 0, 3000], [68000, 0, 3000]],
                        [[68000, 2000, 3000], [71000, 2000, 3000], [69500, 4000, 3000]], [[60000, 6000, 3000], [64000, 6000, 3000], [64000, 9000, 3000], [62000, 10000, 3000], [60000, 9000, 3000]]];
                    EtabsObjectTools.All.First(t => t.Name == "add_dxf_model").Invoke(JsonSerializer.SerializeToElement(new { kind = "3d", beam = "A-LatBm", column = "A-LatCol", brace = "A-LatCol", floor = "Deck1", wall = "Wall1",
                        frames = frames.Where(f => Math.Sqrt(Math.Pow(f[3] - f[0], 2) + Math.Pow(f[4] - f[1], 2) + Math.Pow(f[5] - f[2], 2)) >= shortest), areas }), link);
                    var r = EdbSave.Save(Path.Combine(solids, "F20-0.EDB"), link.Model, output);
                    Check(r.Written && r.Refused.Count == 0, "not written: " + string.Join(" | ", r.Refused));
                    static List<string> Say(string file) => [.. CsiProMax.E2k.E2kWriter.Write(EdbSave.Open(file)).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('$') && !l.StartsWith("TITLE") && !l.StartsWith("PROJECTINFO") && !l.Contains("saved as"))];
                    var (ours, theirs) = (Say(output), Say(Path.Combine(solids, save + ".EDB")));
                    Check(ours.Order().SequenceEqual(theirs.Order()), string.Join("; ", ours.Except(theirs)) + " against ETABS's " + string.Join("; ", theirs.Except(ours)));
                    File.Delete(output);
                });
        if (File.Exists(small))
            yield return ("dxf import of a floor plan: joints, columns, openings and strips are made and saved (needs the model)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-dxf-plan.EDB");
                var link = new OfflineEtabs(EdbSave.Open(small));
                var k = link.Model.Elevation(1) / 3;
                EtabsObjectTools.All.First(t => t.Name == "add_dxf_model").Invoke(JsonSerializer.SerializeToElement(new { kind = "plan", story = "Story2", frames = Array.Empty<double[]>(), areas = Array.Empty<double[][]>(), column = "A-LatCol",
                    joints = new[] { new[] { k, k } }, columns = new[] { new[] { 3 * k, 3 * k, 30 } }, openings = new[] { new[] { new[] { 4 * k, k }, new[] { 5 * k, k }, new[] { 5 * k, 2 * k }, new[] { 4 * k, 2 * k } } },
                    strips = new[] { new { layer = "B", points = new[] { new[] { 0, 6 * k }, new[] { 12 * k, 6 * k } }, left = k, right = k } } }), link);
                var r = EdbSave.Save(small, link.Model, output);
                Check(r.Written && r.Refused.Count == 0, "not written: " + string.Join(" | ", r.Refused));
                var back = EdbSave.Open(output);
                Check(back.LineAssigns.Any(a => a.Section == "A-LatCol" && a.Story == "Story2" && a.Extra.Any(l => CsiProMax.E2k.E2kText.Value(l, "ANG") == "30")), "the column");
                Check(SlabDefs.Openings(back).Count() == 1, "the opening");
                Check(SlabDefs.Strips(back).Any(x => x.Name == "CSB1" && x.Layer == "B" && x.Story == "Story2"), "the strip");
                Check(back.Points.Any(q => Math.Abs(q.X - k) < 1e-6 * k && Math.Abs(q.Y - k) < 1e-6 * k), "the joint");
                File.Delete(output);
            });
        yield return ("second frame: a DXF line over B1 is written as FP1's frame, saved again with nothing changed, given another section, and taken off with its beam (needs the capture)", () =>
        {
            if (!File.Exists(Base) || !File.Exists(Saved)) return;
            var output = Path.Combine(Path.GetTempPath(), "cpm-second-frame.EDB");
            void Save(string from, StructuralModel m)
            {
                var r = EdbSave.Save(from, m, output + ".new");
                Check(r.Written || r.Edits.Count == 0, "not written: " + string.Join(" | ", r.Refused));
                if (r.Written) File.Move(output + ".new", output, true);
            }
            var link = new OfflineEtabs(EdbSave.Open(Base));
            var z = link.Model.Elevation(link.Model.Stories.FindIndex(s => s.Name == "Story2"));
            var (p1, p4) = (link.Model.Point("1")!, link.Model.Point("4")!);
            EtabsObjectTools.All.First(t => t.Name == "add_dxf_model").Invoke(JsonSerializer.SerializeToElement(new { kind = "plan", frames = new[] { new[] { p1.X, p1.Y, z, p4.X, p4.Y, z } }, areas = Array.Empty<double[][]>(), beam = "A-LatBm", column = "A-LatCol", brace = "A-LatCol", floor = "Deck1" }), link);
            Save(Base, link.Model);
            static LineAssign B1(StructuralModel m) => m.LineAssigns.Single(a => a.Label == "B1" && a.Story == "Story2");
            var back = EdbSave.Open(output);
            var ours = B1(back); var theirs = B1(EdbSave.Open(Saved));
            static string Say(LineAssign a) => a.Section + " | " + string.Join(" || ", (a.Seconds ?? []).Select(s => s.Section + " " + string.Join(" ", s.Extra.SelectMany(l => l))));
            Check(Say(ours) == Say(theirs), Say(ours) + " against ETABS's " + Say(theirs));
            // The two frame records, field by field.
            static List<string> Record(string file)
            {
                var m = ProgramModel.ReadOnly(ProgramFile.Read(file));
                var frames = m.Section(4).Items![1].Items!;
                var said = new List<string>();
                void Leaf(Value v, string at) { if (v.Items is { } i && i.Count > 0) for (var k = 0; k < i.Count; k++) Leaf(i[k], at + "/" + k); else said.Add(at + " " + v.Class + " " + v.Text + " " + v.Number + " " + v.Double); }
                Leaf(frames[^1], "");
                return said;
            }
            var off = Record(output).Zip(Record(Saved)).Where(p => p.First != p.Second).ToList();
            var known = off.Where(p => !System.Text.RegularExpressions.Regex.IsMatch(p.First, "^/(0|1|22|144/0) ")).ToList(); // GUIDs, the name, and field 22, a stray number
            Check(known.Count == 0, $"{known.Count} fields off: " + string.Join("; ", known.Take(12).Select(p => p.First + " / " + p.Second)));
            // The same on a column: ETABS opened it (NP01, 2026-12-23), and drops it at its next save as it does in its own FP1.
            {
                var c = EdbSave.Open(Base);
                var column = c.LineAssigns.First(a => c.Line(a.Label)!.Kind == LineKind.Column && a.Story == "Story2");
                column.Seconds = [new SecondFrame { Section = "COL400", Extra = [ModelEdit.LineAssignDefaults(LineKind.Column, c.Units)] }];
                var r = EdbSave.Save(Base, c, output + ".column");
                Check(r.Written && EdbSave.NotProven(r.Edits).Count == 0 && r.Edits.Any(e => e.Contains(column.Label) && e.Contains("drops a second frame")), "a second column: " + string.Join(" | ", r.Refused.Concat(r.Edits)));
                Check(EdbSave.Open(output + ".column").LineAssigns.First(a => a.Label == column.Label && a.Story == "Story2").Seconds is [{ Section: "COL400" }], "the second column read back");
                File.Delete(output + ".column");
            }
            // Another section for it, then the beam deleted with it.
            B1(back).Seconds![0].Section = "BM300x500";
            Save(output, back);
            back = EdbSave.Open(output);
            Check(B1(back).Section == "BM300x500" && B1(back).Seconds is [{ Section: "BM300x500" }], "the second frame's section");
            back.LineAssigns.RemoveAll(a => a.Label == "B1" && a.Story == "Story2");
            Save(output, back);
            Check(!EdbSave.Open(output).LineAssigns.Any(a => a.Label == "B1" && a.Story == "Story2"), "the beam and its second frame deleted");
            File.Delete(output);
        });
    }
}
