using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Auto Fiber hinges on walls (Ahmed's PC, ETABS 23.2, WALLHINGE of 2026-12-31): a wall with a uniform rebar ratio and one with
/// a specified rebar layout. Until then no such file opened in the Engine.
/// </summary>
static class EdbWallHingeTests
{
    const string File1 = "/mnt/project-files/pc-captures/one-check/results/WALLHINGE/WH.EDB";

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static void Refused(Action a, string word)
    {
        try { a(); } catch (Exception e) when (e.Message.Contains(word, StringComparison.Ordinal)) { return; }
        throw new Exception($"not refused with '{word}'");
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (!File.Exists(File1)) yield break;
        yield return ("edb wall hinges: a file with fiber hinges on walls opens and is written back byte for byte", () =>
        {
            var m = ProgramModel.Open(File1);
            for (var i = 1; i <= 11; i++) m.Section(i);
            Check(ProgramFile.Read(m.Write()).Data.AsSpan().SequenceEqual(ProgramFile.Read(File.ReadAllBytes(File1)).Data), "the file written back is not the same");
            var made = m.Section(6).Items![11].Items!.Select(h => (Name: h.Field("Name")!.Text, N: h.Field("FiberHinge")!.Field("Fibers")!.Items!.Count, L: h.Field("FiberHinge")!.Field("Length")!.Double)).ToList();
            Check(made.SequenceEqual([("W1H1", 17, 3000.0), ("W2H1", 19, 3000.0)]), "the hinges are " + string.Join("; ", made));
        });
        yield return ("edb wall hinges: the .e2k names the walls whose hinges it leaves out, not hinges of the user's", () =>
        {
            var h = EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(File1))).HingesOfFile!;
            Check(h.Properties.Count == 0 && h.Frames.SequenceEqual(["wall W1 at Story1", "wall W2 at Story1"]), $"{h.Properties.Count} properties; {string.Join("; ", h.Frames)}");
        });
        yield return ("edb wall hinges: a delete that would leave ETABS's fibers with the wrong wall or material is refused", () =>
        {
            Refused(() => new EdbEdits(ProgramModel.Open(File1)).DeleteArea("1"), "has hinges");
            Refused(() => new EdbEdits(ProgramModel.Open(File1)).DeleteMaterial("A416Gr270"), "A416Gr270");
        });
        yield return ("edb wall hinges: the fibers ETABS made are its table's 36 rows, and go when their wall changes", () =>
        {
            var m = EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(File1)));
            m = ModelFile.FromJson(ModelFile.ToJson(m)); // as an undo step keeps it
            var made = GeneratedHinges.Current(m);
            var theirs = File.ReadAllLines(Path.Combine(Path.GetDirectoryName(File1)!, "WH-fibers-mm.txt")).Skip(2).Where(l => l.Contains('|')).Select(l => l.Split('|')).ToList();
            var ours = made.SelectMany(h => h.Fibers.Select((f, i) => (h.Name, N: i + 1, F: f))).ToList();
            Check(ours.Count == 36 && theirs.Count == 36, $"{ours.Count} fibers, {theirs.Count} rows");
            double D(string t) => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture);
            foreach (var (o, t) in ours.Zip(theirs))
                Check(o.Name == t[0] && $"{o.N}" == t[2] && Math.Abs(o.F.Area - D(t[3])) < 0.06 && Math.Abs(o.F.Coord2 - D(t[4])) < 0.06 && o.F.Material == t[5], $"{o} is not {string.Join("|", t)}");
            Check(made[0] is { Area: "W1", AreaName: "1", Story: "Story1", Length: 3000, Thickness: 250 } && made[0].Fibers[^1].Color == 255, made[0].ToString());
            Check(GeneratedHinges.Waiting(m).Count == 0, "a wall waits");
            foreach (var p in m.Areas.Find(a => a.Label == "W1")!.PointNames.Distinct().Take(1)) m.Point(p)!.X -= 500;
            Check(GeneratedHinges.Current(m).Single().Name == "W2H1" && GeneratedHinges.Waiting(m).SequenceEqual(["W1 at Story1"]), "a longer wall kept its fibers");
        });
        yield return ("edb wall hinges: the form of a wall's fibers is in the page, and a wall without them is said to wait", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            foreach (var t in new[] { "Fibers for Generated Wall Hinge ${e.name}", "Fiber Hinge Properties for Hinge ${e.name}", "Blink Currently Selected Fiber", "dd.generated_waiting", "All Hinge Props", "Convert Auto To User Prop" })
                Check(page.Contains(t), "missing: " + t);
        });
        yield return ("edb wall hinges: eight walls of other lengths, thicknesses, meshes and bars have ETABS's 142 fibers", () =>
        {
            var folder = Path.GetDirectoryName(File1)!;
            var ours = GeneratedHinges.Current(EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(Path.Combine(folder, "WH2.EDB"))))).SelectMany(h => h.Fibers.Select((f, i) => (h.Name, N: i + 1, F: f))).ToList();
            var theirs = File.ReadAllLines(Path.Combine(folder, "WH2-fibers-mm.txt")).Select(l => l.Split('|')).Where(l => l.Length > 5 && l[0].StartsWith('W') && l[0].EndsWith("H1")).ToList();
            Check(ours.Count == 142 && theirs.Count == 142, $"{ours.Count} fibers, {theirs.Count} rows");
            double D(string t) => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture);
            foreach (var t in theirs)
                Check(ours.Exists(o => o.Name == t[0] && $"{o.N}" == t[2] && Math.Abs(o.F.Area - D(t[3])) < 0.06 && Math.Abs(o.F.Coord2 - D(t[4])) < 0.06 && o.F.Material == t[5]), string.Join("|", t));
        });
        yield return ("edb wall hinges: one made the user's in ETABS (Convert Auto To User Prop) is the user's in the Engine, in ETABS's words in the .e2k", () =>
        {
            var file = Path.Combine(Path.GetDirectoryName(File1)!, "WH3.EDB");
            var m = EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(file)));
            Check(GeneratedHinges.Current(m).Single(h => !h.User).Name == "W2H1", "W1H1 is still one ETABS made");
            Check(m.HingesOfFile!.Properties.Single() is { Lines: { Count: > 0 } }, "W1H1 has no words");
            string Line(string l) => string.Join(' ', l.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : t));
            List<string> Hinges(IEnumerable<string> lines) => lines.Select(l => Line(l.Replace("\" \"", "\"\""))).Where(l => l.StartsWith("HINGE \"")).ToList();
            var (ours, theirs) = (Hinges(CsiProMax.E2k.E2kWriter.Write(m, null, []).Split('\n').Select(l => l.TrimEnd('\r'))), Hinges(File.ReadAllLines(Path.ChangeExtension(file, ".e2k"))));
            Check(theirs.Count == 18 && ours.SequenceEqual(theirs), $"{ours.Count} lines of 18; {ours.Except(theirs).FirstOrDefault()} | {theirs.Except(ours).FirstOrDefault()}");
        });
        yield return ("edb wall hinges: Convert Auto To User Prop is saved as ETABS saves it", () =>
        {
            var m = EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(File1)));
            Check(!GeneratedHinges.Convert(m, "W9H1") && GeneratedHinges.Convert(m, "W1H1") && !GeneratedHinges.Convert(m, "W1H1"), "converted what cannot be, or not what can");
            var output = Path.Combine(Path.GetTempPath(), "cpm-wall-hinge-" + Guid.NewGuid().ToString("N") + ".EDB");
            try
            {
                var r = EdbSave.Save(File1, ModelFile.FromJson(ModelFile.ToJson(m)), output);
                Check(r.Written && r.Refused.Count == 0, string.Join("; ", r.Refused));
                List<string> Hinges(string file) { var p = ProgramModel.Open(file); return [.. ProgramFileDiff.Dump(p, 4, null).Where(l => l.Contains("/Hinge/")), .. ProgramFileDiff.Dump(p, 6, null).Where(l => l.StartsWith("/11/"))]; }
                var (was, ours, theirs) = (Hinges(File1), Hinges(output), Hinges(Path.Combine(Path.GetDirectoryName(File1)!, "WH3.EDB")));
                Check(ours.SequenceEqual(theirs), "not ETABS's own save: " + ours.Except(theirs).FirstOrDefault());
                Check(was.Zip(ours).Count(x => x.First != x.Second) == 2, "more than the two values changed");
                Check(GeneratedHinges.Current(EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(output)))).Single(h => h.User).Name == "W1H1", "read back as ETABS's own");
            }
            finally { File.Delete(output); }
        });
        // Each change of a user's fiber hinge against ETABS's own save of it (WH4, WH5, WH7, WH8 from WH3, 2026-12-31).
        foreach (var (what, theirs, change) in new (string, string, Action<StructuralModel>)[]
        {
            ("fibers", "WH4", m => GeneratedHinges.SetFibers(m, "W1H1", [.. m.GeneratedHinges![0].Fibers.Select((f, i) => i == 0 ? f with { Area = 49999.99999999999, Coord2 = -1406.3 } : f)])),
            ("a copy", "WH5", m => GeneratedHinges.Copy(m, "W1H1", "FH1")), ("another name", "WH7", m => GeneratedHinges.Rename(m, "W1H1", "MYH")), ("a copy of ETABS's own", "WH8", m => GeneratedHinges.Copy(m, "W2H1", "FH1")),
            ("a fiber more", "WH9", m => GeneratedHinges.SetFibers(m, "W1H1", [.. m.GeneratedHinges![0].Fibers.Select((f, i) => i == 15 ? f with { Area = 229.99999999999994 } : f), new(29999.999999999993, 1000, "4000Psi", 0)])),
            ("a fiber less", "WH10", m => GeneratedHinges.SetFibers(m, "W1H1", [.. m.GeneratedHinges![0].Fibers.Skip(1).Select((f, i) => i == 2 ? f with { Area = 93519.99999999999 } : f)])),
            ("a fiber more on the second wall", "WH14", m => { GeneratedHinges.Convert(m, "W2H1"); GeneratedHinges.SetFibers(m, "W2H1", [.. m.GeneratedHinges!.Find(h => h.Name == "W2H1")!.Fibers.Select((f, i) => i is 0 or 16 ? f with { Coord2 = i == 0 ? -1406.3 : 1406.3 } : f), new(29999.999999999993, 1000, "4000Psi", 0)]); }),
            ("a delete", "WH11", m => GeneratedHinges.Delete(m, "FH1")),
        })
            yield return ($"edb wall hinges: {what} is saved as ETABS saves it, and again changes nothing", () =>
            {
                string Theirs(string name) => Path.Combine(Path.GetDirectoryName(File1)!, name);
                var from = Theirs(theirs == "WH11" ? "WH5.EDB" : theirs == "WH14" ? "WH.EDB" : "WH3.EDB");
                var m = EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(from)));
                change(m);
                var (one, two) = (Path.Combine(Path.GetTempPath(), $"cpm-{theirs}-{Guid.NewGuid():N}.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-{theirs}-{Guid.NewGuid():N}.EDB"));
                try
                {
                    var r = EdbSave.Save(from, ModelFile.FromJson(ModelFile.ToJson(m)), one);
                    Check(r.Written && r.Refused.Count == 0, string.Join("; ", r.Refused));
                    List<string> Hinges(string f) { var p = ProgramModel.Open(f); return [.. ProgramFileDiff.Dump(p, 4, null).Where(l => l.Contains("/Hinge/")), .. ProgramFileDiff.Dump(p, 6, null).Where(l => l.StartsWith("/11/") && !l.Contains("Guid"))]; }
                    var (ours, etabs) = (Hinges(one), Hinges(Theirs(theirs + ".EDB")));
                    Check(ours.SequenceEqual(etabs), $"{ours.Count} and {etabs.Count}; ours {ours.Except(etabs).FirstOrDefault()} | theirs {etabs.Except(ours).FirstOrDefault()}");
                    Check(!EdbSave.Save(one, m, two).Edits.Any(e => e.Contains("hinge")), "the saved change is made again");
                    // SSC1 is the name the fibers' form gives the material's own curve, and blank says the same (K02).
                    string Line(string l) => string.Join(' ', l.Replace("SSC1", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : t));
                    List<string> Text(IEnumerable<string> lines) => lines.Select(Line).Where(l => l.StartsWith("HINGE \"")).ToList();
                    var back = EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(one)));
                    var said = Text(File.ReadAllLines(Theirs(theirs + ".e2k")));
                    foreach (var x in new[] { m, back })
                    {
                        var t = Text(CsiProMax.E2k.E2kWriter.Write(x, null, []).Split('\n').Select(l => l.TrimEnd('\r')));
                        Check(t.SequenceEqual(said), $"the .e2k: {t.Count} and {said.Count}; {t.Except(said).FirstOrDefault()} not {said.Except(t).FirstOrDefault()}");
                    }
                }
                finally { File.Delete(one); File.Delete(two); }
            });
        yield return ("edb wall hinges: the walls' numbers move up when a hinge before theirs is deleted", () =>
        {
            string Theirs(string name) => Path.Combine(Path.GetDirectoryName(File1)!, name);
            var (ours, etabs) = (ProgramModel.Open(Theirs("WH3.EDB")), ProgramModel.Open(Theirs("WH12.EDB")));
            List<Value> Walls(ProgramModel p) => p.Section(4).Items![2].Items!;
            Refused(() => new EdbEdits(ours).DeleteFiberHinge("W1H1"), "which a wall or frame uses");
            Walls(ours)[0].Field("Hinge")!.Field("Hinges")!.Items = []; // Assign > Shell > Wall Hinge took it off
            new EdbEdits(ours).DeleteFiberHinge("W1H1");
            List<string> Wall2(ProgramModel p) => [.. ProgramFileDiff.Dump(p, 4, null).Where(l => l.StartsWith("/2/1/") && l.Contains("/Hinge/"))];
            List<string> List(ProgramModel p) => [.. ProgramFileDiff.Dump(p, 6, null).Where(l => l.StartsWith("/11/") && l.Contains("/Name"))];
            Check(Wall2(ours).SequenceEqual(Wall2(etabs)) && List(ours).SequenceEqual(List(etabs)), "not as ETABS left them: " + Wall2(ours).Except(Wall2(etabs)).FirstOrDefault());
        });
    }
}
