using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A SAFE 20.1 tendon's strands, jacking stress and losses changed in place, as SAFE 20.1 saved them (Ehab's saves of RC-PN
/// with one drawn tendon, issue 784, 2026-12-21): tendon-2.FDB changed only the tendon's Strands (2 to 4) and its load's
/// stress (216000 to 200000 psi); tendon-loss.FDB changed only the load's loss type (Fixed 2 to Detailed 3), SAFE's own
/// Detailed values being already in the record. The load is ETABS's S_TendonLoad@1: jacking stress, loss type, then the
/// percent, fixed and detailed records, each kept as it is when another method is chosen.
/// </summary>
public sealed partial class EdbEdits
{
    const int Safe20TendonList = 6;

    public void SetSafe20TendonLoad(string name, string story, int strands, double stress, SlabDefs.TendonLoss loss)
    {
        if (!IsSafe20 && !IsSafe227) throw Refused($"tendon {name} changed in place in a file other than SAFE's own");
        var storyPlace = Stories().FindIndex(s => s.Field("Name")!.Text == story) + 1;
        var tendon = List(ObjectsSection, Safe20TendonList, "tendons").FirstOrDefault(t => t.Class == "S_TendonObject" && t.Field("Name")?.Text == name && t.Field("Story")?.Number == storyPlace)
            ?? throw Refused($"tendon {name} at {story}, which the file has not got");
        if (strands < 1) throw Refused($"tendon {name} with {strands} strands");
        var lossType = loss.Method switch { "Percent" => 1, "Fixed" => 2, "Detailed" => 3, _ => 0 };
        if (lossType == 0) throw Refused($"tendon {name} with {loss.Method} losses");
        if (tendon.Field("Load") is not { Class: "S_TendonLoad" } load || load.Field(loss.Method) is not { Class: not null } record)
            throw NoTemplate($"tendon {name}'s load record with its {loss.Method} losses");
        tendon.Field("Strands")!.Number = strands;
        SetDouble(load.Field("Stress")!, stress);
        load.Field("LossType")!.Number = lossType;
        if (lossType == 3)
            foreach (var (field, value) in new[] { ("Curvature", loss.Curvature), ("Wobble", loss.Wobble), ("AnchorSlip", loss.AnchorSlip), ("ElasticShort", loss.ElasticShortening),
                ("Creep", loss.Creep), ("Shrinkage", loss.Shrinkage), ("Relaxation", loss.Relaxation) })
                SetDouble(record.Field(field)!, value);
        else
        {
            SetDouble(record.Field("Stressing")!, loss.Stressing);
            SetDouble(record.Field("LongTerm")!, loss.LongTerm);
        }
        Changed();
    }

    /// <summary>The slab depth of SAFE 20.1's one drawn tendon: RC-PN's 10 in slab.</summary>
    const double Safe20TendonSlab = 10;

    /// <summary>Why a tendon drawn cannot be written into SAFE 20.1's own file, or null.</summary>
    public static string? Safe20TendonRefusal(StructuralModel m, SlabDefs.Tendon t)
    {
        var what = $"tendon {t.Name} at {t.Story}";
        if (ModelUnits.ForceKn(m.Units.Force) is null || ModelUnits.LengthM(m.Units.Length) is null) return $"{what} drawn in a file in {m.Units.Force}, {m.Units.Length}";
        if (t.Jack is null || t.Loss is null) return $"{what} drawn with jacking but no losses, or losses but no jacking";
        if (t.Plan.Count < 2) return $"{what} drawn through {t.Plan.Count} point(s)";
        if (SlabDefs.SlabThicknessAt(m, t.Story, t.Plan) is null) return $"{what} drawn off a slab";
        return null;
    }

    /// <summary>
    /// What about a tendon Ehab's tendon-new.FDB does not show, or null when it is like that one: a reverse parabola in one
    /// straight line on a 10 in slab, both ends at the slab's middle, every support on a column strip that crosses it, in lb
    /// and in. Four of its numbers have more than one reading there. They are read so (Ahmed 2026-12-23: tried without a save,
    /// and said to be not proven): each span's 139 is the slab's middle, the load's -10 the slab's depth taken down, each
    /// support's type 5 SAFE's own for every support, and the stresses and lengths beside the chosen losses in the file's units.
    /// </summary>
    public static string? Safe20TendonUnlike(StructuralModel m, SlabDefs.Tendon t)
    {
        bool Near(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));
        if (!m.Units.Length.Equals("IN", StringComparison.OrdinalIgnoreCase) || !m.Units.Force.Equals("LB", StringComparison.OrdinalIgnoreCase)) return $"in {m.Units.Force}, {m.Units.Length}";
        if (t.Plan.Count != 2) return $"through {t.Plan.Count} points";
        if (t.Spans.Find(s => s.Type != "Reverse Parabola") is { } other) return $"with a {other.Type} span";
        if (SlabDefs.SlabThicknessAt(m, t.Story, t.Plan) is not { } slab || !Near(slab, Safe20TendonSlab)) return "in a slab that is not 10 in deep";
        if (!Near(t.Spans[0].ZL, t.Datum - slab / 2) || !Near(t.Spans[^1].ZR, t.Datum - slab / 2)) return "with an end away from the slab's middle";
        // Where the column strips cross it, along its length: the supports are there and nowhere else.
        var (a, b) = (t.Plan[0], t.Plan[1]);
        var (dx, dy) = (b[0] - a[0], b[1] - a[1]);
        var length = Math.Sqrt(dx * dx + dy * dy);
        var crossings = new List<double>();
        foreach (var strip in SlabDefs.Strips(m).Where(s => s.Story == t.Story))
            for (var i = 1; i < strip.Plan.Count; i++)
            {
                var (p, q) = (strip.Plan[i - 1], strip.Plan[i]);
                var (ex, ey) = (q[0] - p[0], q[1] - p[1]);
                var det = dx * ey - dy * ex;
                if (Math.Abs(det) <= 1e-9 * length * Math.Sqrt(ex * ex + ey * ey)) continue;
                var along = ((p[0] - a[0]) * ey - (p[1] - a[1]) * ex) / det;
                var on = ((p[0] - a[0]) * dy - (p[1] - a[1]) * dx) / det;
                if (along < -1e-6 || along > 1 + 1e-6 || on < -1e-6 || on > 1 + 1e-6) continue;
                if (strip.DesignType != "Column") return $"across the {strip.DesignType} strip {strip.Name}";
                if (!crossings.Exists(c => Near(c, along))) crossings.Add(along);
            }
        crossings.Sort();
        var supports = new List<double> { 0 };
        foreach (var s in t.Spans) supports.Add(supports[^1] + s.Length / length);
        if (crossings.Count != supports.Count || crossings.Zip(supports).Any(c => Math.Abs(c.First - c.Second) > 1e-6))
            return "with a support away from the column strips that cross it";
        return null;
    }

    /// <summary>Draws a tendon in SAFE 20.1's own file, as SAFE 20.1 saved tendon-new.FDB. The caller has asked
    /// <see cref="Safe20TendonRefusal"/>, and gives the slab's depth and what of the tendon no save shows. A span has 15 drawing steps, not ETABS's 20: 2 to its first inflection (A), 5 on to
    /// its low point, 6 on to its second inflection (B) and 2 to its end; a parabola, with no inflections, 7 and 8.</summary>
    public void DrawSafe20Tendon(SlabDefs.Tendon t, IReadOnlyList<string> joints, Units units, double slab, string? unlike)
    {
        if (!IsSafe20 && !IsSafe227) throw Refused($"tendon {t.Name} drawn in a file other than SAFE's own");
        var story = Stories().FindIndex(s => s.Field("Name")!.Text == t.Story) + 1;
        if (story == 0) throw new InvalidDataException($"The model has no story {t.Story}.");
        var list = Model.Section(ObjectsSection).Items![Safe20TendonList];
        if ((list.Items ?? []).Exists(o => o.Field("Name")?.Text == t.Name)) throw Refused($"tendon {t.Name} changed otherwise than in its strands, jacking stress and losses");
        var section = PropertyList("Tendons", "the tendon section list").FindIndex(s => s.Field("Name")?.Text == t.Section) + 1;
        if (section == 0) throw new InvalidDataException($"The model has no tendon section {t.Section}.");
        var jointList = List(ObjectsSection, JointList, "joints");
        var ends = joints.Select(j => Find(jointList, JName, j, "joint", "Joint", 8)).ToList();
        if (ends.Count != t.Plan.Count || Enumerable.Range(1, ends.Count - 1).Any(i => ends[i] == ends[i - 1]) || ends.Exists(j => j.Items![JStory].Number != story)) throw Refused($"tendon {t.Name} through joints that are not its points on {t.Story}");
        if (unlike is not null) NotProven($"tendon {t.Name} {unlike}");

        var made = SeedRecord("S_TendonObject@3", "SAFE20");
        if (!Is(made, "S_TendonObject", 3) || made.Field("Curves")!.Items is not [{ Class: "CurveData" } curve] || made.Field("Spans")!.Items is not [{ Class: "S_TendonSpan" } spanSeed]
            || made.Field("Supports")!.Items is not { Count: 2 } supportSeed || made.Field("Drawing")!.Items is not [{ Class: "S_TendonDrawingPoint" } pointSeed]) throw NoTemplate("a tendon");
        SetText(made.Field("Name")!, t.Name);
        SetText(made.Field("Guid")!, Guid.NewGuid().ToString("D"));
        made.Field("Story")!.Number = story;
        SetDouble(made.Field("Length")!, t.Length);
        made.Field("Section")!.Number = section;
        made.Field("Bonding")!.Number = t.Bonded ? 1 : 2;
        made.Field("Joints")!.Items = ends.Select(e => Int(made.Field("Joints")!.Items![0], jointList.IndexOf(e) + 1)).ToList();
        made.Field("NumPoints")!.Number = ends.Count;
        var plan = t.Plan.Select(p => (X: p[0], Y: p[1])).ToList();
        var parts = Enumerable.Range(1, plan.Count - 1).Select(i => Math.Sqrt(Math.Pow(plan[i].X - plan[i - 1].X, 2) + Math.Pow(plan[i].Y - plan[i - 1].Y, 2))).ToList();
        made.Field("Curves")!.Items = Enumerable.Range(1, plan.Count - 1).Select(i =>
        {
            var c = Fresh(curve);
            StraightCurve(c, plan[i - 1].X, plan[i - 1].Y, t.Datum, plan[i].X, plan[i].Y, t.Datum);
            return c;
        }).ToList();

        var middle = t.Datum - slab / 2;
        var (spans, supports, drawing) = (new List<Value>(), new List<Value>(), new List<Value>());
        void Support(double rd) { var s = Fresh(supportSeed[0]); SetDouble(s.Field("RD")!, rd); supports.Add(s); }
        var start = 0.0;
        for (var k = 0; k < t.Spans.Count; k++)
        {
            var span = t.Spans[k];
            var one = Fresh(spanSeed);
            one.Items![0].Number = Array.IndexOf(EdbModel.TendonSpanTypes, span.Type) is var type and >= 0 ? type : throw Refused($"tendon {t.Name} with a {span.Type} span");
            foreach (var (field, v) in new[] { ("L", span.Length), ("A", span.A), ("B", span.B), ("C", span.C), ("ZL", span.ZL), ("ZC", span.ZC), ("ZR", span.ZR) }) SetDouble(one.Field(field)!, v);
            SetDouble(one.Items![8], span.ZD ?? middle);
            if (span.Type == "Harped Two Points") SetDouble(one.Items[5], span.D);
            spans.Add(one);
            Support(start / t.Length);
            var steps = new List<double>();
            (double From, double To, int Count)[] pieces = span.A == 0 && span.B == 0 ? [(0, span.C, 7), (span.C, 1, 8)] : [(0, span.A, 2), (span.A, span.C, 5), (span.C, 1 - span.B, 6), (1 - span.B, 1, 2)];
            foreach (var (from, to, count) in pieces)
                for (var i = 1; i <= count; i++) steps.Add((from + (to - from) * i / count) * span.Length);
            if (k == 0) steps.Insert(0, 0);
            foreach (var local in steps)
            {
                var rd = k == t.Spans.Count - 1 && local == steps[^1] ? 1 : (start + local) / t.Length;
                var p = Fresh(pointSeed);
                var (px, py) = plan.Count == 2 ? (plan[0].X + rd * (plan[1].X - plan[0].X), plan[0].Y + rd * (plan[1].Y - plan[0].Y)) : PlanAt(plan, parts, rd * t.Length);
                SetDouble(p.Field("X")!, px);
                SetDouble(p.Field("Y")!, py);
                SetDouble(p.Field("Z")!, SlabDefs.SpanZ(span, local));
                SetDouble(p.Field("RD")!, rd);
                drawing.Add(p);
            }
            start += span.Length;
        }
        Support(1);
        made.Field("Spans")!.Items = spans;
        made.Field("Supports")!.Items = supports;
        made.Field("NumSupports")!.Number = supports.Count;
        made.Field("Drawing")!.Items = drawing;
        made.Field("NumDrawing")!.Number = drawing.Count;
        var load = made.Field("Load")!;
        load.Field("Final")!.Number = t.Jack!.FinalPattern.Length == 0 ? 0 : PatternIndex(t.Jack.FinalPattern);
        load.Field("Transfer")!.Number = t.Jack.TransferPattern.Length == 0 ? 0 : PatternIndex(t.Jack.TransferPattern);
        load.Field("JackFrom")!.Number = t.Jack.End switch { "I" => 1, "J" => 2, "Both" => 3, _ => throw Refused($"tendon {t.Name} jacked from the {t.Jack.End} end") };
        // The seed's own losses are in psi and in: in other units they are turned into the file's.
        double inch = 0.0254 / (ModelUnits.LengthM(units.Length) ?? throw Refused($"a tendon in {units.Length}")), psi = 0.0044482216152605 / (ModelUnits.ForceKn(units.Force) ?? throw Refused($"a tendon in {units.Force}")) / (inch * inch);
        var detailed = load.Field("Detailed")!.Items!;
        if (Math.Abs(inch - 1) > 1e-9 || Math.Abs(psi - 1) > 1e-9)
        {
            foreach (var v in load.Field("Fixed")!.Items!.Take(2)) SetDouble(v, v.Double * psi);
            foreach (var k in new[] { 2, 4, 5, 6 }) SetDouble(detailed[k], detailed[k].Double * psi);
            SetDouble(detailed[0], detailed[0].Double / inch);
            foreach (var k in new[] { 3, 12 }) SetDouble(detailed[k], detailed[k].Double * inch);
        }
        SetDouble(detailed[7], -slab);
        (list.Items ??= []).Add(made);
        foreach (var j in ends)
        {
            // SAFE 20.1's own two new joints under the tendon are not user joints and hold 1 in the first of field 20's flags.
            if (added.Contains(j)) j.Items![JUserJoint].Number = 0;
            if (j.Items![20].Items is not { Count: > 0 } flags) throw NoTemplate("a joint's flags");
            flags[0].Number = 1;
            if (Connections(j).Types.Items is null)
            {
                var like = jointList.Select(Connections).FirstOrDefault(c => c.Types.Items is { Count: > 0 } && c.Numbers.Items is { Count: > 0 });
                if (like.Types is null) throw NoTemplate("a joint with something connected");
                var (types, numbers) = Connections(j);
                types.Items = []; numbers.Items = [];
                lonely.Add((j, like.Types.Items![0], like.Numbers.Items![0]));
            }
            Connect(j, TendonObject, list.Items.Count);
        }
        SetSafe20TendonLoad(t.Name, t.Story, t.Strands, t.Jack.Stress, t.Loss!);
        SetSafe20TendonLayer(t.Name, t.Story, t.Layer);
    }

    /// <summary>A tendon's layer in SAFE 20.1's file: field 11 of its detailed losses' record, 1 for A and 2 for B, the one
    /// thing tendon-layer-b.FDB (Ehab, 2026-12-23) has other than tendon-new.FDB. Other is the first of SAFE's list, taken as 0.</summary>
    public void SetSafe20TendonLayer(string name, string story, string layer)
    {
        var storyPlace = Stories().FindIndex(s => s.Field("Name")!.Text == story) + 1;
        var tendon = List(ObjectsSection, Safe20TendonList, "tendons").FirstOrDefault(t => Is(t, "S_TendonObject", 3) && t.Field("Name")?.Text == name && t.Field("Story")?.Number == storyPlace)
            ?? throw Refused($"tendon {name} at {story}, which the file has not got");
        if (!IsSafe20 && !IsSafe227 || tendon.Field("Load")?.Field("Detailed")?.Items is not { Count: > 11 } d) throw Refused($"tendon {name}'s layer");
        var place = Array.IndexOf(SlabDefs.TendonLayers, layer);
        if (place < 0) throw Refused($"tendon {name} on layer {layer}");
        if (d[11].Number == place) return;
        if (place == 0) NotProvenIn227($"tendon {name} on layer Other");
        d[11].Number = place;
        Changed();
    }
}
