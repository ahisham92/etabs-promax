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
/// property modifiers, which that sets to 1, are put back after it, and then its column or beam bars, to be sure (SECVAL2, nine sections, 2026-12-31:
/// two values made wrong by us came back as SAP2000's own, sizes, modifiers and bars the same, and the saved file kept them). SAP2000's own analysis
/// takes the bars off a trapezoid in the copy it analyses, given back or not (BARS, 2026-12-31); the engineer's own file keeps them. A section with a notional size of the user's is left alone: no call gives it back. Which shapes: a steel shape with a fillet or corner radius (its shear areas jump by up to half
/// where a corner falls on one of the 100 slices), a cold formed Z with sloped lips and a concrete trapezoid.
/// </summary>
public static class SapSectionsAgain
{
    const string General = "FRAME SECTION PROPERTIES 01 - GENERAL", TimeDependent = "FRAME SECTION PROPERTIES 13 - TIME DEPENDENT", DoubleAngles = "SECTION DESIGNER PROPERTIES 08 - SHAPE DOUBLE ANGLE";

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
    internal static List<(string Name, string Kind)> Of(Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        var users = (tables.GetValueOrDefault(TimeDependent) ?? []).Where(r => r.GetValueOrDefault("TypeSize") == "User").Select(r => r.GetValueOrDefault("SectionName") ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        return
        [.. from row in tables.GetValueOrDefault(General) ?? []
            let kind = Kind(row)
            where kind is not null && row.GetValueOrDefault("SectionName") is { Length: > 0 } name && !users.Contains(name)
            select (row["SectionName"], kind)];
    }

    static readonly string[] Values = ["Area", "As2", "As3", "Torsion", "I22", "I33", "S22", "S33", "Z22", "Z33", "R22", "R33"];

    /// <summary>Does it for all of them and says what was done, for the Run Report; nothing to do says nothing.</summary>
    public static List<string> PutInto(ICsiLink link, Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        var program = link.Program.Name;
        var (moved, left, bare) = (new List<string>(), new List<string>(), new List<string>());
        var sections = Of(tables);
        foreach (var (name, kind) in sections)
        {
            try
            {
                // The link turns any other exception into its own, so modifiers or bars that did not go back are told apart inside the call.
                var how = (string?)link.Raw($"have the section {name} worked out", m => { try { return Again((object)m, name, kind) ? "moved" : "same"; } catch (InvalidOperationException) { return "bare"; } });
                if (how == "moved") moved.Add(name); else if (how == "bare") bare.Add(name);
            }
            catch (EtabsException ex) when (!ex.NoAnswer) { left.Add($"{name} ({ex.Message.TrimEnd('.')})"); }
        }
        var said = new List<string>();
        static string Names(List<string> n) => string.Join(", ", n.Take(8)) + (n.Count > 8 ? $" and {n.Count - 8} more" : "");
        if (sections.Count > left.Count) said.Add($"{program} worked out the values of {sections.Count - left.Count} section{(sections.Count - left.Count == 1 ? "" : "s")} with fillets, sloped lips or a trapezoid itself before the analysis"
            + (moved.Count == 0 ? "; they were the same." : $", so the results are on its own values ({moved.Count} had a small difference: {Names(moved)})."));
        if (left.Count > 0) said.Add($"{program} did not work out {left.Count} section{(left.Count == 1 ? "" : "s")} again, so {(left.Count == 1 ? "it keeps" : "they keep")} the Engine's values, close to its own: {Names(left)}.");
        // A Section Designer section is not given back, so this one value stays ours in a Run too (Ahmed 2027-01-01: published with it named).
        var turned = (tables.GetValueOrDefault(DoubleAngles) ?? []).Where(r => double.TryParse(r.GetValueOrDefault("Rotation"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var by) && by % 180 != 0)
            .Select(r => r.GetValueOrDefault("SectionName") ?? "").Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (turned.Count > 0) said.Add($"The torsion constant of {Names(turned)} (a turned double angle in Section Designer) is the Engine's, up to about 2% from {program}'s own.");
        if (bare.Count > 0) said.Add($"{program} did not take the property modifiers or the bars of {Names(bare)} back, so this run is without them: set them again and run again.");
        return said;
    }

    /// <summary>Gives one section back to SAP2000 as it is there; true when a value of it changed. A refusal throws, and the section is then as it was;
    /// an <see cref="InvalidOperationException"/> says that its modifiers or bars did not go back.</summary>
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
            var got = values.Where(v => !v.Key.Equals("FileName", StringComparison.OrdinalIgnoreCase)).ToList();
            try
            {
                // Each value goes where it was read from: by its name, or by its place where the two calls name it differently. A call that wants
                // more or less than was read is not made, so that no size is ever left at 0.
                var wants = ApiCall.Parameters(model, path, args).Where(p => !p.Name!.Equals("Name", StringComparison.OrdinalIgnoreCase)).ToList();
                if (wants.Count != got.Count) throw new EtabsException("this version does not take back all it gives of it");
                for (var i = 0; i < wants.Count; i++) args[wants[i].Name!] = (got.FirstOrDefault(v => v.Key.Equals(wants[i].Name, StringComparison.OrdinalIgnoreCase)) is { Key: not null } same ? same : got[i]).Value;
                ApiCall.Must(model, path, args, what);
            }
            catch (Exception ex) when (ex is MissingMethodException or ToolInputException) { throw new EtabsException(ex.Message); }
        }

        if (Read("PropFrame.Get" + kind) is not { } sizes) throw new EtabsException("this version does not give its sizes");
        if (sizes.FirstOrDefault(v => v.Key.Equals("FileName", StringComparison.OrdinalIgnoreCase)).Value?.ToString() is { Length: > 0 }) return false;
        // A section given again starts from modifiers of 1, so they are read first; what cannot be read is not risked.
        if (Read("PropFrame.GetModifiers") is not { } modifiers) throw new EtabsException("its property modifiers could not be read");
        // The bars: a column's (1) or a beam's (2). A shape or material that has none gives none.
        var bars = Read("PropFrame.GetTypeRebar") is { Count: > 0 } type ? ApiCall.Number(type.First().Value) switch { 1 => "RebarColumn", 2 => "RebarBeam", _ => null } : null;
        var reinforced = bars is null ? null : Read("PropFrame.Get" + bars) ?? throw new EtabsException("its bars could not be read");
        var before = Read("PropFrame.GetSectProps");
        Give("PropFrame.Set" + kind, sizes, "take the section again");
        try
        {
            Give("PropFrame.SetModifiers", modifiers, "put its property modifiers back");
            // The bars last, so that nothing set before them can touch them.
            if (reinforced is not null) Give("PropFrame.Set" + bars, reinforced, "put its bars back");
        }
        catch (EtabsException ex) when (!ex.NoAnswer) { throw new InvalidOperationException(ex.Message, ex); }
        var after = Read("PropFrame.GetSectProps");
        double Of(JsonObject? from, string key) => ApiCall.Number(from?.FirstOrDefault(v => v.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value);
        return Values.Any(v => Of(before, v) is var a && Of(after, v) is var b && Math.Abs(a - b) > 1e-7 * Math.Abs(b));
    }
}
