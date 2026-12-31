using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A steel channel or tube as a frame section (single changes, 2026-12-23: "E-I made a channel", "made a tube", and SAFE's column
/// made a channel, refused). No save of a program shows one as a frame section, so each is said to be not proven. What they
/// are built from:
/// - the shape number, 2 for a channel and 6 for a tube: a section's I, angle, pipe, rectangle and circle (1, 4, 7, 8, 9) have
///   the numbers the file gives the same shapes drawn in Section Designer, where a channel is 2 and a tube 6 (SDALL);
/// - the values, by the rules that give ETABS's own for both shapes drawn alone (SdShapes: area, inertias, shear areas and
///   plastic moduli; the torsion constant within 0.5%), in the fields AddSteelSection and AddSteelAngle put them;
/// - a channel's shear centre and warping constant by the thin-walled formulas (each flange from the web's middle).
/// </summary>
public sealed partial class EdbEdits
{
    public const string SteelProfileDoubt = "no save of the program shows this shape as a frame section"; // SAFE's own; ETABS's are in SHAPES

    public void AddSteelProfile(string name, string like, string material, bool tube, double d, double b, double tf, double tw, double lengthM)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(x => x.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        // SAFE 20.1's older record holds the web twice, so every place after it is one later (AddSafe20SteelI).
        var older = Is(sibling, "FrameSection", 14);
        if (!older && !Is(sibling, "FrameSection", 19)) throw Refused($"a section like {like}, which is not of the proven format");
        var materials = Model.Section(PropertiesSection).Field("Materials")!.Items!;
        var mi = materials.FindIndex(m => m.Field("Name")?.Text == material);
        if (mi < 0) throw new InvalidDataException($"The model has no material {material}.");
        if (materials[mi].Field("Type")!.Number != SteelType) throw Refused($"a steel section in {material}, which is not a steel");
        if (SdShapes.SteelProfile(tube, d, b, tf, tw) is not { } shape) throw Refused($"a steel {(tube ? "tube" : "channel")} of sizes {N(d)} {N(b)} {N(tf)} {N(tw)}");
        var section = older ? Safe20Section(name, like, material, steel: true) : Fresh(sibling);
        if (!older) NoSource(section);
        var s = section.Items!;
        SetText(s[0], name);
        s[FrameSectionMaterial].Number = mi + 1;
        int At(int place) => older ? place + 1 : place;
        s[8].Number = tube ? 6 : 2;
        for (var k = 12; k <= At(32); k++) if (s[k].Kind == Kind.Double) SetDouble(s[k], 0);
        foreach (var (k, v) in new[] { (12, d), (13, b), (14, tf), (15, tw), (16, tw), (At(16), tw), (At(17), b), (At(18), tf) }) SetDouble(s[k], v);
        // The same lengths on every channel and tube ETABS made, and no bottom flange (SHAPES, 2026-12-31).
        if (!older) foreach (var (k, v) in new[] { (16, 0.2 / lengthM), (17, 0.0), (18, 0.15 / lengthM), (19, 0.02 / lengthM) }) SetDouble(s[k], v);
        if (!older && section.Field("TimeDependent")?.Items is [_, { Kind: Kind.Double } notional, ..]) SetDouble(notional, 1);
        var v0 = SdShapes.Work([shape], _ => 1);
        var (area, i33, i22) = (v0.Area, v0.I33, v0.I22);
        double centre = v0.X + b / 2, plastic = b / 2, shear = 0, warping = 0; // from the web's back; the tube is the same both ways
        if (!tube)
        {
            plastic = PlasticAxis(x => x <= tw ? d * x : d * tw + 2 * tf * (x - tw), area, b, centre);
            double flange = b - tw / 2, height = d - tf, all = 6 * flange * tf + height * tw;
            shear = b / 2 - (tw / 2 - 3 * flange * flange * tf / all);
            warping = tf * flange * flange * flange * height * height / 12 * (3 * flange * tf + 2 * height * tw) / all;
        }
        foreach (var (place, value) in new (int, double)[]
        {
            (27, b / 2 - centre), (29, b / 2 - plastic), (31, shear), (33, area), (34, area), (35, SdShapes.Torsion([shape], _ => 1)), (36, i33), (37, i22), (38, 0),
            (39, v0.As2), (40, v0.As3), (41, i33 / (d / 2)), (42, i33 / (d / 2)), (43, i22 / centre), (44, i22 / (b - centre)), (45, v0.Z33), (46, v0.Z22),
            (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, Math.Max(i33, i22)), (51, Math.Min(i33, i22)), (52, i33 >= i22 ? 90 : 0), (68, warping),
        }) if (s[At(place)].Kind == Kind.Double) SetDouble(s[At(place)], value);
        if (older)
        {
            // The sum of b t3 / 3 of the plates, as SAFE 20.1 gives its steel I; a tube's is its closed ring's.
            SetDouble(s[36], tube ? SdShapes.Torsion([shape], _ => 1) : (2 * b * tf * tf * tf + (d - tf) * tw * tw * tw) / 3);
            Safe20Outline(section, [.. shape.Outline.Select(p => (p.X + b / 2, p.Y + d / 2))], steel: true);
            section.Field("Rebars")!.Items = null;
            s[86].Number = 0;
        }
        else
        {
            DrawSteelOutline(section, lengthM); // EdbEdits.SteelOutlines.cs
            if (section.Field("Rebars") is { } rebars) { rebars.Items = null; s[90].Number = 0; }
        }
        section.Field("Color")!.Number = NewColour;
        sections.Add(section);
        if (older) NotProven($"steel {(tube ? "tube" : "channel")} {name}");
        Changed();
    }
}
