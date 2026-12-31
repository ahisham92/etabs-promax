using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Material Properties are Temperature Dependent: a material's whole block of properties once per temperature
/// (P4 CPM-TD; DB-TD-ST, -CO, -RB and -TN, SAP2000 26.3, 2026-12-23).</summary>
public sealed partial class SdbEdits
{
    /// <summary>SAP2000's words for a hysteresis type and a stress-strain curve that its saves show in a material.</summary>
    static readonly Dictionary<string, int> Hysteresis = new(StringComparer.OrdinalIgnoreCase) { ["Kinematic"] = 1, ["Takeda"] = 2 };

    /// <summary>The fields of tables 02 and 03 a temperature's block holds: the table's word, and the block's record and field
    /// ("" for the S_MT record of the temperature itself).</summary>
    static readonly Dictionary<long, (string Record, (string Word, string Field)[] Fields)> MaterialRecords = new()
    {
        [1] = ("Steel", [("Fy", "Fy"), ("Fu", "Fu"), ("EffFy", "EffFy"), ("EffFu", "EffFu"), ("SHard", "StrainHardening"), ("SMax", "StrainMax"), ("SRup", "StrainRupture"), ("FinalSlope", "FinalSlope")]),
        [2] = ("Concrete", [("Fc", "Fc"), ("eFc", "EffFc"), ("SFc", "StrainAtFc"), ("SCap", "UltimateStrain"), ("FinalSlope", "FinalSlope")]),
        [6] = ("Rebar", [("Fy", "Fy"), ("Fu", "Fu"), ("EffFy", "EffFy"), ("EffFu", "EffFu"), ("SHard", "StrainHardening"), ("SCap", "StrainCap"), ("FinalSlope", "FinalSlope")]),
        [7] = ("Tendon", [("Fy", "Fy"), ("Fu", "Fu"), ("FinalSlope", "FinalSlope")]),
    };

    /// <summary>Gives a material its temperatures, as PropMaterial.SetTemp does, each with the values of its rows in tables 02
    /// and 03 (one dictionary per temperature, SAP2000's words). SAP2000 repeats the whole block of the first temperature for
    /// each later one and changes only what is given for it: the shear modulus and the coupled yield stress stay the first
    /// one's (DB-TD-ST, U 0.3 to 0.21 and Fy 35153 to 30000). An empty list turns the option off, as SAP2000's tables do
    /// (NPQ10 T1, 2026-12-31, the four kinds): given one set of values, that is the only block left; given none, every block stays in the file, unused.</summary>
    /// <param name="plain">The one set of values the material has once it is plain.</param>
    public void SetMaterialTemperatures(string name, IReadOnlyList<(double Temperature, IReadOnlyDictionary<string, string> Values)> temperatures, IReadOnlyDictionary<string, string>? plain = null)
    {
        Unlocked();
        var m = List("Materials").FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no material {name}.");
        if (!Is(m, "S_Material", 2)) throw Refused($"material {name}, a {m.Class} of format {m.Format}");
        if (m.Field("Temperatures") is not { Items: [{ Class: "S_MT" }] } first || m.Field("MoreTemperatures") is not { } more) throw NoTemplate("a material's temperatures");
        var type = m.Field("Type")!.Number;
        if (!MaterialRecords.TryGetValue(type, out var own)) throw Refused($"material {name}, of type {type}, at several temperatures (the saves have steel, concrete, rebar and tendon)");
        for (var i = 1; i < temperatures.Count; i++)
            if (temperatures[i].Temperature <= temperatures[i - 1].Temperature) throw new ArgumentException($"Material {name}'s temperatures must go up: {N(temperatures[i - 1].Temperature)}, {N(temperatures[i].Temperature)}.");

        int start = m.Items!.IndexOf(first), end = m.Items.IndexOf(more);
        if (m.Items[start - 1].Kind != Kind.Int32) throw NoTemplate("a material's count of temperatures");
        if (temperatures.Count == 0)
        {
            m.Field("TempDepend")!.Number = 0;
            if (plain is null) return;
            more.Items = [];
            m.Items[start - 1].Number = 1;
            (first.Rows, first.Columns) = (1, 1);
            Fill(m, first.Items![0], plain);
            return;
        }
        var blocks = new List<Value>();
        for (var i = 1; i < temperatures.Count; i++)
        {
            var t = Clone(first.Items![0]);
            var mt = new Value { Kind = t.Kind, Name = "MT", Class = t.Class, Format = t.Format, Items = t.Items };
            blocks.Add(new Value { Kind = Kind.Group, Items = [mt, .. m.Items[(start + 1)..end].Select(Clone)] });
        }
        more.Items = blocks;
        var count = temperatures.Count;
        m.Items[start - 1].Number = count;
        (first.Rows, first.Columns) = (1, count);
        m.Field("TempDepend")!.Number = 1;

        for (var i = 0; i < temperatures.Count; i++)
        {
            var (temperature, values) = temperatures[i];
            var block = i == 0 ? m : blocks[i - 1];
            var mt = i == 0 ? first.Items![0] : block.Field("MT")!;
            SetDouble(mt.Field("Temperature")!, temperature);
            Fill(block, mt, values);
        }

        void Fill(Value block, Value mt, IReadOnlyDictionary<string, string> values)
        {
            double? Given(string word) => values.TryGetValue(word, out var t) && t.Length > 0 ? double.Parse(t, CultureInfo.InvariantCulture) : null;
            if (Given("UnitWeight") is { } weight)
            {
                SetDouble(mt.Field("UnitWeight")!, weight);
                SetDouble(mt.Field("UnitMass")!, Given("UnitMass") ?? weight / MaterialGravity);
            }
            foreach (var (word, field) in new[] { ("E1", "E"), ("U12", "U"), ("A1", "A") })
                if (Given(word) is { } v) SetDouble(mt.Field(field)!.Items![0], v);
            var record = block.Field(own.Record) is { Items: not null } r ? r : throw NoTemplate($"material {name}'s {own.Record.ToLowerInvariant()} data");
            foreach (var (word, field) in own.Fields)
                if (Given(word) is { } v) SetDouble(record.Field(field)!, v);
            if (values.TryGetValue("SSHysType", out var h) && h.Length > 0)
                record.Field("SSHysType")!.Number = Hysteresis.TryGetValue(h, out var code) ? code : throw Refused($"material {name} with hysteresis {h}, which no save has");
            if (values.TryGetValue("SSCurveOpt", out var curve) && curve.Length > 0)
                record.Field("SSCurveOpt")!.Number = (type, curve.ToUpperInvariant()) switch { (1 or 2 or 6, "SIMPLE") => 1, (2, "MANDER") => 2, (7, "270 KSI") => 2, _ => throw Refused($"material {name} with stress-strain curve {curve}, which no save has") };
            foreach (var (word, field) in new[] { ("LtWtConc", "Lightweight"), ("UseCTDef", "UseCaltransDef") })
                if (values.TryGetValue(word, out var yes) && record.Field(field) is { } flag) flag.Number = yes.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }
    }

    /// <summary>Adds a plane or axisymmetric solid (Asolid) area section, as PropArea.SetPlane and SetAsolid do (DB-PS, DB-PN,
    /// DB-AS, DB-AS2, 2026-12-23): a copy of an area section with field 12 its kind (1 plane, 2 asolid, and 1 above it when it
    /// has no incompatible modes), the material angle in field 10, an asolid's arc in field 9 and every modifier 1. Sizes such a
    /// section does not have are SAP2000's 0.25 (field left at the model's own default).</summary>
    /// <param name="kind">Plane-Stress, Plane-Strain or Asolid.</param>
    public void AddPlaneSection(string name, string like, string kind, double size, double angle, bool incompatible, long? color, string? material = null)
    {
        var type = kind switch { "Plane-Stress" => 1, "Plane-Strain" => 2, "Asolid" => 4, _ => throw Refused($"an area section of kind {kind}") };
        const double unset = 0.25;
        AddShellSection(name, like, type == 4 ? unset : size, 0, material);
        var s = List("ShellSections")[^1];
        SetDouble(s.Field("BendThick")!, unset);
        s.Field("Type")!.Number = type;
        s.Field("DrillDOF")!.Number = 0;
        if (s.Field("Layers") is { Items: not null } layers) { layers.Items = null; layers.Rows = layers.Columns = 0; s.Field("NumLayers")!.Number = 0; }
        SetDouble(s.Field("MatAngle")!, 0);
        SetDouble(s.Items![9], type == 4 ? size : 0);
        SetDouble(s.Items[10], angle);
        var flags = new byte[8];
        flags[0] = (byte)(type == 4 ? 2 : 1);
        flags[4] = (byte)(incompatible ? 0 : 1);
        s.Items[12].Bytes = flags;
        foreach (var x in s.Field("Modifiers")!.Items!) SetDouble(x, 1);
        s.Field("Color")!.Number = color ?? List("ShellSections").First(x => x.Field("Name")?.Text == like).Field("Color")!.Number;
    }

    /// <summary>Sets every modifier of an area section, as PropArea.SetModifiers does (P1, 2026-12-14).</summary>
    public void SetAreaSectionModifiers(string name, IReadOnlyList<double> values)
    {
        Unlocked();
        var list = List("ShellSections")[ShellSectionPlace(name) - 1].Field("Modifiers")?.Items;
        if (list is null || list.Count != values.Count) throw NoTemplate("an area section's ten modifiers");
        for (var i = 0; i < list.Count; i++) SetDouble(list[i], values[i]);
    }

    static double[] EightModifiers(IReadOnlyList<double>? modifiers) => modifiers is null ? [1, 1, 1, 1, 1, 1, 1, 1]
        : modifiers.Count == 8 ? [.. modifiers] : throw new ArgumentException("A cable or tendon section has eight modifiers.");
}
