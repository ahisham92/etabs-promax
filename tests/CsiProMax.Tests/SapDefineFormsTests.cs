using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.Lateral;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>
/// SAP2000's Define forms the Engine had greyed: a frame section's Time Dependent Properties for every shape (Frame
/// Section Properties 13 - Time Dependent), and several mass sources by name (Mass Source: Add New, Add Copy, Delete,
/// Default Mass Source), each written into the .s2k as SAP2000 saves it and read back.
/// </summary>
static class SapDefineFormsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", name));

    static JsonNode Run(IReadOnlyList<Tool> tools, OfflineEtabs link, string tool, object args) =>
        tools.Single(x => x.Name == tool).Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    static List<Dictionary<string, string>> Rows(string text, string table) =>
        CsiTableText.Parse(text).FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];

    static int Tables(string text, string table) => text.Split('\n').Count(l => l.TrimEnd('\r') == $"TABLE:  \"{table}\"");

    /// <summary>The sample frame with SAP2000's time-dependent rows for two of its sections.</summary>
    static string WithTimeRows()
    {
        var add = string.Join("\n", [
            "TABLE:  \"FRAME SECTION PROPERTIES 13 - TIME DEPENDENT\"",
            "   SectionName=SteelCol   TypeSize=Auto   AutoSFSize=1",
            "   SectionName=ConcCol   TypeSize=User   AutoSFSize=1   UserValSize=0.15",
            "",
        ]);
        var text = Sample("sap2000-test-frame.s2k").Replace("\r", "");
        var at = text.IndexOf("END TABLE DATA", StringComparison.Ordinal);
        return (text[..at] + add + text[at..]).Replace("\n", "\r\n");
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("sap2000 Time Dependent Properties: every frame section's row is the Engine's, None and User go out in one table and come back", () =>
        {
            var m = S2kReader.Read(WithTimeRows(), "Time").Model;
            var rows = m.DefinitionTables?.GetValueOrDefault(DefineTables.SapFrameTimeDependent) ?? [];
            Check(rows.Count == 2 && rows.Exists(r => r["SectionName"] == "ConcCol" && r["TypeSize"] == "User" && r["UserValSize"] == "0.15"), "the file's rows are the Engine's: " + rows.Count);
            var link = new OfflineEtabs(m);
            // A steel section takes None, as SAP2000's form allows (it was greyed in the Engine).
            Run(DefineTools.All, link, "define_table_rows", new { table = DefineTables.SapFrameTimeDependent, name = "SteelBm", rows = new[] { new { TypeSize = "None" } } });
            Run(DefineTools.All, link, "define_table_rows", new { table = DefineTables.SapFrameTimeDependent, name = "SteelCol", rows = new[] { new { TypeSize = "User", AutoSFSize = "1", UserValSize = "0.2" } } });
            var text = S2kWriter.Write(m).Text;
            Check(Tables(text, "FRAME SECTION PROPERTIES 13 - TIME DEPENDENT") == 1, "one time-dependent table");
            var back = Rows(text, "FRAME SECTION PROPERTIES 13 - TIME DEPENDENT");
            Check(back.Count == 3, "three rows: " + back.Count);
            Check(back.Exists(r => r["SectionName"] == "SteelBm" && r["TypeSize"] == "None" && !r.ContainsKey("AutoSFSize")), "None as SAP2000 writes it");
            Check(back.Exists(r => r["SectionName"] == "SteelCol" && r["TypeSize"] == "User" && r["UserValSize"] == "0.2"), "the steel column's user size");
            var again = S2kReader.Read(text, "Time").Model.DefinitionTables![DefineTables.SapFrameTimeDependent];
            Check(again.Count == 3 && again.Exists(r => r["SectionName"] == "SteelBm" && r["TypeSize"] == "None"), "read back");
        });
        yield return ("sap2000 Time Dependent Properties: rows a model kept from its file stay beside the Engine's, never in a second table", () =>
        {
            var m = S2kReader.Read(Sample("sap2000-test-frame.s2k"), "Kept").Model;
            m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
            m.Kept["sap2000|FRAME SECTION PROPERTIES 13 - TIME DEPENDENT"] = [new() { ["SectionName"] = "ConcCol", ["TypeSize"] = "Auto", ["AutoSFSize"] = "1" }, new() { ["SectionName"] = "SteelBm", ["TypeSize"] = "Auto", ["AutoSFSize"] = "1" }];
            DefineTables.Set(m, DefineTables.SapFrameTimeDependent, "SteelBm", [new() { ["TypeSize"] = "None" }]);
            var text = S2kWriter.Write(m).Text;
            Check(Tables(text, "FRAME SECTION PROPERTIES 13 - TIME DEPENDENT") == 1, "one table");
            var back = Rows(text, "FRAME SECTION PROPERTIES 13 - TIME DEPENDENT");
            Check(back.Count == 2 && back.Single(r => r["SectionName"] == "SteelBm")["TypeSize"] == "None" && back.Single(r => r["SectionName"] == "ConcCol")["TypeSize"] == "Auto", "merged by section");
        });
        yield return ("sap2000 Time Dependent Properties: the row follows a renamed section and goes with a deleted one", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Td", [6, 5], [4], 2, 3.2));
            link.Model.Target = ProgramOptions.Sap2000;
            var m = link.Model;
            var concrete = m.Materials.First(x => x.IsConcrete).Name;
            Run(PropertyTools.All, link, "define_frame_shape", new { name = "W1", shape = "Concrete Rectangular", material = concrete, dims = new { D = 0.5, B = 0.3 } });
            Run(DefineTools.All, link, "define_table_rows", new { table = DefineTables.SapFrameTimeDependent, name = "W1", rows = new[] { new { TypeSize = "None" } } });
            Run(PropertyTools.All, link, "define_frame_shape", new { name = "W2", was = "W1", shape = "Concrete Rectangular", material = concrete, dims = new { D = 0.5, B = 0.3 } });
            Check(DefineTables.HasRow(m, DefineTables.SapFrameTimeDependent, "W2") && !DefineTables.HasRow(m, DefineTables.SapFrameTimeDependent, "W1"), "renamed with the section");
            Run(HandTools.All, link, "delete_definition", new { kind = "frame_section", name = "W2" });
            Check(!DefineTables.HasRow(m, DefineTables.SapFrameTimeDependent, "W2"), "deleted with the section");
        });
        yield return ("sap2000 Mass Source: several by name, a new default, the .s2k as SAP2000 saves it, and read back", () =>
        {
            var m = S2kReader.Read(Sample("sap2000-test-frame.s2k"), "Mass").Model;
            var link = new OfflineEtabs(m);
            Run(CaseTools.All, link, "define_mass_source", new { name = "MSSSRC2", add = true, elements = true, loads = new[] { new { pattern = "Dead", factor = 1.0 }, new { pattern = "Live", factor = 0.25 } } });
            var all = MassSource.All(m);
            Check(all.Count == 2 && all[0].IsDefault && !all[1].IsDefault, "added beside the default");
            Check(MassSource.Of(m).Name == "MSSSRC1", "the default is still the first");
            Run(CaseTools.All, link, "define_mass_source", new { was = "MSSSRC2", name = "MSSSRC2", elements = true, loads = new[] { new { pattern = "Dead", factor = 1.0 }, new { pattern = "Live", factor = 0.25 } }, @default = true });
            Check(MassSource.Of(m).Name == "MSSSRC2" && MassSource.Of(m).Loads.Count == 2, "the new default");
            Run(CaseTools.All, link, "define_mass_source", new { name = "COPY", add = true, elements = true });
            var text = S2kWriter.Write(m).Text;
            var rows = Rows(text, "MASS SOURCE");
            Check(rows.Count == 4, "four rows: " + rows.Count);
            Check(rows[0]["MassSource"] == "MSSSRC1" && rows[0]["IsDefault"] == "No" && rows[0]["Loads"] == "No", "the old default");
            Check(rows[1]["MassSource"] == "MSSSRC2" && rows[1]["IsDefault"] == "Yes" && rows[1]["Loads"] == "Yes" && rows[1]["LoadPat"] == "Dead", "the default's first row");
            Check(rows[2].Count == 3 && rows[2]["MassSource"] == "MSSSRC2" && rows[2]["LoadPat"] == "Live" && rows[2]["Multiplier"] == "0.25", "a further pattern on a row of its own, as SAP2000 saves it (x032)");
            var back = MassSource.All(S2kReader.Read(text, "Mass").Model);
            Check(back.Count == 3 && back.Single(s => s.IsDefault).Name == "MSSSRC2" && back.Single(s => s.Name == "MSSSRC2").Loads.Count == 2, "read back, the Live row too");
            // Delete: not the default, and the others stay.
            try { Run(HandTools.All, link, "delete_definition", new { kind = "mass_source", name = "MSSSRC2" }); throw new Exception("the default was deleted"); }
            catch (ToolInputException ex) { Check(ex.Message.Contains("default", StringComparison.Ordinal), ex.Message); }
            Run(HandTools.All, link, "delete_definition", new { kind = "mass_source", name = "COPY" });
            Check(MassSource.All(m).Select(s => s.Name).SequenceEqual(["MSSSRC1", "MSSSRC2"]), "COPY gone");
            // A rename: the load cases naming it follow.
            Run(CaseTools.All, link, "define_mass_source", new { was = "MSSSRC1", name = "MS-A", elements = true });
            Check(MassSource.All(m).Select(s => s.Name).SequenceEqual(["MS-A", "MSSSRC2"]) && MassSource.Of(m).Name == "MSSSRC2", "renamed, the default kept");
            var data = CaseTools.Definitions(m)["mass_sources"]!.AsArray();
            Check(data.Count == 2 && data[1]!["is_default"]!.GetValue<bool>(), "the form is told every source");
        });
        yield return ("Mass Source: an ETABS model keeps its one source as before", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("One", [6, 5], [4], 2, 3.2));
            var pattern = link.Model.LoadPatterns[0].Name;
            Run(CaseTools.All, link, "define_mass_source", new { name = "MsSrc9", elements = true, loads = new[] { new { pattern, factor = 1.0 } } });
            Run(CaseTools.All, link, "define_mass_source", new { name = "MsSrc8", elements = true });
            var all = MassSource.All(link.Model);
            Check(all.Count == 1 && all[0].Name == "MsSrc8" && all[0].IsDefault && all[0].Loads.Count == 0, "one source, renamed in place");
        });
        yield return ("Mass Source: an .e2k naming two sources gives each its own loads, the default the one that says so", () =>
        {
            var m = Templates.ConcreteFrame("Two", [6, 5], [4], 2, 3.2);
            m.Passthrough.RemoveAll(s => s.Heading == MassSource.Heading);
            m.Passthrough.Add(new RawSection { Heading = MassSource.Heading, Lines = [
                "  MASSSOURCE  \"A\"  INCLUDEELEMENTS \"Yes\"  INCLUDEADDEDMASS \"Yes\"  INCLUDELOADS \"Yes\"  ISDEFAULT \"No\"",
                "  MASSSOURCELOAD  \"A\"  \"Dead\"  1",
                "  MASSSOURCE  \"B\"  INCLUDEELEMENTS \"No\"  INCLUDEADDEDMASS \"Yes\"  INCLUDELOADS \"Yes\"  ISDEFAULT \"Yes\"",
                "  MASSSOURCELOAD  \"B\"  \"Live\"  0.5"] });
            var d = MassSource.Of(m);
            Check(d.Name == "B" && !d.Elements && d.Loads.Count == 1 && d.Loads[0].Pattern == "Live", "the default with its own load only: " + string.Join(",", d.Loads));
        });
    }
}
