using System.Globalization;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Design strips (Draw > Draw Design Strips) read from an .edb as ETABS 23.2 writes them in its text file: the sixth list
/// of section 4 (S_PTStressCheckData). Learnt from the run copy's N07-N12 (2026-12-05) against ETABS's own export of each:
/// STRIP "CPM-STRIP2" STORY "LVL 02-TOC" NUMSEGS 1 POINT "760" WALEFT 1 WARIGHT 1 AUTOWIDEN "No", then POINT "762" WBLEFT
/// WBRIGHT, from the strip's two joints (field 6, places in the joint list), its story (field 42) and its segment's widths
/// (fields 6-9, N12 the start's left 1.2); and its design overwrites line. Before this a strip the Engine wrote did not
/// read back (every-button test 2026-12-06: CPM-STRIP). Only what the captures showed is read: a strip of one segment
/// or more (a SAFE 22.7 raft's of two, 2026-12-23), and the overwrites line only for the design values every capture held (Column, RLLF, design Yes, PT ignored No, cover
/// from the preferences, layer A, no auto widen; tonight's E2 added Middle Strip and Design No, S1 No Design and Ignore PT Yes), which are the ones the writer gives a new strip (EdbEdits.AddStrip).
/// </summary>
public static partial class EdbModel
{
    internal const int StripList = 5;

    /// <summary>A strip's forces are taken across it a hair before and after each of its stations: the line from the right edge to the left, in the file's units.</summary>
    /// <param name="Along">How far along the strip the line is, a hair off the station.</param>
    public sealed record StripCut(double Station, bool After, double Along, double[] Right, double[] Left, double[] At);

    /// <summary>
    /// The lines the program takes a strip's forces at, as an ETABS 23 file keeps them for each strip from the moment it is drawn (strips.EDB, 2026-12-31: every
    /// place of the table "Strip Forces"). Left out: a strip of more than one segment, which no table of the program's own has been held against.
    /// </summary>
    public static List<(string Strip, List<StripCut> Cuts)> StripCuts(string path)
    {
        var made = new List<(string, List<StripCut>)>();
        var objects = ProgramModel.ReadOnly(ProgramFile.Read(path)).Section(4);
        if (objects.Items is not { Count: > StripList }) return made;
        foreach (var s in Records(objects, StripList))
        {
            if (s.Items is not { Count: > 42 } f || f[5].Items is not { Count: 1 } segments || segments[0].Items is not { Count: > 11 } g || g[11].Items is not { Count: > 1 } stations) continue;
            var cuts = new List<StripCut>();
            foreach (var st in stations.Select(x => x.Items))
            {
                if (st is not { Count: > 9 }) { cuts.Clear(); break; }
                foreach (var after in new[] { false, true })
                {
                    if (st[after ? 9 : 8].Items is not { Count: > 17 } cut || cut[17].Items is not { Count: > 5 } line || line.Take(6).Any(v => v.Kind != RecordLayouts.Kind.Double)) { cuts.Clear(); break; }
                    double At(int k) => line[k].Double;
                    cuts.Add(new(st[0].Double, after, cut[0].Double, [At(0), At(1), At(2)], [At(3), At(4), At(5)], [st[1].Double, st[2].Double, st[3].Double]));
                }
                if (cuts.Count == 0) break;
            }
            if (cuts.Count == 2 * stations.Count) made.Add((s.Field("Name")!.Text, cuts));
        }
        return made;
    }

    internal sealed partial class Writer
    {
        List<Value> Strips4 => s4?.Items is { Count: > StripList } ? Records(s4, StripList) : [];

        /// <summary>A strip through two or more joints the file has, a segment between each two, or null.</summary>
        (string Name, string Story, List<string> Through, List<Value> Segments)? StripOf(Value s)
        {
            var f = s.Items!;
            // SAFE 20.1's strip (format 19.16) keeps no story of its own: it is its joints' (a strip added through its
            // Strip Object Connectivity table, safe20-edits6/01, Ehab 2026-12-06).
            var safe20 = program.Trim() == "SAFE" && f.Count <= 42;
            if ((f.Count <= 42 && !safe20) || f[5].Items is not { Count: > 0 } segments || f[6].Items is not { } on || on.Count != segments.Count + 1) return null;
            if (on.Any(j => j.Number < 1 || j.Number > joints.Count)) return null;
            var through = on.Select(j => Where(joints[(int)j.Number - 1])).ToList();
            return (s.Field("Name")!.Text, safe20 ? through[0].Story : Story(f[42].Number), through.Select(p => p.Point).ToList(), segments);
        }

        void StripObjects()
        {
            var strips = Strips4.Select(StripOf).Where(x => x is not null).Select(x => x!.Value).ToList();
            if (strips.Count == 0) return;
            Heading("STRIP GEOMETRY");
            foreach (var (name, story, through, segments) in strips)
            {
                Line("STRIP", Q(name), "STORY", Q(story), "NUMSEGS", N(segments.Count), "POINT", Q(through[0]), "WALEFT", N(D(segments[0], 6)), "WARIGHT", N(D(segments[0], 7)), "AUTOWIDEN", Q("No"));
                // Where the next segment starts, its start widths follow on the same line (SlabDefs.SetStrip).
                for (var k = 1; k < through.Count; k++)
                    Line(["STRIP", Q(name), "STORY", Q(story), "POINT", Q(through[k]), "WBLEFT", N(D(segments[k - 1], 8)), "WBRIGHT", N(D(segments[k - 1], 9)),
                        .. k < segments.Count ? new[] { "WALEFT", N(D(segments[k], 6)), "WARIGHT", N(D(segments[k], 7)) } : []]);
            }
        }

        void StripOverwrites()
        {
            var lines = new List<string[]>();
            foreach (var s in Strips4)
            {
                if (StripOf(s) is not { } strip) continue;
                var f = s.Items!;
                // The design values of every captured strip (N07-N12 and the strip series): fields 2, 3, 7, 9-12, 31 and
                // 35 at 1, field 8 at 0, and field 4 the number of segments (ETABS's bent strip STB1 has 2, 2026-12-23). Another value's word is not known yet, so such a strip has no line here.
                // Field 2 is the layer, 1 A, 2 B or 0 Other (U29, 2026-12-31) (Model-C's 114 layer B strips as ETABS 23.2 saved them).
                // Field 3 is the design type (1 Column, 2 Middle: tonight's E2 CPM-ST2) and field 35 the design (0 No: E2
                // CPM-ST3, whose line has no IGNOREPT word).
                // Field 3 at 0 is No Design, saved with field 35 at 0 and written with no DESIGNTYPE word; field 36 is Ignore PT
                // (1 Yes), written only on a designed strip (S1, 2026-12-14: CPM-SA No Design, CPM-SB IGNOREPT "Yes").
                // SAFE 20.1's strip (39 fields) keeps Design, Ignore PT and the LLRF in fields 29, 30 and 31 (Ehab's own
                // table saves strip-ov-design, -ignorept and -llrf of CSA5 on SAFE 20's RC-PN, 2026-12-14: 1 to 0, 0 to 1,
                // 1 to 0.5, nothing else of the record changed); ETABS's in 35, 36 and 37 with field 31 at 1.
                var safe20 = program.Trim() == "SAFE" && f.Count <= 42;
                var (doDesign, ignorePT, llrf) = safe20 ? (29, 30, 31) : (35, 36, 37);
                if (f[4].Number != (f[5].Items?.Count ?? 0) || new[] { 7, 9, 10, 11, 12 }.Concat(safe20 ? [] : new[] { 31 }).Any(k => f[k].Number != 1) || f[3].Number is not (0 or 1 or 2) || f[doDesign].Number is not (0 or 1) || f[2].Number is not (0 or 1 or 2) || f[8].Number != 0) continue;
                var design = f[doDesign].Number == 1;
                // SAFE 20.1 keeps Design at 1 on a strip made None (Ehab's strip-nocross-nodesign, 2026-12-14): its line has no
                // DESIGNTYPE word and DESIGN "Yes".
                if ((f[3].Number == 0 && design && !safe20) || (design && f[ignorePT].Number is not (0 or 1))) continue;
                // Field 15 at 1 is covers of the user's own, in fields 19 and 20 (OW04, OW11 and OW18, 2026-12-23).
                var bar = f[14].Number;
                if (bar < 1 || bar > materials.Count) continue;
                lines.Add(["SLABSTRIPDESIGNOVERWRITES", Q(strip.Name), Q(strip.Story), "LAYER", Q(f[2].Number switch { 2 => "B", 1 => "A", _ => "OTHER" }), .. f[3].Number == 0 ? [] : new[] { "DESIGNTYPE", Q(f[3].Number == 2 ? "Middle" : "Column") }, "RLLF", N(D(s, llrf)),
                    "DESIGN", Q(design ? "Yes" : "No"), .. design ? new[] { "IGNOREPT", Q(f[ignorePT].Number == 1 ? "Yes" : "No") } : [], "REBARMAT", Q(materials[(int)bar - 1]), "COVERTYPE", .. f[15].Number == 1 ? new[] { Q("User"), "COVERTOP", N(D(s, 19)), "COVERBOT", N(D(s, 20)) } : [Q("Preferences")]]);
            }
            if (lines.Count == 0) return;
            Heading("CONCRETE SLAB DESIGN OVERWRITES - STRIP BASED");
            foreach (var l in lines) Line(l);
        }
    }
}
