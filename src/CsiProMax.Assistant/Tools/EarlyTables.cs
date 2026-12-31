using System.Globalization;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The whole building's first tables made from the result files alone, for the results shown before the program answers
/// (<see cref="EarlyResults"/>): the base reactions (every joint's reaction, and its moment about the origin at the base's level), the modes'
/// periods and participating masses (the program's own numbers, which it keeps in those files) and each story's
/// largest drift. Every one is said to be not proven yet, and the program's own table takes its place when it is read.
///
/// Checked against ETABS 23.2's own tables of the small models m1 to m5 (Ahmed 2026-12-30, "check things for remaining
/// results without PC"): the base reactions, periods and masses are the same to the last digit written, and so is each
/// drift ETABS lists, in the direction it lists it. A drift of nothing but rounding, which ETABS lists now and then as 0, is left out.
/// Spectra, several steps and nonlinear cases are left to the program.
///
/// The large building of the same night gave the joints a story's drift is of (<see cref="Upright"/>); with them its story drifts are
/// ETABS's too, held against its displacements and tables of Dead and twelve modes (2026-12-31, worked out from the run's files).
/// </summary>
internal static class EarlyTables
{
    /// <summary>
    /// The top of a column, a brace or a wall, whose drift ETABS lists, in the units shown. Its drift is against the joint with its label
    /// (the same place in plan) in the next story; where there is none, against the lower end of the frame, wherever that is: a leaning
    /// one's, or a column's that passes a story. A wall that passes a story has none. Every one of the large building's 1,186 rows of
    /// "Joint Drifts" is found this way, and no other (2026-12-31).
    /// </summary>
    internal sealed record Upright((double X, double Y, double Z) Top, (double X, double Y, double Z)? Low);

    /// <summary>The tops of a model's columns, braces and walls.</summary>
    internal static List<Upright> Uprights(ICsiLink link)
    {
        const double level = 0.01; // of any length: less than this apart is one level
        var tops = new List<Upright>();
        foreach (var f in link.Frames())
        {
            var (a, b) = ((f.X1, f.Y1, f.Z1), (f.X2, f.Y2, f.Z2));
            if (Math.Abs(f.Z1 - f.Z2) > level) tops.Add(f.Z1 > f.Z2 ? new(a, b) : new(b, a));
        }
        foreach (var w in link.Areas().Where(a => a.Kind == "wall" && a.Corners.Count > 0))
        {
            var low = w.Corners.Min(c => c.Z);
            foreach (var c in w.Corners.Where(c => c.Z > low + level)) tops.Add(new(c, null));
        }
        return tops;
    }

    /// <summary>The modes ETABS lists in its tables of forces and drifts, however many the case has.</summary>
    private const int ModesListed = 12;

    /// <summary>The tables, with the program's names for them and their fields.</summary>
    /// <param name="edb">The model file beside which the result files are.</param>
    /// <param name="force">What one unit of the files' force is in the units shown.</param>
    /// <param name="length">The same for a length.</param>
    /// <param name="stories">Each story's name and level, from the top down, in the units shown, with the base last; empty when the program has none.</param>
    /// <param name="label">A joint's label from where it stands in plan, in the units shown.</param>
    /// <param name="combos">The model's combinations, for the story drifts of those that only add load cases.</param>
    /// <param name="ritz">The modal cases with Ritz vectors, which ETABS names so.</param>
    /// <param name="uprights">The tops of the columns, braces and walls (<see cref="Uprights"/>); null for every joint with one straight below.</param>
    internal static List<(string Name, TableData Data)> Make(string edb, CsiProgram program, IReadOnlyList<string> cases, double force, double length, IReadOnlyList<(string Name, double Z)> stories, Func<double, double, string?>? label = null, IReadOnlyDictionary<string, Combos.Def>? combos = null, IReadOnlySet<string>? ritz = null, IReadOnlyList<Upright>? uprights = null)
    {
        var tables = new List<(string, TableData)>();
        using var y = YJointResults.Open(edb, out _);
        if (y is null) return tables;
        var sap = program.Key == CsiProgram.Sap2000.Key;
        // the files write a case's name in capitals: the rows carry the model's own
        var called = new Dictionary<CsiProMax.ProgramFiles.RunCase, string>();
        foreach (var name in cases) if (y.Case(name) is { HasResults: true } c) called.TryAdd(c, name);
        var known = called.Keys.ToList();
        var linear = known.Where(c => c.Kind is CsiProMax.ProgramFiles.RunCaseKind.LinearStatic or CsiProMax.ProgramFiles.RunCaseKind.LinearMultiStep or CsiProMax.ProgramFiles.RunCaseKind.Modal).ToList();
        string F(double v) => (Math.Abs(v) < 5e-5 ? 0 : Math.Round(v, 4)).ToString("G10", CultureInfo.InvariantCulture);
        string Type(CsiProMax.ProgramFiles.RunCase c) => c.Kind switch { CsiProMax.ProgramFiles.RunCaseKind.Modal => sap ? "LinModal" : ritz?.Contains(called[c]) == true ? "LinModRitz" : "LinModEigen", CsiProMax.ProgramFiles.RunCaseKind.LinearMultiStep => "LinMSStat", _ => "LinStatic" };

        // ETABS takes the moments about the base's level (the large building of 2026-12-30, whose base is at -10.35), SAP2000 about the origin
        var level = sap || stories.Count == 0 ? 0 : stories[^1].Z;
        var z = Math.Round(level, 5).ToString("G10", CultureInfo.InvariantCulture);
        var reactions = new List<string[]>();
        foreach (var c in linear)
        {
            double[]? max = null, min = null;
            for (var s = 0; s < (c.Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal && !sap ? Math.Min(c.Steps, ModesListed) : c.Steps); s++)
            {
                if (y.GetBaseReaction(c, s) is not { } r) { max = null; break; }
                for (var k = 0; k < 6; k++) r[k] *= k < 3 ? force : force * length;
                (r[3], r[4]) = (r[3] + level * r[1], r[4] - level * r[0]);
                if (c.Kind == CsiProMax.ProgramFiles.RunCaseKind.LinearMultiStep)
                {
                    max = max is null ? r : max.Zip(r, Math.Max).ToArray();
                    min = min is null ? r : min.Zip(r, Math.Min).ToArray();
                }
                else reactions.Add([called[c], Type(c), c.Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal ? "Mode" : "", c.Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal ? (s + 1).ToString(CultureInfo.InvariantCulture) : "", .. r.Select(F), "0", "0", z]);
            }
            // ETABS calls a case of several steps LinStatic in this one table (the large building's Run of 2026-12-31)
            if (max is not null && min is not null) foreach (var (step, r) in new[] { ("Max", max), ("Min", min) }) reactions.Add([called[c], sap ? Type(c) : "LinStatic", step, "", .. r.Select(F), "0", "0", z]);
        }
        if (reactions.Count > 0)
            tables.Add(("Base Reactions", new(sap ? ["OutputCase", "CaseType", "StepType", "StepNum", "GlobalFX", "GlobalFY", "GlobalFZ", "GlobalMX", "GlobalMY", "GlobalMZ", "GlobalX", "GlobalY", "GlobalZ"]
                : ["OutputCase", "CaseType", "StepType", "StepNumber", "FX", "FY", "FZ", "MX", "MY", "MZ", "X", "Y", "Z"], reactions)));

        List<string[]> periods = [], masses = [];
        foreach (var c in linear.Where(c => c.Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal))
        {
            if (y.GetModal(c) is not { } modal || modal.Modes.Any(m => !double.IsFinite(m.Period))) continue;
            foreach (var m in modal.Modes)
            {
                var n = m.Mode.ToString(CultureInfo.InvariantCulture);
                string[] name = sap ? [called[c], "Mode", n] : [called[c], n];
                string N(double v, int digits) => Math.Round(v, digits).ToString("G12", CultureInfo.InvariantCulture);
                periods.Add([.. name, N(m.Period, 3), N(m.Frequency, 3), N(m.CircularFrequency, 4), N(m.Eigenvalue, 4)]);
                if (modal.FromProgram) masses.Add([.. name, N(m.Period, 3), .. m.Ratio.Take(3).Concat(m.Sum.Take(3)).Concat(m.Ratio.Skip(3)).Concat(m.Sum.Skip(3)).Select(v => N(v, 4))]);
            }
        }
        string[] mode = sap ? ["OutputCase", "StepType", "StepNum"] : ["Case", "Mode"];
        if (masses.Count > 0) tables.Add(("Modal Participating Mass Ratios", new([.. mode, "Period", "UX", "UY", "UZ", "SumUX", "SumUY", "SumUZ", "RX", "RY", "RZ", "SumRX", "SumRY", "SumRZ"], masses)));
        if (periods.Count > 0) tables.Add(("Modal Periods And Frequencies", new([.. mode, "Period", "Frequency", "CircFreq", "Eigenvalue"], periods)));
        if (stories.Count > 1 && Drifts() is { Drifts.Count: > 0 } made)
        {
            string[] head = ["Story", "OutputCase", "CaseType", "StepType", "StepNumber", "Direction"];
            tables.Add(("Story Drifts", new([.. head, "Drift", "Label", "X", "Y", "Z"], made.Drifts)));
            tables.Add(("Story Max Over Avg Drifts", new([.. head, "Max Drift", "Avg Drift", "Ratio"], made.Averages)));
        }
        if (!sap && stories.Count > 1) { tables.AddRange(LinkTables()); tables.AddRange(PanelZones()); }
        return tables;

        // The panel zones' forces and deformations in ETABS's two tables (Ahmed 2026-12-31, "everything he has"): each is a link the program makes
        // at the joint, from the joint to one of its own beside it. The linear cases and modes, as for the drawn links.
        List<(string, TableData)> PanelZones()
        {
            if (y.Links is not { } all) return [];
            var zones = all.Select((l, k) => (Link: l, At: k)).Where(l => l.Link is { Hinge: 0, Axes.Length: > 0 } z && z.Name.StartsWith('~') && !y.Joints[z.I].Name.StartsWith('~') && y.Joints[z.J].Name.StartsWith('~')
                && Math.Abs(y.Joints[z.I].X - y.Joints[z.J].X) + Math.Abs(y.Joints[z.I].Y - y.Joints[z.J].Y) + Math.Abs(y.Joints[z.I].Z - y.Joints[z.J].Z) < 1e-6)
                .OrderBy(l => y.Joints[l.Link.I].Name.Length).ThenBy(l => y.Joints[l.Link.I].Name, StringComparer.Ordinal).ToList();
            List<string[]> forces = [], moved = [];
            string D(double v) => (Math.Abs(v) < 5e-7 ? 0 : Math.Round(v, 6)).ToString("G10", CultureInfo.InvariantCulture);
            foreach (var (link, at) in zones)
            {
                var joint = y.Joints[link.I];
                var story = stories.FirstOrDefault(t => Math.Abs(t.Z - joint.Z * length) <= 1e-3 * Math.Max(1, length)).Name;
                if (story is null || label?.Invoke(joint.X * length, joint.Y * length) is not { } called1) return [];
                foreach (var c in linear.Where(c => c.Kind != CsiProMax.ProgramFiles.RunCaseKind.LinearMultiStep))
                {
                    var modal = c.Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal;
                    for (var s = 0; s < (modal ? Math.Min(c.Steps, ModesListed) : c.Steps); s++)
                    {
                        if (y.GetLinkForces(c, s) is not { } f || y.GetLinkDeformations(c, s) is not { } d) return [];
                        string[] of = [story, called1, joint.Name, called[c], Type(c), modal ? "Mode" : "", modal ? (s + 1).ToString(CultureInfo.InvariantCulture) : ""];
                        foreach (var (end, v) in new[] { ("I-End", f[at].I), ("J-End", f[at].J) }) forces.Add([.. of, end, .. v.Select((x, q) => F(x * (q < 3 ? force : force * length)))]);
                        moved.Add([.. of, .. d[at].Select((x, q) => D(q < 3 ? x * length : x))]);
                    }
                }
            }
            if (forces.Count == 0) return [];
            string[] head = ["Story", "Joint", "UniqueName", "OutputCase", "CaseType", "StepType", "StepNumber"];
            return [("Element Forces - Panel Zones", new([.. head, "Location", "P", "V2", "V3", "T", "M2", "M3"], forces)), ("Element Deformations - Panel Zones", new([.. head, "U1", "U2", "U3", "R1", "R2", "R3"], moved))];
        }

        // The drawn links' forces, joint forces and deformations in ETABS's three tables (Ahmed 2026-12-31): the linear cases and modes; the
        // nonlinear ones and the combinations come with the program's own tables. SAP2000's have not been compared yet.
        List<(string, TableData)> LinkTables()
        {
            if (y.Links is not { } all) return [];
            var drawn = all.Select((l, k) => (Link: l, At: k)).Where(l => !l.Link.Name.StartsWith('~')).OrderBy(l => l.Link.Name, StringComparer.OrdinalIgnoreCase).ToList();
            List<(int Link, int Case, string[] Row)> forces = [], joints = [], moved = [];
            // a link is of the story its higher end is on, or in
            string StoryOf(CsiProMax.ProgramFiles.SolvedMembers.Link l)
            {
                var top = Math.Max(y.Joints[l.I].Z, y.Joints[l.J].Z) * length;
                for (var i = stories.Count - 1; i > 0; i--) if (i < stories.Count - 1 && stories[i].Z >= top - 1e-3 * Math.Max(1, length)) return stories[i].Name;
                return stories[0].Name;
            }
            string D(double v) => (Math.Abs(v) < 5e-7 ? 0 : Math.Round(v, 6)).ToString("G10", CultureInfo.InvariantCulture);
            for (var n = 0; n < linear.Count; n++)
            {
                var c = linear[n];
                if (c.Kind == CsiProMax.ProgramFiles.RunCaseKind.LinearMultiStep) continue;
                var modal = c.Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal;
                for (var s = 0; s < (modal ? Math.Min(c.Steps, ModesListed) : c.Steps); s++)
                {
                    if (y.GetLinkForces(c, s) is not { } f || y.GetLinkJointForces(c, s) is not { } on || y.GetLinkDeformations(c, s) is not { } d) return [];
                    for (var k = 0; k < drawn.Count; k++)
                    {
                        var (link, at) = drawn[k];
                        string[] of = [StoryOf(link), link.Name, link.Name], step = [called[c], Type(c), modal ? "Mode" : "", modal ? (s + 1).ToString(CultureInfo.InvariantCulture) : ""];
                        IEnumerable<string> Six(IEnumerable<double> v) => v.Select((x, q) => F(x * (q < 3 ? force : force * length)));
                        forces.Add((k, n, [.. of, .. step, "I-End", .. Six(f[at].I)]));
                        forces.Add((k, n, [.. of, .. step, "J-End", .. Six(f[at].J)]));
                        joints.Add((k, n, [.. of, y.Joints[link.I].Name, .. step, .. Six(on[at].Take(6))]));
                        joints.Add((k, n, [.. of, y.Joints[link.J].Name, .. step, .. Six(on[at].Skip(6))]));
                        moved.Add((k, n, [.. of, .. step, .. d[at].Select((x, q) => D(q < 3 ? x * length : x))]));
                    }
                }
            }
            if (forces.Count == 0) return [];
            static List<string[]> Sorted(List<(int Link, int Case, string[] Row)> rows) => [.. rows.OrderBy(r => r.Link).ThenBy(r => r.Case).Select(r => r.Row)];
            string[] who = ["Story", "UniqueName", "LinkElm"], when = ["OutputCase", "CaseType", "StepType", "StepNumber"];
            return
            [
                ("Element Forces - Links", new([.. who, .. when, "Location", "P", "V2", "V3", "T", "M2", "M3"], Sorted(forces))),
                ("Element Joint Forces - Links", new([.. who, "Joint", .. when, "F1", "F2", "F3", "M1", "M2", "M3"], Sorted(joints))),
                ("Element Deformations - Links", new([.. who, .. when, "U1", "U2", "U3", "R1", "R2", "R3"], Sorted(moved))),
            ];
        }

        (List<string[]> Drifts, List<string[]> Averages) Drifts()
        {
            // The model's own joints at each story's level, each with the one straight below at the next: joints one above the other have one label.
            const double near = 1e-3;
            var at = new Dictionary<(long, long, int), CsiProMax.ProgramFiles.RunJoint>();
            int Level(double z) { for (var i = 0; i < stories.Count; i++) if (Math.Abs(stories[i].Z / length - z) <= near * Math.Max(1, 1 / length)) return i; return -1; }
            var step = near * Math.Max(1, 1 / length);
            // One label is one place to the digit: ETABS gave a wall's top and a base joint 0.4 mm beside it two labels, so that top has no drift,
            // while it moved 13 averages of the large building's lowest story here (its Run of 2026-12-31).
            (long, long, int) Key(CsiProMax.ProgramFiles.RunJoint j, int level) => ((long)Math.Round(j.X / step * 10), (long)Math.Round(j.Y / step * 10), level);
            var own = y.Joints.Where(j => !j.Name.StartsWith('~')).Select(j => (Joint: j, Level: Level(j.Z))).Where(j => j.Level >= 0).ToList();
            foreach (var (j, level) in own) at.TryAdd(Key(j, level), j);
            // a joint anywhere, for the lower end of a leaning frame, which need not stand at a story's level
            (long, long, long) Spot(double px, double py, double pz) => ((long)Math.Round(px / step), (long)Math.Round(py / step), (long)Math.Round(pz / step));
            var spots = new Dictionary<(long, long, long), CsiProMax.ProgramFiles.RunJoint>();
            foreach (var j in y.Joints.Where(j => !j.Name.StartsWith('~'))) spots.TryAdd(Spot(j.X, j.Y, j.Z), j);
            var tops = uprights?.GroupBy(u => Spot(u.Top.X / length, u.Top.Y / length, u.Top.Z / length)).ToDictionary(g => g.Key, g => g.Where(u => u.Low is not null).OrderBy(u => u.Low!.Value.Z).Select(u => u.Low).FirstOrDefault());
            CsiProMax.ProgramFiles.RunJoint? Under(CsiProMax.ProgramFiles.RunJoint j, int level)
            {
                (double X, double Y, double Z)? low = null;
                if (level + 1 >= stories.Count || tops is not null && !tops.TryGetValue(Spot(j.X, j.Y, j.Z), out low)) return null;
                if (at.TryGetValue(Key(j, level + 1), out var straight)) return straight;
                return low is { } l && spots.TryGetValue(Spot(l.X / length, l.Y / length, l.Z / length), out var end) ? end : null;
            }
            double High(int level) => (stories[level].Z - stories[level + 1].Z) / length;
            var pairs = own.Select(j => (j.Joint, j.Level, Below: Under(j.Joint, j.Level)!)).Where(j => j.Below is not null).GroupBy(j => j.Level).OrderBy(g => g.Key).Select(g => (Story: g.Key, Joints: g.ToList())).ToList();
            var of = new List<(int Story, int Case, int Step, int Direction, string[] Drift, string[] Average)>();
            string[] both = ["X", "Y"];
            // One step's rows (Ahmed 2026-12-30, the rule read from ETABS 23.2's own tables of five models): at each story the largest drift each way
            // and half of the largest and smallest movement together, the "average". Of the two directions one whose average is under a tenth of the
            // other's is not listed; both are when neither has one (a floor that only turns or spreads).
            void Rows(int order, int s, string name, string type, string stepType, string stepNumber, Func<int, int, double> moved)
            {
                var n = 0;
                foreach (var (story, joints) in pairs)
                {
                    var max = new[] { double.MinValue, double.MinValue }; var min = new[] { double.MaxValue, double.MaxValue }; var where = new int[2];
                    for (var j = 0; j < joints.Count; j++, n++)
                        for (var d = 0; d < 2; d++)
                        {
                            var v = moved(n, d);
                            if (Math.Abs(v) > Math.Max(Math.Abs(max[d] == double.MinValue ? 0 : max[d]), Math.Abs(min[d] == double.MaxValue ? 0 : min[d]))) where[d] = j;
                            max[d] = Math.Max(max[d], v); min[d] = Math.Min(min[d], v);
                        }
                    double Most(int d) => Math.Max(Math.Abs(max[d]), Math.Abs(min[d]));
                    // what is left of adding numbers that are each other's opposite is no average
                    var noise = 1e-6 * Math.Max(Most(0), Most(1));
                    double Average(int d) => Math.Abs(max[d] + min[d]) / 2 is var a && a > noise ? a : 0;
                    for (var d = 0; d < 2; d++)
                    {
                        if (Most(d) <= noise * 1e-3 || Average(d) < Average(1 - d) / 10) continue;
                        var joint = joints[where[d]].Joint; var drift = Most(d) / High(story);
                        string[] head = [stories[story].Name, name, type, stepType, stepNumber, both[d]];
                        of.Add((story, order, s, d, [.. head, (drift < 1e-6 ? drift : Math.Round(drift, 6)).ToString("G4", CultureInfo.InvariantCulture),
                                label?.Invoke(joint.X * length, joint.Y * length) ?? joint.Name, .. new[] { joint.X, joint.Y, joint.Z }.Select(v => Math.Round(v * length, 4).ToString("G10", CultureInfo.InvariantCulture))],
                            [.. head, .. new[] { Most(d) * length, Average(d) * length }.Select(v => Math.Round(v, 6).ToString("G7", CultureInfo.InvariantCulture)), Average(d) > 0 ? Math.Round(Most(d) / Average(d), 3).ToString("G7", CultureInfo.InvariantCulture) : ""]));
                    }
                }
            }
            var flat = pairs.SelectMany(p => p.Joints).ToList();
            var kept = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase); // of each linear static case, for the combinations
            for (var c = 0; c < linear.Count; c++)
            {
                if (linear[c].Kind == CsiProMax.ProgramFiles.RunCaseKind.LinearMultiStep) continue; // ETABS lists the largest and smallest of each direction by a rule of its own not seen yet
                for (var s = 0; s < Math.Min(linear[c].Steps, ModesListed); s++)
                {
                    if (y.GetDisplacements(linear[c], s) is not { } u) break;
                    var moved = new double[flat.Count * 2];
                    for (var n = 0; n < flat.Count; n++) for (var d = 0; d < 2; d++) moved[n * 2 + d] = (u[flat[n].Joint.Index][d] - u[flat[n].Below.Index][d]) * High(flat[n].Level) / (flat[n].Joint.Z - flat[n].Below.Z); // of the story's own height, where the frame passes another
                    var isMode = linear[c].Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal;
                    if (!isMode) kept[called[linear[c]]] = moved;
                    Rows(c, s, called[linear[c]], Type(linear[c]), isMode ? "Mode" : "", isMode ? (s + 1).ToString(CultureInfo.InvariantCulture) : "", (n, d) => moved[n * 2 + d]);
                }
            }
            // A combination that only adds load cases with one answer each is listed by the same rule, from their sum.
            var at2 = linear.Count;
            foreach (var combo in combos?.Values ?? Enumerable.Empty<Combos.Def>())
            {
                var parts = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                if (!Adds(combo, 1, 0, parts)) continue;
                var sum = new double[flat.Count * 2];
                foreach (var (name, factor) in parts) { var of1 = kept[name]; for (var n = 0; n < sum.Length; n++) sum[n] += factor * of1[n]; }
                Rows(at2++, 0, combo.Name, "Combination", "", "", (n, d) => sum[n * 2 + d]);
            }
            var sorted = of.OrderBy(r => r.Story).ThenBy(r => r.Case).ThenBy(r => r.Step).ThenBy(r => r.Direction).ToList();
            return (sorted.Select(r => r.Drift).ToList(), sorted.Select(r => r.Average).ToList());

            bool Adds(Combos.Def combo, double by, int deep, Dictionary<string, double> parts)
            {
                if (deep > 20 || combo.Type != "Linear Add" || combo.Parts.Count == 0) return false;
                foreach (var (name, isCombo, factor) in combo.Parts)
                    if (isCombo) { if (!combos!.TryGetValue(name, out var inner) || !Adds(inner, by * factor, deep + 1, parts)) return false; }
                    else if (kept.ContainsKey(name)) parts[name] = parts.GetValueOrDefault(name) + by * factor;
                    else return false;
                return true;
            }
        }
    }
}
