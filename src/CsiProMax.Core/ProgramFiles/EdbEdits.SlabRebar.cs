using System.Globalization;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Draw > Draw Slab Rebar in SAFE 20.1's own file, learnt from Ehab's four saves of RC-PN (issue 784, 2026-12-20/21):
/// slab-rebar.FDB (SAFE's defaults: layer A, #5, A615Gr60, 24 in each side, vertical offset -2 in, 4 bars),
/// slab-rebar-b.FDB (layer B), slab-rebar-size.FDB (#6) and slab-rebar-spacing.FDB (Max. Bar Spacing, SAFE's 12 in).
/// Each object is one SlabRebar@3 record in the twelfth list of section 4 (empty, flag 0, in a model with none):
/// byte 1, its name, the story (counted from the top, as a joint's: RB1 below), 1, the point count 2, X, Y and Z of its two ends (Z the story's
/// elevation), the bar size (1-based in Define > Reinforcing Bar Sizes: #5 is 4, #6 is 5), the rebar material (1-based
/// in the material list: A615Gr60 is 2), 0 for Total Number Bars or 1 for Max. Bar Spacing, the number of bars, 12 and
/// 12 (the spacing SAFE kept in every save), the widths 24 and 24, the vertical offset -2, two bytes 0, two lists of ten
/// bytes 1, a GUID and the layer (A 1, B 2, Other 0).
/// His saves of 2026-12-22 told the rest apart: slab-rebar-widths.FDB (24 left, 36 right: the left width comes first) and
/// slab-rebar-spacing-2.FDB (at most 8 in apart: both spacing fields 8, and 6 bars, the two widths over the spacing, as
/// the 4 at 12 in). slab-rebar-spacing-3.FDB (2026-12-23, at most 7 in apart over 48 in) has 7 bars: a spacing that does not
/// divide the width is rounded up, field 12 keeps the 7 asked for and field 13 the 48/7 the bars really have. A layer other
/// than A or B stays refused by name. No save is in another unit than lb-in: there SAFE's 12 in is written in the file's
/// own unit, said to be not proven (Ahmed 2026-12-23: metric models are the normal case).
/// ETABS 23.2 writes the same record into its own .EDB (its own save RB1, 2026-12-23: slab rebar on Story2 of two stories, put
/// in through its tables). It told two more things: the story is counted from the top (Story2 is 1), and ETABS keeps the
/// vertical offset as typed (50 for 50 in its table; a bar drawn in it has -50, below the slab top, as SAFE's: 2026-12-30). Its layer came out as Other
/// (0). Its table refused A and B; ETABS opened both, by number and by spacing, and showed them as written (NPZ15, 2026-12-31).
/// </summary>
public sealed partial class EdbEdits
{
    const int SlabRebarList = 11;
    const string SlabRebarClass = "SlabRebar";
    const int SlabRebarFormat = 3;
    /// <summary>The spacing SAFE 20.1 kept in both spacing fields of every save (12 in, its default) that counts its bars.</summary>
    const double Safe20RebarSpacing = 12;

    /// <summary>Why a slab rebar object can't be written into SAFE 20.1's file as its saves show it, or null.</summary>
    public static string? Safe20SlabRebarRefusal(StructuralModel m, SlabDefs.SlabRebar b)
    {
        if (b.Layer is not ("A" or "B" or "Other")) return $"slab rebar {b.Name} on layer {b.Layer} (the programs' own saves show layers A and B, and Other)";
        if (b.TotalBars <= 0 && Safe20RebarBars(b) is null) return $"slab rebar {b.Name} at most {E2k.E2kText.Number(b.MaxSpacing)} apart over a width of {E2k.E2kText.Number(b.WidthLeft + b.WidthRight)}: no number of bars comes out of it";
        if (m.StoryIndex(b.Story) <= 0) return $"slab rebar {b.Name} on story {b.Story}";
        if (DefineTables.RebarSizes(m).FindIndex(x => x.Name == b.BarSize) < 0) return $"slab rebar {b.Name}'s bar size {b.BarSize}, which the file's Reinforcing Bar Sizes do not list";
        if (m.Materials.FindIndex(x => x.Name == b.Material) < 0) return $"slab rebar {b.Name}'s material {b.Material}";
        return null;
    }

    /// <summary>The bars SAFE 20.1 counts at a largest spacing: the two widths over it, rounded up (slab-rebar-spacing-3.FDB: 48 in at 7 in is 7), or null with no spacing or width.</summary>
    static int? Safe20RebarBars(SlabDefs.SlabRebar b)
    {
        var bars = b.MaxSpacing > 0 ? (b.WidthLeft + b.WidthRight) / b.MaxSpacing : 0;
        return bars is > 1e-9 and < 1e6 ? (int)Math.Ceiling(bars - 1e-6) : null;
    }

    /// <summary>Adds a slab rebar object, or changes the one of that name in place (its GUID kept).</summary>
    public void SetSafe20SlabRebar(StructuralModel m, SlabDefs.SlabRebar b)
    {
        if (!IsSafe20 && !IsSafe227 && !IsEtabsFile) throw Refused($"slab rebar {b.Name} in a file of a version no save shows it in");
        if (Safe20SlabRebarRefusal(m, b) is { } why) throw Refused(why);
        var lengthM = ModelUnits.LengthM(m.Units.Length) ?? 0.0254;
        var inches = Math.Abs(lengthM - 0.0254) < 1e-9;
        if ((!inches || IsSafe227) && !IsEtabsFile) NotProven($"slab rebar {b.Name} {(inches ? "in SAFE 22.7's file" : "in a file whose length unit is not the inch")}");
        if (b.Layer == "Other" && !IsEtabsFile) NotProven($"slab rebar {b.Name} on layer Other");
        // Counted from the top in ETABS's own save (RB1); SAFE's saves have one story, where both ways give the same number.
        if (Stories().Count > 2 && !IsEtabsFile) NotProven($"slab rebar {b.Name} in a file of more than one story");
        var list = Model.Section(ObjectsSection).Items![SlabRebarList];
        var items = list.Items ?? [];
        var record = items.FirstOrDefault(r => r.Class == SlabRebarClass && r.Items?[1].Text == b.Name);
        var level = m.StoryIndex(b.Story);
        var story = m.Stories.Count - level;
        var z = m.Elevation(level);
        var guid = record?.Field("Guid")?.Text ?? Guid.NewGuid().ToString("D");
        Value Name(string text) { var v = new Value { Kind = Kind.Text }; SetText(v, text); return v; }
        Value Doubles(params double[] d) => new() { Kind = Kind.List, Items = d.Select(Dbl).ToList() };
        Value Ones() => new() { Kind = Kind.List, Items = Enumerable.Range(0, 10).Select(_ => new Value { Kind = Kind.Byte, Number = 1 }).ToList() };
        var total = b.TotalBars > 0;
        // Bars given by number keep the default spacing asked for, 12 in, or 300 mm in a metric file (ETABS Ultimate's own ULT4, 2026-12-30), and beside it the spacing they have, the width over their number: the forms
        // show it as Calculated Bar Spacing (ULT4: 4 bars in 1200, 300; SAFE's 4 in 48 in, 12. A record with the 12 in there showed 304.8 for 7 bars, NPZ15 2026-12-31).
        var spacing = total ? (inches ? Safe20RebarSpacing : Math.Abs(lengthM - 0.3048) < 1e-9 ? 1 : 0.3 / lengthM) : b.MaxSpacing;
        var bars = total ? b.TotalBars : Safe20RebarBars(b)!.Value;
        var fresh = new Value
        {
            Kind = Kind.Record, Class = SlabRebarClass, Format = SlabRebarFormat,
            Items =
            [
                new Value { Kind = Kind.Byte, Number = 1 }, Name(b.Name), I32(story), I32(1), I32(2),
                Doubles(b.From[0], b.To[0]), Doubles(b.From[1], b.To[1]), Doubles(z, z),
                I32(DefineTables.RebarSizes(m).FindIndex(x => x.Name == b.BarSize) + 1), I32(m.Materials.FindIndex(x => x.Name == b.Material) + 1),
                I32(total ? 0 : 1), I32(bars),
                Dbl(spacing), Dbl((b.WidthLeft + b.WidthRight) / bars), Dbl(b.WidthLeft), Dbl(b.WidthRight), Dbl(b.VerticalOffset),
                Byte0(), Byte0(), Ones(), Ones(), Name(guid), I32(b.Layer switch { "A" => 1, "B" => 2, _ => 0 }),
            ],
        };
        if (record is not null) items[items.IndexOf(record)] = fresh;
        else items.Add(fresh);
        list.Items = items;
        Changed();
    }

    /// <summary>Deletes a slab rebar object by name.</summary>
    public void DeleteSafe20SlabRebar(string name)
    {
        var list = Model.Section(ObjectsSection).Items![SlabRebarList];
        var record = list.Items?.FirstOrDefault(r => r.Class == SlabRebarClass && r.Items?[1].Text == name) ?? throw Refused($"slab rebar {name}, which the file has not got");
        list.Items!.Remove(record);
        if (list.Items.Count == 0) list.Items = null;
        Changed();
    }

    /// <summary>The slab rebar objects of a SAFE 20.1 file, as the Engine keeps them (SlabDefs.SlabRebarKept rows).</summary>
    public static List<SlabDefs.SlabRebar> Safe20SlabRebars(ProgramModel file, StructuralModel m)
    {
        var found = new List<SlabDefs.SlabRebar>();
        if (file.Section(ObjectsSection).Items is not { Count: > SlabRebarList } lists) return found;
        var sizes = DefineTables.RebarSizes(m);
        foreach (var r in lists[SlabRebarList].Items ?? [])
        {
            if (r.Class != SlabRebarClass || r.Items is not { Count: 23 } f) continue;
            string At(List<string> names, double i) => i >= 1 && i <= names.Count ? names[(int)i - 1] : "";
            var story = m.Stories.Count - (int)f[2].Number;
            var x = f[5].Items!; var y = f[6].Items!;
            var total = f[10].Number == 0;
            found.Add(new SlabDefs.SlabRebar(f[1].Text ?? "", story > 0 && story < m.Stories.Count ? m.Stories[story].Name : "",
                [x[0].Double, y[0].Double], [x[^1].Double, y[^1].Double], f[14].Double, f[15].Double, f[16].Double, f[22].Number switch { 1 => "A", 2 => "B", _ => "Other" },
                At(sizes.Select(s => s.Name).ToList(), f[8].Number), At(m.Materials.Select(s => s.Name).ToList(), f[9].Number),
                total ? (int)f[11].Number : 0, total ? 0 : f[12].Double));
        }
        return found;
    }

    /// <summary>True for SAFE 20.1's own file (format 19.16).</summary>
    public static bool IsSafe20File(ProgramModel file) => SafeVersions.Is20(file.File.Program, file.Version);
}
