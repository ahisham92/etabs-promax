using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Named property sets (Define > Named Property Sets), as ETABS 23.2 saved them on 2026-12-05 (pc-captures/edb-named-sets,
/// N01-N03, each added to edits/00-base through ETABS's own tables): the three lists at the end of section 2 hold the
/// frame modifiers, frame releases and shell modifiers, each record a byte 1, the name and its values.
/// </summary>
public sealed partial class EdbEdits
{
    const int NamedFModifiers = 0, NamedFReleases = 1, NamedShModifiers = 2;

    List<Value> NamedList(int which, string what)
    {
        var tail = Model.Section(PropertiesSection).Items?.LastOrDefault(v => v.Kind == Kind.Tail);
        if (tail?.Items is not { Count: 3 } lists || lists[which].Kind != Kind.List) throw NoTemplate($"the list of named {what}");
        var list = lists[which].Items ??= [];
        return list;
    }

    Value NamedRecord(string cls, string name, List<Value> list, string what)
    {
        if (list.Any(r => r.Field("Name")?.Text == name)) throw Refused($"a second named {what} called {name}");
        var record = Blank(cls, 1);
        record.Items![0].Number = 1;
        SetText(record.Field("Name")!, name);
        return record;
    }

    /// <summary>A named frame modifier set: area, As2, As3, J, I22, I33, mass and weight (N02: CPM-FMOD, I33 0.35).</summary>
    public void AddNamedFrameModifier(string name, IReadOnlyList<double> values)
    {
        if (values.Count != 8) throw Refused($"{values.Count} frame modifiers; give eight");
        var list = NamedList(NamedFModifiers, "frame modifiers");
        var record = NamedRecord("NamedFModifier", name, list, "frame modifier");
        record.Field("Values")!.Items = values.Select(v => new Value { Kind = Kind.Double, Bytes = BitConverter.GetBytes(v) }).ToList();
        list.Add(record);
        Changed();
    }

    /// <summary>A named shell modifier set: f11 f22 f12 m11 m22 m12 v13 v23 mass weight (N03: CPM-SMOD, m11 0.5).</summary>
    public void AddNamedShellModifier(string name, IReadOnlyList<double> values)
    {
        if (values.Count != 10) throw Refused($"{values.Count} shell modifiers; give ten");
        var list = NamedList(NamedShModifiers, "shell modifiers");
        var record = NamedRecord("NamedShModifier", name, list, "shell modifier");
        record.Field("Values")!.Items = values.Select(v => new Value { Kind = Kind.Double, Bytes = BitConverter.GetBytes(v) }).ToList();
        list.Add(record);
        Changed();
    }

    static readonly string[] ReleaseNames = ["P", "V2", "V3", "T", "M2", "M3"];

    /// <summary>A named frame release set: the first list holds per P V2 V3 T M2 M3 the end released (1 I, 2 J, 3 both), as a
    /// frame's own releases do, and the table after it the partial fixity springs, six rows by I and J, as SAP2000 keeps its
    /// own named releases. N01 (CPM-FREL, M3 released at end J, no spring) is the one ETABS's save shows, so the others are
    /// said "not proven". <paramref name="release"/> is ETABS's word list ("M2I M3J"); empty is a set with no release.</summary>
    public void AddNamedFrameRelease(string name, string release, IReadOnlyDictionary<string, double>? springs = null)
    {
        var (ends, table) = (new int[6], new double[12]);
        foreach (var word in release.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var dof = Array.IndexOf(ReleaseNames, word[..^1]);
            if (dof < 0 || word[^1] is not ('I' or 'J')) throw Refused($"the release {word} of named frame release {name}");
            ends[dof] |= word[^1] == 'I' ? 1 : 2;
        }
        foreach (var (word, k) in springs ?? new Dictionary<string, double>())
        {
            var dof = word.Length > 1 ? Array.IndexOf(ReleaseNames, word[..^1]) : -1;
            if (dof < 0 || word[^1] is not ('I' or 'J') || !(k >= 0)) throw Refused($"the partial fixity {word} {N(k)} of named frame release {name}");
            if (k > 0 && (ends[dof] & (word[^1] == 'I' ? 1 : 2)) == 0) throw Refused($"a partial fixity spring at {word} of named frame release {name}, which is not released there");
            table[2 * dof + (word[^1] == 'I' ? 0 : 1)] = k;
        }
        if (release != "M3J" || table.Any(k => k != 0)) NotProvenInEtabs($"named frame release {name}");
        var list = NamedList(NamedFReleases, "frame releases");
        var record = NamedRecord("NamedFRelease", name, list, "frame release");
        record.Field("Ends")!.Items = [.. ends.Select(e => new Value { Kind = Kind.Int32, Number = e })];
        var held = record.Field("Springs")!;
        (held.Rows, held.Columns, held.Items) = (6, 2, [.. table.Select(DoubleValue)]);
        list.Add(record);
        Changed();
    }

    /// <summary>A named definition nothing else in the file points at, changed: made again as a new one is and put in the
    /// old one's place with its GUID. No save of ETABS's own shows one changed, so it is said "not proven".</summary>
    public void ChangeNamed(NamedKind kind, string name, Action<EdbEdits> add)
    {
        var list = NamedDefinitions(kind);
        var at = list.FindIndex(r => r.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The model has no {NamedWord(kind)} {name}.");
        var old = list[at];
        list.RemoveAt(at);
        try { add(this); }
        catch { list.Insert(at, old); throw; }
        var made = list[^1];
        list.RemoveAt(list.Count - 1);
        list.Insert(at, made);
        for (var i = 0; i < Math.Min(old.Items?.Count ?? 0, made.Items?.Count ?? 0); i++)
            if (old.Items![i].Kind == Kind.Text && made.Items![i].Kind == Kind.Text && Guid.TryParse(old.Items[i].Text, out _) && Guid.TryParse(made.Items[i].Text, out _)) SetText(made.Items[i], old.Items[i].Text);
        NotProvenInEtabs($"{NamedWord(kind)} {name} changed");
        Changed();
    }

    /// <summary>The same kind of definition taken away: its record goes out of its list.</summary>
    public void DeleteNamed(NamedKind kind, string name)
    {
        if (NamedDefinitions(kind).RemoveAll(r => r.Field("Name")?.Text == name) == 0) throw new InvalidDataException($"The model has no {NamedWord(kind)} {name}.");
        NotProvenInEtabs($"{NamedWord(kind)} {name} deleted");
        Changed();
    }

    public enum NamedKind { FrameModifier, FrameRelease, ShellModifier, WalkingVibration, TableSet }

    internal static string NamedWord(NamedKind kind) => kind switch
    {
        NamedKind.FrameModifier => "named frame modifier", NamedKind.FrameRelease => "named frame release", NamedKind.ShellModifier => "named shell modifier",
        NamedKind.WalkingVibration => "walking vibration", _ => "table set",
    };

    List<Value> NamedDefinitions(NamedKind kind) => kind switch
    {
        NamedKind.FrameModifier => NamedList(NamedFModifiers, "frame modifiers"),
        NamedKind.FrameRelease => NamedList(NamedFReleases, "frame releases"),
        NamedKind.ShellModifier => NamedList(NamedShModifiers, "shell modifiers"),
        NamedKind.WalkingVibration => (Model.Section(LoadsSection).Items is { } items && items.Count > WalkingList ? items[WalkingList].Items : null) ?? throw NoTemplate("the walking vibration list"),
        _ => Model.Section(10).Field("TableSets")?.Items ?? throw NoTemplate("the table set list"),
    };
}
