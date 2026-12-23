using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>A waffle slab property written into the .EDB as ETABS 23.2 saved FS21 of pc-captures/tonight FINALSAVES
/// (CPM-WF1 on VD02-spandrel, 2026-12-16). add_template kind=waffle_slab was refused for it on 00-base and the run copy
/// ("slab type Waffle; the proven ones are Slab, Drop and Ribbed", every-option test 2026-12-16).</summary>
static class EdbWaffleTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static ProgramModel Open(string path) => ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(path)));
    static string Dump(Value v) => v.Name is "Guid" ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(Dump))}]";

    const string Fs21 = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES/FS21/FS21.EDB";
    const string Base = "/mnt/project-files/pc-captures/tonight/verify/demcbl/VD02-spandrel.EDB";

    static string? Base00() => new[] { "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB", "/tmp/models/etabs-small-00-base.EDB" }.FirstOrDefault(File.Exists);

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb waffle: the save plan takes a waffle slab's ribs from the Engine's words, or refuses it", () =>
        {
            var m = new StructuralModel();
            m.Materials.Add(new Material { Name = "C30", Lines = [["TYPE", "\"Concrete\""]] });
            var sp = PropertyDefs.SetShellType(m, "CPM-WF1", null, false, "Waffle", "ShellThin", 100, "C30", false, new PropertyDefs.Ribs(500, 160, 120, 800, 1, 900));
            Check(EdbSave.WaffleRibsOf(sp) == new EdbEdits.WaffleRibs(500, 160, 120, 800, 900) && sp.Thickness == 100, "ribs of " + string.Join(" ", sp.Lines[0]));
            sp.Lines[0] = sp.Lines[0].Take(sp.Lines[0].IndexOf("SLABRIBSPACINGDIR2")).ToList();
            Check(EdbSave.WaffleRibsOf(sp) is null, "a waffle slab without its spacing along axis 2");
        });
        if (File.Exists(Base) && File.Exists(Fs21))
        {
            yield return ("edb waffle: CPM-WF1 into VD02-spandrel is FS21's record, value for value but the GUID", () =>
            {
                var m = Open(Base);
                new EdbEdits(m).AddWaffleSlabProperty("CPM-WF1", "SLAB200", "ShellThin", 100, new EdbEdits.WaffleRibs(500, 160, 120, 800, 900));
                var ours = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(2).Field("Shells")!.Items!;
                var theirs = Open(Fs21).Section(2).Field("Shells")!.Items!;
                Check(ours.Count == theirs.Count, $"{ours.Count} shell properties, FS21 {theirs.Count}");
                for (var i = 0; i < ours.Count; i++) Check(Dump(ours[i]) == Dump(theirs[i]), $"shell property {i} differs from FS21");
            });
            yield return ("edb waffle: FS21's CPM-WF1 reads as the Engine's waffle slab line", () =>
            {
                var sp = EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(Fs21))).ShellSections.First(x => x.Name == "CPM-WF1");
                Check(sp.Get("SLABTYPE") == "Waffle" && sp.Thickness == 100 && EdbSave.WaffleRibsOf(sp) == new EdbEdits.WaffleRibs(500, 160, 120, 800, 900), string.Join(" ", sp.Lines[0]));
                var m = new StructuralModel();
                m.Materials.Add(new Material { Name = sp.Material, Lines = [["TYPE", "\"Concrete\""]] });
                var engine = PropertyDefs.SetShellType(m, "CPM-WF1", null, false, "Waffle", "ShellThin", 100, sp.Material, false, new PropertyDefs.Ribs(500, 160, 120, 800, 1, 900));
                Check(string.Join(" ", engine.Lines[0]) == string.Join(" ", sp.Lines[0]), $"Engine: {string.Join(" ", engine.Lines[0])} | read: {string.Join(" ", sp.Lines[0])}");
            });
        }
        if (Base00() is { } source)
            yield return ("edb waffle: a waffle slab defined in the Engine is saved into 00-base and reads back", () =>
            {
                var m = EdbSave.Open(source);
                var concrete = m.Materials.First(x => x.IsConcrete).Name;
                PropertyDefs.SetShellType(m, "CPM-WF2", null, false, "Waffle", "ShellThin", 120, concrete, false, new PropertyDefs.Ribs(450, 150, 110, 750, 1, 850));
                var path = Path.Combine(Path.GetTempPath(), "cpm-waffle-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
                try
                {
                    var r = EdbSave.Save(source, m, path);
                    Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
                    var back = EdbSave.Open(path).ShellSections.First(x => x.Name == "CPM-WF2");
                    Check(back.Thickness == 120 && EdbSave.WaffleRibsOf(back) == new EdbEdits.WaffleRibs(450, 150, 110, 750, 850), string.Join(" ", back.Lines[0]));
                }
                finally { File.Delete(path); }
            });
    }
}
