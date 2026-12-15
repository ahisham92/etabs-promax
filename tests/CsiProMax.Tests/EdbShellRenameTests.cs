using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>A slab property renamed in the Engine (define_shell_type with "was"): the save reads it as the old one deleted
/// and a new one added, and the delete goes first, so the new one was copied from the property just deleted ("The model has
/// no slab or wall property CPM-ST1", every-option test 2026-12-15 on 00-base and the run copy). It is copied from one the
/// save keeps. Needs ETABS 23.2's 00-base (tonight's bases, or the samples' edits/00-base.EDB).</summary>
static class EdbShellRenameTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string? Base() => new[] { "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB", "/tmp/models/etabs-small-00-base.EDB",
        Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } s ? Path.Combine(s, "edits", "00-base.EDB") : "" }.FirstOrDefault(File.Exists);

    public static IEnumerable<(string, Action)> All()
    {
        if (Base() is not { } source) yield break;
        yield return ("edb save: a slab property renamed in the Engine is copied from one the save keeps (define_shell_type was, 00-base)", () =>
        {
            var m = EdbSave.Open(source);
            var concrete = m.Materials.First(x => x.IsConcrete).Name;
            var t = m.ShellSections.First(x => x.Get("PROPTYPE") == "Slab").Thickness ?? 200;
            PropertyDefs.SetShellType(m, "CPM-ST1", null, false, "Slab", "ShellThin", t, concrete, false);
            var (one, two) = (Temp(), Temp());
            try
            {
                var r1 = EdbSave.Save(source, m, one);
                Check(r1.Written && r1.Refused.Count == 0, "first save refused: " + string.Join(" | ", r1.Refused));
                var m2 = EdbSave.Open(one);
                PropertyDefs.SetShellType(m2, "CPM-ST2", "CPM-ST1", false, "Slab", "ShellThin", t, concrete, false);
                var r2 = EdbSave.Save(one, m2, two);
                Check(r2.Written && r2.Refused.Count == 0, "rename refused: " + string.Join(" | ", r2.Refused));
                var back = EdbSave.Open(two).ShellSections.Select(x => x.Name).ToList();
                Check(back.Contains("CPM-ST2") && !back.Contains("CPM-ST1"), "read back: " + string.Join(", ", back));
            }
            finally { File.Delete(one); File.Delete(two); }
        });
    }

    static string Temp() => Path.Combine(Path.GetTempPath(), "cpm-shell-rename-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
}
