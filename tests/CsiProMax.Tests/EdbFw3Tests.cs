using CsiProMax.ProgramFiles;

/// <summary>FINALSAVES2 of 2026-12-17 (ETABS 23.2 Plus on Ahmed's PC): W13, a floor drawn with section None on 00-base,
/// written record for record; W09, an area spring made in the form, whose field 11 the writer keeps at 1; W10 and W11,
/// section designer sections whose properties ETABS works out from its mesh, so they stay refused. The saves are on the
/// project's share only, so these run where it is mounted.</summary>
static class EdbFw3Tests
{
    const string Saves = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES2";
    const string Base = "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB";
    const string Vd02 = "/mnt/project-files/pc-captures/tonight/verify/demcbl/VD02-spandrel.EDB";

    static string Save(string n) => Path.Combine(Saves, n, n + ".EDB");

    public static IEnumerable<(string, Action)> All()
    {
        if (!File.Exists(Save("W13")) || !File.Exists(Base)) yield break;
        yield return ("edb fw3: a floor with section None is written as ETABS 23.2 saved A1@Story2 of W13", () =>
        {
            var theirs = ProgramModel.Open(Save("W13"));
            var joints = theirs.Section(4).Items![0].Items!;
            var shell = theirs.Section(4).Items![2].Items![^1];
            var corners = shell.Items![6].Items!.Select(v => joints[(int)v.Number - 1].Items![0].Text!).ToList();
            var model = ProgramModel.Open(Base);
            new EdbEdits(model).AddArea(corners, "None");
            var ours = ProgramModel.Open(ProgramFile.Read(model.Write()));
            // Save noise: GUIDs, what ETABS left selected, and the punching results it worked out for the new floor's joints.
            var real = ProgramFileDiff.Of(ours, theirs, new HashSet<int> { 0, 1, 2, 5, 6, 7, 8, 9, 10, 11 })
                .Where(d => !d.Path.EndsWith("/Guid") && !d.Path.EndsWith("/Selected") && !d.Path.Contains("PunchResult")).ToList();
            if (real.Count > 0) throw new Exception($"{real.Count} differences, first {string.Join("; ", real.Take(6).Select(x => $"{x.Section}{x.Path}: {x.Ours} | {x.Theirs}"))}");
        });
        if (File.Exists(Save("W09")) && File.Exists(Vd02))
            yield return ("edb fw3: the form's area spring CPM-AS2 of W09 holds field 11 = 1, as AddAreaSpring writes it", () =>
            {
                var theirs = ProgramModel.Open(Save("W09")).Section(2).Field("AreaSprings")!.Items!.Single();
                var model = ProgramModel.Open(Vd02);
                new EdbEdits(model).AddAreaSpring("CPM-AS2", 0, 0, 0.001);
                var ours = model.Section(2).Field("AreaSprings")!.Items![^1];
                for (var k = 0; k < ours.Items!.Count; k++)
                {
                    if (k is 1 or 3 or 9) continue; // GUID, colour (the form's grey is the writer's too), U3 (0.0010000000000000002 in W09)
                    var (a, b) = (ours.Items[k], theirs.Items![k]);
                    if (a.Kind == RecordLayouts.Kind.Double) { if (Math.Abs(a.Double - b.Double) > 1e-12) throw new Exception($"field {k}: {a.Double}, W09 {b.Double}"); }
                    else if (a.Kind == RecordLayouts.Kind.Text) { if (a.Text != b.Text) throw new Exception($"field {k}: {a.Text}, W09 {b.Text}"); }
                    else if (a.Items is null && a.Number != b.Number) throw new Exception($"field {k}: {a.Number}, W09 {b.Number}");
                }
                if (Math.Abs(theirs.Items![9].Double - 0.001) > 1e-15) throw new Exception($"W09's U3 {theirs.Items[9].Double}");
            });
    }
}
