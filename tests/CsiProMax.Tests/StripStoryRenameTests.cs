using CsiProMax.Model;

/// <summary>
/// A story's rename reaches the design strips that name it (STRIP "CSA5" STORY "Story1" ...): on SAFE 20.1's RC-PN the
/// strips kept the old name, and the save's read back refused define_stories (every-option test, Ehab 2026-12-14).
/// </summary>
static class StripStoryRenameTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Story(string line) { var t = CsiProMax.E2k.E2kText.Tokenize(line); return CsiProMax.E2k.E2kText.Unquote(t[t.IndexOf("STORY") + 1]); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("A renamed story's design strips name it by its new name, in the text kept and the lines not parsed", () =>
        {
            var m = new StructuralModel();
            m.Passthrough.Add(new RawSection
            {
                Heading = SlabDefs.StripGeometry,
                Lines = ["  STRIP \"CSA5\" STORY \"Story1\" NUMSEGS 1 POINT \"85\" WALEFT 144 WARIGHT 144 AUTOWIDEN \"No\"", "  STRIP \"CSA5\" STORY \"Story1\" POINT \"86\" WBLEFT 144 WBRIGHT 144", "  STRIP \"CSA9\" STORY \"Story2\" POINT \"95\" WBLEFT 1 WBRIGHT 1"],
            });
            m.UnparsedLines[SlabDefs.StripGeometry] = ["  STRIP \"CSB1\" STORY \"Story1\" POINT \"3\" WBLEFT 1 WBRIGHT 1"];
            EtabsObjects.StoriesChanged(m, new Dictionary<string, string> { ["Story1"] = "CPM-L1" }, new HashSet<string>());
            var kept = m.Passthrough[0].Lines;
            Check(Story(kept[0]) == "CPM-L1" && Story(kept[1]) == "CPM-L1" && CsiProMax.E2k.E2kText.Tokenize(kept[0]).Contains("\"85\""), "the strip on the renamed story: " + string.Join(" | ", kept));
            Check(Story(kept[2]) == "Story2", "a strip on another story keeps its story");
            Check(Story(m.UnparsedLines[SlabDefs.StripGeometry][0]) == "CPM-L1", "the lines not parsed follow the rename too");
        });
    }
}
