using System.Globalization;
using System.Text.RegularExpressions;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A tee or L with a Mirror tick in SAFE 22.7's and ETABS 23.2's file, which share the record (Ahmed 2026-12-23: build what waits for a save, so that it is right when it is
/// tested). SAFE 20.1's save shows where it keeps the ticks (EdbEdits.SafeShapes.cs), but the bytes of that place are laid out another way
/// in SAFE 22.7's record, and no file of it holds a tick. So the section goes in as a General section, whose record is known, with the
/// area, inertias, shear areas, moduli and offsets of the shape as it stands, mirrored: the analysis is that of the L or the tee. Its
/// Notes say what it stands for, and the Engine reads it back from them as long as the values are still the shape's.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>A Concrete Tee or L with its form's values, in the file's units; also what a General section of ours stands for.</summary>
    public sealed record StandIn(string Shape, double D, double B, double Tf, double Tw, double Tip, bool IgnoreFlange, bool Mirror2, bool Mirror3, bool Column)
    {
        const string Start = "CSI ProMax: ";
        static readonly Regex Written = new(@"(?:^|^(?<own>.*) \| )CSI ProMax: (?<shape>Concrete (?:L|Tee)) D=(?<d>\S+) B=(?<b>\S+) TF=(?<tf>\S+) TW=(?<tw>\S+) TIP=(?<tip>\S+) (?<type>Beam|Column)(?<i> IgnoreFlange)?(?<m2> Mirror2)?(?<m3> Mirror3)?$", RegexOptions.CultureInvariant);

        /// <summary>The words for it at the end of the section's Notes.</summary>
        public string Words => $"{Start}{Shape} D={N(D)} B={N(B)} TF={N(Tf)} TW={N(Tw)} TIP={N(Tip)} {(Column ? "Column" : "Beam")}{(IgnoreFlange ? " IgnoreFlange" : "")}{(Mirror2 ? " Mirror2" : "")}{(Mirror3 ? " Mirror3" : "")}";

        /// <summary>The Notes with these words after the engineer's own.</summary>
        public string After(string own) => own.Length == 0 ? Words : own + " | " + Words;

        /// <summary>The engineer's own part of a section's Notes.</summary>
        public static string Own(string notes) => Written.Match(notes) is { Success: true } m ? m.Groups["own"].Value : notes;

        public static StandIn? From(string notes)
        {
            if (Written.Match(notes) is not { Success: true } m) return null;
            double Of(string g) => double.TryParse(m.Groups[g].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
            var it = new StandIn(m.Groups["shape"].Value, Of("d"), Of("b"), Of("tf"), Of("tw"), Of("tip"), m.Groups["i"].Success, m.Groups["m2"].Success, m.Groups["m3"].Success, m.Groups["type"].Value == "Column");
            return TeeUnknown(it.Shape, it.D, it.B, it.Tf, it.Tw, it.Tip) is null ? it : null;
        }

        /// <summary>The values of the shape as it stands, by the fields of a General section.</summary>
        public Dictionary<string, double> Values(Func<(double X, double Y)[], bool, double, double> shear)
        {
            var at = TeeValues(Shape == "Concrete Tee", D, B, Tf, Tw, Tip, shear, Mirror2, Mirror3).ToDictionary(v => v.At, v => v.Value);
            var row = GeneralFields.Where(g => at.ContainsKey(g.At)).ToDictionary(g => g.Field, g => at[g.At]);
            if (IgnoreFlange) row["Area"] -= B * Tf; // as SAFE's own tee
            (row["t3"], row["t2"]) = (D, B);
            return row;
        }
    }

    /// <summary>What a section of the file stands for; null for any other, or once its values are no longer that shape's (changed in SAFE).</summary>
    public static StandIn? StandInOf(Value section)
    {
        if (section.Format is not (14 or 19) || section.Field("Shape")?.Number != GeneralShape || section.Items is not { Count: > 60 } s || StandIn.From(s[4].Text) is not { } it) return null;
        var row = it.Values((_, _, _) => 0);
        var size = Math.Max(it.D, it.B);
        foreach (var (field, power) in new[] { ("t3", 1), ("t2", 1), ("Area", 2), ("I33", 4), ("I22", 4), ("I23", 4), ("CGOffset2", 1), ("CGOffset3", 1) })
            if (Math.Abs(s[SectionAt(section, GeneralFields.First(g => g.Field == field).At)].Double - row[field]) > 1e-7 * Math.Pow(size, power)) return null;
        return it;
    }

    /// <summary>Adds the General section that stands for a tee or L with a Mirror tick. Its Notes are written with the other notes (EdbSave.NotesPlan).</summary>
    internal void AddSafeStandIn(string name, string like, string material, StandIn it)
    {
        var program = IsEtabsFile ? "ETABS" : "SAFE"; // ETABS itself
        var whose = program + "'s";
        var row = it.Values(OutlineShearArea);
        AddSafeGeneral(name, like, material, row.ToDictionary(x => x.Key, x => N(x.Value)), $"{it.Shape} {name}, mirrored, is in {whose} file as a General section with its stiffness, area and offsets: no save shows where this {program} keeps the Mirror tick. The Engine still opens it as a {it.Shape}. For its {(it.Column && IsEtabsFile ? "column" : "beam")} design, pick {it.Shape} in {whose} form");
        var section = FrameSectionRecord(name);
        if (section.Field("TimeDependent") is not { Items: { Count: > 1 } time }) return;
        // The notional size, as the tee's: twice the area over the outline's length. An L's outline is as long as its box; a tapered web's slope is left out.
        SetDouble(time[1], (it.B * it.Tf + (it.Tw + it.Tip) / 2 * (it.D - it.Tf)) / (it.D + it.B));
    }
}
