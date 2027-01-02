using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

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
    internal sealed record Upright((double X, double Y, double Z) Top, (double X, double Y, double Z)? Low)
    {
        /// <summary>The lower end of a wall's side under this corner, which can stand a little beside it.</summary>
        public (double X, double Y, double Z)? Foot { get; init; }
    }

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
            for (var k = 0; k < w.Corners.Count; k++)
            {
                var c = w.Corners[k];
                if (c.Z <= low + level) continue;
                var feet = new[] { w.Corners[(k + 1) % w.Corners.Count], w.Corners[(k + w.Corners.Count - 1) % w.Corners.Count] }.Where(x => x.Z < c.Z - level).OrderBy(x => Math.Abs(x.X - c.X) + Math.Abs(x.Y - c.Y)).ToList();
                tops.Add(new(c, null) { Foot = feet.Count > 0 ? feet[0] : null });
            }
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
    /// <param name="diaphragm">The diaphragm a place is on, or null; without it the two tables of the diaphragms' joints are not made.</param>
    /// <param name="uprights">The tops of the columns, braces and walls (<see cref="Uprights"/>); null for every joint with one straight below.</param>
    /// <param name="steps">Given the rows of each step of the load cases of several, by table (<see cref="StepRows"/>), with those of a
    /// table only the steps are made of, and its plain load cases' (StepType ""), which prove them.</param>
    internal static List<(string Name, TableData Data)> Make(string edb, CsiProgram program, IReadOnlyList<string> cases, double force, double length, IReadOnlyList<(string Name, double Z)> stories, Func<double, double, string?>? label = null, IReadOnlyDictionary<string, Combos.Def>? combos = null, IReadOnlySet<string>? ritz = null, IReadOnlyList<Upright>? uprights = null, Func<double, double, double, string?>? diaphragm = null, Dictionary<string, List<string[]>>? steps = null, IReadOnlyDictionary<string, SolvedResults.Spectrum>? spectra = null, IReadOnlyDictionary<string, SolvedResults.Timed>? histories = null)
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
        List<string[]> reactions = [], reactionSteps = [];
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
                    reactionSteps.Add([called[c], sap ? Type(c) : "LinStatic", StepRows.Type, (s + 1).ToString(CultureInfo.InvariantCulture), .. r.Select(F), "0", "0", z]);
                }
                else reactions.Add([called[c], Type(c), c.Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal ? "Mode" : "", c.Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal ? (s + 1).ToString(CultureInfo.InvariantCulture) : "", .. r.Select(F), "0", "0", z]);
            }
            // ETABS calls a case of several steps LinStatic in this one table (the large building's Run of 2026-12-31)
            if (max is not null && min is not null) foreach (var (step, r) in new[] { ("Max", max), ("Min", min) }) reactions.Add([called[c], sap ? Type(c) : "LinStatic", step, "", .. r.Select(F), "0", "0", z]);
        }
        // the time histories from modes: each step is the modes', as much of each as it has then (RunResults.GetHistory)
        var times = new List<(string Name, string Type, SolvedResults.History Of)>();
        foreach (var (name, t) in histories ?? new Dictionary<string, SolvedResults.Timed>())
            if (cases.Contains(name) && SolvedResults.HistoryIn(y, name, t) is { } h) times.Add((name, y.Case(name)!.Code == 505 ? "LinModHist" : "NonModHist", h));
        foreach (var (name, type, of) in times)
        {
            if (SolvedResults.Pushed(y, of) is not { } pushed || SolvedResults.OnSupports(y, of, !sap) is not { } loaded) continue;
            pushed = [.. pushed, .. loaded];
            double[]?[] each = [.. Enumerable.Range(0, of.Of.Length).Select(m => y.GetBaseReaction(of.Modal, m)), .. pushed.Select(p => y.BaseOf(p.Shape))];
            double[][] amounts = [.. of.Of, .. pushed.Select(p => p.Of)];
            if (each.Any(r => r is null)) continue;
            double[] max = [.. Enumerable.Repeat(double.MinValue, 6)], min = [.. Enumerable.Repeat(double.MaxValue, 6)];
            for (var s = 0; s < of.Steps; s++)
            {
                var r = new double[6];
                for (var m = 0; m < each.Length; m++) for (var k = 0; k < 6; k++) r[k] += amounts[m][s] * each[m]![k] * (k < 3 ? force : force * length);
                (r[3], r[4]) = (r[3] + level * r[1], r[4] - level * r[0]);
                for (var k = 0; k < 6; k++) { max[k] = Math.Max(max[k], r[k]); min[k] = Math.Min(min[k], r[k]); }
                if (!sap) reactionSteps.Add([name, type, StepRows.Type, Time(of, s), .. r.Select(F), "0", "0", z]);
            }
            foreach (var (step, r) in new[] { ("Max", max), ("Min", min) }) reactions.Add([name, type, step, "", .. r.Select(F), "0", "0", z]);
        }
        // nonlinear cases and direct histories: the program kept every step whole. What it lists of one by itself is the model's own choice, so only the steps are made.
        var kepts = sap || steps is null ? [] : cases.Distinct().Where(n => y.Case(n) is { HasResults: true, Code: 502 or 509 } c && (c.Code == 502 || histories?.ContainsKey(n) == true)).Select(n => (Name: n, Type: y.Case(n)!.Code == 502 ? "NonStatic" : "NonDirHist", Of: y.Case(n)!)).ToList();
        string Number((string Name, string Type, CsiProMax.ProgramFiles.RunCase Of) k, int step) => SolvedResults.StepName(k.Of, histories?.GetValueOrDefault(k.Name), step).ToString("G10", CultureInfo.InvariantCulture);
        foreach (var k in kepts)
            for (var s = 0; s < k.Of.Steps && y.GetBaseReaction(k.Of, s) is { } r; s++)
            {
                for (var q = 0; q < 6; q++) r[q] *= q < 3 ? force : force * length;
                (r[3], r[4]) = (r[3] + level * r[1], r[4] - level * r[0]);
                reactionSteps.Add([k.Name, k.Type, StepRows.Type, Number(k, s), .. r.Select(F), "0", "0", z]);
            }
        static string Time(SolvedResults.History of, int step) => Math.Round(step * of.Size, 9).ToString("G10", CultureInfo.InvariantCulture);
        // the response spectrum cases, each from its modes (SolvedSpectra)
        var answers = (spectra ?? new Dictionary<string, SolvedResults.Spectrum>()).Where(s => cases.Contains(s.Key)).Select(s => (Name: s.Key, Of: SolvedResults.SharesOf(y, s.Value))).Where(s => s.Of is not null).ToList();
        foreach (var (name, of) in answers)
        {
            var whole = true;
            var six = SolvedResults.Together(of!, part =>
            {
                var sum = new double[6];
                for (var m = 0; m < part.Length; m++)
                {
                    if (part[m] == 0) continue;
                    if (y.GetBaseReaction(of!.Modal, m) is not { } r) { whole = false; break; }
                    for (var k = 0; k < 6; k++) sum[k] += part[m] * r[k] * (k < 3 ? force : force * length);
                }
                (sum[3], sum[4]) = (sum[3] + level * sum[1], sum[4] - level * sum[0]);
                return [sum];
            })[0];
            if (whole) reactions.Add([name, "LinRespSpec", "Max", "", .. six.Select(F), "0", "0", z]);
        }
        if (answers.Count + times.Count > 0) { var place = cases.Select((c, n) => (c, n)).DistinctBy(c => c.c).ToDictionary(c => c.c, c => c.n); reactions = [.. reactions.OrderBy(r => place.GetValueOrDefault(r[0]))]; }
        if (reactions.Count > 0)
            tables.Add(("Base Reactions", new(sap ? ["OutputCase", "CaseType", "StepType", "StepNum", "GlobalFX", "GlobalFY", "GlobalFZ", "GlobalMX", "GlobalMY", "GlobalMZ", "GlobalX", "GlobalY", "GlobalZ"]
                : ["OutputCase", "CaseType", "StepType", "StepNumber", "FX", "FY", "FZ", "MX", "MY", "MZ", "X", "Y", "Z"], reactions)));

        if (reactionSteps.Count > 0 && steps is not null) steps["Base Reactions"] = reactionSteps;

        List<string[]> periods = [], masses = [];
        foreach (var c in linear.Where(c => c.Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal))
        {
            if (y.GetModal(c) is not { } modal || modal.Modes.Any(m => !double.IsFinite(m.Period))) continue;
            foreach (var m in modal.Modes)
            {
                var n = m.Mode.ToString(CultureInfo.InvariantCulture);
                string[] name = sap ? [called[c], "Mode", n] : [called[c], n];
                string N(double v, int digits) => Math.Round(v, digits).ToString("G12", CultureInfo.InvariantCulture);
                // SAP2000 writes six decimals, four digits of what is smaller than that, and five digits of the last three (S1, 2027-01-02)
                string S(double v) => Math.Abs(v) < 1e-5 ? v.ToString("G4", CultureInfo.InvariantCulture) : N(v, 6);
                string Five(double v) => v.ToString("G5", CultureInfo.InvariantCulture);
                periods.Add(sap ? [.. name, S(m.Period), Five(m.Frequency), Five(m.CircularFrequency), Five(m.Eigenvalue)] : [.. name, N(m.Period, 3), N(m.Frequency, 3), N(m.CircularFrequency, 4), N(m.Eigenvalue, 4)]);
                if (modal.FromProgram) masses.Add([.. name, sap ? S(m.Period) : N(m.Period, 3), .. m.Ratio.Take(3).Concat(m.Sum.Take(3)).Concat(m.Ratio.Skip(3)).Concat(m.Sum.Skip(3)).Select(v => sap ? S(v) : N(v, 4))]);
            }
        }
        string[] mode = sap ? ["OutputCase", "StepType", "StepNum"] : ["Case", "Mode"];
        if (masses.Count > 0) tables.Add(("Modal Participating Mass Ratios", new([.. mode, "Period", "UX", "UY", "UZ", "SumUX", "SumUY", "SumUZ", "RX", "RY", "RZ", "SumRX", "SumRY", "SumRZ"], masses)));
        if (periods.Count > 0) tables.Add(("Modal Periods And Frequencies", new([.. mode, "Period", "Frequency", "CircFreq", "Eigenvalue"], periods)));
        if (stories.Count > 1 && Drifts() is { Drifts.Count: > 0 } made)
        {
            string[] head = ["Story", "OutputCase", "CaseType", "StepType", "StepNumber", "Direction"];
            // Of eight drawn links from one story to the next ETABS counted the top of one, the last (RS1N of 2026-12-31): which ones it takes is not
            // known, so a model with such a link has these two from ETABS itself. A diaphragm's joints are not affected.
            var standing = Standing(y);
            void Put(string name, string[] fields, List<string[]> rows)
            {
                // the steps go beside: a combination is built from a load case's largest and smallest
                var each = rows.Where(r => r[3] == StepRows.Type).ToList();
                if (rows.Count > each.Count) tables.Add((name, new(fields, each.Count == 0 ? rows : rows.Where(r => r[3] != StepRows.Type).ToList())));
                if (each.Count > 0) steps![name] = each;
            }
            if (!standing) Put("Story Drifts", [.. head, "Drift", "Label", "X", "Y", "Z"], made.Drifts);
            if (!standing) Put("Story Max Over Avg Drifts", [.. head, "Max Drift", "Avg Drift", "Ratio"], made.Averages);
            Put("Diaphragm Max Over Avg Drifts", [.. head[..5], "Item", "Max Drift", "Avg Drift", "Ratio", "Label", "Max Loc X", "Max Loc Y", "Max Loc Z"], made.Floors);
            Put("Story Max Over Avg Displacements", [.. head, "Maximum", "Average", "Ratio"], made.Places);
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

        (List<string[]> Drifts, List<string[]> Averages, List<string[]> Floors, List<string[]> Places) Drifts()
        {
            var (own, pairs) = Pairs(y, length, stories, uprights);
            double High(int level) => (stories[level].Z - stories[level + 1].Z) / length;
            var of = new List<(int Story, int Case, int Step, int Direction, string[] Drift, string[] Average)>();
            string[] both = ["X", "Y"];
            var flat = pairs.SelectMany(p => p.Joints).ToList();
            var first = new Dictionary<int, int>(); // where each story's joints begin in it
            for (var n = 0; n < flat.Count; n++) first.TryAdd(flat[n].Level, n);
            // ETABS's "Diaphragm Max Over Avg Drifts": the same joints, of one diaphragm at a time.
            string? On(CsiProMax.ProgramFiles.RunJoint j) => diaphragm?.Invoke(j.X * length, j.Y * length, j.Z * length);
            // A wall's end inside a floor but 3 cm from its edge, which the mesh of the floor passes by, is not on the floor (the same Run).
            HashSet<int>? apart = null;
            bool Apart(CsiProMax.ProgramFiles.RunJoint j) => (apart ??= Missed(y, length)).Contains(j.Index);
            var floors = diaphragm is null ? [] : flat.Select((j, n) => (j.Level, At: n, On: On(j.Joint))).Where(j => j.On is not null).GroupBy(j => (j.Level, j.On)).Select(g => (Story: g.Key.Level, On: g.Key.On!, Joints: g.Select(j => j.At).ToList())).ToList();
            // ETABS's "Story Max Over Avg Displacements": every joint on a floor with a diaphragm whose label, its place in plan, is at the base too. All
            // 190 rows of the large building's dead load and 12 modes are found this way, and no other rule tried gave them all (2026-12-31).
            var atBase = own.Where(j => j.Level == stories.Count - 1).Select(j => PlanKey(j.Joint, length)).ToHashSet();
            // So does every joint whose label is that of the top of a member which leans from a joint at the base: a pile 4 cm out of plumb and a wall's side
            // 0.3 mm beside its base joint, each with the joints above it (the large building's Run 12 of 2027-01-01, whose 49,473 values are all found with it).
            var foot = stories.Count > 0 ? stories[^1].Z : 0;
            foreach (var u in uprights ?? []) if ((u.Low ?? u.Foot) is { } low && Math.Abs(low.Z - foot) <= 1e-3 * Math.Max(1, length)) atBase.Add(PlanKey(new(-1, "", u.Top.X / length, u.Top.Y / length, 0), length));
            var stand = diaphragm is null ? [] : own.Where(j => j.Level < stories.Count - 1 && atBase.Contains(PlanKey(j.Joint, length)) && On(j.Joint) is not null && !Apart(j.Joint)).OrderBy(j => j.Level).ToList();
            var placed = stand.Select((j, n) => (j.Level, At: n)).GroupBy(j => j.Level).Select(g => (Story: g.Key, From: flat.Count + g.First().At, Count: g.Count())).ToList();
            List<(int Story, int Case, int Step, int Direction, string[] Row)> ofFloors = [], ofPlaces = [];
            // One step's rows (Ahmed 2026-12-30, the rule read from ETABS 23.2's own tables of five models): at each story the largest drift each way
            // and half of the largest and smallest movement together, the "average". Of the two directions one whose average is under a tenth of the
            // other's is not listed; both are when neither has one (a floor that only turns or spreads).
            void Rows(int order, int s, string name, string type, string stepType, string stepNumber, Func<int, int, double> moved)
            {
                string When(int story) => stories[story].Name;
                // each call's own rows are put together, so the order by story, case, step and direction is the same whichever case is done first
                List<(int Story, int Case, int Step, int Direction, string[] Drift, string[] Average)> mine = [];
                List<(int Story, int Case, int Step, int Direction, string[] Row)> myFloors = [], myPlaces = [];
                foreach (var (story, joints) in pairs)
                {
                    var from = first[story];
                    foreach (var (d, most, average, where) in Listed(joints.Count, (j, d) => moved(from + j, d)))
                    {
                        string[] head = [When(story), name, type, stepType, stepNumber, both[d]];
                        mine.Add((story, order, s, d, [.. head, Small(most / High(story)), .. Where(joints[where].Joint)], [.. head, Length(most), Length(average), Ratio(most, average)]));
                    }
                }
                foreach (var (story, on, joints) in floors)
                    foreach (var (d, most, average, where) in Listed(joints.Count, (j, d) => moved(joints[j], d)))
                        myFloors.Add((story, order, s, d, [When(story), name, type, stepType, stepNumber, $"Diaph {on} {both[d]}", Small(most / High(story)), Small(average / High(story)), Ratio(most, average), .. Where(flat[joints[where]].Joint)]));
                foreach (var (story, from, count) in placed)
                    foreach (var (d, most, average, _) in Listed(count, (j, d) => moved(from + j, d)))
                        myPlaces.Add((story, order, s, d, [When(story), name, type, stepType, stepNumber, both[d], Length(most), Length(average), Ratio(most, average)]));
                lock (of) { of.AddRange(mine); ofFloors.AddRange(myFloors); ofPlaces.AddRange(myPlaces); }
            }
            string Length(double v) => StepRows.Six(v * length); // an average of 4.832E-07 is shown so, not as 0 (the large building's Run, 2027-01-01)
            static string Small(double drift) => drift < 1e-6 ? drift.ToString("G4", CultureInfo.InvariantCulture) : Math.Round(drift, 6).ToString("G7", CultureInfo.InvariantCulture); // 0.011333 in a pushover (RS1P, 2026-12-31)
            static string Ratio(double most, double average) => average > 0 ? Math.Round(most / average, 3).ToString("G7", CultureInfo.InvariantCulture) : "";
            string[] Where(CsiProMax.ProgramFiles.RunJoint joint) => [label?.Invoke(joint.X * length, joint.Y * length) ?? joint.Name, .. new[] { joint.X, joint.Y, joint.Z }.Select(v => Math.Round(v * length, 4).ToString("G10", CultureInfo.InvariantCulture))];
            // The largest and smallest of a case of several steps, or of a combination with one: of each joint's own drift each way first, which are then
            // listed as a plain load case's joints are. All 139 rows of the large building's wind and notional loads, and its combinations (2027-01-01).
            void Both(int order, string name, string type, Func<int, double> most, Func<int, double> least)
            {
                Rows(order, -2, name, type, "Max", "", (n, d) => most(n * 2 + d));
                Rows(order, -1, name, type, "Min", "", (n, d) => least(n * 2 + d));
            }
            static void Wider(ref double[]? hi, ref double[]? lo, double[] moved)
            {
                if (hi is null || lo is null) { (hi, lo) = ((double[])moved.Clone(), (double[])moved.Clone()); return; }
                for (var i = 0; i < moved.Length; i++) { hi[i] = Math.Max(hi[i], moved[i]); lo[i] = Math.Min(lo[i], moved[i]); }
            }
            static List<(int Direction, double Most, double Average, int Where)> Listed(int count, Func<int, int, double> moved)
            {
                var max = new[] { double.MinValue, double.MinValue }; var min = new[] { double.MaxValue, double.MaxValue }; var where = new int[2]; var far = new[] { 0.0, 0.0 };
                for (var j = 0; j < count; j++)
                    for (var d = 0; d < 2; d++)
                    {
                        var v = moved(j, d);
                        // of joints that move the same (a rigid floor's in one line) ETABS names the last (84 steps of DIA, 2026-12-31)
                        if (Math.Abs(v) > 0 && Math.Abs(v) >= (1 - 1e-9) * far[d]) { far[d] = Math.Max(far[d], Math.Abs(v)); where[d] = j; }
                        max[d] = Math.Max(max[d], v); min[d] = Math.Min(min[d], v);
                    }
                // what is left of adding numbers that are each other's opposite is no average
                var noise = 1e-6 * Math.Max(far[0], far[1]);
                double Average(int d) => Math.Abs(max[d] + min[d]) / 2 is var a && a > noise ? a : 0;
                var listed = new List<(int, double, double, int)>();
                for (var d = 0; d < 2; d++) if (far[d] > noise * 1e-3 && Average(d) >= Average(1 - d) / 10) listed.Add((d, far[d], Average(d), where[d]));
                return listed;
            }
            var kept = new Dictionary<string, (double[] Most, double[]? Least)>(StringComparer.Ordinal); // of each load case, for the combinations
            // each case at its place in the model's list, the combinations after them
            var place = cases.Select((c, n) => (c, n)).DistinctBy(c => c.c).ToDictionary(c => c.c, c => c.n);
            double[] Moved(double[][] u)
            {
                var moved = new double[(flat.Count + stand.Count) * 2];
                for (var n = 0; n < stand.Count; n++) for (var d = 0; d < 2; d++) moved[(flat.Count + n) * 2 + d] = u[stand[n].Joint.Index][d];
                for (var n = 0; n < flat.Count; n++) for (var d = 0; d < 2; d++) moved[n * 2 + d] = (u[flat[n].Joint.Index][d] - u[flat[n].Below.Index][d]) * High(flat[n].Level) / (flat[n].Joint.Z - flat[n].Below.Z); // of the story's own height, where the frame passes another
                return moved;
            }
            foreach (var (name, shares) in answers)
            {
                var most = SolvedResults.Together(shares!, part => [Moved(SolvedResults.Shape(m => y.GetDisplacements(shares!.Modal, m) ?? throw new IOException($"{shares.Modal.Name} is not whole in the program's result files"), part))])[0];
                kept[name] = (most, [.. most.Select(v => -v)]);
                Rows(place[name], 0, name, "LinRespSpec", "Max", "", (n, d) => most[n * 2 + d]);
            }
            if (steps is not null && !sap)
                foreach (var (name, type, history) in times)
                {
                    var shapes = Enumerable.Range(0, history.Of.Length).Select(m => y.GetDisplacements(history.Modal, m)).ToArray();
                    if (shapes.Any(u => u is null)) continue;
                    var ways = shapes.Select(u => Moved(u!)).ToArray();
                    var joints = StepRows.Few(history.Steps, flat.Count);
                    double[]? hi = null, lo = null;
                    for (var s = 0; s < history.Steps; s++)
                    {
                        var moved = new double[ways[0].Length];
                        for (var m = 0; m < ways.Length; m++) { var f = history.Of[m][s]; for (var i = 0; i < moved.Length; i++) moved[i] += f * ways[m][i]; }
                        if (joints) Joints(name, type, Time(history, s), moved, (j, d) => { var sum = 0.0; for (var m = 0; m < shapes.Length; m++) sum += history.Of[m][s] * shapes[m]![j][d]; return sum; });
                        Rows(place[name], s, name, type, StepRows.Type, Time(history, s), (n, d) => moved[n * 2 + d]);
                        Wider(ref hi, ref lo, moved);
                    }
                    if (hi is null || lo is null) continue;
                    kept[name] = (hi, lo);
                    Both(place[name], name, type, i => hi[i], i => lo[i]);
                }
            foreach (var k in kepts)
            {
                double[]? hi = null, lo = null;
                for (var s = 0; s < k.Of.Steps && y.GetDisplacements(k.Of, s) is { } u; s++)
                {
                    var moved = Moved(u);
                    if (StepRows.Few(k.Of.Steps, flat.Count)) Joints(k.Name, k.Type, Number(k, s), moved, (j, d) => u[j][d]);
                    Rows(place[k.Name], s, k.Name, k.Type, StepRows.Type, Number(k, s), (n, d) => moved[n * 2 + d]);
                    Wider(ref hi, ref lo, moved);
                }
                if (hi is null || lo is null) continue;
                kept[k.Name] = (hi, k.Of.Steps > 1 ? lo : null);
                if (k.Of.Steps > 1) Both(place[k.Name], k.Name, k.Type, i => hi[i], i => lo[i]);
            }
            void Joints(string name, string type, string number, double[] moved, Func<int, int, double> u)
            {
                if (!steps!.TryGetValue("Joint Drifts", out var each)) steps["Joint Drifts"] = each = [];
                JointRows(each, name, type, number, moved, u);
            }
            void JointRows(List<string[]> each, string name, string type, string number, double[] moved, Func<int, int, double> u)
            {
                for (var n = 0; n < flat.Count; n++)
                    each.Add([stories[flat[n].Level].Name, label?.Invoke(flat[n].Joint.X * length, flat[n].Joint.Y * length) ?? flat[n].Joint.Name, flat[n].Joint.Name, name, type, number.Length > 0 ? StepRows.Type : "", number,
                        .. new[] { u(flat[n].Joint.Index, 0) * length, u(flat[n].Joint.Index, 1) * length, Math.Abs(moved[n * 2] / High(flat[n].Level)), Math.Abs(moved[n * 2 + 1] / High(flat[n].Level)) }.Select(StepRows.Six)]);
            }
            // Several load cases at once (Ahmed 2027-01-01: what comes after the program's analysis must not be felt); only the reading is one at a time.
            double[] MovedOf(double[] u)
            {
                var moved = new double[(flat.Count + stand.Count) * 2];
                for (var n = 0; n < stand.Count; n++) for (var d = 0; d < 2; d++) moved[(flat.Count + n) * 2 + d] = u[6 * stand[n].Joint.Index + d];
                for (var n = 0; n < flat.Count; n++) for (var d = 0; d < 2; d++) moved[n * 2 + d] = (u[6 * flat[n].Joint.Index + d] - u[6 * flat[n].Below.Index + d]) * High(flat[n].Level) / (flat[n].Joint.Z - flat[n].Below.Z);
                return moved;
            }
            var reading = new object();
            var jointRows = new List<string[]>[linear.Count];
            Parallel.For(0, linear.Count, c =>
            {
                var several = linear[c].Kind == CsiProMax.ProgramFiles.RunCaseKind.LinearMultiStep;
                var name = called[linear[c]];
                double[]? hi = null, lo = null;
                for (var s = 0; s < (several ? linear[c].Steps : Math.Min(linear[c].Steps, ModesListed)); s++)
                {
                    double[]? u;
                    lock (reading) u = y.JointValues("Displ", linear[c], s);
                    if (u is null) break;
                    var moved = MovedOf(u);
                    var isMode = linear[c].Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal;
                    if (!isMode && !several) lock (kept) kept[name] = (moved, null);
                    if (several) Wider(ref hi, ref lo, moved);
                    if (several && (steps is null || sap)) continue;
                    if (steps is not null && !isMode && !sap) JointRows(jointRows[c] ??= [], name, "LinStatic", several ? (s + 1).ToString(CultureInfo.InvariantCulture) : "", moved, (j, d) => u[6 * j + d]);
                    Rows(place.GetValueOrDefault(name), s, name, several ? "LinStatic" : Type(linear[c]), isMode ? "Mode" : several ? StepRows.Type : "", isMode || several ? (s + 1).ToString(CultureInfo.InvariantCulture) : "", (n, d) => moved[n * 2 + d]);
                }
                if (hi is not null && lo is not null && !sap)
                {
                    lock (kept) kept[name] = (hi, lo);
                    Both(place.GetValueOrDefault(name), name, "LinStatic", i => hi[i], i => lo[i]);
                }
            });
            foreach (var rows in jointRows) if (rows is not null) { if (!steps!.TryGetValue("Joint Drifts", out var each)) steps["Joint Drifts"] = each = []; each.AddRange(rows); }
            // A combination's are built joint by joint as every other result's is (Combos.Build), and then listed by the same rule.
            var names = Enumerable.Range(0, (flat.Count + stand.Count) * 2).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray();
            string[] none = [.. names.Select(_ => "")], pair = [.. names, .. names], ends = [.. names.Select(_ => "Max"), .. names.Select(_ => "Min")];
            NumericResults.Read Kept(string name)
            {
                if (!kept.TryGetValue(name, out var k)) throw new KeyNotFoundException("its drifts are not made");
                var read = new NumericResults.Read { Rows = k.Least is null ? names.Length : pair.Length };
                read.Texts.Add(("Obj", k.Least is null ? names : pair));
                read.Texts.Add(("StepType", k.Least is null ? none : ends));
                read.Numbers.Add(("U", k.Least is null ? k.Most : [.. k.Most, .. k.Least]));
                return read;
            }
            var at2 = cases.Count;
            if (names.Length > 0 && !sap)
            {
                // each load case's as the combinations take it, made once
                var loaded = new System.Collections.Concurrent.ConcurrentDictionary<string, NumericResults.Read>(StringComparer.Ordinal);
                Parallel.ForEach((combos?.Values ?? Enumerable.Empty<Combos.Def>()).Select((c, n) => (Of: c, At: at2 + 1 + n)), combo =>
                {
                    NumericResults.Read sum;
                    try { sum = Combos.Build("JointDrift", combo.Of.Name, combos!, n => loaded.GetOrAdd(n, Kept)); }
                    catch (Combos.NotBuilt) { return; }
                    var u = sum.Numbers.First(n => n.Name == "U").Values;
                    if (sum.Rows == names.Length) Rows(combo.At, 0, combo.Of.Name, "Combination", "", "", (n, d) => u[n * 2 + d]);
                    else Both(combo.At, combo.Of.Name, "Combination", i => u[2 * i], i => u[2 * i + 1]); // the largest and then the smallest of each
                });
            }
            var sorted = of.OrderBy(r => r.Story).ThenBy(r => r.Case).ThenBy(r => r.Step).ThenBy(r => r.Direction).ToList();
            static List<string[]> Sorted(List<(int Story, int Case, int Step, int Direction, string[] Row)> rows) => rows.OrderBy(r => r.Story).ThenBy(r => r.Case).ThenBy(r => r.Step).ThenBy(r => r.Direction).Select(r => r.Row).ToList();
            return (sorted.Select(r => r.Drift).ToList(), sorted.Select(r => r.Average).ToList(), Sorted(ofFloors), Sorted(ofPlaces));
        }
    }

    /// <summary>Whether a drawn link goes from one level to another.</summary>
    private static bool Standing(CsiProMax.ProgramFiles.RunResults y) => y.Links is { } all && all.Any(l => !l.Name.StartsWith('~') && Math.Abs(y.Joints[l.I].Z - y.Joints[l.J].Z) > 1e-6 * Math.Max(1, Math.Abs(y.Joints[l.I].Z)));

    /// <summary>The model's own joints that a floor's mesh passes by: beside or within one of its level elements, and neither a corner of one nor on an edge. None where there is no mesh to tell it from.</summary>
    private static HashSet<int> Missed(CsiProMax.ProgramFiles.RunResults y, double length)
    {
        List<CsiProMax.ProgramFiles.SolvedMembers.Shell> shells;
        try { shells = y.Members.Shells; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { return []; }
        var near = 1e-3 * Math.Max(1, 1 / length);
        bool Level(CsiProMax.ProgramFiles.SolvedMembers.Shell s) => s.Joints.All(j => Math.Abs(y.Joints[j].Z - y.Joints[s.Joints[0]].Z) <= near);
        var floors = shells.Where(Level).ToList();
        var corners = floors.SelectMany(s => s.Joints).ToHashSet();
        var loose = y.Joints.Where(j => !j.Name.StartsWith('~') && !corners.Contains(j.Index)).ToList();
        HashSet<int> missed = [], held = [];
        foreach (var s in floors)
        {
            var at = s.Joints.Select(j => y.Joints[j]).ToArray();
            double x0 = at.Min(j => j.X), x1 = at.Max(j => j.X), y0 = at.Min(j => j.Y), y1 = at.Max(j => j.Y), size = Math.Max(x1 - x0, y1 - y0);
            foreach (var j in loose)
            {
                if (j.X <= x0 - size || j.X >= x1 + size || j.Y <= y0 - size || j.Y >= y1 + size || Math.Abs(j.Z - at[0].Z) > near) continue;
                missed.Add(j.Index);
                for (int i = 0, k = at.Length - 1; i < at.Length; k = i++)
                {
                    double dx = at[i].X - at[k].X, dy = at[i].Y - at[k].Y, long2 = dx * dx + dy * dy, t = long2 > 0 ? Math.Clamp(((j.X - at[k].X) * dx + (j.Y - at[k].Y) * dy) / long2, 0, 1) : 0;
                    double ex = at[k].X + t * dx - j.X, ey = at[k].Y + t * dy - j.Y;
                    if (ex * ex + ey * ey <= near * near) held.Add(j.Index);
                }
            }
        }
        missed.ExceptWith(held);
        return missed;
    }

    /// <summary>A joint's place in plan, to the digit that makes it one label.</summary>
    private static (long, long) PlanKey(CsiProMax.ProgramFiles.RunJoint j, double length) { var step = 1e-3 * Math.Max(1, 1 / length); return ((long)Math.Round(j.X / step * 10), (long)Math.Round(j.Y / step * 10)); }

    /// <summary>The model's own joints at each story's level, and by story those with a drift, each with the one its movement is measured from.</summary>
    private static (List<(CsiProMax.ProgramFiles.RunJoint Joint, int Level)> Own, List<(int Story, List<(CsiProMax.ProgramFiles.RunJoint Joint, int Level, CsiProMax.ProgramFiles.RunJoint Below)> Joints)> Pairs) Pairs(CsiProMax.ProgramFiles.RunResults y, double length, IReadOnlyList<(string Name, double Z)> stories, IReadOnlyList<Upright>? uprights)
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
        return (own, own.Select(j => (j.Joint, j.Level, Below: Under(j.Joint, j.Level)!)).Where(j => j.Below is not null).GroupBy(j => j.Level).OrderBy(g => g.Key).Select(g => (Story: g.Key, Joints: g.ToList())).ToList());
    }

    /// <summary>Each modal case's periods in full, mode by mode, by the model's own name of the case; empty where the files have none.</summary>
    internal static JsonObject Periods(string edb, IReadOnlyList<string> cases)
    {
        var all = new JsonObject();
        using var y = YJointResults.Open(edb, out _);
        foreach (var name in cases)
            if (y?.Case(name) is { HasResults: true, Kind: CsiProMax.ProgramFiles.RunCaseKind.Modal } c && y.GetModal(c) is { } modal && modal.Modes.All(m => double.IsFinite(m.Period))) all[name] = new JsonArray(modal.Modes.Select(m => (JsonNode)m.Period).ToArray());
        return all;
    }

    /// <summary>
    /// The drifts ETABS's "Story Stiffness" divides a story's shear by: at each story, each way, half of the largest and the smallest movement over
    /// the story, both without their signs (its "average" drift keeps the signs, so the two are the same only where all joints go one way). Found in the 21
    /// rows of ETABS 23.2's own table of a sloping building with six seismic steps, 2026-12-31. Every joint with another straight
    /// below it at the next story counts, with a column or wall between them or none, and nothing of a leaning member: all 96 drifts of the large building (2027-01-01).
    /// By load case and step, then story and direction.
    /// </summary>
    internal static Dictionary<(string Case, int Step), Dictionary<int, double[]>> Moves(string edb, IReadOnlyList<string> cases, double length, IReadOnlyList<(string Name, double Z)> stories)
    {
        var moves = new Dictionary<(string, int), Dictionary<int, double[]>>();
        using var y = YJointResults.Open(edb, out _);
        if (y is null || Standing(y)) return moves;
        var (_, pairs) = Pairs(y, length, stories, null); // no members asked: one joint straight above another is enough
        foreach (var name in cases)
        {
            if (y.Case(name) is not { HasResults: true } c) continue;
            for (var s = 0; s < c.Steps; s++)
            {
                if (y.GetDisplacements(c, s) is not { } u) return [];
                moves[(name, s)] = pairs.ToDictionary(p => p.Story, p =>
                {
                    var high = stories[p.Story].Z - stories[p.Story + 1].Z;
                    double Of(int d) { var v = p.Joints.Select(j => Math.Abs((u[j.Joint.Index][d] - u[j.Below.Index][d]) * high / (j.Joint.Z - j.Below.Z))).ToList(); return (v.Max() + v.Min()) / 2; }
                    return new[] { Of(0), Of(1) };
                });
            }
        }
        return moves;
    }

    /// <summary>
    /// ETABS's "Story Stiffness" (57 s of the large building's Run): each story's shear over its drift (<see cref="Moves"/>), for the automatic seismic load
    /// cases, always step by step. Null when it cannot be told that ETABS would list these rows and no others: another kind of load case, or a
    /// seismic pattern without a code, has not been seen in it.
    /// </summary>
    internal static TableData? Stiffness(OfflineEtabs model, string edb, IReadOnlyList<(string Name, double Z)> levels, Dictionary<(string Case, int Step), double[]?[]> shears)
    {
        var m = model.Model;
        var coded = (m.DefinitionTables ?? []).Where(t => t.Key.Contains("Auto Seismic", StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value).Select(r => r.GetValueOrDefault("Name") ?? r.GetValueOrDefault("LoadPat") ?? "").Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
        foreach (var words in (m.UnparsedLines?.GetValueOrDefault("LOAD PATTERNS") ?? []).Select(l => CsiProMax.E2k.E2kText.Tokenize(l)).Where(w => w.Count > 2 && w[0] == "SEISMIC"))
        {
            if (words.Any(w => w is "USERLOAD")) return null;
            coded.Add(CsiProMax.E2k.E2kText.Unquote(words[1]));
        }
        if (m.LoadPatterns.Any(p => p.Type.StartsWith("Seismic", StringComparison.OrdinalIgnoreCase) && !coded.Contains(p.Name) && !p.Name.Contains('/'))) return null;
        var seismic = new List<string>();
        foreach (var c in m.LoadCases)
        {
            if (AnalysisDefs.CaseType(c).StartsWith("Modal", StringComparison.OrdinalIgnoreCase)) continue;
            if (EarlyResults.LoadsOf(c) is not { } loads) return null;
            if (!loads.Any(l => coded.Contains(l.Item1))) continue;
            if (loads.Count > 1) return null;
            seismic.Add(c.Name);
        }
        if (seismic.Count == 0) return null;
        var moves = Moves(edb, seismic, model.Info() is var info && SolvedResults.LengthOf(edb, info.Length) is { } l ? l : 1, levels);
        var rows = new List<string[]>();
        static string N(double v, int digits) => Math.Round(v, digits).ToString("G12", CultureInfo.InvariantCulture);
        foreach (var name in seismic)
            for (var s = 0; moves.ContainsKey((name, s)); s++)
            {
                if (!shears.TryGetValue((name, s), out var of)) return null;
                // ETABS gives a stiffness only the way the load pushes, which is the way of the largest shear: across it the shear and the drift are
                // written and the stiffness is 0, also where a story takes a twelfth of its shear across (the large building, 2027-01-01)
                double Largest(int d) => Enumerable.Range(0, levels.Count - 1).Max(i => of[2 * i + 1] is { } at ? Math.Abs(at[1 + d]) : 0);
                var way = Largest(0) >= Largest(1) ? 0 : 1;
                for (var i = 0; i + 1 < levels.Count; i++)
                {
                    if (!moves[(name, s)].TryGetValue(i, out var drift) || of[2 * i + 1] is not { } low) return null;
                    // the shear at the story's bottom, also where the one at its top is another (four stories of the large building, 2027-01-01)
                    double Shear(int d) => Math.Abs(low[1 + d]);
                    double Stiff(int d) => d == way && drift[d] > 0 ? Shear(d) / drift[d] : 0;
                    rows.Add([levels[i].Name, name, "LinStatic", "Step By Step", (s + 1).ToString(CultureInfo.InvariantCulture), N(Shear(0), 4), N(drift[0], 6), N(Stiff(0), 3), N(Shear(1), 4), N(drift[1], 6), N(Stiff(1), 3)]);
                }
            }
        return rows.Count > 0 ? new(["Story", "OutputCase", "CaseType", "StepType", "StepNumber", "ShearX", "DriftX", "StiffX", "ShearY", "DriftY", "StiffY"], rows) : null;
    }

    /// <summary>
    /// Which diaphragm a place is on, from the floors that have one: ETABS counts a joint as a floor's when it is on it or on its edge, within a millimetre
    /// (a joint 1.8 mm off the edge of a floor of the large building is not, 2026-12-31). A joint with a diaphragm of its own has that one.
    /// </summary>
    internal static Func<double, double, double, string?> Diaphragms(OfflineEtabs model)
    {
        var m = model.Model;
        var on = m.AreaAssigns.Where(a => a.Diaphragm is { Length: > 0 }).ToDictionary(a => (a.Label, a.Story), a => a.Diaphragm!);
        var unit = SolvedResults.Times("kN", "kN", "m", model.Info().Length)?.Length ?? 1;
        double off = 1e-3 * unit, level = 2e-3 * unit;
        var floors = CsiProMax.Model.Physical.Areas(m).Where(a => on.ContainsKey((a.Label, a.Story)) && a.Corners.Count > 2 && a.Corners.Max(c => c.Z) - a.Corners.Min(c => c.Z) <= level)
            .Select(a => (Name: on[(a.Label, a.Story)], a.Corners[0].Z, Corners: a.Corners.Select(c => (c.X, c.Y)).ToArray(), X0: a.Corners.Min(c => c.X) - off, X1: a.Corners.Max(c => c.X) + off, Y0: a.Corners.Min(c => c.Y) - off, Y1: a.Corners.Max(c => c.Y) + off)).ToList();
        return (x, y, z) =>
        {
            foreach (var f in floors)
            {
                if (Math.Abs(f.Z - z) > level || x < f.X0 || x > f.X1 || y < f.Y0 || y > f.Y1) continue;
                var inside = false;
                for (var i = 0; i < f.Corners.Length; i++)
                {
                    var (ax, ay) = f.Corners[i]; var (bx, by) = f.Corners[(i + 1) % f.Corners.Length];
                    double dx = bx - ax, dy = by - ay, size = dx * dx + dy * dy, t = size > 0 ? Math.Clamp(((x - ax) * dx + (y - ay) * dy) / size, 0, 1) : 0;
                    double ex = ax + t * dx - x, ey = ay + t * dy - y;
                    if (ex * ex + ey * ey <= off * off) return f.Name;
                    if (ay > y != by > y && x < ax + (y - ay) * dx / dy) inside = !inside;
                }
                if (inside) return f.Name;
            }
            return null;
        };
    }
}
