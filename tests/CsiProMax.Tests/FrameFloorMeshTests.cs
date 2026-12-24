using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.F2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Assign > Frame > Frame Floor Meshing Option, a beam or column in or out of the floors' mesh (Ahmed 2026-12-24: "find a way for it"). ETABS 23.2's
/// own .e2k of its steel examples says FLOORMESH "Yes" of their frames; the .EDB saved with each shows where the file holds it.
/// Needs those captures (pc-captures' PREFS2), and CPM_SAFE_OPTIONS = a real .FDB for SAFE's.
/// </summary>
static class FrameFloorMeshTests
{
    const string Examples = "/mnt/project-files/pc-captures/tonight/sapsaves26/results/PREFS2";
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("frame floor mesh: the option's words in every program's text, and the row the forms show", Words);
        if (Directory.Exists(Examples))
        {
            yield return ("frame floor mesh: the .EDB says of every frame what ETABS's own .e2k of it says", TheFilesOwn);
            yield return ("frame floor mesh: left out, back to the program and included again gives ETABS's own record", () => ThereAndBack(Path.Combine(Examples, "OW00", "OW00.EDB"), "etabs"));
        }
        if (Environment.GetEnvironmentVariable("CPM_SAFE_OPTIONS") is { Length: > 0 } safe && File.Exists(safe))
            yield return ("frame floor mesh: a beam and a column of a real SAFE file, each option saved into it and read back", () => ThereAndBack(safe, "safe"));
    }

    static void Words()
    {
        var a = new LineAssign { Label = "B1", Story = "S" };
        void Set(params string[] option) => AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [AssignTables.FrameInMesh] = [.. option.Select(o => new Dictionary<string, string> { ["MeshOption"] = o })] });
        foreach (var (option, word) in new[] { (AssignTables.InMesh, "Yes"), (AssignTables.NotInMesh, "No"), ("Do Not Include in Mesh", "No"), ("Program Determined", null) })
        {
            Set(option);
            Check(PropertyDefs.Value(a.Extra, "FLOORMESH") == word && a.Tables is null, $"{option}: {PropertyDefs.Value(a.Extra, "FLOORMESH")}");
        }
        Set(AssignTables.NotInMesh);
        Check(AssignTables.Shown(a)[AssignTables.FrameInMesh] is [var row] && row["MeshOption"] == "Exclude from Mesh", "the form's row");
        Set();
        Check(a.Extra.Count == 0 && AssignTables.Shown(a).Count == 0, "the option is still there");
        try { Set("Perhaps"); } catch (ArgumentException ex) when (ex.Message.Contains("Exclude from Mesh", StringComparison.Ordinal)) { return; }
        throw new Exception("a word that is no option is taken");
    }

    static Dictionary<string, string> Said(StructuralModel m) => m.LineAssigns.Where(a => PropertyDefs.Value(a.Extra, "FLOORMESH") is not null)
        .ToDictionary(a => a.Label + "@" + a.Story, a => PropertyDefs.Value(a.Extra, "FLOORMESH")!, StringComparer.Ordinal);

    static void TheFilesOwn()
    {
        int files = 0, frames = 0;
        foreach (var edb in Directory.GetFiles(Examples, "OW*.EDB", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (!File.Exists(Path.ChangeExtension(edb, ".e2k"))) continue;
            var (ours, theirs) = (Said(EdbSave.Open(edb)), Said(E2kReader.Read(File.ReadAllText(Path.ChangeExtension(edb, ".e2k")))));
            Check(ours.Count == theirs.Count && ours.All(o => theirs.GetValueOrDefault(o.Key) == o.Value), $"{Path.GetFileName(edb)}: ours {string.Join(" ", ours)}, ETABS's {string.Join(" ", theirs)}");
            files++;
            frames += theirs.Count;
        }
        Check(files > 0 && frames > 0, $"{files} files, {frames} frames");
    }

    static void ThereAndBack(string source, string program)
    {
        var folder = Directory.CreateTempSubdirectory("cpm-floormesh-").FullName;
        try
        {
            var work = Path.Combine(folder, Path.GetFileName(source));
            File.Copy(source, work);
            OfflineEtabs Open() => new((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself")).Model);
            // The bytes of every frame's record, by its name: only the frames given the option may change, in the option's two bytes.
            Dictionary<string, string[]> Records() => ProgramModel.Open(ProgramFile.Read(work)).Section(4).All("Frame")
                .ToDictionary(f => f.Field("Name")!.Text, f => f.Items!.Select(v => v.Items is null ? v.Kind == RecordLayouts.Kind.Byte ? v.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) : Convert.ToHexString(v.Bytes) : "").ToArray());
            var link = Open();
            var first = Records();
            var was = Said(link.Model);
            var some = new[] { LineKind.Beam, LineKind.Column, LineKind.Brace }.Select(k => link.Model.LineAssigns.FirstOrDefault(a => a.Section is { Length: > 0 } && link.Model.Line(a.Label)?.Kind == k)).Where(a => a is not null)
                .Select(a => a!.Label + "@" + a.Story).ToList();
            Check(some.Count > 0, "no frames");
            var names = JsonSerializer.Serialize(some);
            void Set(string option)
            {
                HandModel.Tools["assign_frame_data"].Invoke(JsonDocument.Parse($$"""{"objects":{{names}},"tables":{"{{AssignTables.FrameInMesh}}":[{"MeshOption":"{{option}}"}]} }""").RootElement, link);
                var said = link.SaveIntoOpenedFile() ?? "";
                Check(said.StartsWith("Saved", StringComparison.Ordinal), $"{option}: {said}");
                Check(said.Contains("not proven", StringComparison.OrdinalIgnoreCase) == (program == "safe" || option != AssignTables.InMesh), $"{option}: {said}");
                link = Open();
                var want = new Dictionary<string, string>(was);
                foreach (var s in some) if (AssignTables.InFloorMesh(option) is { } include) want[s] = include ? "Yes" : "No"; else want.Remove(s);
                var got = Said(link.Model);
                Check(got.Count == want.Count && got.All(g => want.GetValueOrDefault(g.Key) == g.Value), $"{option}: {string.Join(" ", got)}");
                var back = program == "safe" ? F2kReader.Read(F2kWriter.Write(link.Model).Text).Model : E2kReader.Read(E2kWriter.Write(link.Model));
                Check(Said(back).Count(x => x.Value == "No") == want.Values.Count(v => v == "No"), $"{option}: not in the text file");
                if (program != "safe") Check(Said(back).Count == want.Count, $"{option}: not in the .e2k");
            }
            Set(AssignTables.NotInMesh);
            var changed = Records().Where(r => !r.Value.SequenceEqual(first[r.Key])).ToList();
            Check(changed.Count == some.Count && changed.All(r => r.Value.Zip(first[r.Key]).Count(p => p.First != p.Second) is 1 or 2), $"{changed.Count} records changed: " + string.Join("; ", changed.Select(r => r.Key + " " + string.Join(",", r.Value.Select((v, i) => (v, i)).Where(x => x.v != first[r.Key][x.i]).Select(x => x.i)))));
            Set("Program Determined");
            if (program == "safe") Check(Records().All(r => r.Value.SequenceEqual(first[r.Key])), "a frame is not as it was");
            Set(AssignTables.InMesh);
            if (program != "safe") Check(Records().All(r => r.Value.SequenceEqual(first[r.Key])), "a frame is not ETABS's own again");
        }
        finally { Directory.Delete(folder, true); }
    }
}
