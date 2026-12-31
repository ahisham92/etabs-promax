using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Story Data beyond a story's name and height (define_stories; 0.4.113 every-option test, bug 11, Ehab 2026-12-07). A
/// master story and a story similar to another are written into the story's record (EdbEdits.SetStoryMaster,
/// SetStorySimilar: the fields ETABS 23.2's own default model holds them in, 00-base). A story's colour is written into
/// the bytes S01 shows (SetStoryColour). A splice story and its height go where ETABS 23.2 saved Story1's in E1 of
/// 2026-12-14 (SetStorySplice), and read back on the story's line as E1.e2k has them.
/// </summary>
public static partial class EdbSave
{
    /// <summary>Each story the file and the Engine both have (after renames, by the file's names) whose master flag or
    /// similar-to changed: the master flags first, so a story can be made similar to a new master.</summary>
    static void StoryOptionPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        // A story's colour from its Story Definitions row (EdbEdits.SetStoryColour).
        foreach (var row in now.DefinitionTables?.GetValueOrDefault(StoryGridOptions.StoryTable) ?? [])
            if (row.GetValueOrDefault("Story") is { Length: > 0 } story && EdbEdits.ColourNumber(row.GetValueOrDefault("Color")) is { } colour && now.Stories.Any(w => w.Name == story))
                Do($"story {story}: colour {row["Color"]}", e => e.SetStoryColour(story, colour));
        // A story added in the same save is neither yet (U7 of 2026-12-31: Story5 put on tower T2, a master story).
        var pairs = now.Stories.Select(st => (Now: st, Was: was.Stories.FirstOrDefault(w => w.Name == st.Name) ?? new Story { Name = st.Name })).ToList();
        foreach (var (st, ws) in pairs)
            if (StoryGridOptions.IsMaster(ws!) != StoryGridOptions.IsMaster(st))
            {
                var (name, master) = (st.Name, StoryGridOptions.IsMaster(st));
                Do($"story {name}: {(master ? "a master story" : "not a master story")}", e => e.SetStoryMaster(name, master));
            }
        foreach (var (st, ws) in pairs)
            if (StoryGridOptions.SimilarTo(ws!) != StoryGridOptions.SimilarTo(st))
            {
                var (name, similar) = (st.Name, StoryGridOptions.SimilarTo(st));
                Do($"story {name}: similar to {similar ?? "None"}", e => e.SetStorySimilar(name, similar));
            }
        // A splice story and its height (EdbEdits.SetStorySplice, as ETABS saved E1 of 2026-12-14).
        foreach (var (st, ws) in pairs)
        {
            var (a, b) = (StoryGridOptions.Splice(was, ws!.Name), StoryGridOptions.Splice(now, st.Name));
            if (a.Splice == b.Splice && (!b.Splice || a.Height == b.Height)) continue;
            var (name, splice, height) = (st.Name, b.Splice, b.Height);
            Do(splice ? $"story {name}: a splice story, splice height {CsiProMax.E2k.E2kText.Number(height)}" : $"story {name}: not a splice story", e => e.SetStorySplice(name, splice, height));
        }
    }

    /// <summary>Each story's splice put on its line in ETABS's words (SPLICE "Yes" SPLICEHEIGHT h), as the .EDB reads back,
    /// whether the Engine keeps it in a Story Definitions row or the line had it.</summary>
    static void SpliceWords(StructuralModel m)
    {
        foreach (var s in m.AboveBase) StoryGridOptions.SpliceToLine(m, s);
    }

    /// <summary>The Story Definitions rows whose colour changed to one the file cannot hold, named story by story; null
    /// for another table. A splice is written (StoryOptionPlan).</summary>
    static List<string>? StoryRowRefusals(string table, List<Dictionary<string, string>> was, List<Dictionary<string, string>> now)
    {
        if (!table.Equals(StoryGridOptions.StoryTable, StringComparison.OrdinalIgnoreCase)) return null;
        var said = new List<string>();
        foreach (var story in was.Concat(now).Select(r => r.GetValueOrDefault("Story") ?? "").Where(n => n.Length > 0).Distinct())
        {
            var (a, b) = (was.Find(r => r.GetValueOrDefault("Story") == story), now.Find(r => r.GetValueOrDefault("Story") == story));
            string V(Dictionary<string, string>? r, string k, string none) => r?.GetValueOrDefault(k) is { Length: > 0 } v ? v : none;
            var what = new List<string>();
            // A splice story is written by StoryOptionPlan (SetStorySplice) and read back on the story's line.
            if (V(a, "Color", "") != V(b, "Color", "") && EdbEdits.ColourNumber(V(b, "Color", "")) is null) what.Add($"the colour {V(b, "Color", "(the program's own)")}");
            if (what.Count == 0) continue;
            said.Add($"story {story}: {string.Join(" and ", what)} is not written into the .EDB by the Engine yet: a colour must be a name the program's colour tables use, #rrggbb or a number");
        }
        return said;
    }
}
