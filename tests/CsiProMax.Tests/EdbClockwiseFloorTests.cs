using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>A floor of four corners clockwise in plan into the .EDB without the program (every-option test on the run
/// copy: add_areas_between_lines refused "an area whose joints are not counter-clockwise"). ETABS 23.2 kept CPM-FCW,
/// drawn by AddByCoord from (-5, 0) m up to (-5, 3), (-2, 3) and (-2, 0) at Story2, in that order (tonight's E5, Ahmed
/// 2026-12-14): the same floor drawn by the Engine on 00-base must have ETABS's edges, local axes, area each corner
/// carries, area, perimeter, centroid and polar moment, and a second save changes nothing. Needs CPM_EDB_SAMPLES
/// (edits/00-base.EDB) and CPM_TONIGHT (the results folder of tonight's saves).</summary>
static class EdbClockwiseFloorTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits", "00-base.EDB"))) yield break;
        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } tonight || !File.Exists(Path.Combine(tonight, "E5", "E5.EDB"))) yield break;
        yield return ("edb save: a floor of four corners clockwise in plan is kept in its order, as ETABS saved CPM-FCW (E5, on 00-base)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-clockwise-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var work = Path.Combine(folder, "c.EDB");
                File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), work);
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                ctx.Offer(HandModel.Tools.Values);
                var count = ProgramModel.Open(ProgramFile.Read(work)).Section(4).Items![2].Items!.Count;
                ctx.Call("add_slabs", """{"outlines":[[[-5000,0],[-5000,3000],[-2000,3000],[-2000,0]]],"stories":["Story2"],"section":"SLAB200"}""");
                var said = engine.SaveIntoOpenedFile() ?? "";
                if (!said.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("save: " + said);
                var shells = ProgramModel.Open(ProgramFile.Read(work)).Section(4).Items![2].Items!;
                if (shells.Count != count + 1) throw new Exception($"{shells.Count - count} new areas");
                var ours = shells[^1];
                var theirs = ProgramModel.ReadOnly(ProgramFile.Read(Path.Combine(tonight, "E5", "E5.EDB"))).Section(4).Items![2].Items!.Single(s => s.Field("Name")?.Text == "CPM-FCW");
                foreach (var k in new[] { 7, 20, 21, 22, 23, 24, 25, 26 })
                    if (!Near(ours.Items![k], theirs.Items![k])) throw new Exception($"field {k}: {Show(ours.Items[k])}, ETABS's {Show(theirs.Items[k])}");
                var again = EdbSave.Save(work, EdbSave.Open(work), work + ".2.EDB");
                if (again.Refused.Count > 0 || again.Edits.Count > 0) throw new Exception("second save: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
            }
            finally { Directory.Delete(folder, true); }
        });
    }

    // ETABS works a corner out to the last digit or two of a double (-2000.0000000000005): one part in 1e12 is the same place.
    static bool Near(Value a, Value b) =>
        a.Kind == RecordLayouts.Kind.Double && b.Kind == RecordLayouts.Kind.Double && a.Bytes.Length == 8 && b.Bytes.Length == 8
            ? Math.Abs(a.Double - b.Double) <= 1e-12 * Math.Max(1, Math.Max(Math.Abs(a.Double), Math.Abs(b.Double))) + 1e-9
            : a.Bytes.AsSpan().SequenceEqual(b.Bytes) && (a.Items?.Count ?? -1) == (b.Items?.Count ?? -1) && (a.Items is null || a.Items.Zip(b.Items!).All(p => Near(p.First, p.Second)));

    static string Show(Value v) => v.Items is { } l ? "[" + string.Join(", ", l.Select(Show)) + "]" : v.Kind == RecordLayouts.Kind.Double && v.Bytes.Length == 8 ? v.Double.ToString("R") : v.Number.ToString();
}
