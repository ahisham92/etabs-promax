using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// A new beam, floor or wall after set_curve made a frame or an edge curved in the same file (the night rerun of
/// 2026-12-15 on 00-base: 45 of 135 failures, every later new beam or wall refused with "nothing to copy for a straight
/// curve with two ends", because the copy was taken from the curved beam). The copy's curve goes back to straight.
/// </summary>
static partial class EdbEditsTests
{
    public static IEnumerable<(string Name, Action Body)> CurveTemplate()
    {
        yield return ("EDB edits: a new beam, floor and wall after every beam and the slab's edges were made curved", () =>
        {
            var m = Open(Model());
            var joints = List(m, 4, 0);
            joints[6] = Joint("7", 1, 3, 0, 0, 0, [(2, 8)], true);
            joints.Add(Joint("8", 2, 3, 6000, 0, 0, [(2, 9)], true));
            joints.Add(Joint("9", 3, 2, 12000, 0, 3000, [(2, 3)], false));
            var slab = List(m, 4, 2)[0];
            var inner = new Value { Kind = Kind.GuidRecord, Class = "19f8b16d-8238-4c68-9c16-2ab5e4ecb4e3", Format = 1, Items = Fields(Layouts.Of("G_19f8b16d_8238_4c68_9c16_2ab5e4ecb4e3", 1, Version)!) };
            inner.Items![3].Number = 5;
            var outer = new Value { Kind = Kind.GuidRecord, Class = "45fd7830-79d6-4613-8ba5-bbc84ba41b9b", Format = 1, Items = Fields(Layouts.Of("G_45fd7830_79d6_4613_8ba5_bbc84ba41b9b", 1, Version)!) };
            outer.Items![3] = inner;
            var at = slab.Items!.IndexOf(slab.Field("SlabDesign")!);
            slab.Items[at] = new Value { Kind = Kind.GuidRecord, Name = "SlabDesign", Class = outer.Class, Format = 1, Items = outer.Items };
            slab.Items[64].Items = Ints(Kind.Byte, 0);
            slab.Items[20] = new Value { Kind = Kind.Table, Rows = 3, Columns = 3, Items = Doubles(1, 0, 0, 0, 1, 0, 0, 0, 1) };
            // The built model's curves leave the point count blank; ETABS writes 2 on a straight one.
            foreach (var f in List(m, 4, 1)) f.Items![6].Items![3].Number = 2;
            foreach (var e in slab.Items[7].Items!) if (e.Class == "CurveData") e.Items![3].Number = 2;
            var back = Open(m.Write());

            // set_curve's path: every beam a circular arc, then every edge of the slab one.
            var curving = new EdbEdits(back);
            foreach (var f in List(back, 4, 1).Select(f => f.Items![1].Text!).ToList())
            {
                var c = List(back, 4, 1).First(x => x.Items![1].Text == f).Items![6].Items!;
                double x1 = c[4].Items![0].Double, x2 = c[4].Items![1].Double, y1 = c[5].Items![0].Double, y2 = c[5].Items![1].Double;
                curving.SetFrameCircularCurve(f, (x1 + x2) / 2 + (y2 - y1) / 10, (y1 + y2) / 2 - (x2 - x1) / 10, c[6].Items![0].Double);
            }
            var s = List(back, 4, 2)[0].Items!;
            for (var e = 1; e <= 4; e++)
            {
                var c = s[7].Items![e - 1].Items!;
                double x1 = c[4].Items![0].Double, x2 = c[4].Items![1].Double, y1 = c[5].Items![0].Double, y2 = c[5].Items![1].Double;
                curving.SetAreaEdgeCurve(s[1].Text!, e, 1, [[x1, y1, 3000], [x2, y2, 3000], [(x1 + x2) / 2 + (y2 - y1) / 10, (y1 + y2) / 2 - (x2 - x1) / 10, 3000]]);
            }
            var curved = Open(back.Write());
            Check(List(curved, 4, 1).All(f => f.Items![6].Items![0].Number == 1 && f.Items[6].Items![4].Items!.Count == 3), "every beam is circular");

            var edits = new EdbEdits(curved);
            var beam = edits.AddFrame("1", "5", "BM300x500");
            var wall = edits.AddWall(["7", "8", "2", "1"], "Wall1");
            var again = Open(curved.Write());

            static string Straight(Value c) => $"{c.Items![0].Number} {c.Items[3].Number} | {Numbers(c.Items[4])} | {Numbers(c.Items[5])} | {Numbers(c.Items[6])}";
            var nb = List(again, 4, 1).First(f => f.Items![1].Text == beam).Items![6];
            Check(Straight(nb) == "0 2 | 0 6000 | 0 6000 | 3000 3000", "the new beam straight from joint 1 to 5: " + Straight(nb));
            var w = List(again, 4, 2).First(a => a.Items![1].Text == wall).Items!;
            Check(Numbers(w[6]) == "7 8 2 1", "the wall's joints");
            var edges = w[7].Items!.Take(4).Select(Straight).ToArray();
            Check(edges[0] == "0 2 | 0 6000 | 0 0 | 0 0" && edges[1] == "0 2 | 6000 6000 | 0 0 | 0 3000"
                && edges[2] == "0 2 | 6000 0 | 0 0 | 3000 3000" && edges[3] == "0 2 | 0 0 | 0 0 | 3000 0", "the wall's four straight edges: " + string.Join(" / ", edges));
            // The curved beams and edges themselves are left as they were.
            Check(List(again, 4, 1).Count(f => f.Items![6].Items![0].Number == 1) == 7 && List(again, 4, 2)[0].Items![7].Items![0].Items![0].Number == 1, "the curves kept");
        });
    }
}
