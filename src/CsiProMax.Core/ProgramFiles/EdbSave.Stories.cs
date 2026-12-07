using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Story Data beyond a story's name and height (define_stories; 0.4.113 every-option test, bug 11, Ehab 2026-12-07). A
/// master story and a story similar to another are written into the story's record (EdbEdits.SetStoryMaster,
/// SetStorySimilar: the fields ETABS 23.2's own default model holds them in, 00-base). A splice story and a story's
/// colour are not: no save of the program's own sets either (the story saves S01-S05, R16, edits2 33, edits4 405 and
/// b12 add, insert, rename and delete stories and change heights; S01 shows only the colour ETABS gives a new story),
/// so each is named with its story, never dropped.
/// </summary>
public static partial class EdbSave
{
    /// <summary>Each story the file and the Engine both have (after renames, by the file's names) whose master flag or
    /// similar-to changed: the master flags first, so a story can be made similar to a new master.</summary>
    static void StoryOptionPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        var pairs = now.Stories.Select(st => (Now: st, Was: was.Stories.FirstOrDefault(w => w.Name == st.Name))).Where(p => p.Was is not null).ToList();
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
    }

    /// <summary>The Story Definitions rows (splice and colour, which the .e2k has no words for) that changed, named story
    /// by story with what changed; null for another table.</summary>
    static List<string>? StoryRowRefusals(string table, List<Dictionary<string, string>> was, List<Dictionary<string, string>> now)
    {
        if (!table.Equals(StoryGridOptions.StoryTable, StringComparison.OrdinalIgnoreCase)) return null;
        var said = new List<string>();
        foreach (var story in was.Concat(now).Select(r => r.GetValueOrDefault("Story") ?? "").Where(n => n.Length > 0).Distinct())
        {
            var (a, b) = (was.Find(r => r.GetValueOrDefault("Story") == story), now.Find(r => r.GetValueOrDefault("Story") == story));
            string V(Dictionary<string, string>? r, string k, string none) => r?.GetValueOrDefault(k) is { Length: > 0 } v ? v : none;
            var what = new List<string>();
            if (V(a, "IsSpliced", "No") != V(b, "IsSpliced", "No") || V(a, "SpliceHt", "0") != V(b, "SpliceHt", "0"))
                what.Add(V(b, "IsSpliced", "No") == "Yes" ? $"a splice story (splice height {V(b, "SpliceHt", "0")})" : "no longer a splice story");
            if (V(a, "Color", "") != V(b, "Color", "")) what.Add($"the colour {V(b, "Color", "(the program's own)")}");
            if (what.Count == 0) continue;
            said.Add($"story {story}: {string.Join(" and ", what)} is not written into the .EDB by the Engine yet: no save of the program's own sets a story's splice or colour (S01-S05, R16, edits2 33, edits4 405 and b12 add, rename and delete stories and change heights only)");
        }
        return said;
    }
}
