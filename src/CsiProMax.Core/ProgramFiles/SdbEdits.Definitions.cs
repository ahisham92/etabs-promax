using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Definitions the Engine's buttons change in a SAP2000 26.3 .SDB besides objects and loads: the mass source changed in
/// place and grid lines (Ahmed 2026-12-05: every Engine button saves into the .SDB, with no refusal and no .s2k).
/// </summary>
public sealed partial class SdbEdits
{
    /// <summary>Changes a mass source in place, as SourceMass.SetMassSource does with a name the model has: the same fields
    /// x032 showed for a new one (Elements, Masses, Loads, NumLoads, the pattern places and factors). With
    /// <paramref name="makeDefault"/> it becomes the default and takes the old default's place in every load case.</summary>
    public void SetMassSource(string name, bool elements, bool masses, IReadOnlyList<(string Pattern, double Factor)> loads, bool makeDefault)
    {
        Unlocked();
        var sources = List("MassSources");
        var at = sources.FindIndex(m => m.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The model has no mass source {name}.");
        var m = sources[at];
        var patterns = List("LoadPatterns");
        m.Field("Elements")!.Number = elements ? 1 : 0;
        m.Field("Masses")!.Number = masses ? 1 : 0;
        m.Field("Loads")!.Number = loads.Count > 0 ? 1 : 0;
        m.Field("NumLoads")!.Number = loads.Count;
        var places = loads.Select(l =>
        {
            var p = patterns.FindIndex(x => x.Field("Name")?.Text == l.Pattern);
            return p >= 0 ? (long)p + 1 : throw new InvalidDataException($"The model has no load pattern {l.Pattern}.");
        }).ToList();
        var pl = m.Field("LoadPatterns")!;
        var sf = m.Field("ScaleFactors")!;
        if (loads.Count == 0) { pl.Items = null; sf.Items = null; pl.Rows = pl.Columns = sf.Rows = sf.Columns = 0; }
        else
        {
            pl.Items = places.Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList();
            sf.Items = loads.Select(l => { var v = new Value { Kind = Kind.Double }; SetDouble(v, l.Factor); return v; }).ToList();
            Count(pl);
            Count(sf);
        }
        if (!makeDefault || m.Field("IsDefault")!.Number == 1) return;
        var oldDefault = sources.FindIndex(x => x.Field("IsDefault")?.Number == 1) + 1;
        if (oldDefault > 0) sources[oldDefault - 1].Field("IsDefault")!.Number = 0;
        m.Field("IsDefault")!.Number = 1;
        foreach (var c in List("LoadCases"))
            if (c.Items?[7] is { } used && used.Number == oldDefault) used.Number = at + 1;
    }

    /// <summary>Adds a grid line to a coordinate system the model has: a copy of the system's last line on that axis with
    /// its label, coordinate, line type (field 11), colour, shown flag (field 19) and bubble end (field 16, byte 15) set,
    /// as SdbModel reads them (sap-vars v131). The lines keep coordinate order; a line after the last one goes at the end.</summary>
    public void AddGridLine(string system, string axis, string id, double coordinate, bool primary, long color, bool visible, bool? bubbleAtStart)
    {
        var cs = List("CoordSystems").FirstOrDefault(c => c.Field("Name")?.Text.Equals(system, StringComparison.OrdinalIgnoreCase) == true)
            ?? throw new InvalidDataException($"The model has no coordinate system {system}.");
        var listName = axis.ToUpperInvariant() switch { "X" => "XGrids", "Y" => "YGrids", "Z" => "ZGrids", _ => throw new ArgumentException($"A grid line runs in X, Y or Z, not {axis}.") };
        var holder = cs.Field(listName)!;
        var lines = holder.Items ?? throw NoTemplate($"a {axis} grid line in {system}");
        var template = lines.LastOrDefault(g => Is(g, "S_GUIDE", 2)) ?? throw NoTemplate($"a {axis} grid line in {system}");
        if (lines.Any(g => g.Class is not null && g.Field("Coordinate")!.Double == coordinate && g.Field("GridID")!.Text == id))
            throw new InvalidDataException($"{system} already has grid line {id} at {N(coordinate)}.");
        var place = lines.FindIndex(g => g.Class is not null && g.Field("Coordinate")!.Double > coordinate);
        if (place >= 0) throw Refused($"a grid line before another one ({id} at {N(coordinate)}); where SAP2000 puts it was not in the saves yet");
        var g = Clone(template);
        SetText(g.Field("GridID")!, id);
        SetDouble(g.Field("Coordinate")!, coordinate);
        g.Items![11].Number = primary ? 1 : 2;
        g.Field("Color")!.Number = color;
        g.Items[19].Number = visible ? 1 : 0;
        if (bubbleAtStart is { } start)
        {
            g.Items[16].Number = start ? 1 : 2;
            g.Items[15].Number = start ? 1 : 0;
        }
        lines.Add(g);
        Count(holder);
    }

    /// <summary>Adds a linear link property, as PropLink.SetLinear does. The file keeps link properties in a list whose
    /// layout no SAP2000 save has shown yet (sap-writer-z z004, z005 asked for), so it is refused by name until then.</summary>
    public void AddLinearLink(string name, bool[] dofs, bool[] fixedDofs, double[] stiffness, double[] damping, IReadOnlyDictionary<string, string> general) =>
        throw Refused($"link property {name}: the place SAP2000 26.3 keeps link properties in the .SDB is being learnt from its own saves");
}
