using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A column or brace whose connectivity was reversed in ETABS (Edit > Edit Frames > Reverse Frame Connectivity) has -1 stories on its LINE line: its
/// first point is on top, on the story it is assigned on. Until 0.5.2 it was placed one story too high, and one on the top story stopped the
/// model from being placed at all (found 2027-01-01 on REV1 of refused-5, ETABS 23.2's own save). With CPM_REFUSED5 naming that folder
/// REV0.EDB and REV1.EDB are read too.
/// </summary>
static class ReversedFrameTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    static string Ends(StructuralModel m, string label, string story)
    {
        var f = Physical.Frames(m).Single(x => x.Label == label && x.Story == story);
        return FormattableString.Invariant($"{f.I.X:0.##} {f.I.Y:0.##} {f.I.Z:0.##} > {f.J.X:0.##} {f.J.Y:0.##} {f.J.Z:0.##}");
    }

    static void Is(string want, string got, string what) { if (want != got) throw new Exception($"{what}: expected {want}, got {got}"); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("reversed frame: a column or brace ETABS reversed stands on its own story, the top one too", () =>
        {
            var text = E2kWriter.Write(Templates.ConcreteFrame("T", [6], [5], 2, 3));
            var m = E2kReader.Read(text);
            var column = m.Lines.First(l => l.Kind == LineKind.Column);
            var (foot, head) = (Ends(m, column.Label, "Story1"), Ends(m, column.Label, "Story2"));
            static string Turn(string ends) => string.Join(" > ", Enumerable.Reverse(ends.Split(" > ")));
            // Every story of the label reversed, as the program writes it.
            (column.PointI, column.PointJ, column.StoriesBelowI) = (column.PointJ, column.PointI, -1);
            m = E2kReader.Read(E2kWriter.Write(m));
            Check(E2kWriter.Write(m).Contains(" -1"), "the line is not written as it was");
            Is(Turn(foot), Ends(m, column.Label, "Story1"), "on the first story");
            Is(Turn(head), Ends(m, column.Label, "Story2"), "on the top story");
            // A brace from the base of one corner to the first story of the next, reversed.
            var beam = m.Lines.First(l => l.Kind == LineKind.Beam);
            m.Lines.Add(new LineObject { Label = "D77", Kind = LineKind.Brace, PointI = beam.PointJ, PointJ = beam.PointI, StoriesBelowI = -1 });
            m.LineAssigns.Add(new LineAssign { Label = "D77", Story = "Story2", Section = m.LineAssigns.First(a => a.Label == beam.Label).Section });
            var d = Physical.Frames(m).Single(f => f.Label == "D77");
            Check(Math.Abs(d.I.Z - 6) < 1e-9 && Math.Abs(d.J.Z - 3) < 1e-9, $"the brace runs from {d.I.Z} to {d.J.Z}");
            // Copied from the top story to the first it stays as it is.
            var copy = ModelOps.Copy(m, new ModelOps.Obj(true, "D77", "Story2"), 0, 0, "Story1");
            var c = Physical.Frames(m).Single(f => f.Label == copy.Label && f.Story == "Story1");
            Check(Math.Abs(c.I.Z - 3) < 1e-9 && Math.Abs(c.J.Z) < 1e-9, $"the copy runs from {c.I.Z} to {c.J.Z}");
        });

        if (Environment.GetEnvironmentVariable("CPM_REFUSED5") is { Length: > 0 } folder)
            yield return ("reversed frame: ETABS's own file before and after Reverse Frame Connectivity has its members in the same places (CPM_REFUSED5)", () =>
            {
                static List<string> Places(StructuralModel m) => [.. Physical.Frames(m).Select(f =>
                {
                    string P(Xyz p) => FormattableString.Invariant($"{p.X:0.##} {p.Y:0.##} {p.Z:0.##}");
                    return $"{f.Kind} {string.Join(" > ", new[] { P(f.I), P(f.J) }.OrderBy(x => x, StringComparer.Ordinal))}";
                }).OrderBy(x => x, StringComparer.Ordinal)];
                var (before, after) = (EdbSave.Open(Path.Combine(folder, "REV0.EDB")), EdbSave.Open(Path.Combine(folder, "REV1.EDB")));
                Check(after.Lines.Count(l => l.StoriesBelowI == -1) == 5, "REV1 has no reversed columns and braces");
                var moved = Places(after).Except(Places(before)).ToList();
                Check(moved.Count == 0 && Places(after).Count == Places(before).Count, string.Join(" | ", moved.Take(4)));
            });
    }
}
