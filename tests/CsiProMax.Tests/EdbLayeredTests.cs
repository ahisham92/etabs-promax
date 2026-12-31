using CsiProMax.ProgramFiles;

/// <summary>Layered slab and wall properties written as ETABS 23.2 saved them (samples/defs-L, 2026-12-05): L10 a
/// layered slab, L11 the same with a layer at 90 degrees, L12 a layered wall, each made through ETABS's tables on a copy
/// of 00-base and saved; L00 is 00-base saved unchanged. Needs CPM_EDB_SAMPLES = the samples folder of edb-older-versions.</summary>
static class EdbLayeredTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb edits: a layer option no save has shown is refused by name", () =>
        {
            EdbEdits.Layer("L1", "4000Psi", 0, 200, "Shell", "2", 0, "Directional", "Nonlinear", "Nonlinear", "Nonlinear", out var ok);
            Check(ok is null, "the proven Shell layer: " + ok);
            EdbEdits.Layer("L1", "4000Psi", 0, 200, "Shell", "3", 0, "Directional", "Nonlinear", "Nonlinear", "Nonlinear", out var points);
            Check(points?.Contains("integration points") == true, "3 points: " + points);
            EdbEdits.Layer("L1", "4000Psi", 0, 200, "Shell", "2", 0, "Coupled", "Nonlinear", "Nonlinear", "Nonlinear", out var behaviour);
            Check(behaviour?.Contains("behaviour") == true, "coupled: " + behaviour);
            EdbEdits.Layer("L1", "4000Psi", 0, 200, "Shell", "2", 0, "Directional", "Linear", "Nonlinear", "Nonlinear", out var linear);
            Check(linear is null, "linear: " + linear);
            // ETABS's text leaves a linear layer's three words out (Z22 of NPZ, 2026-12-31).
            var plain = EdbEdits.LayerFromWords(["LAYERMATERIAL", "\"C40\"", "LAYERNAME", "\"L1\"", "LAYERTHICK", "100"], out var said);
            Check(said is null && plain is { S11: 1, S22: 1, S12: 1, ModelType: 1 } && !EdbEdits.LayerWords(plain).Contains("LAYERMATS11"), "a linear layer: " + said);
            EdbEdits.LayerFromWords(["LAYERMATERIAL", "\"4000Psi\"", "LAYERNAME", "\"L1\"", "LAYERTHICK", "200", "LAYERMODELINGTYPE", "\"Shell-Thick\"", "LAYERMATS11", "\"Nonlinear\"", "LAYERMATS22", "\"Nonlinear\"", "LAYERMATS12", "\"Nonlinear\""], out var model);
            Check(model?.Contains("modelling type") == true, "a thick layer: " + model);
        });
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "defs-L", "L10-slab-layered.EDB"))) yield break;
        var folder = Path.Combine(samples, "defs-L");
        foreach (var (file, name) in new[] { ("L10-slab-layered", "CPM-LAY1"), ("L11-slab-layered-angle", "CPM-LAY1"), ("L12-wall-layered", "CPM-LAYW") })
            yield return ($"edb save: layered property {name} into L00 is {file}'s record (and its .e2k lines)", () =>
            {
                var theirsPath = Path.Combine(folder, file + ".EDB");
                var theirs = EdbSave.Open(theirsPath);
                var lines = theirs.ShellSections.First(s => s.Name == name).Lines;
                // The reader gives ETABS's own .e2k lines for the property.
                var export = File.ReadAllLines(Path.Combine(folder, file + ".e2k")).Where(l => l.TrimStart().StartsWith($"SHELLPROP  \"{name}\"", StringComparison.Ordinal))
                    .Select(l => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(l).Skip(2))).ToList();
                var read = lines.Select(l => string.Join(" ", l)).ToList();
                Check(export.SequenceEqual(read), "read: " + string.Join(" / ", read) + " vs export " + string.Join(" / ", export));

                var basePath = Path.Combine(folder, "L00-baseline.EDB");
                var target = EdbSave.Open(basePath);
                target.ShellSections.Add(new CsiProMax.Model.ShellSection { Name = name, Lines = lines.Select(l => l.ToList()).ToList() });
                var output = Path.Combine(Path.GetTempPath(), $"cpm-layered-{file}.EDB");
                var r = EdbSave.Save(basePath, target, output);
                Check(r.Written, "refused: " + string.Join("; ", r.Refused));
                // The new record against ETABS's: every value but the GUID (the colour is the program's grey for a
                // definition with no row; ETABS's was Cyan from the row it was given).
                var ours = ProgramModel.Open(ProgramFile.Read(output));
                var them = ProgramModel.Open(ProgramFile.Read(theirsPath));
                var diff = ProgramFileDiff.Of(ours, them).Where(d => d.Path.StartsWith("/Shells/", StringComparison.Ordinal)).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}").ToList();
                Check(diff.Count == 1 && diff[0].EndsWith("/Color: 8421504 | 16776960", StringComparison.Ordinal), string.Join("; ", diff.Take(8)));

                // From the Engine's rows (as README-L10 sent them, in the model's units) the colour is the row's and the record is ETABS's.
                var rowsTarget = EdbSave.Open(basePath);
                var wall = name == "CPM-LAYW";
                rowsTarget.ShellSections.Add(new CsiProMax.Model.ShellSection { Name = name, Lines = [lines[0].ToList()] });
                rowsTarget.DefinitionTables = new(StringComparer.OrdinalIgnoreCase)
                {
                    [wall ? "Wall Property Definitions - Specified" : "Slab Property Definitions"] = [new() { ["Name"] = name, ["ModelType"] = "Layered", ["Material"] = "4000Psi", ["Thickness"] = "202", ["Color"] = "Cyan" }],
                    [wall ? "Wall Property Definitions - Layers" : "Slab Property Definitions - Layers"] =
                    [
                        new() { ["Name"] = name, ["LayerName"] = "Layer1", ["Distance"] = "0", ["Thickness"] = "200", ["ModelType"] = "Shell", ["NumIntPts"] = "2", ["Material"] = "4000Psi", ["MatAng"] = "0", ["Behavior"] = "Directional", ["S11"] = "Nonlinear", ["S22"] = "Nonlinear", ["S12"] = "Nonlinear" },
                        new() { ["Name"] = name, ["LayerName"] = "Layer2", ["Distance"] = "50", ["Thickness"] = "2", ["ModelType"] = "Membrane", ["NumIntPts"] = "1", ["Material"] = "A615Gr60", ["MatAng"] = file.StartsWith("L11") ? "90" : "0", ["Behavior"] = "Directional", ["S11"] = "Nonlinear", ["S22"] = "Inactive", ["S12"] = "Inactive" },
                    ],
                };
                var r2 = EdbSave.Save(basePath, rowsTarget, output);
                Check(r2.Written, "rows refused: " + string.Join("; ", r2.Refused));
                var diff2 = ProgramFileDiff.Of(ProgramModel.Open(ProgramFile.Read(output)), them).Where(d => d.Path.StartsWith("/Shells/", StringComparison.Ordinal)).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}").ToList();
                Check(diff2.Count == 0, "rows: " + string.Join("; ", diff2.Take(8)));
                File.Delete(output);
            });
    }
}
