using System.Globalization;

namespace CsiProMax.ProgramFiles;

public static partial class SdbSave
{
    // History, response spectrum and buckling load cases: new ones, and settings and loads changed in one the file has, by
    // SAP2000's own tables (SdbEdits.CaseSettings.cs; SAP2000 26.3's saves S06, S07, V1 and V2, 2026-12-22).

    static readonly HashSet<string> CaseSettingTables = SdbEdits.CaseFields.Select(f => f.Table).ToHashSet(StringComparer.OrdinalIgnoreCase);

    static readonly HashSet<string> TimedLoadTables = new(StringComparer.OrdinalIgnoreCase)
        { SdbEdits.ModalHistory + "2 - LOAD ASSIGNMENTS", SdbEdits.DirectHistory + "2 - LOAD ASSIGNMENTS", SdbEdits.Spectrum + "2 - LOAD ASSIGNMENTS", SdbEdits.FrequencyHistory + "2 - LOAD ASSIGNMENTS" };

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
                // The additional modal damping's constant goes with its kind, and its highest frequency with there being any (NPQ10 M3, 2026-12-31).
                if (c.ContainsKey("MDampType") && !Is("MDampType", "Constant")) { c.Remove("MConstDamp"); if (Is("MDampType", "None")) c.Remove("MaxModFreq"); }
                string[] unused = table.StartsWith(SdbEdits.Spectrum, StringComparison.OrdinalIgnoreCase)
                    ? [.. Is("ModalCombo", "ABS") ? new[] { "GMCf1", "GMCf2", "PerRigid" } : [], .. Is("ModalCombo", "Double Sum") ? new string[0] : ["td"], .. Is("DirCombo", "ABS") ? new string[0] : ["ABSSF"]]
                    : table.StartsWith(SdbEdits.StaticCase, StringComparison.OrdinalIgnoreCase)
                    ? [.. Is("ResultsSave", "Final State") ? new[] { "MinNumState", "MaxNumState", "PosIncOnly" } : [], .. Is("LoadApp", "Full Load") ? new[] { "DisplType", "TargetDispl" } : []]
                    : Is("UseLineSrch", "No") ? ["LSPerIter", "LSTol", "LSStepFact"] : table.EndsWith("INTEGRATION PARAMETERS", StringComparison.OrdinalIgnoreCase) && S(c, "IntMethod").Length > 0
                    ? new[] { "Gamma", "Beta", "Alpha", "AlphaM", "Theta" }.Except(S(c, "IntMethod").ToUpperInvariant() switch
                        { "NEWMARK" => ["Gamma", "Beta"], "WILSON" => ["Theta"], "COLLOCATION" => ["Gamma", "Beta", "Theta"], "CHUNGHULBERT" => ["Gamma", "Beta", "Alpha", "AlphaM"], _ => ["Gamma", "Beta", "Alpha"] }).ToArray() : [];
                foreach (var k in unused) c.Remove(k);
                return c;
            }).ToList();
        }
        // Consider Collapse is said on a case's first row, and a case that considers none holds nothing (CD2, 2026-12-23).
        if (engine.TryGetValue(SdbEdits.CollapseTable, out var collapse))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            engine[SdbEdits.CollapseTable] = collapse = Collapsing(collapse).Select(r =>
            {
                var c = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
                if (seen.Add(S(c, "Case"))) c["IsCollapse"] = "Yes"; else c.Remove("IsCollapse");
                return c;
            }).ToList();
            if (collapse.Count == 0) engine.Remove(SdbEdits.CollapseTable);
        }
        foreach (var table in TimedLoadTables)
        {
            if (!engine.TryGetValue(table, out var rows)) continue;
            var spectrum = table.StartsWith(SdbEdits.Spectrum, StringComparison.OrdinalIgnoreCase);
            engine[table] = rows.Select(r =>
            {
                var c = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
                if (spectrum)
                {
                    if (SdbEdits.IsDisplaced(c)) foreach (var none in new[] { "CoordSys", "TransAccSF", "RotAccSF" }) c.Remove(none); // a pattern has no direction (DIL2)
                    if (SdbEdits.IsDisplaced(c) || S(c, "LoadType").StartsWith("Acc", StringComparison.OrdinalIgnoreCase)) c.Remove("LoadType");
                }
                else if (S(c, "LoadType").StartsWith("Acc", StringComparison.OrdinalIgnoreCase))
                {
                    c["LoadType"] = "Accel";
                    if (SdbEdits.AccelWays.Contains(S(c, "LoadName"))) c["LoadName"] = "Accel " + S(c, "LoadName");
                    if (S(c, "TransAccSF").Length == 0 && S(c, "RotAccSF").Length == 0 && c.Remove("LoadSF", out var sf)) c[S(c, "LoadName").Contains('R') ? "RotAccSF" : "TransAccSF"] = sf;
                }
                return c;
            }).ToList();
        }
    }

    /// <summary>The rows that name an object to remove, less those of a case whose first row says Consider Collapse is off.</summary>
    static IEnumerable<Dictionary<string, string>> Collapsing(IEnumerable<Dictionary<string, string>> rows) => rows.GroupBy(r => S(r, "Case"), StringComparer.Ordinal)
        .Where(g => !S(g.First(), "IsCollapse").Equals("No", StringComparison.OrdinalIgnoreCase)).SelectMany(g => g).Where(r => S(r, "ObjectName").Length > 0);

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
            var old = wasCases.GetValueOrDefault(name);
            if (S(r, "Type").ToUpperInvariant() is "LINFREQHIST") { FrequencyHistoryCase(name, r, old, was, now, handled, own, step, no); continue; }
            if (S(r, "Type").ToUpperInvariant() is "LINSTEADY" or "LINPOWER") { FrequencyCase(name, r, old, was, now, handled, own, step, no); continue; }
            if (S(r, "Type").ToUpperInvariant() is "LINMSSTAT" or "NONMSSTAT") { MultiStepCase(name, r, old, was, now, handled, own, step, no); continue; }
            if (type == 0) continue;
            // A new nonlinear static case is added by its own step (Plan).
            if (old is null && type is 2) continue;
            if (old is not null && S(old, "Type") != S(r, "Type")) continue;
            var rows = NonlinearRows(now, name).Where(x => !x.Table.Equals(definitions, StringComparison.OrdinalIgnoreCase)).ToList();
            var rowsWas = NonlinearRows(was, name).Where(x => !x.Table.Equals(definitions, StringComparison.OrdinalIgnoreCase)).ToList();
            static string All(IEnumerable<(string Table, Dictionary<string, string> Row)> x) => string.Join("\n", x.Select(y => y.Table.ToUpperInvariant() + Row(y.Row)));
            // The modal case of a direct history is that of its additional modal damping.
            var modalOf = type is 7 or 8 ? S(r, "ModalCase") : "";
            if (old is not null && All(rows) == All(rowsWas) && (type is not (7 or 8) || modalOf == S(old, "ModalCase"))) continue;
            foreach (var (t, x) in rows.Concat(rowsWas)) handled(t, x);
            var prefix = type switch { 4 => SdbEdits.Spectrum, 5 or 6 => SdbEdits.ModalHistory, 7 or 8 => SdbEdits.DirectHistory, 2 or 16 => SdbEdits.StaticCase, _ => SdbEdits.BucklingCase };
            // A static case has its loads in its first table, every other kind in its second (geometric nonlinearity of one there already, 2026-12-23).
            var loadTable = prefix + (type is 2 or 16 ? "1" : "2") + " - LOAD ASSIGNMENTS";
            var what = $"{S(r, "Type")} load case {name}";
            if (old is null)
            {
                handled(definitions, r);
                own(name);
            }
            // A staged case's stages and their operations (S08, V5), then its other settings as any case's.
            if (type == 16)
            {
                static bool Stage(string t) => t.StartsWith(StageTable, StringComparison.OrdinalIgnoreCase) || t.StartsWith(OperationTable, StringComparison.OrdinalIgnoreCase);
                var changed = All(rows.Where(x => Stage(x.Table))) != All(rowsWas.Where(x => Stage(x.Table)));
                var stages = StagesOf([.. rows.Where(x => Stage(x.Table))], out var wrong);
                if (changed && wrong is not null) { no($"{what} with {wrong}"); continue; }
                rows.RemoveAll(x => Stage(x.Table)); rowsWas.RemoveAll(x => Stage(x.Table));
                var said = $"{stages.Count} stage{(stages.Count == 1 ? "" : "s")} ({string.Join("; ", stages.Select(g => string.Join(", ", g.Operations.Select(q => $"{q.Operation} {q.ObjName}{(q.LoadName.Length > 0 ? $" {N(q.Factor)} {q.LoadName}" : "")}"))))})";
                if (old is null)
                {
                    var given = rows.Where(x => CaseSettingTables.Contains(x.Table)).SelectMany(x => x.Row.Where(kv => kv.Value.Length > 0 && kv.Key is not ("Case" or "GUID")).Select(kv => (x.Table, Field: kv.Key, kv.Value))).ToList();
                    if (rows.FirstOrDefault(x => !CaseSettingTables.Contains(x.Table)) is { Table: not null } more) { no($"{what}: {more.Table} ({Row(more.Row)}; no SAP2000 26.3 save has it)"); continue; }
                    if (given.Find(x => !SdbEdits.CaseFields.Any(f => f.Types.Contains(16) && f.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase) && f.Field.Equals(x.Field, StringComparison.OrdinalIgnoreCase))
                        && !SdbEdits.CaseWords.Any(w => w.Types.Contains(16) && w.Field == x.Field && w.Value.Equals(x.Value, StringComparison.OrdinalIgnoreCase))) is { Field: not null } odd) { no($"{what} with {odd.Field} {odd.Value} (no SAP2000 26.3 save has it)"); continue; }
                    step($"add {what}: {said}", e =>
                    {
                        e.AddStagedCase(name, stages);
                        if (given.Count > 0) e.SetCaseSettings(name, given);
                        if (S(r, "RunCase").Equals("No", StringComparison.OrdinalIgnoreCase)) e.SetField(definitions, e.FindRow(definitions, "Case", name), "RunCase", "No");
                    });
                    continue;
                }
                if (changed) step($"{what}: {said}", e => e.SetStages(name, stages));
                rows.RemoveAll(x => rowsWas.Exists(w => w.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase) && Row(w.Row) == Row(x.Row)));
                rowsWas.RemoveAll(w => !rows.Exists(x => x.Table.Equals(w.Table, StringComparison.OrdinalIgnoreCase)));
                if (rows.Count == 0) continue;
            }
            // The objects a nonlinear direct history removes: Consider Collapse (CD2 and CD3, 2026-12-23).
            List<SdbEdits.CollapseObject> gives = [], had = [];
            if (type == 8)
            {
                static bool IsCollapse((string Table, Dictionary<string, string> Row) x) => x.Table.Equals(SdbEdits.CollapseTable, StringComparison.OrdinalIgnoreCase);
                static List<SdbEdits.CollapseObject> Objects(IEnumerable<(string Table, Dictionary<string, string> Row)> x) => [.. Collapsing(x.Where(IsCollapse).Select(y => y.Row))
                    .Select(y => new SdbEdits.CollapseObject(S(y, "ObjectType"), S(y, "ObjectName"), D(y, "RemoveTime"), D(y, "Duration")))];
                (gives, had) = (Objects(rows), Objects(rowsWas));
                if (gives.Find(o => o.Refusal is not null) is { } not) { no($"{what} removing {not.Refusal}"); continue; }
                rows.RemoveAll(IsCollapse); rowsWas.RemoveAll(IsCollapse);
            }
            string Collapse() => gives.Count == 0 ? "no collapse" : $"collapse, removing {string.Join(", ", gives.Select(o => $"{o.ObjectType.ToLowerInvariant()} {o.ObjectName} at {N(o.RemoveTime)}"))}";
            if (rows.FirstOrDefault(x => !CaseSettingTables.Contains(x.Table) && !SdbEdits.CaseDamping.IsTable(type, x.Table) && !(type is 7 or 8 && SdbEdits.CaseDamping.IsTable(SdbEdits.CaseDamping.Additional, x.Table)) && !x.Table.Equals(loadTable, StringComparison.OrdinalIgnoreCase)
                && !(type == 4 && x.Table.Equals(SdbEdits.SpectrumOverrides, StringComparison.OrdinalIgnoreCase))) is { Table: not null } other)
            { no($"{what}: {other.Table} ({Row(other.Row)}; no SAP2000 26.3 save has it)"); continue; }
            var settings = rows.Where(x => CaseSettingTables.Contains(x.Table)).SelectMany(x => x.Row.Where(kv => kv.Value.Length > 0 && kv.Key is not ("Case" or "GUID")).Select(kv => (x.Table, Field: kv.Key, kv.Value))).ToList();
            string Said(IEnumerable<(string Table, string Field, string Value)> list) => string.Join(", ", list.Select(x => $"{x.Field} {x.Value}"));
            var unknown = settings.Where(x => !SdbEdits.CaseFields.Any(f => f.Types.Contains(type) && f.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase) && f.Field.Equals(x.Field, StringComparison.OrdinalIgnoreCase))
                && !SdbEdits.CaseWords.Any(w => w.Types.Contains(type) && w.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase) && w.Field == x.Field && w.Value.Equals(x.Value, StringComparison.OrdinalIgnoreCase))).ToList();
            if (unknown.Count > 0) { no($"{what} with {Said(unknown)} (no SAP2000 26.3 save has it)"); continue; }
            var damping = DampingOf(rows, type, out var strange);
            const int additional = SdbEdits.CaseDamping.Additional;
            var addedType = settings.Find(x => x.Field == "MDampType").Value ?? "";
            var hasAdded = type is 7 or 8 && addedType.Length > 0 && !addedType.Equals("None", StringComparison.OrdinalIgnoreCase);
            var added = DampingOf(hasAdded ? rows : [], additional, out var strangeToo);
            if ((strange ?? strangeToo) is { } odd1) { no($"{what} with {odd1}"); continue; }
            if (hasAdded && (!nowCases.TryGetValue(modalOf, out var mode) || S(mode, "Type") != "LinModal")) { no($"{what} with additional modal damping and no modal load case"); continue; }
            // The loads: patterns, and ground accelerations U1, U2 and U3 of the global system.
            static string Way(string s) => s.ToUpperInvariant().Replace("ACCEL ", "");
            double Or(Dictionary<string, string> x, string key, double none) => S(x, key).Length > 0 ? D(x, key) : none;
            var loadRows = rows.Where(x => x.Table.Equals(loadTable, StringComparison.OrdinalIgnoreCase)).Select(x => x.Row).ToList();
            bool Accel(Dictionary<string, string> x) => type == 4 ? !SdbEdits.IsDisplaced(x) : S(x, "LoadType").StartsWith("Acc", StringComparison.OrdinalIgnoreCase);
            if (loadRows.Count == 0 && type != 16) { no($"{what} with no load"); continue; }
            if (loadRows.Find(x => (Accel(x) ? !SdbEdits.AccelWays.Contains(Way(S(x, "LoadName"))) || type is 2 or 10 : type != 4 && !S(x, "LoadType").Equals("Load pattern", StringComparison.OrdinalIgnoreCase))) is { } bad)
            { no($"{what} with the load {Row(bad)} (load patterns and accelerations U1 to R3 are in SAP2000's saves)"); continue; }
            var loads = loadRows.Select(x => LoadOf(x, Accel(x))).ToList();
            string Loads() => string.Join(", ", loads.Select(l => $"{N(l.Factor)} {l.Name}{(l.Function.Length > 0 ? " " + l.Function : "")}{(l.Angle != 0 ? $" at {N(l.Angle)}" : "")}{(l.TimeFactor != 1 ? $", time x {N(l.TimeFactor)}" : "")}{(l.Arrival != 0 ? $", from {N(l.Arrival)}" : "")}"));
            // A spectrum case's own diaphragm eccentricities (F7, 2026-12-22).
            static List<(string, double)> Overrides(IEnumerable<(string Table, Dictionary<string, string> Row)> x) => [.. x.Where(y => y.Table.Equals(SdbEdits.SpectrumOverrides, StringComparison.OrdinalIgnoreCase)).Select(y => (S(y.Row, "Diaphragm"), D(y.Row, "Eccen")))];
            var (eccen, eccenWas) = (Overrides(rows), Overrides(rowsWas));
            string Eccentricities() => eccen.Count == 0 ? "no eccentricity overrides" : "eccentricity " + string.Join(", ", eccen.Select(x => $"{N(x.Item2)} on {x.Item1}"));
            if (old is not null)
            {
                if (!eccen.SequenceEqual(eccenWas)) step($"{what}: {Eccentricities()}", e => e.SetSpectrumOverrides(name, eccen));
                // The file's own settings are left as they are: only what differs is set.
                var changed = settings.Where(x => !rowsWas.Any(w => w.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase) && SdbEdits.SameSetting(S(w.Row, x.Field), x.Value))).ToList();
                // Each integration method has places of its own for its numbers, so another method takes them all, the ones that
                // read the same as the old method's too (Gamma 0.6 of both: form check 2026-12-23).
                if (changed.Exists(x => x.Field == "IntMethod")) changed.AddRange(settings.Where(x => x.Table.EndsWith("INTEGRATION PARAMETERS", StringComparison.OrdinalIgnoreCase) && !changed.Contains(x)));
                var gone = rowsWas.Where(w => CaseSettingTables.Contains(w.Table)).SelectMany(w => w.Row.Where(kv => kv.Value.Length > 0 && !rows.Any(x => x.Table.Equals(w.Table, StringComparison.OrdinalIgnoreCase))).Select(_ => w.Table)).Distinct().ToList();
                if (gone.Count > 0) { no($"{what} without its {string.Join(" and ", gone)}"); continue; }
                static string Damp(IEnumerable<(string Table, Dictionary<string, string> Row)> x, int type) => string.Join("\n", x.Where(y => SdbEdits.CaseDamping.IsTable(type, y.Table)).Select(y => y.Table.ToUpperInvariant() + Row(y.Row)));
                if (!gives.SequenceEqual(had)) step($"{what}: {Collapse()}", e => e.SetCollapse(name, gives));
                if (Damp(rows, type) != Damp(rowsWas, type)) step($"{what}: damping", e => e.SetCaseDamping(name, damping));
                if (hasAdded && (Damp(rows, additional) != Damp(rowsWas, additional) || modalOf != S(old, "ModalCase") || changed.Exists(x => x.Field == "MDampType"))) step($"{what}: additional modal damping by {modalOf}", e => e.SetCaseDamping(name, added, true, modalOf));
                if (type is 7 or 8) { if (modalOf.Length > 0) old["ModalCase"] = modalOf; else old.Remove("ModalCase"); }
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
            step($"add {what}{(type is 4 or 5 or 6 ? " on " + modal : "")}: {Loads()}; {Said(settings)}{(eccen.Count > 0 ? "; " + Eccentricities() : "")}{(gives.Count > 0 ? "; " + Collapse() : "")}", e =>
            {
                if (type == 4)
                {
                    e.AddResponseSpectrumCase(name, modal, general.GetValueOrDefault("DirCombo", "SRSS"), Or(general, "ABSSF", 0), Or(general, "ConstDamp", 0.05), Or(general, "EccenRatio", 0),
                        loads.Select(l => (l.Name, l.Function, l.Factor, l.Angle)).ToList(), general.GetValueOrDefault("ModalCombo", "CQC"));
                    // Accelerations in another coordinate system (C1k, 2026-12-23).
                    if (loads.Exists(l => !l.System.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase))) e.SetTimedLoads(name, loads);
                }
                else if (type == 10) e.AddPatternCase(name, 10, null, 0, 0, loads.Select(l => (l.Name, (string?)null, l.Factor, 0.0)).ToList());
                else e.AddHistoryCase(name, type, modal, (int)D(general, "OutSteps"), D(general, "StepSize"), loads);
                if (damping.Interpolated.Count > 0 || damping.Proportional is not null || damping.Overrides.Count > 0) e.SetCaseDamping(name, damping);
                if (hasAdded) e.SetCaseDamping(name, added, true, modalOf);
                e.SetCaseSettings(name, settings);
                if (gives.Count > 0) e.SetCollapse(name, gives);
                if (eccen.Count > 0) e.SetSpectrumOverrides(name, eccen);
                if (S(r, "RunCase").Equals("No", StringComparison.OrdinalIgnoreCase)) e.SetField(definitions, e.FindRow(definitions, "Case", name), "RunCase", "No");
            });
        }
    }

    /// <summary>The rows of staged construction, steady state and power spectral density cases as SAP2000 exports them: what a row leaves
    /// out is SAP2000's default (S08), and what its own choices do not use is left out (V5).</summary>
    static void KeptCasesAsExported(Dictionary<string, List<Dictionary<string, string>>> engine)
    {
        const string definitions = "LOAD CASE DEFINITIONS";
        if (!engine.TryGetValue(definitions, out var cases) || !cases.Exists(c => S(c, "Type").ToUpperInvariant() is "STAGEDCONST" or "LINSTEADY" or "LINPOWER")) return;
        static void Fill(Dictionary<string, string> r, params (string Field, string Value)[] defaults) { foreach (var (f, v) in defaults) if (S(r, f).Length == 0) r[f] = v; }
        static void Drop(Dictionary<string, string> r, params string[] fields) { foreach (var f in fields) r.Remove(f); }
        List<Dictionary<string, string>> Of(string table, string name, bool one = false)
        {
            if (!engine.TryGetValue(table, out var rows)) { if (!one) return []; engine[table] = rows = []; }
            for (var i = 0; i < rows.Count; i++) if (S(rows[i], "Case") == name) rows[i] = new(rows[i], StringComparer.OrdinalIgnoreCase);
            var own = rows.Where(x => S(x, "Case") == name).ToList();
            if (own.Count == 0 && one) { own.Add(new(StringComparer.OrdinalIgnoreCase) { ["Case"] = name }); rows.Add(own[0]); }
            return own;
        }
        // What a stage does to an object or a group that is deleted goes with it (line 910 of the 0.5.3 test, 2027-01-02).
        if (engine.TryGetValue(OperationTable, out var operations))
        {
            bool There(string table, string field, string name) => engine.GetValueOrDefault(table)?.Exists(r => S(r, field).Equals(name, StringComparison.OrdinalIgnoreCase)) == true;
            engine[OperationTable] = [.. operations.Where(o => S(o, "ObjType") is var type && S(o, "ObjName") is { Length: > 0 } name && type.ToUpperInvariant() switch
            {
                "FRAME" or "CABLE" or "TENDON" or "AREA" or "SOLID" or "LINK" => There("CONNECTIVITY - " + type.ToUpperInvariant(), type, name),
                "GROUP" => name.Equals("ALL", StringComparison.OrdinalIgnoreCase) || !There("GROUPS 1 - DEFINITIONS", "GroupName", "ALL") || There("GROUPS 1 - DEFINITIONS", "GroupName", name),
                _ => true,
            })];
            if (engine[OperationTable].Count == 0) engine.Remove(OperationTable);
        }
        engine[definitions] = cases = cases.Select(c => new Dictionary<string, string>(c, StringComparer.OrdinalIgnoreCase)).ToList();
        foreach (var c in cases)
        {
            var (type, name) = (S(c, "Type").ToUpperInvariant(), S(c, "Case"));
            if (type is not ("STAGEDCONST" or "LINSTEADY" or "LINPOWER")) continue;
            Fill(c, ("DesTypeOpt", "Prog Det"), ("DesignType", "Other"), ("DesActOpt", "Prog Det"), ("RunCase", "Yes"));
            if (type == "STAGEDCONST")
            {
                Fill(c, ("InitialCond", "Zero"), ("DesignAct", "Staged"));
                var settings = Of(StaticNonlinear, name, one: true)[0];
                Fill(settings, [("GeoNonLin", "None"), ("StageSave", "End of Final Stage"), ("StageMinIns", "1"), ("StageMinTD", "1"), ("TimeDepMat", "No"), .. NonlinearDefaults[StaticNonlinear].Where(d => d.Key is not ("GeoNonLin" or "ResultsSave")).Select(d => (d.Key, d.Value))]);
                foreach (var x in Of(StageTable, name)) Fill(x, ("Duration", "0"), ("Output", "No"));
                foreach (var x in Of(OperationTable, name))
                {
                    Fill(x, ("ObjType", "Group"));
                    var operation = S(x, "Operation").ToUpperInvariant();
                    if (operation == "ADD STRUCTURE") Fill(x, ("Age", "0")); else Drop(x, "Age");
                    if (operation is "LOAD OBJECTS" or "LOAD OBJECTS IF ADDED") Fill(x, ("LoadType", "Load pattern"), ("LoadSF", "1")); else Drop(x, "LoadType", "LoadName", "LoadSF");
                }
                continue;
            }
            var prefix = $"CASE - {(type == "LINSTEADY" ? "STEADY STATE" : "POWER SPECTRAL DENSITY")} ";
            Fill(Of(prefix + "1 - GENERAL", name, one: true)[0], ("SolType", "Direct"), ("FirstFreq", "0"), ("LastFreq", "1"), ("NumFreqInc", "1"), ("DampingType", "Constant"));
            if (!engine.Any(t => t.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && t.Key.EndsWith("INTERPOLATED DAMPING", StringComparison.OrdinalIgnoreCase) && t.Value.Exists(x => S(x, "Case") == name)))
                Fill(Of(prefix + "6 - CONSTANT DAMPING", name, one: true)[0], ("MassCoeff", "0"), ("StiffCoeff", "0.05"));
            // SAP2000's own export says nothing in this field (V5); its table 3 of a case that adds none has no row.
            foreach (var g in Of(prefix + "1 - GENERAL", name)) g.Remove("AddFreqs");
            if (engine.TryGetValue(prefix + "3 - ADDED FREQUENCIES GENERAL", out var adds)) adds.RemoveAll(x => S(x, "Case") == name && !Yes(x, "AddMFreq") && !Yes(x, "AddMDev") && !Yes(x, "AddSpFreq"));
            var loads = Of(prefix + "2 - LOAD ASSIGNMENTS", name);
            foreach (var l in loads)
            {
                Fill(l, ("PhaseAngle", "0"));
                if (!S(l, "LoadType").StartsWith("Acc", StringComparison.OrdinalIgnoreCase)) { Fill(l, ("LoadType", "Load pattern"), ("LoadSF", "1")); continue; }
                l["LoadType"] = "Accel";
                if (S(l, "LoadName") is "U1" or "U2" or "U3") l["LoadName"] = "Accel " + S(l, "LoadName");
                if (S(l, "TransAccSF").Length == 0 && l.Remove("LoadSF", out var factor)) l["TransAccSF"] = factor;
                Fill(l, ("TransAccSF", "1"), ("CoordSys", "GLOBAL"), ("Angle", "0"));
            }
            // The design action is the program's own: Other with no load, Non-Composite with loads (S08, V5).
            if (S(c, "DesActOpt").Equals("Prog Det", StringComparison.OrdinalIgnoreCase)) c["DesignAct"] = loads.Count == 0 ? "Other" : "Non-Composite";
            // SAP2000 shows the modal case in place of a start (W7).
            if (S(c, "ModalCase").Length > 0) c.Remove("InitialCond"); else Fill(c, ("InitialCond", "Zero"));
        }
    }

    const string StaticNonlinear = SdbEdits.StaticCase + "4 - NONLINEAR PARAMETERS";
    const string StageTable = SdbEdits.StaticCase + "5 - NONLINEAR STAGE DEFINITIONS", OperationTable = SdbEdits.StaticCase + "6 - NONLINEAR STAGE DATA";

    /// <summary>The stages the rows of SAP2000's two stage tables give, in the stages' order; <paramref name="wrong"/> says what no save shows.</summary>
    static List<SdbEdits.Stage> StagesOf(List<(string Table, Dictionary<string, string> Row)> rows, out string? wrong)
    {
        List<Dictionary<string, string>> Of(string table) => rows.Where(x => x.Table.Equals(table, StringComparison.OrdinalIgnoreCase)).Select(x => x.Row).ToList();
        List<Dictionary<string, string>> stages = [.. Of(StageTable).OrderBy(x => D(x, "Stage"))], operations = Of(OperationTable);
        string? odd = null;
        if (stages.Count == 0) odd = "no stage";
        else if (stages.Select((x, i) => D(x, "Stage") == i + 1).Contains(false)) odd = "stages not numbered from 1 on";
        else if (operations.Find(o => !stages.Exists(x => S(x, "Stage") == S(o, "Stage"))) is { } lost) odd = $"an operation of stage {S(lost, "Stage")}, which is not there";
        foreach (var x in stages) if (x.FirstOrDefault(kv => kv.Value.Length > 0 && kv.Key is not ("Case" or "Stage" or "Duration" or "Output" or "OutputName" or "Comment" or "GUID")) is { Key: not null } f) odd ??= $"{f.Key} {f.Value} in stage {S(x, "Stage")}";
        foreach (var o in operations)
        {
            var at = $"stage {S(o, "Stage")}: {S(o, "Operation")} {S(o, "ObjName")}";
            if (o.FirstOrDefault(kv => kv.Value.Length > 0 && kv.Key is not ("Case" or "Stage" or "Operation" or "ObjType" or "ObjName" or "Age" or "LoadType" or "LoadName" or "LoadSF" or "GUID")) is { Key: not null } f) odd ??= $"{f.Key} {f.Value} in {at}";
            if (S(o, "Operation").ToUpperInvariant() is not ("ADD STRUCTURE" or "REMOVE STRUCTURE" or "LOAD OBJECTS" or "LOAD OBJECTS IF ADDED")) odd ??= $"{at} (Add Structure, Remove Structure, Load Objects and Load Objects If Added are SAP2000's)";
            if (S(o, "ObjType").ToUpperInvariant() is not ("GROUP" or "FRAME" or "AREA" or "CABLE" or "TENDON" or "SOLID" or "LINK")) odd ??= $"{at}, a {S(o, "ObjType")}";
            if (S(o, "Operation").StartsWith("Load Objects", StringComparison.OrdinalIgnoreCase) && !S(o, "LoadType").Equals("Load pattern", StringComparison.OrdinalIgnoreCase)) odd ??= $"{at} with load type {S(o, "LoadType")}";
        }
        wrong = odd is null ? null : odd + (odd.StartsWith("no ", StringComparison.Ordinal) ? "" : " (no SAP2000 26.3 save has it)");
        return [.. stages.Select(x => new SdbEdits.Stage(D(x, "Duration"),
            [.. operations.Where(o => S(o, "Stage") == S(x, "Stage")).Select(o => new SdbEdits.StageOperation(S(o, "Operation"), S(o, "ObjType"), S(o, "ObjName"), S(o, "Age").Length > 0 ? D(o, "Age") : 0,
                S(o, "LoadName"), S(o, "LoadSF").Length > 0 ? D(o, "LoadSF") : S(o, "LoadName").Length > 0 ? 1 : 0))],
            S(x, "Output").Equals("Yes", StringComparison.OrdinalIgnoreCase), S(x, "OutputName"), S(x, "Comment")))];
    }

    /// <summary>One load of a history or spectrum case from its row: a pattern's factor is LoadSF, an acceleration's TransAccSF, a rotation's RotAccSF (C1k).</summary>
    static SdbEdits.TimedLoad LoadOf(Dictionary<string, string> x, bool accel)
    {
        double Or(string key, double none) => S(x, key).Length > 0 ? D(x, key) : none;
        var way = S(x, "LoadName").ToUpperInvariant().Replace("ACCEL ", "");
        return new(accel, accel ? way : S(x, "LoadName"), S(x, "Function"), accel ? Or(way.StartsWith('R') ? "RotAccSF" : "TransAccSF", Or("LoadSF", 1)) : Or("LoadSF", 1),
            Or("TimeFactor", 1), Or("ArrivalTime", 0), Or("Angle", 0), S(x, "CoordSys") is { Length: > 0 } system ? system : "GLOBAL");
    }

    /// <summary>A linear history in the frequency domain that is new or not as the file has it (C1j, 2026-12-23).</summary>
    static void FrequencyHistoryCase(string name, Dictionary<string, string> r, Dictionary<string, string>? old, Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        Action<string, Dictionary<string, string>> handled, Action<string> own, Action<string, Action<SdbEdits>> step, Action<string> no)
    {
        const string definitions = "LOAD CASE DEFINITIONS";
        if (old is not null && S(old, "Type") != S(r, "Type")) return;
        List<(string Table, Dictionary<string, string> Row)> Of(Dictionary<string, List<Dictionary<string, string>>> t) => NonlinearRows(t, name).Where(x => !x.Table.Equals(definitions, StringComparison.OrdinalIgnoreCase)).ToList();
        List<(string Table, Dictionary<string, string> Row)> rows = Of(now), rowsWas = Of(was);
        static string All(IEnumerable<(string Table, Dictionary<string, string> Row)> x) => string.Join("\n", x.Select(y => y.Table.ToUpperInvariant() + Row(y.Row)));
        if (old is not null && All(rows) == All(rowsWas) && Yes(old, "IncludeSSI") == Yes(r, "IncludeSSI")) return;
        if (old is not null) { if (S(r, "IncludeSSI").Length > 0) old["IncludeSSI"] = S(r, "IncludeSSI"); else old.Remove("IncludeSSI"); }
        foreach (var (t, x) in rows.Concat(rowsWas)) handled(t, x);
        var what = $"LinFreqHist load case {name}";
        if (old is null) { handled(definitions, r); own(name); }
        List<Dictionary<string, string>> Rows(string table) => rows.Where(x => x.Table.Equals(SdbEdits.FrequencyHistory + table, StringComparison.OrdinalIgnoreCase)).Select(x => x.Row).ToList();
        List<Dictionary<string, string>> general = Rows("1 - GENERAL"), loads = Rows("2 - LOAD ASSIGNMENTS"), damping = Rows("3 - CONSTANT DAMPING"), integration = Rows("5 - INTEGRATION PARAMETERS"), byFrequency = Rows("4 - INTERPOLATED DAMPING"),
            control = Rows("6 - SSI CONTROL PARAMETERS"), waves = Rows("7 - SSI WAVE FIELD PARAMETERS"), ratios = Rows("8 - SSI WAVE COMPOSITION RATIOS"), response = Rows("9 - SSI RESPONSE INTERPOLATION");
        if (rows.Count != general.Count + loads.Count + damping.Count + integration.Count + byFrequency.Count + control.Count + waves.Count + ratios.Count + response.Count || control.Count > 1 || waves.Count > 1 || general.Count > 1 || damping.Count > 1 || integration.Count > 1)
        { no($"{what}: {string.Join(", ", rows.Select(x => x.Table).Distinct())} (its rows are not as SAP2000's save has them)"); return; }
        Dictionary<string, string> First(List<Dictionary<string, string>> x) => x.FirstOrDefault() ?? new(StringComparer.OrdinalIgnoreCase);
        var (g, d, i) = (First(general), First(damping), First(integration));
        string? odd = null;
        void Only(Dictionary<string, string> x, params string[] known) { foreach (var kv in x) if (kv.Value.Length > 0 && kv.Key is not ("Case" or "GUID") && !known.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)) odd ??= $"{kv.Key} {kv.Value}"; }
        Only(g, "HistoryType", "OutSteps", "StepSize", "DampingType");
        Only(d, "MassCoeff", "StiffCoeff");
        Only(i, "SubSteps", "PadFact", "TimeStepAdj");
        foreach (var l in loads) Only(l, "LoadType", "LoadName", "Function", "LoadSF", "TransAccSF", "RotAccSF", "TimeFactor", "ArrivalTime", "CoordSys", "Angle");
        if (S(g, "HistoryType").ToUpperInvariant() is not ("" or "TRANSIENT" or "PERIODIC")) odd ??= $"HistoryType {S(g, "HistoryType")}";
        // SAP2000 takes None, Increase and Decrease and no other word (CK3-adjust, 2026-12-31).
        var adjust = S(i, "TimeStepAdj").Length == 0 ? 0 : Array.FindIndex(SdbEdits.TimeStepAdjustments, x => x.Equals(S(i, "TimeStepAdj"), StringComparison.OrdinalIgnoreCase));
        if (adjust < 0) odd ??= $"TimeStepAdj {S(i, "TimeStepAdj")}";
        var hysteretic = Hysteretic(g, d, byFrequency, ref odd);
        var soil = S(r, "IncludeSSI").Length > 0 ? Yes(r, "IncludeSSI") ? SoilOf(control, waves, ratios, response, ref odd) : null : control.Count > 0 ? SoilOf(control, waves, ratios, response, ref odd) : null;
        bool Accel(Dictionary<string, string> l) => S(l, "LoadType").StartsWith("Acc", StringComparison.OrdinalIgnoreCase);
        if (loads.Find(l => Accel(l) ? !SdbEdits.AccelWays.Contains(S(l, "LoadName").ToUpperInvariant().Replace("ACCEL ", "")) : !S(l, "LoadType").Equals("Load pattern", StringComparison.OrdinalIgnoreCase)) is { } strange) odd ??= $"the load {Row(strange)}";
        if (loads.Count == 0) odd ??= "no load";
        if (odd is not null) { no($"{what} with {odd} (no SAP2000 26.3 save has it)"); return; }
        double Or(Dictionary<string, string> x, string key, double none) => S(x, key).Length > 0 ? D(x, key) : none;
        // What a row leaves out is what SAP2000's records keep there with no such case: no mass part, 0.05, one sub-step, padding 2.
        var settings = new SdbEdits.FrequencyHistorySettings(S(g, "HistoryType").Equals("Periodic", StringComparison.OrdinalIgnoreCase), (int)Or(g, "OutSteps", 100), Or(g, "StepSize", 0.1),
            hysteretic, (int)Or(i, "SubSteps", 1), Or(i, "PadFact", 2), adjust, soil);
        var list = loads.Select(l => LoadOf(l, Accel(l))).ToList();
        step($"{(old is null ? "add " : "")}{what}: {settings.Steps} steps of {N(settings.StepSize)}, damping {Said(hysteretic)}, {settings.SubSteps} sub-steps, padding {N(settings.PadFactor)}{(adjust > 0 ? ", time step " + SdbEdits.TimeStepAdjustments[adjust].ToLowerInvariant() : "")}{(soil is null ? "" : $", on soil profile {soil.Profile}")}, {string.Join(", ", list.Select(l => $"{N(l.Factor)} {l.Name} {l.Function}"))}", e =>
        {
            if (old is null) e.AddFrequencyHistory(name, settings, list, S(r, "ModalCase")); else e.SetFrequencyHistory(name, settings, list);
            if (old is null && S(r, "RunCase").Equals("No", StringComparison.OrdinalIgnoreCase)) e.SetField(definitions, e.FindRow(definitions, "Case", name), "RunCase", "No");
        });
    }

    static string Said(SdbEdits.HystereticDamping d) => d.ByFrequency.Count > 0 ? $"at {d.ByFrequency.Count} frequencies" : $"{N(d.Mass)} and {N(d.Stiffness)}";

    /// <summary>A case's hysteretic damping from its rows, constant or by frequency (CK3-damping, 2026-12-31).</summary>
    static SdbEdits.HystereticDamping Hysteretic(Dictionary<string, string> general, Dictionary<string, string> constant, List<Dictionary<string, string>> byFrequency, ref string? odd)
    {
        var word = S(general, "DampingType").ToUpperInvariant();
        if (word is not ("" or "CONSTANT" or "INTERPOLATED")) odd ??= $"DampingType {S(general, "DampingType")}";
        if (word == "INTERPOLATED" && byFrequency.Count == 0) odd ??= "interpolated damping and no frequency";
        // SAP2000 shows the units in the first row only.
        var units = byFrequency.Select(x => S(x, "FreqUnits")).FirstOrDefault(x => x.Length > 0) ?? "Hz";
        if (units.ToUpperInvariant() is not ("HZ" or "RPM")) odd ??= $"FreqUnits {units}";
        if (byFrequency.FirstOrDefault(x => new[] { "Frequency", "MassCoeff", "StiffCoeff" }.Any(k => S(x, k).Length == 0)) is { } part) odd ??= $"the damping row {Row(part)}";
        double Or(string key, double none) => S(constant, key).Length > 0 ? D(constant, key) : none;
        return odd is not null || word == "CONSTANT" || byFrequency.Count == 0 ? SdbEdits.HystereticDamping.Constant(Or("MassCoeff", 0), Or("StiffCoeff", 0.05))
            : new(0, 0.05, [.. byFrequency.Select(x => new SdbEdits.DampingAt(D(x, "Frequency"), D(x, "MassCoeff"), D(x, "StiffCoeff"))).OrderBy(x => x.Frequency)], units.Equals("RPM", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A history's soil-structure interaction from SAP2000's tables 6 to 9 (CK3-soil, 2026-12-31). What a row leaves out is what SAP2000's records have there.</summary>
    static SdbEdits.SoilInteraction? SoilOf(List<Dictionary<string, string>> control, List<Dictionary<string, string>> waves, List<Dictionary<string, string>> ratios, List<Dictionary<string, string>> response, ref string? odd)
    {
        Dictionary<string, string> none = new(StringComparer.OrdinalIgnoreCase);
        var (c, w) = (control.FirstOrDefault() ?? none, waves.FirstOrDefault() ?? none);
        double Or(Dictionary<string, string> x, string key, double other) => S(x, key).Length > 0 ? D(x, key) : other;
        if (S(c, "SoilProfile").Length == 0) { odd ??= "soil-structure interaction and no soil profile"; return null; }
        var type = S(w, "WaveType") switch { "" => 1, var t when t.Equals(SdbEdits.WavesRSP, StringComparison.OrdinalIgnoreCase) => 1, var t when t.Equals(SdbEdits.WavesSHL, StringComparison.OrdinalIgnoreCase) => 2, _ => 0 };
        if (type == 0) { odd ??= $"WaveType {S(w, "WaveType")}"; return null; }
        // The waves of the other type stay as SAP2000 has them in every case: included, at 0 degrees, their share 1.
        bool In(int of, string key) => of != type || S(w, key).Length == 0 || Yes(w, key);
        bool r = In(1, "IncludeR"), sv = In(1, "IncludeSV"), p = In(1, "IncludeP"), sh = In(2, "IncludeSH"), l = In(2, "IncludeL");
        if (type == 1 ? !(r || sv || p) : !(sh || l)) { odd ??= "no wave included"; return null; }
        double Share(Dictionary<string, string> x, int of, bool on, string key, int among) => of != type ? 1 : !on ? 0 : Or(x, key, 1.0 / among);
        int first = new[] { r, sv, p }.Count(x => x), second = new[] { sh, l }.Count(x => x);
        var list = (ratios.Count > 0 ? ratios : [none]).Select(x => new SdbEdits.WaveRatio(Or(x, "Frequency", 0), Share(x, 1, r, "RWaveRatio", first), Share(x, 1, sv, "SVWaveRatio", first), Share(x, 1, p, "PWaveRatio", first), Share(x, 2, sh, "SHWaveRatio", second), Share(x, 2, l, "LWaveRatio", second)))
            .OrderBy(x => x.Frequency).ToList();
        var radius = S(c, "RadiusType").ToUpperInvariant();
        if (radius is not ("" or "AUTO" or "USER")) odd ??= $"RadiusType {S(c, "RadiusType")}";
        var usual = SdbEdits.ResponseFrequencies.Default;
        var a = response.FirstOrDefault() ?? none;
        List<double> Values(string key) => response.Where(x => S(x, key).Length > 0).Select(x => D(x, key)).ToList();
        var (deviations, specified) = (Values("Deviation"), Values("SpecFreq"));
        var answer = new SdbEdits.ResponseFrequencies(Yes(a, "IsFreqReInt"), S(a, "IsMaxFreq").Length == 0 || Yes(a, "IsMaxFreq"), Or(a, "MaxFreq", usual.Max), S(a, "ModalCase") is { Length: > 0 } modal ? modal : null, Yes(a, "IsUnifInc"), Or(a, "FirstFreq", usual.First), Or(a, "LastFreq", usual.Last), (int)Or(a, "NumFreqInc", usual.Steps),
            Yes(a, "IsModalFreq"), Yes(a, "IsDeviation"), deviations, Yes(a, "IsSpecFreq"), specified);
        return new(S(c, "SoilProfile"), Or(c, "TopSoilElev", 0), Or(c, "X", 0), Or(c, "Y", 0), S(c, "ZLayer"), radius == "USER" ? Or(c, "UserRadius", 1) : null, (int)Or(c, "NumLayersHS", 5), type, Or(w, "AngleProp", 0),
            r, sv, p, sh, l, Or(w, "IncAngleSV", 0), Or(w, "IncAngleP", 0), Or(w, "IncAngleSH", 0), list, answer);
    }

    /// <summary>Define > Soil Profiles: new and changed ones (CK3-profiles, 2026-12-31). Returns the names of those deleted.</summary>
    static List<string> SoilProfiles(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, Action<string, Dictionary<string, string>> handled, Action<string> own, Action<string, Action<SdbEdits>> step, Action<string> no)
    {
        const string table = "SOIL PROFILE DEFINITIONS";
        List<IGrouping<string, Dictionary<string, string>>> Of(Dictionary<string, List<Dictionary<string, string>>> t) => [.. (t.GetValueOrDefault(table) ?? []).GroupBy(x => S(x, "SoilProName"))];
        static string All(IEnumerable<Dictionary<string, string>> x) => string.Join("\n", x.Select(y => Row(y) + S(y, "Notes")));
        var (had, has) = (Of(was), Of(now));
        foreach (var x in had.Concat(has).SelectMany(g => g)) handled(table, x);
        foreach (var g in has)
        {
            if (had.Find(h => h.Key == g.Key) is { } old && All(old) == All(g)) continue;
            string Any(string key) => g.Select(x => S(x, key)).FirstOrDefault(x => x.Length > 0) ?? "";
            var half = Any("IsHalfSpace").Equals("Yes", StringComparison.OrdinalIgnoreCase);
            if (g.Key.Length == 0 || g.Any(x => S(x, "Material").Length == 0 || S(x, "Thickness").Length == 0) || half && Any("HSMaterial").Length == 0) { no($"soil profile {g.Key}: each layer has a name, a material and a thickness, and a half space its material"); continue; }
            List<SdbEdits.SoilLayer> layers = [];
            foreach (var x in g)
            {
                var colour = S(x, "Color");
                var code = colour.Length == 0 ? 255 : SdbModel.Colors.FirstOrDefault(kv => kv.Value.Equals(colour, StringComparison.OrdinalIgnoreCase)) is { Value: not null } kv ? kv.Key : long.TryParse(colour, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : -1;
                if (code < 0) { no($"soil profile {g.Key} with the colour {colour}"); break; }
                layers.Add(new(S(x, "LayerName") is { Length: > 0 } layer ? layer : $"Layer{layers.Count + 1}", S(x, "Material"), D(x, "Thickness"), code));
            }
            if (layers.Count != g.Count()) continue;
            own(g.Key);
            var made = new SdbEdits.SoilProfile(g.Key, layers, half, half ? Any("HSMaterial") : null, Any("Notes"));
            step($"{(had.Exists(h => h.Key == g.Key) ? "set" : "add")} soil profile {g.Key}: {layers.Count} layers{(half ? " on a half space of " + made.HalfSpaceMaterial : "")}", e => e.SetSoilProfile(made));
        }
        List<string> gone = [.. had.Select(h => h.Key).Where(h => !has.Exists(x => x.Key == h))];
        gone.ForEach(own);
        return gone;
    }

    /// <summary>A steady state or power spectral density case that is new or not as the file has it (S08, V5, W7).</summary>
    static void FrequencyCase(string name, Dictionary<string, string> r, Dictionary<string, string>? old, Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        Action<string, Dictionary<string, string>> handled, Action<string> own, Action<string, Action<SdbEdits>> step, Action<string> no)
    {
        const string definitions = "LOAD CASE DEFINITIONS";
        var steady = S(r, "Type").Equals("LinSteady", StringComparison.OrdinalIgnoreCase);
        if (old is not null && S(old, "Type") != S(r, "Type")) return;
        List<(string Table, Dictionary<string, string> Row)> Of(Dictionary<string, List<Dictionary<string, string>>> t) => NonlinearRows(t, name).Where(x => !x.Table.Equals(definitions, StringComparison.OrdinalIgnoreCase)).ToList();
        List<(string Table, Dictionary<string, string> Row)> rows = Of(now), rowsWas = Of(was);
        static string All(IEnumerable<(string Table, Dictionary<string, string> Row)> x) => string.Join("\n", x.Select(y => y.Table.ToUpperInvariant() + Row(y.Row)));
        if (old is not null && All(rows) == All(rowsWas) && S(r, "ModalCase") == S(old, "ModalCase") && S(r, "DesignAct") == S(old, "DesignAct")) return;
        foreach (var (t, x) in rows.Concat(rowsWas)) handled(t, x);
        var what = $"{S(r, "Type")} load case {name}";
        if (old is null) { handled(definitions, r); own(name); }
        else
        {
            // A case with a modal case shows no start (KeptCasesAsExported above). With the modal case taken off it starts from
            // zero as it did: that is no change of start, and it was refused as one (S08 into V5, 2026-12-23).
            if (S(old, "ModalCase").Length > 0 && S(old, "InitialCond").Length == 0 && S(r, "InitialCond").Equals("Zero", StringComparison.OrdinalIgnoreCase)) old["InitialCond"] = "Zero";
            foreach (var key in S(r, "InitialCond").Length > 0 ? new[] { "ModalCase", "DesignAct" } : ["ModalCase", "InitialCond", "DesignAct"]) if (S(r, key).Length > 0) old[key] = S(r, key); else old.Remove(key);
        }
        var prefix = $"CASE - {(steady ? "STEADY STATE" : "POWER SPECTRAL DENSITY")} ";
        List<Dictionary<string, string>> Rows(string table) => rows.Where(x => x.Table.Equals(prefix + table, StringComparison.OrdinalIgnoreCase)).Select(x => x.Row).ToList();
        List<Dictionary<string, string>> general = Rows("1 - GENERAL"), loads = Rows("2 - LOAD ASSIGNMENTS"), damping = Rows("6 - CONSTANT DAMPING"), byFrequency = Rows("7 - INTERPOLATED DAMPING"), more = Rows("3 - ADDED FREQUENCIES GENERAL"), deviations = Rows("4 - ADDED FREQUENCY DEVIATIONS"), specified = Rows("5 - ADDED SPECIFIED FREQUENCIES");
        if (rows.Count != general.Count + loads.Count + damping.Count + byFrequency.Count + more.Count + deviations.Count + specified.Count || more.Count > 1 || general.Count > 1 || damping.Count > 1)
        { no($"{what}: {string.Join(", ", rows.Select(x => x.Table).Distinct())} (frequencies by first, last and number, damping and loads are in SAP2000's saves)"); return; }
        var g = general.FirstOrDefault() ?? new(StringComparer.OrdinalIgnoreCase);
        var d = damping.FirstOrDefault() ?? new(StringComparer.OrdinalIgnoreCase);
        string? odd = null;
        void Only(Dictionary<string, string> x, params string[] known) { foreach (var kv in x) if (kv.Value.Length > 0 && kv.Key is not ("Case" or "GUID") && !known.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)) odd ??= $"{kv.Key} {kv.Value}"; }
        Only(g, "SolType", "FirstFreq", "LastFreq", "NumFreqInc", "DampingType");
        Only(d, "MassCoeff", "StiffCoeff");
        foreach (var l in loads) Only(l, "LoadType", "LoadName", "Function", "LoadSF", "TransAccSF", "PhaseAngle", "CoordSys", "Angle");
        var modes = S(g, "SolType").Equals("Modal", StringComparison.OrdinalIgnoreCase);
        if (!modes && S(g, "SolType").ToUpperInvariant() is not ("" or "DIRECT")) odd ??= $"SolType {S(g, "SolType")}";
        var hysteretic = Hysteretic(g, d, byFrequency, ref odd);
        if (loads.Find(l => S(l, "CoordSys").ToUpperInvariant() is not ("" or "GLOBAL")) is { } system) odd ??= $"a load in {S(system, "CoordSys")}";
        bool Accel(Dictionary<string, string> l) => S(l, "LoadType").StartsWith("Acc", StringComparison.OrdinalIgnoreCase);
        static string Way(string s) => s.ToUpperInvariant().Replace("ACCEL ", "");
        if (loads.Find(l => Accel(l) ? Way(S(l, "LoadName")) is not ("U1" or "U2" or "U3") : !S(l, "LoadType").Equals("Load pattern", StringComparison.OrdinalIgnoreCase)) is { } strange) odd ??= $"the load {Row(strange)}";
        if (odd is not null) { no($"{what} with {odd} (no SAP2000 26.3 save has it)"); return; }
        double Or(Dictionary<string, string> x, string key, double none) => S(x, key).Length > 0 ? D(x, key) : none;
        var list = loads.Select(l => new SdbEdits.PhasedLoad(Accel(l), Accel(l) ? Way(S(l, "LoadName")) : S(l, "LoadName"), S(l, "Function"), Accel(l) ? Or(l, "TransAccSF", Or(l, "LoadSF", 1)) : Or(l, "LoadSF", 1), Or(l, "PhaseAngle", 0), Or(l, "Angle", 0))).ToList();
        // SAP2000's own defaults, S08: 0 to 1 in one step, damping 0 and 0.05.
        double first = Or(g, "FirstFreq", 0), last = Or(g, "LastFreq", 1);
        var steps = (int)Or(g, "NumFreqInc", 1);
        var modal = S(r, "ModalCase");
        var adds = more.FirstOrDefault() ?? new(StringComparer.OrdinalIgnoreCase);
        var added = new SdbEdits.MoreFrequencies(Yes(adds, "AddMFreq"), Yes(adds, "AddMDev"), Yes(adds, "AddSpFreq"), deviations.Select(x => D(x, "Deviation")).ToList(), specified.Select(x => D(x, "Frequency")).ToList());
        if ((added.Modes || added.Deviations) && modal.Length == 0) { no($"{what} with frequencies added from the modes and no modal case named"); return; }
        if (added.Deviations != (added.Deviation.Count > 0) || added.Specified != (added.Frequency.Count > 0)) { no($"{what}: frequencies are added with their list, and a list with its choice on"); return; }
        var addedWas = more.Count > 0 || rowsWas.Any(x => x.Table.EndsWith("3 - ADDED FREQUENCIES GENERAL", StringComparison.OrdinalIgnoreCase));
        step($"{(old is null ? "add " : "")}{what}: {N(first)} to {N(last)} in {steps}, {(modes ? "by modes of " + modal : "directly")}, {list.Count} loads", e =>
        {
            if (old is null) e.AddFrequencyCase(name, steady ? 11 : 12);
            e.SetFrequencyCase(name, modes, modal, first, last, steps, hysteretic, list);
            if (addedWas) e.SetAddedFrequencies(name, added);
            if (old is null && S(r, "RunCase").Equals("No", StringComparison.OrdinalIgnoreCase)) e.SetField(definitions, e.FindRow(definitions, "Case", name), "RunCase", "No");
        });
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
            if (start is not null && !(from == "NonStatic" && type is "LinStatic" or "NonStatic" or "LinMSStat" or "NonMSStat" or "LinModal" or "LinDirHist" or "NonDirHist" or "LinBuckling" or "LinMoving" or "LinSteady" or "LinPower" || from == type && type is "NonModHist" or "NonDirHist"))
                no($"{type} load case {name} from {start} (SAP2000 26.3's saves start one from a nonlinear static case, or from another nonlinear case of its kind)");
            else step($"{type} load case {name} from {(start is null ? "zero" : "the end of " + start)}", e => e.SetInitialCase(name, start));
            if (old is not null) old["InitialCond"] = S(r, "InitialCond");
        }
    }

    /// <summary>A case's damping from its rows in SAP2000's damping tables (W2, W3; a ratio of a mode's period: CD1, NPQ10 and a spectrum's in S1, 2027-01-01); a period in place of a frequency is turned into one.</summary>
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
            // SAP2000's words are Period Ratio and Frequency Ratio; a row with a mode for the ratio is one too, as its form ticks it.
            else switch (S(r, "SpecifyType").ToUpperInvariant() is var by && Or0("Mode4Ratio") > 0 && by is "PERIOD" or "FREQUENCY" ? by + " RATIO" : by)
            {
                case ("PERIOD RATIO" or "FREQUENCY RATIO") and var kind when Or0("Ratio1") > 0 && Or0("Ratio2") > 0 && Or0("Ratio1") != Or0("Ratio2"):
                    proportion = SdbEdits.CaseDamping.Proportion.ByRatio(Math.Max(1, (int)Or0("Mode4Ratio")), Or0("Ratio1"), Or0("Damping1"), Or0("Ratio2"), Or0("Damping2"), kind[0] == 'F'); break;
                case "" or "DIRECT": proportion = new(Or0("MassCoeff"), Or0("StiffCoeff")); break;
                case "PERIOD" when Or0("Period1") > 0 && Or0("Period2") > 0 && Or0("Period1") != Or0("Period2"):
                    proportion = SdbEdits.CaseDamping.Proportion.ByPeriod(Or0("Period1"), Or0("Damping1"), Or0("Period2"), Or0("Damping2")); break;
                case "FREQUENCY" when Or0("Frequency1") > 0 && Or0("Frequency2") > 0 && Or0("Frequency1") != Or0("Frequency2"):
                    proportion = SdbEdits.CaseDamping.Proportion.Between(Or0("Frequency1"), Or0("Damping1"), Or0("Frequency2"), Or0("Damping2")); break;
                default: strange = $"the damping {Row(r)} (proportional damping is given directly, or by two different periods, frequencies or ratios of a mode's)"; break;
            }
        }
        return new(at, proportion, modes);
    }
}
