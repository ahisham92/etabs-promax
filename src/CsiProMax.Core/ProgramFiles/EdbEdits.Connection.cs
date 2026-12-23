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
/// 2026-12-23). So a place is never counted back from a name, and Number of Bolt Column, N is named, not written, until a
/// save shows where it is.
/// Bolt Types, Hole Types, the anchor rods' material and heads, the schedule's Default Mode and the Combinations are the
/// same in every file and have no name, so nothing shows where they are.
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
    enum ConnectionAs { Length, Weld, Number, Word, YesNo }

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
                "Anchor Rod Size" => (28, ConnectionAs.Word), "Pedestal Material" => (30, ConnectionAs.Word), "Embedment Length, hef" => (32, ConnectionAs.Length),
                "Width Increment, dN" => (34, ConnectionAs.Length), "Height Increment, dB" => (35, ConnectionAs.Length), "Min Width, Nmin" => (36, ConnectionAs.Length),
                "Min Height, Bmin" => (37, ConnectionAs.Length), "Max Width, Nmax" => (38, ConnectionAs.Length), "Max Height, Bmax" => (39, ConnectionAs.Length),
                "Offset, Leh" => (40, ConnectionAs.Length), "Offset, Lev" => (41, ConnectionAs.Length), "Offset, a" => (42, ConnectionAs.Length), "Offset, b" => (43, ConnectionAs.Length),
                "Bolts Clearance, c" => (44, ConnectionAs.Length), _ => null,
            };
        if (!beam && !column) return null;
        return item switch
        {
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
        if (group == "Schedule") return item is "Horizontal" or "Partial" && E2kText.TryNumber(value, out var d) && d >= 0;
        if (!ConnectionBlocks.ContainsKey(group) || ConnectionPlace(group, item) is not { } place) return false;
        return place.As switch
        {
            ConnectionAs.Word => value.Length > 0,
            ConnectionAs.YesNo => value is "Yes" or "No",
            _ => E2kText.TryNumber(value, out var n) && n >= 0 && (n > 0 || item is "Plate Offset, b"),
        };
    }

    /// <summary>Whether the file holds this row's value already.</summary>
    public static bool ConnectionHolds(ProgramModel model, string group, string item, string value, double lengthM) =>
        ConnectionKnown(group, item, value) && ConnectionField(model, group, item) is { } field && ConnectionValue(group, item, value, lengthM) is var (text, number)
        && (field.Kind == Kind.Text ? field.Text == text : field.Kind == Kind.Double ? Math.Abs(field.Double - number) <= 1e-9 * Math.Abs(number) : field.Number == number);

    // The record's field of a row, or null when the file has no such record.
    static Value? ConnectionField(ProgramModel model, string group, string item)
    {
        var record = model.Section(10).Field("AutoDB")?.Field("Model");
        if (record is null || !Is(record, "AutoDeskModel", 13) || record.Items is not { Count: > 878 } f) return null;
        if (group.Length == 0) return record.Field("SteelCode");
        if (group == "Schedule") return f.FindIndex(v => v.Name == "DepthOption") is var option and >= 0 ? f[option + (item == "Horizontal" ? 1 : 2)] : null;
        if (ConnectionPlace(group, item) is not { } place) return null;
        var name = f.FindIndex(v => v.Name == "ConnectionName" && v.Text == ConnectionBlocks[group]);
        if (name < 0 || name + place.At >= f.Count) return null;
        var kind = place.As switch { ConnectionAs.Word => Kind.Text, ConnectionAs.YesNo => Kind.Byte, _ => Kind.Double };
        return f[name + place.At] is { } field && field.Kind == kind ? field : null;
    }

    // What the field holds for a value of the form: a word or a number.
    static (string Text, double Number) ConnectionValue(string group, string item, string value, double lengthM)
    {
        E2kText.TryNumber(value, out var number);
        double Length() => Math.Round(number * 0.0254 / lengthM, 9); // 80 mm typed as 3.1496... in comes back as 80
        if (group.Length == 0) return (value.Replace(' ', '_').Replace('-', '_'), 0);
        if (group == "Schedule") return ("", Length());
        return ConnectionPlace(group, item)!.Value.As switch
        {
            ConnectionAs.Word => (value, 0),
            ConnectionAs.YesNo => ("", value == "Yes" ? 1 : 0),
            ConnectionAs.Length => ("", Length()),
            ConnectionAs.Weld => ("", Math.Abs(lengthM - 0.0254) < 1e-9 ? number : Math.Round(number * 0.025 / lengthM, 9)),
            _ => ("", number),
        };
    }

    /// <summary>Sets one row of the connection preferences; lengths come in inches, as the Engine's form keeps them, and
    /// <paramref name="lengthM"/> is the model's length unit in metres.</summary>
    public void SetConnectionPreference(string group, string item, string value, double lengthM)
    {
        if (!ConnectionKnown(group, item, value)) throw Refused($"the steel connection preference {group} {item} {value}");
        var field = ConnectionField(Model, group, item) ?? throw NoTemplate($"the steel connection preferences ({group} {item})");
        var (text, number) = ConnectionValue(group, item, value, lengthM);
        var f = Model.Section(10).Field("AutoDB")!.Field("Model")!.Items!;
        if (field.Kind == Kind.Text) SetText(field, text);
        else if (field.Kind == Kind.Double) SetDouble(field, number);
        else field.Number = (long)number;
        // The plate's material is named with its GUID beside it.
        if (item == "Plate Material" && f[f.IndexOf(field) + 1] is { Name: "Guid" } guid) SetText(guid, MaterialGuid(value));
        // The form's OK also stores the lengths it shows in mm rounded to 0.1 (31.25 -> 31.3, 9.375 -> 9.4 at the items below
        // in U2). In a model in metres or inches the same would lose them, and no save shows it: left as they are.
        if (Math.Abs(lengthM - 0.001) < 1e-12)
            foreach (var k in RoundedOnOk)
                if (f[k].Kind == Kind.Double && f[k] != field) SetDouble(f[k], Math.Round(f[k].Double, 1, MidpointRounding.AwayFromZero));
        Changed();
    }

    string MaterialGuid(string name) => Model.Section(2).Field("Materials")?.Items?.Find(m => m.Field("Name")?.Text == name)?.Field("Guid")?.Text
        ?? throw Refused($"the steel connection plate material {name}: the file has no material of that name");

    static readonly int[] RoundedOnOk = [457, 501, 544, 587, 709, 724, 751, 766, 793, 808, 835, 850];
}
