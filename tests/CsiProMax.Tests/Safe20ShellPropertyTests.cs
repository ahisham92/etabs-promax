using CsiProMax.ProgramFiles;

/// <summary>
/// A slab property SAFE 20.1's file has, changed in place (slab type, modelling type, one-way load distribution, material,
/// modifiers, made a wall), and a new deck, are steps written into SAFE 20.1's own file: its slab, wall and deck records
/// are of format 8 with the fields ETABS 23.2's are (its RC-PN's Slab1, Plank1, COL, SLAB, Wall1 and Deck1). The SAFE
/// every-option test refused define_shell_type kind=wall, one_way, rib_spacing_2 and extras and every define_deck case on
/// RC-PN (Ahmed 2026-12-17).
/// </summary>
static class Safe20ShellPropertyTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.1 .FDB: a slab property changed in place and a new deck are steps written into its own file", () =>
        {
            foreach (var step in new[] { "slab property SLAB slab type Drop", "slab property SLAB slab type Slab", "slab property SLAB modelling type ShellThin",
                "slab property SLAB one-way load distribution on", "slab property SLAB modifiers", "slab property SLAB material 4000Psi",
                "slab property SLAB made a wall (ShellThick, 11.811)", "wall property SLAB modifiers", "add deck property CPM-DK1",
                "shell property CPM-DECK: notes \"field test\"" })
                Check(EdbSave.Safe20Derived(step), step);
            foreach (var step in new[] { "slab property SLAB slab type Stiff", "slab property SLAB made a wall (Membrane, 1)", "add stiff deck property X", "area F17 at Story1: material overwrite 4000Psi" })
                Check(!EdbSave.Safe20Derived(step) && !EdbSave.Safe20Writes(step), "still refused: " + step);
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder || Path.Combine(folder, "slab-stiff.FDB") is not { } stiff || !File.Exists(stiff)) yield break;

        yield return ("SAFE 20.1 .FDB: a stiff slab made a plain slab, with or without a new thickness, gets its membrane and bending thickness back", () =>
        {
            foreach (var (type, thickness) in new[] { ("Slab", 8.0), ("Drop", 10.0) })
            {
                var output = Path.Combine(Path.GetTempPath(), $"cpm-safe20-stiff-{Guid.NewGuid():N}.FDB");
                try
                {
                    var m = EdbSave.Open(stiff);
                    foreach (var line in m.ShellSections.First(s => s.Name == "Slab2").Lines)
                        for (var i = 0; i + 1 < line.Count; i += 2)
                            line[i + 1] = line[i] switch { "SLABTYPE" => $"\"{type}\"", "SLABTHICKNESS" => CsiProMax.E2k.E2kText.Number(thickness), _ => line[i + 1] };
                    var r = EdbSave.Save(stiff, m, output);
                    Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                    var file = ProgramModel.Open(output);
                    var slab = Enumerable.Range(1, file.SectionCount).Select(file.Section).First(s => s.Field("Shells") is not null).Field("Shells")!.Items!.First(s => s.Field("Name")!.Text == "Slab2");
                    foreach (var field in new[] { "MembraneThickness", "BendingThickness", "SlabThickness" })
                        Check(slab.Field(field)!.Double == thickness, $"{type}: {field} is {slab.Field(field)!.Double}, not {thickness}");
                }
                finally { File.Delete(output); }
            }
        });
    }
}
