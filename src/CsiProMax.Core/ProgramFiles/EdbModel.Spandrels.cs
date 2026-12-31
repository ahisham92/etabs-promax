using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A multistory spandrel label read from an .edb (Define > Spandrel Labels, Multi-Story Spandrel): ETABS 23.2 saved
/// CPM-SP2 made multistory in E1 of 2026-12-14 as field 3 of its WallSpandrel@3 record, -1 (True) where every other label
/// of the program's saves (S1 of 00-base, SP1, R33, 165) has 0. The Engine keeps the switch as a Spandrel Label
/// Definitions row (StructureTools), so the file's labels get theirs on reading, as a label made multistory has it.
/// </summary>
public static partial class EdbModel
{
    internal sealed partial class Writer
    {
        /// <summary>The stories picked for slab design and the concrete shell design requests (DesignChoices).</summary>
        void PutDesignLists(StructuralModel model)
        {
            if (!program.StartsWith("ETABS", StringComparison.Ordinal)) return; // ETABS itself
            static string At(List<string> names, long n) => n >= 1 && n <= names.Count ? names[(int)n - 1] : "";
            var levels = s1.All("Story").Select(s => s.Field("Name")!.Text ?? "").ToList();
            var groupNames = Records(s7, 0).Select(g => g.Field("Name")?.Text ?? "").Select(g => g.Equals("All", StringComparison.OrdinalIgnoreCase) ? "All" : g).ToList();
            if (s8.All("SelectedStoryList").FirstOrDefault()?.Field("Stories")?.Items is { } picked)
                DesignChoices.Keep(model, "slab", DesignChoices.StoriesItem, string.Join(";", model.Stories.Select(s => s.Name).Where(picked.Select(p => At(levels, (p.Field("Story") ?? p.Items![0]).Number)).Contains)));
            if (s8.All("S_ConcreteShellPreferencesEurocode2").FirstOrDefault()?.Field("Requests")?.Items is { } requests)
                DesignChoices.Keep(model, "shell", DesignChoices.RequestsItem, DesignChoices.Said(requests.Select(r => (Of: r, Data: r.Field("Data")?.Items ?? [])).Select(r => new DesignChoices.ShellRequest(
                    r.Of.Field("Name")?.Text ?? "", r.Of.Field("Notes")?.Text ?? "",
                    [.. r.Data.SelectMany(d => d.Field("Groups")?.Items ?? []).Select(g => At(groupNames, g.Number)).Where(g => g.Length > 0)],
                    [.. r.Data.SelectMany(d => d.Field("Combos")?.Items ?? []).Select(c => At(combos.Select(c => c ?? "").ToList(), c.Field("Combo")!.Number)).Where(c => c.Length > 0)]))));
        }

        /// <summary>A MultiStory row for each spandrel label the file has multistory.</summary>
        void PutSpandrelRows(StructuralModel model)
        {
            foreach (var name in EdbEdits.MultistorySpandrels(s8))
                StructureExtras.Set(model, StructureExtras.SpandrelTable, name, new Dictionary<string, string> { ["MultiStory"] = "Yes" });
            PutWallOverwriteRows(model); // WallOverwrites.cs
            PutAcceptanceRows(model); // WallAcceptance.cs
            PutDesignLists(model);
        }
    }
}
