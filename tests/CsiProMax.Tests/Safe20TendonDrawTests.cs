using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A tendon drawn in SAFE 20.1's own file, from Ehab's tendon-new.FDB (RC-PN with one tendon drawn from grid A to grid D and
/// the PT-FINAL and PT-TRANSFER patterns and cases SAFE gave it; issue 784, 2026-12-20): his model saved into the base file
/// without a tendon gives his file's objects, the tendon deleted gives the base's tendon list back, and a tendon that save
/// says nothing about is refused by name. Needs CPM_SAFE20_OWN = the saves folder.
/// </summary>
static class Safe20TendonDrawTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>The comments and log section of a model's text.</summary>
    static string Log(string text)
    {
        var from = text.IndexOf("$ LOG", StringComparison.Ordinal);
        Check(from >= 0, "the text has no log");
        var to = text.IndexOf("\n$ ", from + 1, StringComparison.Ordinal);
        return to < 0 ? text[from..] : text[from..to];
    }

    static StructuralModel Copy(StructuralModel m) { var c = E2kReader.Read(E2kWriter.Write(m)); c.Target = ProgramOptions.Safe; AreaTables(m, c); return c; }

    /// <summary>The design settings of the slabs, which the text has no line for, as a model opened from the file has them.</summary>
    internal static void AreaTables(StructuralModel from, StructuralModel to) { foreach (var a in to.AreaAssigns) a.Tables = from.AreaAssigns.Find(x => x.Label == a.Label && x.Story == a.Story)?.Tables ?? a.Tables; }

    /// <summary>The differences that are not a GUID, a new plan point left selected or a last rounded digit.</summary>
    static List<string> Differences(string ours, string theirs, HashSet<int> skip) => ProgramFileDiff.Of(ProgramModel.Open(ours), ProgramModel.Open(theirs), skip)
        .Where(d => !d.Path.EndsWith("/Guid", StringComparison.Ordinal) && !d.Path.EndsWith("/Selected", StringComparison.Ordinal))
        .Where(d => !(double.TryParse(d.Ours, System.Globalization.CultureInfo.InvariantCulture, out var a) && double.TryParse(d.Theirs, System.Globalization.CultureInfo.InvariantCulture, out var b) && Math.Abs(a - b) < 1e-6))
        .Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}").ToList();

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        var theirs = Path.Combine(folder, "tendon-new.FDB");
        if (!File.Exists(start) || !File.Exists(theirs)) yield break;
        yield return ("safe20 tendon draw: tendon-new's tendon written into RC-PN as SAFE 20.1 saved it", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-tendon-draw.FDB");
            try
            {
                // His model with the base's own comments and log: the log is SAFE's, not input.
                var (his, own) = (E2kWriter.Write(EdbSave.Open(theirs)), E2kWriter.Write(EdbSave.Open(start)));
                var model = E2kReader.Read(his.Replace(Log(his), Log(own)));
                AreaTables(EdbSave.Open(theirs), model);
                model.Target = ProgramOptions.Safe;
                var r = EdbSave.Save(start, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                // The load names its patterns by place, and the save takes the run's second ~LLRF pattern away before them, as it
                // clears any run's results: they are compared by name instead.
                Check(SlabDefs.Tendons(EdbSave.Open(output)).Single().Jack is { FinalPattern: "PT-FINAL", TransferPattern: "PT-TRANSFER", End: "J", Stress: 216000 }, "the tendon's jacking reads back otherwise");
                var diffs = Differences(output, theirs, [1, 6, 8, 9, 10, 11]).Where(d => !d.Contains("/S_TendonLoad@1/Final") && !d.Contains("/S_TendonLoad@1/Transfer")).ToList();
                Check(diffs.Count == 0, $"{diffs.Count}: " + string.Join(" | ", diffs.Take(12)));
            }
            finally { File.Delete(output); }
        });
        var layerB = Path.Combine(folder, "tendon-layer-b.FDB");
        if (File.Exists(layerB))
            yield return ("safe20 tendon draw: tendon-new's tendon moved to layer B is tendon-layer-b as SAFE 20.1 saved it", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-tendon-layer.FDB");
                try
                {
                    Check(SlabDefs.Tendons(EdbSave.Open(theirs)).Single().Layer == "A" && SlabDefs.Tendons(EdbSave.Open(layerB)).Single().Layer == "B", "the layers his two saves read");
                    var model = Copy(EdbSave.Open(theirs));
                    var t = SlabDefs.Tendons(model).Single();
                    foreach (var s in model.Passthrough.Where(s => s.Heading == SlabDefs.TendonConnect)) for (var i = 0; i < s.Lines.Count; i++) s.Lines[i] = System.Text.RegularExpressions.Regex.Replace(s.Lines[i], "LAYER +\"A\"", "LAYER \"B\"");
                    Check(SlabDefs.Tendons(model).Single().Layer == "B", "the model's layer");
                    var r = EdbSave.Save(theirs, model, output);
                    Check(r.Written && (r.Unproven ?? []).Count == 0, "not written: " + string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
                    var diffs = Differences(output, layerB, [1, 3, 6, 8, 9, 10, 11]);
                    Check(diffs.Count == 0, $"{diffs.Count}: " + string.Join(" | ", diffs.Take(12)));
                }
                finally { File.Delete(output); }
            });
        yield return ("safe20 tendon draw: tendon-new's tendon deleted leaves RC-PN's own empty tendon list", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-tendon-delete.FDB");
            try
            {
                var model = Copy(EdbSave.Open(theirs));
                SlabDefs.DeleteTendon(model, "1");
                var r = EdbSave.Save(theirs, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                Check(SlabDefs.Tendons(EdbSave.Open(output)).Count == 0, "the file still has a tendon");
                var diffs = Differences(output, start, [1, 3, 6, 8, 9, 10, 11]).Where(d => d.Contains("/6")).ToList();
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6)));
            }
            finally { File.Delete(output); }
        });
        yield return ("safe20 tendon draw: a tendon unlike the save is said to be so, one without losses is refused", () =>
        {
            var model = EdbSave.Open(theirs);
            var t = SlabDefs.Tendons(model).Single();
            Check(EdbEdits.Safe20TendonRefusal(model, t) is null, "his own tendon: " + EdbEdits.Safe20TendonRefusal(model, t));
            Check(EdbEdits.Safe20TendonUnlike(model, t) is null, "his own tendon is unlike itself: " + EdbEdits.Safe20TendonUnlike(model, t));
            void Unlike(SlabDefs.Tendon other, string word) => Check(EdbEdits.Safe20TendonRefusal(model, other) is null && EdbEdits.Safe20TendonUnlike(model, other)?.Contains(word) == true, $"{word}: {EdbEdits.Safe20TendonUnlike(model, other)}");
            Unlike(t with { Spans = [t.Spans[0] with { ZL = t.Spans[0].ZL + 1 }, .. t.Spans.Skip(1)] }, "slab's middle");
            Unlike(t with { Spans = [t.Spans[0] with { Type = "Parabola" }, .. t.Spans.Skip(1)] }, "Parabola");
            Unlike(t with { Spans = [t.Spans[0] with { Length = 200 }, t.Spans[1] with { Length = 376 }, t.Spans[2]] }, "column strips");
            Check(EdbEdits.Safe20TendonRefusal(model, t with { Loss = null })?.Contains("losses") == true, "no losses: " + EdbEdits.Safe20TendonRefusal(model, t with { Loss = null }));
        });
        var strip = Path.Combine(folder, "strip-new.FDB");
        if (!File.Exists(strip)) yield break;
        yield return ("safe20 strip delete: strip-new's CSA1 taken off gives RC-PN's own strips back; a crossed strip goes too, not proven", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-strip-delete.FDB");
            try
            {
                var model = Copy(EdbSave.Open(strip));
                SlabDefs.DeleteStrip(model, "CSA1");
                var r = EdbSave.Save(strip, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                var diffs = Differences(output, start, [1, 3, 6, 8, 9, 10, 11]).Where(d => d.StartsWith("4 /5", StringComparison.Ordinal)).ToList();
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6)));
                var crossed = Copy(EdbSave.Open(start));
                SlabDefs.DeleteStrip(crossed, "CSA5");
                File.Delete(output);
                r = EdbSave.Save(start, crossed, output);
                Check(r.Written && (r.Unproven ?? []).Any(x => x.Contains("CSA5")), "CSA5 taken off: " + string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
            }
            finally { File.Delete(output); }
        });
    }
}
