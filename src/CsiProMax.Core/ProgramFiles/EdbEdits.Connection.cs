using CsiProMax.E2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Steel Connection Design preferences in section 10's AutoDeskModel@13. The record keeps one block per connection type,
/// each with its ConnectionName; a row's place is counted from that name. What shows each place:
/// - U2 (ETABS 23.2 Ultimate, 2026-12-14): Beam-Beam Partial Depth's Bolt Spacing 75 -> 80 mm, 29 after the name. Proven.
/// - The record's own names: SteelCode, Material (the plate), WeldElectrode, Concrete (the pedestal).
/// - The defaults of 135 files against the form's pictures (field/reference-forms/etabs/Design/70-84): a file in inches
///   holds the form's own numbers (1.5, 1.25, 3, 2.5, 7/8 ...), and one in mm or m 25 mm for each inch. Not proven.
/// The whole numbers just before a name (1, 3, 4) are the record's own version numbers, not a preference: with the first
/// one changed ETABS 23.2 says "Error opening connection design data" and puts every block back to its defaults (NP02,
/// 2026-12-23). So a place is never counted back from a name.
/// - W30 (ETABS 23.2, 2026-12-23, one change on each list, with pictures of the lists): Bolt Types, Hole Types, Number of Bolt
///   Column, N, the anchor rods' material and heads are the place in the form's list, from 0; the schedule's Default Mode is a word;
///   a combination picked for the connection design has it in its own record. Proven.
/// - CP1 (ETABS 23.2, 2026-12-23): our own changed file open in the form, all 18 rows of Partial Depth pictured at the values
///   read here, then Length a 62.5 -> 65 and Plate Thickness 9.4 -> 12 saved at these places. The two coping depths are both
///   50 there, so which is which stays not proven, as do the other blocks' own rows.
/// - F16 (ETABS 23.2, 2026-12-31): 11 rows typed in the form, three of Partial Depth, four of Beam-Column Shear Major Axis (gap, spacing,
///   weld, plate) and four of Column-Footing (plate, offset a, clearance c, weld), each at the place read here. Proven.
/// </summary>
public sealed partial class EdbEdits
{
    static readonly Dictionary<string, string> ConnectionBlocks = new(StringComparer.Ordinal)
    {
        ["Beam-Beam|Partial Depth"] = "Vertical Plate (Partial Depth)", ["Beam-Beam|Partial Depth with Top"] = "Vertical Plate (Partial Depth with Top)",
        ["Beam-Beam|Full Depth"] = "Vertical Plate (Full)", ["Beam-Beam|Horizontal"] = "Horizontal Plate",
        ["Beam-Column|Beam Column Shear Major Axis"] = "Beam Column Shear Major Axis", ["Beam-Column|Beam Column Shear Minor Axis"] = "Beam Column Shear Minor Axis",
        ["Beam-Column|Beam Column Moment Major Axis"] = "Beam Column Moment Major Axis", ["Beam-Column|Beam Column Moment Minor Axis"] = "Beam Column Moment Minor Axis",
        ["Column-Footing"] = "Column Footing Preferences",
    };

    // How a row's value is kept: a length; the 1/16 weld number, which the file scales as a length of 25 mm to the inch
    // (4 is 100 mm, 6 is 150 mm); a plain number; a word; Yes/No.
    enum ConnectionAs { Length, Weld, Number, Word, YesNo, Pick }

    // The form's lists in its order (W30's pictures); the box cuts the slip-critical names and the grades short. Seen in a save: A325-N 1,
    // A325-X 2, the last A490-SC 8, OVS 1, 2 columns 1, the last grade 2, Heavy Square 1.
    static readonly Dictionary<string, string[]> ConnectionLists = new(StringComparer.Ordinal)
    {
        ["Bolt Types"] = ["A307", "A325-N", "A325-X", "A490-N", "A490-X", "A325-SC Class A", "A325-SC Class B", "A490-SC Class A", "A490-SC Class B"],
        ["Hole Types"] = ["STD", "OVS"], ["Number of Bolt Column, N"] = ["1 column", "2 columns"],
        ["Anchor Rod Material [ASTM]"] = ["F1554 Gr 36", "F1554 Gr 55", "F1554 Gr 105"], ["Anchor Rod Heads and Nuts"] = ["Square", "Heavy Square", "Hex", "Heavy Hex"],
    };
    // "F1554 Gr36" was the Engine's own spelling before 2026-12-23.
    static int ConnectionPick(string item, string value) => Array.FindIndex(ConnectionLists[item], x => x.Replace(" ", "") == value.Replace(" ", ""));
    static readonly Dictionary<string, string> ConnectionModes = new(StringComparer.Ordinal)
    {
        ["Auto"] = "AutoDepth", ["Horizontal"] = "Horizontal", ["Partial Depth with Top"] = "PartialDepthWithTop", ["Full Depth"] = "FullDepth", ["Partial Depth"] = "PartialDepth",
    };

    /// <summary>True for the rows whose place ETABS's own saves show (U2, W30, CP1) or that it read and kept (NP02).</summary>
    public static bool ConnectionProven(string group, string item) => group.Length == 0 || group == "Combinations" || group == "Schedule" && item is "Horizontal" or "Default Mode"
        || group == "Beam-Beam|Partial Depth" && !item.StartsWith("Coping Depth", StringComparison.Ordinal) || ConnectionLists.ContainsKey(item)
        || item is "Weld Thickness, [1/16]D" or "Plate Thickness, T" && group is "Beam-Column|Beam Column Shear Major Axis" or "Column-Footing"
        || group == "Beam-Column|Beam Column Shear Major Axis" && item is "Bolt Spacing, S" or "Bolt Column Gap, g" || group == "Column-Footing" && item is "Offset, a" or "Bolts Clearance, c";

    static (int At, ConnectionAs As)? ConnectionPlace(string group, string item)
    {
        var (beam, column, footing) = (group.StartsWith("Beam-Beam|", StringComparison.Ordinal), group.StartsWith("Beam-Column|", StringComparison.Ordinal), group == "Column-Footing");
        (int, ConnectionAs)? any = item switch
        {
            "Bolt Size" => (2, ConnectionAs.Word),
            "Weld Material" => (9, ConnectionAs.Word),
            "Weld Thickness, [1/16]D" => (10, ConnectionAs.Weld),
            "Plate Material" => (11, ConnectionAs.Word),
            "Plate Thickness, T" => (13, ConnectionAs.Length),
            _ => null,
        };
        if (any is not null) return any;
        if (footing)
            return item switch
            {
                "Anchor Rod Heads and Nuts" => (29, ConnectionAs.Pick), "Anchor Rod Material [ASTM]" => (31, ConnectionAs.Pick),
                "Anchor Rod Size" => (28, ConnectionAs.Word), "Pedestal Material" => (30, ConnectionAs.Word), "Embedment Length, hef" => (32, ConnectionAs.Length),
                "Width Increment, dN" => (34, ConnectionAs.Length), "Height Increment, dB" => (35, ConnectionAs.Length), "Min Width, Nmin" => (36, ConnectionAs.Length),
                "Min Height, Bmin" => (37, ConnectionAs.Length), "Max Width, Nmax" => (38, ConnectionAs.Length), "Max Height, Bmax" => (39, ConnectionAs.Length),
                "Offset, Leh" => (40, ConnectionAs.Length), "Offset, Lev" => (41, ConnectionAs.Length), "Offset, a" => (42, ConnectionAs.Length), "Offset, b" => (43, ConnectionAs.Length),
                "Bolts Clearance, c" => (44, ConnectionAs.Length), _ => null,
            };
        if (!beam && !column) return null;
        return item switch
        {
            "Bolt Types" => (1, ConnectionAs.Pick), "Hole Types" => (3, ConnectionAs.Pick),
            "Number of Bolt Column, N" when column && !group.EndsWith("Moment Major Axis", StringComparison.Ordinal) => (35, ConnectionAs.Pick),
            "Offset, G" => (26, ConnectionAs.Length), "Length, Leh" => (27, ConnectionAs.Length), "Length, Lev" => (28, ConnectionAs.Length), "Bolt Spacing, S" => (29, ConnectionAs.Length),
            "Length, a" => (31, ConnectionAs.Length), "Pref. Number of Bolts, n" => (33, ConnectionAs.Number),
            "Plate Offset, b" when beam => (32, ConnectionAs.Length), "Offset, Gt" when beam => (34, ConnectionAs.Length), "Coping Depth, dct" when beam => (35, ConnectionAs.Length),
            "Coping Depth, dcb" when beam => (36, ConnectionAs.Length), "Consider Eccentricity" when beam => (37, ConnectionAs.YesNo),
            "Bolt Column Gap, g" when column => (36, ConnectionAs.Length),
            "Consider Eccentricity" when group.EndsWith("Shear Major Axis", StringComparison.Ordinal) => (38, ConnectionAs.YesNo),
            _ => null,
        };
    }

    /// <summary>True when the row's place is known and its value can be kept there.</summary>
    public static bool ConnectionKnown(string group, string item, string value)
    {
        if (group.Length == 0) return item == "Design Code" && value.StartsWith("AISC 360-", StringComparison.Ordinal);
        if (group == "Combinations") return value == "Yes";
        if (group == "Schedule" && item == "Default Mode") return ConnectionModes.ContainsKey(value);
        if (group == "Schedule") return item is "Horizontal" or "Partial" && E2kText.TryNumber(value, out var d) && d >= 0;
        if (!ConnectionBlocks.ContainsKey(group) || ConnectionPlace(group, item) is not { } place) return false;
        return place.As switch
        {
            ConnectionAs.Word => value.Length > 0,
            ConnectionAs.YesNo => value is "Yes" or "No", ConnectionAs.Pick => ConnectionPick(item, value) >= 0,
            _ => E2kText.TryNumber(value, out var n) && n >= 0 && (n > 0 || item is "Plate Offset, b"),
        };
    }

    /// <summary>Whether the file holds this row's value already.</summary>
    public static bool ConnectionHolds(ProgramModel model, string group, string item, string value, double lengthM) => group == "Combinations" ? value == "Yes" && ConnectionCombo(model, item)?.Number == 1 :
        ConnectionKnown(group, item, value) && ConnectionField(model, group, item) is { } field && ConnectionValue(group, item, value, lengthM) is var (text, number)
        && (field.Kind == Kind.Text ? field.Text == text : field.Kind == Kind.Double ? Math.Abs(field.Double - number) <= 1e-9 * Math.Abs(number) : field.Number == number);

    static readonly string[] ConnectionItems =
    [
        "Bolt Types", "Bolt Size", "Hole Types", "Weld Material", "Weld Thickness, [1/16]D", "Plate Material", "Plate Thickness, T", "Anchor Rod Heads and Nuts", "Anchor Rod Material [ASTM]",
        "Anchor Rod Size", "Pedestal Material", "Embedment Length, hef", "Width Increment, dN", "Height Increment, dB", "Min Width, Nmin", "Min Height, Bmin", "Max Width, Nmax", "Max Height, Bmax",
        "Offset, Leh", "Offset, Lev", "Offset, a", "Offset, b", "Bolts Clearance, c", "Number of Bolt Column, N", "Offset, G", "Length, Leh", "Length, Lev", "Bolt Spacing, S", "Length, a",
        "Pref. Number of Bolts, n", "Plate Offset, b", "Offset, Gt", "Coping Depth, dct", "Coping Depth, dcb", "Consider Eccentricity", "Bolt Column Gap, g",
    ];

    /// <summary>The preferences as the file holds them, in the Engine's form's words and inches, so that the form opens on the file's
    /// own values and not on the program's defaults (2026-12-23). A value with no word of the form's is left out.</summary>
    public static List<(string Group, string Item, string Value)> ConnectionRows(ProgramModel model, double lengthM)
    {
        var rows = new List<(string, string, string)>();
        foreach (var (group, item) in ConnectionBlocks.Keys.SelectMany(g => ConnectionItems.Select(i => (g, i))).Concat([("Schedule", "Default Mode"), ("Schedule", "Horizontal"), ("Schedule", "Partial"), ("", "Design Code")]))
        {
            if (ConnectionField(model, group, item) is not { } field) continue;
            string Of(double v) => E2kText.Number(double.Parse(v.ToString("G9", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture));
            var value = group.Length == 0 ? new[] { "AISC 360-10", "AISC 360-16", "AISC 360-22" }.FirstOrDefault(c => ConnectionHolds(model, group, item, c, lengthM))
                : group == "Schedule" ? item == "Default Mode" ? ConnectionModes.FirstOrDefault(m => m.Value == field.Text).Key : Of(field.Double * lengthM / 0.0254)
                : ConnectionPlace(group, item)!.Value.As switch
                {
                    ConnectionAs.Word => field.Text, ConnectionAs.YesNo => field.Number == 1 ? "Yes" : "No",
                    ConnectionAs.Pick => field.Number >= 0 && field.Number < ConnectionLists[item].Length ? ConnectionLists[item][field.Number] : null,
                    ConnectionAs.Length => Of(field.Double * lengthM / 0.0254), ConnectionAs.Weld => Of(Math.Abs(lengthM - 0.0254) < 1e-9 ? field.Double : field.Double * lengthM / 0.025), _ => Of(field.Double),
                };
            if (value is { Length: > 0 }) rows.Add((group, item, value));
        }
        return rows;
    }

    // The record's field of a row, or null when the file has no such record.
    static Value? ConnectionField(ProgramModel model, string group, string item)
    {
        var record = model.Section(10).Field("AutoDB")?.Field("Model");
        if (record is null || !Is(record, "AutoDeskModel", 13) || record.Items is not { Count: > 878 } f) return null;
        if (group.Length == 0) return record.Field("SteelCode");
        if (group == "Schedule") return f.FindIndex(v => v.Name == "DepthOption") is var option and >= 0 ? f[option + (item == "Default Mode" ? 0 : item == "Horizontal" ? 1 : 2)] : null;
        if (ConnectionPlace(group, item) is not { } place) return null;
        var name = f.FindIndex(v => v.Name == "ConnectionName" && v.Text == ConnectionBlocks[group]);
        if (name < 0 || name + place.At >= f.Count) return null;
        var kind = place.As switch { ConnectionAs.Word => Kind.Text, ConnectionAs.YesNo => Kind.Byte, ConnectionAs.Pick => Kind.Int32, _ => Kind.Double };
        return f[name + place.At] is { } field && field.Kind == kind ? field : null;
    }

    // What the field holds for a value of the form: a word or a number.
    static (string Text, double Number) ConnectionValue(string group, string item, string value, double lengthM)
    {
        E2kText.TryNumber(value, out var number);
        // 80 mm typed as 3.1496... in comes back as 80, and 90 mm kept as 3.543307087 in as 90 too (F16).
        double Length() => Math.Round(number * 0.0254 / lengthM, lengthM < 0.002 ? 6 : 9);
        if (group.Length == 0) return (value.Replace(' ', '_').Replace('-', '_'), 0);
        if (group == "Schedule") return item == "Default Mode" ? (ConnectionModes[value], 0) : ("", Length());
        return ConnectionPlace(group, item)!.Value.As switch
        {
            ConnectionAs.Word => (value, 0),
            ConnectionAs.YesNo => ("", value == "Yes" ? 1 : 0), ConnectionAs.Pick => ("", ConnectionPick(item, value)),
            ConnectionAs.Length => ("", Length()),
            ConnectionAs.Weld => ("", Math.Abs(lengthM - 0.0254) < 1e-9 ? number : Math.Round(number * 0.025 / lengthM, 9)),
            _ => ("", number),
        };
    }

    /// <summary>The rows of the form that the file holds away from the form's own defaults, as the Engine keeps them (lengths in
    /// inches): so a file saved with changed preferences opens with them in the form (2026-12-23).</summary>
    public static List<(string Group, string Item, string Value)> ConnectionPicked(ProgramModel model, double lengthM)
    {
        var rows = new List<(string, string, string)>();
        var inches = Math.Abs(lengthM - 0.0254) < 1e-9 || Math.Abs(lengthM - 0.3048) < 1e-9;
        void Row(string group, string item, string standard, string? metric = null)
        {
            if (ConnectionField(model, group, item) is not { } field) return;
            var place = group is "" or "Schedule" ? (ConnectionAs?)null : ConnectionPlace(group, item)!.Value.As;
            if (!E2kText.TryNumber(standard, out var usual)) usual = double.NaN;
            var value = group == "" ? (field.Text ?? "") is var c && c.StartsWith("AISC_360_", StringComparison.Ordinal) ? "AISC 360-" + c[9..] : ""
                : item == "Default Mode" ? ConnectionModes.FirstOrDefault(x => x.Value == field.Text).Key ?? ""
                : place switch
                {
                    ConnectionAs.Word => field.Text ?? "",
                    ConnectionAs.YesNo => field.Number == 1 ? "Yes" : "No",
                    ConnectionAs.Pick => ConnectionLists[item].ElementAtOrDefault((int)field.Number) ?? "",
                    ConnectionAs.Number => E2kText.Number(field.Double),
                    ConnectionAs.Weld => E2kText.Number(Math.Round(field.Double * lengthM / (inches ? 0.0254 : 0.025), 6)),
                    // A default is the form's inches, or 25 mm for each of them rounded to 0.1 (31.25 -> 31.3).
                    _ => Math.Abs(field.Double * lengthM - usual * (inches ? 0.0254 : 0.025)) < 6e-5 ? standard : E2kText.Number(Math.Round(field.Double * lengthM / 0.0254, 9)),
                };
            if (value.Length > 0 && value != standard && (inches || value != metric)) rows.Add((group, item, value));
        }
        Row("", "Design Code", "AISC 360-22");
        Row("Schedule", "Default Mode", "Auto"); Row("Schedule", "Horizontal", "10"); Row("Schedule", "Partial", "30");
        foreach (var group in ConnectionBlocks.Keys)
        {
            var (beam, footing) = (group.StartsWith("Beam-Beam|", StringComparison.Ordinal), group == "Column-Footing");
            Row(group, "Bolt Size", "7/8", "M32"); Row(group, "Weld Material", "E70XX"); Row(group, "Weld Thickness, [1/16]D", footing ? "6" : "4"); Row(group, "Plate Material", "A992Fy50");
            Row(group, "Plate Thickness, T", footing ? "1" : beam ? "0.375" : "0.5");
            if (footing)
            {
                foreach (var (item, usual, metric) in new[] { ("Min Width, Nmin", "10", ""), ("Min Height, Bmin", "10", ""), ("Anchor Rod Size", "1", "M25"), ("Embedment Length, hef", "20", ""), ("Anchor Rod Material [ASTM]", "F1554 Gr 36", ""),
                    ("Anchor Rod Heads and Nuts", "Square", ""), ("Pedestal Material", "4000Psi", ""), ("Width Increment, dN", "1", ""), ("Height Increment, dB", "1", ""), ("Max Width, Nmax", "100", ""), ("Max Height, Bmax", "100", ""),
                    ("Offset, Leh", "2.5", ""), ("Offset, Lev", "2.5", ""), ("Offset, a", "2", ""), ("Offset, b", "2", ""), ("Bolts Clearance, c", "1.5", "") }) Row(group, item, usual, metric);
                continue;
            }
            Row(group, "Bolt Types", "A325-N"); Row(group, "Hole Types", "STD"); Row(group, "Length, Leh", "1.5"); Row(group, "Length, Lev", "1.25"); Row(group, "Bolt Spacing, S", "3"); Row(group, "Pref. Number of Bolts, n", "4");
            Row(group, "Length, a", beam ? "2.5" : "2");
            if (ConnectionPlace(group, "Consider Eccentricity") is not null) Row(group, "Consider Eccentricity", "Yes");
            if (ConnectionPlace(group, "Number of Bolt Column, N") is not null) Row(group, "Number of Bolt Column, N", "1 column");
            if (beam) Row(group, "Plate Offset, b", "0"); else Row(group, "Bolt Column Gap, g", "3");
        }
        return rows;
    }

    /// <summary>The materials the connection design starts with, in a new model.</summary>
    internal static readonly (string Item, string Value)[] ConnectionDefaults = [("Plate Material", "A992Fy50"), ("Pedestal Material", "4000Psi")];

    /// <summary>The connection preferences of the file that still name their default material.</summary>
    internal static List<(string Group, string Item, string Value)> ConnectionDefaultMaterials(ProgramModel model) =>
        [.. from g in ConnectionBlocks.Keys from d in ConnectionDefaults where ConnectionPlace(g, d.Item) is not null && ConnectionField(model, g, d.Item)?.Text == d.Value select (g, d.Item, d.Value)];

    /// <summary>Sets one row of the connection preferences; lengths come in inches, as the Engine's form keeps them, and
    /// <paramref name="lengthM"/> is the model's length unit in metres.</summary>
    public void SetConnectionPreference(string group, string item, string value, double lengthM)
    {
        if (!ConnectionKnown(group, item, value)) throw Refused($"the steel connection preference {group} {item} {value}");
        if (group == "Combinations") { SetCombinationConnection(item, true); return; }
        var field = ConnectionField(Model, group, item) ?? throw NoTemplate($"the steel connection preferences ({group} {item})");
        var (text, number) = ConnectionValue(group, item, value, lengthM);
        var f = Model.Section(10).Field("AutoDB")!.Field("Model")!.Items!;
        if (field.Kind == Kind.Text) SetText(field, text);
        else if (field.Kind == Kind.Double) SetDouble(field, number);
        else field.Number = (long)number;
        // The plate's material is named with its GUID beside it.
        if (item == "Plate Material" && f[f.IndexOf(field) + 1] is { Name: "Guid" } guid) SetText(guid, MaterialGuid(value));
        // The form's OK also stores the lengths it shows in mm rounded to 0.1 (31.25 -> 31.3, 9.375 -> 9.4 at the items below
        // in U2). In a model in metres or inches the same would lose them, and no save shows it: left as they are. Only those
        // two defaults: a plate of 7.9375 mm set in the row before came out as 7.9 (2026-12-23).
        if (Math.Abs(lengthM - 0.001) < 1e-12)
            foreach (var k in RoundedOnOk)
                if (f[k].Kind == Kind.Double && f[k] != field && f[k].Double is 31.25 or 9.375) SetDouble(f[k], Math.Round(f[k].Double, 1, MidpointRounding.AwayFromZero));
        Changed();
    }

    // A combination's use by the connection design: 1 strength, 0 none, the sixth of its design kinds (W30e's CONN1).
    static Value? ConnectionCombo(ProgramModel model, string name) =>
        model.Section(LoadsSection).Items![ComboList].Items?.FirstOrDefault(c => c.Items![0].Text == name) is { Format: 10, Items.Count: > 21 } combo ? combo.Items[21] : null;

    /// <summary>Select Design Combinations of the steel connection design: takes a combination in or out (W30e, 2026-12-23).</summary>
    public void SetCombinationConnection(string name, bool design)
    {
        (ConnectionCombo(Model, name) ?? throw NoTemplate($"the combination {name}")).Number = design ? 1 : 0;
        Changed();
    }

    string MaterialGuid(string name) => Model.Section(2).Field("Materials")?.Items?.Find(m => m.Field("Name")?.Text == name)?.Field("Guid")?.Text
        ?? throw Refused($"the steel connection plate material {name}: the file has no material of that name");

    static readonly int[] RoundedOnOk = [457, 501, 544, 587, 709, 724, 751, 766, 793, 808, 835, 850];
}
