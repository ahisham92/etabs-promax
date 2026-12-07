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

    /// <summary>A named frame release set. N01 (CPM-FREL, M3 released at end J) is the one ETABS's save shows: the first
    /// list holds per P V2 V3 T M2 M3 the end released (1 I, 2 J), the second 2 and five 0, the rest 0. Other releases
    /// are refused by name until a save shows how ETABS keeps them.</summary>
    public void AddNamedFrameRelease(string name, string release)
    {
        if (release != "M3J") throw Refused($"the named frame release {name} with {release}; ETABS's save showed M3 at end J only");
        var list = NamedList(NamedFReleases, "frame releases");
        var record = NamedRecord("NamedFRelease", name, list, "frame release");
        static Value I(long n) => new() { Kind = Kind.Int32, Number = n };
        record.Field("Ends")!.Items = [I(0), I(0), I(0), I(0), I(0), I(2)];
        record.Items![3].Items = [I(2), I(0), I(0), I(0), I(0), I(0)];
        list.Add(record);
        Changed();
    }
}
