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
        const string safeModels = "/mnt/project-files/audits/safe-single-changes/models/";
        foreach (var (file, slab, wall, deck) in new[] { ("rc-pn.FDB", "COL", "Wall1", "Deck1"), ("p0155-062530.FDB", "RC S 300 C40", "WALL1", "") })
            if (File.Exists(safeModels + file))
                yield return ($"fdb save: a slab made ribbed and a mat, a deck and colours changed in {file}, each read back and said as not proven (needs the model)", () =>
                {
                    var output = Path.Combine(Path.GetTempPath(), "cpm-reshape-" + Guid.NewGuid().ToString("N") + ".FDB");
                    void Save(string name, Action<ShellSection> change, bool proven = false)
                    {
                        var m = EdbSave.Open(safeModels + file);
                        change(m.ShellSections.Single(s => s.Name == name));
                        var r = EdbSave.Save(safeModels + file, m, output);
                        Check(r.Written && r.Refused.Count == 0, name + " refused: " + string.Join("; ", r.Refused));
                        Check(proven || (r.Unproven ?? []).Any(u => u.Contains(name, StringComparison.Ordinal)), name + " is not said as not proven: " + string.Join("; ", r.Unproven ?? []));
                    }
                    static void Put(ShellSection s, params string[] pairs)
                    {
                        for (var i = 0; i < pairs.Length; i += 2)
                            if (s.Lines[0].IndexOf(pairs[i]) is >= 0 and var at) s.Lines[0][at + 1] = pairs[i + 1]; else s.Lines[0].AddRange([pairs[i], pairs[i + 1]]);
                    }
                    try
                    {
                        Save(slab, s => Put(s, "SLABTYPE", "\"Mat\""));
                        Check(ProgramModel.Open(ProgramFile.Read(output)).Section(2).Field("Shells")!.Items!.Single(x => x.Field("Name")!.Text == slab).Field("Deck")!.Items![19].Number == 5, "the mat's number");
                        Save(slab, s =>
                        {
                            var t = s.Number("SLABTHICKNESS")!.Value;
                            string N(double v) => (v * t).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                            var at = s.Lines[0].IndexOf("SLABTHICKNESS");
                            s.Lines[0].RemoveRange(at, 2);
                            var type = s.Lines[0].IndexOf("SLABTYPE");
                            s.Lines[0].RemoveRange(type, 2);
                            s.Lines[0].InsertRange(type, ["SLABTYPE", "\"Ribbed\"", "OVERALLDEPTH", N(2), "SLABTHICKNESS", N(1), "SLABRIBWIDTHTOP", N(0.6), "SLABRIBWIDTHBOTTOM", N(0.5), "SLABRIBSPACING", N(3), "SLABRIBPARALLELTOAXIS", "1"]);
                        });
                        if (deck.Length > 0) Save(deck, s => Put(s, "DECKSLABDEPTH", "4.25"));
                        Save(wall, s => s.Tables = new(StringComparer.OrdinalIgnoreCase) { ["Wall Property Definitions - Specified"] = [new() { ["Color"] = "Yellow" }] }, proven: true);
                        Check(EdbEdits.ShellColourOf(ProgramModel.Open(ProgramFile.Read(output)), wall) == 65535, "the wall's colour");
                    }
                    finally { File.Delete(output); }
                });
        const string Later = "/mnt/project-files/pc-captures/tonight/sapsaves26/results/GAPS";
        foreach (var (what, before, after) in new[]
        {
            ("slabs, decks, a wall and diaphragms changed as ETABS changed them, field by field (GP5a to GP5b)", Path.Combine(Saves, "GP5a", "GP5a.EDB"), Path.Combine(Saves, "GP5b", "GP5b.EDB")),
            ("layers on slabs of every type and on a wall, and a wall's automatic rigid zone, are ETABS's own, field by field (GP5a to GP8)", Path.Combine(Saves, "GP5a", "GP5a.EDB"), Path.Combine(Later, "GP8", "GP8.EDB")),
        })
        {
        if (!File.Exists(before) || !File.Exists(after)) continue;
        yield return ("edb save: " + what, () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-reshape-" + Guid.NewGuid().ToString("N") + ".EDB");
            try
            {
                var (target, theirs) = (EdbSave.Open(before), EdbSave.Open(after));
                var added = theirs.ShellSections.Select(x => x.Name).Except(target.ShellSections.Select(s => s.Name)).ToHashSet();
                target.ShellSections.AddRange(theirs.ShellSections.Where(x => target.ShellSections.All(s => s.Name != x.Name)));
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
                        // A new wall has a GUID of its own, and its thickness there too as ETABS's form gives it; its table leaves those 0.
                        if (added.Contains(x.Field("Name")!.Text!)) differ.RemoveAll(p => p is "/Guid" or "/MembraneThickness" or "/BendingThickness");
                        Check(differ.Count == 0, $"{x.Field("Name")!.Text} differs from ETABS's at {string.Join(", ", differ)}");
                    }
                }
            }
            finally { File.Delete(output); }
        });
        }
    }

    static IEnumerable<string> Differ(Value a, Value b, string path)
    {
        if (a.Kind != b.Kind || a.Number != b.Number || a.Text != b.Text || !(a.Bytes ?? []).SequenceEqual(b.Bytes ?? []) || (a.Items?.Count ?? -1) != (b.Items?.Count ?? -1)) { yield return path; yield break; }
        for (var i = 0; i < (a.Items?.Count ?? 0); i++)
            foreach (var d in Differ(a.Items![i], b.Items![i], path + "/" + (a.Items[i].Name is { Length: > 0 } n ? n : i.ToString(System.Globalization.CultureInfo.InvariantCulture)))) yield return d;
    }
}
