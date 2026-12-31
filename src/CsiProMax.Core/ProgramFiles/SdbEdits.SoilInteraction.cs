using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// Hysteretic damping by frequency, soil profiles and the soil-structure interaction of a history in the frequency domain, as SAP2000 26.3
// saved them from its own tables (CK3-damping, CK3-profiles, CK3-soil, 2026-12-31; Ahmed that day: every refusal has a solution).
public sealed partial class SdbEdits
{
    /// <summary>The coefficients at one frequency of interpolated hysteretic damping.</summary>
    public readonly record struct DampingAt(double Frequency, double Mass, double Stiffness);

    /// <summary>Hysteretic damping: two coefficients for all frequencies, or a list of them by frequency (then the two are SAP2000's own 0 and 0.05,
    /// not used), its frequencies in Hz or RPM.</summary>
    public sealed record HystereticDamping(double Mass, double Stiffness, IReadOnlyList<DampingAt> ByFrequency, bool Rpm = false)
    {
        public static HystereticDamping Constant(double mass, double stiffness) => new(mass, stiffness, []);
    }

    /// <summary>In the case's block of damping: its kind, the units of its frequencies and how many there are; the lists follow.</summary>
    const int DampingUnits = 20, DampingCount = 24, DampingLists = 28;
    static readonly string[] DampingListNames = ["DampFrequencies", "DampMass", "DampStiffness"];

    static Value? HystereticBlock(Value c) => c.Field("HystereticDamping")?.Items is [{ Kind: Kind.Raw, Bytes.Length: > DampingLists + 3 } b] ? b : null;

    /// <summary>The hysteretic damping of a case of the file, null when it is of a kind no save shows.</summary>
    internal static HystereticDamping? HystereticOf(Value c)
    {
        if (HystereticBlock(c) is not { } b) return null;
        var kind = BitConverter.ToInt32(b.Bytes, 0);
        double mass = BitConverter.ToDouble(b.Bytes, 4), stiffness = BitConverter.ToDouble(b.Bytes, 12);
        if (kind == 1) return HystereticDamping.Constant(mass, stiffness);
        var lists = DampingListNames.Select(n => b.Items?.Find(x => x.Name == n)?.Items).ToArray();
        if (kind != 2 || BitConverter.ToInt32(b.Bytes, DampingUnits) is not (1 or 2) || lists[0] is not { Count: > 0 } at || lists[1]?.Count != at.Count || lists[2]?.Count != at.Count) return null;
        return new(mass, stiffness, [.. at.Select((f, i) => new DampingAt(f.Double, lists[1]![i].Double, lists[2]![i].Double))], BitConverter.ToInt32(b.Bytes, DampingUnits) == 2);
    }

    void SetHysteretic(Value c, HystereticDamping damping)
    {
        var b = HystereticBlock(c) ?? throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        var list = damping.ByFrequency;
        if (list.Any(x => !(x.Frequency >= 0) || !double.IsFinite(x.Frequency + x.Mass + x.Stiffness)) || list.Zip(list.Skip(1)).Any(p => !(p.Second.Frequency > p.First.Frequency)))
            throw Refused($"load case {c.Field("Name")?.Text} with damping at frequencies that do not go up");
        b.Bytes = (byte[])b.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(b.Bytes, list.Count > 0 ? 2 : 1);
        BinaryPrimitives.WriteDoubleLittleEndian(b.Bytes.AsSpan(4), list.Count > 0 ? 0 : damping.Mass);
        BinaryPrimitives.WriteDoubleLittleEndian(b.Bytes.AsSpan(12), list.Count > 0 ? 0.05 : damping.Stiffness);
        BinaryPrimitives.WriteInt32LittleEndian(b.Bytes.AsSpan(DampingUnits), list.Count > 0 && damping.Rpm ? 2 : 1);
        BinaryPrimitives.WriteInt32LittleEndian(b.Bytes.AsSpan(DampingCount), list.Count);
        var others = (b.Items ?? []).Where(x => !DampingListNames.Contains(x.Name)).ToList();
        if (list.Count > 0) others.InsertRange(0, new Func<DampingAt, double>[] { x => x.Frequency, x => x.Mass, x => x.Stiffness }.Select((of, k) =>
            new Value { Kind = Kind.List, Name = DampingListNames[k], Number = DampingLists + k, Rows = 1, Columns = list.Count, Items = [.. list.Select(x => NewDouble(of(x)))] }));
        b.Items = others.Count > 0 ? others : null;
    }

    static Value NewDouble(double v) { var d = new Value { Kind = Kind.Double, Bytes = new byte[8] }; SetDouble(d, v); return d; }

    /// <summary>A layer of a soil profile, from the top.</summary>
    public sealed record SoilLayer(string Name, string Material, double Thickness, long Color);

    /// <summary>A soil profile (Define > Soil Profiles): its layers, and the half space below them when it has one.</summary>
    public sealed record SoilProfile(string Name, IReadOnlyList<SoilLayer> Layers, bool HalfSpace, string? HalfSpaceMaterial, string Notes);

    /// <summary>Adds a soil profile, or gives the one of that name these values.</summary>
    public void SetSoilProfile(SoilProfile p)
    {
        Unlocked();
        if (root.Field("SoilProfiles") is not { } list) throw Refused($"soil profile {p.Name} in a file of a version older than SAP2000 20.1");
        if (p.Layers.Count == 0) throw Refused($"soil profile {p.Name} without a layer");
        if (p.Layers.FirstOrDefault(l => !(l.Thickness > 0)) is { } thin) throw Refused($"layer {thin.Name} of soil profile {p.Name} with no thickness");
        if (p.Layers.GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice) throw Refused($"soil profile {p.Name} with two layers named {twice.Key}");
        var materials = List("Materials");
        int Material(string? name) => materials.FindIndex(m => m.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true) is >= 0 and var at ? at + 1 : throw new InvalidDataException($"The model has no material {name}.");
        var old = list.Items?.Find(x => x.Field("Name")?.Text == p.Name);
        if (old is not null && SoilUsers(list.Items!.IndexOf(old) + 1).FirstOrDefault(c => c.Field("SSIControl")!.Field("ZLayer")!.Number > p.Layers.Count) is { } deep)
            throw Refused($"soil profile {p.Name} with {p.Layers.Count} layers: load case {deep.Field("Name")?.Text} takes its layer {deep.Field("SSIControl")!.Field("ZLayer")!.Number}");
        // A half space not used still names a material (CK3-profiles SP-B: the first soil of the model): its own before, or the first the profiles name.
        var unused = old?.Field("HalfSpaceMaterial")?.Number is > 0 and var had ? had : SoilMaterials().Select(x => x.Field.Number).Append(Material(p.Layers[0].Material)).Min();
        var made = Blank("SoilProfile", 1);
        SetText(made.Field("Name")!, p.Name);
        SetText(made.Field("Guid")!, old?.Field("Guid")?.Text ?? Guid.NewGuid().ToString());
        SetText(made.Field("Notes")!, p.Notes);
        made.Field("IsHalfSpace")!.Number = p.HalfSpace ? 1 : 0;
        made.Items![4].Number = 1;
        made.Field("HalfSpaceMaterial")!.Number = p.HalfSpace ? Material(p.HalfSpaceMaterial) : unused;
        made.Field("NumLayers")!.Number = p.Layers.Count;
        made.Field("Layers")!.Items = [.. p.Layers.Select(l =>
        {
            var v = Blank("SoilLayers", 1);
            SetText(v.Field("Name")!, l.Name);
            v.Field("Material")!.Number = Material(l.Material);
            SetDouble(v.Field("Thickness")!, l.Thickness);
            v.Field("Color")!.Number = l.Color;
            return v;
        })];
        Count(made.Field("Layers")!);
        list.Items ??= [];
        if (old is null) list.Items.Add(made); else list.Items[list.Items.IndexOf(old)] = made;
        Count(list);
    }

    /// <summary>Deletes a soil profile no load case uses; the ones after it move up in the cases that name them.</summary>
    public void DeleteSoilProfile(string name)
    {
        Unlocked();
        var list = root.Field("SoilProfiles");
        var at = list?.Items?.FindIndex(x => x.Field("Name")?.Text == name) ?? -1;
        if (at < 0) throw new InvalidDataException($"The model has no soil profile {name}.");
        if (SoilUsers(at + 1).FirstOrDefault() is { } user) throw Refused($"deleting soil profile {name}, which load case {user.Field("Name")?.Text} uses");
        list!.Items!.RemoveAt(at);
        if (list.Items.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; } else Count(list);
        foreach (var c in root.Field("LoadCases")?.Items ?? []) if (c.Field("SSIControl")?.Field("SoilProfile") is { } place && place.Number > at + 1) place.Number--;
    }

    IEnumerable<Value> SoilUsers(int place) => (root.Field("LoadCases")?.Items ?? []).Where(c => c.Field("SSIControl")?.Field("SoilProfile")?.Number == place);

    /// <summary>The numbers in the soil profiles that name a material by place.</summary>
    IEnumerable<(string Path, Value Field)> SoilMaterials() => (root.Field("SoilProfiles")?.Items ?? []).SelectMany((p, i) =>
        (p.Field("Layers")?.Items ?? []).Select((l, k) => ($"SoilProfiles[{i}].Layers[{k}].Material", l.Field("Material")!)).Append(($"SoilProfiles[{i}].HalfSpaceMaterial", p.Field("HalfSpaceMaterial")!)));

    /// <summary>SAP2000's words for the two wave types, 1 and 2.</summary>
    public const string WavesRSP = "R, SV and P", WavesSHL = "SH and L";

    /// <summary>The composition of the waves at one frequency.</summary>
    public sealed record WaveRatio(double Frequency, double R, double SV, double P, double SH, double L);

    /// <summary>The soil-structure interaction of a history in the frequency domain: the profile and where its top and control point are, the
    /// wave field (1 R, SV and P; 2 SH and L) and at which frequencies the response is worked out before it is interpolated.</summary>
    public sealed record SoilInteraction(string Profile, double TopElevation, double X, double Y, string Layer, double? Radius, int HalfSpaceLayers, int WaveType, double PropagationAngle,
        bool R, bool SV, bool P, bool SH, bool L, double AngleSV, double AngleP, double AngleSH, IReadOnlyList<WaveRatio> Ratios, ResponseFrequencies Response);

    /// <summary>At which frequencies SAP2000 works out the response: all up to the largest, or interpolated between even steps, the modes of a modal
    /// case, deviations from them and frequencies given.</summary>
    public sealed record ResponseFrequencies(bool Interpolate, bool Limit, double Max, string? ModalCase, bool Even, double First, double Last, int Steps, bool AtModes, bool ByDeviation, IReadOnlyList<double> Deviations, bool AtSpecified, IReadOnlyList<double> Specified)
    {
        /// <summary>What every case of SAP2000 26.3 has there before it is changed.</summary>
        public static readonly ResponseFrequencies Default = new(false, true, 500, null, false, 0, 500, 10, false, false, [], false, []);
    }

    /// <summary>The soil-structure interaction of a case of the file, null when it has none.</summary>
    static SoilInteraction? SoilInteractionOf(Value c, Value model)
    {
        if (c.Field("SSIControl") is not { } s || s.Field("SoilProfile") is not { Number: > 0 } place || c.Items![24] is not { Bytes.Length: 41 } own || own.Bytes[IncludesSoil] == 0 || c.Field("WaveField") is not { } w || c.Field("SSIFrequencyResponse") is not { } f) return null;
        var profile = model.Field("SoilProfiles")?.Items?.ElementAtOrDefault((int)place.Number - 1);
        var layer = profile?.Field("Layers")?.Items?.ElementAtOrDefault((int)s.Field("ZLayer")!.Number - 1);
        double D(Value r, string field) => r.Field(field)!.Double;
        bool B(Value r, string field) => r.Field(field)!.Number != 0;
        IReadOnlyList<double> Doubles(string field) => [.. (f.Field(field)?.Items ?? []).Select(x => x.Double)];
        var modal = (int)f.Field("ModalCase")!.Number;
        return new(profile?.Field("Name")?.Text ?? "", D(s, "TopElevation"), D(s, "X"), D(s, "Y"), layer?.Field("Name")?.Text ?? "", B(s, "AutoRadius") ? null : D(s, "UserRadius"), (int)s.Field("HalfSpaceLayers")!.Number,
            (int)w.Field("WaveType")!.Number, D(w, "PropagationAngle"), B(w, "IncludeR"), B(w, "IncludeSV"), B(w, "IncludeP"), B(w, "IncludeSH"), B(w, "IncludeL"), D(w, "AngleSV"), D(w, "AngleP"), D(w, "AngleSH"),
            [.. (w.Field("CompositionRatios")?.Items ?? []).Select(x => new WaveRatio(D(x, "Frequency"), D(x, "R"), D(x, "SV"), D(x, "P"), D(x, "SH"), D(x, "L")))],
            new(B(f, "Interpolate"), B(f, "LimitFrequency"), D(f, "MaxFrequency"), modal > 0 ? model.Field("LoadCases")?.Items?.ElementAtOrDefault(modal - 1)?.Field("Name")?.Text : null,
                B(f, "Even"), D(f, "First"), D(f, "Last"), (int)f.Field("Steps")!.Number, B(f, "AtModes"), B(f, "Deviations"), Doubles("Deviation"), B(f, "Specified"), Doubles("Frequency")));
    }

    /// <summary>Gives a history in the frequency domain its soil-structure interaction, or takes it off.</summary>
    void SetSoilInteraction(Value c, SoilInteraction? soil)
    {
        var name = c.Field("Name")?.Text;
        if (c.Field("SSIControl") is not { } s || c.Field("WaveField") is not { } w || c.Field("SSIFrequencyResponse") is not { } f)
        { if (soil is null) return; throw Refused($"load case {name} with soil-structure interaction in a file of this version"); }
        if (soil is null) { s.Field("SoilProfile")!.Number = 0; return; }
        var profiles = root.Field("SoilProfiles")?.Items ?? [];
        var profile = profiles.FindIndex(x => x.Field("Name")?.Text.Equals(soil.Profile, StringComparison.OrdinalIgnoreCase) == true);
        if (profile < 0) throw new InvalidDataException($"The model has no soil profile {soil.Profile} for load case {name}.");
        var layers = profiles[profile].Field("Layers")?.Items ?? [];
        var layer = soil.Layer.Length == 0 ? 0 : layers.FindIndex(x => x.Field("Name")?.Text.Equals(soil.Layer, StringComparison.OrdinalIgnoreCase) == true);
        if (layer < 0) throw new InvalidDataException($"Soil profile {soil.Profile} has no layer {soil.Layer} for load case {name}.");
        if (soil.WaveType is not (1 or 2) || soil.HalfSpaceLayers < 1 || soil.Radius is { } r0 && !(r0 > 0)) throw Refused($"load case {name} with wave type {soil.WaveType}, {soil.HalfSpaceLayers} half space layers and radius {soil.Radius}");
        void Num(Value r, string field, long v) => r.Field(field)!.Number = v;
        void Dbl(Value r, string field, double v) => SetDouble(r.Field(field)!, v);
        Num(s, "SoilProfile", profile + 1); Dbl(s, "TopElevation", soil.TopElevation); Dbl(s, "X", soil.X); Dbl(s, "Y", soil.Y); Num(s, "ZLayer", layer + 1);
        Num(s, "AutoRadius", soil.Radius is null ? 1 : 0); Dbl(s, "UserRadius", soil.Radius ?? 1); Num(s, "HalfSpaceLayers", soil.HalfSpaceLayers);
        Num(w, "WaveType", soil.WaveType); Dbl(w, "PropagationAngle", soil.PropagationAngle);
        foreach (var (field, on) in new[] { ("IncludeR", soil.R), ("IncludeSV", soil.SV), ("IncludeP", soil.P), ("IncludeSH", soil.SH), ("IncludeL", soil.L) }) Num(w, field, on ? 1 : 0);
        Dbl(w, "AngleSV", soil.AngleSV); Dbl(w, "AngleP", soil.AngleP); Dbl(w, "AngleSH", soil.AngleSH);
        var ratios = w.Field("CompositionRatios")!;
        var template = ratios.Items is [{ } first, ..] ? first : throw NoTemplate("the wave composition ratios of a load case");
        ratios.Items = [.. (soil.Ratios.Count > 0 ? soil.Ratios : [new WaveRatio(0, 1, 1, 1, 1, 1)]).Select(x => { var v = Clone(template); foreach (var (k, y) in new[] { ("Frequency", x.Frequency), ("R", x.R), ("SV", x.SV), ("P", x.P), ("SH", x.SH), ("L", x.L) }) Dbl(v, k, y); return v; })];
        Count(ratios);
        w.Field("NumRatios")!.Number = ratios.Items.Count;
        var a = soil.Response;
        var cases = List("LoadCases");
        var modal = a.ModalCase is { Length: > 0 } ? cases.FindIndex(x => x.Field("Name")?.Text == a.ModalCase && x.Field("Type")?.Number == 3) + 1 : 0;
        if (modal == 0 && a.ModalCase is { Length: > 0 }) throw new InvalidDataException($"The model has no modal case {a.ModalCase} for load case {name}.");
        Num(f, "Interpolate", a.Interpolate ? 1 : 0); Num(f, "LimitFrequency", a.Limit ? 1 : 0); Dbl(f, "MaxFrequency", a.Max); Num(f, "ModalCase", modal);
        Num(f, "Even", a.Even ? 1 : 0); Num(f, "AtModes", a.AtModes ? 1 : 0); Num(f, "Deviations", a.ByDeviation ? 1 : 0); Num(f, "Specified", a.AtSpecified ? 1 : 0);
        Dbl(f, "First", a.First); Dbl(f, "Last", a.Last); Num(f, "Steps", a.Steps);
        foreach (var (count, field, values) in new[] { ("NumDeviations", "Deviation", a.Deviations), ("NumSpecified", "Frequency", a.Specified) })
        {
            var list = f.Field(field)!;
            list.Items = values.Count == 0 ? null : [.. values.Select(NewDouble)];
            if (values.Count == 0) list.Rows = list.Columns = 0; else { list.Rows = 1; list.Columns = values.Count; }
            f.Field(count)!.Number = values.Count;
        }
    }
}
