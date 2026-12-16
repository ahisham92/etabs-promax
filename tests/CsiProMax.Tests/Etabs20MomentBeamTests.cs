using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>A beam's Moment Frame Beam Connection Type in ETABS 20.0's own file (Ehab's Ultimate save U1a-connection-type.EDB
/// of 00-base, beam B1 at Story1 made a Reduced Beam Section, I-End Only, Program Default; branch ehab/ultimate-saves,
/// issue 802, 2026-12-15). ETABS 20.0 keeps it as a FrameMomentBeam@5 record in the frame, between the two bytes after
/// its rebar ratio; the file was refused as not known before. Needs CPM_ETABS20_ULT = the saves folder (not in the repository).</summary>
static class Etabs20MomentBeamTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_ETABS20_ULT") is not { Length: > 0 } folder) yield break;
        var edb = Path.Combine(folder, "U1a-connection-type.EDB");
        var e2k = Path.Combine(folder, "U1a-connection-type.e2k");
        if (!File.Exists(edb)) yield break;

        yield return ("etabs20 moment beam: U1a reads whole, with B1's connection type record", () =>
        {
            var file = ProgramFile.Read(edb);
            var failed = RecordCoverage.Check(file, RecordLayouts.Shipped(file.Program)).Where(r => !r.Same).ToList();
            Check(failed.Count == 0, string.Join("; ", failed.Select(r => $"section {r.Section}: {r.Stopped ?? "not the same"}")));
            var frames = ProgramModel.Open(file).Section(4).Items![1].Items!;
            static Value? Beam(Value f) => f.Items!.FirstOrDefault(v => v?.Name == "MomentBeam"); // an absent record is a null field
            var held = frames.Select((f, i) => (f, i)).Where(x => Beam(x.f)?.Items is { Count: > 0 }).ToList();
            Check(held.Count == 1 && held[0].i == 9, "not one frame (the tenth, unique name 10, B1) with a connection type");
            var beam = Beam(held[0].f)!.Items!;
            Check(beam[4].Double == 0.625 && beam[5].Double == 0.75 && beam[6].Double == 0.2, "B1's connection type doubles are not 0.625, 0.75, 0.2");
        });

        if (File.Exists(e2k))
            yield return ("etabs20 moment beam: ETABS 20.0's own .e2k keeps B1's SPECMOMENTBEAM through the text round trip", () =>
            {
                var back = E2kWriter.Write(E2kReader.Read(File.ReadAllText(e2k)));
                Check(back.Contains("LINEASSIGN  \"B1\"  \"Story1\"  SPECMOMENTBEAM  \"RBS\"  RBSTYPE  \"PROGCALC\"", StringComparison.Ordinal), "the connection type line is lost");
            });
    }
}
