using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// Named property sets (Define > Named Property Sets) and the layers of a layered shell, as SAP2000 26.3 saved S01 and S09
// on 2026-12-22.
public sealed partial class SdbEdits
{
    /// <summary>The fields of each named set's own table in the order of its record's numbers (S01: FMOD1's JMod 0.5 and
    /// I33Mod 0.35 are the 4th and 6th of 8, AMOD1's m11 and m22 the 4th and 5th of 10).</summary>
    internal static readonly string[] FrameModifierFields = ["AMod", "AS2Mod", "AS3Mod", "JMod", "I22Mod", "I33Mod", "MassMod", "WeightMod"];
    internal static readonly string[] AreaModifierFields = ["f11", "f22", "f12", "m11", "m22", "m12", "v13", "v23", "MassMod", "WeightMod"];
    internal static readonly string[] ReleaseWords = ["P", "V2", "V3", "T", "M2", "M3"];

    /// <summary>Adds a named set of frame or area modifiers, or gives the one of that name new values.</summary>
    public void SetNamedModifiers(string name, bool area, double[] values)
    {
        if (values.Length != (area ? 10 : 8)) throw new ArgumentException("A frame modifier set has 8 values, an area one 10.");
        var set = NamedSet(area ? "NamedAreaModifiers" : "NamedFrameModifiers", area ? "TYNamedShModifier" : "TYNamedFModifier", name);
        var list = set.Field("Modifiers")!;
        list.Items = [.. values.Select(Number8)];
        list.Rows = 1; list.Columns = values.Length;
    }

    /// <summary>Adds a named set of frame releases, or gives the one of that name new values: for P, V2, V3, T, M2 and M3 in
    /// that order, whether the I-end and the J-end are released and the partial fixity spring of each.</summary>
    public void SetNamedReleases(string name, (bool I, bool J, double SpringI, double SpringJ)[] six)
    {
        if (six.Length != 6) throw new ArgumentException("A release set has six degrees of freedom.");
        var set = NamedSet("NamedFrameReleases", "TYNamedFRelease", name);
        var codes = set.Field("Releases")!;
        codes.Items = [.. six.Select(x => new Value { Kind = Kind.Int32, Number = (x.I ? 1 : 0) + (x.J ? 2 : 0) })];
        codes.Rows = 1; codes.Columns = 6;
        var springs = set.Field("Springs")!;
        springs.Items = [.. six.SelectMany(x => new[] { Number8(x.SpringI), Number8(x.SpringJ) })];
        springs.Rows = 6; springs.Columns = 2;
    }

    Value NamedSet(string list, string cls, string name)
    {
        Unlocked();
        if (root.Field(list) is null) throw NoTemplate("named property sets (a SAP2000 26 file has them)");
        var sets = List(list, create: true);
        if (sets.Find(x => x.Field("Name")?.Text == name) is { } old) return old;
        var set = Blank(cls, 1);
        set.Items![0].Number = 1; // 1 in all four of S01
        SetText(set.Field("Name")!, name);
        sets.Add(set);
        Recount(list);
        return set;
    }

    static Value Number8(double d)
    {
        var v = new Value { Kind = Kind.Double, Bytes = new byte[8] };
        BinaryPrimitives.WriteDoubleLittleEndian(v.Bytes, d);
        return v;
    }

    /// <summary>One layer of a layered shell, in SAP2000's own words.</summary>
    public sealed record ShellLayer(string Name, double Distance, double Thickness, string Type, int Points, string Material, double Angle, string S11, string S22, string S12, bool Coupled = false);

    internal static readonly string[] LayerTypes = ["Shell", "Membrane", "Plate"], LayerOptions = ["Inactive", "Linear", "Nonlinear"];

    /// <summary>Gives a layered shell section its layers, top of the list first, as PropArea.SetShellLayer_2 saved S09's LAY1
    /// and LAY2. The material's behaviour is Directional, or Coupled (1, DB-S6Y's layer A, 2026-12-23).</summary>
    public void SetShellLayers(string section, IReadOnlyList<ShellLayer> layers)
    {
        Unlocked();
        if (layers.Count == 0) throw Refused($"layered section {section} with no layers");
        var s = List("ShellSections")[ShellSectionPlace(section) - 1];
        if (!Is(s, "SHELLSECTIONARRAY", 1) || s.Field("Layers") is not { } list) throw NoTemplate("an area section of the shape SAP2000 26.3 saved");
        var materials = List("Materials");
        list.Items = [.. layers.Select(l =>
        {
            var v = Blank("S_ShellSectionLayer", 3);
            SetText(v.Field("Name")!, l.Name);
            SetDouble(v.Field("Distance")!, l.Distance);
            SetDouble(v.Field("Thickness")!, l.Thickness);
            var place = materials.FindIndex(m => m.Field("Name")?.Text == l.Material) + 1;
            v.Field("Material")!.Number = place > 0 ? place : throw new InvalidDataException($"The model has no material {l.Material}.");
            SetDouble(v.Field("MatAngle")!, l.Angle);
            v.Field("Type")!.Number = Code(LayerTypes, l.Type, "type") + 1;
            v.Field("Behavior")!.Number = l.Coupled ? 1 : 0;
            v.Field("S11")!.Number = Code(LayerOptions, l.S11, "S11 option");
            v.Field("S22")!.Number = Code(LayerOptions, l.S22, "S22 option");
            v.Field("S12")!.Number = Code(LayerOptions, l.S12, "S12 option");
            v.Field("NumPoints")!.Number = l.Points;
            var at = v.Items!.Count - 1;
            v.Items[at] = Blank("S_ShellSectionHingeLayer", 1); // 97 zeros in every layer of S09
            return v;

            int Code(string[] words, string word, string what) => Array.FindIndex(words, w => w.Equals(word, StringComparison.OrdinalIgnoreCase)) is >= 0 and var k ? k
                : throw Refused($"layer {l.Name} of section {section} with {what} {word}");
        })];
        list.Rows = 1; list.Columns = layers.Count;
        s.Field("NumLayers")!.Number = layers.Count;
    }

    /// <summary>A constraint record's 74 bytes after its switches as SAP2000 writes them while it has no place for the joints:
    /// the place SAP2000 works out itself (S04, 2026-12-22: two numbers, three lists and a number, all 0 until then) left out.</summary>
    internal static byte[] ConstraintRest(Value c)
    {
        var rest = new byte[74];
        if (c.Items is not { Count: 13 } i || i[4].Bytes.Length != 32 || i[12].Bytes.Length != 14) return [];
        i[4].Bytes.CopyTo(rest, 0);
        rest[58] = (byte)i[10].Number;
        i[12].Bytes.CopyTo(rest, 60);
        return rest;
    }

    static void SetConstraintRest(Value c, ReadOnlySpan<byte> rest)
    {
        if (c.Items is not { Count: 13 } i || rest.Length != 74 || rest[32..58].ContainsAnyExcept((byte)0) || rest[59] != 0 || rest[58] > 1) throw NoTemplate("a constraint record of the shape SAP2000 26.3 saved");
        i[4].Bytes = rest[..32].ToArray();
        i[10].Number = rest[58];
        i[12].Bytes = rest[60..].ToArray();
    }
}
