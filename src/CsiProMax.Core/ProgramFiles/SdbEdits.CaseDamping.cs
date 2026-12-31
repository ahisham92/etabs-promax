using System.Buffers.Binary;
using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// Damping of a history or response spectrum case other than constant, and its overrides by mode, as SAP2000 26.3's saves W2 (on
// V1) and W3 (on V2) of the pile P01 keep them (Ahmed's PC, 2026-12-22).
public sealed partial class SdbEdits
{
    /// <summary>The kind of damping in the load application block (4 constant, 6 interpolated, and
    /// proportional: 1 given directly, 2 by period, 3 by frequency), and for a direct integration history its proportional one (the same 1 to 3; W11).</summary>
    /// <remarks>
    /// Specify As Period Ratio (Ahmed 2026-12-23, "try to find solutions without saves"): SAP2000 26 added a byte and a whole number
    /// after the damping record's 48 bytes (DDARRAY@2; its first format, in the older files, ends at the 48). They are 0 and 1 in
    /// a case without it, and 1 and the mode in CD1's CPM-NLD and CPM-LD (SAP2000 26.3 on Ahmed's PC, 2026-12-23). The two ratios go where the two frequencies go, turned over the same way (a period ratio T/Tm is one over the
    /// frequency ratio f/fm), and the coefficients stay what the case had, since they follow from the mode's period, which only the analysis finds.
    /// A modal history's and a direct history's additional modal damping are the same (NPQ10 M1 to M4, 2026-12-31).
    /// </remarks>
    const int DampingKind = 45, DirectDampingKind = 49;

    /// <summary>A case's damping: by frequency, or proportional to mass and stiffness, and by mode. Neither of the first two: constant.</summary>
    public sealed record CaseDamping(IReadOnlyList<(double Frequency, double Damping)> Interpolated, CaseDamping.Proportion? Proportional, IReadOnlyList<(int Mode, double Damping)> Overrides)
    {
        /// <summary>Mass and stiffness coefficients, and the two periods and dampings they come from when given so.</summary>
        public sealed record Proportion(double Mass, double Stiffness, double Period1 = 0, double Damping1 = 0, double Period2 = 0, double Damping2 = 0, bool ByFrequency = false, int RatioMode = 0)
        {
            /// <summary>The coefficients of damping <paramref name="d1"/> at period <paramref name="t1"/> and <paramref name="d2"/> at
            /// <paramref name="t2"/>, as W2's ACC-NLD has them (0.9 s 0.04, 0.2 s 0.05: 0.42432, 0.0027532).</summary>
            public static Proportion ByPeriod(double t1, double d1, double t2, double d2) => Between(1 / t1, d1, 1 / t2, d2) with { Period1 = t1, Period2 = t2, ByFrequency = false };

            /// <summary>By two ratios of a mode's period, or of its frequency: <see cref="RatioMode"/> is the mode, and the two periods
            /// are the period ratios. 0 is no ratio.</summary>
            public static Proportion ByRatio(int mode, double r1, double d1, double r2, double d2, bool frequency) =>
                new(0, 0, frequency ? 1 / r1 : r1, d1, frequency ? 1 / r2 : r2, d2, frequency, mode);

            /// <summary>The same from two frequencies (W11's CPM-NLD: 1.2 Hz 0.03, 6 Hz 0.06: 0.28274, 0.0029842). The two are kept as periods here.</summary>
            public static Proportion Between(double f1, double d1, double f2, double d2)
            {
                // In this order, to the last digit SAP2000 keeps.
                double w1 = 2 * Math.PI * f1, w2 = 2 * Math.PI * f2, over = w2 * w2 - w1 * w1;
                return new(2 * w1 * w2 * (d1 * w2 - d2 * w1) / over, 2 * (d2 * w2 - d1 * w1) / over, 1 / f1, d1, 1 / f2, d2, true);
            }
        }

        static bool Direct(int type) => type is 7 or 8;

        /// <summary>The type number the additional modal damping of a direct integration history goes by here: it is kept like a modal
        /// history's (the same block and lists) and has tables of its own. Every direct history of the saves has 0, no such damping, where a
        /// modal history has its kind, and 100, the frequency SAP2000's form starts with, beside it (W1, W2, W11). The same
        /// kinds count there: every one is in NPQ10's M3 and M4 (2026-12-31).</summary>
        internal const int Additional = 78;
        static string Prefix(int type) => type == 4 ? Spectrum : Direct(type) ? DirectHistory : ModalHistory;
        internal static string InterpolatedTable(int type) => type == Additional ? DirectHistory + "7 - MODAL INTERPOLATED DAMPING" : Prefix(type) + "3 - INTERPOLATED DAMPING";
        internal static string ProportionalTable(int type) => type == Additional ? DirectHistory + "6 - MODAL PROPORTIONAL DAMPING" : Direct(type) ? DirectHistory + "3 - VISCOUS PROPORTIONAL DAMPING" : Prefix(type) + "4 - PROPORTIONAL DAMPING";
        internal static string OverrideTable(int type) => type == Additional ? DirectHistory + "8 - MODAL DAMPING OVERRIDES" : Prefix(type) + "5 - DAMPING OVERRIDES";
        internal static bool IsTable(int type, string table) => type is >= 4 and <= 8 or Additional && (table.Equals(ProportionalTable(type), StringComparison.OrdinalIgnoreCase)
            || !Direct(type) && (table.Equals(InterpolatedTable(type), StringComparison.OrdinalIgnoreCase) || table.Equals(OverrideTable(type), StringComparison.OrdinalIgnoreCase)));

        /// <summary>What a case of the file has; null when its record is of another shape or its kind of damping is in no save.</summary>
        internal static CaseDamping? Of(Value c, bool additional = false)
        {
            var type = additional ? Additional : (int)c.Field("Type")!.Number;
            if (CaseBlock(c, "NonlinearDisp") is not { Bytes.Length: > DirectDampingKind + 4 } disp || c.Field("TargetForce") is not { } target
                || c.Field(Direct(type) ? "Damping2" : "Damping1")?.Items is not [{ Kind: Kind.Raw, Bytes.Length: 48 } p, ..]) return null;
            var kind = BitConverter.ToInt32(disp.Bytes, Direct(type) ? DirectDampingKind : DampingKind);
            double N(int at) => BitConverter.ToDouble(p.Bytes, at);
            if (Direct(type) ? kind is not (1 or 2 or 3) : kind is not (1 or 2 or 3 or 4 or 6)) return null;
            // By period or by frequency the record keeps the two frequencies; directly given ones of a direct history that are both 0 are none.
            var proportion = kind is 2 or 3 ? new Proportion(N(0), N(8), 1 / N(16), N(32), 1 / N(24), N(40), kind == 3, RatioOf(c.Field(Direct(type) ? "Damping2" : "Damping1")!))
                : kind == 1 && (!Direct(type) || N(0) != 0 || N(8) != 0) ? new Proportion(N(0), N(8)) : null;
            var at = kind == 6 && !Direct(type) ? (target.Field("Frequencies")?.Items ?? []).Select(f => (f.Field("Frequency")!.Double, f.Field("Damping")!.Double)).ToList() : [];
            return new(at, proportion, Direct(type) ? [] : (target.Field("Modes")?.Items ?? []).Select(m => ((int)m.Field("Mode")!.Number, m.Field("Damping")!.Double)).ToList());
        }

        static int RatioOf(Value record) => record.Items is [_, { Number: not 0 }, var mode, ..] ? (int)mode.Number : 0;

        /// <summary>The rows SAP2000 exports for it, by table.</summary>
        internal IEnumerable<(string Table, List<(string, string)[]> Rows)> Rows(int type)
        {
            static string S(double v) => v.ToString("R", CultureInfo.InvariantCulture);
            if (Interpolated.Count > 0) yield return (InterpolatedTable(type), Interpolated.Select(x => new[] { ("Frequency", S(x.Frequency)), ("Damping", S(x.Damping)) }).ToList());
            if (Proportional is { } p)
                yield return (ProportionalTable(type), [p.RatioMode > 0
                    ? [("SpecifyType", p.ByFrequency ? "Frequency Ratio" : "Period Ratio"), ("Ratio1", S(p.ByFrequency ? 1 / p.Period1 : p.Period1)), ("Damping1", S(p.Damping1)),
                        ("Ratio2", S(p.ByFrequency ? 1 / p.Period2 : p.Period2)), ("Damping2", S(p.Damping2)), ("Mode4Ratio", p.RatioMode.ToString(CultureInfo.InvariantCulture))]
                    : p.Period1 > 0
                    ? p.ByFrequency
                    ? [("SpecifyType", "Frequency"), ("MassCoeff", S(p.Mass)), ("StiffCoeff", S(p.Stiffness)), ("Frequency1", S(1 / p.Period1)), ("Damping1", S(p.Damping1)), ("Frequency2", S(1 / p.Period2)), ("Damping2", S(p.Damping2))]
                    : [("SpecifyType", "Period"), ("MassCoeff", S(p.Mass)), ("StiffCoeff", S(p.Stiffness)), ("Period1", S(p.Period1)), ("Damping1", S(p.Damping1)), ("Period2", S(p.Period2)), ("Damping2", S(p.Damping2))]
                    : [("SpecifyType", "Direct"), ("MassCoeff", S(p.Mass)), ("StiffCoeff", S(p.Stiffness))]]);
            if (Overrides.Count > 0) yield return (OverrideTable(type), Overrides.Select(x => new[] { ("Mode", x.Mode.ToString(CultureInfo.InvariantCulture)), ("Damping", S(x.Damping)) }).ToList());
        }
    }

    /// <summary>Sets a history's or response spectrum's damping; constant damping keeps the number the case has.</summary>
    /// <param name="additional">The additional modal damping of a direct integration history, not its viscous one.</param>
    /// <param name="modal">The modal load case the additional damping goes by.</param>
    public void SetCaseDamping(string name, CaseDamping damping, bool additional = false, string? modal = null)
    {
        Unlocked();
        var c = List("LoadCases").Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        var type = (int)c.Field("Type")!.Number;
        if (additional && type is not (7 or 8)) throw Refused($"additional modal damping of load case {name}, which is no direct integration history");
        var direct = type is 7 or 8 && !additional;
        if (type is < 4 or > 8) throw Refused($"damping of load case {name}, which is no history or response spectrum");
        if (damping.Interpolated.Count > 0 && damping.Proportional is not null) throw new ArgumentException($"Load case {name} has either interpolated or proportional damping.");
        if (direct && (damping.Interpolated.Count > 0 || damping.Overrides.Count > 0)) throw Refused($"load case {name} with damping by frequency or mode, a direct integration history");
        if (CaseBlock(c, "NonlinearDisp") is not { Bytes.Length: > DirectDampingKind + 4 } disp || c.Field("TargetForce") is not { } target
            || c.Field(direct ? "Damping2" : "Damping1")?.Items is not [{ Kind: Kind.Raw, Bytes.Length: 48 } block, ..]) throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        if (additional)
        {
            var place = modal is null ? 0 : List("LoadCases").FindIndex(x => x.Field("Name")?.Text == modal && x.Field("Type")!.Number == 3) + 1;
            if (place == 0) throw new InvalidDataException($"Load case {name}'s additional modal damping names no modal load case of the model ({modal}).");
            if (c.Items![6] is not { Kind: Kind.Raw, Bytes.Length: 13 } six) throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
            six.Bytes = (byte[])six.Bytes.Clone();
            BinaryPrimitives.WriteInt32LittleEndian(six.Bytes.AsSpan(4), place);
        }
        disp.Bytes = (byte[])disp.Bytes.Clone();
        block.Bytes = (byte[])block.Bytes.Clone();
        void Put(int at, double v) => BinaryPrimitives.WriteDoubleLittleEndian(block.Bytes.AsSpan(at), v);
        if (direct) BinaryPrimitives.WriteInt32LittleEndian(disp.Bytes.AsSpan(DirectDampingKind), ProportionalKind());
        else BinaryPrimitives.WriteInt32LittleEndian(disp.Bytes.AsSpan(DampingKind), damping.Interpolated.Count > 0 ? 6 : damping.Proportional is not null ? ProportionalKind() : 4);
        int ProportionalKind() => damping.Proportional is { Period1: > 0 } by ? by.ByFrequency ? 3 : 2 : 1;
        if (damping.Proportional is { } p)
        {
            // By ratios SAP2000 leaves a direct history's coefficients as the case had them (CD1, 2026-12-23), and makes a modal one's 0
            // (NPQ10 M1 to M4, 2026-12-31); it shows neither.
            if (p.RatioMode == 0) { Put(0, p.Mass); Put(8, p.Stiffness); }
            else if (!direct) { Put(0, 0); Put(8, 0); }
            if (p.Period1 > 0) { Put(16, 1 / p.Period1); Put(24, 1 / p.Period2); Put(32, p.Damping1); Put(40, p.Damping2); }
        }
        else { Put(0, 0); Put(8, 0); }
        var record = c.Field(direct ? "Damping2" : "Damping1")!;
        if (damping.Proportional is { RatioMode: > 0 } ratio)
        {
            if (record.Items is not [_, _, _]) throw Refused($"load case {name}'s damping as a ratio of a mode's period, which came with SAP2000 26");
            (record.Items[1].Number, record.Items[2].Number) = (1, ratio.RatioMode);
        }
        // Interpolated damping leaves the ratio's mark and mode where they are (NPQ10 M3 and M4, 2026-12-31).
        else if (damping.Interpolated.Count == 0 && record.Items is [_, { Number: not 0 }, _]) (record.Items[1].Number, record.Items[2].Number) = (0, 1);
        if (direct) return;
        void Fill(string list, string count, string cls, int items, Action<Value, int> set)
        {
            var l = target.Field(list) ?? throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
            l.Items = items == 0 ? null : Enumerable.Range(0, items).Select(i => { var r = Blank(cls, 1); set(r, i); return r; }).ToList();
            if (items == 0) l.Rows = l.Columns = 0; else Count(l);
            target.Field(count)!.Number = items;
        }
        var modes = damping.Overrides.OrderBy(x => x.Mode).ToList();
        var frequencies = damping.Interpolated.OrderBy(x => x.Frequency).ToList();
        Fill("Modes", "NumModes", "MDARRAY", modes.Count, (r, i) => { r.Field("Mode")!.Number = modes[i].Mode; SetDouble(r.Field("Damping")!, modes[i].Damping); });
        Fill("Frequencies", "NumFrequencies", "FDARRAY", frequencies.Count, (r, i) => { SetDouble(r.Field("Frequency")!, frequencies[i].Frequency); SetDouble(r.Field("Damping")!, frequencies[i].Damping); });
        OverridePlaces();
    }

    /// <summary>The number before the mode of each damping override is the place of the case it belongs to (W2's twelfth case has 12, W3's
    /// ninth 9, NPQ10's seventh 7), so it follows the case. The Engine wrote 12 for every case until 2026-12-31.</summary>
    void OverridePlaces()
    {
        var cases = List("LoadCases");
        for (var i = 0; i < cases.Count; i++)
            foreach (var r in cases[i].Field("TargetForce")?.Field("Modes")?.Items ?? [])
                if (r.Items is [{ Number: var n } first, ..] && n != i + 1) first.Number = i + 1;
    }

    /// <summary>Starts a case from the end of another (W1: ACC-FNA from CPM-FNA and ACC-NLD from CPM-NLD, the case's place from 1; null for
    /// zero): from a nonlinear one of its own kind, or from a nonlinear static case (W9: a linear static, a nonlinear static, both modal kinds,
    /// buckling and both direct histories from NL1).</summary>
    public void SetInitialCase(string name, string? initial)
    {
        Unlocked();
        var cases = List("LoadCases");
        var c = cases.Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        var place = initial is null ? 0 : cases.FindIndex(x => x.Field("Name")?.Text == initial) + 1;
        if (place == 0 && initial is not null) throw new InvalidDataException($"The model has no load case {initial}.");
        if (c.Items![6] is not { Kind: Kind.Raw, Bytes.Length: 13 } six) throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        if (place > 0 && cases[place - 1].Field("Type")!.Number is var t && c.Field("Type")!.Number is var own && !(t == own && own is 6 or 8 || t == 2 && own is 1 or 2 or 3 or 7 or 8 or 9 or 10 or 13 or 17)) throw Refused($"load case {name} starting from {initial}, which SAP2000 26.3's saves do not have (a nonlinear static case, or a nonlinear one of its own kind)");
        if (place > 0 && c.Field("Type")!.Number is 13 or 17) NotProven($"multi-step static case {name} starting from {initial}");
        six.Bytes = (byte[])six.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(six.Bytes, place);
        // A moving load case starts as the other linear cases do; no save shows one (Ahmed 2026-12-23: build what has no save).
        if (place > 0 && c.Field("Type")!.Number == 9) NotProven($"moving load case {name} starting from {initial}");
    }
}
