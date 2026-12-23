using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The values of SAFE's forms (Core <see cref="SafeKept"/>) whose place in SAFE's own .FDB is found without a save of the
/// form (Ahmed 2026-12-23: find their place from the nearest evidence). Each place is a field the file already has, of the
/// same kind, holding the form's default until it is set, so the file keeps its shape. All are "not proven":
/// - a line or area spring's nonlinear option: one byte into its record (area U3, line U2) or a whole number (line U3).
///   Real SAFE 22.7 rafts hold 0, 1 and 2 there, and a file whose own table says None for every spring holds 0. Taken in
///   the order of the form: None, Compression Only, Tension Only, Elasto-Plastic. The four elasto-plastic values are the
///   record's four last numbers, all 1 in a new spring; the notes are its Notes.
/// - a slab's effective thicknesses 1, 2 and 12: the three thicknesses after the waffle ribs (8 in or 0.2 m in every
///   property, whatever its own thickness), and Orthotropic the yes/no after them.
/// - a case's floor cracking: its CrackSec record, which holds the form's own defaults (30 iterations, 0.005, creep 2,
///   shrinkage 0.0005, aging 0.8); its two yes/no say whether creep and shrinkage are the user's, and the age is before them.
/// - 2D Plate (UZ, RX, RY only): the run record's six active degrees of freedom, as ETABS keeps a plane model's.
/// docs/NOT-PROVEN.md lists them with the save that settles each, and what is still kept beside the file.
/// </summary>
public static class EdbSafeValues
{
    static readonly string[] Options = ["None", "Compression Only", "Tension Only", "Elasto-Plastic"];
    static readonly string[] Plastic = ["Compression Stiffness", "Compression Strength", "Tension Stiffness", "Tension Strength"];
    static readonly string[] Thicknesses = ["Effective Thickness 1", "Effective Thickness 2", "Effective Thickness 12"];
    static readonly string[] Cracks = ["No Cracked Analysis", "Cracked (Short Term)", "Cracked (Long Term)"];
    // The fields of CrackSec format 4 (SAFE 20.1): the kind, the iterations, the tolerance, creep, shrinkage, aging.
    static readonly (int At, string Field)[] Crack = [(1, "Maximum Iterations"), (2, "Relative Convergence Tolerance"), (5, "Creep Coefficient"), (6, "Shrinkage Strain"), (9, "Aging Coefficient")];
    // How a long term crack's creep and shrinkage are given: the two yes/no after them (1 in every file, beside the form's
    // own user values 2 and 0.0005), both 0 for the materials' own; the age is the days before them (2000 in every file).
    static readonly string[] CreepFrom = ["From Material Properties", "User Specified"];
    const string Creep = "Creep and Shrinkage Option", Age = "Age";
    internal const int CrackAge = 4, CreepUser = 7, ShrinkageUser = 8;
    const string OptionU2 = "Nonlinear Option for U2", Plate = "Two Dimensional Only";
    // The forms' own tables by their whole names: SAFE's line springs have a table of the model too, of the same name.
    const string Slabs = SafeKept.Prefix + SafeKept.Slabs, CrackedCase = SafeKept.Prefix + SafeKept.CrackedCase, LineSprings = SafeKept.Prefix + SafeKept.LineSprings, Modeling = SafeKept.Prefix + SafeKept.Modeling;
    static readonly bool[] PlateDof = [false, false, true, true, true, false];

    public sealed record Row(string Table, string Name, Dictionary<string, string> Values);

    /// <summary>What the file itself says of them, in its own units; a value at its default (no option, not orthotropic, no cracking) has no row.</summary>
    public static List<Row> Rows(ProgramModel file)
    {
        var rows = new List<Row>();
        if (!file.File.Program.StartsWith("SAFE", StringComparison.Ordinal)) return rows;
        var properties = file.Section(2);
        foreach (var s in properties.All("LineSpringProperty").Concat(properties.All("AreaSpringProperty")).Where(s => Spring(s) is not null))
        {
            var (line, at) = Spring(s)!.Value; var f = s.Items!; var name = f[0].Text;
            var (first, second) = ((int)(f[5].Number >> 8 & 0xff), line ? (int)f[7].Number : 0);
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            void Values(Dictionary<string, string> to) { for (var i = 0; i < 4; i++) to[Plastic[i]] = E2kText.Number(f[at + i].Double); }
            if (first is > 0 and < 4 && !(line && first == 3)) row[line ? "NonlinOpt2" : "NonlinOpt3"] = Options[first];
            if (second is > 0 and < 3) row["NonlinOpt3"] = Options[second];
            if (!line && first == 3) Values(row);
            if (f[2].Kind == Kind.Text && f[2].Text is { Length: > 0 } notes) row["Notes"] = notes;
            if (row.Count > 0) rows.Add(new(StructureExtras.SpringTable(line ? "line" : "area"), name, Named(row, name)));
            if (!line || first != 3) continue;
            row = Named(new() { [OptionU2] = Options[3] }, name); Values(row);
            rows.Add(new(LineSprings, name, row));
        }
        foreach (var s in properties.All("ShellProperty"))
            if (Flag(s) is { } flag && s.Items![flag].Number != 0)
            {
                var row = Named(new() { ["Orthotropic?"] = "Yes" }, s.Items[0].Text);
                for (var i = 0; i < 3; i++) row[Thicknesses[i]] = E2kText.Number(s.Items[FirstThickness + i].Double);
                rows.Add(new(Slabs, s.Items[0].Text, row));
            }
        foreach (var c in file.Section(6).All("LoadCase"))
            if (c.Field("Name")?.Text is { } name && CrackOf(c) is { } k && k.Items![0].Number is > 0 and < 3 and var kind)
            {
                var row = Named(new() { ["Cracking Analysis"] = Cracks[kind] }, name);
                foreach (var (at, field) in Crack.Take(kind == 2 ? 5 : 2)) row[field] = E2kText.Number(k.Items[at].Kind == Kind.Double ? k.Items[at].Double : k.Items[at].Number);
                if (kind == 2)
                {
                    var user = k.Items[CreepUser].Number != 0 || k.Items[ShrinkageUser].Number != 0;
                    row[Creep] = CreepFrom[user ? 1 : 0];
                    if (!user) row[Age] = E2kText.Number(k.Items[CrackAge].Double);
                }
                rows.Add(new(CrackedCase, name, row));
            }
        if (Dof(file) is { } dof && dof.Select(x => x.Number != 0).SequenceEqual(PlateDof)) rows.Add(new(Modeling, "", new() { [Plate] = "Yes" }));
        return rows;
    }

    /// <summary>The file's rows put into the model just read from it, in the same units.</summary>
    public static void Take(StructuralModel m, ProgramModel file)
    {
        foreach (var r in Rows(file))
        {
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            if (!m.DefinitionTables.TryGetValue(r.Table, out var list)) m.DefinitionTables[r.Table] = list = [];
            if (!list.Exists(x => (x.GetValueOrDefault("Name") ?? "") == r.Name)) list.Add(r.Values);
        }
    }

    /// <summary>
    /// The steps that make the file say what the model does. A value the file has no known place for (a drop
    /// panel) makes no step: it stays beside the file (SafeKept.Write).
    /// </summary>
    /// <param name="renamed">Line springs renamed in the same save, the file's name to the new one.</param>
    public static IEnumerable<(string What, Action<EdbEdits> Step)> Plan(StructuralModel target, ProgramModel file, IReadOnlyDictionary<string, string> renamed)
    {
        if (target.Target != ProgramOptions.Safe) yield break;
        // A line spring renamed in the same save has its new name when these steps run.
        var was = Rows(file).ToDictionary(r => (r.Table, r.Table == LineSprings || r.Table == StructureExtras.SpringTable("line") ? renamed.GetValueOrDefault(r.Name) ?? r.Name : r.Name), r => r.Values);
        var now = Wanted(target).ToDictionary(r => (r.Table, r.Name), r => r.Values);
        foreach (var key in was.Keys.Union(now.Keys))
        {
            var (a, b) = (was.GetValueOrDefault(key), now.GetValueOrDefault(key)); var (table, name) = key;
            if (table == Modeling || Same(a, b) || !Holds(file, table)) continue; // the degrees of freedom go with the .e2k's own line (Words)
            b ??= [];
            if (table == Slabs) { if (target.ShellSections.Exists(s => s.Name == name)) yield return ($"slab property {name}: orthotropic thicknesses", e => e.SetOrthotropic(name, b)); }
            else if (table == CrackedCase) { if (target.LoadCases.Exists(c => c.Name == name)) yield return ($"load case {name}: floor cracking analysis", e => e.SetFloorCracking(name, b)); }
            else if (!PropertyDefs.Springs(target).Exists(s => s.Name == name)) continue;
            else if (table == LineSprings) yield return ($"line spring {name}: elasto-plastic values", e => e.SetSpringOptions(name, true, b, plastic: true));
            else
                yield return ($"{(table == StructureExtras.SpringTable("line") ? "line" : "area")} spring {name}: nonlinear option and notes", e => e.SetSpringOptions(name, table == StructureExtras.SpringTable("line"), b, plastic: false));
        }
    }

    /// <summary>What a file just written lacks of them.</summary>
    public static IEnumerable<string> ReadBack(StructuralModel target, ProgramModel back)
    {
        if (target.Target != ProgramOptions.Safe) yield break;
        var got = Rows(back).ToDictionary(r => (r.Table, r.Name), r => r.Values);
        foreach (var r in Wanted(target))
            if (Holds(back, r.Table) && !Same(got.GetValueOrDefault((r.Table, r.Name)), r.Values)) yield return $"read back: {(r.Name.Length > 0 ? r.Name + "'s " : "")}{r.Table.Replace(SafeKept.Prefix, "", StringComparison.Ordinal)} values are not in the file";
    }

    /// <summary>False for a floor cracking record of another format than SAFE 20.1's (SAFE 22.7's has two fields more): it stays beside the file.</summary>
    static bool Holds(ProgramModel file, string table) => table != CrackedCase || file.Section(6).All("CrackSec").Any(k => k.Format == 4);

    /// <summary>The model's rows with only the fields the file has a place for, and none at its default.</summary>
    static IEnumerable<Row> Wanted(StructuralModel m)
    {
        foreach (var (table, name, all) in SafeKept.All(m))
        {
            var fields = table switch
            {
                Slabs => all.GetValueOrDefault("Orthotropic?") == "Yes" ? ["Orthotropic?", .. Thicknesses] : [],
                CrackedCase => Array.IndexOf(Cracks, all.GetValueOrDefault("Cracking Analysis")) switch { 1 => ["Cracking Analysis", .. Crack.Take(2).Select(c => c.Field)], 2 => ["Cracking Analysis", Creep, .. all.GetValueOrDefault(Creep) == CreepFrom[0] ? [Age] : Array.Empty<string>(), .. Crack.Select(c => c.Field)], _ => [] },
                LineSprings => all.GetValueOrDefault(OptionU2) == Options[3] ? [OptionU2, .. Plastic] : [],
                Modeling => all.GetValueOrDefault(Plate) == "Yes" ? [Plate] : [],
                _ when !SafeKept.Own(table) => [],
                _ => all.GetValueOrDefault("NonlinOpt3") == Options[3] ? ["NonlinOpt3", "Notes", .. Plastic] : (string[])["NonlinOpt2", "NonlinOpt3", "Notes"],
            };
            var row = fields.Where(f => all.GetValueOrDefault(f) is { Length: > 0 } v && !(f.StartsWith("NonlinOpt", StringComparison.Ordinal) && !Options.Skip(1).Contains(v))).ToDictionary(f => f, f => all[f], StringComparer.Ordinal);
            // A value left out of a row is the form's own default; the file always says it.
            if (row.Count > 0) yield return new(table, name, row);
        }
    }

    /// <summary>The file says every value the model gives (it may say more: a default the model left out).</summary>
    static bool Same(Dictionary<string, string>? file, Dictionary<string, string>? model) =>
        model is null ? file is null : file is not null && model.All(kv => Equal(file.GetValueOrDefault(kv.Key), kv.Value)) && file.All(kv => kv.Key is "Name" || model.ContainsKey(kv.Key) || kv.Key is not ("Notes" or "NonlinOpt2" or "NonlinOpt3"));

    public static bool Equal(string? a, string? b) => a == b || E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(Math.Abs(x), Math.Abs(y));

    static Dictionary<string, string> Named(Dictionary<string, string> row, string name) { row["Name"] = name; return row; }

    /// <summary>A spring record of a shape these fields are known in: whether it is a line's, and its first elasto-plastic value.</summary>
    internal static (bool Line, int Plastic)? Spring(Value s) => ((s.Class, s.Format, s.Items?.Count) switch
    {
        ("LineSpringProperty", 3, > 20) => (true, 17), ("AreaSpringProperty", 6, > 21) => (false, 18), ("AreaSpringProperty", 7, > 18) => (false, 15), _ => ((bool, int)?)null,
    }) is { } k && s.Items![5].Kind == Kind.Int32 && Enumerable.Range(k.Item2, 4).All(i => s.Items[i].Kind == Kind.Double) ? k : null;

    internal const int FirstThickness = 34;
    /// <summary>Where a slab property says it is orthotropic: format 8 (SAFE 20.1) and format 10 (SAFE 22.7).</summary>
    internal static int? Flag(Value s) => (s.Format switch { 8 => 37, 10 => 39, _ => 0 }) is > 0 and var at && s.Items?.Count > at && Enumerable.Range(FirstThickness, 3).All(i => s.Items[i].Kind == Kind.Double) ? at : null;
    internal static Value? CrackOf(Value loadCase) => loadCase.All("CrackSec").FirstOrDefault(k => k.Format == 4 && k.Items is { Count: > 9 });
    internal static List<Value>? Dof(ProgramModel file) => file.Section(1).All("RunArray").ToList() is [var run] && run.Field("ActiveDOF")?.Items is { Count: 6 } d ? d : null;

    /// <summary>
    /// The 2D plate option in the words of the .e2k's ACTIVEDOF line, which the writer and its read-back know: UZ RX RY
    /// when it is on, all six when it is taken off a file that has it.
    /// </summary>
    public static string? DofWords(StructuralModel m, string? now)
    {
        if (m.Target != ProgramOptions.Safe) return null;
        const string plate = "UZ RX RY";
        var on = Wanted(m).Any(r => r.Table == Modeling);
        return on && now != plate ? plate : !on && now == plate ? "UX UY UZ RX RY RZ" : null;
    }

    internal static int Option(string? word) => Math.Max(0, Array.IndexOf(Options, word));
    internal static IReadOnlyList<string> PlasticFields => Plastic;
    internal static IReadOnlyList<string> ThicknessFields => Thicknesses;
    internal static IReadOnlyList<(int At, string Field)> CrackFields => Crack;
    /// <summary>1 when creep and shrinkage are the user's values, 0 from the materials, -1 not said.</summary>
    internal static int CreepOption(IReadOnlyDictionary<string, string> row) => Array.IndexOf(CreepFrom, row.GetValueOrDefault(Creep));
    internal static int CrackKind(string? word) => Math.Max(0, Array.IndexOf(Cracks, word));
}

public sealed partial class EdbEdits
{
    /// <summary>A line or area spring's nonlinear option with its elasto-plastic values, and its notes (<see cref="EdbSafeValues"/>).</summary>
    /// <param name="plastic">The row is a line spring's elasto-plastic one; an empty row takes the option off.</param>
    public void SetSpringOptions(string name, bool line, IReadOnlyDictionary<string, string> row, bool plastic)
    {
        var s = Model.Section(PropertiesSection).All(line ? "LineSpringProperty" : "AreaSpringProperty").FirstOrDefault(p => p.Items?[0].Text == name) ?? throw NoTemplate($"spring {name}");
        var (_, at) = EdbSafeValues.Spring(s) ?? throw NoTemplate($"spring {name}'s record of a known shape");
        var f = s.Items!;
        int Now() => (int)(f[5].Number >> 8 & 0xff);
        void Set(int option) => f[5].Number = f[5].Number & ~0xff00L | (long)option << 8;
        if (line && plastic) { if (row.Count > 0) Set(3); else if (Now() == 3) Set(0); }
        else
        {
            // A line spring's elasto-plastic option has a row of its own, so this one leaves it.
            if (!line || Now() != 3) Set(EdbSafeValues.Option(row.GetValueOrDefault(line ? "NonlinOpt2" : "NonlinOpt3")));
            if (line) f[7].Number = EdbSafeValues.Option(row.GetValueOrDefault("NonlinOpt3"));
            var notes = row.GetValueOrDefault("Notes") ?? "";
            if (f[2].Kind == Kind.Text) SetText(f[2], notes); else if (notes.Length > 0) throw Refused($"the notes of spring {name}");
        }
        for (var i = 0; i < 4; i++)
            if (E2kText.TryNumber(row.GetValueOrDefault(EdbSafeValues.PlasticFields[i]), out var v)) SetDouble(f[at + i], v);
        Changed();
    }

    /// <summary>A slab property's orthotropic option and its three effective thicknesses (<see cref="EdbSafeValues"/>).</summary>
    public void SetOrthotropic(string name, IReadOnlyDictionary<string, string> row)
    {
        var s = Model.Section(PropertiesSection).All("ShellProperty").FirstOrDefault(p => p.Items?[0].Text == name) ?? throw NoTemplate($"slab property {name}");
        var flag = EdbSafeValues.Flag(s) ?? throw NoTemplate($"slab property {name}'s record of a known shape");
        s.Items![flag].Number = row.Count > 0 ? 1 : 0;
        for (var i = 0; i < 3; i++)
            if (E2kText.TryNumber(row.GetValueOrDefault(EdbSafeValues.ThicknessFields[i]), out var v)) SetDouble(s.Items[EdbSafeValues.FirstThickness + i], v);
        Changed();
    }

    /// <summary>A load case's floor cracking analysis (<see cref="EdbSafeValues"/>).</summary>
    public void SetFloorCracking(string name, IReadOnlyDictionary<string, string> row)
    {
        var c = Model.Section(6).All("LoadCase").FirstOrDefault(p => p.Field("Name")?.Text == name) ?? throw NoTemplate($"load case {name}");
        var k = EdbSafeValues.CrackOf(c) ?? throw NoTemplate($"load case {name}'s floor cracking record of format 4");
        k.Items![0].Number = EdbSafeValues.CrackKind(row.GetValueOrDefault("Cracking Analysis"));
        if (EdbSafeValues.CreepOption(row) is >= 0 and var user) k.Items[EdbSafeValues.CreepUser].Number = k.Items[EdbSafeValues.ShrinkageUser].Number = user;
        if (E2kText.TryNumber(row.GetValueOrDefault("Age"), out var age)) SetDouble(k.Items[EdbSafeValues.CrackAge], age);
        foreach (var (at, field) in EdbSafeValues.CrackFields)
            if (E2kText.TryNumber(row.GetValueOrDefault(field), out var v))
                if (k.Items[at].Kind == Kind.Double) SetDouble(k.Items[at], v); else k.Items[at].Number = (long)Math.Round(v);
        Changed();
    }
}
