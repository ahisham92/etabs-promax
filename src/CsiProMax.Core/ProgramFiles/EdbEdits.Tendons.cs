using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Tendons (Draw > Draw Tendon) written into ETABS 23.2's own file, as ETABS saved them on Ahmed's run copy (2026-12-06):
/// W01 and W02 of request W (CPM-TEN, a reverse parabola jacked from both ends with fixed losses; CPM-TEN2, a parabola
/// jacked from the I end with detailed losses) and W04-W11 of request W2 (bonded; jacked from the J end; percentage
/// losses; no jacking given; two spans; three plan points; another story; strands and stress changed). A tendon is the
/// record ETABS saved (Seeds/records-etabs.txt) given the Engine's name, story, joints, plan, spans, section, strands,
/// bonding, jacking and losses.
/// </summary>
public sealed partial class EdbEdits
{
    const int TendonObject = 12, TendonStepsPerSpan = 20, MiddleSupport = 5;

    /// <summary>What ETABS 23.2 gives a tendon drawn with no jacking (W07, kN and m): jacked from the J end at
    /// 1487999.9999999998 with fixed losses of 185999.99999999997 at stressing and 92999.99999999999 long term, the first
    /// prestress patterns. The stresses are the file's own numbers; in other units SetTendon turns
    /// them (its stressUnit).</summary>
    public static readonly (double Stress, double Stressing, double LongTerm) TendonDefaultsKnM = (1487999.9999999998, 185999.99999999997, 92999.99999999999);

    /// <summary>Adds a tendon on a story through its joints (or puts the Engine's values on the tendon of that name), as
    /// ETABS 23.2 keeps one: a straight plan segment between each two points at the height <paramref name="datum"/>, a
    /// support at each end of each span (None at the ends, type 5 between spans, at its distance as a fraction), the spans'
    /// heights as elevations, 20 drawing steps a span and the joints' connected objects. A tendon with no jacking
    /// (<paramref name="jack"/> null) gets what ETABS gave W07, with <paramref name="defaultPatterns"/>; with none of
    /// those either, its two pattern places are 0, as for a tendon that loads nothing (no save shows it).</summary>
    /// <param name="stressUnit">What 1 kN/m2 is in the file's units: 1 in kN and m, 0.001 in N and mm.</param>
    public void SetTendon(string name, string story, IReadOnlyList<string> joints, double datum, IReadOnlyList<SlabDefs.TendonSpan> spans,
        string section, int strands, bool bonded, SlabDefs.TendonJack? jack, SlabDefs.TendonLoss? loss, SlabDefs.TendonJack? defaultPatterns = null, double stressUnit = 1)
    {
        if (joints.Count < 2) throw Refused($"tendon {name} through {joints.Count} point(s)");
        if (spans.Count < 1) throw Refused($"tendon {name} with no span");
        if (jack is null && loss is not null) throw Refused($"tendon {name} with losses but no jacking");
        if (jack is not null && loss is null) throw Refused($"tendon {name} with jacking but no losses; ETABS 23.2's saves hold both"); // ETABS itself
        var jackFrom = jack is null ? 2 : jack.End switch { "I" => 1, "J" => 2, "Both" => 3, _ => 0 };
        if (jackFrom == 0) throw Refused($"tendon {name} jacked from the {jack!.End} end");
        var lossType = loss is null ? 2 : loss.Method switch { "Percent" => 1, "Fixed" => 2, "Detailed" => 3, _ => 0 };
        if (lossType == 0) throw Refused($"tendon {name} with {loss!.Method} losses");
        var spanTypes = spans.Select(sp => Array.IndexOf(EdbModel.TendonSpanTypes, sp.Type)).ToList();
        if (spanTypes.FindIndex(x => x <= 0) is var badSpan and >= 0) throw Refused($"tendon {name} with a {spans[badSpan].Type} span; ETABS 23.2's saves show a parabola and a reverse parabola"); // ETABS itself
        if (strands < 1) throw Refused($"tendon {name} with {strands} strands");

        var stories = Stories();
        var storyPlace = stories.FindIndex(s => s.Field("Name")!.Text == story) + 1;
        if (storyPlace == 0) throw new InvalidDataException($"The model has no story {story}.");
        var jointList = List(ObjectsSection, JointList, "joints");
        var ends = joints.Select(j => Find(jointList, JName, j, "joint", "Joint", 8)).ToList();
        for (var i = 1; i < ends.Count; i++)
            if (ends[i] == ends[i - 1]) throw Refused($"tendon {name} from a joint to itself");
        foreach (var j in ends)
            if (j.Items![JStory].Number != storyPlace) throw Refused($"tendon {name} through joint {j.Items[JName].Text}, which is not on story {story}");
        var plan = ends.Select(j => (X: j.Items![JX].Double, Y: j.Items[JY].Double)).ToList();
        var parts = Enumerable.Range(1, plan.Count - 1).Select(i => Math.Sqrt(Math.Pow(plan[i].X - plan[i - 1].X, 2) + Math.Pow(plan[i].Y - plan[i - 1].Y, 2))).ToList();
        var length = parts.Sum();
        if (parts.Any(l => l <= 0)) throw Refused($"tendon {name} with a plan segment of no length");
        if (Math.Abs(spans.Sum(sp => sp.Length) - length) > 1e-6 * Math.Max(1, length)) throw Refused($"tendon {name}'s spans of {N(spans.Sum(sp => sp.Length))} on a tendon {N(length)} long");
        var sectionPlace = PropertyList("Tendons", "the tendon section list").FindIndex(t => t.Field("Name")?.Text == section) + 1;
        if (sectionPlace == 0) throw new InvalidDataException($"The model has no tendon section {section}.");
        var (final, transfer) = (jack ?? defaultPatterns) is { } patterns ? (PatternIndex(patterns.FinalPattern), PatternIndex(patterns.TransferPattern)) : (0, 0);

        // The list: none at all in a model with no tendon (W00), a list once ETABS has one (W01).
        var holder = Model.Section(ObjectsSection).Items is { Count: > EdbModel.TendonList } s4 && s4[EdbModel.TendonList].Kind == Kind.List
            ? s4[EdbModel.TendonList] : throw new InvalidDataException($"Section {ObjectsSection} has no list of tendons where the program keeps it.");
        holder.Items ??= [];
        var tendons = holder.Items;
        var at = tendons.FindIndex(t => t.Field("Name")?.Text == name);
        if (at >= 0 && tendons[at].Field("Story")!.Number != storyPlace) throw Refused($"a second tendon named {name}");
        if (at >= 0 && !(tendons[at].Field("Joints")!.Items ?? []).Select(v => v.Number).SequenceEqual(ends.Select(e => (long)jointList.IndexOf(e) + 1)))
            throw Refused($"tendon {name} moved to other points; ETABS 23.2's saves show a tendon added or its values changed (W11)"); // ETABS itself

        // The record ETABS saved with the same losses: it holds that method's values and the other methods' defaults (W06:
        // percentage losses beside the fixed defaults, as the detailed seed holds them).
        var t = SeedRecord("S_TendonObject@4", lossType == 3 ? "Detailed" : "Fixed");
        if (!Is(t, "S_TendonObject", 4)) throw NoTemplate("a tendon");
        SetText(t.Field("Name")!, name);
        t.Field("Story")!.Number = storyPlace;
        SetDouble(t.Field("Length")!, length);
        t.Field("Strands")!.Number = strands;
        t.Field("Section")!.Number = sectionPlace;
        t.Field("Bonding")!.Number = bonded ? 1 : 2;
        t.Field("NumPoints")!.Number = ends.Count;
        t.Field("Joints")!.Items = ends.Select(e => Int(t.Field("Joints")!.Items![0], jointList.IndexOf(e) + 1)).ToList();
        if (t.Field("Curves")!.Items is not [{ Class: "CurveData" } curve]) throw NoTemplate("a tendon's plan curve");
        t.Field("Curves")!.Items = Enumerable.Range(1, plan.Count - 1).Select(i =>
        {
            var c = Fresh(curve);
            StraightCurve(c, plan[i - 1].X, plan[i - 1].Y, datum, plan[i].X, plan[i].Y, datum);
            return c;
        }).ToList();

        if (t.Field("Spans")!.Items is not [{ Class: "S_TendonSpan" } spanSeed]) throw NoTemplate("a tendon's span");
        if (t.Field("Supports")!.Items is not [{ Class: "S_TendonSupport" } supportSeed, { Class: "S_TendonSupport" }]) throw NoTemplate("a tendon's two supports");
        var spanList = new List<Value>();
        var supportList = new List<Value>();
        var starts = new List<double>();
        var start = 0.0;
        for (var k = 0; k < spans.Count; k++)
        {
            var span = spans[k];
            var sp = Fresh(spanSeed);
            sp.Items![0].Number = spanTypes[k];
            foreach (var (field, v) in new[] { ("L", span.Length), ("A", span.A), ("B", span.B), ("C", span.C), ("ZL", span.ZL), ("ZC", span.ZC), ("ZR", span.ZR) })
                SetDouble(sp.Field(field)!, v);
            spanList.Add(sp);
            var support = Fresh(supportSeed);
            support.Field("Type")!.Number = k == 0 ? 0 : MiddleSupport;
            SetDouble(support.Field("RD")!, start / length);
            supportList.Add(support);
            starts.Add(start);
            start += span.Length;
        }
        var last = Fresh(supportSeed);
        last.Field("Type")!.Number = 0;
        SetDouble(last.Field("RD")!, 1);
        supportList.Add(last);
        t.Field("Spans")!.Items = spanList;
        t.Field("Supports")!.Items = supportList;
        t.Field("NumSupports")!.Number = supportList.Count;
        // The two lists after the minimum radius hold one record a span (W08: two for two spans).
        foreach (var list in t.Items!.TakeLast(2))
        {
            if (list.Kind != Kind.List || list.Items is not [var one]) throw NoTemplate("a tendon's per-span display records");
            list.Items = Enumerable.Range(0, spans.Count).Select(_ => Fresh(one)).ToList();
        }

        // 20 drawing steps a span: ten from its left end to its low point and ten on to its right end, each at its
        // distance along the tendon as a fraction and the plan place there (W01, W02, W08, W09).
        if (t.Field("Drawing")!.Items is not { Count: > 0 } drawingSeed) throw NoTemplate("a tendon's drawing points");
        var drawing = new List<Value>();
        for (var k = 0; k < spans.Count; k++)
        {
            var span = spans[k];
            var xc = span.C * span.Length;
            for (var i = k == 0 ? 0 : 1; i <= TendonStepsPerSpan; i++)
            {
                var local = i <= 10 ? xc * i / 10 : xc + (span.Length - xc) * (i - 10) / 10;
                var rd = k == spans.Count - 1 && i == TendonStepsPerSpan ? 1 : (starts[k] + local) / length;
                var (x, y) = PlanAt(plan, parts, rd * length);
                var p = Fresh(drawingSeed[Math.Min(drawing.Count, drawingSeed.Count - 1)]);
                SetDouble(p.Field("X")!, x);
                SetDouble(p.Field("Y")!, y);
                SetDouble(p.Field("Z")!, SlabDefs.SpanZ(span, local));
                SetDouble(p.Field("RD")!, rd);
                drawing.Add(p);
            }
        }
        t.Field("Drawing")!.Items = drawing;
        t.Field("NumDrawing")!.Number = drawing.Count;

        var load = t.Field("Load")!;
        load.Field("Final")!.Number = final;
        load.Field("Transfer")!.Number = transfer;
        load.Field("JackFrom")!.Number = jackFrom;
        load.Field("LossType")!.Number = lossType;
        if (jack is null)
        {
            // W07: ETABS's own jacking and fixed losses, with the first prestress patterns (the caller names them).
            SetDouble(load.Field("Stress")!, TendonDefaultsKnM.Stress * stressUnit);
            SetDouble(load.Field("Fixed")!.Field("Stressing")!, TendonDefaultsKnM.Stressing * stressUnit);
            SetDouble(load.Field("Fixed")!.Field("LongTerm")!, TendonDefaultsKnM.LongTerm * stressUnit);
        }
        else
        {
            SetDouble(load.Field("Stress")!, jack.Stress);
            if (lossType == 1)
            {
                SetDouble(load.Field("Percent")!.Field("Stressing")!, loss!.Stressing);
                SetDouble(load.Field("Percent")!.Field("LongTerm")!, loss.LongTerm);
                // The fixed record keeps ETABS's defaults beside percentage losses (W06).
                SetDouble(load.Field("Fixed")!.Field("Stressing")!, TendonDefaultsKnM.Stressing * stressUnit);
                SetDouble(load.Field("Fixed")!.Field("LongTerm")!, TendonDefaultsKnM.LongTerm * stressUnit);
            }
            else if (lossType == 2)
            {
                SetDouble(load.Field("Fixed")!.Field("Stressing")!, loss!.Stressing);
                SetDouble(load.Field("Fixed")!.Field("LongTerm")!, loss.LongTerm);
            }
            else
            {
                var d = load.Field("Detailed")!;
                foreach (var (field, v) in new[] { ("Wobble", loss!.Wobble), ("Curvature", loss.Curvature), ("ElasticShort", loss.ElasticShortening), ("AnchorSlip", loss.AnchorSlip),
                    ("Creep", loss.Creep), ("Shrinkage", loss.Shrinkage), ("Relaxation", loss.Relaxation) })
                    SetDouble(d.Field(field)!, v);
            }
        }

        if (at >= 0) { tendons[at] = t; Changed(); return; }
        tendons.Add(t);
        // The joints list the tendon (object 12, its 1-based place) and stay user joints, as W01's 4788 and 4789 do.
        foreach (var j in ends.Distinct())
        {
            if (Connections(j).Types.Items is null)
            {
                var like = jointList.Select(Connections).FirstOrDefault(c => c.Types.Items is { Count: > 0 } && c.Numbers.Items is { Count: > 0 });
                if (like.Types is null) throw NoTemplate("a joint with something connected");
                var (types, numbers) = Connections(j);
                types.Items = []; numbers.Items = [];
                lonely.Add((j, like.Types.Items![0], like.Numbers.Items![0]));
            }
            Connect(j, TendonObject, tendons.Count);
        }
        Changed();
    }

    /// <summary>The plan place a distance along the tendon's straight segments.</summary>
    static (double X, double Y) PlanAt(List<(double X, double Y)> plan, List<double> parts, double s)
    {
        for (var i = 0; i < parts.Count; i++)
        {
            if (s <= parts[i] + 1e-12 || i == parts.Count - 1)
            {
                var f = Math.Clamp(s / parts[i], 0, 1);
                return (plan[i].X + f * (plan[i + 1].X - plan[i].X), plan[i].Y + f * (plan[i + 1].Y - plan[i].Y));
            }
            s -= parts[i];
        }
        return plan[0];
    }
}
