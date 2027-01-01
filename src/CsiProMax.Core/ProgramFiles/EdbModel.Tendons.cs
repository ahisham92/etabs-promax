using System.Globalization;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Tendons (Draw > Draw Tendon) read from an .edb as ETABS 23.2 writes them in its text file: the seventh list of section
/// 4. Learnt from W01 and W02 of request W (Ahmed's run copy, 2026-12-06): CPM-TEN, a reverse parabola jacked from both
/// ends with fixed losses, and CPM-TEN2, a parabola jacked from the I end with detailed losses, read against ETABS's own
/// export of each file.
/// </summary>
public static partial class EdbModel
{
    internal const int TendonList = 6;

    /// <summary>Span types by their number in the file (S_TendonSpan field 0), as ETABS 23.2 saved one tendon with each of the eleven (2026-12-31). They
    /// do not go by the form's own list: Linear is 5. Until then the Engine wrote it as 0, a guess.</summary>
    public static readonly string[] TendonSpanTypes = ["", "Parabola", "Reverse Parabola", "Harped One Point", "Harped Two Points", "Linear", "Partial Parabola - Left", "Partial Parabola - Right",
        "Partial Reverse Parabola - Left", "Partial Reverse Parabola - Right", "Partial Harp - Left", "Partial Harp - Right"];

    /// <summary>Where the jack is (S_TendonLoad's JackFrom: W02's I end 1 "Start", W01's both ends 3 "Both"; 2 the J end,
    /// "End", the one left in the program's order I, J, both).</summary>
    internal static readonly string[] TendonJackEnds = ["", "Start", "End", "Both"];

    /// <summary>The loss methods in S_TendonLoad's LossType: W01's Fixed 2, W02's Detailed 3; 1 Percent, the record the
    /// load holds first (its Percent, Fixed and Detailed records are in that order).</summary>
    internal static readonly string[] TendonLossTypes = ["", "Percent", "Fixed", "Detailed"];

    internal sealed partial class Writer
    {
        List<Value> Tendons4 => s4?.Items is { Count: > TendonList } ? Records(s4, TendonList) : [];

        /// <summary>A tendon's plan points: each joint's plan point name.</summary>
        List<string> TendonPoints(Value t) => List(t, t.Items!.IndexOf(t.Field("Joints")!)).Select(j => j.Number >= 1 && j.Number <= joints.Count
            ? PointName(joints[(int)j.Number - 1].Field("Number")!.Number) : "#" + j.Number).ToList();

        static List<Value> Items(Value t, string field) => t.Field(field)?.Items?.Where(v => v.Class is not null).ToList() ?? [];

        /// <summary>The level the tendon's profile heights are measured from: its plan curve's first height (the slab top
        /// at its story, 11.4 in W01), as the program's heights ZL ZC ZR are written from it.</summary>
        static double TendonDatum(Value t) => Items(t, "Curves").FirstOrDefault() is { } c && List(c, 6) is { Count: > 0 } z ? z[0].Double : 0;

        /// <summary>A value the program works out from two of its own, written as it writes it: 11.35 - 11.4 is -0.05, and A of 1.2 m on a 12 m span 0.1.</summary>
        static string Derived(double value) => N(double.Parse(value.ToString("G12", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));

        // SAFE 20.1 keeps the layer in field 11 of the detailed losses' record: 1 in tendon-new.FDB (A), 2 in tendon-layer-b.FDB (B).
        // ETABS keeps it in the second byte of field 22, 0 Other, 1 A and 2 B (ETABS 23.2's own tendons of each, 2026-12-31).
        static string TendonLayer(Value t) => t is { Class: "S_TendonObject", Format: 4 } ? (t.Items!.ElementAtOrDefault(22)?.Number >> 8) switch { 1 => "A", 2 => "B", _ => "OTHER" } : Safe20TendonLayer(t);
        static string Safe20TendonLayer(Value t) => t is { Class: "S_TendonObject", Format: 3 } && t.Field("Load")?.Field("Detailed")?.Items is { Count: > 11 } d ? d[11].Number switch { 1 => "A", 2 => "B", _ => "OTHER" } : "OTHER";

        void TendonObjects()
        {
            var tendons = Tendons4;
            if (tendons.Count == 0) return;
            Heading("TENDON CONNECTIVITIES");
            foreach (var t in tendons)
            {
                var points = TendonPoints(t);
                // SAFE 20.1's tendon keeps no minimum radius (S_TendonObject@3, Ehab's tendon-new.FDB, issue 784): its line ends
                // at the datum offset.
                Line(["TENDON", Q(t.Field("Name")!.Text), Q(Story(t.Field("Story")!.Number)), "NUMPTS", points.Count.ToString(CultureInfo.InvariantCulture), .. points.Select(Q),
                    "LAYER", Q(TendonLayer(t)), "DATUMOFFSET", "0", .. t.Field("MinRadius") is { } r ? new[] { "MINCRADIUS", N(r.Double) } : []]);
            }
            Heading("TENDON HORIZONTAL LAYOUT");
            foreach (var t in tendons)
            {
                var (name, story) = (Q(t.Field("Name")!.Text), Q(Story(t.Field("Story")!.Number)));
                var curves = Items(t, "Curves");
                Line("TENDONHL", name, story, "NUMSEGS", curves.Count.ToString(CultureInfo.InvariantCulture));
                for (var k = 0; k < curves.Count; k++)
                {
                    var (x, y, z) = (List(curves[k], 4), List(curves[k], 5), List(curves[k], 6));
                    var seg = (k + 1).ToString(CultureInfo.InvariantCulture);
                    Line("TENDONHL", name, story, "SEGMENTNUM", seg, "CURVETYPE", Q(I(curves[k], 0) == 0 ? "Straight" : "Curve" + I(curves[k], 0)), "NUMCURVEPTS", x.Count.ToString(CultureInfo.InvariantCulture));
                    for (var p = 0; p < x.Count; p++)
                        Line("TENDONHL", name, story, "SEGMENTNUM", seg, "POINT", (p + 1).ToString(CultureInfo.InvariantCulture), "GLOBALX", N(x[p].Double), "GLOBALY", N(y[p].Double), "GLOBALZ", N(z[p].Double));
                }
            }
            Heading("TENDON SUPPORT POINTS");
            foreach (var t in tendons)
            {
                var (name, story) = (Q(t.Field("Name")!.Text), Q(Story(t.Field("Story")!.Number)));
                // Its Reset Supports and Spans leaves the places of the supports it took away at the end of the list (LAYOUT B1, 2026-12-31).
                var supports = Items(t, "Supports").Take((int)(t.Field("NumSupports")?.Number ?? int.MaxValue)).ToList();
                var spans = Items(t, "Spans");
                var plan = Items(t, "Curves").SelectMany(c => Enumerable.Range(0, List(c, 4).Count).Select(i => (X: List(c, 4)[i].Double, Y: List(c, 5)[i].Double))).ToList();
                Line("TENDONSP", name, story, "NUMSUPPORTS", supports.Count.ToString(CultureInfo.InvariantCulture));
                for (var k = 0; k < supports.Count; k++)
                {
                    var rd = supports[k].Field("RD")!.Double;
                    var (x, y) = PlanAt(plan, rd);
                    var z = spans.Count == 0 ? TendonDatum(t) : k == 0 ? spans[0].Field("ZL")!.Double : spans[Math.Min(k, spans.Count) - 1].Field("ZR")!.Double;
                    Line("TENDONSP", name, story, "SUPPNUM", (k + 1).ToString(CultureInfo.InvariantCulture), "SUPPORTTYPE", Q(I(supports[k], 0) switch { 0 => "None", 5 => "ColumnStripSpine", 9 => "User", var n => "Type" + n }),
                        "RD", N(rd), "GLOBALX", Derived(x), "GLOBALY", Derived(y), "GLOBALZ", N(z));
                }
            }
            Heading("TENDON VERTICAL PROFILE");
            foreach (var t in tendons)
            {
                var (name, story) = (Q(t.Field("Name")!.Text), Q(Story(t.Field("Story")!.Number)));
                var spans = Items(t, "Spans");
                var datum = TendonDatum(t);
                for (var k = 0; k < spans.Count; k++)
                {
                    var s = spans[k];
                    // A span is a cantilever where no support holds the tendon's end. ETABS 23.2 calls a lone span between two supports of type None "Right Cantilever" (W01, W02), and of two
                    // spans the first "Left Cantilever" and the last "Right Cantilever" (W08).
                    var held = Items(t, "Supports");
                    bool Free(int at) => at >= held.Count || I(held[at], 0) == 0;
                    var label = k == spans.Count - 1 && Free(spans.Count) ? "Right Cantilever" : k == 0 && Free(0) ? "Left Cantilever" : "Span " + (k + 1).ToString(CultureInfo.InvariantCulture);
                    double V(string field) => s.Field(field)!.Double;
                    var type = Word(TendonSpanTypes, I(s, 0));
                    var span = new SlabDefs.TendonSpan(V("L"), V("A"), V("B"), V("C"), V("ZL"), V("ZC"), V("ZR"), label, type, s.Items![5].Double, s.Items[8].Double);
                    Line(["TENDONVP", name, story, "SPANNUM", (k + 1).ToString(CultureInfo.InvariantCulture), "SPANLABEL", Q(label), "SPANTYPE", Q(type), .. SlabDefs.SpanWords(span, Derived, datum)]);
                }
            }
        }

        static (double X, double Y) PlanAt(List<(double X, double Y)> plan, double rd)
        {
            if (plan.Count == 0) return (0, 0);
            var lengths = Enumerable.Range(1, plan.Count - 1).Select(i => Math.Sqrt(Math.Pow(plan[i].X - plan[i - 1].X, 2) + Math.Pow(plan[i].Y - plan[i - 1].Y, 2))).ToList();
            var s = rd * lengths.Sum();
            for (var i = 0; i < lengths.Count; i++)
            {
                if (s <= lengths[i] || i == lengths.Count - 1)
                {
                    var f = lengths[i] <= 0 ? 0 : Math.Clamp(s / lengths[i], 0, 1);
                    return (plan[i].X + f * (plan[i + 1].X - plan[i].X), plan[i].Y + f * (plan[i + 1].Y - plan[i].Y));
                }
                s -= lengths[i];
            }
            return plan[0];
        }

        void TendonAssigns()
        {
            var tendons = Tendons4;
            if (tendons.Count == 0) return;
            Heading("TENDON ASSIGNS");
            var sections = Records(s2, 7).Select(r => r.Field("Name")!.Text).ToList();
            foreach (var t in tendons)
                Line("TENDONASSIGN", Q(t.Field("Name")!.Text), Q(Story(t.Field("Story")!.Number)), "PROPERTY", Q(Name(sections, t.Field("Section")!.Number)),
                    "NUMSTRANDS", t.Field("Strands")!.Number.ToString(CultureInfo.InvariantCulture), "BONDED", Q(t.Field("Bonding")!.Number == 1 ? "YES" : "NO")); // 1 bonded (W04, W10), 2 unbonded
        }

        void TendonLoads()
        {
            var tendons = Tendons4.Where(t => t.Field("Load") is { Class: "S_TendonLoad" } l && l.Field("Transfer") is not null).ToList();
            if (tendons.Count == 0) return;
            Heading("TENDON OBJECT LOADS");
            foreach (var t in tendons)
            {
                // SAFE 20.1's tendon load is ETABS's S_TendonLoad@1 (Ehab's tendon-2 and tendon-loss saves, 2026-12-21: the
                // jacking stress, then the loss type that went 2 to 3 for Detailed, then the three loss records).
                if (t.Field("Load") is not { Class: "S_TendonLoad" } load || load.Field("Transfer") is null) continue;
                var (name, story) = (Q(t.Field("Name")!.Text), Q(Story(t.Field("Story")!.Number)));
                var (transfer, final) = (load.Field("Transfer")!.Number, load.Field("Final")!.Number);
                if (transfer <= 0 && final <= 0) continue;
                Line("TENDONLOAD", name, story, "TYPE", Q("Loads"), "TRANSFERLOADPAT", Q(Name(patterns, transfer)), "FINALLOADPAT", Q(Name(patterns, final)),
                    "JACKLOC", Q(Word(TendonJackEnds, load.Field("JackFrom")!.Number)), "JACKSTRESS", N(load.Field("Stress")!.Double));
                var type = load.Field("LossType")!.Number;
                var words = new List<string> { "TENDONLOAD", name, story, "TYPE", Q("Losses"), "LOSSTYPE", Q(Word(TendonLossTypes, type)) };
                switch (type)
                {
                    case 1 when load.Field("Percent") is { Class: not null } p: words.AddRange(["LOSSPERCENTST", N(p.Field("Stressing")!.Double), "LOSSPERCENTLT", N(p.Field("LongTerm")!.Double)]); break;
                    case 2 when load.Field("Fixed") is { Class: not null } f: words.AddRange(["LOSSFIXEDST", N(f.Field("Stressing")!.Double), "LOSSFIXEDLT", N(f.Field("LongTerm")!.Double)]); break;
                    case 3 when load.Field("Detailed") is { Class: not null } d:
                        words.AddRange(["CURVCOEFF", N(d.Field("Curvature")!.Double), "WOBBLECOEFF", N(d.Field("Wobble")!.Double), "ANCHORSLIP", N(d.Field("AnchorSlip")!.Double),
                            "ELASTICSHORT", N(d.Field("ElasticShort")!.Double), "CREEPSTRESS", N(d.Field("Creep")!.Double), "SHRINKSTRESS", N(d.Field("Shrinkage")!.Double), "STEELRELAX", N(d.Field("Relaxation")!.Double)]);
                        break;
                }
                Line([.. words]);
            }
        }

        /// <summary>Whether a joint is a tendon's end or point: ETABS 23.2 writes such a user joint's USERJOINT line (830 and
        /// 1027 of W01), as it writes none for a lone user joint.</summary>
        bool OnTendon(Value joint)
        {
            if (tendonJoints is null)
            {
                tendonJoints = [];
                foreach (var t in Tendons4)
                    foreach (var j in List(t, t.Items!.IndexOf(t.Field("Joints")!)))
                        if (j.Number >= 1 && j.Number <= joints.Count) tendonJoints.Add(joints[(int)j.Number - 1]);
            }
            return tendonJoints.Contains(joint);
        }
        HashSet<Value>? tendonJoints;
    }
}
