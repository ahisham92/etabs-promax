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
