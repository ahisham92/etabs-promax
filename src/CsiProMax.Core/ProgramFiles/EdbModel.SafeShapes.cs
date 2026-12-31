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

        /// <summary>What ETABS's own .e2k says after a tee's or L's sizes (TL3 and TL4 of TEEL, 2026-12-23).</summary>
        List<string> EtabsFlangeWords(Value f)
        {
            var (two, three) = EdbEdits.MirrorsOf(f);
            return ["TWB", N(D(f, 16)), "IGNOREFLANGEAREA", Q(EdbEdits.FlangeIgnored(f) ? "Yes" : "No"), .. two ? ["MIRROR2", Q("Yes")] : Array.Empty<string>(), .. three ? ["MIRROR3", Q("Yes")] : Array.Empty<string>()];
        }

        /// <summary>The shape and sizes of a SAFE file's Concrete Tee or General section, or null for any other.</summary>
        List<string>? SafeShapeWords(Value f) =>
            SafeTee(f) || SafeEll(f) ? ["SHAPE", Q(SafeTee(f) ? "Concrete Tee" : "Concrete L"), "D", N(D(f, 12)), "B", N(D(f, 13)), "TF", N(D(f, 14)), "TW", N(D(f, 15)), .. SafeFile ? [] : EtabsFlangeWords(f)]
            : TeeFile(f) && f.Field("Shape")!.Number == EdbEdits.GeneralShape ? ["SHAPE", Q("General")] : null;

        /// <summary>A concrete section's automatic rigid zone, in the row its form keeps it in (EdbSave.RigidZone.cs).</summary>
        internal void PutRigidZones(StructuralModel m)
        {
            foreach (var f in Records(s2, 2))
            {
                if (EdbEdits.RigidZoneTick(f) is not { Number: not 0 } || m.FrameSections.Find(x => x.Name == f.Field("Name")!.Text) is not { } section) continue;
                if (!PropertyDefs.FrameExtraFields(section.Shape).Contains("RigidZone")) continue;
                var rows = (section.Tables ??= new(StringComparer.OrdinalIgnoreCase)).TryGetValue(section.Shape, out var had) && had.Count > 0 ? had : section.Tables[section.Shape] = [[]];
                rows[0]["RigidZone"] = "Yes";
            }
        }

        /// <summary>What the text of these sections has no words for, in the rows the Engine's forms keep it in: a General section's values, a tee's web at its tip and Ignore Flange.</summary>
        /// <summary>The file's user hinge properties as ETABS's text has them, and the frames with hinges the text leaves out; null with neither.</summary>
        internal FileHinges? HingesOfFile(Units units)
        {
            if (SafeFile) return null;
            var properties = (s6.Items?.ElementAtOrDefault(11)?.Items ?? []).Where(h => h.Class == "HingeProperty" && h.Field("Name")?.Text is { Length: > 0 })
                .Select(h => (h.Field("Name")!.Text!, h.Format == 3 ? EdbHingeText.Lines(n => Material(n) is { Length: > 0 } m ? m : null, h) : null)).ToList();
            var left = frames.Where(f => f.Items is { Count: > EdbEdits.FHinge } i && i[EdbEdits.FHinge].Field("Hinges")?.Items is { Count: > 0 } && EdbEdits.AutoHinges(i[EdbEdits.FHinge]) is null)
                .Select(f => $"{LineName(f)} at {Story(f.Field("Story")!.Number)}").ToList();
            return properties.Count + left.Count == 0 ? null : new(properties, left, units.Force, units.Length);
        }

        internal void PutSafeShapes(StructuralModel m)
        {
            foreach (var f in Records(s2, 2))
            {
                if (SafeShapeWords(f) is null || m.FrameSections.Find(x => x.Name == f.Field("Name")!.Text) is not { } section) continue;
                Dictionary<string, string> row = SafeTee(f) || SafeEll(f) ? new[] { ("MirrorAbt2", EdbEdits.MirrorsOf(f).Two ? "Yes" : ""), ("MirrorAbt3", EdbEdits.MirrorsOf(f).Three ? "Yes" : ""), ("twb", D(f, 16) == D(f, 15) ? "" : N(D(f, 16))), ("IgnoreFlangeArea", EdbEdits.FlangeIgnored(f) ? "Yes" : "") }.Where(x => x.Item2.Length > 0).ToDictionary(x => x.Item1, x => x.Item2)
                    : EdbEdits.GeneralFields.ToDictionary(x => x.Field, x => N(D(f, EdbEdits.SectionAt(f, x.At))));
                if (row.Count > 0) (section.Tables ??= new(StringComparer.OrdinalIgnoreCase))[section.Shape] = [row];
            }
        }
    }
}
