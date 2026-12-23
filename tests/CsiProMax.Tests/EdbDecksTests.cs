using CsiProMax.ProgramFiles;

/// <summary>Deck, waffle slab and spring saves of ETABS 23.2 (FINALSAVES FS07-FS21 on VD02-spandrel, 2026-12-16).</summary>
static class EdbDecksTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static ProgramModel Open(string path) => ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(path)));

    static string Dump(Value v) => v.Name is "Guid" ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(Dump))}]";
    const string Saves = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES";
    const string Base = "/mnt/project-files/pc-captures/tonight/verify/demcbl/VD02-spandrel.EDB";

    /// <summary>The writer's deck on VD02-spandrel must be ETABS's own record of the save, value for value but the GUID.</summary>
    static void SameDeck(string save, string name, EdbEdits.DeckOfType deck)
    {
        var m = Open(Base);
        new EdbEdits(m).AddDeckOfType(name, "Deck1", deck);
        var ours = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(2).Field("Shells")!.Items!;
        var theirs = Open(Path.Combine(Saves, save, save + ".EDB")).Section(2).Field("Shells")!.Items!;
        Check(ours.Count == theirs.Count, $"{ours.Count} shell properties, ETABS's {save} {theirs.Count}");
        for (var i = 0; i < ours.Count; i++) Check(Dump(ours[i]) == Dump(theirs[i]), $"shell property {i} differs from ETABS's {save}");
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb decks: the three deck types by the .e2k's DECKTYPE", () =>
        {
            Check(EdbEdits.DeckTypeCode("Filled") == 1 && EdbEdits.DeckTypeCode("Unfilled") == 2 && EdbEdits.DeckTypeCode("SolidSlab") == 3 && EdbEdits.DeckTypeCode("Solid Slab") == 3, "deck type codes");
            Check(EdbEdits.DeckTypeCode("Ribbed") == 0 && EdbEdits.DeckTypeCode(null) == 0, "a type that is not a deck's");
        });
        if (File.Exists(Base) && File.Exists(Path.Combine(Saves, "FS09", "FS09.EDB")))
        {
            yield return ("edb decks: a filled deck with a concrete sheet as ETABS 23.2 saved FS07", () =>
                SameDeck("FS07", "CPM-DK2", new("Filled", "4000Psi", "4000Psi", 90, 70, 160, 110, 310, 1.2, 0.00011012460517976592, 19, 140, 410)));
            yield return ("edb decks: an unfilled deck as ETABS 23.2 saved FS08", () =>
                SameDeck("FS08", "CPM-DK3", new("Unfilled", null, "A992Fy50", null, 65, 140, 95, 290, 0.9, 0.00011012460517976592, null, null, null)));
            yield return ("edb decks: a solid slab deck as ETABS 23.2 saved FS09", () =>
                SameDeck("FS09", "CPM-DK4", new("SolidSlab", "4000Psi", null, 130, null, null, null, null, null, null, 16, 110, 420)));
            yield return ("edb decks: the reader gives each deck its type and only its type's values (FS07-FS09)", () =>
            {
                string Line(string save, string name) => CsiProMax.E2k.E2kWriter.Write(EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(Path.Combine(Saves, save, save + ".EDB")))))
                    .Split('\n').Select(l => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(l.Trim()))).First(l => l.StartsWith($"SHELLPROP \"{name}\" PROPTYPE"));
                var filled = Line("FS07", "CPM-DK2");
                Check(filled.Contains("DECKTYPE \"Filled\" CONCMATERIAL \"4000Psi\" DECKMATERIAL \"4000Psi\" DECKSLABDEPTH 90") && filled.Contains("SHEARSTUDFU 410"), filled);
                var unfilled = Line("FS08", "CPM-DK3");
                Check(unfilled.Contains("DECKTYPE \"Unfilled\" DECKMATERIAL \"A992Fy50\" DECKRIBDEPTH 65") && !unfilled.Contains("CONCMATERIAL") && !unfilled.Contains("SHEARSTUD"), unfilled);
                var solid = Line("FS09", "CPM-DK4");
                Check(solid.Contains("DECKTYPE \"Solid Slab\" CONCMATERIAL \"4000Psi\" DECKSLABDEPTH 130 SHEARSTUDDIAM 16") && !solid.Contains("DECKMATERIAL") && !solid.Contains("DECKRIB"), solid);
            });
        }
    }
}
