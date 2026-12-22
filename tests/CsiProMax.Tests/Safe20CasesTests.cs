using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>Load cases, combinations and the mass source written into SAFE 20.1's own file, as the SAFE every-command
/// test on Ehab's RC-PN (safe20-RC-PN-asis.FDB, branch ehab/safe20-own-saves) asked of them (Ahmed 2026-12-17): a Modal -
/// Eigen case with other mode counts, a combination of combinations, and the file's one mass source changed. Each save
/// reads the whole file back. The file checks need CPM_SAFE20_OWN = the saves folder (not in the repository).</summary>
static class Safe20CasesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe20 cases: a mass source change and a modal case are SAFE 20.1 steps", () =>
        {
            Check(EdbSave.Safe20Derived("mass source MsSrc1: elements True, added mass True, 1 pattern(s), default"), "a mass source change is not a SAFE 20.1 step");
            Check(EdbSave.Safe20Writes("add modal eigen case CPM-MODM (12 to 3 modes)") && EdbSave.Safe20Writes("add envelope combination CPM-ENV"), "a modal case or an envelope is not a SAFE 20.1 step");
        });

        yield return ("safe20 cases: SAFE's own Load Pattern and Load Combination rows are the model's pattern and combination too", () =>
        {
            var m = new CsiProMax.Model.StructuralModel { Target = CsiProMax.Model.ProgramOptions.Safe };
            m.AddLoadPattern("Dead", "Dead", 1);
            CsiProMax.Model.DefineTables.Set(m, "SAFE | Load Pattern Definitions", "CPM-SF-LIVE", [new() { ["Is Auto Load"] = "No", ["Type"] = "Live", ["Self Weight Multiplier"] = "0" }]);
            Check(m.LoadPatterns.Find(p => p.Name == "CPM-SF-LIVE") is { Type: "Live", SelfWeight: 0 } && m.LoadCases.Exists(c => c.Name == "CPM-SF-LIVE"), "the pattern row made no pattern and case");
            CsiProMax.Model.DefineTables.Set(m, "SAFE | Load Combination Definitions", "CPM-SF-COMB",
                [new() { ["Type"] = "Linear Add", ["Load Name"] = "Dead", ["SF"] = "1.2" }, new() { ["Type"] = "Linear Add", ["Load Name"] = "CPM-SF-LIVE", ["SF"] = "1.6" }]);
            var combo = m.Combos.Find(c => c.Name == "CPM-SF-COMB");
            Check(combo is not null && string.Join(" | ", combo.Lines.Select(l => string.Join(" ", l))) == "TYPE \"Linear Add\" | LOADCASE \"Dead\" SF 1.2 | LOADCASE \"CPM-SF-LIVE\" SF 1.6",
                "the combination rows made " + string.Join(" | ", combo?.Lines.Select(l => string.Join(" ", l)) ?? []));
            // A changed row changes the pattern; SAFE's own automatic pattern (~LLRF) is SAFE's to make.
            CsiProMax.Model.DefineTables.Set(m, "SAFE | Load Pattern Definitions", "CPM-SF-LIVE", [new() { ["Type"] = "Other", ["Self Weight Multiplier"] = "0.5" }]);
            Check(m.LoadPatterns.Find(p => p.Name == "CPM-SF-LIVE") is { Type: "Other", SelfWeight: 0.5 }, "the changed row did not change the pattern");
            CsiProMax.Model.DefineTables.Set(m, "SAFE | Load Pattern Definitions", "~LLRF", [new() { ["Is Auto Load"] = "Yes", ["Type"] = "Live" }]);
            Check(!m.LoadPatterns.Exists(p => p.Name == "~LLRF"), "SAFE's automatic pattern was made by the Engine");
        });

        static void Rows(CsiProMax.Model.StructuralModel m)
        {
            var concrete = m.Materials.First(x => x.IsConcrete).Name;
            CsiProMax.Model.DefineTables.Set(m, "SAFE | Group Definitions", "CPM-SF-GRP", [new() { ["Color"] = "Red", ["Steel Design?"] = "No", ["Concrete Design?"] = "Yes", ["Composite Design?"] = "No" }]);
            CsiProMax.Model.DefineTables.Set(m, "SAFE | Reinforcing Bar Sizes", "CPM-SF-B22", [new() { ["Diameter"] = "0.022", ["Area"] = "0.00038" }]);
            CsiProMax.Model.DefineTables.Set(m, "SAFE | Slab Property Definitions", "CPM-SF-SLAB", [new() { ["Modeling Type"] = "Shell-Thin", ["Property Type"] = "Slab", ["Material"] = concrete, ["Slab Thickness"] = "0.23", ["m11 Modifier"] = "0.5", ["Mass Modifier"] = "1" }]);
        }

        yield return ("safe20 cases: SAFE's own group, bar size, slab and wall rows become the model's own for a save into the .FDB", () =>
        {
            var made = new CsiProMax.Model.StructuralModel { Target = CsiProMax.Model.ProgramOptions.Safe };
            CsiProMax.Model.ModelEdit.AddConcrete(made, "C30", 30000, 26000000, 25);
            Rows(made);
            Check(!CsiProMax.Model.DefineTables.RebarSizes(made).Exists(b => b.Name == "CPM-SF-B22"), "a row is the form's until the save");
            CsiProMax.Model.SafeTables.IntoModel(made);
            Check(made.DefinitionTables is null, "the rows taken are left with the form");
            Check(CsiProMax.Model.GroupDefs.Groups(made) is [{ Name: "CPM-SF-GRP", Color: "Red", Members.Count: 0 }] && made.Passthrough.SelectMany(p => p.Lines).Any(l => l.Trim() == "GROUP  \"CPM-SF-GRP\"  CONCRETEDESIGN" || l.Contains("CONCRETEDESIGN")), "the group row made no group");
            Check(CsiProMax.Model.DefineTables.RebarSizes(made).Exists(b => b.Name == "CPM-SF-B22"), "the bar row made no bar size");
            Check(made.ShellSections.Find(s => s.Name == "CPM-SF-SLAB") is { } slab && slab.Thickness == 0.23 && slab.Get("MODELINGTYPE") == "ShellThin" && slab.Number("M11MOD") == 0.5, "the slab row made no slab property");
            CsiProMax.Model.DefineTables.Set(made, "SAFE | Group Definitions", "CPM-SF-GRP", [new() { ["Concrete Design?"] = "No" }]);
            CsiProMax.Model.SafeTables.IntoModel(made);
            Check(!made.Passthrough.SelectMany(p => p.Lines).Any(l => l.Contains("CONCRETEDESIGN")), "the group's flag stayed");
            CsiProMax.Model.DefineTables.Set(made, "SAFE | Wall Property Definitions - Specified", "CPM-SF-WALL", [new() { ["Modeling Type"] = "Shell-Thin", ["Material"] = "C30", ["Wall Thickness"] = "0.3" }]);
            CsiProMax.Model.SafeTables.IntoModel(made);
            Check(made.ShellSections.Find(s => s.Name == "CPM-SF-WALL") is { } wall && wall.Get("PROPTYPE") == "Wall" && wall.Number("WALLTHICKNESS") == 0.3, "the wall row made no wall property");
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;

        static ProgramModel Back(ProgramModel model)
        {
            var bytes = model.Write();
            var file = ProgramFile.Read(bytes);
            var failed = RecordCoverage.Check(file, RecordLayouts.Shipped(file.Program)).Where(r => !r.Same).ToList();
            Check(failed.Count == 0, "the changed file does not read back whole: " + string.Join("; ", failed.Select(r => $"section {r.Section}: {r.Stopped}")));
            EdbModel.Read(file);
            return ProgramModel.Open(file);
        }

        yield return ("safe20 cases: the group, bar size and slab rows are saved into SAFE 20.1's own file and read back", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-safe-rows-" + Guid.NewGuid().ToString("N") + ".FDB");
            try
            {
                var m = EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(start)));
                Rows(m);
                var r = EdbSave.Save(start, m, work);
                Check(r.Written, "not written: " + string.Join("; ", r.Refused));
                var back = EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(work)));
                Check(CsiProMax.Model.GroupDefs.Groups(back).Exists(g => g.Name == "CPM-SF-GRP") && back.Passthrough.SelectMany(p => p.Lines).Any(l => l.Contains("CPM-SF-GRP") && l.Contains("CONCRETEDESIGN")), "the group is not in the file with its design flag");
                Check(CsiProMax.Model.DefineTables.RebarSizes(back).Exists(b => b.Name == "CPM-SF-B22"), "the bar size is not in the file");
                Check(back.ShellSections.Find(s => s.Name == "CPM-SF-SLAB") is { } slab && Math.Abs((slab.Thickness ?? 0) - 0.23) < 1e-9 && slab.Number("M11MOD") == 0.5, "the slab property is not in the file as set");
            }
            finally { File.Delete(work); }
        });

        yield return ("safe20 cases: a Modal - Eigen case of 12 to 3 modes is the file's own with its two mode counts changed", () =>
        {
            var model = ProgramModel.Open(start);
            new EdbEdits(model).AddModalEigenCase("CPM-MODM", 12, 3);
            var c = Back(model).Section(6).Items![3].Items!.Last();
            var modes = c.Items!.First(v => v.Class == "SolutionControl").Items!;
            Check(c.Items![0].Text == "CPM-MODM" && modes[0].Number == 12 && modes[1].Number == 3, $"the case reads {modes[0].Number} to {modes[1].Number} modes");
        });

        yield return ("safe20 cases: an envelope of the file's two combinations is SAFE 20.1's combination with loads of kind 1", () =>
        {
            var model = ProgramModel.Open(start);
            new EdbEdits(model).AddCombination("CPM-ENV", [("DCON1", true, 1), ("DCON2", true, 1)], envelope: true);
            var combos = Back(model).Section(6).Items![5].Items!;
            var combo = combos.Last();
            Check(combo.Class == "Combo" && combo.Format == 8 && combo.Items![4].Number == 1, $"the combination is {combo.Class}@{combo.Format} type {combo.Items![4].Number}");
            var loads = combo.Items![6].Items!;
            Check(loads.Count == 2, $"{loads.Count} loads");
            for (var i = 0; i < 2; i++)
            {
                var l = loads[i].Items!;
                Check(l[0].Number == 1 && l[1].Number == i + 1 && l[2].Number == -1 && l[3].Number == 1 && l[4].Number == -1 && l[8].Double == 1,
                    $"load {i}: {l[0].Number} {l[1].Number} {l[2].Number} {l[3].Number} {l[4].Number}, not SAFE's (1, place, -1, 1, -1)");
            }
        });

        yield return ("safe20 cases: the file's mass source is changed in place", () =>
        {
            var model = ProgramModel.Open(start);
            var edits = new EdbEdits(model);
            edits.SetMassSourceNamed("MsSrc1", true, false, [("Dead", 1)], true, true, false, false, 0, 0, true);
            var m = Back(model).Section(1).Items![5].Items!.Single();
            Check(m.Class == "S_MassSource" && m.Format == 4, $"the mass source is {m.Class}@{m.Format}");
            var f = m.Items!;
            Check(f[2].Number == 1 && f[3].Number == 0 && f[4].Number == 1 && f[5].Number == 1 && f[8].Number == 1 && f[9].Number == 1 && f[10].Number == 0 && f[11].Number == 1,
                "the mass source's switches are not the ones set");
            // SAFE 20.1 keeps its centroid ratios with the centroid not moved (0.05 and 0.05).
            Check(f[13].Double == 0.05 && f[14].Double == 0.05, $"the centroid ratios became {f[13].Double} {f[14].Double}");
        });
    }
}
