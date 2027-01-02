using System.Globalization;
using CsiProMax.Checks;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// The Modeler's model: CSI ProMax's own model (the shared core's StructuralModel) behind the same link the tools use
/// on a live ETABS, so the chat builds a model with no ETABS on the PC. It saves ETABS text files (.e2k) that licensed
/// ETABS imports and analyses. It does not run, emulate or unlock ETABS: there is no analysis and no design here.
/// </summary>
public sealed class OfflineEtabs : ICsiLink, CsiProMax.Assistant.Tools.IModelDrawing
{
    public const string NoAnalysis =
        "The Modeler has no ETABS behind it, so it cannot analyse or design. Save the model (save_model), import the .e2k into licensed ETABS (File > Import > ETABS .e2k text file) and run it there.";

    private readonly List<(string Kind, string Name)> _selected = [];

    public OfflineEtabs(StructuralModel? model = null, string path = "")
    {
        Model = model ?? ModelEdit.New("Untitled");
        Path = path;
    }

    public StructuralModel Model { get; private set; }

    /// <summary>The .e2k file the model is saved to ("" until it has been saved or opened).</summary>
    public string Path { get => _path; private set { if (_path == value) return; _path = value; _textWritten = WrittenAt(value); } }
    private string _path = "";
    /// <summary>When the model's own text file was last written, as this window read or wrote it; null when it was not there.</summary>
    private DateTime? _textWritten;

    private static DateTime? WrittenAt(string path)
    {
        try { return path.Length > 0 && File.Exists(path) ? File.GetLastWriteTimeUtc(path) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    /// <summary>A file another Engine window has open is not written over by this one (2027-01-02), unless this one has the same file open too.</summary>
    private void NotOverAnother(string path)
    {
        if (FilePath.Length > 0 && CsiProMax.Host.EngineWindows.Same(System.IO.Path.GetFullPath(FilePath), System.IO.Path.GetFullPath(path))) return;
        if (CsiProMax.Host.EngineWindows.SaveRefused(path) is { } why) throw new EtabsException(why);
    }

    /// <summary>Goes up with every change, so a view of the model knows when to draw again.</summary>
    public int Revision { get; private set; }

    /// <summary>Goes up when another file or a new model takes this one's place: the results held are then of a file that is no longer open (EngineRun.Changed).</summary>
    public int Opens { get; private set; }

    public bool Unsaved { get; private set; }

    /// <summary>Where models go when no folder is given. Tests point it at a folder of their own.</summary>
    public static string DefaultFolder { get; set; } =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CSI ProMax", "Models");

    /// <summary>Another model takes the place of this one, which has changes not saved: the model in its own units, and its file ("" when
    /// it has none). The automatic backup keeps it (AutoSave.Leave; F22 of the full test of 0.5.3, 2027-01-02).</summary>
    internal event Action<StructuralModel, string>? Leaving;

    public void Replace(StructuralModel model, string path)
    {
        if (Unsaved && Leaving is { } leaving && !ReferenceEquals(model, Model)) leaving(ForSave, FilePath);
        _textWritten = WrittenAt(path);
        // What this model still had to say (shown in other units, a change of the chat) comes before the step to the other one.
        if (_history is not null && !_replaced && (_shown || _seen != Revision)) NoteStep("Other change", false);
        Opens++; Model = model; Path = path; _selected.Clear(); Revision++; Unsaved = false; SavedUnits = null; _own = null; ChooseProgram = false; Workspace = null; StartFile = null; _replaced = true;
    }

    // ---- undo and redo: small steps beside a kept copy of the model (ModelHistory; Ahmed 2026-12-31) ----

    private readonly object _stepGate = new();
    private ModelHistory? _history;
    private StructuralModel? _at;
    private int _seen = -1;
    private bool _replaced, _shown;

    /// <summary>
    /// The model's steps, up to date with what the model says now. Its kept copy never changes while it is read, so a view or a
    /// crash backup may be made from it on another thread.
    /// </summary>
    public ModelHistory History { get { lock (_stepGate) { if (_history is null || !Editing && (_seen != Revision || _replaced || _shown)) NoteStep("Other change", false); return _history!; } } }

    /// <summary>A tool is at work on the model (ToolCall): what it has done so far is no step yet, and no view shows half of it.</summary>
    internal bool Editing { get; set; }

    /// <summary>The call at work finishes the step before it (HandModel, "join"): they are undone together.</summary>
    internal bool JoinStep { get; set; }

    /// <summary>The model as it was after the last step, for a view made on another thread. It stays as it is while the model moves on
    /// (its lists are never changed, only replaced) and is not to be changed. Its Revision is that of the step.</summary>
    internal OfflineEtabs ForView()
    {
        lock (_stepGate)
        {
            var model = History.AsItStands();
            return new OfflineEtabs(model, _history!.Path) { Revision = _seen, Unsaved = Unsaved, SavedUnits = _history.Tag as CsiProMax.Model.Units };
        }
    }

    /// <summary>Makes a step of what changed since the last one, by any way. No name: it goes along with the step before it (a
    /// save). <paramref name="all"/>: also what was changed without the model saying so.</summary>
    public void NoteStep(string? what, bool all = true)
    {
        lock (_stepGate)
        {
            if (_history is null) _history = new ModelHistory(Model, Path);
            else if (_replaced) _history.Replaced(Model, Path, what ?? "Open another model");
            else if (_shown) _history.Shown(Model);
            else if (all || _seen != Revision) _history.Take(Model, Path, what);
            _history.Tag = SavedUnits;
            (_at, _seen, _replaced, _shown) = (Model, Revision, false, false);
        }
    }

    /// <summary>Undoes (back) or redoes this many steps at once, and says which.</summary>
    public IReadOnlyList<string> GoSteps(bool back, int steps)
    {
        lock (_stepGate)
        {
            var (did, model, path) = History.Go(Model, back, steps);
            if (did.Count == 0) return did;
            Model = model; Path = path; SavedUnits = _history!.Tag as CsiProMax.Model.Units; _own = null; _selected.Clear();
            Revision++; Unsaved = true;
            (_at, _seen) = (Model, Revision);
            return did;
        }
    }

    /// <summary>Puts the model back as it was at the last step: a tool that failed part way (ToolCall.Invoke) leaves half an edit behind.</summary>
    public void TakeBack(bool unsaved, OpenedFromFile? opened, DateTime written)
    {
        lock (_stepGate)
        {
            if (_history is null) return;
            if (!ReferenceEquals(_at, Model))
            {
                Rollback(_history.CopyOfKept(), unsaved);
                _history.Shown(Model);
            }
            else
            {
                // The file the Engine itself saved into meanwhile stays the one it knows (see Rollback).
                var known = Model.OpenedFrom;
                var saved = known is { Path.Length: > 0 } && opened is not null && string.Equals(opened.Path, known.Path, StringComparison.OrdinalIgnoreCase) && known.WrittenUtc != written;
                if (!saved) Model.OpenedFrom = opened;
                if (!_history.TakeBack(Model) && Revision == _seen) return;
                Unsaved = unsaved || saved; Revision++;
            }
            (_at, _seen, _replaced, _shown) = (Model, Revision, false, false);
        }
    }

    /// <summary>The program file a new model was started from (SAP2000's New Model: an existing file or saved settings), whose
    /// definitions it took: its first save as the program's file is made from it, in place of the program's generic one.</summary>
    public byte[]? StartFile { get; set; }

    /// <summary>What a model with no file of its own is saved from: the file it was started from, else the program's generic one.</summary>
    byte[]? StartBytes(string target) => StartFile ?? CsiProMax.ProgramFiles.BlankFiles.For(target);

    /// <summary>
    /// SAP2000's Options > Save Model Settings: its .sdbi is the whole model file, objects and all, under another extension
    /// (CPM SF1.sdbi of SAP2000 26.3 reads with every table the same as SF1.sdb, 2026-12-23); New Model takes only its
    /// definitions. The model and its own file are left as they are.
    /// </summary>
    public void SaveSettings(string path)
    {
        var folder = Directory.CreateTempSubdirectory("cpm-settings").FullName;
        try
        {
            var copy = new OfflineEtabs(ModelFile.FromJson(ModelFile.ToJson(ForSave))) { StartFile = StartFile };
            copy.Model.OpenedFrom = Model.OpenedFrom;
            var made = copy.SaveAsProgramFile(System.IO.Path.Combine(folder, "settings.sdb"));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.Copy(made, path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new EtabsException($"{System.IO.Path.GetFileName(path)} could not be written: {ex.Message}"); }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    /// <summary>The Modeler page's workspace (its windows as the engineer left them: theme, view windows, panels), kept
    /// in the model's own file at every save so opening the model brings it back. The page hands it over before it saves
    /// (HandModel); an open reads it from the file (or the model file beside an .e2k).</summary>
    public System.Text.Json.Nodes.JsonNode? Workspace { get; set; }

    /// <summary>Whether the window still asks which program to work in (ETABS, SAP2000 or SAFE): true while the Engine
    /// started with no file and nothing has set the program yet (Ahmed 2026-11-27). A file given at the start, a new
    /// model, an opened file or a change of program answers it.</summary>
    public bool ChooseProgram { get; set; }

    /// <summary>The empty model of another program in place of the Engine's ETABS one, on the definitions of the file it saves into
    /// (2027-01-01: the one started with holds ETABS's, which SAP2000's and SAFE's files do not take). A model with anything in it, or
    /// with a file, is left as it is.</summary>
    internal void StartEmpty(string target)
    {
        if (Unsaved || FilePath.Length > 0 || Model.Lines.Count + Model.Areas.Count + Model.Points.Count + Model.Grids.Count > 0 || Model.Stories.Count > 1) return;
        if ((target == "safe" ? CsiProMax.ProgramFiles.BlankFiles.SafeStart(Model.Title) : target == "sap2000" ? CsiProMax.ProgramFiles.BlankFiles.NewModel(target, Model.Title) : null) is not { } start) return;
        CsiProMax.ProgramFiles.BlankFiles.FirstGrids(start);
        start.Target = target; Model = start;
    }

    /// <summary>The program chosen when the Engine starts: the model is made for it, and nothing is marked unsaved.</summary>
    public void StartFor(string target)
    {
        StartEmpty(target); Model.Target = target; ChooseProgram = false; Revision++; _shown = true;
    }

    /// <summary>The model's own units while it is shown in others (the units control at the bottom right; Ahmed
    /// 2026-11-27: a units change shows every form, table and result in the new units, as the CSI programs do, and the
    /// model is saved in its own). Null while it is shown in its own units.</summary>
    public CsiProMax.Model.Units? SavedUnits { get; private set; }

    /// <summary>The model as it is saved: in its own units.</summary>
    public StructuralModel ForSave => SavedUnits is { } u && !ModelUnits.Same(u, Model.Units)
        ? _own is { } own && own.Revision == Revision ? ModelFile.FromJson(own.Json) : ModelUnits.Convert(Model, u)
        : Model;

    /// <summary>
    /// The model as ETABS's own .e2k says it. What the Engine's forms keep as rows (a code load's SEISMIC and WIND lines, the
    /// live load reduction, a splice story, a combination's notes, a joint's panel zone) has no line in the Engine's text: an
    /// exported .e2k had the code load as joint forces and the old live load reduction (every-command run on 00-base,
    /// 2026-12-23). The .EDB holds them in ETABS's words, so a model opened from an .EDB is read from it, its unsaved
    /// changes first written into a copy. A model the writer refuses is given as the Engine holds it, as before.
    /// </summary>
    public StructuralModel ForText()
    {
        var model = ForSave;
        if (Model.OpenedFrom is not { Path.Length: > 0 } from || Model.Target is not ("etabs" or "") || !from.Path.EndsWith(".edb", StringComparison.OrdinalIgnoreCase) || !File.Exists(from.Path)) return model;
        // Changed by someone else since it was read: not this model's file any more.
        if (Math.Abs((File.GetLastWriteTimeUtc(from.Path) - from.WrittenUtc.ToUniversalTime()).TotalSeconds) > 2) return model;
        // Without the lines read from the file, which say what stood there before the changes (2026-12-31).
        StructuralModel Own() => ModelFile.FromJson(ModelFile.ToJson(model));
        var copy = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cpm-text-" + Guid.NewGuid().ToString("N") + ".EDB");
        try
        {
            StructuralModel? said;
            if (SavedUnits is null && from.Stamp == ModelFile.Stamp(Model)) said = CsiProMax.ProgramFiles.EdbSave.Open(from.Path);
            else
            {
                var r = CsiProMax.ProgramFiles.EdbSave.Save(from.Path, ModelFile.FromJson(ModelFile.ToJson(model)), copy, blankShapes);
                said = r.Written ? r.Saved : null;
            }
            if (said is null) return Own();
            // The joints that stand on their own are in ETABS's text too, with their loads (AS1a: 69 of 219 were left out, found by ETABS's import, 2026-12-31).
            CsiProMax.ProgramFiles.EdbModel.TakeLoneJoints(said, CsiProMax.ProgramFiles.EdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(File.Exists(copy) ? copy : from.Path), loneJoints: true));
            said.OpenedFrom ??= Model.OpenedFrom;
            (said.Target, said.ProgramVersion) = (model.Target, model.ProgramVersion);
            // Slab panels and support lines are read back from the .EDB only where it has a list for them: the text keeps the model's own (2026-12-23).
            foreach (var line in PanelsKept.Lines(model)) PanelsKept.TakeLine(said, line[2..]);
            CsiProMax.ProgramFiles.DesignKept.Carry(model, said); // the design values the .EDB has no place for (Ahmed 2026-12-24)
            return said;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException or ArgumentException or KeyNotFoundException) { return Own(); }
        finally { try { File.Delete(copy); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    // The model in its own units as it was when it was first shown in others, while nothing has changed since: saved
    // and put back word for word (a number of 17 digits converted there and back keeps 15).
    private (string Json, int Revision)? _own;

    /// <summary>Shows the model in other units: every number is converted, and saving converts it back. Null or the
    /// model's own units: back to them.</summary>
    public void ShowIn(CsiProMax.Model.Units? units)
    {
        var own = SavedUnits ?? Model.Units;
        var to = units ?? own;
        if (!ModelUnits.Known(to)) throw new EtabsException($"CSI ProMax does not know the units {to.Force}, {to.Length}.");
        if (ModelUnits.Same(to, Model.Units)) { if (ModelUnits.Same(to, own)) { SavedUnits = null; _own = null; } return; }
        var unsaved = Unsaved;
        var exact = ModelUnits.Same(to, own) && _own is { } kept && kept.Revision == Revision ? kept.Json : null;
        var ownJson = SavedUnits is null ? ModelFile.ToJson(Model) : _own is { } k2 && k2.Revision == Revision ? k2.Json : null;
        Model = exact is not null ? ModelFile.FromJson(exact) : ModelUnits.Convert(Model, to);
        SavedUnits = ModelUnits.Same(to, own) ? null : new CsiProMax.Model.Units { Force = own.Force, Length = own.Length, Temperature = own.Temperature };
        Model.OwnLength = SavedUnits?.Length;
        Revision++; Unsaved = unsaved; _shown = true;
        _own = SavedUnits is not null && ownJson is not null ? (ownJson, Revision) : null;
    }

    // A model put back (undo, a refused tool) is shown in the units the window shows now.
    private StructuralModel Shown(StructuralModel model) =>
        !ModelUnits.Same(model.Units, Model.Units) && ModelUnits.Known(model.Units) && ModelUnits.Known(Model.Units) ? ModelUnits.Convert(model, Model.Units) : model;

    /// <summary>Puts back a model from before a change (the Modeler's undo and redo): it counts as a change, so it is saved again.</summary>
    public void Restore(StructuralModel model, string path)
    {
        Model = Shown(model); Model.OwnLength = SavedUnits?.Length; Path = path; _selected.Clear();
        CsiProMax.Lateral.LateralLoads.Refresh(Model);
        Changed();
    }

    /// <summary>Opens the autosaved copy of a model (Host.AutoSave): its changes are not in its file yet, so it counts as unsaved.</summary>
    public void Recover(StructuralModel model, string path)
    {
        Replace(model, path);
        CsiProMax.Lateral.LateralLoads.Refresh(Model);
        Changed();
    }

    // A deleted beam or load case takes the values SAFE's forms kept for it with it (SafeKept.Prune).
    private void Changed() { SafeKept.Prune(Model); Revision++; Unsaved = true; }

    /// <summary>Puts back the model as it was before a tool that failed part way (ToolCall.Invoke): a refused call never
    /// leaves half an edit behind. The view redraws; the file's saved state is as it was.</summary>
    public void Rollback(StructuralModel model, bool unsaved)
    {
        // The file the Engine itself saved into since the snapshot stays the one it knows: its write time is the
        // current one, not the snapshot's, and the model put back now differs from that file (every-command test
        // 2026-12-05: the save after a taken-back step said "changed by someone else").
        var known = Model.OpenedFrom;
        if (known is { Path.Length: > 0 } && model.OpenedFrom is { } was && string.Equals(was.Path, known.Path, StringComparison.OrdinalIgnoreCase)
            && was.WrittenUtc != known.WrittenUtc)
        { model.OpenedFrom = known; unsaved = true; }
        Model = Shown(model); Model.OwnLength = SavedUnits?.Length; Unsaved = unsaved; Revision++;
        CsiProMax.Lateral.LateralLoads.Refresh(Model);
    }

    private static T Try<T>(Func<T> work)
    {
        try { return work(); }
        catch (ArgumentException ex) { throw new EtabsException(ex.Message); }
    }

    /// <summary>The tower what is drawn goes into (edit_towers draw_in); null is Auto.</summary>
    internal string? DrawTower { get; set; }

    /// <summary>What is drawn until this is disposed goes into the tower of a story named with it.</summary>
    internal IDisposable? DrawOn(string story)
    {
        if (!Towers.Several(Model) || Model.StoryIndex(story) is not (>= 0 and var i)) return null;
        var before = DrawTower;
        DrawTower = Model.Stories[i].Tower;
        return new Back(() => DrawTower = before);
    }

    private sealed class Back(Action then) : IDisposable { public void Dispose() => then(); }

    public T Edit<T>(Func<StructuralModel, T> work)
    {
        // What SAFE's forms set goes with its item: renamed with it, deleted with it.
        var follow = SafeKept.Follow(Model);
        Model.DrawTower = Model.Towers?.Exists(t => t.Name == DrawTower) == true ? DrawTower : null;
        var result = Try(() => work(Model));
        follow?.Invoke();
        // A seismic or wind load by a code follows the model: its story forces are worked out again.
        CsiProMax.Lateral.LateralLoads.Refresh(Model);
        Changed();
        return result;
    }

    /// <summary>An edit that gives the model anew, written and read back (SAP2000's Change Labels: SapLabels.Rename).</summary>
    public T EditWhole<T>(Func<StructuralModel, (StructuralModel Model, T Result)> work)
    {
        var (model, result) = Try(() => work(Model));
        Model = model;
        _selected.Clear();
        CsiProMax.Lateral.LateralLoads.Refresh(Model);
        Changed();
        return result;
    }

    // ---- reading ----

    // A model not saved yet has no file, as in ETABS: its chats then follow it to the file at the first Save As.
    public ModelInfo Info() => new(Path, "Modeler (no ETABS)", Unit(Model.Units.Force), Unit(Model.Units.Length), Model.Units.Temperature, false);

    private static string Unit(string u) => u.ToUpperInvariant() switch { "KN" => "kN", "M" => "m", "MM" => "mm", "CM" => "cm", "N" => "N", "KIP" => "kip", "LB" => "lb", "FT" => "ft", "IN" => "in", _ => u };

    public IReadOnlyList<StoryRow> Stories() => Model.Stories.Select((s, i) => new StoryRow(s.Name, Model.Elevation(i), s.Height)).ToList();

    private static string Name(string label, string story) => label + "@" + story;

    private static (string Label, string Story) Split(string name)
    {
        var at = name.LastIndexOf('@');
        return at > 0 ? (name[..at], name[(at + 1)..]) : throw new EtabsException($"There is no object '{name}'. Names look like B3@Story2 (label, then the story).");
    }

    public IReadOnlyList<FrameRow> Frames() => Physical.Frames(Model)
        .Select(f => new FrameRow(Name(f.Label, f.Story), f.Section ?? "", f.Story, f.Kind.ToString().ToLowerInvariant(), f.I.X, f.I.Y, f.I.Z, f.J.X, f.J.Y, f.J.Z)).ToList();

    // An opening is drawn as ETABS draws one (Drawing: "openings"), not as a floor with no section.
    public IReadOnlyList<AreaRow> Areas()
    {
        // The openings are gathered once: each slab looked for among all of them took 3 to 4 s of every edit on a tower of 16,000 slabs (2026-12-31).
        var openings = Model.AreaAssigns.Where(SlabDefs.IsOpening).Select(x => (x.Label, x.Story)).ToHashSet();
        return Physical.Areas(Model).Where(a => !openings.Contains((a.Label, a.Story)))
            .Select(a => new AreaRow(Name(a.Label, a.Story), a.Section ?? "", a.Kind == AreaKind.Wall || a.Kind == AreaKind.Null && a.Corners.Select(c => c.Z).Distinct().Count() > 1 ? "wall" : "floor", a.Corners.Select(c => (c.X, c.Y, c.Z)).ToList())).ToList();
    }

    /// <summary>The walls with their label, story and section apart, without the openings (<see cref="Tools.EarlyMembers"/>).</summary>
    internal IEnumerable<(string Name, string Label, string Story, string Section, IReadOnlyList<(double X, double Y, double Z)> Corners)> StandingAreas()
    {
        var openings = Model.AreaAssigns.Where(SlabDefs.IsOpening).Select(x => (x.Label, x.Story)).ToHashSet();
        return Physical.Areas(Model).Where(a => a.Kind == AreaKind.Wall && !openings.Contains((a.Label, a.Story)))
            .Select(a => (Name(a.Label, a.Story), a.Label, a.Story, a.Section ?? "", (IReadOnlyList<(double, double, double)>)a.Corners.Select(c => (c.X, c.Y, c.Z)).ToList()));
    }

    /// <summary>The pier and spandrel labels the .e2k gives (PIER "P1", SPANDREL "S1" on an assignment line), with the
    /// object's name as <see cref="Frames"/> and <see cref="Areas"/> give it. Type is "a" for an area, "f" for a frame.</summary>
    public IReadOnlyList<(string Type, string Name, string Pier, string Spandrel)> WallLabels()
    {
        static string Find(List<List<string>> extra, string key)
        {
            foreach (var tokens in extra)
                for (var i = 0; i + 1 < tokens.Count; i++)
                    if (tokens[i] == key) return tokens[i + 1].Trim('"');
            return "";
        }
        var list = new List<(string, string, string, string)>();
        foreach (var a in Model.AreaAssigns) { var (p, s) = (Find(a.Extra, "PIER"), Find(a.Extra, "SPANDREL")); if (p.Length + s.Length > 0) list.Add(("a", Name(a.Label, a.Story), p, s)); }
        foreach (var a in Model.LineAssigns) { var (p, s) = (Find(a.Extra, "PIER"), Find(a.Extra, "SPANDREL")); if (p.Length + s.Length > 0) list.Add(("f", Name(a.Label, a.Story), p, s)); }
        return list;
    }

    public IReadOnlyList<PointRow> Points()
    {
        var seen = new Dictionary<string, PointRow>();
        var places = new PlanPlaces(Model.Points, ModelEdit.Tolerance);
        var levels = new StoryLevels(Model);
        // A member's ends stand on a story level almost always: each height is looked up once.
        var heights = new Dictionary<(double, string?), string?>();
        void Add(double x, double y, double z, string on)
        {
            var tower = Towers.Several(Model) ? Model.Stories[levels.Index(on)].Tower : null;
            if (!heights.TryGetValue((z, tower), out var story)) heights[(z, tower)] = story = StoryAt(z, on);
            if (story is null || places.At(x, y) is not { } point) return;
            var name = Name(point.Name, story);
            if (!seen.ContainsKey(name)) seen.Add(name, new PointRow(name, x, y, z));
        }
        foreach (var f in Physical.Frames(Model)) { Add(f.I.X, f.I.Y, f.I.Z, f.Story); Add(f.J.X, f.J.Y, f.J.Z, f.Story); }
        foreach (var a in Physical.Areas(Model)) foreach (var c in a.Corners) Add(c.X, c.Y, c.Z, a.Story);
        foreach (var s in Model.PointAssigns)
            if (Model.Point(s.Point) is { } p && levels.Index(s.Story) is >= 0 and var i) seen.TryAdd(Name(p.Name, s.Story), new PointRow(Name(p.Name, s.Story), p.X, p.Y, levels.Elevation(i) - p.Below));
        return seen.Values.ToList();
    }

    private string? StoryAt(double z, string? near = null)
    {
        foreach (var i in Model.Levels(near))
            if (Math.Abs(Model.Elevation(i) - z) <= 1e-4) return Model.Stories[i].Name;
        return null;
    }

    private string NeedStory(double z) => StoryAt(z)
        ?? throw new EtabsException($"Elevation {z.ToString("0.###", CultureInfo.InvariantCulture)} is not a story level. The levels are: {string.Join(", ", Model.Stories.Select((s, i) => $"{s.Name} {Model.Elevation(i).ToString("0.###", CultureInfo.InvariantCulture)}"))}.");

    public bool[] Restraint(string point)
    {
        var (name, story) = Split(point);
        var set = Model.PointOn(name, story)?.Restraint ?? "";
        return new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Select(d => set.Split(' ').Contains(d)).ToArray();
    }

    public IReadOnlyList<CsiProMax.Assistant.Tools.GridRow> Grids() =>
        Model.Grids.Select(g => new CsiProMax.Assistant.Tools.GridRow(g.Label, g.Direction.StartsWith("Y", StringComparison.OrdinalIgnoreCase) ? "Y" : "X", g.Coordinate, Towers.Several(Model) ? Towers.OfSystem(Model, g.System ?? Model.GridSystem) : null)).ToList();

    public IReadOnlyList<CsiProMax.Assistant.Tools.SectionSize> FrameSizes() => Model.FrameSections
        .Where(s => s.Number("D") is > 0)
        .Select(s => new CsiProMax.Assistant.Tools.SectionSize(s.Name, s.Shape, s.Number("D") ?? 0, s.Number("B") ?? 0, s.Number("TF") ?? 0, s.Number("TW") ?? 0, Gap: s.Number("DIS") ?? s.Number("FILLETRADIUS") ?? s.Number("FILLETRAD") ?? Fillet(s))).ToList();

    /// <summary>The fillet of a section read from a .SDB, which stands in the row of its own table and not on its line (EXTR.sdb, 2027-01-02).</summary>
    static double Fillet(FrameSection s) => s.Tables?.GetValueOrDefault(s.Shape)?.Select(r => double.TryParse(r.GetValueOrDefault("FilletRad"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0).FirstOrDefault(v => v > 0) ?? 0;

    public IReadOnlyList<(string Name, double Thickness)> AreaSizes() =>
        Model.ShellSections.Where(s => s.Thickness is > 0).Select(s => (s.Name, s.Thickness ?? 0)).ToList();

    public IReadOnlyList<CsiProMax.Assistant.Tools.SupportRow> Supports()
    {
        var rows = new List<CsiProMax.Assistant.Tools.SupportRow>();
        foreach (var a in Model.PointAssigns)
        {
            if (string.IsNullOrWhiteSpace(a.Restraint) || Model.Point(a.Point) is not { } p || Model.StoryIndex(a.Story) is not (>= 0 and var i)) continue;
            var set = a.Restraint.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            rows.Add(new CsiProMax.Assistant.Tools.SupportRow(p.X, p.Y, Model.Elevation(i) - p.Below, new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Select(d => set.Contains(d)).ToArray(), Towers.Several(Model) ? Model.Stories[i].Tower : null));
        }
        return rows;
    }

    public IReadOnlyList<(string Kind, string Name)> Selected() => _selected.ToList();
    public void ClearSelection() { _selected.Clear(); Revision++; }

    public void Select(string kind, string name)
    {
        var known = kind == "frame" ? Frames().Any(f => f.Name == name) : kind == "area" ? Areas().Any(a => a.Name == name) : Points().Any(p => p.Name == name);
        if (!known) throw new EtabsException($"There is no {kind} named {name}.");
        _selected.Add((kind, name)); Revision++;
    }

    public IReadOnlyList<string> FrameSections() => Model.FrameSections.Select(s => s.Name).ToList();
    public IReadOnlyList<string> AreaSections() => Model.ShellSections.Select(s => s.Name).ToList();
    public IReadOnlyList<string> Materials() => Model.Materials.Select(s => s.Name).ToList();
    public IReadOnlyList<LoadPatternRow> LoadPatterns() => Model.LoadPatterns.Select(p => new LoadPatternRow(p.Name, p.Type, p.SelfWeight)).ToList();
    public IReadOnlyList<string> LoadCases() => Model.LoadCases.Select(c => c.Name).ToList();
    public IReadOnlyList<string> Combos() => Model.Combos.Select(c => c.Name).ToList();

    // ---- changing ----

    public string AddFrame(double x1, double y1, double z1, double x2, double y2, double z2, string section) => Edit(m =>
    {
        var same = Math.Abs(x1 - x2) <= ModelEdit.Tolerance && Math.Abs(y1 - y2) <= ModelEdit.Tolerance;
        var top = NeedStory(Math.Max(z1, z2));
        if (Math.Abs(z1 - z2) <= 1e-4)
        {
            if (same) throw new EtabsException("A frame needs two different ends.");
            return Name(m.AddBeam(x1, y1, x2, y2, top, section).Label, top);
        }
        var index = m.StoryIndex(top);
        if (index < 1 || m.IsBase(index) || Math.Abs(m.Elevation(index - 1) - Math.Min(z1, z2)) > 1e-4)
            throw new EtabsException("A column or brace runs from one story level to the next one above. Add it story by story.");
        var held = m.NewAtBase(index, z1 < z2 ? (x1, y1) : (x2, y2));
        var made = same ? m.AddColumn(x1, y1, top, section) : z1 < z2 ? m.AddBrace(x1, y1, x2, y2, top, section) : m.AddBrace(x2, y2, x1, y1, top, section);
        m.PinAtBase(index, held);
        return Name(made.Label, top);
    });

    public string AddArea(IReadOnlyList<(double X, double Y, double Z)> corners, string section) => Edit(m =>
    {
        if (corners.Count < 3) throw new EtabsException("An area needs three corners or more.");
        var high = corners.Max(c => c.Z);
        var top = NeedStory(high);
        if (corners.All(c => Math.Abs(c.Z - high) <= 1e-4))
        {
            return Name(m.AddSlab(corners.Select(c => (c.X, c.Y)).ToList(), top, section, m.NewFloorDiaphragm()).Label, top);
        }
        var upper = corners.Where(c => Math.Abs(c.Z - high) <= 1e-4).ToList();
        var index = m.StoryIndex(top);
        if (corners.Count != 4 || upper.Count != 2 || index < 1 || m.IsBase(index) || corners.Any(c => Math.Abs(c.Z - high) > 1e-4 && Math.Abs(c.Z - m.Elevation(index - 1)) > 1e-4))
            throw new EtabsException("A wall panel has four corners: two on a story level and two on the level below. Add it story by story.");
        // From the first corner given along its own level, as ETABS keeps it: read off the top corners, a wall ran the other way, and
        // so did its axis 1 (F1 and F11 of refused-3, 2026-12-31).
        var run = corners.Where(c => Math.Abs(c.Z - corners[0].Z) <= 1e-4).ToList();
        var held = m.NewAtBase(index, (run[0].X, run[0].Y), (run[1].X, run[1].Y));
        var made = m.AddWall(run[0].X, run[0].Y, run[1].X, run[1].Y, top, section);
        m.PinAtBase(index, held);
        return Name(made.Label, top);
    });

    /// <summary>Whether the model has this frame, or this slab or wall (an opening is none).</summary>
    internal bool HasFrame(string name) => name.Contains('@') && Split(name) is var (label, story) && Model.LineOn(label, story) is not null;
    internal bool HasArea(string name) => name.Contains('@') && Split(name) is var (label, story) && Model.AreaOn(label, story) is { } x && !SlabDefs.IsOpening(x);

    public void SetFrameSection(string name, string section)
    {
        var (label, story) = Split(name);
        var assign = Model.LineOn(label, story) ?? throw new EtabsException($"There is no frame {name}.");
        assign.Section = section; Changed();
    }

    public void SetAreaSection(string name, string section)
    {
        var (label, story) = Split(name);
        var assign = Model.AreaOn(label, story) ?? throw new EtabsException($"There is no area {name}.");
        assign.Section = section; Changed();
    }

    public void Delete(string kind, string name)
    {
        var (label, story) = Split(name);
        int removed;
        if (kind == "frame")
        {
            removed = Model.LineAssigns.RemoveAll(a => a.Label == label && a.Story == story);
            Model.LineLoads.RemoveAll(l => l.Object == label && l.Story == story);
            if (!Model.LineAssigns.Exists(a => a.Label == label)) Model.Lines.RemoveAll(l => l.Label == label);
        }
        else
        {
            removed = Model.AreaAssigns.RemoveAll(a => a.Label == label && a.Story == story);
            Model.AreaLoads.RemoveAll(l => l.Object == label && l.Story == story);
            if (!Model.AreaAssigns.Exists(a => a.Label == label)) Model.Areas.RemoveAll(a => a.Label == label);
        }
        if (removed == 0) throw new EtabsException($"There is no {kind} {name}.");
        // Its curve and its user mesh go with it: a deleted curved beam left its curve, and the save refused it (2026-12-23).
        Model.Curves?.RemoveAll(c => c.Kind == (kind == "frame" ? "line" : "area") && c.Label == label && c.Story == story);
        if (Model.Curves is { Count: 0 }) Model.Curves = null;
        if (kind != "frame") Model.UserMeshes?.RemoveAll(u => u.Label == label && u.Story == story);
        if (Model.UserMeshes is { Count: 0 }) Model.UserMeshes = null;
        _selected.RemoveAll(s => s.Name == name);
        Changed();
    }

    public void SetRestraint(string point, bool[] restraint)
    {
        var (name, story) = Split(point);
        if (Model.Point(name) is null || Model.StoryIndex(story) < 0) throw new EtabsException($"There is no point {point}.");
        var text = string.Join(" ", new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Where((_, i) => i < restraint.Length && restraint[i]));
        var assign = Model.PointOn(name, story);
        if (assign is null && text.Length > 0) Model.PointAssigns.Add(assign = new PointAssign { Point = name, Story = story });
        if (assign is not null) assign.Restraint = text.Length > 0 ? text : null;
        Changed();
    }

    public void AddLoadPattern(string name, string type, double selfWeight) => Edit(m => m.AddLoadPattern(name, type, selfWeight));

    public void SetFrameLoad(string frame, string pattern, double value, bool replace)
    {
        var (label, story) = Split(frame);
        if (Model.LineOn(label, story) is null) throw new EtabsException($"There is no frame {frame}.");
        if (replace) Model.LineLoads.RemoveAll(l => l.Object == label && l.Story == story && l.Pattern == pattern);
        Model.AddLineLoad(label, story, pattern, value); Changed();
    }

    public void SetAreaLoad(string area, string pattern, double value, bool replace)
    {
        var (label, story) = Split(area);
        if (Model.AreaOn(label, story) is null) throw new EtabsException($"There is no area {area}.");
        if (replace) Model.AreaLoads.RemoveAll(l => l.Object == label && l.Story == story && l.Pattern == pattern);
        Model.AddAreaLoad(label, story, pattern, value); Changed();
    }

    public void AddCombo(string name, IReadOnlyList<(string Case, double Factor)> cases) => Edit(m => m.AddCombo(name, cases.ToArray()));

    // ---- tables: the model's own, none of them results ----

    private static string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    public IReadOnlyList<TableName> Tables() =>
    [
        new("Story Definitions", "Story Definitions", Model.Stories.Count < 2),
        new("Grid Definitions", "Grid Definitions", Model.Grids.Count == 0),
        new("Frame Assignments - Section Properties", "Frame Assignments - Section Properties", Model.LineAssigns.Count == 0),
        new("Area Assignments - Section Properties", "Area Assignments - Section Properties", Model.AreaAssigns.Count == 0),
        new("Model Checks", "Model Checks", false),
        new("Quantities", "Quantities", Model.LineAssigns.Count + Model.AreaAssigns.Count == 0),
        .. LoadTables.Select(t => new TableName(t, t, LoadRows(t).Count == 0)),
    ];

    // ---- the loads, as the programs' own load assignment tables, so the Modeler's windows show them like the
    // Viewer's (Ahmed 2026-11-26: "the loads are still not seen in properties or assignments") ----

    /// <summary>The load assignment tables the Modeler gives, in ETABS's names and fields.</summary>
    public static readonly string[] LoadTables =
        ["Frame Loads - Distributed", "Frame Loads - Point", "Frame Loads - Temperature", "Shell Loads - Uniform", "Shell Loads - Temperature", "Joint Loads - Force", "Joint Loads - Temperature"];

    private static readonly Dictionary<string, string[]> LoadFields = new()
    {
        ["Frame Loads - Distributed"] = ["Story", "Label", "UniqueName", "LoadPattern", "LoadType", "Direction", "DistType", "RelDistA", "RelDistB", "FOverLA", "FOverLB"],
        ["Frame Loads - Point"] = ["Story", "Label", "UniqueName", "LoadPattern", "LoadType", "Direction", "RelDist", "Force"],
        ["Frame Loads - Temperature"] = ["Story", "Label", "UniqueName", "LoadPattern", "Type", "Temperature", "TempGradient"],
        ["Shell Loads - Uniform"] = ["Story", "Label", "UniqueName", "LoadPattern", "Direction", "Load"],
        ["Shell Loads - Temperature"] = ["Story", "Label", "UniqueName", "LoadPattern", "Type", "Temperature", "TempGradient"],
        ["Joint Loads - Force"] = ["Story", "Label", "UniqueName", "LoadPattern", "FX", "FY", "FZ", "MX", "MY", "MZ"],
        ["Joint Loads - Temperature"] = ["Story", "Label", "UniqueName", "LoadPattern", "Temperature"],
    };

    private List<string[]> LoadRows(string table)
    {
        static string T(ObjectLoad l, string key) => E2kText.Unquote(E2kText.Value(l.Tokens, key) ?? "");
        static string V(ObjectLoad l, string key, string fallback = "0") => E2kText.Value(l.Tokens, key) is { } v ? E2kText.Unquote(v) : fallback;
        static string Dir(ObjectLoad l) => T(l, "DIR") switch { "" or "GRAV" => "Gravity", var d => d };
        static string[] Who(ObjectLoad l) => [l.Story, l.Object, Name(l.Object, l.Story), l.Pattern];
        bool Is(ObjectLoad l, params string[] types) => types.Contains(T(l, "TYPE").ToUpperInvariant());
        static string[] Row(ObjectLoad l, params string[] rest) => [.. Who(l), .. rest];
        return table switch
        {
            "Frame Loads - Distributed" => Model.LineLoads.Where(l => Is(l, "UNIFF", "TRAPF")).Select(l => Is(l, "UNIFF")
                ? Row(l, "Force", Dir(l), "RelDist", "0", "1", V(l, "FVAL"), V(l, "FVAL"))
                : Row(l, "Force", Dir(l), "RelDist", V(l, "RDSTART"), V(l, "RDEND", "1"), V(l, "FSTART"), V(l, "FEND"))).ToList(),
            "Frame Loads - Point" => Model.LineLoads.Where(l => Is(l, "POINTF", "POINTM")).Select(l => Row(l, Is(l, "POINTM") ? "Moment" : "Force", Dir(l), V(l, "RDIST", "0.5"), V(l, "MVAL", V(l, "FVAL")))).ToList(),
            "Frame Loads - Temperature" => Model.LineLoads.Where(l => Is(l, "TEMP")).Select(l => Row(l, "Temperature", V(l, "T", V(l, "TEMP")), V(l, "TEMPGRAD", ""))).ToList(),
            "Shell Loads - Uniform" => LoadSets.Expanded(Model).Where(l => Is(l, "UNIFF")).Select(l => Row(l, Dir(l), V(l, "FVAL"))).ToList(),
            "Shell Loads - Temperature" => Model.AreaLoads.Where(l => Is(l, "TEMP")).Select(l => Row(l, "Temperature", V(l, "T", V(l, "TEMP")), V(l, "TEMPGRAD", ""))).ToList(),
            "Joint Loads - Force" => Model.PointLoads.Where(l => T(l, "TYPE") is "" || Is(l, "FORCE")).Select(l => Row(l, V(l, "FX"), V(l, "FY"), V(l, "FZ"), V(l, "MX"), V(l, "MY"), V(l, "MZ"))).ToList(),
            "Joint Loads - Temperature" => Model.PointLoads.Where(l => Is(l, "TEMP")).Select(l => Row(l, V(l, "T", V(l, "TEMP")))).ToList(),
            _ => [],
        };
    }

    public TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos) => key switch
    {
        "Story Definitions" => new(["Story", "Height", "Elevation"], Model.Stories.Select((s, i) => new[] { s.Name, N(s.Height), N(Model.Elevation(i)) }).Reverse().ToList()),
        "Grid Definitions" => new(["Label", "Direction", "Coordinate"], Model.Grids.Select(g => new[] { g.Label, g.Direction, N(g.Coordinate) }).ToList()),
        "Frame Assignments - Section Properties" => new(["Story", "UniqueName", "Kind", "Section Property", "Length"],
            Physical.Frames(Model).Select(f => new[] { f.Story, Name(f.Label, f.Story), f.Kind.ToString(), f.Section ?? "", N(f.Length) }).ToList()),
        "Area Assignments - Section Properties" => new(["Story", "UniqueName", "Kind", "Section Property", "Area"],
            Physical.Areas(Model).Select(a => new[] { a.Story, Name(a.Label, a.Story), a.Kind.ToString(), a.Section ?? "", N(a.Area) }).ToList()),
        "Model Checks" => new(["Severity", "Check", "Message", "Object", "Story"],
            ModelChecks.Run(Model).Select(f => new[] { f.Severity.ToString(), f.Check, f.Message, f.Object ?? "", f.Story ?? "" }).ToList()),
        "Quantities" => new(["Kind", "Section", "Material", "Count", "Length", "Area", "Volume"],
            Quantities.Run(Model).Select(q => new[] { q.Kind, q.Section, q.Material, q.Count.ToString(CultureInfo.InvariantCulture), N(q.Length), N(q.Area), q.Volume is { } v ? N(v) : "" }).ToList()),
        _ when LoadFields.TryGetValue(key, out var fields) => new(fields, LoadRows(key)),
        _ => throw new EtabsException("The Modeler has no such table. Result tables exist only in ETABS after its analysis. " + NoAnalysis),
    };

    public object? Raw(string what, Func<dynamic, object?> work) =>
        throw new EtabsException("Code runs against ETABS's own API, and the Modeler has no ETABS behind it. Use the modelling tools here; run code after the model is open in ETABS.");

    public void RunAnalysis() => throw new EtabsException(NoAnalysis);

    /// <summary>Saves the .e2k (what ETABS imports) and the Modeler's own file beside it, with the extension of the
    /// model's program (.cpme, .cpms or .cpmf). An old .cpm beside it is left as it was.
    /// A model read from an ETABS .EDB (and never saved elsewhere) is saved into that file itself (SaveIntoOpenedFile).</summary>
    public void Save()
    {
        string? notInFile = null;
        // A model started new (no file yet) is saved as its program's own file, from that program's empty save
        // (Ahmed 2026-12-07: a new model did not save as .EDB/.SDB/.FDB). Its text file only when the program has none.
        if (Path.Length == 0 && Model.OpenedFrom is null && StartBytes(Model.Target) is not null)
        {
            // A new SAFE model the writer does not take whole is still saved, as its text file, and says why (2026-12-23).
            try { SaveAsProgramFile(System.IO.Path.Combine(DefaultFolder, FileName(Model.Title) + CsiProMax.ProgramFiles.BlankFiles.Extension(Model.Target).ToUpperInvariant())); return; }
            catch (EtabsException ex) when (Model.Target == "safe") { notInFile = ex.Message; }
        }
        if (Path.Length == 0 && notInFile is null)
        {
            try { if (SaveIntoOpenedFile() is not null) return; }
            // The .EDB is left as it was; the model is still saved, as its text file (Ahmed 2026-12-05 09:46: files the
            // writer does not take, such as an older ETABS's, keep the .e2k route). A SAP2000 .SDB has no text-file
            // fallback (Ahmed 2026-12-05 11:21 Cairo: same-version work goes into the program's file directly, nothing
            // missing): the refusal is said and nothing else is written.
            catch (EtabsException ex) when (!System.IO.Path.GetExtension(Model.OpenedFrom?.Path ?? "").Equals(".sdb", StringComparison.OrdinalIgnoreCase)) { notInFile = ex.Message; }
        }
        var saved = SaveAs(Path.Length > 0 ? Path : System.IO.Path.Combine(DefaultFolder, FileName(Model.Title) + ".e2k"));
        var left = DesignOverwriteText.Note(LeftOut);
        LastSave = notInFile is null ? left : $"{notInFile} The model was saved as its text file: {saved}" + (left.Length > 0 ? ". " + left : "");
    }

    /// <summary>True when the model's stamp now differs from the one taken when its file was read or last saved, so a save
    /// that wrote nothing has dropped a change. An unknown stamp (empty) proves nothing.</summary>
    internal static bool UnwrittenChange(string atRead, string now) => atRead.Length > 0 && now.Length > 0 && atRead != now;

    /// <summary>The words a save uses for definition-table rows the file already holds (the every-command test reads them).</summary>
    public const string HeldSaid = "say what its own records say";

    /// <summary>What the last save into the program's own file did, for the Engine's message line.</summary>
    public string LastSave { get; private set; } = "";

    /// <summary>While a new model is saved into the program's own generic file: that file as it was before its objects
    /// were deleted, where the writer copies the first joint, frame and area from (Ehab 2026-12-07).</summary>
    byte[]? blankShapes;

    /// <summary>What a save wrote as the nearest save of the program has it, with no save of its own yet: named to the engineer, who can look
    /// at it in the program (Ahmed 2026-12-23: build what has no save, but say that it is not proven).</summary>
    internal static string UnprovenSaid(IReadOnlyList<string>? unproven, string program) => unproven is not { Count: > 0 } ? ""
        : $". Not proven yet against a file {program} saved, so check it there: {string.Join("; ", unproven.Take(6))}{(unproven.Count > 6 ? $" and {unproven.Count - 6} more" : "")}";

    /// <summary>
    /// Slab panels and support lines are in the program's file in a record that is a guess (EdbEdits.Panels.cs), which could stop
    /// it opening the file. So a save with any also writes the same file without them beside it, and the copy goes when the last
    /// one is deleted (2026-12-24). Returns what went wrong, in words, or "".
    /// </summary>
    static string KeepOpenable(string path, bool any, bool changed)
    {
        var copy = PanelsKept.CleanCopy(path);
        try
        {
            if (any) CsiProMax.ProgramFiles.EdbSave.WithoutGuesses(path, copy);
            else if (changed && File.Exists(copy)) File.Delete(copy);
            return "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $". {System.IO.Path.GetFileName(copy)} could not be written ({ex.Message}), so there is no newer copy without them"; }
    }

    /// <summary>
    /// The layers of a slab or wall in SAFE 20.1's file are in ETABS 23.2's record, and SAFE may not open a file whose layer is another. So a
    /// save with any also keeps the same file without them, and says which to open (2026-12-24). The copy goes with the last layered one.
    /// </summary>
    static string KeepWithoutLayers(string path)
    {
        var (file, copy) = (System.IO.Path.GetFileName(path), CsiProMax.ProgramFiles.EdbSave.NoLayersCopy(path));
        try
        {
            if (CsiProMax.ProgramFiles.EdbSave.WithoutGuesses(path, copy) is { Count: > 0 } names)
                return $". The layers of {string.Join(", ", names.Take(4))}{(names.Count > 4 ? $" and {names.Count - 4} more" : "")} are not proven: no save of SAFE 20.1 shows how it keeps them, so it may refuse to open {file}. Then open {System.IO.Path.GetFileName(copy)}, saved beside it, the same model with one thickness in their place, and put the layers on there";
            if (File.Exists(copy)) File.Delete(copy); // none layered: a file with slab panels alone has its own copy
            return "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $". {System.IO.Path.GetFileName(copy)} could not be written ({ex.Message}), so there is no newer copy without the layers"; }
    }

    /// <summary>
    /// Saves the model into the .EDB it was read from, with no program (Ahmed 2026-12-05 "proceed accordingly": the
    /// Engine works on the .EDB directly). The file is written only when every change is one CSI ProMax's writer makes
    /// and the file read back is the model (EdbSave); otherwise nothing is written and the refusal is said. Never while
    /// the program has the same file open: the change then goes in in that window, through its own tables. Null when
    /// the model was not read from such a file, so the text file (.e2k) save goes on as before.
    /// </summary>
    public string? SaveIntoOpenedFile()
    {
        if (Model.OpenedFrom is not { Path.Length: > 0 } from) return null;
        // ETABS's .EDB, SAP2000's .SDB and SAFE's .FDB the same way (Ahmed 2026-12-05), each only for its own program's model.
        var ext = System.IO.Path.GetExtension(from.Path).ToLowerInvariant();
        var own = ext switch { ".edb" when Model.Target is "etabs" or "" => CsiProgram.Etabs, ".sdb" when Model.Target is "sap2000" => CsiProgram.Sap2000, ".fdb" when Model.Target is "safe" => CsiProgram.Safe, _ => null };
        if (own is null) return null;
        var sap = own == CsiProgram.Sap2000;
        var name = System.IO.Path.GetFileName(from.Path);
        var program = own.Name;
        if (!File.Exists(from.Path)) throw new EtabsException($"{name} is no longer at {from.Path}.");
        if (Math.Abs((File.GetLastWriteTimeUtc(from.Path) - from.WrittenUtc.ToUniversalTime()).TotalSeconds) > 2)
            throw new EtabsException($"{name} was changed by someone else since the Engine read it (saved in {program}?), so it is not written over. Open it again, or Save As.");
        if (OpenIn(from.Path, own) is { } window)
            throw new EtabsException($"{name} is open in {window}, so the Engine does not write the file. Make the change in that window (CSI ProMax's tools there put it in through {program}'s own tables), or close the model there and save again.");
        bool written; IReadOnlyList<string> edits, refused; StructuralModel? saved; IReadOnlyList<string>? dropped = null, held = null, unproven = null, sapUnproven = null;
        IReadOnlyList<SapKept.Item> sapKept = [];
        try
        {
            if (sap) { var r = CsiProMax.ProgramFiles.SdbSave.Save(from.Path, ForSave, from.Path, blankShapes); (written, edits, refused, saved) = (r.Written, r.Edits, r.Refused, r.Saved); (sapUnproven, sapKept) = (r.NotProven, r.Kept); }
            else { var r = CsiProMax.ProgramFiles.EdbSave.Save(from.Path, ForSave, from.Path, blankShapes); (written, edits, refused, saved) = (r.Written, r.Edits, r.Refused, r.Saved); dropped = r.Dropped; held = r.Held; unproven = r.Unproven; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException or ArgumentException or KeyNotFoundException)
        { throw new EtabsException($"The model could not be saved into {name}: {ex.Message}."); }
        if (!written && refused.Count > 0)
            throw new EtabsException($"Not saved into {name}: {string.Join("; ", refused.Take(6))}{(refused.Count > 6 ? $" and {refused.Count - 6} more" : "")}.");
        // A change the writer has no step for and does not see (a work plane, rows put in through define_table_rows, slab
        // rebar on a SAFE model) left the file as it was and was said as "already holds the model": a silent drop
        // (0.4.115 SAFE every-option test on main, Ehab 2026-12-14). The model's own stamp says it changed since it was read;
        // a model shown in other units is left out, as its stamp then changes with every number.
        // Rows of the program's own definition tables that say only what the file's records hold (a load case's form rows
        // equal to the case define_load_case wrote: every-command run on 00-base, 2026-12-17) are named as held, not refused.
        var (rowsHeld, sapHolds) = (false, false);
        var places = sap ? null : CsiProMax.ProgramFiles.EdbSave.PanelPlaces(Model, from.Path);
        var inFile = !sap && CsiProMax.ProgramFiles.EdbSave.PanelsProven(from.Path); // ETABS keeps them as its own saves show (2026-12-30)
        var engineOnly = sap ? "" : PanelsKept.Said(Model, from.Path, places, inFile);
        var panelsChanged = !sap && PanelsKept.Changed(ForSave, from.Path, inFile);
        // What SAFE's forms set that its .FDB has no known place for goes into the Engine's file beside it, and is said.
        var kept = own == CsiProgram.Safe ? ForSave : null;
        var keptChanged = kept is not null && SafeKept.Changed(kept, from.Path);
        // The same for the design settings SAP2000's .SDB has no known place for.
        var sapKeptChanged = sap && SapKept.Changed(sapKept, from.Path);
        if (!written && refused.Count == 0 && !panelsChanged && !sapKeptChanged && SavedUnits is null
            && (keptChanged ? UnwrittenChange(from.Rest, SafeKept.RestStamp(Model)) : UnwrittenChange(from.Stamp, ModelFile.Stamp(Model)))) // a change of the kept rows alone is written below
            if (held is { Count: > 0 }) rowsHeld = true;
            // Nothing SAP2000's file has a line or a row for differs: the same values given again, or what only the Engine has (a work plane).
            // The file holds all it can, so the save is no refusal (Ahmed 2027-01-02: "there should be no refused saves"), and it is said.
            else if (sap) sapHolds = true;
            else if (!SaysTheSame(from.Path)) throw new EtabsException($"Not saved into {name}: the model changed since {name} was read, but the change is not one the Engine writes into {program}'s own file yet, so nothing was written (no line of its text and no row of its definition tables differs from {name}: the change is in what {program}'s file has no place for, such as a work plane).");
        // Slab panels and support lines. The program's own file is saved by now, so a file beside it that can't be written is said, not thrown.
        if (panelsChanged)
            try { PanelsKept.Write(ForSave, from.Path, inFile); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { engineOnly += $". {System.IO.Path.GetFileName(PanelsKept.FileFor(from.Path))} could not be written ({ex.Message}), so the slab panels and support lines are not saved"; }
        // The design values its own file has no place for are in its Comments and Log by now: the file beside it that an earlier version kept them in goes.
        if (own == CsiProgram.Etabs)
            try { CsiProMax.ProgramFiles.DesignKept.DropBeside(from.Path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { engineOnly += $". {System.IO.Path.GetFileName(CsiProMax.ProgramFiles.DesignKept.FileFor(from.Path))} could not be taken away ({ex.Message}); its design values are in the model's own file now"; }
        if (!sap && (written || panelsChanged)) engineOnly += KeepOpenable(from.Path, places!.Count > 0 && !inFile,
            panelsChanged || edits.Any(e => e.EndsWith(" deleted", StringComparison.Ordinal) && PanelObjects.Kinds.Any(k => k.Plan && e.StartsWith(k.Word + " ", StringComparison.Ordinal))));
        if (written && own == CsiProgram.Safe) engineOnly += KeepWithoutLayers(from.Path);
        // Written too when only the .FDB changed: the file beside it says which .FDB it is for.
        var keptLost = kept is not null && (keptChanged || written && File.Exists(SafeKept.FileFor(from.Path))) ? KeepBeside(kept, from.Path) : "";
        if (sap && (sapKeptChanged || written && sapKept.Count > 0)) keptLost = KeepBeside(sapKept, from.Path);
        // What the program adds of itself with a change is the model's from now on (the load case of a new load pattern, a
        // gravity pattern in the P-Delta set: the read-back differs from the model only by those, so the file's cases
        // and its text kept word for word are taken as they are).
        // The file read back is in the file's own units; a model shown in others takes it in those, or every rebar size
        // and load case the next save compares is a thousand times off (0.4.113 every-option run on the small sample in
        // kN, m: rebar size 6 then had DIA 6000 and was refused on every later save, Ehab 2026-12-07).
        if (saved is not null && SavedUnits is not null && !ModelUnits.Same(saved.Units, Model.Units)) saved = ModelUnits.Convert(saved, Model.Units);
        if (saved is not null)
        {
            Model.LoadCases = saved.LoadCases;
            // A SAP2000 file's model is the file read back (proven the same tables as the Engine's), so the next save
            // starts from exactly what the file holds.
            if (sap) { saved.Target = Model.Target; saved.ProgramVersion = Model.ProgramVersion; Model = saved; } else Model.Passthrough = saved.Passthrough;
        }
        // A new material or section gets the lines the program keeps for every one (a concrete's time dependence and
        // hysteresis): the read-back took them as the program's defaults, and the model takes them now, so the next save
        // compares like with like (every-command test, run copy 2026-12-05: add_concrete, then add_section).
        if (!sap && saved is not null && SavedUnits is null)
        {
            // The rows of the program's own tables a definition keeps (a material's damping and notes) stay the model's:
            // the file read back has them in its records, not as rows (every-command test on 00-base, 2026-12-14:
            // CPM-S355 lost its table rows on the save after define_material_data).
            static void KeepTables<T>(List<T> mine, List<T> theirs) where T : Definition
            {
                foreach (var d in theirs)
                    if (d.Tables is null && mine.Find(x => x.Name == d.Name) is { Tables: not null } old) d.Tables = old.Tables;
            }
            KeepTables(Model.Materials, saved.Materials);
            KeepTables(Model.FrameSections, saved.FrameSections);
            KeepTables(Model.ShellSections, saved.ShellSections);
            Model.Materials = saved.Materials;
            Model.FrameSections = saved.FrameSections;
            Model.ShellSections = saved.ShellSections;
            // A link property's form rows the same way: the written link is proven row by row against them, and the file
            // read back gives the program's own rows for it, so the next save does not take the same link for a change
            // (every-button test 2026-12-06: Gap, Hook, Rubber and Wen refused on the save after the one that wrote them).
            var tables = Model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            if (refused.Count == 0)
            foreach (var key in tables.Keys.Concat(saved.DefinitionTables?.Keys.AsEnumerable() ?? []).Where(k => k.StartsWith(EtabsLinkTables.Prefix, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
                if (saved.DefinitionTables?.GetValueOrDefault(key) is { } rows) tables[key] = rows; else tables.Remove(key);
        }
        // Shown in other units, the definitions are not taken whole (their numbers converted back would differ in the last
        // digits); the lines the program keeps for a new one whose words the model has none of are taken as they are, so
        // the next save does not find them only in the file (every-option test of 2026-12-14 on 00-base shown in m: the
        // setup's C30/37 time dependence and S355 hysteresis refused the case after it).
        if (!sap && saved is not null && SavedUnits is not null && refused.Count == 0)
        {
            static void Take<T>(List<T> mine, List<T> theirs) where T : Definition
            {
                foreach (var d in mine)
                {
                    if (theirs.Find(x => x.Name == d.Name) is not { } f) continue;
                    var words = d.Lines.SelectMany(l => l.Where((_, i) => i % 2 == 0)).ToHashSet(StringComparer.Ordinal);
                    foreach (var line in f.Lines.Where(l => l.Where((_, i) => i % 2 == 0).All(w => !words.Contains(w))))
                        if (line.Count > 0 && !line.Any(w => ModelUnits.KeywordDim(w) is { IsNone: false })) d.Lines.Add([.. line]);
                }
            }
            Take(Model.Materials, saved.Materials);
            Take(Model.FrameSections, saved.FrameSections);
            Take(Model.ShellSections, saved.ShellSections);
        }
        // A wall's ADDRESTRAINT is what the file says ("Yes" for every wall an .EDB holds, big-test R14): the model takes it,
        // so the next save does not read the file's wall as changed (0.4.113 small sample, Ehab 2026-12-07).
        if (!sap && saved is not null)
            foreach (var a in Model.AreaAssigns)
                if (Model.Areas.Find(x => x.Label == a.Label)?.Kind == AreaKind.Wall && saved.AreaOn(a.Label, a.Story) is { } f
                    && Word(f.Extra, "ADDRESTRAINT") is { } fileValue && Word(a.Extra, "ADDRESTRAINT") is { } ours && ours != fileValue)
                    foreach (var line in a.Extra) for (var i = 0; i + 1 < line.Count; i++) if (line[i] == "ADDRESTRAINT") line[i + 1] = fileValue;
        // A new null line takes the stations and mesh the program gives it (EdbSave adopts them on the model it saves,
        // which is a copy when the model is shown in other units): the next save then does not read them as a change
        // (0.4.115 every-option test on 00-base in mm shown in m: set_slab_line_release moment_right refused its "output
        // stations by spacing").
        if (!sap && saved is not null)
            foreach (var n in SlabDefs.NullLines(Model))
                if (Model.LineOn(n.Name, n.Story) is { Extra.Count: 0 } mine
                    && saved.LineOn(n.Name, n.Story) is { } theirs && theirs.Section == mine.Section)
                    mine.Extra = theirs.Extra.Select(x => x.ToList()).ToList();
        // A floor made an opening keeps none of the floor's own assignments in the file (its mesh, diaphragm and restraint),
        // and an area drawn with no section is an area without them: the model takes what the file says of it, so the next
        // save does not read them as a change (SAFE 20.1, 2026-12-23; ETABS the same day, every-option run on 00-base:
        // the save after quick_area_around_point with section None was refused, "area F7 at Story2: other assignments").
        if (!sap && saved is not null)
            foreach (var a in Model.AreaAssigns)
                if (saved.AreaOn(a.Label, a.Story) is { } f
                    && (SlabDefs.IsOpening(a) && SlabDefs.IsOpening(f)
                        || a.Section == "None" && f.Section == "None" && saved.Areas.Find(x => x.Label == a.Label)?.Kind == AreaKind.Null && Model.Areas.Find(x => x.Label == a.Label)?.Kind == AreaKind.Floor))
                {
                    a.Extra = f.Extra.Select(x => x.ToList()).ToList();
                    (a.Section, a.Diaphragm) = (f.Section, f.Diaphragm);
                }
        // The no-section area's own kind, once every story of it is taken.
        if (!sap && saved is not null)
            foreach (var area in Model.Areas.Where(x => x.Kind == AreaKind.Floor))
                if (saved.Areas.Find(x => x.Label == area.Label)?.Kind == AreaKind.Null && Model.AreaAssigns.Where(a => a.Label == area.Label).All(a => a.Section == "None"))
                    area.Kind = AreaKind.Null;
        if (written && from.Mended is not null) Tools.EngineRun.DropBeforeMend(this);
        // The joints a delete left alone, which the program deletes with the object.
        if (dropped is { Count: > 0 }) CsiProMax.ProgramFiles.EdbSave.DropLoneJoints(Model, dropped);
        // The joints of a design strip taken off stay in the file on their own; the Engine shows them, as it does once the file
        // is opened again, so they can be deleted or used (Model-A 061520, 2026-12-23). SAFE keeps a deleted floor's own corners the same
        // way, as points of the user's (the full test of 0.5.3, 2027-01-02).
        if (written && own == CsiProgram.Safe && edits.Any(e => e.StartsWith("delete area ", StringComparison.Ordinal) || e.StartsWith("delete frame ", StringComparison.Ordinal)
            || e.StartsWith("strip ", StringComparison.Ordinal) && e.EndsWith(" taken off", StringComparison.Ordinal)))
        {
            var alone = CsiProMax.ProgramFiles.EdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(from.Path), loneJoints: true);
            CsiProMax.ProgramFiles.EdbModel.TakeLoneJoints(Model, ModelUnits.Same(alone.Units, Model.Units) ? alone : ModelUnits.Convert(alone, Model.Units));
        }
        Model.OpenedFrom = new OpenedFromFile { Path = from.Path, WrittenUtc = File.GetLastWriteTimeUtc(from.Path), Stamp = ModelFile.Stamp(Model), Rest = SafeKept.RestStamp(Model) };
        Unsaved = keptLost.Length > 0; Revision++;
        if (written) Tools.EngineRun.SavedOver(this);
        var changes = edits.Count(e => !e.StartsWith("results cleared", StringComparison.Ordinal));
        var cleared = changes < edits.Count ? ", and its analysis results cleared as " + program + " does when a model is unlocked" : "";
        return LastSave = written ? $"Saved {changes} change(s) into {name}{cleared}{UnprovenSaid(sapUnproven, program)}{CsiProMax.ProgramFiles.EdbSave.NotProvenSaid(edits, program.ToString(), unproven)}{(kept is null ? "" : SafeKept.Said(kept, from.Path))}{SapKept.Said(sapKept)}{keptLost}{engineOnly}"
            : keptLost.Length > 0 ? $"{name} holds the rest of the model already{keptLost}{engineOnly}"
            : sapKeptChanged ? $"{name} holds the rest of the model already; the Engine's file beside it is saved{SapKept.Said(sapKept)}"
            : keptChanged ? $"{name} holds the rest of the model already; the Engine's file beside it is saved{SafeKept.Said(kept!, from.Path)}{engineOnly}"
            : panelsChanged ? $"{name} holds the rest of the model already; the slab panels and support lines are saved beside it{engineOnly}"
            : rowsHeld ? $"{name} already holds the model: the rows of {string.Join("; ", held!.Take(6))}{(held!.Count > 6 ? $" and {held.Count - 6} more" : "")} {HeldSaid}, and the file read back is the model; nothing to save{engineOnly}"
            : sapHolds ? $"{name} already holds the model; nothing to save. What was changed gives the values it has, or is something only the Engine has, such as a work plane, which stays with the Engine's model"
            : $"{name} already holds the model; nothing to save{engineOnly}";
    }

    /// <summary>True when the model says what the file says, only in another order or spacing: an insertion point or a slab
    /// design code set to the value it had already. Such a save was refused as a change the file has no place for (Ahmed's
    /// Model-A 062530, SAFE every-option rerun 2026-12-23); there is nothing to save.</summary>
    private bool SaysTheSame(string path)
    {
        if (ProgramModelOpen.ReadItself(path) is not { } read) return false;
        static string Plain(StructuralModel model)
        {
            var m = ModelFile.FromJson(ModelFile.ToJson(model));
            m.OpenedFrom = null;
            if (m.DefinitionTables is { Count: 0 }) m.DefinitionTables = null;
            if (m.Kept is { Count: 0 }) m.Kept = null;
            CsiProMax.ProgramFiles.EdbSave.PlainAssigns(m);
            // An assignment's keyword and value pairs, on one line or several.
            static List<List<string>> Pairs(List<List<string>> lines) => lines.All(l => l.Count % 2 == 0)
                ? lines.SelectMany(l => l.Chunk(2)).Select(p => p.ToList()).OrderBy(p => string.Join(" ", p), StringComparer.Ordinal).ToList() : lines;
            foreach (var a in m.LineAssigns) a.Extra = Pairs(a.Extra);
            foreach (var a in m.AreaAssigns) a.Extra = Pairs(a.Extra);
            foreach (var a in m.PointAssigns) a.Extra = Pairs(a.Extra);
            foreach (var p in m.Passthrough) p.Lines = p.Lines.Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")).ToList();
            m.Passthrough.RemoveAll(p => p.Lines.Count == 0);
            return ModelFile.ToJson(m);
        }
        return Plain(Model) == Plain(read.Model);
    }

    /// <summary>Writes the Engine's file beside a .FDB. The .FDB itself is saved by then, so a failure is said, not thrown: "" when it went well.</summary>
    static string KeepBeside(StructuralModel kept, string path) => KeepBeside(() => SafeKept.Write(kept, path), path);
    static string KeepBeside(IReadOnlyList<SapKept.Item> kept, string path) => KeepBeside(() => SapKept.Write(kept, path), path);
    static string KeepBeside(Action write, string path)
    {
        try { write(); return ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { return $". The Engine's file beside it, {System.IO.Path.GetFileName(SafeKept.FileFor(path))}, was not written ({ex.Message.TrimEnd('.')}), so those values are only in the open model: save again"; }
    }

    /// <summary>The file the model saves to: its program's own file (.EDB, .SDB, .FDB) when it was opened from or saved as
    /// one, else its text file; "" for a model never saved.</summary>
    public string FilePath => Path.Length > 0 ? Path : Model.OpenedFrom?.Path ?? "";

    /// <summary>
    /// Save As the program's own file (.EDB for ETABS, .SDB for SAP2000, .FDB for SAFE), with no program. The model is
    /// written into a copy of the file it was opened from, or, for a model started new, into a copy of the program's own
    /// save of the Engine's empty new model (BlankFiles): the writer then makes every difference as one of its proven
    /// edits and reads the file back, as Save does for an opened file. Nothing is left at <paramref name="path"/> when
    /// the writer refuses a change: the refusal is said. From then on Save writes into this file.
    /// </summary>
    public string SaveAsProgramFile(string path)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        var target = Model.Target is "" ? "etabs" : Model.Target;
        var own = target switch { "sap2000" => CsiProgram.Sap2000, "safe" => CsiProgram.Safe, _ => CsiProgram.Etabs };
        var wanted = CsiProMax.ProgramFiles.BlankFiles.Extension(target);
        if (ext != wanted)
            throw new EtabsException($"This model is for {own.Name}, whose model file is {wanted.ToUpperInvariant()}, not {ext.ToUpperInvariant()}. Change the program with File > Model For first, or save as {wanted.ToUpperInvariant()}.");
        path = System.IO.Path.GetFullPath(path);
        var name = System.IO.Path.GetFileName(path);
        if (OpenIn(path, own) is { } window) throw new EtabsException($"{name} is open in {window}, so the Engine does not write over it. Save under another name, or close it there first.");
        NotOverAnother(path);
        // The base: the program file the model came from (its records kept as they are), or the program's empty one.
        var from = Model.OpenedFrom is { Path.Length: > 0 } o && File.Exists(o.Path) && System.IO.Path.GetExtension(o.Path).Equals(wanted, StringComparison.OrdinalIgnoreCase) ? o : null;
        if (from is not null && Math.Abs((File.GetLastWriteTimeUtc(from.Path) - from.WrittenUtc.ToUniversalTime()).TotalSeconds) > 2)
            throw new EtabsException($"{System.IO.Path.GetFileName(from.Path)} was changed by someone else since the Engine read it, so the model cannot be saved from it. Open it again first.");
        var blank = from is null ? StartBytes(target) : null;
        if (from is null && blank is null)
            throw new EtabsException($"CSI ProMax has no empty {own.Name} file to start a new model's {wanted.ToUpperInvariant()} from: put {own.Name}'s own save of a small generic model (no client data) at {System.IO.Path.Combine(CsiProMax.ProgramFiles.BlankFiles.Folder, CsiProMax.ProgramFiles.BlankFiles.FileName(target))}, or open a {wanted.ToUpperInvariant()} that {own.Name} saved to work in its file. Until then a model started new in the Engine saves as {own.Name}'s text file.");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        // Written beside the target under a name of its own, and put in place only once the writer has proven it.
        var work = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, "~" + System.IO.Path.GetFileNameWithoutExtension(path) + " (CSI ProMax save)" + ext);
        var was = Model.OpenedFrom;
        var title = Model.Title; var units = SavedUnits;
        var given = false; // the first story, put in an empty model
        try
        {
            if (from is not null) File.Copy(from.Path, work, true);
            else
            {
                File.WriteAllBytes(work, blank!);
                // The generic model's own objects go first, in a write of their own, so none of the Engine's new objects
                // is read as one of them changed (its slab F1 and the Engine's F1, Ehab 2026-12-07); its stories, grids
                // and definitions stay for the second write, which makes the Engine's.
                var sapBlank = own == CsiProgram.Sap2000;
                var empty = sapBlank ? CsiProMax.ProgramFiles.SdbSave.Open(work) : CsiProMax.ProgramFiles.EdbSave.Open(work);
                // ETABS and SAFE keep no model without a story: an empty one is saved with the start file's first.
                if (!sapBlank && Model.Stories.Count == 1 && empty.Stories.Count > 1)
                {
                    Model.Stories.Add(new Story { Name = empty.Stories[1].Name, Height = ModelUnits.Convert(empty, Model.Units).Stories[1].Height });
                    given = true;
                }
                CsiProMax.ProgramFiles.BlankFiles.FirstWrite(empty, Model);
                var (emptied, why) = sapBlank
                    ? (CsiProMax.ProgramFiles.SdbSave.Save(work, empty, work) is var s ? (s.Written, s.Refused) : default)
                    : (CsiProMax.ProgramFiles.EdbSave.Save(work, empty, work) is var e ? (e.Written, e.Refused) : default);
                // Nothing written and nothing refused: the file has no objects already (saved model settings).
                if (!emptied && why.Count > 0) throw new EtabsException($"The empty {own.Name} file a new model starts from could not be made: {string.Join("; ", why.Take(6))}.");
                if (!sapBlank && CsiProMax.ProgramFiles.EdbSave.Open(work) is var named && CsiProMax.ProgramFiles.BlankFiles.FreeStoryNames(named, Model)
                    && CsiProMax.ProgramFiles.EdbSave.Save(work, named, work) is { Written: false } not)
                    throw new EtabsException($"The empty {own.Name} file's stories could not be renamed: {string.Join("; ", not.Refused.Take(6))}.");
                if (sapBlank)
                {
                    // Shown in other units than its own, the model is saved from the copy kept in its own (ForSave): both take them, each in its units. In
                    // U.S. units the saved one had none of them, and the save was refused (Ahmed 2027-01-02: no save is refused).
                    var start = CsiProMax.ProgramFiles.SdbSave.Open(work);
                    if (SavedUnits is { } saved && _own is { } kept && kept.Revision == Revision)
                    {
                        var inOwn = ModelFile.FromJson(kept.Json);
                        CsiProMax.ProgramFiles.BlankFiles.TakeMissing(inOwn, ModelUnits.Convert(start, saved));
                        _own = (ModelFile.ToJson(inOwn), Revision);
                    }
                    CsiProMax.ProgramFiles.BlankFiles.TakeMissing(Model, ModelUnits.Convert(start, Model.Units));
                }
                // The program names a model by its file, and its own new model has no title of its own: the Engine's
                // title is the file's name from now on, and none is written into the file (none of the program's saves
                // shows its title field changed).
                if (!sapBlank)
                {
                    var start = CsiProMax.ProgramFiles.EdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(work));
                    Model.Title = start.Title;
                    // The same name in Project Information (ModelEdit.New puts it there); every other item typed in its form is written.
                    if (Model.Passthrough.Find(x => x.Heading == "PROJECT INFORMATION") is { } project)
                        project.Lines = [.. project.Lines.Where(l => E2kText.Tokenize(l) is not ["PROJECTINFO", "MODELNAME", var held] || E2kText.Unquote(held) != title)];
                    if (own == CsiProgram.Etabs) CsiProMax.ProgramFiles.BlankFiles.StoryOptions(start, Model);
                    // The new model is worked in its own units and written in the file's, as an opened file shown in others is.
                    SavedUnits = ModelUnits.Same(start.Units, Model.Units) ? null : start.Units; _own = null;
                    Revision++;
                }
            }
            // The work copy's model is the base the changes are measured from: an opened file's own model, or the blank's.
            Model.OpenedFrom = new OpenedFromFile { Path = work, WrittenUtc = File.GetLastWriteTimeUtc(work), Stamp = was?.Stamp ?? "", Rest = was?.Rest ?? "" };
            // A new object is copied from the program's generic file, which has one of each: saved settings or another model
            // may lack a column or a grid line (SF1, SAS1).
            if (from is null) blankShapes = CsiProMax.ProgramFiles.BlankFiles.For(target) ?? blank;
            string? said;
            try { said = SaveIntoOpenedFile(); } finally { blankShapes = null; }
            File.Move(work, path, true);
            var keptLost = own == CsiProgram.Safe ? KeepBeside(ForSave, path) : "";
            if (own == CsiProgram.Safe)
                try { File.Delete(SafeKept.FileFor(work)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            // SAP2000's design settings kept beside the file go with it: the file is the same one, so what they say it is for stands.
            if (own == CsiProgram.Sap2000)
                try { if (File.Exists(SapKept.FileFor(work))) File.Move(SapKept.FileFor(work), SapKept.FileFor(path), true); else File.Delete(SapKept.FileFor(path)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { keptLost = $". The Engine's file beside it, {System.IO.Path.GetFileName(SapKept.FileFor(path))}, was not written ({ex.Message.TrimEnd('.')}): save again"; }
            if (own != CsiProgram.Sap2000) { PanelsKept.Write(ForSave, path, own == CsiProgram.Etabs); if (File.Exists(PanelsKept.FileFor(work))) File.Delete(PanelsKept.FileFor(work)); }
            if (own == CsiProgram.Etabs) CsiProMax.ProgramFiles.DesignKept.DropBeside(path);
            // The copy without slab panels and support lines goes with it under the new name.
            if (own != CsiProgram.Sap2000 && File.Exists(PanelsKept.CleanCopy(work))) File.Move(PanelsKept.CleanCopy(work), PanelsKept.CleanCopy(path), true);
            if (own == CsiProgram.Safe && CsiProMax.ProgramFiles.EdbSave.NoLayersCopy(work) is var single && File.Exists(single)) File.Move(single, CsiProMax.ProgramFiles.EdbSave.NoLayersCopy(path), true);
            // SAP2000's model name is its file's name (read from the file's path, not kept in it): the work copy's name
            // taken from the read-back goes, so the next Save does not see a name change (Ehab 2026-12-07).
            if (own == CsiProgram.Sap2000 && Model.Passthrough.Find(x => x.Heading == "PROJECT INFORMATION") is { } info)
                info.Lines = info.Lines.Select(l => l.Replace(E2kText.Quote(System.IO.Path.GetFileNameWithoutExtension(work)), E2kText.Quote(System.IO.Path.GetFileNameWithoutExtension(path)), StringComparison.Ordinal)).ToList();
            Model.OpenedFrom = new OpenedFromFile { Path = path, WrittenUtc = File.GetLastWriteTimeUtc(path), Stamp = ModelFile.Stamp(Model), Rest = SafeKept.RestStamp(Model) };
            Path = ""; Unsaved = keptLost.Length > 0; Revision++;
            LastSave = (said ?? "").Replace(System.IO.Path.GetFileName(work), name, StringComparison.Ordinal) + keptLost + (given ? $". It has the story {Model.Stories[1].Name}: {own.Name} keeps no model without one" : "");
            return path;
        }
        catch (Exception ex) when (ex is EtabsException or IOException or UnauthorizedAccessException)
        {
            Model.OpenedFrom = was;
            if (Model.Title != title) { Model.Title = title; Revision++; }
            if (from is null) SavedUnits = units;
            if (given) Model.Stories.RemoveAt(1);
            try { if (File.Exists(work)) File.Delete(work); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (ex is EtabsException) throw new EtabsException(ex.Message.Replace(System.IO.Path.GetFileName(work), name, StringComparison.Ordinal));
            throw new EtabsException($"The model could not be saved to {path}: {ex.Message}");
        }
    }

    private static string? Word(List<List<string>> extra, string key)
    {
        foreach (var line in extra) for (var i = 0; i + 1 < line.Count; i++) if (line[i] == key) return line[i + 1];
        return null;
    }

    /// <summary>The program window ("ETABS") that has this file open, told by its title; null when none has.</summary>
    internal static string? OpenIn(string path, CsiProgram? program = null)
    {
        program ??= CsiProgram.Etabs;
        var stem = System.IO.Path.GetFileNameWithoutExtension(path);
        System.Diagnostics.Process[] running;
        try { running = System.Diagnostics.Process.GetProcessesByName(program.ProcessName); }
        catch (InvalidOperationException) { return null; }
        try
        {
            foreach (var p in running)
            {
                string title;
                try { title = p.MainWindowTitle; } catch (InvalidOperationException) { continue; }
                if (title.Contains(stem, StringComparison.OrdinalIgnoreCase) && !title.Contains(ScratchProgram.RunMark, StringComparison.Ordinal))
                    return program.Name;
            }
            return null;
        }
        finally { foreach (var p in running) p.Dispose(); }
    }

    /// <summary>What the last text file (.e2k) saved had to leave out, by its object.</summary>
    public IReadOnlyList<string> LeftOut { get; private set; } = [];

    public string SaveAs(string path)
    {
        if (!path.EndsWith(".e2k", StringComparison.OrdinalIgnoreCase)) path = System.IO.Path.ChangeExtension(path, ".e2k");
        NotOverAnother(path);
        // The same guard the program's own files have: a model open in two Engine windows, or changed by someone else, is not written over unseen.
        if (Path.Length > 0 && string.Equals(path, Path, StringComparison.OrdinalIgnoreCase) && File.Exists(path) && (_textWritten is not { } read || Math.Abs((File.GetLastWriteTimeUtc(path) - read).TotalSeconds) > 2))
            throw new EtabsException($"{System.IO.Path.GetFileName(path)} was changed by another window or program since this model was opened or saved here, so it was not written over. Save this model under another name, or open the file again to see what changed.");
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            var saved = ForSave;
            // The same text as File > Export writes: the code loads and the design overwrites in ETABS's own words, and what it has
            // no word for is named (the build thread, 2026-12-24: Save As left the overwrites out without a word). // ETABS itself
            if (saved.Target is "etabs" or "") LeftOut = E2kWriter.ExportFile(ForText(), path);
            else { LeftOut = []; E2kWriter.WriteFile(saved, path); }
            ModelFile.Save(saved, ModelFile.PathFor(path, saved.Target), Workspace);
            ProgramFile = WriteProgramFile(path, saved);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { throw new EtabsException($"The model could not be saved to {path}: {ex.Message}"); }
        Path = path; _textWritten = WrittenAt(path); Unsaved = false; Revision++;
        Tools.EngineRun.SavedOver(this);
        return path;
    }

    /// <summary>
    /// The model written for a run in its program (CSI ProMax Engine's Analyze > Run): the .e2k at <paramref name="e2k"/>
    /// and its program's file beside it. The model's own file, name and revision are left as they are. Returns the file
    /// the program opens: the .e2k for ETABS, the .s2k for SAP2000, the .f2k for SAFE.
    /// </summary>
    public string WriteForRun(string e2k)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(e2k)!);
            E2kWriter.WriteFile(Model, e2k);
            // The Modeler's own file goes beside it: what the .e2k, .s2k or .f2k has no place for (the forms' table
            // rows, what the program's model held that its text file does not carry) goes in from it once the program
            // has opened the file. Without it a run lost all of that.
            ModelFile.Save(Model, ModelFile.PathFor(e2k, Model.Target));
            var left = new List<string>();
            var own = WriteProgramFile(e2k, Model, left);
            NotInText = left;
            if (Model.Target is not ("sap2000" or "safe")) return e2k;
            if (own.Length == 0) throw new EtabsException("SAFE takes one floor, and this model has no floor SAFE can take (slabs on one story).");
            return own;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { throw new EtabsException($"The model could not be written for the run to {e2k}: {ex.Message}"); }
    }

    /// <summary>The model's file for its own program, written beside the .e2k on every save: the .s2k for SAP2000, the
    /// .f2k (the floor with the most slab) for SAFE; "" for ETABS, whose file is the .e2k.</summary>
    public string ProgramFile { get; private set; } = "";

    /// <summary>What the last text file written for a run does not hold of the model, in the writer's words; the run says it (2026-12-30).</summary>
    public IReadOnlyList<string> NotInText { get; private set; } = [];

    private static string WriteProgramFile(string e2k, StructuralModel model, List<string>? left = null)
    {
        switch (model.Target)
        {
            case "sap2000":
            {
                var s2k = System.IO.Path.ChangeExtension(e2k, ".s2k");
                var written = CsiProMax.S2k.S2kWriter.WriteFile(model, s2k);
                left?.AddRange(written.Notes);
                return s2k;
            }
            case "safe":
            {
                // A model with no floor SAFE can take is saved without the .f2k: its .cpm and .e2k still hold it.
                try
                {
                    var f2k = System.IO.Path.ChangeExtension(e2k, ".f2k");
                    // SAFE takes one floor to a file: the busiest floor is the model's .f2k, and every other floor
                    // with slabs goes beside it as "<model> <story>.f2k", so no floor is left out.
                    var floors = CsiProMax.F2k.F2kWriter.WriteEveryFloor(model, new CsiProMax.F2k.F2kOptions());
                    left?.AddRange(floors[0].Notes);
                    if (floors.Count > 1) left?.Add($"only the floor {floors[0].Story} goes in; {floors.Count - 1} other floor(s) are in files of their own beside it.");
                    // Each floor's file carries the whole model, so opening any of them in the Modeler loses nothing.
                    File.WriteAllText(f2k, CsiProMax.CsiTables.EmbeddedModel.Attach(floors[0].Text, model), new System.Text.UTF8Encoding(false));
                    foreach (var floor in floors.Skip(1))
                    {
                        var name = System.IO.Path.GetFileNameWithoutExtension(e2k) + " " + string.Concat(floor.Story.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".f2k";
                        File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(f2k) ?? "", name), CsiProMax.CsiTables.EmbeddedModel.Attach(floor.Text, model), new System.Text.UTF8Encoding(false));
                    }
                    return f2k;
                }
                catch (ArgumentException) { return ""; }
            }
            default: return "";
        }
    }

    private static string FileName(string title)
    {
        var clean = new string(title.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' ? '-' : c).ToArray()).Trim();
        return clean.Length > 0 ? clean : "Untitled";
    }

    /// <summary>Opens an ETABS text file (.e2k, .$et), a SAP2000 one (.s2k, .$2k), a SAFE one (.f2k, .$fk) or a Modeler
    /// file (.cpme, .cpms, .cpmf, or an old .cpm).</summary>
    public static StructuralModel Load(string path) => Open(path).Model;

    /// <summary>What a file opens as: the model, whether it is exactly the model CSI ProMax saved (a .cpm, an .e2k, or a
    /// .s2k or .f2k it wrote), and what of another program's file has no place in the Modeler yet.</summary>
    public sealed record Opened(StructuralModel Model, bool Exact, IReadOnlyList<string> Notes);

    public static Opened Open(string path)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        switch (ext)
        {
            case ModelFile.Etabs or ModelFile.Sap2000 or ModelFile.Safe or ModelFile.Legacy: return new Opened(ModelFile.Load(path), true, []);
            case ".s2k" or ".$2k": { var r = CsiProMax.S2k.S2kReader.ReadFile(path); return new Opened(r.Model, r.Exact, r.Notes); }
            case ".f2k" or ".$fk": { var r = CsiProMax.F2k.F2kReader.ReadFile(path); return new Opened(r.Model, r.Exact, r.Notes); }
            default:
                // A program's text file saved under another extension: told apart by its first table.
                var head = File.ReadLines(path).Take(40).ToList();
                if (head.Exists(l => l.StartsWith("TABLE:", StringComparison.OrdinalIgnoreCase)))
                {
                    var text = File.ReadAllText(path);
                    var r = text.Contains("ProgramName=SAFE", StringComparison.OrdinalIgnoreCase) ? CsiProMax.F2k.F2kReader.Read(text, System.IO.Path.GetFileNameWithoutExtension(path)) : CsiProMax.S2k.S2kReader.Read(text, System.IO.Path.GetFileNameWithoutExtension(path));
                    return new Opened(r.Model, r.Exact, r.Notes);
                }
                return new Opened(E2kReader.ReadFile(path), true, []);
        }
    }

    /// <summary>The .e2k a model opened from this file saves to: the file itself for an .e2k; for the Modeler's own
    /// file (.cpme, .cpms, .cpmf or an old .cpm) the .e2k beside it, so Save writes its files in the same place again
    /// (an old .cpm then gets the new extension beside it, and is left as it was); for a .s2k or .f2k the Modeler saved
    /// (its own file beside it, the model carried in it), that model's .e2k; "" otherwise (a file another program
    /// wrote, a single floor's file), so it is never written over.</summary>
    public static string SavesTo(string path, Opened opened)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".e2k" or ".$et") return path;
        if (ModelFile.IsModelFile(path)) return System.IO.Path.ChangeExtension(path, ".e2k");
        if (opened.Exact && ext is ".s2k" or ".f2k" && ModelFile.Beside(path) is not null) return System.IO.Path.ChangeExtension(path, ".e2k");
        return "";
    }

    public void Refresh() { }
}
