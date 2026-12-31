using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Several towers in one ETABS model (Ahmed 2026-12-31). The rules are what ETABS 23.2 saved (T0 to T7B of pc-captures/towers-plan-beams);
/// with CPM_TOWERS naming that folder each of its steps is done by the Engine too and compared with ETABS's own file, text and .EDB.
/// </summary>
static class TowersTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static void Equal(string want, string got, string what) { if (want != got) throw new Exception($"{what}: expected {want}, got {got}"); }

    static StructuralModel Frame() => Templates.ConcreteFrame("T", [6], [5], 2, 3);

    static JsonNode Run(IReadOnlyList<Tool> tools, OfflineEtabs e, string name, string args) => tools.First(t => t.Name == name).Run(JsonDocument.Parse(args).RootElement, e);
    static JsonNode Tower(OfflineEtabs e, string args) => Run(TowerTools.All, e, "edit_towers", args);
    static string Refused(Action a) { try { a(); } catch (Exception x) when (x is ToolInputException or EtabsException or ArgumentException) { return x.Message; } throw new Exception("not refused"); }
    static string Stories(StructuralModel m) => string.Join(" ", m.Stories.Select(s => s.Name));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("towers: allowed, one added, renamed and read back from the text file", () =>
        {
            var m = Frame();
            var plain = E2kWriter.Write(m);
            Towers.Allow(m);
            Check(E2kWriter.Write(m).Contains("$ TOWERS"), "no $ TOWERS");
            Check(m.Stories.All(s => !s.Name.Contains('-')), "with one tower the names are plain: " + Stories(m));
            var own = m.Stories.Select(s => s.Name).ToList();
            Towers.Add(m, "T2", 3, 3, 4);
            Equal(string.Join(" ", new[] { "T2-Base", "T2-Story1", "T2-Story2", "T2-Story3" }.Concat(own.Select(n => "T1-" + n))), Stories(m), "stories");
            Check(m.LineAssigns.All(a => a.Story.StartsWith("T1-")), "the objects say T1");
            Equal("10", E2kText.Number(m.Elevation(3)), "the top of T2");
            Equal("6", E2kText.Number(m.Elevation(m.Stories.Count - 1)), "the top of T1");
            Check(m.IsBase(0) && m.IsBase(4) && !m.IsBase(3), "each tower has a base");
            var text = E2kWriter.Write(m);
            Equal(text, E2kWriter.Write(E2kReader.Read(text)), "read and written again");
            Equal(text, E2kWriter.Write(ModelFile.FromJson(ModelFile.ToJson(m))), "saved with the Engine's own model");
            Towers.Rename(m, "T1", "West");
            Check(m.LineAssigns.All(a => a.Story.StartsWith("West-")) && m.GridSystem.StartsWith("West-"), "renamed in all that says it");
            Check(Refused(() => Towers.Rename(m, "T2", "West")).Length > 0, "a second West");
            Towers.Disallow(m, "West", false);
            Equal(plain, E2kWriter.Write(m), "given up again, the model is as it was");
        });
        yield return ("towers: a tower's objects stay where they stand when they go to another", () =>
        {
            var m = Frame();
            var was = Physical.Frames(m).Select(f => $"{f.Kind} {f.I.X:0.##} {f.I.Y:0.##} {f.I.Z:0.##} {f.J.X:0.##} {f.J.Y:0.##} {f.J.Z:0.##} {f.Section}").Order().ToList();
            Towers.Allow(m); Towers.Add(m, "T2", 2, 4, 4.5);
            Towers.Disallow(m, "T2", true);
            Check(m.Towers is null && m.Stories.Count == 3, "T2's stories alone: " + Stories(m));
            var now = Physical.Frames(m).Select(f => $"{f.Kind} {f.I.X:0.##} {f.I.Y:0.##} {f.I.Z:0.##} {f.J.X:0.##} {f.J.Y:0.##} {f.J.Z:0.##} {f.Section}").Order().ToList();
            Check(was.SequenceEqual(now), "moved: " + string.Join(" | ", was.Except(now).Take(5)));
        });
        yield return ("towers: the tools change one tower's stories and draw in it", () =>
        {
            var e = new OfflineEtabs(Frame());
            Check(Refused(() => Tower(e, """{"action":"set","tower":"Story1","notes":"C1"}""")).Contains("Allow Multiple Towers"), "a note without towers");
            Tower(e, """{"action":"allow"}""");
            Check(Refused(() => Tower(e, """{"action":"set","tower":"T9","notes":"C1"}""")).Contains("no tower"), "a note on a tower that is not there");
            Tower(e, """{"action":"add","stories":2,"typical_height":3,"bottom_height":3}""");
            var one = string.Join(" ", e.Model.Stories.Where(s => s.Tower == "T1").Select(s => s.Name));
            Check(Refused(() => Run(HandTools.All, e, "define_stories", """{"stories":[{"name":"Story1","height":3}]}""")).Contains("tower"), "the tower is asked for");
            Run(HandTools.All, e, "define_stories", """{"tower":"T2","base_elevation":1,"stories":[{"name":"Story1","height":3,"was":"Story1"},{"name":"Mid","height":2},{"name":"Story2","height":3,"was":"Story2"}]}""");
            Equal("T2-Base T2-Story1 T2-Mid T2-Story2 " + one, Stories(e.Model), "a story in T2");
            var had = e.Model.LineAssigns.Count;
            var section = e.Model.FrameSections[0].Name;
            // Both towers have a level at 0 or 6 m: a story named says which tower.
            Run(EtabsTools.All, e, "add_columns", $$"""{"section":"{{section}}","points":[[20,20]],"stories":["T2-Story1","T2-Mid"]}""");
            Check(e.Model.LineAssigns.Skip(had).All(a => a.Story.StartsWith("T2-")) && e.Model.LineAssigns.Count == had + 2, "columns in T2");
            Check(Refused(() => Run(EtabsTools.All, e, "add_columns", $$"""{"section":"{{section}}","points":[[20,20]],"stories":["T2-Base"]}""")).Length > 0, "a column under a base");
            Tower(e, """{"action":"copy","tower":"T2"}""");
            var said = Run(HandTools.All, e, "model_definitions", "{}");
            Equal("T1 T2 T3", string.Join(" ", said["towers"]!.AsArray().Select(t => (string)t!["name"]!)), "towers");
            Equal("1", said["towers"]![1]!["base"]!["elevation"]!.ToString(), "T2's base");
            Tower(e, """{"action":"delete","tower":"T3"}""");
            Tower(e, """{"action":"assign","tower":"T1","objects":["C5@T2-Story1"]}""".Replace("C5", e.Model.LineAssigns[^2].Label));
            Check(e.Model.LineAssigns.Count(a => a.Story.StartsWith("T2-")) == 1, "one column given to T1");
            Tower(e, """{"action":"disallow","tower":"T1","combine":false}""");
            Check(e.Model.Towers is null && Run(HandTools.All, e, "model_definitions", "{}")["towers"] is null, "off again");
        });
        yield return ("towers: SAP2000 and SAFE have none", () =>
        {
            foreach (var target in new[] { ProgramOptions.Sap2000, ProgramOptions.Safe })
            {
                var m = Frame(); m.Target = target;
                Check(Refused(() => Tower(new OfflineEtabs(m), """{"action":"allow"}""")).Contains("no towers"), target);
            }
        });

        // A tower given up into a later one whose objects stand on its joints, as ETABS saved C1 and C2 of refused-3 from U3
        // (CPM_REFUSED names the folder). ETABS gives the moved objects other labels, so they are compared by where they stand.
        if (Environment.GetEnvironmentVariable("CPM_REFUSED") is { Length: > 0 } refused3 && File.Exists(Path.Combine(refused3, "C1.EDB")))
            foreach (var (to, how) in new (string, Action<StructuralModel>)[] { ("C1", m => Towers.Disallow(m, "T2", true)), ("C2", m => Towers.Delete(m, "T1", "T2")) })
                yield return ($"towers: T1 given up into the later T2 as ETABS wrote {to}, in the model and in the .EDB (CPM_REFUSED)", () =>
                {
                    static string Stands(StructuralModel m)
                    {
                        string At(string p, int s) => m.Points.Find(x => x.Name == p) is { } q ? FormattableString.Invariant($"{q.X:0.###},{q.Y:0.###},{m.Elevation(s) - q.Below:0.###}") : p;
                        return string.Join("\n", m.LineAssigns.Select(a => m.Lines.Find(l => l.Label == a.Label) is { } l && m.StoryIndex(a.Story) is var s ? $"{l.Kind} {At(l.PointI, s - l.StoriesBelowI)} {At(l.PointJ, s)} {a.Story} {a.Section}" : a.Label)
                            .Concat(m.PointAssigns.Select(a => $"{At(a.Point, m.StoryIndex(a.Story))} {a.Story} {a.Restraint}")).Order(StringComparer.Ordinal).Append($"{m.Points.Count} points"));
                    }
                    var output = Path.Combine(Path.GetTempPath(), $"cpm-towers-{Guid.NewGuid():N}.EDB");
                    try
                    {
                        var m = EdbSave.Open(Path.Combine(refused3, "U3.EDB"));
                        how(m);
                        var theirs = Path.Combine(refused3, to + ".EDB");
                        Equal(Stands(EdbSave.Open(theirs)), Stands(m), "the model");
                        var r = EdbSave.Save(Path.Combine(refused3, "U3.EDB"), m, output, null);
                        Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused.Take(10)));
                        Equal(Stands(EdbSave.Open(theirs)), Stands(EdbSave.Open(output)), "the file");
                        // ETABS leaves the plan on tower 2 of a file that has one tower now; the Engine writes the tower that is there.
                        Check(Views(output).StartsWith("4500 4 1 2;"), "the plan stays on T2's Story1: " + Views(output));
                    }
                    finally { File.Delete(output); }
                });

        if (Environment.GetEnvironmentVariable("CPM_TOWERS") is not { Length: > 0 } folder || !File.Exists(Path.Combine(folder, "T0.EDB"))) yield break;
        StructuralModel Text(string n) => E2kReader.Read(File.ReadAllText(Path.Combine(folder, n + ".e2k")));
        StructuralModel Edb(string n) => EdbSave.Open(Path.Combine(folder, n + ".EDB"));
        static List<string> Differ(StructuralModel a, StructuralModel b) => EdbSave.Differences(a, b).Where(d => !d.Contains("File saved as")).ToList();
        foreach (var n in new[] { "T0", "T1", "T2", "T3", "T4", "T5", "T6", "T6B", "T7", "T7B" })
            yield return ($"towers: {n}.EDB reads as ETABS's own text and is written back byte for byte (CPM_TOWERS)", () =>
            {
                var p = ProgramModel.Open(Path.Combine(folder, n + ".EDB"));
                for (var i = 1; i <= p.SectionCount; i++) p.Section(i);
                Check(p.Data(out _).AsSpan().SequenceEqual(p.File.Data), "not the same bytes");
                static string Lines(StructuralModel m) => string.Join("\n", E2kWriter.Write(m).Split('\n').Where(l => l.Contains("ASSIGN") || l.TrimStart().StartsWith("STORY") || l.TrimStart().StartsWith("TOWER") || l.TrimStart().StartsWith("POINT ") || l.TrimStart().StartsWith("LINE ")).Select(l => l.TrimEnd()).Order());
                Equal(Lines(Text(n)), Lines(Edb(n)), "the stories and objects");
            });
        yield return ("towers: story levels stay as they are while an assigned object stands on another tower's joints (CPM_TOWERS)", () =>
        {
            // ETABS places such an object by its joints, the Engine by its story (ours-2.EDB, saved by ETABS 2026-12-31).
            var shapes = File.ReadAllBytes(Path.Combine(folder, "T0.EDB"));
            string made = Path.Combine(Path.GetTempPath(), $"cpm-towers-{Guid.NewGuid():N}.EDB"), next = made + ".2.EDB";
            try
            {
                var m = Edb("T4");
                Towers.Assign(m, [(false, "B1", "T1-Story2")], "T2");
                Check(EdbSave.Save(Path.Combine(folder, "T4.EDB"), m, made, shapes).Written, "B1 given to T2");
                foreach (var (story, refused) in new[] { ("T2-Story1", true), ("T1-Story1", true), ("", false) })
                {
                    m = EdbSave.Open(made);
                    if (story.Length > 0) m.Stories.Find(s => s.Name == story)!.Height += 500; else Towers.Add(m, "T3", 2, 3000, 3000);
                    var r = EdbSave.Save(made, m, next, shapes);
                    Check(r.Written == !refused && (!refused || r.Refused.Single().Contains("another tower's joints")), $"'{story}': " + string.Join(" | ", r.Refused));
                }
            }
            finally { File.Delete(made); File.Delete(next); }
        });
        foreach (var (from, to, how) in new (string, string, Action<StructuralModel>)[]
        {
            ("T0", "T1", Towers.Allow), ("T1", "T2", m => Towers.Add(m, "T2", 4, 3000, 3000)), ("T4", "T5", m => Towers.Rename(m, "T1", "TA")), ("T5", "T6", m => Towers.Delete(m, "T2", null)),
            ("T5", "T6B", m => Towers.Delete(m, "T2", "TA")), ("T4", "T7", m => Towers.Disallow(m, "T1", true)), ("T4", "T7B", m => Towers.Disallow(m, "T1", false)), ("T1", "T0", m => Towers.Disallow(m, "T1", false)),
        })
            yield return ($"towers: {from} to {to} as ETABS did it, in the model and in the .EDB (CPM_TOWERS)", () =>
            {
                var m = Edb(from);
                how(m);
                var theirs = Edb(to);
                var said = Differ(m, theirs);
                Check(said.Count == 0, "the model: " + string.Join(" | ", said.Take(10)));
                var output = Path.Combine(Path.GetTempPath(), $"cpm-towers-{Guid.NewGuid():N}.EDB");
                try
                {
                    var r = EdbSave.Save(Path.Combine(folder, from + ".EDB"), m, output, File.ReadAllBytes(Path.Combine(folder, "T0.EDB"))); // the app gives its own start file for the shapes
                    Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused.Take(10)));
                    var left = Differ(EdbSave.Open(output), theirs);
                    Check(left.Count == 0, "the file: " + string.Join(" | ", left.Take(10)));
                    // A view left on a tower that is gone made ETABS refuse the file ("Error in performing miOpen", ours-3.EDB, 2026-12-31).
                    if (to is "T6" or "T6B" or "T7" or "T7B") Equal(Views(Path.Combine(folder, to + ".EDB")), Views(output), "what the open views show");
                }
                finally { File.Delete(output); }
            });
    }

    /// <summary>Each open view's height, story, tower and level (Display 3, 13, 14, 15).</summary>
    static string Views(string file)
    {
        var p = CsiProMax.ProgramFiles.ProgramModel.Open(file);
        return string.Join("; ", Enumerable.Range(1, p.SectionCount).SelectMany(n => p.Section(n).All("WindowState")).Select(v => v.Field("Display")!.Items!).Select(d => $"{d[3].Double} {d[13].Number} {d[14].Number} {d[15].Number}"));
    }
}
