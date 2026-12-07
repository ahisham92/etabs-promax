using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A section cut by a group other than All and a floor vibration excitation set, saved straight into the .EDB (Ahmed
/// 2026-12-06: the every-button test on the run copy refused both). The records written into deletes/00-base must be the
/// ones ETABS 23.2 saved for the same changes (defs-Q/Q01-cut-group, Q02-floor-vib), and the run copy must take both
/// with no refusal. Needs the project files (CPM_BIG_TEST), which are not in the public repo.
/// </summary>
static class EdbSaveCutFloorVibTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    // Every value of a record by its path, the GUID aside (a new one each).
    static List<string> Fields(Value v, string path = "")
    {
        if (v.Items is null)
            return path.EndsWith("/Guid", StringComparison.Ordinal) ? [] : [path + ": " + (v.Kind is RecordLayouts.Kind.Double ? v.Double.ToString("R", CultureInfo.InvariantCulture) : v.Kind is RecordLayouts.Kind.Text ? v.Text : v.Number.ToString(CultureInfo.InvariantCulture))];
        var list = new List<string> { path + ": " + v.Items.Count + " items" };
        for (var i = 0; i < v.Items.Count; i++) list.AddRange(Fields(v.Items[i], path + "/" + (v.Items[i].Name ?? i.ToString(CultureInfo.InvariantCulture))));
        return list;
    }

    static string Differ(List<string> a, List<string> b) => $"{a.Count} and {b.Count} fields; " + string.Join("; ", a.Zip(b).Where(p => p.First != p.Second).Take(8).Select(p => p.First + " | " + p.Second));

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var samples = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder.TrimEnd('/', '\\'))!)!, "edb-older-versions", "samples");
        var start = Path.Combine(samples, "deletes", "00-base.EDB");
        var q = Path.Combine(samples, "defs-Q");

        // ETABS's own save read as the Engine's model, saved by the Engine into a copy of 00-base: the plan sees only the
        // change (the .e2k of Q01 and Q02 differ from Q00's by it alone).
        ProgramModel SavedLike(string etabs, string what)
        {
            var work = Path.Combine(Path.GetTempPath(), $"cpm-q-{what}.EDB");
            var result = EdbSave.Save(start, EdbSave.Open(etabs), work);
            Check(result.Written && result.Refused.Count == 0, "refused: " + string.Join("; ", result.Refused));
            try { return ProgramModel.Open(work); } finally { File.Delete(work); }
        }

        yield return ("edb save: a section cut by group CPM-G written as ETABS 23.2 saved Q01 of batch Q", () =>
        {
            var etabs = Path.Combine(q, "Q01-cut-group.EDB");
            if (!File.Exists(etabs) || !File.Exists(start)) return;
            var ours = SavedLike(etabs, "cut");
            var theirs = ProgramModel.Open(etabs);
            Value Cut(ProgramModel m) => m.Section(7).Field("SectionCuts")!.Items!.Single();
            var (a, b) = (Fields(Cut(ours)), Fields(Cut(theirs)));
            Check(a.SequenceEqual(b), Differ(a, b));
            Check(Cut(ours).Items![5].Number == 2, "the cut names the second group");
            Check(ours.Section(7).Items![0].Items![1].Field("Name")!.Text == "CPM-G", "CPM-G is the second group");
            Check(EdbSave.Open(Path.Combine(q, "Q01-cut-group.EDB")).Passthrough.Any(s => s.Lines.Any(l => l.Contains("GROUP \"CPM-G\" CUTFOR", StringComparison.Ordinal))), "the reader gives the cut back");
        });

        yield return ("edb save: a floor vibration excitation set written as ETABS 23.2 saved Q02 of batch Q", () =>
        {
            var etabs = Path.Combine(q, "Q02-floor-vib.EDB");
            if (!File.Exists(etabs) || !File.Exists(start)) return;
            var ours = SavedLike(etabs, "floorvib");
            var theirs = ProgramModel.Open(etabs);
            Value Set(ProgramModel m) => m.Section(8).Field("FloorVibrationSets")!.Items!.Single();
            var (a, b) = (Fields(Set(ours)), Fields(Set(theirs)));
            Check(a.SequenceEqual(b), Differ(a, b));
            Check(Set(ours).Field("ExcitationJoint")!.Text == "23" && Set(ours).Field("ResponseJoint")!.Text == "19", "joints by unique name 23 and 19");
            // Section 8 as a whole: only the set differs from Q02 bar what ETABS's table Apply also changed (Q01 too).
            var left = ProgramFileDiff.Of(ours, theirs).Where(d => d.Section == 8 && !d.Path.EndsWith("/Guid", StringComparison.Ordinal)
                && d.Path is not ("/Concrete/ConcretePreferences@18/146" or "/12/4") && !d.Path.Contains("Eurocode2", StringComparison.Ordinal)).ToList();
            Check(left.Count == 0, string.Join("; ", left.Take(6).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
        });

        yield return ("edb save: a floor vibration set of another type is named, never guessed", () =>
        {
            var etabs = Path.Combine(q, "Q02-floor-vib.EDB");
            if (!File.Exists(etabs) || !File.Exists(start)) return;
            var model = EdbSave.Open(etabs);
            var s = model.Passthrough.Single(x => x.Heading == EdbFloorVibration.Heading);
            s.Lines[0] = s.Lines[0].Replace("\"Walking\"", "\"Rhythmic\"", StringComparison.Ordinal);
            var work = Path.Combine(Path.GetTempPath(), "cpm-q-floorvib-other.EDB");
            var result = EdbSave.Save(start, model, work);
            File.Delete(work);
            Check(!result.Written && result.Refused.Any(r => r.Contains("floor vibration excitation set CPM-EX", StringComparison.Ordinal)), "refused: " + string.Join("; ", result.Refused));
        });

        yield return ("edb save: the every-button test's cut on CPM-G and floor vibration set CPM-EX on the run copy are saved with no refusal", () =>
        {
            var copy = Path.Combine(folder, "models", "run-copy.EDB");
            if (!File.Exists(copy)) return;
            var work = Path.Combine(Path.GetTempPath(), "cpm-edbsave-cut-floorvib.EDB");
            File.Copy(copy, work, true);
            var dir = Path.Combine(Path.GetTempPath(), "cpm-edbsave-cut-floorvib-run");
            Directory.CreateDirectory(dir);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, dir, engine);
                ctx.Offer(CsiProMax.Assistant.Tools.EtabsTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.ModelerTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.ProgramTools.Modeler);
                ctx.Offer(CsiProMax.Assistant.Tools.CaseTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.DefineTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.EtabsDefineTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.StructureTools.All);
                string Save(string what)
                {
                    try { return engine.SaveIntoOpenedFile() ?? "not from the file"; }
                    catch (Exception ex) { throw new Exception(what + ": " + ex.Message); }
                }
                var m = engine.Model;
                // The same calls as the field test (ModelerFieldSteps.Structure, EtabsDefineRoundTrip).
                var beams = m.LineAssigns.Where(x => m.Line(x.Label)?.Kind == LineKind.Beam).Select(x => x.Label + "@" + x.Story).Take(3).ToList();
                ctx.Tool("define_group", """{"name":"CPM-G","color":"Blue"}""");
                ctx.Tool("assign_group_data", new JsonObject { ["group"] = "CPM-G", ["objects"] = new JsonArray(beams.Select(b => (JsonNode)b).ToArray()) }.ToJsonString());
                ctx.Tool("define_section_cut", """{"name":"CPM-SC","group":"CPM-G"}""");
                Check(Save("cut").StartsWith("Saved", StringComparison.Ordinal), "the cut: " + engine.LastSave + "; " + string.Join("; ", ctx.Steps.Select(s => s.Name + ": " + s.Ok + " " + s.Detail)));
                var modal = m.LoadCases.First(c => c.Lines.Any(l => l.Count >= 2 && l[0] == "TYPE" && CsiProMax.E2k.E2kText.Unquote(l[1]).StartsWith("Modal", StringComparison.OrdinalIgnoreCase))).Name;
                var top = m.Stories[^1].Name;
                var joints = m.LineAssigns.Where(x => x.Story == top).Select(x => m.Lines.Find(l => l.Label == x.Label)).Where(l => l is { Kind: CsiProMax.Model.LineKind.Beam }).SelectMany(l => new[] { l!.PointI, l.PointJ }).Distinct().Take(2).ToList();
                static string Q(string s) => CsiProMax.E2k.E2kText.Quote(s);
                var line = $"FLOORVIBRATIONEXCITATIONSET  {Q("CPM-EX")}  STORY {Q(top)}  TYPE {Q("Walking")}  EXCITATIONPOINT {Q(joints[0])}  RESPONSEPOINT {Q(joints[1])}  MODALCASE {Q(modal)}  STEADYSTATEFUNC {Q("UnifSS")}  HYSTERETICDAMPINGSTIFFNESSCOEF 0.05  LASTFREQUENCY 20";
                ctx.Tool("define_e2k_item", new JsonObject { ["section"] = EdbFloorVibration.Heading, ["name"] = "CPM-EX", ["lines"] = new JsonArray(line) }.ToJsonString());
                Check(Save("floor vibration").StartsWith("Saved", StringComparison.Ordinal), "the set: " + engine.LastSave);
                Check(Save("again").Contains("nothing to save", StringComparison.Ordinal), "a second save: " + engine.LastSave);
                var back = ProgramModel.Open(work);
                Check(back.Section(8).Field("FloorVibrationSets")!.Items!.Single().Field("Name")!.Text == "CPM-EX", "the set is in the file");
                var groups = back.Section(7).Items![0].Items!;
                var cut = back.Section(7).Field("SectionCuts")!.Items!.Single(c => c.Items![1].Text == "CPM-SC");
                Check(groups[(int)cut.Items![5].Number - 1].Field("Name")!.Text == "CPM-G", "the cut names CPM-G");
                Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
            }
            finally { Directory.Delete(dir, true); File.Delete(work); }
        });
    }
}
