using System.Globalization;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// A pier's and a spandrel's design overwrites in an .EDB (Design > Shear Wall Design > View/Revise Overwrites), read into the
// form's rows and written back from them (Ahmed 2026-12-23, changes to the overwrites a model already has).
//
// Learned from ETABS 23.2's own saves OW03, OW10 and OW17 (pier) and OW04, OW11 and OW18 (spandrel) of 2026-12-23, each item with
// a value of its own, and J05 of 2026-12-05. A user's number has its sign turned (LLRF -0.74797), Yes is -2 and No -1; what is left
// to the program is 0 or positive. The tables of every code ETABS lists show the same values, so one place serves them all.
public static partial class EdbModel
{
    static readonly DesignOverwrite[] PierItems = [new("DoDesign", 15, OverwriteType.YesNo), new("LLRF", 16), new("Seismic", 18, OverwriteType.YesNo), new("CheckCompBlock", 86, OverwriteType.YesNo)];

    static readonly DesignOverwrite[] SpandrelItems =
        new[] { "DoDesign", "LLRF", "Seismic", "Length", "ThkLeft", "DepthLeft", "CovBotLeft", "CovTopLeft", "SlabWidthLeft", "SlabDepthLeft", "ThkRight", "DepthRight", "CovBotRight", "CovTopRight", "SlabWidthRight", "SlabDepthRight", "ConsiderVc", "IgnorePu" }
            .Select(k => new DesignOverwrite(k, -1, k is "DoDesign" or "Seismic" or "ConsiderVc" or "IgnorePu" ? OverwriteType.YesNo : OverwriteType.Number) { Field = k }).ToArray();

    internal static DesignOverwrite[] WallOverwritesOf(bool pier) => pier ? PierItems : SpandrelItems;

    /// <summary>The pier or spandrel overwrite table of a wall design code, as ETABS names it.</summary>
    internal static string? WallOverwriteTable(bool pier, string code) =>
        ProgramForms.OverwriteTables(ProgramOptions.Etabs, "shear_wall", code).Find(t => t.StartsWith(pier ? EdbEdits.PierOverwriteTable : EdbEdits.SpandrelOverwriteTable, StringComparison.OrdinalIgnoreCase));

    internal static bool WallItemIn(string table, string key) => ProgramForms.WallOverwriteCatalog().TryGetValue(table, out var fields) && fields.Any(f => f.Key == key);

    /// <summary>The user's own overwrites of a pier or spandrel record, under the table's names.</summary>
    static Dictionary<string, string> WallOverwriteValues(bool pier, string table, Value record)
    {
        var row = new Dictionary<string, string>();
        foreach (var item in WallOverwritesOf(pier))
        {
            if (!WallItemIn(table, item.Key) || item.Of(record) is not { } v) continue;
            if (item.Type == OverwriteType.YesNo) { if (v is { Kind: Kind.Int32, Number: -2 or -1 } && !(item.Key == "CheckCompBlock" && v.Number == -1)) row[item.Key] = v.Number == -2 ? "Yes" : "No"; }
            else if (v is { Kind: Kind.Double, Double: < 0 }) row[item.Key] = (-v.Double).ToString("G15", CultureInfo.InvariantCulture);
        }
        // Every pier of a file whose table was never applied has Design at Yes too (J05-resave, 137 of 137), where ETABS's own
        // table says Program Determined: alone it is no user's overwrite.
        if (pier && row.Count == 1 && row.GetValueOrDefault("DoDesign") == "Yes") row.Clear();
        return row;
    }

    /// <summary>The pier and spandrel overwrite rows alone, for the check of what was written.</summary>
    internal static void PutWallOverwriteRows(ProgramFile file, StructuralModel model)
    {
        var writer = MakeWriter(file);
        writer.Write(); // the story names
        writer.PutWallOverwriteRows(model);
    }

    internal sealed partial class Writer
    {
        /// <summary>The pier and spandrel overwrite rows of the wall code the file has, one for each label at a story with a user's value.</summary>
        internal void PutWallOverwriteRows(StructuralModel model)
        {
            if (program.Trim() != "ETABS" || s8.Items is not { Count: > 12 } design) return;
            var code = design.FirstOrDefault(v => v.Kind == Kind.Record && v.Class == "WallPreferences")?.Field("Code")?.Text ?? "";
            foreach (var pier in new[] { true, false })
            {
                if (WallOverwriteTable(pier, code) is not { } table) continue;
                var labels = design[pier ? EdbEdits.PierList : EdbEdits.SpandrelList].Items ?? [];
                var rows = new List<Dictionary<string, string>>();
                foreach (var w in pier ? EdbEdits.PierOverwrites(s8) : EdbEdits.SpandrelOverwrites(s8))
                {
                    var at = (int)(w.Field(pier ? "PierNumber" : "SpandrelNumber")?.Number ?? 0);
                    var on = w.Field("StoryNumber")?.Number ?? 0;
                    if (at < 1 || at > labels.Count || on < 1 || on > stories.Count || WallOverwriteValues(pier, table, w) is not { Count: > 0 } values) continue;
                    rows.Add(new Dictionary<string, string> { [pier ? "Pier" : "Spandrel"] = labels[at - 1].Field("Name")!.Text, ["Story"] = Story(on) }.Concat(values).ToDictionary());
                }
                if (rows.Count > 0) (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = rows;
            }
        }
    }
}
