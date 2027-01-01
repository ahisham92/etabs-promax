using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// What the Engine's window is sent after a change: only what changed. The whole model of a tower (51,240 frames) is 18 MB and
/// took 2 s to write out at every edit, undo and redo (Ahmed 2026-12-31: Yousef's speed in the Engine, in ETABS, SAP2000 and SAFE
/// models). The model's last few states are remembered as the rows the window has; a new one is compared with the state the window
/// is at, and the rows that differ go over. A window at a state no longer known is sent the whole model, as before.
/// The two tables that look at the whole model (Model Checks, Quantities) follow in an answer of their own, so they hold no edit up.
/// The rows are made from the kept copy of the undo steps (OfflineEtabs.ForView), so the model may move on meanwhile.
/// </summary>
public sealed class LiveView
{

    private static readonly string[] Late = ["Model Checks", "Quantities"];
    /// <summary>The Modeler's own tables come along with its model.</summary>
    public static readonly string[] Tables = ["Grid Definitions", FrameTable, AreaTable, .. Late, .. OfflineEtabs.LoadTables];
    private const string FrameTable = "Frame Assignments - Section Properties", AreaTable = "Area Assignments - Section Properties";
    /// <summary>The tables sent row by row; the others are short.</summary>
    private static readonly string[] RowTables = [FrameTable, AreaTable, .. OfflineEtabs.LoadTables];
    /// <summary>States remembered: a few windows may each be a step behind the other.</summary>
    private const int Most = 5;

    private readonly List<State> _states = [];
    private ICsiLink? _of;
    private static int _warm;

    public LiveView() { }
    /// <summary>For the warm-up's own small model: it has the state a page would open with.</summary>
    internal LiveView(OfflineEtabs link) => StateOf(link).Ready(null);

    /// <summary>The whole model, for the page as it opens and for a window at a state that is not known.</summary>
    public static JsonObject Whole(ICsiLink link) => link is OfflineEtabs
        ? Pack.Build(link, Tables, [], [], null, null, zip: false).Content
        : Pack.Build(link, [], [], [], null, null, withTables: false, zip: false).Content;

    /// <summary>The page of the open model.</summary>
    public string Page(OfflineEtabs link, bool chat)
    {
        var at = StateOf(link);
        var page = Pack.LiveViewerHtml(at.Whole(), at.Link.Revision, chat);
        // Its rows are made ready for the first edit, and once in a session what an edit runs through is too.
        _ = Task.Run(() =>
        {
            at.Ready(null);
            if (Interlocked.Exchange(ref _warm, 1) != 0) return;
            try { HandModel.WarmUp(at.Link.Model.Target); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("The warm-up stopped: " + ex.Message); } // the first edit is only slower then
        });
        return page;
    }

    /// <summary>
    /// The answer to the window's question "rev=12&amp;late=12" (the state it is at, and that of its two late tables): nothing when the
    /// model has not moved; {"rev","pack"} the whole model; {"rev","model","tables",...} what changed; {"rev","late":true,"tables"} the late tables.
    /// </summary>
    public byte[] Answer(OfflineEtabs link, string query)
    {
        int Asked(string name) => query.Split('&').Select(p => p.Split('=')).Where(p => p.Length == 2 && p[0] == name && int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            .Select(p => int.Parse(p[1], CultureInfo.InvariantCulture)).DefaultIfEmpty(-1).First();
        int rev = Asked("rev"), late = Asked("late");
        State? was, now;
        lock (_states)
        {
            now = StateOf(link);
            was = _states.Find(s => s.Link.Revision == rev);
        }
        if (now.Link.Revision == rev) return late < 0 || late == rev ? [] : now.LateTables();
        if (was is null || late < 0) return Encoding.UTF8.GetBytes(new JsonObject { ["rev"] = now.Link.Revision, ["pack"] = now.Whole() }.ToJsonString());
        was.Ready(null); now.Ready(was);
        return now.Since(was);
    }

    private State StateOf(OfflineEtabs link)
    {
        var at = link.ForView();
        lock (_states)
        {
            // Another model link starts again: its revisions are its own.
            if (!ReferenceEquals(_of, link)) { _states.Clear(); _of = link; }
            if (_states.Find(s => s.Link.Revision == at.Revision) is { } known) return known;
            var state = new State(at);
            _states.Add(state);
            if (_states.Count > Most) _states.RemoveAt(0);
            return state;
        }
    }

    /// <summary>The model at one revision, and its rows once they are asked for.</summary>
    private sealed class State(OfflineEtabs link)
    {
        public OfflineEtabs Link => link;
        private readonly object _gate = new(), _lateGate = new();
        private bool _ready, _asRead;
        private byte[]? _late;
        private List<PointRow> _points = [];
        /// <summary>The points as they are sent: a SAP2000 joint has its own name after its place (Pack).</summary>
        private List<(PointRow Point, string Own)> _named = [];
        private List<FrameRow> _frames = [];
        private List<AreaRow> _areas = [];
        private Drawing.AssignRows _beside = null!;
        private List<Assign> _f = [], _a = [], _j = [];
        private Dictionary<string, string> _small = [], _tables = [];
        private string _manifest = "";
        private Dictionary<string, TableData> _rows = [];
        private TableData[] _read = [];

        /// <summary>An object's assignments as they are sent, with the item they were made from: the same item says the same again.</summary>
        private readonly record struct Assign(string Name, string Json, object From);

        /// <summary>The whole model of this state, its joints in the order this state counts them in.</summary>
        public JsonObject Whole()
        {
            List<(PointRow Point, string Own)>? points = null;
            lock (_gate) { if (_ready) points = _named; else _asRead = true; }
            var whole = LiveView.Whole(link);
            if (points is not null) whole["model"]!["points"] = new JsonArray(points.Select(x => x.Point is var p && x.Own.Length > 0 ? new JsonArray(p.Name, R(p.X), R(p.Y), R(p.Z), x.Own) : (JsonNode)new JsonArray(p.Name, R(p.X), R(p.Y), R(p.Z))).ToArray());
            return whole;
        }

        // The joints come in the order of the objects that stand on them, so one object deleted moved thousands of them down the list and
        // all of those were sent. They keep the places they had; the new ones come last.
        private static List<PointRow> InPlace(List<PointRow> had, IReadOnlyList<PointRow> has)
        {
            var left = new Dictionary<string, PointRow>(has.Count);
            foreach (var p in has) left[p.Name] = p;
            var to = new List<PointRow>(has.Count);
            foreach (var p in had) if (left.Remove(p.Name, out var now)) to.Add(now == p ? p : now);
            if (left.Count > 0) foreach (var p in has) if (left.ContainsKey(p.Name)) to.Add(p);
            return to;
        }

        /// <summary>
        /// The joints after some objects came, went or moved: only the joints of those are looked at again, by the objects that still
        /// stand on them. Every joint of a tower worked out again took half of a delete's time (Ahmed 2026-12-31: under 0.3 s).
        /// Null: the levels, the plan's points or the joints' own assignments changed too, or too much did.
        /// </summary>
        private List<PointRow>? JointsNear(State like)
        {
            StructuralModel m = link.Model, o = like.Link.Model;
            if (!ReferenceEquals(o.Points, m.Points) || !ReferenceEquals(o.Stories, m.Stories) || !ReferenceEquals(o.PointAssigns, m.PointAssigns)) return null;
            // An item that is not drawn: the rows are not one to one.
            if (_frames.Count != m.LineAssigns.Count || _areas.Count != m.AreaAssigns.Count || like._frames.Count != o.LineAssigns.Count || like._areas.Count != o.AreaAssigns.Count) return null;
            static bool SameLine(FrameRow a, FrameRow b) => ReferenceEquals(a, b) || a.X1 == b.X1 && a.Y1 == b.Y1 && a.Z1 == b.Z1 && a.X2 == b.X2 && a.Y2 == b.Y2 && a.Z2 == b.Z2;
            List<ListRun> f = ListRuns.Of(like._frames, _frames, SameLine), a = ListRuns.Of(like._areas, _areas, (x, y) => ReferenceEquals(x, y) || x.Corners.SequenceEqual(y.Corners));
            if (f.Sum(x => x.Gone + x.Put) + a.Sum(x => x.Gone + x.Put) > 200) return null;
            static List<PointRow> Of(StructuralModel from, List<LineAssign> lines, List<AreaAssign> areas, List<PointAssign> own)
            {
                var some = from.AsItStands(); (some.LineAssigns, some.AreaAssigns, some.PointAssigns) = (lines, areas, own);
                return [.. new OfflineEtabs(some).Points()];
            }
            var moved = Of(o, [.. f.SelectMany(x => o.LineAssigns.GetRange(x.WasAt, x.Gone))], [.. a.SelectMany(x => o.AreaAssigns.GetRange(x.WasAt, x.Gone))], [])
                .Concat(Of(m, [.. f.SelectMany(x => m.LineAssigns.GetRange(x.NowAt, x.Put))], [.. a.SelectMany(x => m.AreaAssigns.GetRange(x.NowAt, x.Put))], [])).ToList();
            var names = moved.Select(p => p.Name).ToHashSet();
            // By their heights first, then nearer than any two points of the plan are told apart.
            var levels = moved.Select(p => p.Z).Distinct().ToArray();
            bool Near(double x, double y, double z)
            {
                foreach (var l in levels)
                    if (Math.Abs(l - z) < 0.01) { foreach (var p in moved) if (Math.Abs(p.X - x) < 0.01 && Math.Abs(p.Y - y) < 0.01 && Math.Abs(p.Z - z) < 0.01) return true; return false; }
                return false;
            }
            var lines = new List<LineAssign>(); var areas = new List<AreaAssign>();
            for (var i = 0; i < _frames.Count; i++) if (_frames[i] is var r && (Near(r.X1, r.Y1, r.Z1) || Near(r.X2, r.Y2, r.Z2))) lines.Add(m.LineAssigns[i]);
            for (var i = 0; i < _areas.Count; i++) foreach (var (x, y, z) in _areas[i].Corners) if (Near(x, y, z)) { areas.Add(m.AreaAssigns[i]); break; }
            var now = Of(m, lines, areas, m.PointAssigns.FindAll(x => names.Contains(x.Point + "@" + x.Story))).Where(p => names.Contains(p.Name)).ToDictionary(p => p.Name);
            var to = new List<PointRow>(like._points.Count + now.Count);
            foreach (var p in like._points)
                if (!names.Contains(p.Name)) to.Add(p);
                else if (now.Remove(p.Name, out var n)) to.Add(n == p ? p : n);
            foreach (var p in moved) if (now.Remove(p.Name, out var n)) to.Add(n);
            return to;
        }

        public void Ready(State? like)
        {
            lock (_gate)
            {
                if (_ready) return;
                var m = link.Model;
                var tables = new TableData?[RowTables.Length];
                // Each part goes over the whole model once, and none of them changes it. A part whose lists are the ones of the state
                // before is that state's own: the kept copy gives a list that changed a new one, so the same list says the same.
                var o = like?.Link.Model;
                bool Kept(params Func<StructuralModel, object?>[] lists) => o is not null && lists.All(l => ReferenceEquals(l(o), l(m)));
                bool frames = Kept(x => x.Points, x => x.Lines, x => x.Stories, x => x.LineAssigns), areas = Kept(x => x.Points, x => x.Areas, x => x.Stories, x => x.AreaAssigns);
                // Of a list that changed, only the items that did are worked out again (the kept copy keeps the others as they are).
                List<R>? Patched<T, R>(List<T> had, List<T> has, IReadOnlyList<R> rows, Action<StructuralModel, List<T>> put, Func<OfflineEtabs, IReadOnlyList<R>> read) where T : class
                {
                    if (rows.Count != had.Count) return null; // an item that is not drawn: the rows are not one to one
                    var runs = ListRuns.Of(had, has, ReferenceEquals);
                    var items = runs.SelectMany(x => has.GetRange(x.NowAt, x.Put)).ToList();
                    if (items.Count > has.Count / 4) return null;
                    var some = m.AsItStands(); put(some, items);
                    IReadOnlyList<R> made = items.Count == 0 ? [] : read(new OfflineEtabs(some, link.Path));
                    if (made.Count != items.Count) return null;
                    var to = new List<R>(has.Count);
                    int from = 0, at = 0;
                    foreach (var x in runs)
                    {
                        while (from < x.WasAt) to.Add(rows[from++]);
                        for (var i = 0; i < x.Put; i++) to.Add(made[at++]);
                        from += x.Gone;
                    }
                    while (from < rows.Count) to.Add(rows[from++]);
                    return to;
                }
                bool lines = !frames && Kept(x => x.Points, x => x.Lines, x => x.Stories), slabs = !areas && Kept(x => x.Points, x => x.Areas, x => x.Stories);
                List<R>? Lines<R>(IReadOnlyList<R> rows, Func<OfflineEtabs, IReadOnlyList<R>> read) => lines ? Patched(o!.LineAssigns, m.LineAssigns, rows, (x, some) => x.LineAssigns = some, read) : null;
                List<R>? Slabs<R>(IReadOnlyList<R> rows, Func<OfflineEtabs, IReadOnlyList<R>> read) => slabs ? Patched(o!.AreaAssigns, m.AreaAssigns, rows, (x, some) => x.AreaAssigns = some, read) : null;
                TableData Rows0(int i, List<string[]>? rows) => rows is null ? link.ReadTable(RowTables[i], null, null) : like!._read[i] with { Rows = rows };
                Parallel.Invoke(
                    () => _frames = frames ? like!._frames : Lines(like?._frames ?? [], x => x.Frames()) ?? [.. link.Frames()],
                    () => _areas = areas ? like!._areas : Slabs(like?._areas ?? [], x => x.Areas()) ?? [.. link.Areas()],
                    () => _beside = new Drawing.AssignRows(m),
                    () => tables[0] = frames ? like!._read[0] : Rows0(0, lines ? Lines(like!._read[0].Rows, x => x.ReadTable(RowTables[0], null, null).Rows) : null),
                    () => tables[1] = areas ? like!._read[1] : Rows0(1, slabs ? Slabs(like!._read[1].Rows, x => x.ReadTable(RowTables[1], null, null).Rows) : null),
                    () =>
                    {
                        // The slabs' uniform loads come from their load sets too; the others are each of one list.
                        for (var i = 2; i < RowTables.Length; i++)
                            tables[i] = RowTables[i] switch
                            {
                                var n when n.StartsWith("Frame Loads", StringComparison.Ordinal) && Kept(x => x.LineLoads) => like!._read[i],
                                var n when n.StartsWith("Joint Loads", StringComparison.Ordinal) && Kept(x => x.PointLoads) => like!._read[i],
                                "Shell Loads - Temperature" when Kept(x => x.AreaLoads) => like!._read[i],
                                "Shell Loads - Uniform" when Kept(x => x.AreaLoads, x => x.Passthrough) => like!._read[i],
                                var n => link.ReadTable(n, null, null),
                            };
                    });
                _read = tables!;
                // The joints are the ends and corners of the objects: a new section moves none of them.
                var stay = Kept(x => x.Points, x => x.Stories, x => x.PointAssigns)
                    && (frames || _frames.Count == like!._frames.Count && !_frames.Where((f, i) => like._frames[i] is var g && !(f.X1 == g.X1 && f.Y1 == g.Y1 && f.Z1 == g.Z1 && f.X2 == g.X2 && f.Y2 == g.Y2 && f.Z2 == g.Z2)).Any())
                    && (areas || _areas.Count == like!._areas.Count && !_areas.Where((x, i) => !x.Corners.SequenceEqual(like._areas[i].Corners)).Any());
                Parallel.Invoke(
                    () =>
                    {
                        _points = stay ? like!._points : like is null || _asRead ? [.. link.Points()] : JointsNear(like) is { } near ? near : InPlace(like._points, link.Points());
                        var own = SapOtherObjects.OwnJointNames(m);
                        _named = _points.ConvertAll(p => (p, own(p.X, p.Y, p.Z) is { Length: > 0 } o && o != p.Name ? o : ""));
                    },
                    () => _f = Rows(m.LineAssigns, like?._f, like, "LINE", x => (x.Label, x.Story), _beside.Of),
                    () => _a = Rows(m.AreaAssigns, like?._a, like, "AREA", x => (x.Label, x.Story), _beside.Of),
                    () => _j = Rows(m.PointAssigns, like?._j, like, "POINT", x => (x.Point, x.Story), _beside.Of));
                for (var i = 0; i < RowTables.Length; i++) if (tables[i]!.Rows.Count > 0) _rows[RowTables[i]] = tables[i]!;
                var rest = Pack.Build(link, ["Grid Definitions"], [], [], null, null, zip: false,
                    given: new Pack.ViewRows(_points, _frames, _areas, [new("Story Definitions", "Story Definitions", m.Stories.Count < 2), new("Grid Definitions", "Grid Definitions", m.Grids.Count == 0)], _rows.Count)).Content;
                foreach (var (k, v) in rest["model"]!.AsObject()) _small[k] = v?.ToJsonString() ?? "null";
                foreach (var (k, v) in rest["tables"]!.AsObject()) _tables[k] = v!.ToJsonString();
                var manifest = rest["manifest"]!.AsObject();
                foreach (var k in new[] { "created", "timing", "read_rows" }) manifest.Remove(k); // when and how it was read, not what
                _manifest = manifest.ToJsonString();
                _ready = true;
            }
        }

        private List<Assign> Rows<T>(List<T> items, List<Assign>? had, State? like, string type, Func<T, (string Label, string Story)> name, Func<T, JsonObject> row) where T : class
        {
            var to = new List<Assign>(items.Count);
            int at = 0, off = 0;
            foreach (var x in items)
            {
                // The one it was, looked for where it stood, moved by what was put in or taken out before it.
                if (had is not null)
                {
                    int Same(int i) => i >= 0 && i < had.Count && ReferenceEquals(had[i].From, x) ? i : -1;
                    var i = Same(at + off);
                    for (var k = 1; i < 0 && k <= 3; k++) { i = Same(at + off + k); if (i < 0) i = Same(at + off - k); }
                    if (i < 0) i = Same(had.Count - items.Count + at);
                    if (i >= 0) off = i - at;
                    var (label, story) = name(x);
                    if (i >= 0 && _beside.Beside(like!._beside, type, label, story)) { to.Add(had[i]); at++; continue; }
                }
                var (l, s) = name(x);
                to.Add(new Assign(Drawing.AssignRows.N(l, s), row(x).ToJsonString(), x));
                at++;
            }
            return to;
        }

        private static double R(double v) => Math.Round(v, 5);

        /// <summary>What takes a window from <paramref name="was"/> to this state.</summary>
        public byte[] Since(State was)
        {
            using var to = new MemoryStream();
            using (var w = new Utf8JsonWriter(to, new JsonWriterOptions { SkipValidation = true }))
            {
                w.WriteStartObject();
                w.WriteNumber("rev", link.Revision);
                if (_manifest != was._manifest) { w.WritePropertyName("manifest"); w.WriteRawValue(_manifest, true); }
                w.WriteStartObject("model");
                Runs(w, "points", was._named, _named, (a, b) => a == b, x => { var p = x.Point; w.WriteStartArray(); w.WriteStringValue(p.Name); w.WriteNumberValue(R(p.X)); w.WriteNumberValue(R(p.Y)); w.WriteNumberValue(R(p.Z)); if (x.Own.Length > 0) w.WriteStringValue(x.Own); w.WriteEndArray(); });
                Runs(w, "frames", was._frames, _frames, (a, b) => a == b, f =>
                {
                    w.WriteStartArray(); w.WriteStringValue(f.Name); w.WriteStringValue(f.Kind); w.WriteStringValue(f.Section); w.WriteStringValue(f.Story);
                    foreach (var v in (ReadOnlySpan<double>)[f.X1, f.Y1, f.Z1, f.X2, f.Y2, f.Z2]) w.WriteNumberValue(R(v));
                    w.WriteEndArray();
                });
                Runs(w, "areas", was._areas, _areas, (a, b) => a.Name == b.Name && a.Section == b.Section && a.Kind == b.Kind && a.Corners.SequenceEqual(b.Corners), a =>
                {
                    w.WriteStartObject(); w.WriteString("n", a.Name); w.WriteString("k", a.Kind); w.WriteString("s", a.Section); w.WriteStartArray("c");
                    foreach (var c in a.Corners) { w.WriteNumberValue(R(c.X)); w.WriteNumberValue(R(c.Y)); w.WriteNumberValue(R(c.Z)); }
                    w.WriteEndArray(); w.WriteEndObject();
                });
                w.WriteEndObject();
                w.WriteStartObject("assign");
                Named(w, "f", was._f, _f, true); Named(w, "a", was._a, _a, true); Named(w, "j", was._j, _j, false);
                w.WriteEndObject();
                Changed(w, "whole", was._small, _small);
                w.WriteStartObject("rows");
                foreach (var name in RowTables)
                {
                    var (a, b) = (was._rows.GetValueOrDefault(name), _rows.GetValueOrDefault(name));
                    if (a is null || b is null) continue; // new or gone: whole, below
                    Runs(w, name, a.Rows, b.Rows, (x, y) => ReferenceEquals(x, y) || x.AsSpan().SequenceEqual(y), r => Row(w, r));
                }
                w.WriteEndObject();
                w.WriteStartObject("tables");
                foreach (var name in RowTables)
                    if (was._rows.ContainsKey(name) != _rows.ContainsKey(name)) { if (_rows.TryGetValue(name, out var t)) Table(w, name, t); else w.WriteNull(name); }
                Changes(w, was._tables, _tables);
                w.WriteEndObject();
                w.WriteEndObject();
            }
            return to.ToArray();
        }

        /// <summary>The tables that look at the whole model.</summary>
        public byte[] LateTables()
        {
            lock (_lateGate)
            {
                if (_late is not null) return _late;
                using var to = new MemoryStream();
                using (var w = new Utf8JsonWriter(to, new JsonWriterOptions { SkipValidation = true }))
                {
                    w.WriteStartObject(); w.WriteNumber("rev", link.Revision); w.WriteBoolean("late", true); w.WriteStartObject("tables");
                    foreach (var name in Late) if (link.ReadTable(name, null, null) is { Rows.Count: > 0 } t) Table(w, name, t); else w.WriteNull(name);
                    w.WriteEndObject(); w.WriteEndObject();
                }
                return _late = to.ToArray();
            }
        }

        private static void Table(Utf8JsonWriter w, string name, TableData t)
        {
            w.WriteStartObject(name); w.WriteString("name", name);
            w.WritePropertyName("fields"); Row(w, t.Fields);
            w.WriteStartArray("rows"); foreach (var r in t.Rows) Row(w, r); w.WriteEndArray();
            w.WriteEndObject();
        }

        private static void Row(Utf8JsonWriter w, IReadOnlyList<string> r) { w.WriteStartArray(); foreach (var v in r) w.WriteStringValue(v); w.WriteEndArray(); }

        // [[at, how many go, [the ones that come]], ...], from the first to the last: "at" counts in the list as it will be.
        private static void Runs<T>(Utf8JsonWriter w, string name, IReadOnlyList<T> was, IReadOnlyList<T> now, Func<T, T, bool> same, Action<T> item)
        {
            var runs = ListRuns.Of(was, now, same);
            if (runs.Count == 0) return;
            w.WriteStartArray(name);
            foreach (var r in runs)
            {
                w.WriteStartArray(); w.WriteNumberValue(r.NowAt); w.WriteNumberValue(r.Gone); w.WriteStartArray();
                for (var i = 0; i < r.Put; i++) item(now[r.NowAt + i]);
                w.WriteEndArray(); w.WriteEndArray();
            }
            w.WriteEndArray();
        }

        // {"gone":[names], "set":{name: assignments}, "names": the runs of the names in their order (each one's uid is its place)}.
        private static void Named(Utf8JsonWriter w, string part, List<Assign> was, List<Assign> now, bool order)
        {
            var runs = ListRuns.Of(was, now, (a, b) => a.Json == b.Json && a.Name == b.Name);
            if (runs.Count == 0) return;
            w.WriteStartObject(part);
            w.WriteStartArray("gone");
            foreach (var r in runs)
            {
                var stay = now.GetRange(r.NowAt, r.Put).Select(x => x.Name).ToHashSet();
                for (var i = 0; i < r.Gone; i++) if (!stay.Contains(was[r.WasAt + i].Name)) w.WriteStringValue(was[r.WasAt + i].Name);
            }
            w.WriteEndArray();
            w.WriteStartObject("set");
            foreach (var r in runs) for (var i = 0; i < r.Put; i++) { w.WritePropertyName(now[r.NowAt + i].Name); w.WriteRawValue(now[r.NowAt + i].Json, true); }
            w.WriteEndObject();
            if (order) Runs(w, "names", was, now, (a, b) => a.Name == b.Name, x => w.WriteStringValue(x.Name));
            w.WriteEndObject();
        }

        private static void Changed(Utf8JsonWriter w, string name, Dictionary<string, string> was, Dictionary<string, string> now)
        {
            w.WriteStartObject(name); Changes(w, was, now); w.WriteEndObject();
        }

        private static void Changes(Utf8JsonWriter w, Dictionary<string, string> was, Dictionary<string, string> now)
        {
            foreach (var (k, v) in now) if (!was.TryGetValue(k, out var had) || had != v) { w.WritePropertyName(k); w.WriteRawValue(v, true); }
            foreach (var k in was.Keys) if (!now.ContainsKey(k)) w.WriteNull(k);
        }
    }
}
