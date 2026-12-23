using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAFE 20.1's display colours (Options > Colors > Display, the Screen row): the form's row changed the Engine only and the save
/// into the .FDB wrote nothing (every-command test on Ehab's RC-PN, two silent drops). The 34 places are ETABS's own (its
/// tables-b b14 capture, <see cref="EdbModel.ColourRows(IReadOnlyList{byte[]}, IReadOnlyList{byte[]}, IReadOnlyList{byte[]})"/>); in RC-PN each of them holds
/// what SAFE's own .f2k export says for the Screen, colour by colour. No SAFE save changed one, so writing one is said to be not
/// proven (Ahmed 2026-12-23).
/// </summary>
public static partial class EdbSave
{
    internal const string DisplayColourTable = "Options - Colors - Display";

    static void Safe20ColourPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        Dictionary<string, string> Row(StructuralModel m) => Colours(m.DefinitionTables?.GetValueOrDefault(DisplayColourTable)?.FirstOrDefault()
            ?? m.DefinitionTables?.GetValueOrDefault(SafeTables.Prefix + DisplayColourTable)?.FirstOrDefault());
        var (a, b) = (Row(was), Row(now));
        foreach (var key in EdbModel.DisplayPlaces.Keys)
            if (a[key] != b[key]) { var value = b[key]; Do($"display colours: {key} {value}", e => e.SetDisplayColour(key, value)); }
    }

    /// <summary>Every item of the row, SAFE's default where it says nothing (a blank value goes back to it), as a number.</summary>
    static Dictionary<string, string> Colours(Dictionary<string, string>? row) => EdbModel.DisplayPlaces.Keys.ToDictionary(k => k, k =>
    {
        var text = row?.FirstOrDefault(kv => kv.Key.Equals(k, StringComparison.OrdinalIgnoreCase)).Value is { Length: > 0 } v ? v.Trim() : EdbModel.Safe20DisplayDefaults[k];
        var named = EdbModel.ColourNames.FirstOrDefault(c => c.Value.Equals(text, StringComparison.OrdinalIgnoreCase));
        return named.Value is not null ? E2kText.Number(named.Key) : E2kText.TryNumber(text, out var n) ? E2kText.Number(n) : text;
    });
}

public static partial class EdbModel
{
    /// <summary>Where each item of the display colours is in the Colors record's own block: ETABS's byte in the record as the
    /// file writes it less the 49 bytes before the block. A colour is four bytes, a transparency or the darkness eight.</summary>
    internal static readonly Dictionary<string, int> DisplayPlaces = new(StringComparer.Ordinal)
    {
        ["ColorColumns"] = 293, ["ColorBeams"] = 297, ["ColorBraces"] = 301, ["ColorLinks"] = 305, ["ColorSprings"] = 112, ["ColorTendons"] = 240,
        ["ColorSlabPanels"] = 421, ["ColorWalls"] = 309, ["ColorFloors"] = 313, ["ColorNullObjects"] = 317, ["ColorOpenings"] = 321, ["ColorColStripA"] = 248,
        ["ColorColStripB"] = 252, ["ColorMidStripA"] = 256, ["ColorMidStripB"] = 260, ["ColorStripEdge"] = 244, ["ColorOtherStripFill"] = 264, ["ColorSupportLines"] = 425,
        ["ColorDimLines"] = 272, ["ColorText"] = 148, ["ColorGridLines"] = 152, ["ColorBackground"] = 0, ["ColorUserMeshEdge"] = 453, ["ColorStlDesign"] = 325,
        ["ColorCompDesign"] = 333, ["ColorConcDesign"] = 329, ["ColorNoDesign"] = 337,
        ["TransColumns"] = 349, ["TransBeams"] = 357, ["TransBraces"] = 365, ["TransFloors"] = 389, ["TransWalls"] = 381, ["TransLinks"] = 373, ["Darkness"] = 168,
    };

    internal static bool IsShade(string key) => key == "Darkness" || key.StartsWith("Trans", StringComparison.Ordinal);

    /// <summary>SAFE's own values for a new model: the Screen row of its .f2k export (F2kSafeTables).</summary>
    internal static readonly Dictionary<string, string> Safe20DisplayDefaults = new(StringComparer.Ordinal)
    {
        ["ColorColumns"] = "10507331", ["ColorBeams"] = "10507331", ["ColorBraces"] = "10507331", ["ColorLinks"] = "10507331", ["ColorSprings"] = "Black", ["ColorTendons"] = "DarkCyan",
        ["ColorSlabPanels"] = "Green", ["ColorWalls"] = "Red", ["ColorFloors"] = "Gray4", ["ColorNullObjects"] = "Gray8Dark", ["ColorOpenings"] = "Black", ["ColorColStripA"] = "Red",
        ["ColorColStripB"] = "Blue", ["ColorMidStripA"] = "Yellow", ["ColorMidStripB"] = "Cyan", ["ColorStripEdge"] = "16744703", ["ColorOtherStripFill"] = "Green", ["ColorSupportLines"] = "16744703",
        ["ColorDimLines"] = "10461087", ["ColorText"] = "Black", ["ColorGridLines"] = "Gray6", ["ColorBackground"] = "White", ["ColorUserMeshEdge"] = "5065984", ["ColorStlDesign"] = "DarkCyan",
        ["ColorCompDesign"] = "Cyan", ["ColorConcDesign"] = "4227327", ["ColorNoDesign"] = "4227327",
        ["TransColumns"] = "0.5", ["TransBeams"] = "0.5", ["TransBraces"] = "0.5", ["TransFloors"] = "0.5", ["TransWalls"] = "0.4", ["TransLinks"] = "0.5", ["Darkness"] = "0.3",
    };

    sealed partial class Writer
    {
        /// <summary>The Screen's display colours that are not SAFE's defaults, as the form's row.</summary>
        public void PutDisplayColours(CsiProMax.Model.StructuralModel model)
        {
            if (!Safe20 || s1.Items?.FirstOrDefault(v => v.Class == "Colors") is not { Items: { Count: > 1 } c } || c[1].Bytes is not { Length: 457 } block) return;
            var row = new Dictionary<string, string>();
            foreach (var (key, at) in DisplayPlaces)
            {
                var value = IsShade(key) ? N(BitConverter.ToDouble(block, at)) : BitConverter.ToInt32(block, at) is var colour && ColourNames.TryGetValue(colour, out var name) ? name : N(BitConverter.ToInt32(block, at));
                if (value != Safe20DisplayDefaults[key]) row[key] = value;
            }
            if (row.Count > 0) (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[EdbSave.DisplayColourTable] = [row];
        }
    }
}

public sealed partial class EdbEdits
{
    /// <summary>One item of the Screen's display colours (EdbModel.DisplayPlaces), in SAFE 20.1's file.</summary>
    public void SetDisplayColour(string key, string value)
    {
        if (!IsSafe20) throw Refused("the display colours; only SAFE 20.1's record is written");
        var block = Model.Section(1).Items?.FirstOrDefault(v => v.Class == "Colors") is { Format: 5, Items: { Count: > 1 } c } && c[1].Bytes is { Length: 457 } b ? b : throw NoTemplate("the display colours");
        if (!E2k.E2kText.TryNumber(value, out var number)) throw Refused($"{key} {value}, which is no colour or number");
        if (EdbModel.IsShade(key) ? number is < 0 or > 1 : number is < 0 or > 0xFFFFFF) throw Refused($"{key} {value}");
        (EdbModel.IsShade(key) ? BitConverter.GetBytes(number) : BitConverter.GetBytes((int)number)).CopyTo(block, EdbModel.DisplayPlaces[key]);
        NotProven($"display colours {key}");
        Changed();
    }
}
