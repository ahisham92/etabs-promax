using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Sap2000;

/// <summary>
/// The design settings of the Engine's model that SAP2000's own file does not bring with it, put in through SAP2000 when the Engine's Run has
/// the model open there (Ahmed 2026-12-24: every design setting closed, with no PC):
/// - a setting whose place in the .SDB no save shows (SapKept) goes in through SAP2000's own preference or overwrite table;
/// - a design code SAP2000 opened under another name (AASHTO Concrete 07 came up as ACI 318-08 and Chinese 2010 as ACI 318-99 from files that are
///   byte for byte SAP2000's own there, DOPN 2026-12-24) is set again, and that code's preferences and overwrites with it.
/// - since 2026-12-30 the definitions and assignments of SapKept (time dependent and soil materials, named sets, fireproofing and the rest) the same way.
/// Each value is read back; one SAP2000 did not take is named in the Run Report. Not proven on SAP2000 yet.
/// </summary>
public static class SapDesignAtRun
{
    static readonly (string Kind, string Api)[] Designs = [("Steel", "DesignSteel"), ("Concrete", "DesignConcrete"), ("Aluminum", "DesignAluminum"), ("Cold Formed", "DesignColdFormed")];

    static bool Free(string v) => v.Trim().Length == 0 || v.StartsWith("Prog", StringComparison.OrdinalIgnoreCase)
        || double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) && n == 0;

    /// <summary>The same code, whichever of its two names it has ("CSA A23.3-19", "CSA-A233-19").</summary>
    internal static bool SameCode(string kind, string a, string b)
    {
        return Plain(SapDesign.TableCode(kind, a)) == Plain(SapDesign.TableCode(kind, b));
    }

    /// <summary>What goes into SAP2000's tables: the settings kept beside the file, and for a code set again (<paramref name="again"/>) its whole preference row and
    /// what the user set of its overwrites.</summary>
    internal static List<SapKept.Item> ToPut(Dictionary<string, List<Dictionary<string, string>>> tables, IReadOnlySet<string> again)
    {
        var items = new List<SapKept.Item>();
        foreach (var (kind, code) in SapKept.CodesOf(tables).Where(c => again.Contains(c.Kind)))
            foreach (var part in new[] { 'P', 'O' })
            {
                var table = SapDesign.Table(part, kind, code);
                foreach (var row in tables.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [])
                    foreach (var (field, value) in row)
                        // A choice SAP2000 shows by its own word is not told from the user's here, so it is left to SAP2000.
                        // The Cm and Cb tolerances belong to Ignore Small Lateral Loads: SAP2000 greys them under the other two options (picture of AISC-ASD89, 2026-12-31).
                        if (field is not ("Frame" or "GUID") && !(field is "CmTol" or "CbTol" && row.GetValueOrDefault(field[..2] + "Option") != "Ignore Small Lateral Loads") && (part == 'P' ? value.Length > 0 : !Free(value) && !SapDesign.ShowsOwn.Contains(field)))
                            items.Add(new(table, part == 'P' ? "" : "Frame", part == 'P' ? "" : row.GetValueOrDefault("Frame") ?? "", field, value));
            }
        var own = tables.Where(t => t.Key.StartsWith("MATERIAL PROPERTIES 05", StringComparison.OrdinalIgnoreCase)).ToDictionary(t => t.Key, t => t.Value.Select(r => r.GetValueOrDefault("Material") ?? "").ToList(), StringComparer.OrdinalIgnoreCase);
        foreach (var k in SapBracing.InWords(SapKept.ForTheRun(tables), tables))
        {
            if (items.Contains(k) || SapKept.IsTarget(k) || SapKept.IsDesignTarget(k.Table) || k is { Field: "Notes", Table: "AREA DESIGN REQUESTS" }) continue;
            // Bracing chosen in the Engine's form until 2026-12-30 has ETABS's words; SAP2000's are RelDist and AbsDist.
            if (k.Field == "DistType" && DesignSelections.SapDistance(k.Value) is var word && word != k.Value) { items.Add(k with { Value = word }); continue; }
            // The one overwrite table SAP2000 names its object otherwise in: AreaName for the concrete shells (K1, SAP2000 26.3, 2026-12-30: two covers not taken).
            if (k is { Key: "Area", WholeRow: false } && k.Table.StartsWith("OVERWRITES - CONCRETE SHELL DESIGN", StringComparison.OrdinalIgnoreCase)) { items.Add(k with { Key = "AreaName" }); continue; }
            // SAP2000 works these two out itself (its field list has them as not importable): a concrete's code from the code's own table, a soil's
            // option from its points. A code given with no values of its own still needs its row there.
            if (k.Field == "StrainOpt") continue;
            if (k is { Key: "Material", Field: "TimeType" } && k.Table.Contains("CONCRETE", StringComparison.OrdinalIgnoreCase))
            {
                if (ProgramTables.SapMaterialTable("Time Dependence - " + k.Value) is { } code && !(own.GetValueOrDefault(code) ?? []).Contains(k.Object)) items.Add(new(code, "#Material", "of " + k.Object, "Material", k.Object));
                continue;
            }
            items.Add(k);
        }
        // A lane discretized by its span too is in the file, and SAP2000 26.3 turns that choice off as it opens any file, its own as well (PC script G6, 2026-12-31). Its table takes it
        // in the open model, with the number, so it goes in there before the analysis.
        foreach (var lane in (tables.GetValueOrDefault("LANE DEFINITION DATA") ?? []).Where(r => r.GetValueOrDefault("DiscSpan") == "Yes"))
            foreach (var field in new[] { "DiscSpan", "DiscSpanFac" })
                if (lane.GetValueOrDefault(field) is { Length: > 0 } value) items.Add(new("LANE DEFINITION DATA", "Lane", lane.GetValueOrDefault("Lane") ?? "", field, value));
        return items;
    }

    /// <summary>The steel codes SAP2000 26.3 opens a file of as "False", one it saved itself too: it then refuses its own design tables and lists no result after the analysis, though
    /// nothing else was asked of it (PC scripts COD2 and COD4 and the Run CODE3, 2026-12-31). Its Design Code list does not have them; only an older file does.</summary>
    static readonly string[] OpensAsNone = ["AASHTO-LRFD-2007", "AASHTO-LRFD-2020"];
    const string OpensUnder = "AISC 360-16";

    /// <summary>True for a model of such a code: a copy an earlier run left is not opened again, since SAP2000 saved it under that code.</summary>
    internal static bool OpensWithNoSteelCode(StructuralModel model) => SapKept.CodesOf(SdbSave.Tables(model)).Any(c => c.Kind == "Steel" && OpensAsNone.Contains(SapDesign.TableCode("Steel", c.Code), StringComparer.OrdinalIgnoreCase));

    /// <summary>Such a run copy is given a code SAP2000 opens; <see cref="PutInto"/> sets the model's own once it is open, with its preferences and overwrites.</summary>
    internal static void UnderACodeItOpens(string copy)
    {
        var file = ProgramModel.Open(copy);
        var edits = new SdbEdits(file);
        edits.ClearResults();
        edits.SetDesignCode("SteelPreferences", OpensUnder);
        File.WriteAllBytes(copy, file.Write());
    }

    const string Mechanical = "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES";

    /// <summary>Puts them in and says what was done, a line each for the Run Report; nothing to do says nothing.</summary>
    public static List<string> PutInto(ICsiLink link, StructuralModel model)
    {
        var said = new List<string>();
        try
        {
            var tables = SdbSave.Tables(InItsUnits(link, model));
            // Before the settings, so that nothing they set on a section is lost.
            said.AddRange(SapSectionsAgain.PutInto(link, tables));
            var program = link.Program.Name;
            var again = new HashSet<string>();
            foreach (var (kind, api) in Designs)
            {
                if (SapKept.CodesOf(tables).FirstOrDefault(c => c.Kind == kind).Code is not { Length: > 0 } code) continue;
                var want = SapDesign.FileCode(kind, code);
                if (SapDesign.NoLonger(kind, code) || CodeIn(link, api) is not { } has || SameCode(kind, has, want)) continue;
                again.Add(kind);
                var taken = (bool)link.Raw($"set the {kind.ToLowerInvariant()} design code to {want}", m => Convert.ToInt32(Design(m, api).SetCode(want)) == 0)! && CodeIn(link, api) is { } now && SameCode(kind, now, want);
                said.Add(taken ? $"{program} had opened the {kind.ToLowerInvariant()} design code as {(has.Length > 0 ? has : "none")}; it is set to {want} again, and the model's settings for it are put in after that."
                    : $"{program} opened the {kind.ToLowerInvariant()} design code as {(has.Length > 0 ? has : "none")} and did not take {want}: set it there before you use its design results.");
                if (!taken) again.Remove(kind);
            }
            var targets = tables.GetValueOrDefault("JOINT COORDINATES")?.Count(r => r.GetValueOrDefault("TargetGX") is { Length: > 0 }) ?? 0;
            // SAP2000 26.3 goes back to the code it opened the file with (AASHTO Concrete 07 to ACI 318-08) as soon as any table is applied, and keeps it once it is set after the last one:
            // through the save, the analysis and the design (COD2, 2026-12-31). So the codes set again are looked at before and after each table.
            void Keep()
            {
                foreach (var (kind, api) in Designs.Where(d => again.Contains(d.Kind)))
                {
                    var want = SapDesign.FileCode(kind, SapKept.CodesOf(tables).First(c => c.Kind == kind).Code);
                    if (CodeIn(link, api) is { } has && !SameCode(kind, has, want)) link.Raw($"set the {kind.ToLowerInvariant()} design code to {want}", m => Convert.ToInt32(Design(m, api).SetCode(want)));
                }
            }
            Put(link, ToPut(tables, again), said, Keep);
// The Engine's own Analyze > Modify Undeformed Geometry has moved the joints towards them, and the moved joints are in the file (2026-12-30).
            var shaped = tables.GetValueOrDefault("JOINT COORDINATES")?.Exists(r => r.GetValueOrDefault("TargetCase") is { Length: > 0 }) == true;
            if (targets > 0) said.Add(shaped ? $"The model was run in the shape Analyze > Modify Undeformed Geometry gave it for the target position{(targets == 1 ? "" : "s")} of {targets} joint{(targets == 1 ? "" : "s")}. Use it again if the loaded shape is not close enough yet."
                : $"{targets} joint{(targets == 1 ? " has a target position" : "s have target positions")}. {program} works from {(targets == 1 ? "it" : "them")} after an analysis: use Analyze > Modify Undeformed Geometry with these results, then run again.");
            Inferred(link, tables, again, said, Keep);
            Keep();
            foreach (var (kind, api) in Designs.Where(d => again.Contains(d.Kind)))
            {
                var want = SapDesign.FileCode(kind, SapKept.CodesOf(tables).First(c => c.Kind == kind).Code);
                if (CodeIn(link, api) is { } has && !SameCode(kind, has, want)) said.Add($"{program} went back to {has} for the {kind.ToLowerInvariant()} design and did not take {want} again: its design results are by {has}.");
            }
        }
        catch (Exception ex) when (Expected(ex)) { said.Add(NotIn(link, ex)); }
        return said;
    }

    /// <summary>The settings written at a place no save of SAP2000's shows, against what SAP2000 reads there: an overwrite it reads otherwise is the user's, so it
    /// goes in through the table; a preference is named only, since the file may not have held what the Engine showed.</summary>
    static void Inferred(ICsiLink link, Dictionary<string, List<Dictionary<string, string>>> tables, IReadOnlySet<string> again, List<string> said, Action keep)
    {
        var names = new Lazy<IReadOnlyList<TableName>>(() => [.. link.Tables()]);
        foreach (var group in InferredItems(tables, again).GroupBy(i => i.Table))
        {
            if (names.Value.FirstOrDefault(t => Plain(t.Name) == Plain(group.Key) || Plain(t.Key) == Plain(group.Key)) is not { } table || Rows(link, table.Key) is not { Count: > 0 } rows) continue;
            // An item SAP2000's table does not show says nothing.
            // Nor does the same choice under SAP2000's other name for it: nobody had set it, and the Run made it the user's in 74 steel frames (RMEC, 2026-12-30).
            var other = Missing(rows, [.. group.Where(i => rows.Exists(r => (i.Key.Length == 0 || r.GetValueOrDefault(i.Key) == i.Object) && r.GetValueOrDefault(i.Field) is { Length: > 0 } shown && !SameChoice(shown, i.Value)))]);
            if (other.Count == 0) continue;
            if (other[0].Key.Length > 0) Put(link, other, said, keep);
            else said.Add($"{link.Program.Name} did not read {(other.Count == 1 ? "a preference" : "preferences")} as the Engine wrote {(other.Count == 1 ? "it" : "them")}: {SapKept.Names(other)}. Check {(other.Count == 1 ? "it" : "them")} in its form.");
        }
    }

    /// <summary>"Method 1 - EC3", "Method 1 - ENV 1993-1-1:1992" and "Method 1": one choice, which SAP2000 names the first way while it is its own and the second once it is set.</summary>
    internal static bool SameChoice(string a, string b)
    {
        static string First(string x) => x.Split(" - ")[0].Trim();
        return !double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _) && First(a).Equals(First(b), StringComparison.OrdinalIgnoreCase);
    }

    internal static List<SapKept.Item> InferredItems(Dictionary<string, List<Dictionary<string, string>>> tables, IReadOnlySet<string> again) =>
    [
        .. from c in SapKept.CodesOf(tables).Where(c => !again.Contains(c.Kind)).ToList()
           from part in new[] { 'P', 'O' }
           let table = SapDesign.Table(part, c.Kind, c.Code)
           from row in tables.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? []
           from kv in row
           where SapDesign.Inferred(c.Kind, part, c.Code, kv.Key) && (part == 'P' ? kv.Value.Length > 0 : !Free(kv.Value) && row.ContainsKey("Frame"))
           select new SapKept.Item(table, part == 'P' ? "" : "Frame", part == 'P' ? "" : row["Frame"], kv.Key, kv.Value)
    ];

    static string Plain(string x) => new(x.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>SAFE's slab design preferences that its .FDB has no known place for (SafeKept.NoPlace), of the code the model designs by, put in the same way.</summary>
    public static List<string> PutIntoSafe(ICsiLink link, StructuralModel model)
    {
        var said = new List<string>();
        try { Put(link, SafeItems(InItsUnits(link, model)), said); }
        catch (Exception ex) when (Expected(ex)) { said.Add(NotIn(link, ex)); }
        return said;
    }

    /// <summary>The model in the units the program works in now, which its tables take their numbers in: the Engine may show it in others.</summary>
    static StructuralModel InItsUnits(ICsiLink link, StructuralModel model)
    {
        var now = link.Info();
        var to = new Units { Force = now.Force, Length = now.Length, Temperature = model.Units.Temperature };
        return ModelUnits.Known(to) && ModelUnits.Known(model.Units) && !ModelUnits.Same(to, model.Units) ? ModelUnits.Convert(model, to) : model;
    }

    internal static List<SapKept.Item> SafeItems(StructuralModel model)
    {
        var code = ProgramForms.E2kPreferences(model, "slab").GetValueOrDefault("CODE");
        return [.. SafeKept.PreferenceRows(model).Where(r => r.Table.EndsWith(" - " + code, StringComparison.OrdinalIgnoreCase)).SelectMany(r => r.Row.Select(kv => new SapKept.Item(r.Table, "", "", kv.Key, kv.Value)))];
    }

    internal static bool Expected(Exception ex) => ex is EtabsException or InvalidOperationException or ArgumentException or FormatException or KeyNotFoundException or System.Runtime.InteropServices.COMException;
    internal static string NotIn(ICsiLink link, Exception ex) => $"The settings kept beside the file did not go into {link.Program.Name}: {ex.Message}";

    internal static void Put(ICsiLink link, List<SapKept.Item> items, List<string> said, Action? keep = null)
    {
        if (items.Count == 0) return;
        var program = link.Program.Name;
        var names = link.Tables();
        var missed = new List<SapKept.Item>();
        var why = new List<string>();
        foreach (var group in items.GroupBy(i => i.Table).ToList())
        {
            keep?.Invoke();
            if (names.FirstOrDefault(t => Plain(t.Name) == Plain(group.Key) || Plain(t.Key) == Plain(group.Key)) is not { } table) { missed.AddRange(group); why.Add($"{program} has no table {group.Key}"); continue; }
            // Whatever gives it other preferences of these codes, SAP2000 26.3 puts its own back when the code is set, and any table applied takes the code off: the tables, the API and the
            // file were all tried (COD5 and COD6, 2026-12-31). So they are not sent, and those that differ are named; the overwrites stay.
            if (OpensAsNone.Any(c => Plain(group.Key) == Plain(SapDesign.Table('P', "Steel", c))))
            {
                var differ = Missing(Rows(link, table.Key), [.. group]);
                items = [.. items.Except(group)];
                if (differ.Count > 0) said.Add($"{program} did not keep these preferences, as it keeps none of this steel code: it designs with its own values in place of {SapKept.Names(differ)}. The overwrites are kept.");
                continue;
            }
            // SAP2000 stops in a box of its own after 20 errors, and nobody may be there to answer it (RMEC, 2026-12-30: 3 minutes lost, 60 times one word
            // it did not know). So each word meant for many frames is tried once first, and one it refuses is not sent for the others.
            var send = group.ToList();
            // Bracing is in the .sdb the Engine wrote (SapBracing, 2026-12-30), so only a row SAP2000 does not have goes in: sent again it could stand there twice.
            if (group.Key.StartsWith("FRAME DESIGN BRACING", StringComparison.OrdinalIgnoreCase) && Rows(link, table.Key) is { Count: > 0 } there)
                send = [.. group.GroupBy(i => i.Object).Where(g => Missing(there, [.. g]).Count > 0).SelectMany(g => g)];
            if (send.Count == 0) continue; // every bracing is there already: taking the first of none stopped all that came after it (CODE3's Run, 2026-12-31)
            // A code's preferences are one row: what SAP2000 shows already is not sent, because applying the table can change the code itself (COD, 2026-12-31).
            if (send[..1] is [{ WholeRow: false, Key.Length: 0 }]) send = Missing(Rows(link, table.Key), send);
            if (send.Count == 0) continue;
            if (!send[0].WholeRow && send.Select(i => i.Object).Distinct().Count() >= 20 && Words(send) is { Count: > 0 } words && Send(link, table.Key, words) is not null)
                foreach (var one in words)
                    if (Send(link, table.Key, [one]) is { } no) { why.Add(no); send.RemoveAll(i => i.Field == one.Field && i.Value == one.Value); }
            // Overwrites are sent whole, preferences too; when a table is refused, each field is sent on its own, so one word SAP2000 does not know stops nothing else.
            if (send.Count > 0 && Send(link, table.Key, send) is { } refused)
            {
                if (send[0].WholeRow || send.Select(i => i.Field).Distinct().Count() == 1) why.Add(refused);
                else foreach (var one in send.GroupBy(i => i.Field)) if (Send(link, table.Key, [.. one]) is { } no) why.Add(no);
            }
            keep?.Invoke();
            missed.AddRange(Missing(Rows(link, table.Key), [.. group]));
        }
        var put = items.Count - missed.Count;
        var word = items.TrueForAll(i => SapDesign.Of(i.Table) is not null || i.Table.Contains("DESIGN", StringComparison.OrdinalIgnoreCase)) ? "design setting" : "setting";
        if (put > 0) said.Add($"{put} {word}{(put == 1 ? "" : "s")} put into {program} through its own tables: {SapKept.Names(items.Except(missed).ToList())}.");
        if (missed.Count > 0) said.Add($"{program} did not take {missed.Count} {word}{(missed.Count == 1 ? "" : "s")}, so its {(word == "setting" ? "analysis and design are" : "design is")} without {(missed.Count == 1 ? "it" : "them")}: {SapKept.Names(missed)}.{(why.Count > 0 ? " " + why[0] : "")}");
    }

    /// <summary>One item for each word of a choice in them; a number is taken as it is.</summary>
    internal static List<SapKept.Item> Words(List<SapKept.Item> items) =>
        [.. items.Where(i => !double.TryParse(i.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)).DistinctBy(i => (i.Field, i.Value))];

    static dynamic Design(dynamic m, string api) => api switch { "DesignSteel" => m.DesignSteel, "DesignConcrete" => m.DesignConcrete, "DesignAluminum" => m.DesignAluminum, _ => m.DesignColdFormed };

    static string? CodeIn(ICsiLink link, string api)
    {
        try
        {
            return (string?)link.Raw("read the design code", m => { string code = ""; return Convert.ToInt32(Design(m, api).GetCode(ref code)) == 0 ? code ?? "" : null; });
        }
        catch (EtabsException) { return null; }
    }

    /// <summary>Null when the table took the rows, else why not.</summary>
    static string? Send(ICsiLink link, string key, IReadOnlyList<SapKept.Item> items)
    {
        try
        {
            // A material given at several temperatures has a row for each, and the values go in every one: only the first would stay.
            var there = items[0] is { WholeRow: false, Key: "Material" } ? Rows(link, key).GroupBy(r => r.GetValueOrDefault("Material") ?? "").Where(g => g.Count() > 1).ToDictionary(g => g.Key, g => g.ToList()) : [];
            var rows = items.GroupBy(i => i.Object).SelectMany(g =>
            {
                var row = g.GroupBy(i => i.Field, StringComparer.OrdinalIgnoreCase).ToDictionary(f => f.Key, f => f.Last().Value, StringComparer.OrdinalIgnoreCase);
                if (g.First() is { WholeRow: false, Key.Length: > 0 }) row[g.First().Key] = g.Key;
                return there.TryGetValue(g.Key, out var each) ? each.Select(r => (IReadOnlyDictionary<string, string>)r.Where(kv => !row.ContainsKey(kv.Key)).Concat(row).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase)) : [row];
            }).ToList();
            EditableTables.Put(link, key, items[0].Key.TrimStart('#'), rows, "put the Engine's settings in");
            return null;
        }
        catch (EtabsException ex) { return ex.Message; }
    }

    internal static List<Dictionary<string, string>> Rows(ICsiLink link, string key)
    {
        try
        {
            return (List<Dictionary<string, string>>)link.Raw($"read {key}", m =>
            {
                int version = 0, records = 0; string[] fields = [], data = [];
                // Asked to edit a table that is not there now, SAP2000 26.3 lists only 10 of its tables after the next analysis, and no result can be read; giving the edit up or opening another
                // file does not bring them back (COD, COD2, 2026-12-31). So only a table it lists now is asked for.
                if (link.Program.Key == CsiProgram.Sap2000.Key && Listed(m) is HashSet<string> now && !now.Contains(key)) return new List<Dictionary<string, string>>();
                if (Convert.ToInt32(m.DatabaseTables.GetTableForEditingArray(key, "", ref version, ref fields, ref records, ref data)) != 0) m.DatabaseTables.CancelTableEditing();
                fields ??= []; data ??= [];
                if (data.Length == 0 && Etabs.EditableTables.ReadByGroupAll(link.Program, m, key) is (string[] allFields, string[] allData, int _)) (fields, data) = (allFields, allData);
                return Enumerable.Range(0, fields.Length == 0 ? 0 : data.Length / fields.Length)
                    .Select(r => { var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); for (var c = 0; c < fields.Length; c++) row[fields[c]] = data[r * fields.Length + c] ?? ""; return row; }).ToList();
            })!;
        }
        catch (EtabsException ex) when (!ex.NoAnswer) { return []; }
    }

    /// <summary>The tables with something in them now, or null when the program does not say.</summary>
    static HashSet<string>? Listed(dynamic m)
    {
        try
        {
            int n = 0; string[] keys = [], names = []; int[] import = [];
            return Convert.ToInt32(m.DatabaseTables.GetAvailableTables(ref n, ref keys, ref names, ref import)) == 0 && keys is { Length: > 0 } ? new(keys, StringComparer.OrdinalIgnoreCase) : null;
        }
        catch (Exception ex) when (Expected(ex) || ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return null; }
    }

    /// <summary>Refuses, before SAP2000 is asked, a design table of a code the open model does not have: asking for it costs SAP2000 its list of tables (Rows above).</summary>
    internal static void Refuse(CsiProgram program, dynamic m, string key)
    {
        if (program.Key != CsiProgram.Sap2000.Key || !key.StartsWith("Preferences - ", StringComparison.OrdinalIgnoreCase) && !key.StartsWith("Overwrites - ", StringComparison.OrdinalIgnoreCase)) return;
        if (Listed(m) is HashSet<string> now && !now.Contains(key)) throw new EtabsException($"{program.Name} has no table {key} now: the open model has another design code, or nothing it is for. Set the design code first.");
    }

    /// <summary>The settings the program's rows do not show after they were sent.</summary>
    internal static List<SapKept.Item> Missing(List<Dictionary<string, string>> rows, IReadOnlyList<SapKept.Item> sent)
    {
        static bool Same(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase)
            || double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
                && double.TryParse(b, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-5 * Math.Max(1e-3, Math.Abs(y));
        // A whole row is there when one row has all of it; else the values no row of its name has are missing, or all when each stands in another.
        var whole = sent.Where(i => i.WholeRow).GroupBy(i => (i.Table, i.Key, i.Object)).SelectMany(g =>
        {
            bool Has(Dictionary<string, string> r, SapKept.Item i) => r.TryGetValue(i.Field, out var v) && Same(v, i.Value);
            if (rows.Exists(r => g.All(i => Has(r, i)))) return [];
            var named = rows.Where(r => g.Where(i => i.Field == g.Key.Key[1..]).All(i => Has(r, i))).ToList();
            var lacking = g.Where(i => !named.Exists(r => Has(r, i))).ToList();
            return lacking.Count > 0 && named.Count > 0 ? lacking : g.ToList();
        });
        return [.. whole, .. sent.Where(i => !i.WholeRow && !rows.Exists(r => (i.Key.Length == 0 || r.GetValueOrDefault(i.Key) == i.Object) && r.TryGetValue(i.Field, out var v) && Same(v, i.Value)))];
    }
}
