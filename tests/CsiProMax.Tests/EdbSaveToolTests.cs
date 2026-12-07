using CsiProMax.ProgramFiles;
using CsiProMax.Model;
/// <summary>Engine tools on the run copy, saved straight into its .EDB.</summary>
static class EdbSaveToolTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        // Engine tools run on Ahmed's run copy (CPM_BIG_TEST), then saved straight into its .EDB: the cases the every-button
        // rerun on 5f9347d still refused (2026-12-05). The truss and the eccentric braced frame wait for M2 releases (request 14).
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } d) yield break;
        foreach (var what in new[] { "braces", "replicate", "move", "group" })
        yield return ($"edb save: {what} by the Engine's tool on the run copy is written", () =>
        {
            var copy = Path.Combine(d, "models", "run-copy.EDB");
            var work = Path.Combine(Path.GetTempPath(), "zp-" + what + ".EDB"); File.Copy(copy, work, true);
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
            engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
            var folder = Path.Combine(Path.GetTempPath(), "zpf"); Directory.CreateDirectory(folder);
            var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, new CsiProMax.Assistant.Etabs.MemoryEtabs());
            ctx.Link = engine; ctx.Offer(CsiProMax.Assistant.Tools.HandModel.Tools.Values);
            var m = engine.Model;
            var stories = m.Stories.Select(s => s.Name).ToList(); var top = stories[^1]; var low = stories[^2];
            var column = m.LineAssigns.FirstOrDefault(x => m.Line(x.Label)?.Kind == LineKind.Column);
            var beam = m.LineAssigns.FirstOrDefault(x => x.Story == top && m.Line(x.Label)?.Kind == LineKind.Beam);
            var section = column?.Section ?? m.FrameSections[0].Name;
            var (minX, maxX) = (m.Points.Min(p => p.X), m.Points.Max(p => p.X));
            var (minY, maxY) = (m.Points.Min(p => p.Y), m.Points.Max(p => p.Y));
            var far = maxY - minY + 50;
            string Q(string s) => "\"" + s + "\""; string N(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var before = m.Lines.Select(l => l.Label).ToHashSet();
            var name = Q(beam!.Label + "@" + top);
            var (tool, j) = what switch {
                "braces" => ("add_braces", $$"""{"braces":[[{{N(minX)}},{{N(minY)}},{{N(maxX)}},{{N(minY)}}]],"stories":[{{Q(top)}}],"section":{{Q(section)}}}"""),
                "frame" => ("add_template", $$"""{"kind":"2d_frame","type":"eccentric","top_story":{{Q(top)}},"bottom_story":{{Q(low)}},"bays":2,"bay_width":6,"gap_width":1,"columns":{{Q(section)}},"beams":{{Q(section)}},"braces":{{Q(section)}},"restraints":"pinned","x":{{N(maxX + 60)}},"y":{{N(maxY + 60)}},"angle":30}"""),
                "replicate" => ("replicate_objects", $$"""{"objects":[{{name}}],"mode":"linear","dy":{{N(far)}},"number":2}"""),
                "move" => ("move_objects", $$"""{"objects":[{{name}}],"dx":0,"dy":{{N(-far)}}}"""),
                _ => ("add_template", $$"""{"kind":"2d_truss","type":"pratt","story":{{Q(top)}},"divisions":4,"length":2,"height":1.5,"chords":{{Q(section)}},"diagonals":{{Q(section)}},"verticals":{{Q(section)}},"x":{{N(maxX + 80)}},"y":{{N(maxY + 80)}},"angle":0}""") };
            if (what == "group")
            {
                var beams = m.LineAssigns.Where(x => m.Line(x.Label)?.Kind == LineKind.Beam).Select(x => Q(x.Label + "@" + x.Story)).Take(3);
                ctx.Call("define_pier_spandrel", """{"kind":"pier","name":"CPM-P1"}""");
                ctx.Call("define_group", """{"name":"CPM-G","color":"Blue"}""");
                (tool, j) = ("assign_group_data", """{"group":"CPM-G","objects":[""" + string.Join(",", beams) + "]}");
            }
            if (what == "move") ctx.Call("add_joints", $$"""{"points":[[{{N(minX - 5)}},{{N(minY - 5)}}]],"stories":[{{Q(top)}}]}""");
            ctx.Call(tool, j);
            var r = EdbSave.Save(work, m, work + ".out");
            File.Delete(work + ".out");
            Check(r.Written, "refused: " + string.Join(" | ", r.Refused.Take(4)));
        });
    }
}
