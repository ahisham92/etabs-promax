using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Each object's unique name and GUID, which the program's Information form shows at its top and the .e2k does not carry
/// (Ahmed 2026-12-26, with ETABS 23.2's own Slab Information: Story4, F1, "1", GUID d39b6fcc-...). They are the "Name" and
/// "Guid" of the object's own record in the file's section 4 (00-base.EDB: joint, frame and shell records all hold both).
/// </summary>
public static class EdbObjectIds
{
    /// <summary>An object's kind: a joint, a frame or a shell. Each kind is numbered on its own.</summary>
    public enum Kind { Joint, Frame, Shell }

    /// <summary>An object by kind, label (a joint's plan point) and story.</summary>
    public readonly record struct Key(Kind Kind, string Label, string Story);

    /// <summary>What the file says of it.</summary>
    public sealed record Id(string Name, string Guid)
    {
        /// <summary>A joint the program keeps with nothing connected to it: "Special Joint" in its Information form (USERJOINT, field 15).</summary>
        public bool Special { get; init; }
    }

    /// <summary>Every object of the file. Two frames on one line of one story: the first, as the Engine's own is.</summary>
    public static Dictionary<Key, Id> Read(ProgramFile file) => Read(ProgramModel.Open(file));

    sealed record Held(string Path, DateTime Written, Dictionary<Key, Id> Ids);
    static Held? held;

    /// <summary>Those of a file on disk, read once for each save of it. A large model (the run copy) takes 5 s to read, too long for a
    /// right click, so opening a model keeps them (<see cref="Keep"/>).</summary>
    public static IReadOnlyDictionary<Key, Id> OfFile(string path)
    {
        var written = File.GetLastWriteTimeUtc(path);
        if (held is { } h && h.Path == Path.GetFullPath(path) && h.Written == written) return h.Ids;
        var ids = Read(ProgramFile.Read(path));
        held = new(Path.GetFullPath(path), written, ids);
        return ids;
    }

    /// <summary>Keeps those of a file just opened, from its records.</summary>
    public static void Keep(string path, ProgramModel records) => held = new(Path.GetFullPath(path), File.GetLastWriteTimeUtc(path), Read(records));

    static Dictionary<Key, Id> Read(ProgramModel model)
    {
        var ids = new Dictionary<Key, Id>();
        foreach (var (key, record) in EdbModel.ObjectRecords(model))
            ids.TryAdd(key, new Id(record.Field("Name")?.Text ?? "", record.Field("Guid")?.Text ?? "") { Special = key.Kind == Kind.Joint && record.Items is { Count: > EdbEdits.JUserJoint } items && items[EdbEdits.JUserJoint].Number != 0 });
        return ids;
    }

    /// <summary>
    /// The unique names of the model's objects: the one the engineer gave in the Information form, else the file's, else for an
    /// object drawn since the next free number, which is what the save gives it (EdbEdits.NextNumber, as the program does).
    /// A kind with an object of the file no longer found (deleted, or under another label since) gives its new objects no
    /// number before the save, as it could be another then.
    /// </summary>
    public static Dictionary<Key, Id> Of(StructuralModel m, IReadOnlyDictionary<Key, Id> file)
    {
        var ids = new Dictionary<Key, Id>();
        Take(Kind.Frame, m.LineAssigns.Select(a => (a.Label, a.Story, a.UniqueName)));
        Take(Kind.Shell, m.AreaAssigns.Select(a => (a.Label, a.Story, a.UniqueName)));
        Take(Kind.Joint, Joints(m));
        return ids;

        void Take(Kind kind, IEnumerable<(string Label, string Story, string? Given)> objects)
        {
            var fresh = new List<Key>();
            var here = new HashSet<Key>();
            foreach (var (label, story, given) in objects)
            {
                var key = new Key(kind, label, story);
                if (!here.Add(key)) continue;
                var known = file.GetValueOrDefault(key);
                if (given is { Length: > 0 } || known is not null) ids[key] = new Id(given is { Length: > 0 } ? given : known!.Name, known?.Guid ?? "") { Special = known?.Special ?? false };
                else fresh.Add(key);
            }
            var gone = file.Keys.Any(k => k.Kind == kind && !here.Contains(k));
            var max = file.Where(x => x.Key.Kind == kind).Select(x => x.Value.Name).Concat(ids.Where(x => x.Key.Kind == kind).Select(x => x.Value.Name))
                .Select(n => long.TryParse(n, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0).DefaultIfEmpty(0).Max();
            foreach (var key in fresh) ids[key] = new Id(gone ? "" : (++max).ToString(System.Globalization.CultureInfo.InvariantCulture), "");
        }
    }

    /// <summary>The model's joints by plan point and story: those the objects stand on, in the objects' order, then those with an assignment.</summary>
    static IEnumerable<(string, string, string?)> Joints(StructuralModel m)
    {
        var given = m.PointAssigns.Where(a => a.UniqueName is { Length: > 0 }).GroupBy(a => (a.Point, a.Story)).ToDictionary(g => g.Key, g => g.First().UniqueName);
        var lines = new Dictionary<string, LineObject>(StringComparer.Ordinal);
        foreach (var l in m.Lines) lines.TryAdd(l.Label, l);
        var areas = new Dictionary<string, AreaObject>(StringComparer.Ordinal);
        foreach (var r in m.Areas) areas.TryAdd(r.Label, r);
        foreach (var a in m.LineAssigns)
            foreach (var j in Ends(m, a.Story, lines.GetValueOrDefault(a.Label), null)) yield return (j.Point, j.Story, given.GetValueOrDefault(j));
        foreach (var a in m.AreaAssigns)
            foreach (var j in Ends(m, a.Story, null, areas.GetValueOrDefault(a.Label))) yield return (j.Point, j.Story, given.GetValueOrDefault(j));
        foreach (var a in m.PointAssigns) yield return (a.Point, a.Story, a.UniqueName);
    }

    /// <summary>The joints an object connects, in its own order (I then J, or its corners).</summary>
    public static List<(string Point, string Story)> JointsOf(StructuralModel m, Assign a) =>
        Ends(m, a.Story, a is LineAssign l ? m.Line(l.Label) : null, a is AreaAssign r ? m.Area(r.Label) : null);

    static List<(string Point, string Story)> Ends(StructuralModel m, string story, LineObject? line, AreaObject? area)
    {
        var s = m.StoryIndex(story);
        if (s < 0) return [];
        List<(string, int)> ends = line is not null ? [(line.PointI, line.StoriesBelowI), (line.PointJ, 0)]
            : area?.PointNames.Select((p, i) => (p, i < area.StoriesBelow.Count ? area.StoriesBelow[i] : 0)).ToList() ?? [];
        return [.. ends.Where(e => s - e.Item2 >= 0 && s - e.Item2 < m.Stories.Count).Select(e => (e.Item1, m.Stories[s - e.Item2].Name))];
    }
}
