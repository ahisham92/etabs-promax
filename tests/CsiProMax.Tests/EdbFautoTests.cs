using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Sap2000;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Two rows of the every-command test on 00-base (rerun 2026-12-17): a nonprismatic section in a model in N mm, refused
/// as "not written into the .EDB yet", now written as ETABS 23.2 saved CPM-NP in tonight's E1 (SetNonPrismatic on
/// 00-base); and SAP2000's Auto Selection Sections form, whose list named the steel pipe and angle a refused save had left
/// out of the model read back. The plain tests run in CI; the comparison with E1 needs CPM_TONIGHT (pc-captures/tonight/results).
/// </summary>
static class EdbFautoTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    /// <summary>A record's values in order, GUIDs left out.</summary>
    static List<string> Flat(Value v)
    {
        var o = new List<string>();
        void Walk(Value x, string path)
        {
            if (x.Name == "Guid") return;
            if (x.Class is not null) path += "/" + x.Class + "@" + x.Format;
            if (x.Items is not null) { o.Add(path + " #" + x.Items.Count); for (var i = 0; i < x.Items.Count; i++) Walk(x.Items[i], path + "/" + (x.Items[i].Name ?? i.ToString())); }
            else o.Add(path + " = " + x.Number + " " + Convert.ToHexString(x.Bytes));
        }
        Walk(v, "");
        return o;
    }

    static string Seed(string key) => File.ReadLines(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/Seeds/records-etabs.txt"))
        .Single(l => l.StartsWith("FrameSection@19 " + key + " ", StringComparison.Ordinal)).Split(' ', 3)[2].Trim();

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb fauto: a nonprismatic section's record is known in kN m (V02) and N mm (E1) only, each in its own units", () =>
        {
            Check(EdbEdits.NonprismaticSeed("KN", "M") == "nonprismatic" && EdbEdits.NonprismaticSeed("kN", "m") == "nonprismatic", "kN m");
            Check(EdbEdits.NonprismaticSeed("N", "MM") == "nonprismatic-N-MM", "N mm");
            foreach (var (f, l) in new[] { ("KN", "MM"), ("N", "M"), ("KIP", "IN"), ("TONF", "M") })
                Check(EdbEdits.NonprismaticSeed(f, l) is null, $"{f} {l} is not refused");
            var layouts = RecordLayouts.Shipped("ETABS");
            var m = layouts.ReadRecord(Convert.FromHexString(Seed("nonprismatic")), 2305);
            var mm = layouts.ReadRecord(Convert.FromHexString(Seed("nonprismatic-N-MM")), 2305);
            foreach (var (r, scale) in new[] { (m, 1.0), (mm, 1000.0) })
            {
                Check(r.Class == "FrameSection" && r.Format == 19 && r.Field("Shape")!.Number == 14, "not a nonprismatic FrameSection@19");
                Check(Math.Abs(r.Field("T3")!.Double - 0.9 * scale) < 1e-9 * scale && Math.Abs(r.Field("Area")!.Double - 0.54 * scale * scale) < 1e-6 * scale * scale, $"placeholder sizes at scale {scale}: {r.Field("T3")!.Double}, {r.Field("Area")!.Double}");
                Check(r.Field("CompositeWall")?.Items is { Count: 11 }, "no CompositeWallData of 11 fields");
            }
        });

        // SAP2000's Auto Selection Sections lists only sections the model holds: the steps make the pipe and angle first
        // where a refused save into the .EDB left them out (every-command test on 00-base, 2026-12-17).
        yield return ("edb fauto: SAP2000's Auto Selection Sections form makes its pipe and angle first when the model lacks them", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-fauto-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var link = new OfflineEtabs();
                link.Model.Target = "sap2000";
                var ctx = new FieldContext(CsiProgram.Etabs, folder, link);
                ctx.Offer(CsiProMax.Assistant.Tools.PropertyTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.DefineTools.All);
                ctx.Tool("define_material_data", """{"name":"CPM-S355","type":"Steel","grade":"S355","values":{"WEIGHTPERVOLUME":77,"E":210000000,"U":0.3,"FY":355000,"FU":510000}}""", null, "steel");
                ctx.Tool("define_material_data", """{"name":"CPM-C35","type":"Concrete","values":{"WEIGHTPERVOLUME":25,"E":30000000,"U":0.2,"FC":35000}}""", null, "concrete");
                Check(!link.Model.FrameSections.Exists(f => f.Name is "CPM-PIPE" or "CPM-ANGLE"), "the model already holds them");
                SapFormRoundTrip.Define(ctx);
                var failed = ctx.Steps.Where(s => !s.Ok && !s.Skipped && s.Name.Contains("Auto Selection", StringComparison.Ordinal)).ToList();
                Check(failed.Count == 0, string.Join(" | ", failed.Select(f => f.Name + ": " + f.Detail)));
                Check(link.Model.FrameSections.Exists(f => f.Name == "CPM-PIPE") && link.Model.FrameSections.Exists(f => f.Name == "CPM-ANGLE"), "the pipe and angle were not made");
                var list = link.Model.DefinitionTables?.GetValueOrDefault(DefineTables.SapAutoSelect) ?? [];
                Check(list.Count(r => r.GetValueOrDefault("ListName") == "CPM-AUTO") == 2, "CPM-AUTO's list: " + list.Count);
                Check(link.Model.FrameSections.Exists(f => f.Name == "CPM-AUTO"), "CPM-AUTO, its starting section, is not in the model");
                // Where the model holds them (the Modeler's own run), nothing is made again.
                var before = ctx.Steps.Count(s => s.Name.Contains("made first", StringComparison.Ordinal));
                SapFormRoundTrip.Define(ctx);
                Check(ctx.Steps.Count(s => s.Name.Contains("made first", StringComparison.Ordinal)) == before, "made again where the model holds them");
            }
            finally { Directory.Delete(folder, true); }
        });

        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } tonight) yield break;
        var base00 = Path.Combine(tonight, "..", "bases", "00-base.EDB");
        var e1 = Path.Combine(tonight, "E1", "E1.EDB");
        if (!File.Exists(base00) || !File.Exists(e1)) yield break;

        yield return ("edb fauto: CPM-NP in 00-base (N mm) written as ETABS 23.2's E1, field by field, and read back as E1's .e2k lines", () =>
        {
            // CPM-NP as tonight's E1 made it on 00-base, by its table rows as define_frame_shape keeps them.
            var model = EdbSave.Open(base00);
            Check(model.Units.Force == "N" && model.Units.Length == "MM", "00-base is not in N mm: " + model.Units.Force + " " + model.Units.Length);
            FrameTableShapes.Set(model, "CPM-NP", null, "Nonprismatic", null, new Dictionary<string, string>(),
            [
                new Dictionary<string, string> { ["StartSect"] = "ConcBm", ["EndSect"] = "BM300x600", ["LengthType"] = "Absolute", ["Length"] = "0.35", ["EI33Var"] = "Parabolic", ["EI22Var"] = "Linear" },
                new Dictionary<string, string> { ["StartSect"] = "BM300x600", ["EndSect"] = "ConcBm", ["LengthType"] = "Absolute", ["Length"] = "0.65", ["EI33Var"] = "Linear", ["EI22Var"] = "Linear" },
            ]);
            var output = Path.Combine(Path.GetTempPath(), "cpm-fauto-np-mm.EDB");
            var r = EdbSave.Save(base00, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            try
            {
                var (ours, theirs) = (ProgramModel.Open(output), ProgramModel.Open(e1));
                Value Record(ProgramModel m) => m.Section(2).Field("FrameSections")!.Items!.Single(s => s.Field("Name")?.Text == "CPM-NP");
                var (a, b) = (Flat(Record(ours)), Flat(Record(theirs)));
                Check(a.SequenceEqual(b), "CPM-NP differs from E1's: " + string.Join(" | ", a.Except(b).Take(5)) + " vs " + string.Join(" | ", b.Except(a).Take(5)));
                List<string> Segments(ProgramModel m)
                {
                    var names = m.Section(2).Field("FrameSections")!.Items!.Select(s => s.Field("Name")!.Text).ToList();
                    var own = names.IndexOf("CPM-NP") + 1;
                    return (m.Section(2).Field("NonprismaticSegments")!.Items ?? []).Where(g => g.Field("Section")!.Number == own).Select(g => string.Join(" | ", Flat(g))).ToList();
                }
                Check(Segments(ours).Count == 2 && Segments(ours).SequenceEqual(Segments(theirs)), "segments: " + string.Join(" / ", Segments(ours)) + " | E1: " + string.Join(" / ", Segments(theirs)));
                static List<string> Np(StructuralModel m) => m.Passthrough.Where(s => s.Heading == "NONPRISMATIC SECTIONS").SelectMany(s => s.Lines)
                    .Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")).ToList();
                var back = EdbSave.Open(output);
                Check(Np(back).SequenceEqual(Np(EdbSave.Open(e1))), "lines: " + string.Join(" / ", Np(back)));
                // The Engine then holds the file's model: a second save changes nothing.
                var again = Path.Combine(Path.GetTempPath(), "cpm-fauto-np-mm-2.EDB");
                var r2 = EdbSave.Save(output, back, again);
                Check(r2.Edits.Count == 0 && r2.Refused.Count == 0, "second save: " + string.Join(" | ", r2.Edits.Concat(r2.Refused)));
                if (File.Exists(again)) File.Delete(again);
            }
            finally { File.Delete(output); }
        });
    }
}
