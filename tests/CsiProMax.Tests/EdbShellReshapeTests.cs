using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>Slabs, decks, walls and diaphragms the model has, changed to another type (2026-12-23), against ETABS 23.2's own
/// saves of the same definitions before (GP5a) and after (GP5b) it changed them.</summary>
static class EdbShellReshapeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    const string Saves = "/mnt/project-files/pc-captures/tonight/results/GAPS";

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("shell words: a solid slab deck and a waffle slab are said in ETABS's own words, and the Engine's old ones are still read", () =>
        {
            var old = E2kReader.Read("""
                $ PROGRAM INFORMATION
                  PROGRAM  "ETABS"  VERSION "23.2.0"
                $ SLAB PROPERTIES
                  SHELLPROP  "W"  PROPTYPE "Slab"  MATERIAL "C"  MODELINGTYPE "ShellThin"  SLABTYPE "Waffle"  OVERALLDEPTH 400 SLABTHICKNESS 100 SLABRIBWIDTHTOP 150 SLABRIBWIDTHBOTTOM 120 SLABRIBSPACINGDIR1 900 SLABRIBSPACINGDIR2 1000
                $ DECK PROPERTIES
                  SHELLPROP  "D"  PROPTYPE "Deck"  DECKTYPE "SolidSlab"  CONCMATERIAL "C"  DECKSLABDEPTH 95 SHEARSTUDDIAM 19 SHEARSTUDHEIGHT 150 SHEARSTUDFU 400
                """);
            var (w, d) = (old.ShellSections.Single(s => s.Name == "W"), old.ShellSections.Single(s => s.Name == "D"));
            Check(w.Number("SLABRIBSPACING1") == 900 && w.Number("SLABRIBSPACING2") == 1000 && w.Get("SLABRIBSPACINGDIR1") is null, "waffle: " + string.Join(" ", w.Lines[0]));
            Check(d.Get("DECKTYPE") == "Solid Slab" && EdbEdits.DeckTypeCode(d.Get("DECKTYPE")) == 3, "deck: " + string.Join(" ", d.Lines[0]));
        });
        var (before, after) = (Path.Combine(Saves, "GP5a", "GP5a.EDB"), Path.Combine(Saves, "GP5b", "GP5b.EDB"));
        if (!File.Exists(before) || !File.Exists(after)) yield break;
        yield return ("edb save: slabs, decks, a wall and diaphragms changed as ETABS changed them, field by field (GP5a to GP5b)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-reshape-" + Guid.NewGuid().ToString("N") + ".EDB");
            try
            {
                var (target, theirs) = (EdbSave.Open(before), EdbSave.Open(after));
                foreach (var s in target.ShellSections) s.Lines = theirs.ShellSections.Single(x => x.Name == s.Name).Lines;
                foreach (var d in target.Diaphragms) d.Type = theirs.Diaphragms.Single(x => x.Name == d.Name).Type;
                var r = EdbSave.Save(before, target, output);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join("; ", r.Refused));
                Check(EdbSave.NotProven(r.Edits).Count == 0 && (r.Unproven ?? []).Count == 0, "said not proven: " + string.Join("; ", EdbSave.NotProven(r.Edits).Concat(r.Unproven ?? [])));
                var (ours, them) = (ProgramModel.Open(ProgramFile.Read(output)), ProgramModel.Open(ProgramFile.Read(after)));
                foreach (var (list, theirList) in new[] { (ours.Section(2).Field("Shells")!.Items!, them.Section(2).Field("Shells")!.Items!), (ours.Section(1).All("Diaphragm").ToList(), them.Section(1).All("Diaphragm").ToList()) })
                {
                    Check(list.Count == theirList.Count, $"{list.Count} records, ETABS {theirList.Count}");
                    foreach (var (x, y) in list.Zip(theirList))
                    {
                        var differ = Differ(x, y, "").ToList();
                        // The colour ETABS gives a changed property anew; the slab depth its SetDeck call gave the unfilled deck, which has no slab.
                        differ.RemoveAll(p => p == "/Color" || x.Field("Name")!.Text == "C DECKU" && p == "/Deck/6");
                        Check(differ.Count == 0, $"{x.Field("Name")!.Text} differs from ETABS's at {string.Join(", ", differ)}");
                    }
                }
            }
            finally { File.Delete(output); }
        });
    }

    static IEnumerable<string> Differ(Value a, Value b, string path)
    {
        if (a.Kind != b.Kind || a.Number != b.Number || a.Text != b.Text || !(a.Bytes ?? []).SequenceEqual(b.Bytes ?? []) || (a.Items?.Count ?? -1) != (b.Items?.Count ?? -1)) { yield return path; yield break; }
        for (var i = 0; i < (a.Items?.Count ?? 0); i++)
            foreach (var d in Differ(a.Items![i], b.Items![i], path + "/" + (a.Items[i].Name is { Length: > 0 } n ? n : i.ToString(System.Globalization.CultureInfo.InvariantCulture)))) yield return d;
    }
}
