using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The program file each program's new model is saved from (Ahmed 2026-12-07: "when I am creating a model it does not save
/// as edb sdb or fdb"). The writers only change a program file, and they make a new object by copying one of the file's own
/// records, so an empty file cannot be the start. A new model is written into a copy of a small generic model the program
/// saved itself: the same save deletes that model's own objects and adds the Engine's, each an edit the writer proves,
/// exactly as for a file opened from the program. The new model starts from that file's own definitions (materials,
/// sections, patterns, cases, preferences), so nothing of them has to be made from nothing (Ehab 2026-12-07).
/// The file is the program's own save, never written from memory, and one of each ships with the Engine (Seeds), with its log, title and
/// PC name taken out: SAFE 20.1's save of SAFE's own verification example (2026-12-23), ETABS 23.2's of the field test's 00-base sample
/// (a 6 m grid, two 3 m stories) and SAP2000 26.3's of a new model with one frame and one area drawn (2027-01-01; till 0.5.0 these two
/// were missing and a new model's .EDB and .SDB were refused). The engineer's own in <see cref="Folder"/> (blank-etabs.EDB,
/// blank-sap2000.SDB, blank-safe.FDB) is taken before it.
/// </summary>
public static class BlankFiles
{
    /// <summary>The program file's extension for a model's program ("etabs" or "", "sap2000", "safe").</summary>
    public static string Extension(string target) => target switch { "sap2000" => ".sdb", "safe" => ".fdb", _ => ".edb" };

    /// <summary>Where the programs' generic saves are looked for: CPM_BLANK_FILES when set, else
    /// %LOCALAPPDATA%\CsiProMax\New model files.</summary>
    public static string Folder { get; set; } = Environment.GetEnvironmentVariable("CPM_BLANK_FILES") is { Length: > 0 } set ? set
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CsiProMax", "New model files");

    /// <summary>The file name the program's generic save has in <see cref="Folder"/>.</summary>
    public static string FileName(string target) => target switch { "sap2000" => "blank-sap2000.SDB", "safe" => "blank-safe.FDB", _ => "blank-etabs.EDB" };

    /// <summary>The program's own generic save a new model is written from, or null when CSI ProMax has none.</summary>
    public static byte[]? For(string target)
    {
        // The file's name in any case (Windows does not tell them apart; Linux does).
        var file = Directory.Exists(Folder)
            ? Directory.EnumerateFiles(Folder).FirstOrDefault(f => Path.GetFileName(f).Equals(FileName(target), StringComparison.OrdinalIgnoreCase))
            : null;
        if (file is null)
        {
            return Shipped(target);
        }
        try
        {
            var bytes = File.ReadAllBytes(file);
            // Only the program's own file: another program's, or a file that is not one, is not a start.
            var read = ProgramFile.Read(bytes);
            var program = target switch { "sap2000" => "SAP2000", "safe" => "SAFE", _ => "ETABS" };
            return read.Program.StartsWith(program, StringComparison.Ordinal) ? bytes : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
    }

    /// <summary>The file that ships with the Engine (Seeds/blank-etabs.edb, blank-sap2000.sdb and blank-safe.fdb; how each was made:
    /// NewModelFileTests.Make and SafeBlankTests.Make).</summary>
    internal static byte[]? Shipped(string target)
    {
        using var stream = typeof(BlankFiles).Assembly.GetManifestResourceStream(target switch { "sap2000" => "blank-sap2000.sdb", "safe" => "blank-safe.fdb", _ => "blank-etabs.edb" });
        if (stream is null) return null;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>The shipped file, when a save into <paramref name="source"/> stopped because that file has no record of a kind to copy
    /// and the same version of the program saved both: a model saved with no beam takes its first one later as it would have in its
    /// first save (2027-01-01). Null otherwise.</summary>
    internal static byte[]? Firsts(string source, IReadOnlyList<string> refused)
    {
        if (!refused.Any(r => r.Contains("has nothing to copy for", StringComparison.Ordinal))) return null;
        var model = ProgramModel.Open(source);
        var later = Safe227Records.Is(model.File.Program, model.Version); // SAFE 22 and 23 keep ETABS 23.2's records, and no such SAFE file ships (2027-01-02)
        var target = later ? "etabs" : model.File.Program.StartsWith("SAFE", StringComparison.Ordinal) ? "safe" : model.File.Program.StartsWith("SAP2000", StringComparison.Ordinal) ? "sap2000" : "etabs";
        // An older SAP2000 file is changed with 26.3's records, and written in its own version's (SapOlderRecords).
        return Shipped(target) is { } bytes && ProgramModel.Open(ProgramFile.Read(bytes)) is var start && (later || start.File.Program == model.File.Program) && (later || start.Version == model.Version || start.Version == SdbEdits.ProvenVersion && SapOlderRecords.Is(model.File.Program, model.Version) || SafeVersions.Is20(start.File) && SafeVersions.Is20(model.File)) ? bytes : null;
    }

    /// <summary>
    /// A new, empty model for <paramref name="target"/> with the definitions of the program's own file it saves into (null
    /// when CSI ProMax has no such file): the file's model with every object, load on an object, story above the base and
    /// grid line taken away, as the Engine's own new model has none. Saved, the file's objects, stories and grids are
    /// deleted and the Engine's put in their place.
    /// </summary>
    public static StructuralModel? NewModel(string target, string title)
    {
        if (For(target) is not { } bytes) return null;
        var file = ProgramFile.Read(bytes);
        var m = target == "sap2000" ? SdbModel.Read(file, title) : EdbModel.Read(file);
        m.Target = target is "" ? "etabs" : target;
        if (m.Target != "sap2000")
        {
            var records = ProgramModel.Open(file);
            if (m.Target == "etabs") RunCases.SetNotRun(m, EdbEdits.CasesNotRun(records));
            EdbSave.TakeAutoSelect(m, records); // as File > Open reads them (2026-12-23)
            EdbSave.TakeJoistCode(m, records); // the same: a new model says the joist code its file has
        }
        Empty(m, title);
        return m;
    }

    /// <summary>
    /// What a new SAFE model starts from (Ahmed 2026-12-23: a new SAFE model saves as .FDB): the definitions of the file it
    /// saves into, in the Engine's kN and m, with the Engine's own default materials beside them, which the templates and
    /// tools use. No story, grid or object. Null when there is no such file.
    /// </summary>
    public static StructuralModel? SafeStart(string title, double baseElevation = 0)
    {
        if (NewModel("safe", title) is not { } file) return null;
        var own = ModelEdit.New(title, baseElevation);
        var m = ModelUnits.Convert(file, own.Units);
        m.Target = "safe";
        m.Stories = own.Stories; m.Grids.Clear();
        m.Materials.AddRange(own.Materials.Where(x => !m.Materials.Exists(y => y.Name == x.Name)));
        return m;
    }

    /// <summary>Takes every object, load on an object, story above the base and grid line out of a model (SAFE's: its
    /// objects only), keeping its definitions.</summary>
    public static void Empty(StructuralModel m, string title)
    {
        m.Title = title;
        // SAFE's model is one level, and SAFE 20.1's own saves show no story or grid change yet: a new SAFE model keeps its
        // file's level and grid, and a change to them is refused by name at the save.
        // SAP2000's levels are its file's joint levels and Z grid lines (00-base has no grid lines, so a new story there
        // is a Z grid line SAP2000's file has none to copy): a new SAP2000 model keeps its file's levels too.
        if (m.Target is "etabs" or "")
        {
            var bottom = m.Stories.Count > 0 ? m.Stories[0] : new Story { Name = "Base" };
            m.Stories = [new Story { Name = bottom.Name, Elevation = bottom.Elevation }];
            m.Grids.Clear();
        }
        NoObjects(m);
        // The rectangles and the combination the shipped SAP2000 file has only to be copied by the writer, and the links of its one
        // drawn object: SAP2000's own new model has FSEC1 alone.
        static bool IsSpare(string? name) => name?.StartsWith(Spare, StringComparison.Ordinal) == true;
        m.Combos.RemoveAll(c => IsSpare(c.Name));
        m.FrameSections.RemoveAll(x => IsSpare(x.Name));
        foreach (var tables in new[] { m.Kept, m.DefinitionTables })
            foreach (var key in tables?.Keys.ToList() ?? [])
                if (tables![key].RemoveAll(r => IsSpare(r.GetValueOrDefault("SectionName")) || IsSpare(r.GetValueOrDefault("Link"))) > 0 && tables[key].Count == 0) tables.Remove(key);
    }

    /// <summary>
    /// Gives a model not started from the program's own file (a template with definitions of its own, a model made from a text
    /// file) what that file has and the model says nothing of: whole tables and sections of the text, such as the analysis
    /// options, colours and preferences. Nothing the model has is changed.
    /// </summary>
    public static void TakeMissing(StructuralModel m, StructuralModel file)
    {
        static Dictionary<string, List<Dictionary<string, string>>>? With(Dictionary<string, List<Dictionary<string, string>>>? mine, Dictionary<string, List<Dictionary<string, string>>>? held)
        {
            foreach (var (key, rows) in held ?? [])
                (mine ??= new(StringComparer.OrdinalIgnoreCase)).TryAdd(key, rows.Select(r => new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase)).ToList());
            return mine;
        }
        (m.Kept, m.DefinitionTables) = (With(m.Kept, file.Kept), With(m.DefinitionTables, file.DefinitionTables));
        // A row of a section the model does not have is not its.
        var sections = m.FrameSections.Select(x => x.Name).Concat(m.ShellSections.Select(x => x.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var tables in new[] { m.Kept, m.DefinitionTables })
            foreach (var key in tables?.Keys.Where(k => k.Contains("Section Prop", StringComparison.OrdinalIgnoreCase)).ToList() ?? [])
                if (tables![key].RemoveAll(r => (r.GetValueOrDefault("SectionName") ?? r.GetValueOrDefault("Section")) is { } own && !sections.Contains(own)) > 0 && tables[key].Count == 0) tables.Remove(key);
        m.Materials.AddRange(file.Materials.Where(f => !m.Materials.Exists(x => x.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase)))); // the file's cable, solid and links name them
        foreach (var x in m.Materials)
            if (file.Materials.Find(f => f.Name.Equals(x.Name, StringComparison.OrdinalIgnoreCase)) is { Tables: { } held }) x.Tables = With(x.Tables, held);
        foreach (var p in file.Passthrough) if (!m.Passthrough.Exists(x => x.Heading == p.Heading)) m.Passthrough.Add(p);
        // A function the file has in other letters (UNIFPSD, the template's UnifPSD) is one function: the file's is kept, as the reader keeps it.
        var named = SapFunctions.Tables.Keys.SelectMany(t => m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
        foreach (var f in AnalysisDefs.ListFunctions(m).Where(f => !named.Contains(f.Name) && named.Any(n => n.Equals(f.Name, StringComparison.OrdinalIgnoreCase))))
            AnalysisDefs.DeleteFunction(m, f.Name, sapRows: false);
    }

    /// <summary>What the names of the shipped file's spare sections and combination start with.</summary>
    const string Spare = "~";

    /// <summary>Leaves the first X and the first Y grid line of each system: no SAP2000 save shows the last one deleted, so a
    /// file started from another keeps those two (2026-12-23, docs/NOT-PROVEN.md).</summary>
    public static void FirstGrids(StructuralModel m) => m.Grids = [.. m.Grids.GroupBy(g => (g.System, g.Direction)).Select(g => g.First())];

    /// <summary>
    /// The first of the two writes of a new model's save: the program's generic file's own model (<paramref name="file"/>)
    /// with every object and load on an object taken out, so the file's objects are gone before the Engine's go in under
    /// the same labels (the file's slab F1 was otherwise read as the Engine's F1 changed, Ehab 2026-12-07). Its stories are
    /// made as many as the Engine's (<paramref name="engine"/>): the Engine's extra ones added on top, or the file's top
    /// ones deleted, each as the program saved such an edit, so the second write is the stories renamed in place and given
    /// the Engine's heights (ETABS and SAFE, whose New Model has a story above the datum: SAP2000's file has no stories).
    /// </summary>
    public static StructuralModel FirstWrite(StructuralModel file, StructuralModel engine)
    {
        NoObjects(file);
        if (file.Target is "etabs" or "safe" or "" && engine.Target is "etabs" or "safe" or "" && engine.Stories.Count >= 2 && file.Stories.Count >= 2)
        {
            if (engine.Stories.Count > file.Stories.Count)
                foreach (var st in engine.Stories.Skip(file.Stories.Count))
                {
                    // An Engine's name the file already has at another place gets the file's next free name for now; the
                    // second write renames it.
                    var name = st.Name;
                    for (var k = 1; file.Stories.Exists(x => x.Name == name); k++) name = "Story" + (file.Stories.Count + k);
                    file.Stories.Add(new Story { Name = name, Height = st.Height });
                }
            else if (engine.Stories.Count < file.Stories.Count)
            {
                file.Stories.RemoveRange(engine.Stories.Count, file.Stories.Count - engine.Stories.Count);
                // A story similar to one gone (00-base's Story1, to Story2) is similar to none, as the program leaves it.
                foreach (var s in file.Stories.Where(s => StoryGridOptions.SimilarTo(s) is { } like && !file.Stories.Exists(x => x.Name == like))) StoryGridOptions.SetMaster(s, StoryGridOptions.IsMaster(s), null);
            }
        }
        return file;
    }

    /// <summary>
    /// Whether a story of the new model has the name the start file gives another place (SAFE's New Model with Model Datum
    /// Name "Ground" and Name of Story Above "Story1", the file's name for the datum): the writer reads that as stories
    /// reordered, so the file's stories get names of their own first, in a write between the two. Changes <paramref name="file"/>.
    /// </summary>
    public static bool FreeStoryNames(StructuralModel file, StructuralModel engine)
    {
        var n = file.Stories.Count;
        if (n != engine.Stories.Count || !Enumerable.Range(0, n).Any(i => file.Stories[i].Name != engine.Stories[i].Name && (file.Stories.Exists(x => x.Name == engine.Stories[i].Name) || engine.Stories.Exists(x => x.Name == file.Stories[i].Name)))) return false;
        for (var i = 0; i < n; i++)
        {
            var name = "Level " + i;
            while (file.Stories.Exists(x => x.Name == name) || engine.Stories.Exists(x => x.Name == name)) name += "*";
            Rename(file, i, name);
        }
        return true;
    }

    /// <summary>Renames a story of a model with no objects: only another story's "similar to" can name it.</summary>
    private static void Rename(StructuralModel m, int at, string name)
    {
        var old = m.Stories[at].Name;
        m.Stories[at].Name = name;
        foreach (var s in m.Stories.Where(s => StoryGridOptions.SimilarTo(s) == old)) StoryGridOptions.SetMaster(s, StoryGridOptions.IsMaster(s), name);
    }

    /// <summary>
    /// The master story and "similar to" of each story the second write renames in place (<paramref name="file"/>'s,
    /// once its stories are as many as the Engine's), given to the Engine's story at the same place where the Engine set
    /// neither: the generic file's stories keep them through a rename (00-base: Story2 master, Story1 similar to it), as
    /// a new model of the program's own has them, and the writer has no edit for them. A story set in the Engine is left
    /// as it is, so a different setting is still refused by name at the save (Ehab 2026-12-07).
    /// </summary>
    public static void StoryOptions(StructuralModel file, StructuralModel engine)
    {
        if (file.Stories.Count != engine.Stories.Count) return;
        var names = file.Stories.Select((s, i) => (s.Name, engine.Stories[i].Name)).ToDictionary(x => x.Item1, x => x.Item2, StringComparer.Ordinal);
        for (var i = 1; i < engine.Stories.Count; i++)
        {
            var (mine, theirs) = (engine.Stories[i], file.Stories[i]);
            if (StoryGridOptions.Get(mine.Extra, "MASTERSTORY") is not null || StoryGridOptions.Get(mine.Extra, "SIMILARTO") is not null) continue;
            var similar = StoryGridOptions.SimilarTo(theirs) is { } sim ? names.GetValueOrDefault(sim, sim) : null;
            if (StoryGridOptions.IsMaster(theirs) || similar is not null) StoryGridOptions.SetMaster(mine, StoryGridOptions.IsMaster(theirs), similar);
        }
    }

    /// <summary>Takes every object and load on an object out of a model, keeping its stories, grids and definitions, and
    /// every row of the program's own tables that belongs to an object (a SAP2000 frame's design procedure, auto mesh and
    /// load transfer rows) or to a design strip on one (SAFE).</summary>
    public static void NoObjects(StructuralModel m)
    {
        var (frames, areas, joints) = (m.Lines.Select(x => x.Label).ToHashSet(StringComparer.Ordinal), m.Areas.Select(x => x.Label).ToHashSet(StringComparer.Ordinal), m.Points.Select(x => x.Name).ToHashSet(StringComparer.Ordinal));
        var links = (m.Links ?? []).Select(x => x.Label).ToHashSet(StringComparer.Ordinal);
        // SAP2000's cables, tendons, solids and links are rows of its own tables.
        if (m.Target == "sap2000")
            foreach (var kind in SapOtherObjects.Kinds)
                if (m.Kept?.GetValueOrDefault(SapOtherObjects.KeptKey(SapOtherObjects.Connectivity(kind))) is { Count: > 0 } drawn)
                    SapOtherObjects.Delete(m, kind, drawn.Select(r => r.GetValueOrDefault(char.ToUpperInvariant(kind[0]) + kind[1..]) ?? "").ToHashSet(StringComparer.Ordinal));
        m.Points.Clear(); m.Lines.Clear(); m.Areas.Clear();
        m.PointAssigns.Clear(); m.LineAssigns.Clear(); m.AreaAssigns.Clear();
        m.PointLoads.Clear(); m.LineLoads.Clear(); m.AreaLoads.Clear();
        m.Links = null; m.Curves = null; m.UserMeshes = null;
        // A row is an object's when it names an object and no definition (a section, case, material or mass source).
        string[] definitions = ["SectionName", "Section", "Case", "Name", "Material", "MassSource"];
        bool Objects(Dictionary<string, string> r) => !definitions.Any(r.ContainsKey)
            && (r.TryGetValue("Frame", out var f) && frames.Contains(f) || r.TryGetValue("Area", out var a) && areas.Contains(a)
                || r.TryGetValue("Joint", out var j) && joints.Contains(j) || r.TryGetValue("Link", out var l) && links.Contains(l));
        foreach (var tables in new[] { m.Kept, m.DefinitionTables })
            if (tables is not null)
                foreach (var key in tables.Keys.ToList()) { tables[key].RemoveAll(r => Objects(r) || m.Target == "sap2000" && CsiTables.SourceTables.IsAssignment(key, r.Keys.FirstOrDefault() ?? "")); if (tables[key].Count == 0) tables.Remove(key); }
        if (m.Target == "sap2000")
        {
            // The same in the tables kept beside the model: a group's objects, and the joint or lane a case names (SourceTables.WithoutObjects, 13-new of 2026-12-31).
            foreach (var tables in new[] { m.Kept, m.DefinitionTables })
                foreach (var key in tables?.Keys.ToList() ?? [])
                    if (key.EndsWith("GROUPS 2 - ASSIGNMENTS", StringComparison.OrdinalIgnoreCase) || key.EndsWith("CASE - MOVING LOAD 3 - MULTILANE FACTORS", StringComparison.OrdinalIgnoreCase) || key.EndsWith("CASE - MOVING LOAD 2 - LANES LOADED", StringComparison.OrdinalIgnoreCase)) tables!.Remove(key);
                    else if (key.Contains("CASE - ", StringComparison.OrdinalIgnoreCase)) foreach (var r in tables![key]) r.Remove("MonitorJt");
            // A lane is on frames: it goes with them, and the moving cases keep their vehicles without it.
            if (m.Extras is { } extras) { extras.Lanes.Clear(); foreach (var a in extras.MovingCases.SelectMany(c => c.Assignments)) { a.Lanes.Clear(); a.MaxLoaded = 1; } }
            // A group keeps its name and color but not its objects: a new frame 213 would be in the group the file's own 213 was in.
            foreach (var g in m.Passthrough.Where(x => x.Heading == GroupDefs.Heading))
                g.Lines.RemoveAll(l => E2k.E2kText.Tokenize(l) is { Count: >= 4 } t && t[0] == "GROUP" && t[2] is "POINT" or "LINE" or "AREA" || GroupDefs.IsOther(l));
            if (m.Source is { Original.Length: > 0 } source) CsiTables.SourceTables.WithoutObjects(source);
        }
        foreach (var strip in SlabDefs.Strips(m).Select(x => x.Name).Distinct().ToList()) SlabDefs.DeleteStrip(m, strip);
    }
}
