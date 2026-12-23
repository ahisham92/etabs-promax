using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;

/// <summary>
/// After a save of the every-command and every-option runs: the .EDB is opened again as File > Open does it, from the disk
/// and with nothing kept from the save, and its model must be the one the Engine holds, line for line of its .e2k
/// (Ahmed 2026-12-23: every file the run writes opens again with nothing lost). A line only the Engine has is LOST. One
/// only the file has is named beside it: ETABS's words for what the Engine keeps as a form's rows (a code load, the live
/// load reduction). CPM_REOPEN=&lt;folder&gt;: reopen-live.txt, one row a save.
/// </summary>
static class ReopenCheck
{
    public static void Row(string name, StructuralModel engine, string file)
    {
        if (Environment.GetEnvironmentVariable("CPM_REOPEN") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        string outcome, detail;
        try
        {
            var (lost, added) = Differences(engine, file);
            outcome = lost.Count == 0 ? "NOTHING LOST" : "LOST";
            detail = string.Join(" / ", lost.Take(20).Select(l => "Engine only: " + l).Concat(added.Take(20).Select(l => "file only: " + l)));
        }
        catch (Exception ex) { (outcome, detail) = ("NOT OPENED", ex.Message.Replace('\n', ' ')); }
        File.AppendAllText(Path.Combine(folder, "reopen-live.txt"), $"{name}\t{outcome}\t{detail}\n");
    }

    /// <summary>The .e2k lines only the Engine's model has, and those only the file opened again has.</summary>
    public static (List<string> Lost, List<string> Added) Differences(StructuralModel engine, string file)
    {
        var back = (ProgramModelOpen.ReadItself(file) ?? throw new Exception("the file does not open again")).Model;
        // The file is in its own units; the Engine may show the model in others.
        if (!ModelUnits.Same(back.Units, engine.Units)) back = ModelUnits.Convert(back, engine.Units);
        var (mine, theirs) = (Atoms(engine), Atoms(back));
        var autos = engine.LoadPatterns.Where(p => p.Auto is not null).Select(p => E2kText.Quote(p.Name)).ToHashSet(StringComparer.Ordinal);
        var used = engine.Lines.SelectMany(l => new[] { l.PointI, l.PointJ }).Concat(engine.Areas.SelectMany(a => a.PointNames)).Concat((engine.Links ?? []).SelectMany(l => new[] { l.PointI, l.PointJ })).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var openings = engine.AreaAssigns.Where(SlabDefs.IsOpening).Select(a => E2kText.Quote(a.Label)).ToHashSet(StringComparer.Ordinal);
        return (Only(mine, theirs).Where(l => !Same(E2kText.Tokenize(l))).ToList(), Only(theirs, mine));

        // What the Engine's text says that the program's has no line for, or says in other words.
        bool Same(List<string> t) => t[0] switch
        {
            // A joint of an object, freed again: the Engine's text says USERJOINT for a joint with nothing set. One on a point no
            // object uses is a joint on its own, and must be there.
            "POINTASSIGN" => t.Count == 5 && t[3] == "USERJOINT" && used.Contains(E2kText.Unquote(t[1])),
            // A plan point left behind, with no object and no joint on it: no joint is lost with it.
            "POINT" => !used.Contains(E2kText.Unquote(t[1])) && !engine.PointAssigns.Exists(a => a.Point == E2kText.Unquote(t[1])),
            // A code load's story forces: the file has the code itself, checked by the save.
            "POINTLOAD" => E2kText.Value(t, "LC") is { } lc && autos.Contains(E2kText.Quote(E2kText.Unquote(lc))),
            // The old line, while the form's rows hold the new one.
            "RLLF" => engine.Kept?.ContainsKey(CsiProMax.Assistant.Tools.EtabsDesignTools.LlrfKept) == true,
            // An opening is a floor in the Engine and a null area in the file.
            "AREA" => openings.Contains(t[1]) && theirs.Contains(string.Join(" ", t.Select((w, i) => i == 2 ? "AREA" : w))),
            _ => false,
        };
    }

    // Each line in words, numbers by value; an object's assignments one word pair at a time, as they may stand on one line or several.
    private static List<string> Atoms(StructuralModel m)
    {
        var atoms = new List<string>();
        foreach (var l in E2kWriter.Write(m).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '$'))
        {
            var t = E2kText.Tokenize(l).Select(w => E2kText.TryNumber(w, out var v) ? v.ToString("G9", System.Globalization.CultureInfo.InvariantCulture) : w).ToList();
            var head = t[0] switch { "LINEASSIGN" or "AREAASSIGN" or "POINTASSIGN" => 3, "STORY" => 2, "COMBO" when t.Count > 3 && t[2] == "TYPE" => 2, _ => t.Count };
            if (t.Count <= head || (t.Count - head) % 2 != 0) { atoms.Add(string.Join(" ", t)); continue; }
            for (var i = head; i < t.Count; i += 2)
                atoms.Add(string.Join(" ", t.Take(head)) + " " + t[i] + " " + (t[i] == "RELEASE" && t[i + 1] == "\"PINNED\"" ? "\"M2I M2J M3I M3J\"" : t[i] == "RELEASE" ? "\"" + string.Join(" ", E2kText.Unquote(t[i + 1]).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)) + "\"" : t[i + 1]));
        }
        return atoms;
    }

    // Counted, so a line held twice and read back once is a loss.
    private static List<string> Only(List<string> a, List<string> b)
    {
        var count = b.GroupBy(l => l).ToDictionary(g => g.Key, g => g.Count());
        var only = new List<string>();
        foreach (var l in a) if (count.TryGetValue(l, out var n) && n > 0) count[l] = n - 1; else only.Add(l);
        return only;
    }
}
