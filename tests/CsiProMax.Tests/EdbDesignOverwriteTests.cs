using System.Text.RegularExpressions;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Design overwrites a model already has (Design > ... > View/Revise Overwrites, 2026-12-23), against ETABS 23.2's own saves PR00 to
/// PR07, each under a code of its own with every overwrite at a value of its own. The saves are beside the big-test folder
/// (CPM_BIG_TEST), which is not in the public repo; log.txt of each holds what ETABS's own table says of it ("BACK").
/// </summary>
static class EdbDesignOverwriteTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>A table's row as ETABS gave it back in a save's log.</summary>
    static Dictionary<string, string> Back(string log, string table) =>
        File.ReadLines(log).Last(l => Regex.IsMatch(l, "(BACK\\d*|WAS) " + Regex.Escape(table))) is var line
            ? line[(table.EndsWith('=') ? line.IndexOf(table, StringComparison.Ordinal) : line.IndexOf(": ", line.IndexOf("BACK", StringComparison.Ordinal), StringComparison.Ordinal) + 2)..].Split("; ").Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1]) : [];

    static Dictionary<string, string> RowOf(Assign a, string start) => a.Tables?.FirstOrDefault(t => t.Key.StartsWith(start, StringComparison.Ordinal)).Value?[0] ?? [];

    static void Same(Dictionary<string, string> etabs, Dictionary<string, string> ours, string what, Func<string, double> scale)
    {
        foreach (var (key, said) in etabs)
        {
            if (key == "UniqueName" || said.Length == 0 || said is "Program Determined" || key is "DoDesign" && said == "Yes" || key is "IgnorePT" && said == "No") continue;
            var mine = ours.GetValueOrDefault(key) ?? "nothing";
            var same = double.TryParse(said, System.Globalization.CultureInfo.InvariantCulture, out var x) ? double.TryParse(mine, System.Globalization.CultureInfo.InvariantCulture, out var y) && Math.Abs(x * scale(key) - y) < 1e-6 * Math.Max(1, y) : said == mine;
            Check(same, $"{what} {key}: ETABS says {said}, the Engine {mine}");
        }
    }

    /// <summary>Every row of the code's table ETABS gave back is the Engine's; the overwrites taken off are gone, and put back
    /// they are ETABS's own records.</summary>
    static void AsSaved(string folder, string name, string design, int count, string? of = null)
    {
        var source = Path.Combine(folder, name + ".EDB");
        var model = EdbSave.Open(source);
        var names = EdbModel.E2kWithNames(ProgramFile.Read(source)).Names;
        var (m, k) = (ModelUnits.LengthM(model.Units.Length)!.Value, ModelUnits.ForceKn(model.Units.Force)!.Value);
        var code = of ?? (design == "Concrete" ? "ACI 318-19" : "AISC 360-16");
        var rows = File.ReadLines(Path.Combine(folder, "log.txt")).Where(l => Regex.IsMatch(l, $"BACK\\d? {design}.* - {Regex.Escape(code)}: "))
            .Select(l => (Table: Regex.Match(l, "BACK\\d? (.*?): UniqueName=").Groups[1].Value, Row: l[l.IndexOf("UniqueName=", StringComparison.Ordinal)..].Split("; ").Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1])))
            .GroupBy(x => (x.Table, x.Row["UniqueName"])).Select(g => g.Last()).ToList();
        Check(rows.Count > 0, "the log has rows");
        // The log is in kN and m, the file in its own units.
        double Scale(string key) => key is "Fy" or "BeamFy" or "BeamFu" ? m * m / k : key is "AddDLLoad" or "AddLLLoad" or "ColateralLoad" ? m * m / k : key is "Mn3" or "Mn2" ? 1 / (k * m)
            // ETABS takes Italian NTC's overstrength for a stress (OW67): the file holds the number the Engine shows.
            : of is not null && key == "GammaOV" && of.Contains("Italian", StringComparison.Ordinal) ? m * m / k
            : of is not null ? ModelUnits.Factor(ModelUnits.FieldDim(key), new Units { Force = "kN", Length = "m" }, model.Units)
            : key is "Pnc" or "Pnt" or "Vn2" or "Vn3" ? 1 / k : key == "SpecCamber" || key.EndsWith("Abs", StringComparison.Ordinal) || key is "MaxDepth" or "MinDepth" or "MaxWidth" or "MinWidth" ? 1 / m : 1;
        LineAssign Frame(StructuralModel x, string unique) => x.LineAssigns.Single(a => names.Frames.GetValueOrDefault((a.Label, a.Story)) == unique);
        // What ETABS shows beside an item it took no value for, or that is 0 because it is left to the program.
        static bool Shown(KeyValuePair<string, string> x) => x.Value is not ("0" or "No") && x.Key is not ("LLRFCond" or "PlateFy" or "MaxStudsPerRow" or "StudCapacity" or "FreeEdge" or "Type" or "CompSteelGirder" or "CalculateCamber")
            && !x.Key.StartsWith("Deck", StringComparison.Ordinal) && !x.Key.EndsWith("Freq", StringComparison.Ordinal);
        // ETABS's table names a composite column's frame type from a steel frame's list, and says the transfer type and place before the
        // ones it was given: the file has those at their places in their own lists.
        bool Misnamed(string key) => design == "Composite Column" && key is "FrameType" or "TrColType" or "ColLoc";
        void AsEtabs(StructuralModel x)
        {
            foreach (var (table, row) in rows)
                Same(row.Where(y => Shown(y) && !Misnamed(y.Key) && !(design == "Composite Beam" && y.Key == "LLRF")).ToDictionary(), RowOf(Frame(x, row["UniqueName"]), table), $"{table} {row["UniqueName"]}", Scale);
        }
        AsEtabs(model);
        var with = model.LineAssigns.Where(a => a.Tables?.Keys.Any(t => t.Contains("Overwrites", StringComparison.Ordinal)) == true).ToList();
        Check(with.Count == rows.Count, $"{with.Count} frames have overwrites, {rows.Count} in the log");
        Check(with.All(a => a.Tables!.Values.First()[0].Count >= count), $"{string.Join(", ", with.Select(a => a.Tables!.Values.First()[0].Count))} items read");
        var had = with.Select(a => (a.Label, a.Story, a.Tables)).ToList();
        var (off, on) = (Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-off.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-on.EDB"));
        foreach (var a in with) a.Tables = null;
        var r = EdbSave.Save(source, model, off);
        Check(r.Refused.Count == 0 && r.Edits.Count == with.Count, $"taken off: {string.Join("; ", r.Refused.Concat(r.Edits))}");
        var bare = EdbSave.Open(off);
        Check(!bare.LineAssigns.Any(a => a.Tables?.Keys.Any(t => t.Contains("Overwrites", StringComparison.Ordinal)) == true), "no overwrite is left");
        foreach (var (label, story, tables) in had) bare.LineAssigns.Single(a => a.Label == label && a.Story == story).Tables = tables;
        r = EdbSave.Save(off, bare, on);
        Check(r.Refused.Count == 0, $"put back: {string.Join("; ", r.Refused)}");
        AsEtabs(EdbSave.Open(on));
        var differ = ProgramFileDiff.Of(ProgramModel.Open(on), ProgramModel.Open(source), new HashSet<int> { 9, 11 })
            .Where(d => d.Path.Contains("2463542F", StringComparison.OrdinalIgnoreCase) || d.Path.Contains("C7CA06FE", StringComparison.OrdinalIgnoreCase) || d.Path.Contains("CompositeOverwrite", StringComparison.Ordinal) || d.Path.Contains("CompositeColumnData", StringComparison.Ordinal))
            .Where(d => !d.Path.Contains("CompositeEnvelope", StringComparison.Ordinal))
            // ETABS took CSA S16's braced factors, which its own table and form of that code have no field for (OW49).
            .Where(d => of != "CSA S16-19" || !d.Path.EndsWith("/K1Major", StringComparison.Ordinal) && !d.Path.EndsWith("/K1Minor", StringComparison.Ordinal)).ToList();
        Check(differ.Count == 0, $"ETABS's own records, {differ.Count}: " + string.Join("; ", differ.Take(8).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
        File.Delete(off); File.Delete(on);
    }

    /// <summary>A pier's or spandrel's rows of a save are what ETABS's own table says; taken off they are gone, and put back they are
    /// ETABS's own record.</summary>
    static void WallAsSaved(string folder, string name, bool pier, string code = "ACI 318-19")
    {
        var source = Path.Combine(folder, name + ".EDB");
        var table = $"Shear Wall {(pier ? "Pier" : "Spandrel")} Design Overwrites - {code}";
        var model = EdbSave.Open(source);
        var m = ModelUnits.LengthM(model.Units.Length)!.Value;
        var etabs = Back(Path.Combine(folder, "log.txt"), name.StartsWith("OV", StringComparison.Ordinal) ? "Story=" : table);
        // Its log has the row before the two limits were given, and TAKEN for each of them.
        if (name == "OV01b") (etabs["PTMax"], etabs["PCMax"]) = ("0.05137", "0.03274");
        void AsEtabs(StructuralModel x)
        {
            var row = x.DefinitionTables?.GetValueOrDefault(table)?.Single(r => r[pier ? "Pier" : "Spandrel"] == etabs[pier ? "Pier" : "Spandrel"] && r["Story"] == etabs["Story"]) ?? throw new Exception("no row of " + table);
            Same(etabs.Where(y => y.Value is not ("0" or "No") && y.Key is not ("DesignCheck" or "SDGrade" or "UniqueName")).ToDictionary(), row, name, k => k is "LLRF" or "PTMax" or "PCMax" ? 1 : 1 / m);
            Check(row["DoDesign"] == "Yes" && row["Seismic"] == "Yes", "Design and Seismic at Yes");
            Check(pier ? etabs["CheckCompBlock"] is "" || row.GetValueOrDefault("CheckCompBlock", "No") == etabs["CheckCompBlock"] : row.Count == (etabs["Material"] == "Program Determined" ? 20 : 21), $"{row.Count} items read");
        }
        AsEtabs(model);
        var (off, on) = (Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-off.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-on.EDB"));
        var rows = model.DefinitionTables![table];
        // These piers have a section type of their own, which stays, with a general one's two pier sections.
        static bool Stays(string key) => key is "Pier" or "Story" or "PierSecType" or "PierSecBot" or "PierSecTop";
        if (pier) model.DefinitionTables[table] = [rows.Single().Where(x => Stays(x.Key)).ToDictionary()];
        else model.DefinitionTables.Remove(table);
        var r = EdbSave.Save(source, model, off);
        Check(r.Refused.Count == 0 && r.Edits.Count == 1, $"taken off: {string.Join("; ", r.Refused.Concat(r.Edits))}");
        var bare = EdbSave.Open(off);
        Check(pier ? bare.DefinitionTables![table].Single() is var left && left.Keys.All(Stays) && left["PierSecType"] == etabs["PierSecType"] : bare.DefinitionTables?.ContainsKey(table) != true, "no overwrite is left");
        (bare.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = rows;
        r = EdbSave.Save(off, bare, on);
        Check(r.Refused.Count == 0, $"put back: {string.Join("; ", r.Refused)}");
        AsEtabs(EdbSave.Open(on));
        var differ = ProgramFileDiff.Of(ProgramModel.Open(on), ProgramModel.Open(source), new HashSet<int> { 9, 11 }).Where(d => d.Path.Contains("WallOverwrite", StringComparison.Ordinal) || d.Path.Contains("SpandrelOverwrite", StringComparison.Ordinal))
            // The form's 521.92 is 521.9200000000001 in the save: the same to its fifteenth figure.
            .Where(d => !(double.TryParse(d.Ours, System.Globalization.CultureInfo.InvariantCulture, out var x) && double.TryParse(d.Theirs, System.Globalization.CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-12 * Math.Abs(y))).ToList();
        Check(differ.Count == 0, $"ETABS's own record, {differ.Count}: " + string.Join("; ", differ.Take(8).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
        File.Delete(off); File.Delete(on);
    }

    /// <summary>A composite beam's decks, bracing, studs, vibration items and floor size as ETABS saved them (OV03 to OV06, one for each
    /// vibration criterion, 2026-12-24): read as its table says, taken off, and put back as its own record.</summary>
    /// <summary>A composite beam with axial force, its Lx, Ly and Lz by length and by ratio, and its own effective widths, as clicked in ETABS 23.2's form
    /// and saved (F27, F29, WF of 2026-12-31): read as the form shows them, taken off, and put back into ETABS's own record.</summary>
    static void CompositeAsClicked(string source, string name)
    {
        var model = EdbSave.Open(source);
        var beam = model.LineAssigns.Single(a => RowOf(a, "Composite Beam").Count > 0);
        var (table, row) = beam.Tables!.Where(t => t.Key.StartsWith("Composite Beam Design Overwrites", StringComparison.Ordinal)).Select(t => (t.Key, t.Value[0])).Single();
        var form = name switch
        {
            "F27" => new Dictionary<string, string> { ["AxialForce"] = "Yes", ["MagnifyMoments"] = "No", ["RELL22C"] = "1", ["RELLxC"] = "0.6", ["RELLyC"] = "0.5", ["RELLzC"] = "0.7", ["OccCategory"] = "Exercise Room" },
            "F29" => new() { ["AxialForce"] = "Yes", ["MagnifyMoments"] = "No", ["RELL22C"] = "1", ["ABSLxC"] = "5400", ["RELLyC"] = "0.5", ["RELLzC"] = "0.7", ["RELLx"] = "0.6", ["ABSLy"] = "4500", ["RELLz"] = "0.7", ["VibCriterion"] = "Sensitive Equipment" },
            _ => new() { ["BEffLeft"] = "700", ["BEffRight"] = "850" },
        };
        void AsForm(Dictionary<string, string> r) => Check(form.All(x => r.GetValueOrDefault(x.Key) == x.Value), name + ": " + string.Join("; ", r.Select(x => x.Key + " " + x.Value)));
        AsForm(row);
        var (off, on) = (Path.Combine(Path.GetTempPath(), $"cpm-clicked-{name}-off.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-clicked-{name}-on.EDB"));
        beam.Tables = null;
        var r = EdbSave.Save(source, model, off);
        Check(r.Refused.Count == 0, "taken off: " + string.Join("; ", r.Refused));
        var bare = EdbSave.Open(off);
        Check(!bare.LineAssigns.Any(a => RowOf(a, "Composite Beam").Count > 0), "no overwrite is left");
        bare.LineAssigns.Single(a => a.Label == beam.Label && a.Story == beam.Story).Tables = new() { [table] = [row] };
        r = EdbSave.Save(off, bare, on);
        Check(r.Refused.Count == 0, "put back: " + string.Join("; ", r.Refused));
        AsForm(RowOf(EdbSave.Open(on).LineAssigns.Single(a => a.Label == beam.Label && a.Story == beam.Story), "Composite Beam"));
        var differ = ProgramFileDiff.Of(ProgramModel.Open(on), ProgramModel.Open(source), new HashSet<int> { 9, 11 })
            .Where(d => d.Path.Contains("CompositeOverwrite", StringComparison.Ordinal) && !d.Path.Contains("CompositeEnvelope", StringComparison.Ordinal)).ToList();
        Check(differ.Count == 0, $"ETABS's own record, {differ.Count}: " + string.Join("; ", differ.Take(12).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
        File.Delete(off); File.Delete(on);
    }

    static void CompositeAsSaved(string folder, string name)
    {
        const string Table = "Composite Beam Design Overwrites - AISC 360-16";
        var source = Path.Combine(folder, name + ".EDB");
        var model = EdbSave.Open(source);
        var m = ModelUnits.LengthM(model.Units.Length)!.Value;
        var etabs = Back(Path.Combine(folder, "log.txt"), "UniqueName=");
        // Not in the file: a slab's width (0 once the file is opened again) and a cover plate's strength, which is the beam's there.
        // ETABS's table says 0 for the rhythmic limits it has put into the .e2k.
        var shown = etabs.Where(x => x.Value is not ("0" or "" or "Program Determined") && !x.Key.Contains("Width", StringComparison.Ordinal) | x.Key.StartsWith("FloorWidth", StringComparison.Ordinal)
            && x.Key is not ("PlateFy" or "Damp3" or "BeamFy" or "BeamFu" or "AddDLLoad" or "AddLLLoad" or "ColateralLoad") && !(x.Key is "ResWidth" or "CoverPlate" or "BottomTee" or "CompSteelGirder")
            && !(x.Key is "FreeEdge" or "CalculateCamber" && x.Value == "Yes")).ToDictionary();
        if (name == "OV04") foreach (var (k, v) in new[] { ("RhythmicAccelLimit", "0.55069"), ("UStepFreq", "0.55206"), ("LStepFreq", "0.55343"), ("NumFreqChecked", "7") }) shown[k] = v;
        Dictionary<string, string> Row(StructuralModel x) => x.LineAssigns.Select(a => RowOf(a, "Composite Beam")).Single(r => r.Count > 0);
        void AsEtabs(StructuralModel x) => Same(shown, Row(x), name, k => k is "ABSL22C" or "ABSL22" or "UnifSpacing" or "FixedCamber" or "Bj" or "Bg" or "FloorLength" or "FloorWidth" or "MaxDepth" ? 1 / m : 1);
        AsEtabs(model);
        Check(shown.Count >= 35, $"only {shown.Count} items");
        var row = Row(model);
        var beam = model.LineAssigns.Single(a => RowOf(a, "Composite Beam").Count > 0);
        var (off, on) = (Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-off.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-on.EDB"));
        beam.Tables = null;
        var r = EdbSave.Save(source, model, off);
        Check(r.Refused.Count == 0 && r.Edits.Count == 1, $"taken off: {string.Join("; ", r.Refused.Concat(r.Edits))}");
        var bare = EdbSave.Open(off);
        Check(!bare.LineAssigns.Any(a => RowOf(a, "Composite Beam").Count > 0), "no overwrite is left");
        bare.LineAssigns.Single(a => a.Label == beam.Label && a.Story == beam.Story).Tables = new() { [Table] = [row] };
        r = EdbSave.Save(off, bare, on);
        Check(r.Refused.Count == 0, $"put back: {string.Join("; ", r.Refused)}");
        AsEtabs(EdbSave.Open(on));
        var differ = ProgramFileDiff.Of(ProgramModel.Open(on), ProgramModel.Open(source), new HashSet<int> { 9, 11 })
            .Where(d => d.Path.Contains("CompositeOverwrite", StringComparison.Ordinal) && !d.Path.Contains("CompositeEnvelope", StringComparison.Ordinal)).ToList();
        Check(differ.Count == 0, $"ETABS's own record, {differ.Count}: " + string.Join("; ", differ.Take(8).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
        // What contradicts the rest is refused by its name, and nothing else of the row is; a field ETABS itself leaves blank is
        // written in the note and stops nothing (Ahmed 2026-12-24).
        bare.LineAssigns.Single(a => a.Label == beam.Label && a.Story == beam.Story).Tables = new() { [Table] = [new(row) { ["DeckWidthLeft"] = "2" }] };
        r = EdbSave.Save(off, bare, on);
        Check(r.Written && r.Refused.Count == 0 && r.Unproven!.Any(x => x.Contains("DeckWidthLeft 2", StringComparison.Ordinal)), "DeckWidthLeft is in the note: " + string.Join("; ", r.Refused.Concat(r.Unproven ?? [])));
        foreach (var (key, value) in new[] { ("DeckLeftCond", "Yes"), ("RELL22", "0.4"), ("FixedCamber", "1") })
        {
            var odd = new Dictionary<string, string>(row) { [key] = value };
            if (key == "RELL22") { odd["IsL22Abs"] = "Yes"; odd["Bracing"] = "Bracing Specified"; odd.Remove("ABSL22"); }
            if (key == "FixedCamber") odd["CalculateCamber"] = "Yes";
            bare.LineAssigns.Single(a => a.Label == beam.Label && a.Story == beam.Story).Tables = new() { [Table] = [odd] };
            r = EdbSave.Save(off, bare, on);
            Check(r.Refused.Any(x => x.Contains(key, StringComparison.Ordinal)), $"{key} {value} is refused by its name: {string.Join("; ", r.Refused)}");
        }
        File.Delete(off); File.Delete(on);
    }

    public static IEnumerable<(string, Action)> All()
    {
        // The folder of the files clicked in ETABS's form (CLICKS2-ETABS), kept out of the repository.
        if (Environment.GetEnvironmentVariable("CPM_CLICKS2") is { Length: > 0 } clicks)
            foreach (var name in new[] { "F27", "F29", "WF" }.Where(n => File.Exists(Path.Combine(clicks, n + ".EDB"))))
                yield return ($"edb save: a composite beam's axial force, lengths and widths as clicked in ETABS ({name}): read, taken off and put back", () => CompositeAsClicked(Path.Combine(clicks, name + ".EDB"), name));
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var saves = Path.Combine(Path.GetDirectoryName(folder)!, "tonight", "sapsaves26", "results", "PREFS");
        if (!Directory.Exists(saves)) yield break;

        var last = Path.Combine(Path.GetDirectoryName(saves)!, "PREFSOV");
        if (Directory.Exists(last))
        {
            foreach (var name in new[] { "OV03", "OV04", "OV05", "OV06" })
                yield return ($"edb save: a composite beam's design overwrites by vibration criterion as ETABS saved {name}: read, taken off and put back", () => CompositeAsSaved(Path.Combine(last, name), name));
            foreach (var name in new[] { "OV00", "OV01", "OV01b", "OV02" })
                yield return ($"edb save: design overwrites of a {(name == "OV02" ? "spandrel" : "pier")}'s sections, sizes and material as ETABS saved {name}: read, taken off and put back", () => WallAsSaved(Path.Combine(last, name), name, name != "OV02"));
        }

        foreach (var name in Enumerable.Range(0, 29).Select(i => $"PR{i:00}").Where(n => File.Exists(Path.Combine(saves, n, n + ".EDB"))))
            yield return ($"edb save: design overwrites of a beam, a column and a slab as ETABS saved {name}: read, taken off and put back", () =>
            {
                var (source, log) = (Path.Combine(saves, name, name + ".EDB"), Path.Combine(saves, name, "log.txt"));
                var model = EdbSave.Open(source);
                var names = EdbModel.E2kWithNames(ProgramFile.Read(source)).Names;
                LineAssign Frame(StructuralModel m, string unique) => m.LineAssigns.Single(a => names.Frames.GetValueOrDefault((a.Label, a.Story)) == unique);
                AreaAssign Slab(StructuralModel m) => m.AreaAssigns.Single(a => names.Areas.GetValueOrDefault((a.Label, a.Story)) == "1");
                // What ETABS took: Eurocode 2-2023 and the Korean code gave no table for some frames, the Chinese one took nothing.
                Dictionary<string, string> Taken(string table) => File.ReadLines(log).Any(l => l.Contains($"BACK {table}", StringComparison.Ordinal)) ? Back(log, table).Where(x => x.Value != "0").ToDictionary() : [];
                var frames = new[] { "Concrete Beam Overwrites", "Concrete Column Overwrites" }.Count(t => Taken(t).Any(x => x.Key != "UniqueName" && x.Value is not ("" or "Program Determined")));
                void AsEtabs(StructuralModel m)
                {
                    // The log is in m, the file in mm; ETABS's tables gave 0 for what they did not take (Eurocode 2-2004's moment coefficients).
                    static double Scale(string k) => k is "TRLeft" or "BRLeft" or "TRRight" or "BRRight" ? 1e6 : k is "AggSize" or "MaxAggSize" or "TorsCover" or "CrackWidthLimit" ? 1000 : 1;
                    Same(Taken("Concrete Beam Overwrites"), RowOf(Frame(m, "31"), "Concrete Beam"), "beam", Scale);
                    Same(Taken("Concrete Column Overwrites"), RowOf(Frame(m, "22"), "Concrete Column"), "column", Scale);
                    Same(Back(log, "Concrete Slab Design Overwrites - Finite"), RowOf(Slab(m), "Concrete Slab"), "slab", k => k.EndsWith("Cov", StringComparison.Ordinal) ? 1000 : 1); // the log is in m, the file in mm
                }
                AsEtabs(model);
                Check(model.LineAssigns.Count(a => a.Tables?.Keys.Any(k => k.Contains("Overwrites", StringComparison.Ordinal)) == true) == frames, "only the frames ETABS took overwrites for have them");

                var (off, on) = (Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-off.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-on.EDB"));
                var had = new[] { (Assign)Frame(model, "31"), Frame(model, "22"), Slab(model) }.Select(a => a.Tables).ToList();
                foreach (var a in new[] { (Assign)Frame(model, "31"), Frame(model, "22"), Slab(model) }) a.Tables = null;
                var r = EdbSave.Save(source, model, off);
                Check(r.Refused.Count == 0 && r.Edits.Count == frames + 1, $"taken off: {string.Join("; ", r.Refused.Concat(r.Edits))}");
                var bare = EdbSave.Open(off);
                Check(!bare.LineAssigns.Cast<Assign>().Concat(bare.AreaAssigns).Any(a => a.Tables?.Keys.Any(k => k.Contains("Overwrites", StringComparison.Ordinal)) == true), "no overwrite is left");
                (Frame(bare, "31").Tables, Frame(bare, "22").Tables, Slab(bare).Tables) = (had[0], had[1], had[2]);
                r = EdbSave.Save(off, bare, on);
                Check(r.Refused.Count == 0, $"put back: {string.Join("; ", r.Refused)}");
                AsEtabs(EdbSave.Open(on));
                var differ = ProgramFileDiff.Of(ProgramModel.Open(on), ProgramModel.Open(source), new HashSet<int> { 9, 11 }).Where(d => d.Section == 4 && d.Path.Contains("2463542F", StringComparison.Ordinal) || d.Path.Contains("Shell@30/1", StringComparison.Ordinal)).ToList();
                Check(differ.Count == 0, "ETABS's own records: " + string.Join("; ", differ.Take(5).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
                File.Delete(off); File.Delete(on);
            });

        // As the engineer does it on a model that has them: each overwrite set, then changed to another value, then taken off.
        var small = Path.Combine(folder, "models", "etabs-small-00-base.EDB");
        if (File.Exists(small))
            foreach (var kind in new[] { "beam", "column", "slab" })
                yield return ($"edb save: single changes to a {kind}'s design overwrites on 00-base are written, one at a time", () =>
                {
                    var work = Path.Combine(Path.GetTempPath(), $"cpm-overwrites-single-{kind}.EDB");
                    File.Copy(small, work, overwrite: true);
                    var model = EdbSave.Open(work);
                    var concrete = model.FrameSections.Where(x => model.Materials.Any(m => m.Name == x.Material && m.Type.Equals("Concrete", StringComparison.OrdinalIgnoreCase))).Select(x => x.Name).ToHashSet();
                    var at = kind == "slab" ? (Assign)model.AreaAssigns.First(a => model.Area(a.Label)?.Kind == AreaKind.Floor)
                        : model.LineAssigns.First(a => a.Section is { } s && concrete.Contains(s) && model.Line(a.Label)?.Kind == (kind == "beam" ? LineKind.Beam : LineKind.Column));
                    var table = kind == "slab" ? ProgramForms.SlabOverwrites : ProgramForms.OverwriteTables("etabs", "concrete", ProgramForms.Code(model, "concrete")).First(t => t.Contains(kind == "beam" ? "Beam" : "Column", StringComparison.Ordinal));
                    var picks = EdbModel.OverwriteChoices(table);
                    var (written, wrong) = (0, new List<string>());
                    foreach (var (key, _) in AssignTables.Tables[table].Fields.Where(f => f.Key is not ("Type" or "DesignSect" or "Torsion" or "RebarMat")))
                    {
                        // A slab's cover is its own only with User Specified.
                        Dictionary<string, string> With(string v) => key.EndsWith("Cov", StringComparison.Ordinal) ? new() { ["CoverType"] = "User Specified", [key] = v } : new() { [key] = v };
                        foreach (var v in (picks.TryGetValue(key, out var listed) ? Enumerable.Reverse(listed) : key.EndsWith("Cov", StringComparison.Ordinal) ? ["31", "42.5"] : ["0.83", "0.71"]).Append(""))
                        {
                            var before = EdbSave.Open(work);
                            var mine = kind == "slab" ? (Assign)before.AreaAssigns.Single(a => a.Label == ((AreaAssign)at).Label && a.Story == at.Story) : before.LineAssigns.Single(a => a.Label == ((LineAssign)at).Label && a.Story == at.Story);
                            AssignTables.Set(mine, new Dictionary<string, List<Dictionary<string, string>>> { [table] = v.Length == 0 ? [] : [With(v)] });
                            var r = EdbSave.Save(work, before, work + ".out");
                            if (r.Refused.Count > 0) { wrong.Add($"{key} {v}: {r.Refused[0]}"); continue; }
                            if (r.Written) { File.Move(work + ".out", work, overwrite: true); written++; }
                        }
                    }
                    File.Delete(work);
                    Check(wrong.Count == 0 && written > 10, $"{written} written, {wrong.Count} not: {string.Join("; ", wrong.Take(6))}");
                });

        // Steel frames, composite beams and composite columns: OW00 to OW16, three saves of each under AISC 360-16.
        var more = Path.Combine(Path.GetDirectoryName(saves)!, "PREFS2");
        foreach (var (name, table, frames, count) in new[]
        {
            ("OW00", "Steel Frame", new[] { "3", "4" }, 40), ("OW07", "Steel Frame", ["3", "4"], 40), ("OW14", "Steel Frame", ["3", "4"], 40),
            ("OW01", "Composite Beam", ["1"], 20), ("OW08", "Composite Beam", ["1"], 20), ("OW15", "Composite Beam", ["1"], 20),
            ("OW02", "Composite Column", ["2"], 24), ("OW09", "Composite Column", ["2"], 24), ("OW16", "Composite Column", ["2"], 24),
            ("OW05", "Concrete", ["5", "11"], 0), ("OW12", "Concrete", ["5", "11"], 0), ("OW19", "Concrete", ["5", "11"], 0),
        })
            if (File.Exists(Path.Combine(more, name, name + ".EDB")))
                yield return ($"edb save: {table} design overwrites as ETABS saved {name}: read, taken off and put back", () => AsSaved(Path.Combine(more, name), name, table, count));

        foreach (var (name, pier) in new[] { ("OW03", true), ("OW10", true), ("OW17", true), ("OW04", false), ("OW11", false), ("OW18", false) })
            if (File.Exists(Path.Combine(more, name, name + ".EDB")))
                yield return ($"edb save: {(pier ? "pier" : "spandrel")} design overwrites as ETABS saved {name}: read, taken off and put back", () => WallAsSaved(Path.Combine(more, name), name, pier));

        // Every other steel, composite beam, composite column and wall code ETABS has an overwrite table of, one save each (2026-12-24).
        // AISC 360-22's steel and composite beams are not here: ETABS's own table took none of what it was sent (OW21, OW22).
        foreach (var (name, table, count, code) in new[]
        {
            ("OW33", "Steel Frame", 30, "AISC 360-05"), ("OW27", "Steel Frame", 30, "AISC 360-10"), ("OW62", "Steel Frame", 30, "KBC 2016"), ("OW39", "Steel Frame", 40, "EN 1993-1-1-2005"), ("OW44", "Steel Frame", 20, "BS 5950-2000"),
            ("OW49", "Steel Frame", 28, "CSA S16-19"), ("OW54", "Steel Frame", 30, "AS 4100-2020"), ("OW58", "Steel Frame", 28, "IS 800-2007"), ("OW63", "Steel Frame", 30, "NZS 3404-1997"), ("OW64", "Steel Frame", 20, "SP 16-13330-2017"),
            ("OW65", "Steel Frame", 16, "AISC ASD 89"), ("OW66", "Steel Frame", 18, "AISC LRFD 93"), ("OW67", "Steel Frame", 35, " Italian NTC 2018"), ("OW68", "Steel Frame", 40, "EN 1993-1-1-2022"), ("OW69", "Steel Frame", 30, "KDS 14 31 00 : 2022"),
            ("OW40", "Composite Beam", 18, "BS 5950-1990"), ("OW28", "Composite Beam", 18, "AISC 360-10"), ("OW34", "Composite Beam", 18, "AISC 360-05"), ("OW45", "Composite Beam", 18, "CSA S16-19"), ("OW50", "Composite Beam", 18, "Eurocode 4-2004"),
            ("OW23", "Composite Column", 20, "AISC 360-22"), ("OW29", "Composite Column", 20, "AISC 360-10"), ("OW35", "Composite Column", 25, "CSA S16-19"), ("OW41", "Composite Column", 14, "Eurocode 4-2004"), ("OW46", "Composite Column", 14, "Chinese 2010"), ("OW51", "Composite Column", 13, "IS 11384:2022"),
        })
            if (File.Exists(Path.Combine(more, name, name + ".EDB")))
                yield return ($"edb save: {table} design overwrites of {code.Trim()} as ETABS saved {name}: read, taken off and put back", () => AsSaved(Path.Combine(more, name), name, table, count, code));

        // Every overwrite and its code that no save of ETABS's shows with a value (Ahmed 2026-12-24, nothing left open): each is written
        // at the place found for it, read back the same, said to be not proven, and gone when it is taken off again.
        foreach (var (name, kind, code, prefix, count) in new[]
        {
            ("PREFS/PR11", "concrete", "Chinese 2010", "Concrete Beam Overwrites - ", 10), ("PREFS/PR11", "concrete", "Chinese 2010", "Concrete Column Overwrites - ", 9),
            ("PREFS2/OW00", "steel", "Chinese 2018", "Steel Frame Design Overwrites - ", 20), // SP 16, EN 1993, Italian NTC and IS 800 have none left (2026-12-31)
            ("PREFS2/OW01", "composite", "AISC 360-22", "Composite Beam Design Overwrites - ", 2), ("PREFS2/OW01", "composite", "Chinese 2018", "Composite Beam Design Overwrites - ", 3), ("PREFS2/OW41", "composite_column", "Eurocode 4-2004", "Composite Column Design Overwrites - ", 2),
            ("PREFSOV/OV00", "shear_wall", "Chinese 2010", "Shear Wall Pier Design Overwrites - ", 7), ("PREFSOV/OV00", "shear_wall", "ACI 318-19", "Shear Wall Pier Design Overwrites - AISC 360-22 Composite", 7), ("PREFS2/OW04", "shear_wall", "Chinese 2010", "Shear Wall Spandrel Design Overwrites - ", 3),
        })
        {
            var source = Path.Combine(Path.GetDirectoryName(saves)!, name.Replace('/', Path.DirectorySeparatorChar), name[(name.IndexOf('/') + 1)..] + ".EDB");
            if (File.Exists(source))
                yield return ($"edb save: every {prefix.TrimEnd(' ', '-').ToLowerInvariant()} item no save shows is written under {code}, read back and taken off", () => NotSeen(source, kind, code, prefix, count));
        }

        // Model-C's piers: 34 with bars 20 and 14 left to be checked and 3 with bars 12 designed, as ETABS's own table and .e2k of them say.
        var samples = Path.GetFullPath(Path.Combine(folder, "..", "..", "edb-older-versions", "samples"));
        var a36 = Path.Combine(samples, "edits4", "a36", "421-EQZ-ASCE710.EDB");
        static List<Dictionary<string, string>> Piers(StructuralModel m) => m.DefinitionTables!.Single(t => t.Key.StartsWith("Shear Wall Pier Design Overwrites", StringComparison.Ordinal)).Value;
        static string Line(Dictionary<string, string> r) => string.Join("; ", r.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value));
        if (File.Exists(a36))
            yield return ("edb save: a pier's section type, bars and Design or Check are read as ETABS shows them (Model-C)", () =>
            {
                var rows = Piers(EdbSave.Open(a36));
                Check(rows.Count == 37 && rows.All(r => r["PierSecType"] == "Uniform Reinforcing Section" && r["ClearCover"] == "0.025"), $"{rows.Count} rows: {Line(rows[0])}");
                Check(rows.Count(r => r["EndBar"] == "20" && r["EdgeBar"] == "14" && r["EdgeBarSpc"] == "0.15" && !r.ContainsKey("DesignCheck")) == 34
                    && rows.Count(r => r["EndBar"] == "12" && r["EdgeBar"] == "12" && r["EdgeBarSpc"] == "0.25" && r["DesignCheck"] == "Design") == 3, "the bars ETABS's table has: " + Line(rows[0]));
            });
        // The run copy's piers, one with an LLRF of its own (J05): another one given bars alone becomes the user's Uniform pier, then every
        // item; and what cannot be written is refused by its name.
        var j05 = Path.Combine(samples, "defs-J", "J05-pier-llrf.EDB");
        if (File.Exists(j05))
            yield return ("edb save: a pier's section type, bars, Design or Check, sizes and steel limits are written (J05)", () =>
            {
                var model = EdbSave.Open(j05);
                var had = Line(Piers(model).Single());
                var pier = new Dictionary<string, string> { ["Pier"] = "W9", ["Story"] = "LVL 05-TOC", ["EndBar"] = "20" };
                Piers(model).Add(pier);
                var (first, second) = (Path.Combine(Path.GetTempPath(), "cpm-pier-1.EDB"), Path.Combine(Path.GetTempPath(), "cpm-pier-2.EDB"));
                Dictionary<string, string> Mine(StructuralModel m) => Piers(m).Single(r => r["Pier"] == "W9");
                var r = EdbSave.Save(j05, model, first);
                Check(r.Refused.Count == 0, "one bar: " + string.Join("; ", r.Refused));
                model = EdbSave.Open(first);
                Check(Line(Mine(model)) is "ClearCover=0.03; DesignCheck=Design; DoDesign=Yes; EdgeBar=16; EdgeBarSpc=0.2; EndBar=20; Pier=W9; PierSecType=Uniform Reinforcing Section; Story=LVL 05-TOC" or
                    "ClearCover=0.03; DesignCheck=Design; EdgeBar=16; EdgeBarSpc=0.2; EndBar=20; Pier=W9; PierSecType=Uniform Reinforcing Section; Story=LVL 05-TOC", "one bar: " + Line(Mine(model)));

                foreach (var (k, v) in new[] { ("EndBar", "25"), ("EdgeBar", "14"), ("EdgeBarSpc", "0.15"), ("ClearCover", "0.04"), ("DesignCheck", "Check"), ("PierSecType", "Simplified C and T"), ("PTMax", "0.05"), ("PCMax", "0.03"), ("LLRF", "0.8") }) Mine(model)[k] = v;
                var sizes = new[] { "ThkBot", "LenBot", "DB1LBot", "DB2LBot", "DB1RBot", "DB2RBot", "ThkTop", "LenTop", "DB1LTop", "DB2LTop", "DB1RTop", "DB2RTop" };
                for (var i = 0; i < sizes.Length; i++) Mine(model)[sizes[i]] = "0." + (301 + 2 * i);
                // Check is 0 in the file, which ETABS's own table shows as Program Determined (SV-pier-check, 2026-12-31).
                var given = Line(Mine(model).Where(x => x.Key != "DesignCheck").ToDictionary());
                r = EdbSave.Save(first, model, second);
                Check(r.Refused.Count == 0, "every item: " + string.Join("; ", r.Refused));
                model = EdbSave.Open(second);
                Check(Line(Mine(model)) == given, $"read back {Line(Mine(model))}, given {given}");
                Check(Line(Piers(model).Single(x => x["Pier"] != "W9")) == had, "the other pier keeps its own");
                var w = ProgramModel.Open(second).Section(8).All("WallOverwrite").Single(x => x.Items![24].Number == -2).Items!;
                Check(w[69].Number == -10 && w[70].Number == -5 && w[27].Number == 0 && w[71].Double == -0.15 && w[54].Double == -0.301 && w[65].Double == -0.323 && w[67].Double == -0.05, $"the places: {w[69].Number} {w[70].Number} {w[27].Number} {w[54].Double}");

                (Mine(model)["PierSecType"], Piers(model).Single(x => x["Pier"] != "W9")["EndBar"]) = ("General Reinforcing Section", "99");
                Piers(model).Add(new() { ["Pier"] = "W9", ["Story"] = "ROOF-TOC", ["SDGrade"] = "Grade I" });
                var no = EdbSave.Save(second, model, first).Refused;
                Check(no.Count == 3 && new[] { "General Reinforcing Section", "EndBar 99", "SDGrade Grade I" }.All(x => no.Any(n => n.Contains(x, StringComparison.Ordinal))), "each refused by its name: " + string.Join("; ", no));

                Piers(model).RemoveAll(x => x["Pier"] == "W9");
                Piers(model)[0].Remove("EndBar");
                r = EdbSave.Save(second, model, first);
                Check(r.Refused.Count == 0, "taken off: " + string.Join("; ", r.Refused));
                Check(Line(Piers(EdbSave.Open(first)).Single()) == had, "only the pier with an LLRF is left");
                File.Delete(first); File.Delete(second);
            });

        // A spandrel ETABS has worked out but nobody has overwritten (E1), given every item: the record OW04 has.
        var e1 = Path.GetFullPath(Path.Combine(saves, "..", "..", "..", "..", "tonight", "results", "E1", "E1.EDB"));
        if (File.Exists(e1) && File.Exists(Path.Combine(more, "OW04", "OW04.EDB")))
            yield return ("edb save: a spandrel's first design overwrites are written as ETABS writes them (OW04)", () =>
            {
                const string table = "Shear Wall Spandrel Design Overwrites - ACI 318-19";
                var (etabs, output) = (Path.Combine(more, "OW04", "OW04.EDB"), Path.Combine(Path.GetTempPath(), "cpm-overwrites-spandrel.EDB"));
                var row = EdbSave.Open(etabs).DefinitionTables![table].Single();
                var model = EdbSave.Open(e1);
                Check(model.DefinitionTables?.ContainsKey(table) != true, "E1 has no spandrel overwrite");
                (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = [row];
                var r = EdbSave.Save(e1, model, output);
                Check(r.Refused.Count == 0, string.Join("; ", r.Refused));
                var ours = ProgramModel.Open(output).Section(8).All("SpandrelOverwrite").Single(x => x.Field("LLRF")!.Double < 0);
                var theirs = ProgramModel.Open(etabs).Section(8).All("SpandrelOverwrite").Single(x => x.Field("LLRF")!.Double < 0);
                // The same whole numbers and bytes; a length the same to its fifteenth figure (521.92 is 521.9200000000001 in the save).
                static bool Alike(Value x, Value y) => x.Kind == RecordLayouts.Kind.Double ? Math.Abs(x.Double - y.Double) <= 1e-12 * Math.Abs(y.Double) : x.Number == y.Number && Convert.ToHexString(x.Bytes) == Convert.ToHexString(y.Bytes);
                var at = Enumerable.Range(0, theirs.Items!.Count).Where(k => theirs.Items[k] != theirs.Field("Name") && theirs.Items[k] != theirs.Field("Colour") && !Alike(ours.Items![k], theirs.Items[k])).ToList();
                Check(at.Count == 0, "fields other than OW04's: " + string.Join(", ", at));
                File.Delete(output);
            });

        foreach (var name in new[] { "OW04", "OW11", "OW18" })
            if (File.Exists(Path.Combine(more, name, name + ".EDB")))
                yield return ($"edb save: strip design overwrites with user specified covers as ETABS saved {name}: read, taken off and put back", () =>
                {
                    var source = Path.Combine(more, name, name + ".EDB");
                    static string LineOf(StructuralModel m) => m.Passthrough.Concat(m.UnparsedLines.Select(u => new RawSection { Heading = u.Key, Lines = u.Value })).SelectMany(x => x.Lines).First(l => l.Contains("SLABSTRIPDESIGNOVERWRITES", StringComparison.Ordinal));
                    static string Words(string l) => Regex.Replace(l.Trim(), "\\s+", " ");
                    var model = EdbSave.Open(source);
                    Check(Words(LineOf(model)) == Words(File.ReadLines(Path.Combine(more, name, name + ".e2k")).First(l => l.Contains("SLABSTRIPDESIGNOVERWRITES", StringComparison.Ordinal))), LineOf(model));
                    var s = SlabDefs.Strips(model).Single(x => x.Covers is not null);
                    void Put(StructuralModel m, (double, double)? covers) => SlabDefs.SetStrip(m, s.Name, s.Story, s.Layer, s.Plan, s.WidthLeft, s.WidthRight, s.DesignType, s.Design, s.IgnorePT, s.RebarMaterial, s.Llrf, s.EndLeft, s.EndRight, covers);
                    var (off, on) = (Path.Combine(Path.GetTempPath(), $"cpm-strip-{name}-off.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-strip-{name}-on.EDB"));
                    Put(model, null);
                    var r = EdbSave.Save(source, model, off);
                    Check(r.Refused.Count == 0, "covers from the preferences: " + string.Join("; ", r.Refused));
                    var bare = EdbSave.Open(off);
                    Check(LineOf(bare).Contains("\"Preferences\"", StringComparison.Ordinal), LineOf(bare));
                    Put(bare, s.Covers);
                    r = EdbSave.Save(off, bare, on);
                    Check(r.Refused.Count == 0, "covers of the user's: " + string.Join("; ", r.Refused));
                    var differ = ProgramFileDiff.Of(ProgramModel.Open(on), ProgramModel.Open(source), new HashSet<int> { 9, 11 }).Where(d => d.Path.Contains("StressCheck", StringComparison.Ordinal)).ToList();
                    Check(differ.Count == 0, "ETABS's own strip: " + string.Join("; ", differ.Take(6).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
                    File.Delete(off); File.Delete(on);
                });

        yield return ("edb save: a design overwrite no save has shown is refused by its name, and one inferred is said to be not proven", () =>
        {
            var source = Path.Combine(saves, "PR00", "PR00.EDB");
            var output = Path.Combine(Path.GetTempPath(), "cpm-overwrites-refused.EDB");
            var model = EdbSave.Open(source);
            var beam = model.LineAssigns.First(a => RowOf(a, "Concrete Beam").Count > 0);
            RowOf(beam, "Concrete Beam")["DesignSect"] = "NO SUCH SECTION";
            var r = EdbSave.Save(source, model, output);
            Check(r.Refused.Any(x => x.Contains("DesignSect", StringComparison.Ordinal)), string.Join("; ", r.Refused.Concat(r.Edits)));
            RowOf(beam, "Concrete Beam").Remove("DesignSect");
            var slab = model.AreaAssigns.First(x => RowOf(x, ProgramForms.SlabOverwrites).Count > 0);
            var material = model.Materials.First(x => x.Name != RowOf(slab, ProgramForms.SlabOverwrites).GetValueOrDefault("RebarMat")).Name;
            RowOf(slab, ProgramForms.SlabOverwrites)["RebarMat"] = material;
            r = EdbSave.Save(source, model, output);
            Check(r.Refused.Count == 0 && (r.Unproven ?? []).Any(x => x.Contains("rebar material", StringComparison.Ordinal)), string.Join("; ", r.Refused.Concat(r.Edits)) + " / " + string.Join("; ", (r.Unproven ?? [])));
            Check(RowOf(EdbSave.Open(output).AreaAssigns.Single(x => x.Label == slab.Label && x.Story == slab.Story), ProgramForms.SlabOverwrites)["RebarMat"] == material, "read back");
            File.Delete(output);
        });
    }

    static void NotSeen(string source, string kind, string code, string prefix, int count)
    {
        var (wall, column) = (kind == "shear_wall", prefix.Contains("Column", StringComparison.Ordinal));
        var work = Path.Combine(Path.GetTempPath(), $"cpm-notseen-{Guid.NewGuid():N}.EDB");
        var model = EdbSave.Open(source);
        ProgramForms.SetCode(model, kind, code);
        var table = prefix.EndsWith("Composite", StringComparison.Ordinal) ? prefix : ProgramForms.OverwriteTables("etabs", kind, ProgramForms.Code(model, kind)).First(t => t.StartsWith(prefix, StringComparison.Ordinal));
        var pier = prefix.Contains("Pier", StringComparison.Ordinal);
        // The decks, bars, plates and limits have rules of their own beside other items; their tests are the ones above.
        string[] other = ["za", "zs", "PlWidth", "PlThick", "CoverPlate", "BeamSpacing", "MaxStudsPerRow", "MaxDepth", "MinDepth", "MaxWidth", "MinWidth", "DeckLeft", "DeckRight", "DeckDirLeft", "DeckDirRight", "LBarTop", "LBarBot", "RebarTop", "RebarBot", "Rolled", "ConsRebar"];
        var items = EdbModel.NotProvenOverwrites(table).Where(x => !other.Contains(x.Key)).Select((x, i) => (x.Key, x.Said, Value: x.Choices.Length > 0 ? x.Choices[^1] is "No" ? "Yes" : x.Choices[^1] : x.Whole ? "45" : N(1.25 + i / 100.0))).ToList();
        Check(items.Count >= count, $"{items.Count} items no save shows in {table}: {string.Join(", ", items.Select(i => i.Key))}");
        Assign? At(StructuralModel m) => wall ? null : m.LineAssigns.First(a => a.Tables?.Keys.Any(t => t.StartsWith(prefix, StringComparison.Ordinal)) == true || kind == "concrete" && m.Line(a.Label)?.Kind == (column ? LineKind.Column : LineKind.Beam));
        var on = At(model) as LineAssign;
        var labelled = pier ? "Pier" : "Spandrel";
        var first = wall ? model.DefinitionTables!.First(t => t.Key.StartsWith($"Shear Wall {labelled} Design Overwrites", StringComparison.Ordinal)).Value[0] : null;
        Dictionary<string, string> Row(StructuralModel m) => (wall ? m.DefinitionTables?.GetValueOrDefault(table)?.Find(r => r[labelled] == first![labelled] && r["Story"] == first["Story"])
            : m.LineAssigns.First(a => a.Label == on!.Label && a.Story == on.Story).Tables?.GetValueOrDefault(table)?.FirstOrDefault()) ?? [];
        void Put(StructuralModel m, IEnumerable<(string Key, string Value)> values)
        {
            var row = values.ToDictionary(v => v.Key, v => v.Value);
            if (!wall) { AssignTables.Set(m.LineAssigns.First(a => a.Label == on!.Label && a.Story == on.Story), new Dictionary<string, List<Dictionary<string, string>>> { [table] = row.Count == 0 ? [] : [row] }); return; }
            var rows = m.DefinitionTables![table] = (m.DefinitionTables.GetValueOrDefault(table) ?? []).Where(r => !(r[labelled] == first![labelled] && r["Story"] == first["Story"])).ToList();
            if (row.Count > 0) { row[labelled] = first![labelled]; row["Story"] = first["Story"]; rows.Add(row); }
        }
        Put(model, items.Select(i => (i.Key, i.Value)));
        var r = EdbSave.Save(source, model, work);
        Check(r.Written && r.Refused.Count == 0, $"refused: {string.Join("; ", r.Refused.Take(5))}");
        var unsaid = items.Where(i => !r.Unproven!.Any(u => u.Contains(i.Said, StringComparison.Ordinal))).Select(i => i.Key).ToList();
        Check(unsaid.Count == 0, $"not said to be not proven: {string.Join(", ", unsaid)}");
        var back = EdbSave.Open(work);
        var (now, wrong) = (Row(back), new List<string>());
        foreach (var (key, _, value) in items) if (now.GetValueOrDefault(key) != value) wrong.Add($"{key} {value} reads back {now.GetValueOrDefault(key) ?? "nothing"}");
        Check(wrong.Count == 0, string.Join("; ", wrong));
        Put(back, []);
        r = EdbSave.Save(work, back, work + ".off");
        Check(r.Written && r.Refused.Count == 0, $"taken off, refused: {string.Join("; ", r.Refused.Take(5))}");
        now = Row(EdbSave.Open(work + ".off"));
        Check(!items.Any(i => now.ContainsKey(i.Key)), $"left after it was taken off: {string.Join(", ", items.Where(i => now.ContainsKey(i.Key)).Select(i => i.Key))}");
        File.Delete(work); File.Delete(work + ".off");
    }

    static string N(double d) => d.ToString("G15", System.Globalization.CultureInfo.InvariantCulture);
}
