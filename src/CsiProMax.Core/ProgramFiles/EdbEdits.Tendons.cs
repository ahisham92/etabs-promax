using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Tendons (Draw > Draw Tendon) written into ETABS 23.2's own file, as ETABS saved W01 and W02 of request W on Ahmed's run
/// copy (2026-12-06): CPM-TEN, a reverse parabola jacked from both ends with fixed losses, and CPM-TEN2, a parabola jacked
/// from the I end with detailed losses, each through two points at the slab top of LVL 02-TOC with one span. A tendon is
/// the record ETABS saved (Seeds/records-etabs.txt) given the Engine's name, story, joints, plan, span, section, strands,
/// jacking and losses; what those saves did not show (three or more points, two or more spans, a bonded tendon, a jack at
/// the J end, percentage losses, no jacking) is refused by name until an ETABS save of it is read.
/// </summary>
public sealed partial class EdbEdits
{
    const int TendonObject = 12, TendonPoints = 21;

    /// <summary>Adds a tendon on a story through two of its joints (or puts the Engine's values on the tendon of that
    /// name), as ETABS 23.2 keeps one: its plan curve at the height <paramref name="datum"/>, a support of type None at
    /// each end, the span's heights as elevations, 21 drawing points along it and both joints' connected objects.</summary>
    public void SetTendon(string name, string story, IReadOnlyList<string> joints, double datum, IReadOnlyList<SlabDefs.TendonSpan> spans,
        string section, int strands, bool bonded, SlabDefs.TendonJack? jack, SlabDefs.TendonLoss? loss)
    {
        if (joints.Count != 2) throw Refused($"tendon {name} through {joints.Count} points; ETABS 23.2's saves W01/W02 show a tendon through two"); // ETABS itself
        if (spans.Count != 1) throw Refused($"tendon {name} with {spans.Count} spans; ETABS 23.2's saves W01/W02 show one span"); // ETABS itself
        if (bonded) throw Refused($"bonded tendon {name}; ETABS 23.2's saves W01/W02 show unbonded tendons only"); // ETABS itself
        if (jack is null || loss is null) throw Refused($"tendon {name} with no jacking or losses; ETABS 23.2's saves W01/W02 show tendons with both"); // ETABS itself
        var jackFrom = jack.End switch { "I" => 1, "Both" => 3, _ => 0 };
        if (jackFrom == 0) throw Refused($"tendon {name} jacked from the {jack.End} end; ETABS 23.2's saves show the I end and both ends"); // ETABS itself
        var lossType = loss.Method switch { "Fixed" => 2, "Detailed" => 3, _ => 0 };
        if (lossType == 0) throw Refused($"tendon {name} with {loss.Method} losses; ETABS 23.2's saves show fixed and detailed losses"); // ETABS itself
        var span = spans[0];
        var spanType = Array.IndexOf(EdbModel.TendonSpanTypes, span.Type);
        if (spanType <= 0) throw Refused($"tendon {name} with a {span.Type} span; ETABS 23.2's saves show a parabola and a reverse parabola"); // ETABS itself
        if (strands < 1) throw Refused($"tendon {name} with {strands} strands");

        var stories = Stories();
        var storyPlace = stories.FindIndex(s => s.Field("Name")!.Text == story) + 1;
        if (storyPlace == 0) throw new InvalidDataException($"The model has no story {story}.");
        var jointList = List(ObjectsSection, JointList, "joints");
        var ends = joints.Select(j => Find(jointList, JName, j, "joint", "Joint", 8)).ToList();
        if (ends[0] == ends[1]) throw Refused($"tendon {name} from a joint to itself");
        foreach (var j in ends)
            if (j.Items![JStory].Number != storyPlace) throw Refused($"tendon {name} through joint {j.Items[JName].Text}, which is not on story {story}");
        double x1 = ends[0].Items![JX].Double, y1 = ends[0].Items![JY].Double, x2 = ends[1].Items![JX].Double, y2 = ends[1].Items![JY].Double;
        var length = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        if (length <= 0) throw Refused($"tendon {name} of no length");
        if (Math.Abs(span.Length - length) > 1e-6 * Math.Max(1, length)) throw Refused($"tendon {name}'s span of {N(span.Length)} on a tendon {N(length)} long");
        var sectionPlace = PropertyList("Tendons", "the tendon section list").FindIndex(t => t.Field("Name")?.Text == section) + 1;
        if (sectionPlace == 0) throw new InvalidDataException($"The model has no tendon section {section}.");
        var (final, transfer) = (PatternIndex(jack.FinalPattern), PatternIndex(jack.TransferPattern));

        // The list: none at all in a model with no tendon (W00), a list once ETABS has one (W01).
        var holder = Model.Section(ObjectsSection).Items is { Count: > EdbModel.TendonList } s4 && s4[EdbModel.TendonList].Kind == Kind.List
            ? s4[EdbModel.TendonList] : throw new InvalidDataException($"Section {ObjectsSection} has no list of tendons where the program keeps it.");
        holder.Items ??= [];
        var tendons = holder.Items;
        var at = tendons.FindIndex(t => t.Field("Name")?.Text == name);
        if (at >= 0 && tendons[at].Field("Story")!.Number != storyPlace) throw Refused($"a second tendon named {name}");
        if (at >= 0 && !(tendons[at].Field("Joints")!.Items ?? []).Select(v => v.Number).SequenceEqual(ends.Select(e => (long)jointList.IndexOf(e) + 1)))
            throw Refused($"tendon {name} moved to other points; ETABS 23.2's saves show a tendon added"); // ETABS itself

        // The record ETABS saved with the same losses: it holds that method's values and the other methods' defaults.
        var t = SeedRecord("S_TendonObject@4", loss.Method);
        if (!Is(t, "S_TendonObject", 4)) throw NoTemplate("a tendon");
        SetText(t.Field("Name")!, name);
        t.Field("Story")!.Number = storyPlace;
        t.Field("Bonded")!.Number = 0;
        SetDouble(t.Field("Length")!, length);
        t.Field("Strands")!.Number = strands;
        t.Field("Section")!.Number = sectionPlace;
        SetInts(t.Field("Joints")!, jointList.IndexOf(ends[0]) + 1, jointList.IndexOf(ends[1]) + 1);
        if (t.Field("Curves")!.Items is not [{ Class: "CurveData" } curve]) throw NoTemplate("a tendon's plan curve");
        StraightCurve(curve, x1, y1, datum, x2, y2, datum);
        if (t.Field("Spans")!.Items is not [{ Class: "S_TendonSpan" } sp]) throw NoTemplate("a tendon's span");
        sp.Items![0].Number = spanType;
        foreach (var (field, v) in new[] { ("L", length), ("A", span.A), ("B", span.B), ("C", span.C), ("ZL", span.ZL), ("ZC", span.ZC), ("ZR", span.ZR) })
            SetDouble(sp.Field(field)!, v);
        if (t.Field("Supports")!.Items is not [{ Class: "S_TendonSupport" }, { Class: "S_TendonSupport" }]) throw NoTemplate("a tendon's two supports");
        // 21 drawing points, a twentieth of the tendon apart: plan place, height on the span, distance as a fraction (W01/W02).
        if (t.Field("Drawing")!.Items is not { Count: TendonPoints } drawing || t.Field("NumDrawing")!.Number != TendonPoints) throw NoTemplate("a tendon's drawing points");
        for (var k = 0; k < TendonPoints; k++)
        {
            // Ten steps from the left end to the low point and ten on to the right end, each a tenth of that part, as
            // ETABS put them (W02: 0.1 x 6 = 0.6000000000000001 on the left, 6 + 0.1 x 6 = 6.6 on the right).
            var rd = k / 20.0;
            var xc = span.C * length;
            var s = k <= 10 ? k / 10.0 * xc : xc + (k - 10) / 10.0 * (length - xc);
            var p = drawing[k];
            SetDouble(p.Field("X")!, x1 + s * ((x2 - x1) / length));
            SetDouble(p.Field("Y")!, y1 + s * ((y2 - y1) / length));
            SetDouble(p.Field("Z")!, SlabDefs.SpanZ(span with { Length = length }, s));
            SetDouble(p.Field("RD")!, rd);
        }
        var load = t.Field("Load")!;
        load.Field("Final")!.Number = final;
        load.Field("Transfer")!.Number = transfer;
        SetDouble(load.Field("Stress")!, jack.Stress);
        load.Field("JackFrom")!.Number = jackFrom;
        load.Field("LossType")!.Number = lossType;
        if (lossType == 2)
        {
            SetDouble(load.Field("Fixed")!.Field("Stressing")!, loss.Stressing);
            SetDouble(load.Field("Fixed")!.Field("LongTerm")!, loss.LongTerm);
        }
        else
        {
            var d = load.Field("Detailed")!;
            foreach (var (field, v) in new[] { ("Wobble", loss.Wobble), ("Curvature", loss.Curvature), ("ElasticShort", loss.ElasticShortening), ("AnchorSlip", loss.AnchorSlip),
                ("Creep", loss.Creep), ("Shrinkage", loss.Shrinkage), ("Relaxation", loss.Relaxation) })
                SetDouble(d.Field(field)!, v);
        }

        if (at >= 0) { tendons[at] = t; Changed(); return; }
        tendons.Add(t);
        // The joints list the tendon (object 12, its 1-based place) and stay user joints, as W01's 4788 and 4789 do.
        foreach (var j in ends)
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
}
