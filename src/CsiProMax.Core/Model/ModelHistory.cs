using System.Linq.Expressions;
using System.Reflection;

namespace CsiProMax.Model;

/// <summary>What one edit changed in a model: only the items that differ, before and after. It goes back and forward.</summary>
internal sealed class ModelStep
{
    internal abstract class Change
    {
        /// <summary>The model's part it is about ("LineAssigns").</summary>
        public abstract string Name { get; }
        public abstract int Items { get; }
        /// <summary>Puts the part as it was before (back) or after the edit; a model that others may change gets copies.</summary>
        public abstract void Put(StructuralModel m, bool back, bool copies);
    }

    public List<Change> Changes { get; } = [];
    public int Items => Changes.Sum(c => c.Items);

    /// <summary>The differences between the model as it was kept and as it is; the kept one is brought up to date with them. Null when there are none.</summary>
    public static ModelStep? Take(StructuralModel kept, StructuralModel now)
    {
        var step = new ModelStep();
        foreach (var part in ModelPart.All) if (part.Take(kept, now) is { } change) step.Changes.Add(change);
        return step.Changes.Count == 0 ? null : step;
    }

    public void Put(StructuralModel m, bool back, bool copies) { foreach (var c in Changes) c.Put(m, back, copies); }
}

/// <summary>One part (a field) of the model.</summary>
internal abstract class ModelPart(string name)
{
    public string Name => name;
    public abstract ModelStep.Change? Take(StructuralModel kept, StructuralModel now);

    /// <summary>The file the model was opened from is not one of them: a save moves it on, and an undo after the save must not
    /// make the Engine think that the file is still the older one.</summary>
    public static readonly IReadOnlyList<ModelPart> All = PartMaker.Fields(typeof(StructuralModel))
        .Where(f => f.Name != $"<{nameof(StructuralModel.OpenedFrom)}>k__BackingField")
        .Select(f => (ModelPart)Activator.CreateInstance(
            f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(List<>) && !PartMaker.Beside(f) ? typeof(ListPart<>).MakeGenericType(f.FieldType.GetGenericArguments()) : typeof(ValuePart<>).MakeGenericType(f.FieldType), f)!)
        .ToList();

    private static string Clean(FieldInfo f) => f.Name.StartsWith('<') ? f.Name[1..f.Name.IndexOf('>')] : f.Name;
    private static (Func<StructuralModel, V> Get, Action<StructuralModel, V> Set) Access<V>(FieldInfo f)
    {
        var m = Expression.Parameter(typeof(StructuralModel)); var v = Expression.Parameter(typeof(V));
        return (Expression.Lambda<Func<StructuralModel, V>>(Expression.Field(m, f), m).Compile(), Expression.Lambda<Action<StructuralModel, V>>(Expression.Assign(Expression.Field(m, f), v), m, v).Compile());
    }

    private sealed class ValuePart<V>(FieldInfo f) : ModelPart(Clean(f))
    {
        private readonly (Func<StructuralModel, V> Get, Action<StructuralModel, V> Set) _at = Access<V>(f);
        private readonly bool _beside = PartMaker.Beside(f);

        public override ModelStep.Change? Take(StructuralModel kept, StructuralModel now)
        {
            V was = _at.Get(kept), at = _at.Get(now);
            if (_beside ? ReferenceEquals(was, at) : Part<V>.Same(was, at)) return null;
            var copy = _beside ? at : Part<V>.Copy(at, was);
            _at.Set(kept, copy);
            return new ValueChange(this, was, copy);
        }

        private sealed class ValueChange(ValuePart<V> part, V was, V now) : ModelStep.Change
        {
            public override string Name => part.Name;
            public override int Items => 1;
            public override void Put(StructuralModel m, bool back, bool copies) => part._at.Set(m, copies && !part._beside ? Part<V>.Copy(back ? was : now, default) : back ? was : now);
        }
    }

    private sealed class ListPart<E>(FieldInfo f) : ModelPart(Clean(f))
    {
        private readonly (Func<StructuralModel, List<E>?> Get, Action<StructuralModel, List<E>?> Set) _at = Access<List<E>?>(f);

        private sealed record Run(int WasAt, int NowAt, E[] Was, E[] Now);

        public override ModelStep.Change? Take(StructuralModel kept, StructuralModel now)
        {
            List<E>? was = _at.Get(kept), at = _at.Get(now);
            if (was is null || at is null)
            {
                if (was is null && at is null) return null;
                var copy = Part<List<E>?>.Copy(at, null);
                _at.Set(kept, copy);
                return new WholeChange(this, was, copy);
            }
            var runs = Runs(was, at);
            if (runs.Count == 0) return null;
            _at.Set(kept, Put(was, runs, back: false, copies: false));
            return new ListChange(this, runs);
        }

        // What differs, in order. Items taken out or put in are found by looking a little ahead for where the lists agree again.
        private static List<Run> Runs(List<E> was, List<E> now)
        {
            var runs = new List<Run>();
            var same = Part<E>.Same;
            int i = 0, j = 0, endI = was.Count, endJ = now.Count;
            while (i < endI && j < endJ && same(was[i], now[j])) { i++; j++; }
            while (endI > i && endJ > j && same(was[endI - 1], now[endJ - 1])) { endI--; endJ--; }
            long looks = 4_000_000; // then the rest is one run
            while (i < endI || j < endJ)
            {
                if (i < endI && j < endJ && same(was[i], now[j])) { i++; j++; continue; }
                int stepI = -1, stepJ = -1, leftI = endI - i, leftJ = endJ - j;
                if (leftI == 0 || leftJ == 0) (stepI, stepJ) = (leftI, leftJ);
                else if (leftI == leftJ) (stepI, stepJ) = (1, 1);
                else
                {
                    var most = Math.Abs(leftI - leftJ);
                    for (var k = 1; k <= most && looks > 0; k++, looks--)
                    {
                        if (leftI > leftJ ? k < leftI && same(was[i + k], now[j]) : k < leftJ && same(was[i], now[j + k])) { (stepI, stepJ) = leftI > leftJ ? (k, 0) : (0, k); break; }
                    }
                    if (stepI < 0) (stepI, stepJ) = looks <= 0 ? (leftI, leftJ) : (1, 1);
                }
                var old = was.GetRange(i, stepI).ToArray();
                var next = new E[stepJ];
                for (var k = 0; k < stepJ; k++) next[k] = Part<E>.Copy(now[j + k], stepI == stepJ ? old[k] : default);
                if (runs.Count > 0 && runs[^1] is var last && last.WasAt + last.Was.Length == i && last.NowAt + last.Now.Length == j && last.Was.Length < 64)
                    runs[^1] = new Run(last.WasAt, last.NowAt, [.. last.Was, .. old], [.. last.Now, .. next]);
                else runs.Add(new Run(i, j, old, next));
                i += stepI; j += stepJ;
            }
            return runs;
        }

        private static List<E> Put(List<E> from, List<Run> runs, bool back, bool copies)
        {
            var to = new List<E>(from.Count + 16);
            var at = 0;
            foreach (var r in runs)
            {
                var (start, gone, put) = back ? (r.NowAt, r.Now.Length, r.Was) : (r.WasAt, r.Was.Length, r.Now);
                while (at < start) to.Add(from[at++]);
                foreach (var x in put) to.Add(copies ? Part<E>.Copy(x, default) : x);
                at += gone;
            }
            while (at < from.Count) to.Add(from[at++]);
            return to;
        }

        private sealed class ListChange(ListPart<E> part, List<Run> runs) : ModelStep.Change
        {
            public override string Name => part.Name;
            public override int Items { get; } = runs.Sum(r => r.Was.Length + r.Now.Length);
            public override void Put(StructuralModel m, bool back, bool copies)
            {
                var list = part._at.Get(m)!;
                var to = ListPart<E>.Put(list, runs, back, copies);
                // The live model keeps its own list: a form or a loop may hold it.
                if (copies) { list.Clear(); list.AddRange(to); } else part._at.Set(m, to);
            }
        }

        private sealed class WholeChange(ListPart<E> part, List<E>? was, List<E>? now) : ModelStep.Change
        {
            public override string Name => part.Name;
            public override int Items { get; } = (was?.Count ?? 0) + (now?.Count ?? 0);
            public override void Put(StructuralModel m, bool back, bool copies) => part._at.Set(m, copies ? Part<List<E>?>.Copy(back ? was : now, null) : back ? was : now);
        }
    }
}

/// <summary>
/// The undo steps of one open model. Beside the model stands a copy of it as it was after the last step, which only this class
/// changes: an edit is what differs between the two, so nothing is copied before an edit, a step holds only the changed
/// items, and an edit made by anyone (a form, a table, the chat) is a step like any other. A step's items and the
/// copy's are the same objects and are never changed, only replaced: who draws or saves from the copy can tell a changed item by its reference.
/// </summary>
public sealed class ModelHistory
{
    /// <summary>One change of the model. No name: it went along with another (a save's own numbering), and is undone with it.</summary>
    private sealed class Entry
    {
        public string? What;
        public ModelStep? Step;
        /// <summary>Another model was opened: the one on the other side of the step, with its file.</summary>
        public StructuralModel? Other; public string OtherPath = ""; public object? OtherTag;
        public Units Units = new();
        public int Items => Step?.Items ?? 0;
    }

    /// <summary>Steps kept, items kept in all of them (an edit of every frame of a large tower is 100,000), and whole models kept.</summary>
    public const int Depth = 100, MostItems = 6_000_000, MostModels = 4;

    private readonly List<Entry> _undo = [], _redo = [];
    private readonly Dictionary<string, int> _moved = [];

    public ModelHistory(StructuralModel model, string path) { Kept = null!; Follow(model, path); }

    /// <summary>The model as it was after the last step. Not to be changed.</summary>
    public StructuralModel Kept { get; private set; }
    public string Path { get; private set; } = "";
    /// <summary>What the owner keeps with the model that stands (the units it is saved in): each opened model has its own.</summary>
    public object? Tag { get; set; }
    /// <summary>Goes up with every change seen.</summary>
    public int Version { get; private set; }
    /// <summary>The <see cref="Version"/> at which a part of the model ("LineAssigns") last changed.</summary>
    public int MovedAt(string part) => _moved.GetValueOrDefault(part, _all);
    private int _all;

    /// <summary>The names of the steps that can be undone and redone, the next one first.</summary>
    public IReadOnlyList<string> Undos => Names(_undo);
    public IReadOnlyList<string> Redos => Names(_redo);
    private static List<string> Names(List<Entry> from) { var l = new List<string>(); for (var i = from.Count - 1; i >= 0; i--) if (from[i].What is { } w) l.Add(w); return l; }
    /// <summary>The items all steps hold together (tests, and the memory they take).</summary>
    public int Items => _undo.Sum(e => e.Items) + _redo.Sum(e => e.Items);

    public void Clear() { _undo.Clear(); _redo.Clear(); }

    private void Moved(ModelStep step) { Version++; foreach (var c in step.Changes) _moved[c.Name] = Version; }

    private void Follow(StructuralModel model, string path)
    {
        Kept = Part<StructuralModel>.Copy(model, null);
        Kept.OpenedFrom = model.OpenedFrom;
        Path = path; Version++; _all = Version; _moved.Clear();
    }

    /// <summary>The model is shown in other units: every number is another, and nothing was edited.</summary>
    public void Shown(StructuralModel model) => Follow(model, Path);

    /// <summary>What changed since the last call becomes a step (null: one that is undone with the step before it). False when nothing did.</summary>
    public bool Take(StructuralModel model, string path, string? what)
    {
        Path = path;
        var units = Kept.Units;
        var step = ModelStep.Take(Kept, model);
        Kept.OpenedFrom = model.OpenedFrom;
        if (step is null) return false;
        Moved(step);
        Add(new Entry { What = what, Step = step, Units = Same(units, Kept.Units) ? units : Kept.Units });
        return true;
    }

    /// <summary>Another model stands in the place of this one (File > New Model, Open): one step, which holds the whole model it replaced.</summary>
    public void Replaced(StructuralModel model, string path, string what)
    {
        Add(new Entry { What = what, Other = Kept, OtherPath = Path, OtherTag = Tag, Units = Kept.Units });
        Follow(model, path);
    }

    /// <summary>Takes back what changed since the last step, in the model itself: a tool that failed half way.</summary>
    public bool TakeBack(StructuralModel model)
    {
        var step = ModelStep.Take(Kept, model);
        if (step is null) return false;
        step.Put(Kept, back: true, copies: false); step.Put(model, back: true, copies: true);
        return true;
    }

    /// <summary>A copy of the model as it was after the last step, for a model that was replaced meanwhile.</summary>
    public StructuralModel CopyOfKept() { var m = Part<StructuralModel>.Copy(Kept, null); m.OpenedFrom = Kept.OpenedFrom; return m; }

    private static bool Same(Units a, Units b) => a.Force == b.Force && a.Length == b.Length && a.Temperature == b.Temperature;

    private void Add(Entry e)
    {
        _redo.Clear();
        _undo.Add(e);
        int named = 0, items = 0, models = 0;
        for (var i = _undo.Count - 1; i >= 0; i--)
        {
            if (_undo[i].What is not null) named++;
            items += _undo[i].Items; if (_undo[i].Other is not null) models++;
            if (named <= Depth && models <= MostModels && (items <= MostItems || named <= 2)) continue;
            _undo.RemoveRange(0, i + 1);
            break;
        }
        // One with no name has nothing before it to go with.
        while (_undo.Count > 0 && _undo[0].What is null) _undo.RemoveAt(0);
    }

    /// <summary>
    /// Goes back or forward by this many named steps in <paramref name="model"/> (the same model after it, unless another file was
    /// opened on the way). Take has been called: the model is as the kept copy says. Returns the names of the steps gone over and the model that stands now.
    /// </summary>
    public (IReadOnlyList<string> Did, StructuralModel Model, string Path) Go(StructuralModel model, bool back, int steps)
    {
        List<Entry> from = back ? _undo : _redo, to = back ? _redo : _undo;
        var did = new List<string>();
        var shown = Kept.Units;
        while (from.Count > 0 && did.Count < steps)
        {
            var e = from[^1];
            from.RemoveAt(from.Count - 1); to.Add(e);
            if (e.Other is { } other)
            {
                (e.Other, e.OtherPath, Path, e.OtherTag, Tag) = (Kept, Path, e.OtherPath, Tag, e.OtherTag);
                model = Part<StructuralModel>.Copy(other, null); model.OpenedFrom = other.OpenedFrom;
                Kept = other; Version++; _all = Version; _moved.Clear();
                shown = Kept.Units; // it stands as it was left, in its own units
            }
            else
            {
                // Made while the model was shown in other units: gone over in those.
                if (!Same(e.Units, Kept.Units) && ModelUnits.Known(e.Units) && ModelUnits.Known(Kept.Units)) In(e.Units);
                e.Step!.Put(Kept, back, copies: false); e.Step.Put(model, back, copies: true);
                Moved(e.Step);
            }
            if (e.What is { } what) did.Add(what);
        }
        // Forward: what went along with the last step (it has no name of its own) comes back with it.
        if (!back) while (from.Count > 0 && from[^1] is { What: null } with) { from.RemoveAt(from.Count - 1); to.Add(with); with.Step!.Put(Kept, false, false); with.Step.Put(model, false, true); Moved(with.Step); }
        if (!Same(shown, Kept.Units) && ModelUnits.Known(shown) && ModelUnits.Known(Kept.Units)) In(shown);
        return (did, model, Path);

        void In(Units units) { var opened = model.OpenedFrom; model = ModelUnits.Convert(model, units); model.OpenedFrom = opened; Follow(model, Path); }
    }
}
