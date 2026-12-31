using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Sap2000;

/// <summary>
/// The frame sections whose values the Engine's rules do not give to the last digit, worked out by SAP2000 itself when the Engine's Run has the model
/// open there, before the analysis (Ahmed 2026-12-31: every value the same as SAP2000's for 0.5.0).
/// SAP2000 keeps the values a file holds: opened, saved and opened again it did not work them out (SECVAL V10, SAP2000 26.3, 2026-12-31). It works
/// them out when a section is given to it. So each section is read from SAP2000 and given back with its own sizes, material, colour and notes, and its
/// property modifiers and bars are put back after it. Which shapes: a steel shape with a fillet or corner radius (its shear areas jump by up to half
/// where a corner falls on one of the 100 slices), a cold formed Z with sloped lips and a concrete trapezoid.
/// </summary>
public static class SapSectionsAgain
{
    const string General = "FRAME SECTION PROPERTIES 01 - GENERAL";

    /// <summary>The API's name of a shape whose values are worked out again; null for one whose values are SAP2000's own already.</summary>
    internal static string? Kind(IReadOnlyDictionary<string, string> row)
    {
        double At(string field) => double.TryParse(row.GetValueOrDefault(field), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
        // A section of a property file has the file's values.
        if (row.GetValueOrDefault("FromFile") == "Yes") return null;
        var shape = row.GetValueOrDefault("Shape") ?? "";
        if (shape == "Trapezoidal") return "Trapezoidal";
        if (shape == "Cold Formed Z") return row.GetValueOrDefault("LipAngle") is { Length: > 0 } && At("LipAngle") != 90 ? "ColdZ" : null;
        return At("FilletRadius") <= 0 ? null : shape switch { "I/Wide Flange" => "ISection_1", "Channel" => "Channel_2", "Tee" => "Tee_1", "Angle" => "Angle_1", "Box/Tube" => "Tube_1", _ => null };
    }

    /// <summary>The sections of the model it is done for: name and the API's name of the shape.</summary>
    internal static List<(string Name, string Kind)> Of(Dictionary<string, List<Dictionary<string, string>>> tables) =>
        [.. from row in tables.GetValueOrDefault(General) ?? []
            let kind = Kind(row)
            where kind is not null && row.GetValueOrDefault("SectionName") is { Length: > 0 }
            select (row["SectionName"], kind)];

    static readonly string[] Values = ["Area", "As2", "As3", "Torsion", "I22", "I33", "S22", "S33", "Z22", "Z33", "R22", "R33"];

    /// <summary>Does it for all of them and says what was done, for the Run Report; nothing to do says nothing.</summary>
    public static List<string> PutInto(ICsiLink link, Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        var program = link.Program.Name;
        var (moved, left) = (new List<string>(), new List<string>());
        var sections = Of(tables);
        foreach (var (name, kind) in sections)
        {
            try
            {
                if ((bool)link.Raw($"have the section {name} worked out", m => Again((object)m, name, kind))!) moved.Add(name);
            }
            catch (EtabsException ex) when (!ex.NoAnswer) { left.Add($"{name} ({ex.Message.TrimEnd('.')})"); }
        }
        var said = new List<string>();
        static string Names(List<string> n) => string.Join(", ", n.Take(8)) + (n.Count > 8 ? $" and {n.Count - 8} more" : "");
        if (sections.Count > left.Count) said.Add($"{program} worked out the values of {sections.Count - left.Count} section{(sections.Count - left.Count == 1 ? "" : "s")} with fillets, sloped lips or a trapezoid itself before the analysis"
            + (moved.Count == 0 ? "; they were the same." : $", so the results are on its own values ({moved.Count} had a small difference: {Names(moved)})."));
        if (left.Count > 0) said.Add($"{program} did not work out {left.Count} section{(left.Count == 1 ? "" : "s")} again, so {(left.Count == 1 ? "it keeps" : "they keep")} the Engine's values, close to its own: {Names(left)}.");
        return said;
    }

    /// <summary>Gives one section back to SAP2000 as it is there; true when a value of it changed. A refusal throws, and the section is then as it was.</summary>
    internal static bool Again(object model, string name, string kind)
    {
        Dictionary<string, object?> Named() => new(StringComparer.OrdinalIgnoreCase) { ["Name"] = name };
        JsonObject? Read(string path)
        {
            try { return ApiCall.Invoke(model, path, Named()) is var call && ApiCall.Worked(call) ? call["values"] as JsonObject : null; }
            catch (Exception ex) when (ex is MissingMethodException or ToolInputException or EtabsException) { return null; }
        }
        void Give(string path, JsonObject values, string what)
        {
            var args = Named();
            foreach (var (key, value) in values) if (!key.Equals("FileName", StringComparison.OrdinalIgnoreCase)) args[key] = value;
            try { ApiCall.Must(model, path, args, what); }
            catch (Exception ex) when (ex is MissingMethodException or ToolInputException) { throw new EtabsException(ex.Message); }
        }

        if (Read("PropFrame.Get" + kind) is not { } sizes) throw new EtabsException("this version does not give its sizes");
        if (sizes.FirstOrDefault(v => v.Key.Equals("FileName", StringComparison.OrdinalIgnoreCase)).Value?.ToString() is { Length: > 0 }) return false;
        // A section given again starts from modifiers of 1 and the program's own bars, so both are read first; what cannot be read is not risked.
        if (Read("PropFrame.GetModifiers") is not { } modifiers) throw new EtabsException("its property modifiers could not be read");
        JsonObject? bars = null; string? barKind = null;
        if (kind == "Trapezoidal")
        {
            barKind = ApiCall.Number(Read("PropFrame.GetTypeRebar")?.FirstOrDefault(v => v.Key.Equals("MyType", StringComparison.OrdinalIgnoreCase)).Value) switch { 0 => null, 1 => "RebarColumn", 2 => "RebarBeam", _ => throw new EtabsException("what its bars are could not be read") };
            if (barKind is not null && (bars = Read("PropFrame.Get" + barKind)) is null) throw new EtabsException("its bars could not be read");
        }
        var before = Read("PropFrame.GetSectProps");
        Give("PropFrame.Set" + kind, sizes, "take the section again");
        Give("PropFrame.SetModifiers", modifiers, "put its property modifiers back");
        if (bars is not null) Give("PropFrame.Set" + barKind, bars, "put its bars back");
        var after = Read("PropFrame.GetSectProps");
        double Of(JsonObject? from, string key) => ApiCall.Number(from?.FirstOrDefault(v => v.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value);
        return Values.Any(v => Of(before, v) is var a && Of(after, v) is var b && Math.Abs(a - b) > 1e-7 * Math.Abs(b));
    }
}
