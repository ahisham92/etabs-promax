using System.Globalization;

namespace CsiProMax.ProgramFiles;

public static partial class SdbSave
{
    // History, response spectrum and buckling load cases: new ones, and settings and loads changed in one the file has, by
    // SAP2000's own tables (SdbEdits.CaseSettings.cs; SAP2000 26.3's saves S06, S07, V1 and V2, 2026-12-22).

    static readonly HashSet<string> CaseSettingTables = SdbEdits.CaseFields.Select(f => f.Table).ToHashSet(StringComparer.OrdinalIgnoreCase);

    static readonly HashSet<string> TimedLoadTables = new(StringComparer.OrdinalIgnoreCase)
        { SdbEdits.ModalHistory + "2 - LOAD ASSIGNMENTS", SdbEdits.DirectHistory + "2 - LOAD ASSIGNMENTS", SdbEdits.Spectrum + "2 - LOAD ASSIGNMENTS" };

    /// <summary>The type number of a case the tables above belong to, 0 for any other.</summary>
    static int SettingsType(string word) => word.ToUpperInvariant() switch
    {
        "LINRESPSPEC" => 4, "LINMODHIST" => 5, "NONMODHIST" => 6, "LINDIRHIST" => 7, "NONDIRHIST" => 8, "LINBUCKLING" => 10, "NONSTATIC" => 2, "STAGEDCONST" => 16, _ => 0,
    };

    /// <summary>The Engine's rows of these tables as SAP2000 exports them: a setting the Engine's row leaves out is the file's, one
    /// the case's own choice does not use is left out (<see cref="SdbEdits.CaseValue"/>), constant damping and a spectrum's
    /// load type are not said, and a history's acceleration is "Accel U1" with TransAccSF.</summary>
    static void CasesAsExported(Dictionary<string, List<Dictionary<string, string>>> file, Dictionary<string, List<Dictionary<string, string>>> engine)
    {
        foreach (var table in CaseSettingTables)
        {
            if (!engine.TryGetValue(table, out var rows)) continue;
            engine[table] = rows.Select(r =>
            {
                var c = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
                if ((file.GetValueOrDefault(table) ?? []).FirstOrDefault(x => S(x, "Case") == S(c, "Case")) is { } had)
                    foreach (var (k, v) in had) if (S(c, k).Length == 0) c[k] = v;
                if (S(c, "DampingType").Equals("Constant", StringComparison.OrdinalIgnoreCase)) c.Remove("DampingType");
                // Damping by frequency or proportional takes the place of the constant one (W2, W3, W11).
                if (c.ContainsKey("ConstDamp") && engine.Any(t => (t.Key.EndsWith("INTERPOLATED DAMPING", StringComparison.OrdinalIgnoreCase) || t.Key.EndsWith("PROPORTIONAL DAMPING", StringComparison.OrdinalIgnoreCase))
                    && t.Value.Exists(x => S(x, "Case") == S(c, "Case")))) c.Remove("ConstDamp");
                bool Is(string key, string value) => S(c, key).Equals(value, StringComparison.OrdinalIgnoreCase);
                string[] unused = table.StartsWith(SdbEdits.Spectrum, StringComparison.OrdinalIgnoreCase)
                    ? [.. Is("ModalCombo", "ABS") ? new[] { "GMCf1", "GMCf2", "PerRigid" } : [], .. Is("ModalCombo", "Double Sum") ? new string[0] : ["td"], .. Is("DirCombo", "ABS") ? new string[0] : ["ABSSF"]]
                    : table.StartsWith(SdbEdits.StaticCase, StringComparison.OrdinalIgnoreCase)
                    ? [.. Is("ResultsSave", "Final State") ? new[] { "MinNumState", "MaxNumState", "PosIncOnly" } : [], .. Is("LoadApp", "Full Load") ? new[] { "DisplType", "TargetDispl" } : []]
                    : Is("UseLineSrch", "No") ? ["LSPerIter", "LSTol", "LSStepFact"] : Is("IntMethod", "Newmark") ? ["Alpha"] : [];
                foreach (var k in unused) c.Remove(k);
                return c;
            }).ToList();
        }
        foreach (var table in TimedLoadTables)
        {
            if (!engine.TryGetValue(table, out var rows)) continue;
            var spectrum = table.StartsWith(SdbEdits.Spectrum, StringComparison.OrdinalIgnoreCase);
            engine[table] = rows.Select(r =>
            {
                var c = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
                if (spectrum) { if (S(c, "LoadType").StartsWith("Acc", StringComparison.OrdinalIgnoreCase)) c.Remove("LoadType"); }
                else if (S(c, "LoadType").StartsWith("Acc", StringComparison.OrdinalIgnoreCase))
                {
                    c["LoadType"] = "Accel";
                    if (S(c, "LoadName") is "U1" or "U2" or "U3") c["LoadName"] = "Accel " + S(c, "LoadName");
                    if (S(c, "TransAccSF").Length == 0 && c.Remove("LoadSF", out var sf)) c["TransAccSF"] = sf;
                }
                return c;
            }).ToList();
        }
    }

    /// <summary>The steps of every history, response spectrum and buckling case that is new or not as the file has it; what no
    /// SAP2000 save shows is refused by name.</summary>
    static void CaseRows(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        Action<string, Dictionary<string, string>> handled, Action<string> own, Action<string, Action<SdbEdits>> step, Action<string> no)
    {
        const string definitions = "LOAD CASE DEFINITIONS";
        static Dictionary<string, Dictionary<string, string>> Cases(Dictionary<string, List<Dictionary<string, string>>> t) =>
            (t.GetValueOrDefault(definitions) ?? []).GroupBy(r => S(r, "Case"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var (wasCases, nowCases) = (Cases(was), Cases(now));
        foreach (var (name, r) in nowCases)
        {
            var type = SettingsType(S(r, "Type"));
            if (type == 0) continue;
            var old = wasCases.GetValueOrDefault(name);
            // A new nonlinear static case is added by its own step (Plan), a new staged one is in no save's own change.
            if (old is null && type is 2 or 16) continue;
            if (old is not null && S(old, "Type") != S(r, "Type")) continue;
            var rows = NonlinearRows(now, name).Where(x => !x.Table.Equals(definitions, StringComparison.OrdinalIgnoreCase)).ToList();
            var rowsWas = NonlinearRows(was, name).Where(x => !x.Table.Equals(definitions, StringComparison.OrdinalIgnoreCase)).ToList();
            static string All(IEnumerable<(string Table, Dictionary<string, string> Row)> x) => string.Join("\n", x.Select(y => y.Table.ToUpperInvariant() + Row(y.Row)));
            if (old is not null && All(rows) == All(rowsWas)) continue;
            foreach (var (t, x) in rows.Concat(rowsWas)) handled(t, x);
            var prefix = type switch { 4 => SdbEdits.Spectrum, 5 or 6 => SdbEdits.ModalHistory, 7 or 8 => SdbEdits.DirectHistory, 2 or 16 => SdbEdits.StaticCase, _ => SdbEdits.BucklingCase };
            var loadTable = prefix + "2 - LOAD ASSIGNMENTS";
            var what = $"{S(r, "Type")} load case {name}";
            if (old is null)
            {
                handled(definitions, r);
                own(name);
            }
            // A staged case's stages and their operations stay as the file has them.
            if (type == 16)
            {
                static bool Stage(string t) => t.StartsWith(SdbEdits.StaticCase + "5", StringComparison.OrdinalIgnoreCase) || t.StartsWith(SdbEdits.StaticCase + "6", StringComparison.OrdinalIgnoreCase);
                if (All(rows.Where(x => Stage(x.Table))) != All(rowsWas.Where(x => Stage(x.Table)))) { no($"{what} with other stages than the file's (no SAP2000 26.3 save changes them)"); continue; }
                rows.RemoveAll(x => Stage(x.Table)); rowsWas.RemoveAll(x => Stage(x.Table));
            }
            if (rows.FirstOrDefault(x => !CaseSettingTables.Contains(x.Table) && !SdbEdits.CaseDamping.IsTable(type, x.Table) && !x.Table.Equals(loadTable, StringComparison.OrdinalIgnoreCase)) is { Table: not null } other)
            { no($"{what}: {other.Table} ({Row(other.Row)}; no SAP2000 26.3 save has it)"); continue; }
            var settings = rows.Where(x => CaseSettingTables.Contains(x.Table)).SelectMany(x => x.Row.Where(kv => kv.Value.Length > 0 && kv.Key is not ("Case" or "GUID")).Select(kv => (x.Table, Field: kv.Key, kv.Value))).ToList();
            string Said(IEnumerable<(string Table, string Field, string Value)> list) => string.Join(", ", list.Select(x => $"{x.Field} {x.Value}"));
            var unknown = settings.Where(x => !SdbEdits.CaseFields.Any(f => f.Types.Contains(type) && f.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase) && f.Field.Equals(x.Field, StringComparison.OrdinalIgnoreCase))
                && !SdbEdits.CaseWords.Any(w => w.Types.Contains(type) && w.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase) && w.Field == x.Field && w.Value.Equals(x.Value, StringComparison.OrdinalIgnoreCase))).ToList();
            if (unknown.Count > 0) { no($"{what} with {Said(unknown)} (no SAP2000 26.3 save has it)"); continue; }
            var damping = DampingOf(rows, type, out var strange);
            if (strange is not null) { no($"{what} with {strange}"); continue; }
            // The loads: patterns, and ground accelerations U1, U2 and U3 of the global system.
            static string Way(string s) => s.ToUpperInvariant().Replace("ACCEL ", "");
            double Or(Dictionary<string, string> x, string key, double none) => S(x, key).Length > 0 ? D(x, key) : none;
            var loadRows = rows.Where(x => x.Table.Equals(loadTable, StringComparison.OrdinalIgnoreCase)).Select(x => x.Row).ToList();
            bool Accel(Dictionary<string, string> x) => type == 4 || S(x, "LoadType").StartsWith("Acc", StringComparison.OrdinalIgnoreCase);
            if (loadRows.Count == 0 && type != 16) { no($"{what} with no load"); continue; }
            if (loadRows.Find(x => S(x, "CoordSys").ToUpperInvariant() is not ("" or "GLOBAL") || S(x, "RotAccSF").Length > 0
                || (Accel(x) ? Way(S(x, "LoadName")) is not ("U1" or "U2" or "U3") || type is 2 or 10 : !S(x, "LoadType").Equals("Load pattern", StringComparison.OrdinalIgnoreCase))) is { } bad)
            { no($"{what} with the load {Row(bad)} (load patterns and global U1, U2 and U3 accelerations are in SAP2000's saves)"); continue; }
            var loads = loadRows.Select(x => new SdbEdits.TimedLoad(Accel(x), Accel(x) ? Way(S(x, "LoadName")) : S(x, "LoadName"), S(x, "Function"), Accel(x) ? Or(x, "TransAccSF", Or(x, "LoadSF", 1)) : Or(x, "LoadSF", 1),
                Or(x, "TimeFactor", 1), Or(x, "ArrivalTime", 0), Or(x, "Angle", 0))).ToList();
            string Loads() => string.Join(", ", loads.Select(l => $"{N(l.Factor)} {l.Name}{(l.Function.Length > 0 ? " " + l.Function : "")}{(l.Angle != 0 ? $" at {N(l.Angle)}" : "")}{(l.TimeFactor != 1 ? $", time x {N(l.TimeFactor)}" : "")}{(l.Arrival != 0 ? $", from {N(l.Arrival)}" : "")}"));
            if (old is not null)
            {
                // The file's own settings are left as they are: only what differs is set.
                var changed = settings.Where(x => !rowsWas.Any(w => w.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase) && SdbEdits.SameSetting(S(w.Row, x.Field), x.Value))).ToList();
                var gone = rowsWas.Where(w => CaseSettingTables.Contains(w.Table)).SelectMany(w => w.Row.Where(kv => kv.Value.Length > 0 && !rows.Any(x => x.Table.Equals(w.Table, StringComparison.OrdinalIgnoreCase))).Select(_ => w.Table)).Distinct().ToList();
                if (gone.Count > 0) { no($"{what} without its {string.Join(" and ", gone)}"); continue; }
                static string Damp(IEnumerable<(string Table, Dictionary<string, string> Row)> x, int type) => string.Join("\n", x.Where(y => SdbEdits.CaseDamping.IsTable(type, y.Table)).Select(y => y.Table.ToUpperInvariant() + Row(y.Row)));
                if (Damp(rows, type) != Damp(rowsWas, type)) step($"{what}: damping", e => e.SetCaseDamping(name, damping));
                if (changed.Count > 0) step($"{what}: {Said(changed)}", e => e.SetCaseSettings(name, changed));
                static string Timed(IEnumerable<(string Table, Dictionary<string, string> Row)> x, string t) => string.Join("\n", x.Where(y => y.Table.Equals(t, StringComparison.OrdinalIgnoreCase)).Select(y => Row(y.Row)));
                if (Timed(rows, loadTable) == Timed(rowsWas, loadTable)) continue;
                if (type is 2 or 10) step($"{what}: loads {Loads()}", e => e.SetCaseLoads(name, loads.Select(l => (l.Name, l.Factor)).ToList()));
                else step($"{what}: loads {Loads()}", e => e.SetTimedLoads(name, loads));
                continue;
            }
            var general = settings.Where(x => x.Table.EndsWith("1 - GENERAL", StringComparison.OrdinalIgnoreCase)).GroupBy(x => x.Field, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
            if (general.Count == 0) { no($"{what} with no general row"); continue; }
            var modal = S(r, "ModalCase");
            if (type is 4 or 5 or 6 && (!nowCases.TryGetValue(modal, out var mc) || S(mc, "Type") != "LinModal")) { no($"{what} ({(modal.Length == 0 ? "the Engine's row names no modal case" : modal + " is not a modal case")})"); continue; }
            step($"add {what}{(type is 4 or 5 or 6 ? " on " + modal : "")}: {Loads()}; {Said(settings)}", e =>
            {
                if (type == 4)
                    e.AddResponseSpectrumCase(name, modal, general.GetValueOrDefault("DirCombo", "SRSS"), Or(general, "ABSSF", 0), Or(general, "ConstDamp", 0.05), Or(general, "EccenRatio", 0),
                        loads.Select(l => (l.Name, l.Function, l.Factor, l.Angle)).ToList(), general.GetValueOrDefault("ModalCombo", "CQC"));
                else if (type == 10) e.AddPatternCase(name, 10, null, 0, 0, loads.Select(l => (l.Name, (string?)null, l.Factor, 0.0)).ToList());
                else e.AddHistoryCase(name, type, modal, (int)D(general, "OutSteps"), D(general, "StepSize"), loads);
                if (damping.Interpolated.Count > 0 || damping.Proportional is not null || damping.Overrides.Count > 0) e.SetCaseDamping(name, damping);
                e.SetCaseSettings(name, settings);
                if (S(r, "RunCase").Equals("No", StringComparison.OrdinalIgnoreCase)) e.SetField(definitions, e.FindRow(definitions, "Case", name), "RunCase", "No");
            });
        }
    }

    /// <summary>Where each case starts from, zero or the end of another (W1, W9), for new cases and those whose start changed, after every
    /// new case is in: a case can start from one that comes later. What no SAP2000 save shows is refused by name.</summary>
    static void CaseStarts(Dictionary<string, Dictionary<string, string>> was, Dictionary<string, Dictionary<string, string>> now, Action<string, Action<SdbEdits>> step, Action<string> no)
    {
        static string? Start(Dictionary<string, string>? r) => r is not null && S(r, "InitialCond") is { Length: > 0 } s && !s.Equals("Zero", StringComparison.OrdinalIgnoreCase) ? s : null;
        foreach (var (name, r) in now)
        {
            var old = was.GetValueOrDefault(name);
            var start = Start(r);
            var type = S(r, "Type");
            // A new modal case is a copy of one of the file's, with that one's start.
            if (old is null ? start is null && !(type == "LinModal" && was.Values.Any(x => S(x, "Type") == type && Start(x) is not null)) : S(r, "InitialCond").Length == 0 || start == Start(old)) continue;
            var from = start is null ? "" : now.TryGetValue(start, out var s) ? S(s, "Type") : "none";
            if (start is not null && !(from == "NonStatic" && type is "LinStatic" or "NonStatic" or "LinModal" or "LinDirHist" or "NonDirHist" or "LinBuckling" || from == type && type is "NonModHist" or "NonDirHist"))
                no($"{type} load case {name} from {start} (SAP2000 26.3's saves start one from a nonlinear static case, or from another nonlinear case of its kind)");
            else step($"{type} load case {name} from {(start is null ? "zero" : "the end of " + start)}", e => e.SetInitialCase(name, start));
            if (old is not null) old["InitialCond"] = S(r, "InitialCond");
        }
    }

    /// <summary>A case's damping from its rows in SAP2000's damping tables (W2, W3); a period in place of a frequency is turned into one.</summary>
    static SdbEdits.CaseDamping DampingOf(List<(string Table, Dictionary<string, string> Row)> rows, int type, out string? strange)
    {
        strange = null;
        List<(double, double)> at = [];
        List<(int, double)> modes = [];
        SdbEdits.CaseDamping.Proportion? proportion = null;
        foreach (var (table, r) in rows.Where(x => SdbEdits.CaseDamping.IsTable(type, x.Table)))
        {
            double Or0(string key) => S(r, key).Length > 0 ? D(r, key) : 0;
            if (table.EndsWith("INTERPOLATED DAMPING", StringComparison.OrdinalIgnoreCase)) at.Add((Or0("Frequency") > 0 ? Or0("Frequency") : Or0("Period") > 0 ? 1 / Or0("Period") : 0, Or0("Damping")));
            else if (table.EndsWith("OVERRIDES", StringComparison.OrdinalIgnoreCase)) modes.Add(((int)Or0("Mode"), Or0("Damping")));
            else switch (S(r, "SpecifyType").ToUpperInvariant())
            {
                case "" or "DIRECT": proportion = new(Or0("MassCoeff"), Or0("StiffCoeff")); break;
                case "PERIOD" when Or0("Period1") > 0 && Or0("Period2") > 0 && Or0("Period1") != Or0("Period2"):
                    proportion = SdbEdits.CaseDamping.Proportion.ByPeriod(Or0("Period1"), Or0("Damping1"), Or0("Period2"), Or0("Damping2")); break;
                case "FREQUENCY" when Or0("Frequency1") > 0 && Or0("Frequency2") > 0 && Or0("Frequency1") != Or0("Frequency2"):
                    proportion = SdbEdits.CaseDamping.Proportion.Between(Or0("Frequency1"), Or0("Damping1"), Or0("Frequency2"), Or0("Damping2")); break;
                default: strange = $"the damping {Row(r)} (proportional damping is given directly, or by two different periods or frequencies)"; break;
            }
        }
        return new(at, proportion, modes);
    }
}
