using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbModel
{
    internal sealed partial class Writer
    {
        /// <summary>A concrete tee or L of SAFE's own file (EdbEdits.SafeShapes.cs).</summary>
        bool SafeTee(Value f) => SafeFile && f.Field("Shape")!.Number is (EdbEdits.ConcreteTeeShape or EdbEdits.ConcreteLShape);

        /// <summary>The shape and sizes of a SAFE file's Concrete Tee, Concrete L or General section, or null for any other.</summary>
        List<string>? SafeShapeWords(Value f) =>
            SafeTee(f) ? ["SHAPE", Q(f.Field("Shape")!.Number == EdbEdits.ConcreteTeeShape ? "Concrete Tee" : "Concrete L"), "D", N(D(f, 12)), "B", N(D(f, 13)), "TF", N(D(f, 14)), "TW", N(D(f, 15))]
            : SafeFile && f.Field("Shape")!.Number == EdbEdits.GeneralShape ? ["SHAPE", Q("General")] : null;

        /// <summary>What the text of these sections has no words for, in the rows the Engine's forms keep it in: a General section's values, a web's thickness at its tip.</summary>
        internal void PutSafeShapes(StructuralModel m)
        {
            if (!SafeFile) return;
            foreach (var f in Records(s2, 2))
            {
                if (SafeShapeWords(f) is null || m.FrameSections.Find(x => x.Name == f.Field("Name")!.Text) is not { } section) continue;
                Dictionary<string, string> row = SafeTee(f) ? D(f, 16) == D(f, 15) ? [] : new() { ["twb"] = N(D(f, 16)) }
                    : EdbEdits.GeneralFields.ToDictionary(x => x.Field, x => N(D(f, EdbEdits.SectionAt(f, x.At))));
                if (row.Count > 0) (section.Tables ??= new(StringComparer.OrdinalIgnoreCase))[section.Shape] = [row];
            }
        }
    }
}
