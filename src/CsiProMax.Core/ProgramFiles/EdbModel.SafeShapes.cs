using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbModel
{
    internal sealed partial class Writer
    {
        /// <summary>SAFE's file, or ETABS 23.2's, whose section record is SAFE 22.7's.</summary>
        bool TeeFile(Value f) => SafeFile || f.Format == 19 && program.Trim().StartsWith("ETABS", StringComparison.OrdinalIgnoreCase); // ETABS itself

        /// <summary>A concrete tee of SAFE's or ETABS's own file (EdbEdits.SafeShapes.cs).</summary>
        bool SafeTee(Value f) => TeeFile(f) && f.Field("Shape")!.Number == EdbEdits.ConcreteTeeShape && MaterialType(I(f, 6)) == 2;

        /// <summary>A concrete L of SAFE's own file (Ehab's safe20-sections-l-tee).</summary>
        bool SafeEll(Value f) => TeeFile(f) && f.Field("Shape")!.Number == EdbEdits.ConcreteLShape && MaterialType(I(f, 6)) == 2;

        /// <summary>The Concrete L or mirrored tee a General section of ours stands for (EdbEdits.SafeStandIn.cs).</summary>
        EdbEdits.StandIn? SafeStandIn(Value f) => TeeFile(f) && MaterialType(I(f, 6)) == 2 ? EdbEdits.StandInOf(f) : null;

        /// <summary>The shape and sizes of a SAFE file's Concrete Tee or General section, or null for any other.</summary>
        List<string>? SafeShapeWords(Value f) =>
            SafeTee(f) || SafeEll(f) ? ["SHAPE", Q(SafeTee(f) ? "Concrete Tee" : "Concrete L"), "D", N(D(f, 12)), "B", N(D(f, 13)), "TF", N(D(f, 14)), "TW", N(D(f, 15))]
            : SafeStandIn(f) is { } it ? ["SHAPE", Q(it.Shape), "D", N(it.D), "B", N(it.B), "TF", N(it.Tf), "TW", N(it.Tw)]
            : SafeFile && f.Field("Shape")!.Number == EdbEdits.GeneralShape ? ["SHAPE", Q("General")] : null;

        /// <summary>What the text of these sections has no words for, in the rows the Engine's forms keep it in: a General section's values, a tee's web at its tip and Ignore Flange.</summary>
        internal void PutSafeShapes(StructuralModel m)
        {
            foreach (var f in Records(s2, 2))
            {
                if (SafeShapeWords(f) is null || m.FrameSections.Find(x => x.Name == f.Field("Name")!.Text) is not { } section) continue;
                Dictionary<string, string> row = SafeTee(f) || SafeEll(f) ? new[] { ("MirrorAbt2", EdbEdits.MirrorsOf(f).Two ? "Yes" : ""), ("MirrorAbt3", EdbEdits.MirrorsOf(f).Three ? "Yes" : ""), ("twb", D(f, 16) == D(f, 15) ? "" : N(D(f, 16))), ("IgnoreFlangeArea", f.Field("TimeDependent")?.Field("Flange")?.Number == 1 ? "Yes" : "") }.Where(x => x.Item2.Length > 0).ToDictionary(x => x.Item1, x => x.Item2)
                    : SafeStandIn(f) is { } it ? new[] { ("twb", it.Tip == it.Tw ? "" : N(it.Tip)), ("IgnoreFlangeArea", it.IgnoreFlange ? "Yes" : ""), ("MirrorAbt2", it.Mirror2 ? "Yes" : ""), ("MirrorAbt3", it.Mirror3 ? "Yes" : "") }.Where(x => x.Item2.Length > 0).ToDictionary(x => x.Item1, x => x.Item2)
                    : EdbEdits.GeneralFields.ToDictionary(x => x.Field, x => N(D(f, EdbEdits.SectionAt(f, x.At))));
                if (row.Count > 0) (section.Tables ??= new(StringComparer.OrdinalIgnoreCase))[section.Shape] = [row];
            }
        }
    }
}
