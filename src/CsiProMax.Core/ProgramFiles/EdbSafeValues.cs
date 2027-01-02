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
/// - a point spring's nonlinear option and its four elasto-plastic values: the five fields after its first period, in the order
///   of the program's own table (soil profile, footing, period, option, the four values). Every file holds 0 there, and its
///   table or .e2k says None. A spring made of links has none.
/// - a spring's colour, and a tendon section's: the Color field of its record.
/// - a slab's effective thicknesses 1, 2 and 12: the three thicknesses after the waffle ribs (8 in or 0.2 m in every
///   property, whatever its own thickness), and Orthotropic the yes/no after them.
/// - a case's floor cracking: its CrackSec record, which holds the form's own defaults (30 iterations, 0.005, creep 2,
///   shrinkage 0.0005, aging 0.8); its two yes/no say whether creep and shrinkage are the user's, and the age is before them.
/// - 2D Plate (UZ, RX, RY only): the run record's six active degrees of freedom, as ETABS keeps a plane model's.
/// Seen since in SAFE 20.1's own save of its forms (Ehab's last-values-1 and -2, 2026-12-23), so proven for SAFE 20.1:
/// - a column section's drop panel and capital and a tee's design flange: the end of its TimeDependent record. The slab of
///   a drop panel is its place in the slab list.
/// - a beam's design overwrites: LLRF is the frame's field 14; the cover type, the two covers and Ignore PT are four fields
///   of its AutoMesh record.
/// - Rigid Diaphragm At Top and Ignore Vertical Offsets: fields 46 and 21 of the run record.
/// - creep and shrinkage From Material Properties: the second of the two yes/no off, the first left on.
/// docs/NOT-PROVEN.md lists the others with the save that settles each.
/// </summary>
public static class EdbSafeValues
{
    static readonly string[] Options = ["None", "Compression Only", "Tension Only", "Elasto-Plastic"];
    static readonly string[] Plastic = ["Compression Stiffness", "Compression Strength", "Tension Stiffness", "Tension Strength"];
    static readonly string[] Thicknesses = ["Effective Thickness 1", "Effective Thickness 2", "Effective Thickness 12"];
    static readonly string[] Cracks = ["No Cracked Analysis", "Cracked (Short Term)", "Cracked (Long Term)"];
    // The fields of CrackSec format 4 (SAFE 20.1): the kind, the iterations, the tolerance, creep, shrinkage, aging.
    static readonly (int At, string Field)[] Crack = [(1, "Maximum Iterations"), (2, "Relative Convergence Tolerance"), (5, "Creep Coefficient"), (6, "Shrinkage Strain"), (9, "Aging Coefficient")];
    // How a long term crack's creep and shrinkage are given: the second yes/no after them, 0 for the materials' own (Ehab's
    // last-values-1: the first stays 1); the age is the days before them (2000 in every file).
    static readonly string[] CreepFrom = ["From Material Properties", "User Specified"];
    const string Creep = "Creep and Shrinkage Option", Age = "Age";
    internal const int CrackAge = 4, CreepUser = 8;
    /// <summary>A field's place in a record of this format: SAFE 22.7's 7 has one more whole number after the kind (2 in every file), the rest in format 4's order. Two
    /// of SAFE 22.7's own rafts have cracked cases of both terms in it, with the forms' 30 iterations, 0.005, creep 2, shrinkage 0.0005 and aging 0.8 (2027-01-02).</summary>
    internal static Value CrackItem(Value record, int at) => record.Items![at + (record.Format == 7 && at > 0 ? 1 : 0)];
    const string OptionU2 = "Nonlinear Option for U2", Plate = "Two Dimensional Only";
    // The forms' own tables by their whole names: SAFE's line springs have a table of the model too, of the same name.
    const string Slabs = SafeKept.Prefix + SafeKept.Slabs, CrackedCase = SafeKept.Prefix + SafeKept.CrackedCase, LineSprings = SafeKept.Prefix + SafeKept.LineSprings, Modeling = SafeKept.Prefix + SafeKept.Modeling;
    const string CaseMore = SafeKept.Prefix + SafeKept.CaseMore;
    const string Tendons = SafeKept.Prefix + SafeKept.TendonSections;
    const string Beams = SafeKept.Prefix + SafeKept.BeamOverwrites, Sections = SafeKept.Prefix + SafeKept.Sections;
    const string Rigid = "Rigid Diaphragm At Top", Offsets = "Ignore Vertical Offsets";
    internal const string DropOn = "Column Drop Panel?", DropSlab = "Column Drop Panel Slab Property", CapitalOn = "Include Column Capital?", FlangeOption = "Flange Dimension Option", CoverType = "Cover Specification Type", IgnorePt = "Ignore PT?", Llrf = "LLRF";
    /// <summary>The sizes of a drop panel, a capital, a design flange and a beam's covers, with the record's name or place of each.</summary>
    internal static readonly (string Place, string Field)[] DropSizes = [("Drop2", "Automatic Drop Panel Column 2-Axis"), ("Drop3", "Automatic Drop Panel Column 3-Axis")],
        CapitalSizes = [("Capital2", "Column Capital 2-Axis"), ("Capital3", "Column Capital 3-Axis"), ("CapitalHeight", "Column Capital Height")],
        FlangeSizes = [("FlangeWidth", "Flange Width"), ("FlangeDepth", "Slab Depth")];
    internal static readonly (int At, string Field)[] Covers = [(8, "Cover Top"), (9, "Cover Bottom")];
    static readonly string[] Flanges = ["", "Analysis Property", "Slab Property", "User Specified"], CoverTypes = ["", "From Preferences", "User Specified"];
    // The shape number of each column section with a Drop Panel form, and of the concrete tee.
    static readonly Dictionary<long, string> ColumnShapes = new() { [8] = "Concrete Rectangular", [9] = "Concrete Circle", [62] = "Concrete Trapezoid" };
    internal const long TeeShape = 40, EllShape = 26;
    // The tee or L a section is.
    static string? WithFlange(Value s) => s.Field("Shape")!.Number switch { TeeShape => "Concrete Tee", EllShape => "Concrete L", _ => null };
    internal const int RunOffsets = 21, RunRigid = 46, FrameLlrf = 14, CoverAt = 7, PtAt = 10;
    static readonly bool[] PlateDof = [false, false, true, true, true, false];

    public sealed record Row(string Table, string Name, Dictionary<string, string> Values);

    /// <summary>What the file itself says of them, in its own units; a value at its default (no option, not orthotropic, no cracking) has no row.</summary>
    public static List<Row> Rows(ProgramModel file)
    {
        var rows = new List<Row>();
        // ETABS keeps its springs in the same records; the rest are SAFE's own forms (Ahmed 2026-12-30: ETABS's spring forms were refused at the save).
        var safe = file.File.Program.StartsWith("SAFE", StringComparison.Ordinal);
        if (!safe && !file.File.Program.StartsWith("ETABS", StringComparison.Ordinal)) return rows; // ETABS itself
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
            Look(s, row);
            if (row.Count > 0) rows.Add(new(StructureExtras.SpringTable(line ? "line" : "area"), name, Named(row, name)));
            if (!line || first != 3) continue;
            row = Named(new() { [OptionU2] = Options[3] }, name); Values(row);
            rows.Add(new(LineSprings, name, row));
        }
        foreach (var s in PointSprings(properties.All("PointSpringProperty")))
        {
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            if (PointOption(s) is { } p && p[PointNonlinear].Number is > 0 and < 4 and var option)
            {
                row["NonlinOpt"] = Options[option];
                if (option == 3) for (var i = 0; i < 4; i++) row[Plastic[i]] = E2kText.Number(p[PointNonlinear + 1 + i].Double);
            }
            EdbSoil.SpringRow(file, s, row);
            Look(s, row);
            if (row.Count > 0) rows.Add(new(PointTable, s.Items![0].Text, Named(row, s.Items[0].Text)));
        }
        if (!safe) return rows;
        foreach (var s in properties.All("ShellProperty"))
            if (Flag(s) is { } flag && s.Items![flag].Number != 0)
            {
                var row = Named(new() { ["Orthotropic?"] = "Yes" }, s.Items[0].Text);
                for (var i = 0; i < 3; i++) row[Thicknesses[i]] = E2kText.Number(s.Items[FirstThickness + i].Double);
                rows.Add(new(Slabs, s.Items[0].Text, row));
            }
        foreach (var t in properties.All("TendonProp"))
            if (t.Field("Name")?.Text is { } name && t.Field("Color") is { Number: >= 0 } c) rows.Add(new(Tendons, name, Named(new() { ["Color"] = ColourWord((int)c.Number) }, name)));
        foreach (var c in file.Section(6).All("LoadCase"))
            if (c.Field("Name")?.Text is { } name && CrackOf(c) is { } k && k.Items![0].Number is > 0 and < 3 and var kind)
            {
                var row = Named(new() { ["Cracking Analysis"] = Cracks[kind] }, name);
                foreach (var (at, field) in Crack.Take(kind == 2 ? 5 : 2)) row[field] = E2kText.Number(CrackItem(k, at) is { Kind: Kind.Double } real ? real.Double : CrackItem(k, at).Number);
                if (kind == 2)
                {
                    var user = CrackItem(k, CreepUser).Number != 0;
                    row[Creep] = CreepFrom[user ? 1 : 0];
                    if (!user) row[Age] = E2kText.Number(CrackItem(k, CrackAge).Double);
                }
                rows.Add(new(CrackedCase, name, row));
            }
        rows.AddRange(EdbCaseMore.Rows(file));
        var modeling = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Dof(file) is { } dof && dof.Select(x => x.Number != 0).SequenceEqual(PlateDof)) modeling[Plate] = "Yes";
        if (Run(file) is { } run) { if ((run[RunRigid].Number & 0xFF) != 0) modeling[Rigid] = "Yes"; if (run[RunOffsets].Number != 0) modeling[Offsets] = "Yes"; }
        if (modeling.Count > 0) rows.Add(new(Modeling, "", modeling));
        foreach (var s in properties.All("FrameSection"))
            if (s.Field("TimeDependent") is { } t && t.Field("FlangeOption") is not null && s.Field("Name")?.Text is { } name)
            {
                void Sizes(Dictionary<string, string> to, (string Place, string Field)[] of) { foreach (var (place, field) in of) to[field] = E2kText.Number(t.Field(place)!.Double); }
                var row = new Dictionary<string, string>(StringComparer.Ordinal);
                if (ColumnShapes.TryGetValue(s.Field("Shape")!.Number, out var shape))
                {
                    if (t.Field("DropPanel")!.Number != 0)
                    {
                        row[DropOn] = "Yes"; Sizes(row, DropSizes);
                        if (t.Field("DropSlab")!.Number is > 0 and var at && properties.Field("Shells")?.Items is { } slabs && at <= slabs.Count) row[DropSlab] = slabs[(int)at - 1].Field("Name")!.Text;
                    }
                    if (t.Field("Capital")!.Number != 0) { row[CapitalOn] = "Yes"; Sizes(row, CapitalSizes); }
                }
                else if (t.Field("FlangeOption")!.Number is 2 or 3 && WithFlange(s) is { } flanged)
                {
                    shape = flanged; row[FlangeOption] = Flanges[t.Field("FlangeOption")!.Number];
                    if (t.Field("FlangeOption")!.Number == 3) Sizes(row, FlangeSizes);
                }
                if (row.Count > 0) rows.Add(new(Sections + shape, name, Named(row, name)));
            }
        // Naming a beam needs the lines and stories: only when one has an overwrite.
        if (file.Section(4).All("Frame").Any(f => Overwrites(f) is not null))
            foreach (var (name, f) in BeamsOf(file))
                if (Overwrites(f) is { } row) { row["Unique Name"] = name; rows.Add(new(Beams, name, row)); }
        return rows;
    }

    /// <summary>Whether everything an ETABS spring's row says is written: its options, colour and notes. A spring made of a link
    /// property or a soil profile and footing says more, and is refused by name.</summary>
    internal static bool SpringRowWritten(IReadOnlyDictionary<string, string> row) => row.All(kv => kv.Value.Length == 0 || kv.Key is "Name" or "Color" or "Notes" || Plastic.Contains(kv.Key)
        || kv.Key.StartsWith("NonlinOpt", StringComparison.Ordinal) && Options.Contains(kv.Value) || kv.Key == "Stiffness Option" && kv.Value == "User" || EdbSoil.OfSoil(row) && EdbSoil.SpringFields.Contains(kv.Key) || kv.Key == "Nonlinearity Specification" && kv.Value == "Quick");

    static readonly string PointTable = StructureExtras.SpringTable("point");
    /// <summary>The point spring definitions among a file's records. Format 1 is a column footing (EdbSoil). A spring given to a joint
    /// itself (the API's SetSpring) has a record with no name, one per joint: it is no definition, and two of them stopped the save of
    /// the whole file ("an item with the same key", RS1P.EDB, 2026-12-31).</summary>
    public static IEnumerable<Value> PointSprings(IEnumerable<Value> records) => records.Where(s => s.Format > 1 && s.Items![0].Text is { Length: > 0 } name && name != "~NothingString~");
    /// <summary>A point spring's fields when it is kept by its stiffness: the stiffnesses, a number, how it is given, the soil profile and footing, the first period, then the option.</summary>
    internal static List<Value>? PointOption(Value spring) => spring is { Class: "PointSpringProperty", Format: 4 or 5, Items.Count: > 7 } && spring.Items[7].Items is { Count: > PointNonlinear + 4 } p
        && p[PointNonlinear].Kind == Kind.Int32 && Enumerable.Range(PointNonlinear + 1, 4).All(i => p[i].Kind == Kind.Double) ? p : null;
    internal const int PointNonlinear = 6;

    /// <summary>A spring's notes and colour.</summary>
    static void Look(Value spring, Dictionary<string, string> row)
    {
        if (spring.Items![2].Kind == Kind.Text && spring.Items[2].Text is { Length: > 0 } notes && notes != "~NothingString~") row["Notes"] = notes;
        if (spring.Field("Color") is { } c) row["Color"] = ColourWord((int)c.Number);
    }
    internal static string ColourWord(int number) => EdbModel.ColourNames.GetValueOrDefault(number) ?? number.ToString(System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>The number of a colour given by name or number; null for a word the program does not have.</summary>
    internal static int? Colour(string? word) => word switch
    {
        null or "" => null, "Gray" => 8421504, _ when int.TryParse(word, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var n) => n,
        _ => EdbModel.ColourNames.Where(kv => kv.Value.Equals(word, StringComparison.OrdinalIgnoreCase)).Select(kv => (int?)kv.Key).FirstOrDefault(),
    };

    /// <summary>The file's rows put into the model just read from it, in the same units.</summary>
    public static void Take(StructuralModel m, ProgramModel file)
    {
        foreach (var r in Rows(file))
        {
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            if (!m.DefinitionTables.TryGetValue(r.Table, out var list)) m.DefinitionTables[r.Table] = list = [];
            if (list.Find(x => NameOf(x) == r.Name) is not { } held) list.Add(r.Values);
            else if (r.Table == PointTable) foreach (var (k, v) in r.Values) held.TryAdd(k, v); // its line said the soil profile
        }
        EdbSoil.Take(m, file);
        EdbWorkPlanes.Take(m, file);
        EdbUndeformed.Take(m, file);
    }

    /// <summary>
    /// The steps that make the file say what the model does. A value the file has no known place for (a hyperstatic
    /// case's three points) makes no step: it stays beside the file (SafeKept.Write).
    /// </summary>
    /// <param name="renamed">Line springs renamed in the same save, the file's name to the new one.</param>
    /// <param name="beams">The beams' overwrites, which come last of all steps; false, everything else.</param>
    public static IEnumerable<(string What, Action<EdbEdits> Step)> Plan(StructuralModel target, ProgramModel file, IReadOnlyDictionary<string, string> renamed, bool beams)
    {
        if (target.Target is not (ProgramOptions.Safe or ProgramOptions.Etabs)) yield break;
        // A line spring renamed in the same save has its new name when these steps run.
        var was = Rows(file).ToDictionary(r => (r.Table, r.Table == LineSprings || r.Table == StructureExtras.SpringTable("line") ? renamed.GetValueOrDefault(r.Name) ?? r.Name : r.Name), r => r.Values);
        var now = Wanted(target).ToDictionary(r => (r.Table, r.Name), r => r.Values);
        foreach (var key in was.Keys.Union(now.Keys))
        {
            var (a, b) = (was.GetValueOrDefault(key), now.GetValueOrDefault(key)); var (table, name) = key;
            if (table == CaseMore)
            {
                // A staged case's stages name groups and are written late: its own fields after them, as every case's.
                if (!beams || EdbCaseMore.Same(a, b) || !target.LoadCases.Exists(c => c.Name == name)) continue;
                var (from, to) = (a ?? [], b ?? []);
                yield return ($"load case {name}: Load Case Data, {string.Join(", ", to.Keys.Union(from.Keys).Where(k => k != "Name" && (k != EdbCaseMore.Mass || to.ContainsKey(k)) && !Equal(from.GetValueOrDefault(k), to.GetValueOrDefault(k))).Select(k => $"{k.ToLowerInvariant()} {to.GetValueOrDefault(k) ?? "as the form comes"}"))}", e => e.SetCaseMore(name, from, to));
                continue;
            }
            if (table == Beams != beams || Same(a, b) || !Holds(file, table)) continue;
            b ??= [];
            if (table == Modeling)
            {
                // The degrees of freedom of a 2D plate go with the .e2k's own line (DofWords).
                foreach (var (field, at) in new[] { (Rigid, RunRigid), (Offsets, RunOffsets) })
                    if (b.ContainsKey(field) is var on && on != (a?.ContainsKey(field) == true)) yield return ($"analysis modeling options: {field} {(on ? "on" : "off")}", e => e.SetModelingOption(at, on));
            }
            else if (table == Beams) { if (target.LineAssigns.Exists(l => l.Label + "@" + l.Story == name)) yield return ($"beam {name.Replace("@", " at ", StringComparison.Ordinal)}: design overwrites{(b.GetValueOrDefault(CoverType) == CoverTypes[1] ? ", cover from the preferences" : "")}", e => e.SetBeamOverwrites(name, b)); }
            else if (table.StartsWith(Sections, StringComparison.Ordinal))
            {
                if (!target.FrameSections.Exists(s => s.Name == name && Sections + s.Shape == table)) continue;
                if (table is Sections + "Concrete Tee" or Sections + "Concrete L") yield return ($"frame section {name}: design flange", e => e.SetDesignFlange(name, b));
                else yield return ($"frame section {name}: drop panel and column capital", e => e.SetDropPanel(name, b));
            }
            else if (table == Slabs) { if (target.ShellSections.Exists(s => s.Name == name)) yield return ($"slab property {name}: orthotropic thicknesses", e => e.SetOrthotropic(name, b)); }
            else if (table == Tendons) { if (b.GetValueOrDefault("Color") is { } colour && Colour(colour) is { } shown && SlabDefs.TendonSectionList(target).Exists(s => s.Name == name)) yield return ($"tendon section {name}: colour {colour}", e => e.SetTendonColour(name, shown)); }
            else if (table == CrackedCase) { if (target.LoadCases.Exists(c => c.Name == name)) yield return ($"load case {name}: floor cracking analysis{(CrackKind(b.GetValueOrDefault("Cracking Analysis")) == 2 && CreepOption(b) == 0 ? ", long term" : "")}", e => e.SetFloorCracking(name, b)); }
            else if (!PropertyDefs.Springs(target).Exists(s => s.Name == name)) continue;
            else if (table == PointTable) yield return ($"point spring {name}: nonlinear option, colour and notes", e => e.SetPointSpringOptions(name, b));
            else if (table == LineSprings) yield return ($"line spring {name}: elasto-plastic values", e => e.SetSpringOptions(name, true, b, plastic: true));
            else
                yield return ($"{(table == StructureExtras.SpringTable("line") ? "line" : "area")} spring {name}: nonlinear option, colour and notes", e => e.SetSpringOptions(name, table == StructureExtras.SpringTable("line"), b, plastic: false));
        }
    }

    /// <summary>What a file just written lacks of them.</summary>
    public static IEnumerable<string> ReadBack(StructuralModel target, ProgramModel back)
    {
        if (target.Target is not (ProgramOptions.Safe or ProgramOptions.Etabs)) yield break;
        var got = Rows(back).ToDictionary(r => (r.Table, r.Name), r => r.Values);
        foreach (var r in Wanted(target))
            if (r.Table == CaseMore ? !EdbCaseMore.Same(got.GetValueOrDefault((r.Table, r.Name)), r.Values) : Holds(back, r.Table) && !Same(got.GetValueOrDefault((r.Table, r.Name)), r.Values)) yield return $"read back: {(r.Name.Length > 0 ? r.Name + "'s " : "")}{r.Table.Replace(SafeKept.Prefix, "", StringComparison.Ordinal)} values are not in the file";
    }

    /// <summary>False for a floor cracking record of a format not seen in SAFE 20.1, 20.3 or 22.7: it stays beside the file.</summary>
    static bool Holds(ProgramModel file, string table) => table == CrackedCase ? file.Section(6).All("CrackSec").Any(k => k.Format is 4 or 5 or 7)
        : !table.StartsWith(Sections, StringComparison.Ordinal) || table is Sections + "Concrete Tee" or Sections + "Concrete L" || ColumnShapes.ContainsValue(table[Sections.Length..]);

    /// <summary>The model's rows with only the fields the file has a place for, and none at its default.</summary>
    static IEnumerable<Row> Wanted(StructuralModel m)
    {
        foreach (var (table, name, all) in m.Target == ProgramOptions.Etabs ? SafeKept.SpringRows(m) : SafeKept.All(m))
        {
            if (table == CaseMore) { if (EdbCaseMore.Placed(m, name, all) is { Count: > 0 } placed) yield return new(table, name, placed); continue; }
            var fields = table switch
            {
                Slabs => all.GetValueOrDefault("Orthotropic?") == "Yes" ? ["Orthotropic?", .. Thicknesses] : [],
                CrackedCase => Array.IndexOf(Cracks, all.GetValueOrDefault("Cracking Analysis")) switch { 1 => ["Cracking Analysis", .. Crack.Take(2).Select(c => c.Field)], 2 => ["Cracking Analysis", Creep, .. all.GetValueOrDefault(Creep) == CreepFrom[0] ? [Age] : Array.Empty<string>(), .. Crack.Select(c => c.Field)], _ => [] },
                Tendons => ["Color"],
                LineSprings => all.GetValueOrDefault(OptionU2) == Options[3] ? [OptionU2, .. Plastic] : [],
                Modeling => new[] { Plate, Rigid, Offsets }.Where(f => all.GetValueOrDefault(f) == "Yes").ToArray(),
                _ when table == Beams || table.StartsWith(Sections, StringComparison.Ordinal) => Meant(table, all),
                _ when !SafeKept.Own(table) => [],
                _ when table == PointTable => all.GetValueOrDefault("NonlinOpt") == Options[3] ? ["NonlinOpt", "Notes", "Color", .. Plastic] : ["NonlinOpt", "Notes", "Color"],
                _ => all.GetValueOrDefault("NonlinOpt3") == Options[3] ? ["NonlinOpt3", "Notes", "Color", .. Plastic] : (string[])["NonlinOpt2", "NonlinOpt3", "Notes", "Color"],
            };
            var row = fields.Where(f => all.GetValueOrDefault(f) is { Length: > 0 } v && !(f.StartsWith("NonlinOpt", StringComparison.Ordinal) && !Options.Skip(1).Contains(v))).ToDictionary(f => f, f => all[f], StringComparer.Ordinal);
            // Every colour in the file's own word.
            if ((SafeKept.Own(table) || table == Tendons) && row.TryGetValue("Color", out var colour)) { if (Colour(colour) is { } n) row["Color"] = ColourWord(n); else row.Remove("Color"); }
            // A value left out of a row is the form's own default; the file always says it.
            if (row.Count > 0) yield return new(table, name, row);
        }
    }

    /// <summary>The file says every value the model gives (it may say more: a default the model left out).</summary>
    static bool Same(Dictionary<string, string>? file, Dictionary<string, string>? model) =>
        model is null ? file is null || file.Keys.All(k => k is "Name" or "Color" || EdbSoil.SpringFields.Contains(k)) : file is not null && model.All(kv => Equal(file.GetValueOrDefault(kv.Key), kv.Value)) && file.All(kv => model.ContainsKey(kv.Key) || !(kv.Key is "Notes" or "NonlinOpt" or "NonlinOpt2" or "NonlinOpt3" or CoverType || kv.Key == Llrf && kv.Value != "1"
            || kv.Value == "Yes" && kv.Key is DropOn or CapitalOn or IgnorePt or Plate or Rigid or Offsets));

    /// <summary>The fields of a section's or beam's form that say something: not the sizes of what is off, nor a default.</summary>
    internal static string[] Meant(string table, IReadOnlyDictionary<string, string> row)
    {
        bool On(string f) => row.GetValueOrDefault(f) == "Yes";
        if (table == Beams) return [.. row.GetValueOrDefault(CoverType) switch { "From Preferences" => new[] { CoverType }, "User Specified" => [CoverType, "Cover Top", "Cover Bottom"], _ => [] }, .. row.GetValueOrDefault(Llrf) is { Length: > 0 } v && !Equal(v, "1") ? [Llrf] : Array.Empty<string>(), .. On(IgnorePt) ? [IgnorePt] : Array.Empty<string>()];
        if (row.GetValueOrDefault(FlangeOption) is "Slab Property" or "User Specified") return row[FlangeOption] == "User Specified" ? [FlangeOption, "Flange Width", "Slab Depth"] : [FlangeOption];
        return [.. On(DropOn) ? [DropOn, DropSlab, .. DropSizes.Select(d => d.Field)] : Array.Empty<string>(), .. On(CapitalOn) ? [CapitalOn, .. CapitalSizes.Select(d => d.Field)] : Array.Empty<string>()];
    }
    /// <summary>Whether a value of a row says nothing, though it is not empty (<see cref="Meant"/>); a tee's bars and covers always do.</summary>
    internal static bool Idle(string table, IReadOnlyDictionary<string, string> row, string field) =>
        table == CaseMore && row.TryGetValue(field, out var said) && EdbCaseMore.Idle(field, said) || field is not ("Name" or "Unique Name" or "Longitudinal Rebar Material" or "Shear Rebar Material") && (table == Beams || table.StartsWith(Sections, StringComparison.Ordinal) && !(row.ContainsKey(FlangeOption) && field.StartsWith("Cover ", StringComparison.Ordinal))) && !Meant(table, row).Contains(field);
    internal static string NameOf(IReadOnlyDictionary<string, string> row) => row.GetValueOrDefault("Name") ?? row.GetValueOrDefault("Unique Name") ?? "";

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
    internal static Value? CrackOf(Value loadCase) => loadCase.All("CrackSec").FirstOrDefault(k => k.Format is 4 or 5 && k.Items is { Count: > 9 } || k.Format == 7 && k.Items is { Count: > 10 }); // SAFE 20.3's 5 is 4 with one more number after the aging
    internal static List<Value>? Dof(ProgramModel file) => file.Section(1).All("RunArray").ToList() is [var run] && run.Field("ActiveDOF")?.Items is { Count: 6 } d ? d : null;
    internal static List<Value>? Run(ProgramModel file) => file.Section(1).All("RunArray").ToList() is [{ Format: 11, Items: { Count: > RunRigid } run }] && run[RunRigid].Kind == Kind.Int32 && run[RunOffsets].Kind == Kind.Byte ? run : null;

    /// <summary>Every beam by its label@story, as the .e2k names it.</summary>
    internal static IEnumerable<(string Name, Value Frame)> BeamsOf(ProgramModel file)
    {
        static List<Value> List(Value section, int at) => (section.Items![at].Items ?? []).Where(v => v.Class is not null).ToList();
        var lines = List(file.Section(3), 2);
        var stories = List(file.Section(1), 33) is [var tower, ..] ? List(tower, 10).Where(s => s.Field("Name")!.Text != "~NothingString~").Select(s => s.Field("Name")!.Text).ToList() : [];
        foreach (var f in List(file.Section(4), 1))
            if (f.Field("Kind2")?.Number == 2 && f.Field("LineBay")!.Number is > 0 and var line && line <= lines.Count && f.Field("Story")!.Number is > 0 and var story && story <= stories.Count)
                yield return (lines[(int)line - 1].Field("Name")!.Text + "@" + stories[(int)story - 1], f);
    }

    static List<Value>? Cover(Value frame) => frame.Field("AutoMesh") is { Class: "S_FrameAutoMesh", Items: { Count: > PtAt } a } && a[CoverAt].Kind == Kind.Int32 && a[8].Kind == Kind.Double && a[9].Kind == Kind.Double && a[PtAt].Kind == Kind.Byte ? a : null;

    /// <summary>A beam's overwrites, null when all are the defaults. A column keeps the factor SAFE itself worked out in the same field, with its area after it.</summary>
    static Dictionary<string, string>? Overwrites(Value frame)
    {
        if (frame.Field("Kind2")?.Number != 2 || frame.Items![FrameLlrf].Kind != Kind.Double) return null;
        var row = new Dictionary<string, string>(StringComparer.Ordinal);
        var factor = frame.Items[FrameLlrf].Double;
        if (factor > 0 && factor != 1 && frame.Items[FrameLlrf + 1].Double == 0) row[Llrf] = E2kText.Number(factor);
        if (Cover(frame) is { } a)
        {
            if (a[CoverAt].Number is 1 or 2) row[CoverType] = CoverTypes[a[CoverAt].Number];
            if (a[CoverAt].Number == 2) foreach (var (at, field) in Covers) row[field] = E2kText.Number(a[at].Double);
            if (a[PtAt].Number != 0) row[IgnorePt] = "Yes";
        }
        return row.Count > 0 ? row : null;
    }

    /// <summary>A beam's overwrites put in, or all back at the defaults with an empty row. False when its record is of another shape.</summary>
    internal static bool Put(Value frame, IReadOnlyDictionary<string, string> row, Action<Value, double> set)
    {
        if (Cover(frame) is not { } a || frame.Items![FrameLlrf].Kind != Kind.Double) return false;
        if (E2kText.TryNumber(row.GetValueOrDefault(Llrf), out var factor)) set(frame.Items[FrameLlrf], factor);
        else if (frame.Items[FrameLlrf + 1].Double == 0) set(frame.Items[FrameLlrf], 1);
        a[CoverAt].Number = Math.Max(0, row.GetValueOrDefault(CoverType) is { Length: > 0 } type ? Array.IndexOf(CoverTypes, type) : 0);
        foreach (var (at, field) in Covers) if (E2kText.TryNumber(row.GetValueOrDefault(field), out var v)) set(a[at], v);
        a[PtAt].Number = row.GetValueOrDefault(IgnorePt) == "Yes" ? 1 : 0;
        return true;
    }

    /// <summary>A new beam never takes the overwrites of the one its record is copied from.</summary>
    internal static void NoOverwrites(Value frame) { if (Overwrites(frame) is not null) Put(frame, new Dictionary<string, string>(), EdbEdits.SetSize); }

    /// <summary>The same for a new section's drop panel, capital and design flange.</summary>
    internal static void NoDropPanel(Value section)
    {
        if (section.Class != "FrameSection" || section.Field("TimeDependent") is not { } t || t.Field("DropPanel") is not { } drop) return;
        t.Field("FlangeOption")!.Number = 1;
        t.Field("Flange")!.Number = drop.Number = t.Field("Capital")!.Number = t.Field("DropSlab")!.Number = 0;
    }

    /// <summary>A slab property taken out of its list: the drop panels made of a later one follow it.</summary>
    internal static void SlabGone(ProgramModel file, long at)
    {
        foreach (var s in file.Section(2).All("FrameSection"))
            if (s.Field("TimeDependent")?.Field("DropSlab") is { } slab && slab.Number >= at) slab.Number = slab.Number == at ? 0 : slab.Number - 1;
    }

    /// <summary>The last fields of a section's TimeDependent record by ETABS's own places: ETABS has them in a group, SAFE one after the other.</summary>
    internal static List<Value>? Tail(List<Value> time) => time.Count > 4 ? time[4].Items is { Count: > 16 } group ? group : time.Count > 22 ? time.Skip(5).ToList() : null : null;
    internal static int Flange(string? word) => Math.Max(1, word is null ? 1 : Array.IndexOf(Flanges, word));

    /// <summary>
    /// The 2D plate option in the words of the .e2k's ACTIVEDOF line, which the writer and its read-back know: UZ RX RY
    /// when it is on, all six when it is taken off a file that has it.
    /// </summary>
    public static string? DofWords(StructuralModel m, string? now)
    {
        if (m.Target != ProgramOptions.Safe) return null;
        const string plate = "UZ RX RY";
        var on = Wanted(m).Any(r => r.Table == Modeling && r.Values.ContainsKey(Plate));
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
    internal static void SetSize(Value v, double to) => SetDouble(v, to);

    Value SafeSectionTail(string name)
    {
        var s = Model.Section(PropertiesSection).All("FrameSection").FirstOrDefault(p => p.Field("Name")?.Text == name) ?? throw NoTemplate($"frame section {name}");
        return s.Field("TimeDependent") is { } t && t.Field("DropPanel") is not null ? t : throw NoTemplate($"frame section {name}'s record of a known shape");
    }

    /// <summary>A column section's drop panel and column capital, each off when the row does not have it (<see cref="EdbSafeValues"/>).</summary>
    public void SetDropPanel(string name, IReadOnlyDictionary<string, string> row)
    {
        var t = SafeSectionTail(name);
        var (drop, capital) = (row.GetValueOrDefault(EdbSafeValues.DropOn) == "Yes", row.GetValueOrDefault(EdbSafeValues.CapitalOn) == "Yes");
        var slab = 0;
        if (drop && row.GetValueOrDefault(EdbSafeValues.DropSlab) is { Length: > 0 } of)
            slab = (Model.Section(PropertiesSection).Field("Shells")?.Items ?? []).FindIndex(p => p.Field("Name")?.Text == of) + 1 is > 0 and var at ? at : throw Refused($"the drop panel of frame section {name}: slab {of}, which the file has not got");
        t.Field("DropPanel")!.Number = drop ? 1 : 0;
        if (drop) t.Field("DropSlab")!.Number = slab; // off, the slab and the sizes stay as SAFE leaves them (CAP of last-values-1)
        t.Field("Capital")!.Number = capital ? 1 : 0;
        SafeSizes(t, row, [.. EdbSafeValues.DropSizes, .. EdbSafeValues.CapitalSizes]);
    }

    /// <summary>A concrete tee's or L's design flange: the section's own, the slab's, or the user's width and depth.</summary>
    public void SetDesignFlange(string name, IReadOnlyDictionary<string, string> row)
    {
        var t = SafeSectionTail(name);
        var option = EdbSafeValues.Flange(row.GetValueOrDefault(EdbSafeValues.FlangeOption));
        t.Field("FlangeOption")!.Number = option;
        SafeSizes(t, row, EdbSafeValues.FlangeSizes);
    }

    void SafeSizes(Value t, IReadOnlyDictionary<string, string> row, (string Place, string Field)[] sizes)
    {
        foreach (var (place, field) in sizes) if (E2kText.TryNumber(row.GetValueOrDefault(field), out var v)) SetDouble(t.Field(place)!, v);
        Changed();
    }

    /// <summary>A tendon section's display colour, as SAFE 20.1 gave its own CPM-T1 yellow (tendon-prop.FDB).</summary>
    public void SetTendonColour(string name, int colour)
    {
        var t = PropertyList("Tendons", "the tendon section list").FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw NoTemplate($"tendon section {name}");
        t.Field("Color")!.Number = colour;
        Changed();
    }

    /// <summary>A beam's design overwrites, by its label@story.</summary>
    public void SetBeamOverwrites(string name, IReadOnlyDictionary<string, string> row)
    {
        var frame = EdbSafeValues.BeamsOf(Model).FirstOrDefault(b => b.Name == name).Frame ?? throw NoTemplate($"beam {name}");
        if (!EdbSafeValues.Put(frame, row, SetDouble)) throw NoTemplate($"beam {name}'s record of a known shape");
        Changed();
    }

    /// <summary>Rigid Diaphragm At Top or Ignore Vertical Offsets, by its place in the run record.</summary>
    public void SetModelingOption(int at, bool on)
    {
        var field = (EdbSafeValues.Run(Model) ?? throw NoTemplate("the run record of a known shape"))[at];
        // The yes/no is the first byte of the rigid diaphragm's place: the number of analysis threads begins right after it.
        field.Number = field.Number & ~0xFF | (on ? 1L : 0L);
        Changed();
    }

    /// <summary>A line or area spring's nonlinear option with its elasto-plastic values, and its notes (<see cref="EdbSafeValues"/>).</summary>
    /// <param name="plastic">The row is a line spring's elasto-plastic one; an empty row takes the option off.</param>
    public void SetSpringOptions(string name, bool line, IReadOnlyDictionary<string, string> row, bool plastic)
    {
        var s = Model.Section(PropertiesSection).All(line ? "LineSpringProperty" : "AreaSpringProperty").FirstOrDefault(p => p.Items?[0].Text == name) ?? throw NoTemplate($"spring {name}");
        var (_, at) = EdbSafeValues.Spring(s) ?? throw NoTemplate($"spring {name}'s record of a known shape");
        var f = s.Items!;
        if (!IsSafeFile && (EdbSafeValues.Option(row.GetValueOrDefault("NonlinOpt2")) > 0 || EdbSafeValues.Option(row.GetValueOrDefault("NonlinOpt3")) > 0)) NotProvenInEtabs($"the nonlinear option of spring {name}");
        int Now() => (int)(f[5].Number >> 8 & 0xff);
        void Set(int option) => f[5].Number = f[5].Number & ~0xff00L | (long)option << 8;
        if (line && plastic) { if (row.Count > 0) Set(3); else if (Now() == 3) Set(0); }
        else
        {
            // A line spring's elasto-plastic option has a row of its own, so this one leaves it.
            if (!line || Now() != 3) Set(EdbSafeValues.Option(row.GetValueOrDefault(line ? "NonlinOpt2" : "NonlinOpt3")));
            if (line) f[7].Number = EdbSafeValues.Option(row.GetValueOrDefault("NonlinOpt3"));
            SetSpringLook(s, name, row);
        }
        for (var i = 0; i < 4; i++)
            if (E2kText.TryNumber(row.GetValueOrDefault(EdbSafeValues.PlasticFields[i]), out var v)) SetDouble(f[at + i], v);
        Changed();
    }

    /// <summary>A point spring's nonlinear option, colour and notes (<see cref="EdbSafeValues"/>).</summary>
    public void SetPointSpringOptions(string name, IReadOnlyDictionary<string, string> row)
    {
        var s = Model.Section(PropertiesSection).All("PointSpringProperty").FirstOrDefault(p => p.Format > 1 && p.Items?[0].Text == name) ?? throw NoTemplate($"spring {name}");
        var option = EdbSafeValues.Option(row.GetValueOrDefault("NonlinOpt"));
        if (EdbSafeValues.PointOption(s) is { } p)
        {
            if (option > 0 && !IsSafeFile) NotProvenInEtabs($"the nonlinear option of spring {name}");
            p[EdbSafeValues.PointNonlinear].Number = option;
            for (var i = 0; i < 4; i++)
                if (E2kText.TryNumber(row.GetValueOrDefault(EdbSafeValues.PlasticFields[i]), out var v)) SetDouble(p[EdbSafeValues.PointNonlinear + 1 + i], v);
        }
        else if (option > 0) throw Refused($"a nonlinear option of point spring {name}, which is made of links");
        SetSpringLook(s, name, row);
        Changed();
    }

    /// <summary>A spring's notes, and its colour where one is given.</summary>
    void SetSpringLook(Value spring, string name, IReadOnlyDictionary<string, string> row)
    {
        var (f, notes) = (spring.Items!, row.GetValueOrDefault("Notes") ?? "");
        // A spring made in the same save has its empty notes as one byte, the same byte as an empty text.
        if (f[2] is { Kind: Kind.Byte, Number: 0 } && notes.Length > 0) f[2] = new Value { Kind = Kind.Text, Name = "Notes" };
        if (f[2].Kind == Kind.Text) { if (notes.Length > 0 || f[2].Text != "~NothingString~") SetText(f[2], notes); }
        else if (notes.Length > 0) throw Refused($"the notes of spring {name}");
        if (EdbSafeValues.Colour(row.GetValueOrDefault("Color")) is { } colour) spring.Field("Color")!.Number = colour;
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
        var k = EdbSafeValues.CrackOf(c) ?? throw NoTemplate($"load case {name}'s floor cracking record of a known format");
        if (k.Format == 7) NotProven($"load case {name}: floor cracking analysis in SAFE 22.7's file");
        k.Items![0].Number = EdbSafeValues.CrackKind(row.GetValueOrDefault("Cracking Analysis"));
        if (EdbSafeValues.CreepOption(row) is >= 0 and var user) EdbSafeValues.CrackItem(k, EdbSafeValues.CreepUser).Number = user;
        if (E2kText.TryNumber(row.GetValueOrDefault("Age"), out var age)) SetDouble(EdbSafeValues.CrackItem(k, EdbSafeValues.CrackAge), age);
        foreach (var (at, field) in EdbSafeValues.CrackFields)
            if (E2kText.TryNumber(row.GetValueOrDefault(field), out var v))
                if (EdbSafeValues.CrackItem(k, at) is { Kind: Kind.Double } real) SetDouble(real, v); else EdbSafeValues.CrackItem(k, at).Number = (long)Math.Round(v);
        Changed();
    }
}
