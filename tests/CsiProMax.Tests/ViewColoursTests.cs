using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>View by Colors of: the model's own colours reach the page (2026-12-31).</summary>
static class ViewColoursTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("view colours: real files", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_COLOUR_FILES") is not { Length: > 0 } list) return;
            foreach (var file in list.Split(';'))
            {
                var m = ProgramModelOpen.ReadItself(file)!.Model;
                Console.WriteLine(file + "\n  " + string.Join("; ", ViewColours.Names(m).Take(40).Select(x => x.Key.Kind + ":" + x.Key.Name + "=" + x.Value)));
                foreach (var d in ViewColours.Devices(m)) Console.WriteLine("  " + string.Join(",", d.Select(x => x.Key + "=" + x.Value)));
                Console.WriteLine("  design " + string.Join(";", ViewColours.DesignTypes(m).Sections.Take(12)));
            }
        });

        yield return ("view colours: the file's own colours of sections, materials and printers go to the views (SAFE's blank file)", () =>
        {
            var m = CsiProMax.ProgramFiles.BlankFiles.NewModel("safe", "Colours") ?? throw new Exception("no blank SAFE file");
            var names = ViewColours.Names(m);
            Check(names.Keys.Any(k => k.Kind == ViewColours.Materials) && names.Values.All(v => v.Length > 0), "materials' colours: " + string.Join(";", names.Take(5)));
            var devices = ViewColours.Devices(m);
            Check(string.Join(",", devices.Select(d => d["DeviceType"])) == "Screen,Printer,Color Printer" && devices[1]["ColorColumns"] == "Black" && devices[2]["ColorWalls"] == "Blue", "the three devices: " + string.Join(";", devices.Select(d => d["ColorColumns"])));
            (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Options - Colors - Display"] = [new() { ["DeviceType"] = "Printer", ["ColorColumns"] = "Red" }];
            Check(ViewColours.Devices(m) is [_, { } p, _] && p["ColorColumns"] == "Red" && p["ColorBeams"] == "Black", "a colour changed in the form wins over the file's");
            Check(!ModelFile.ToJson(m).Contains("ColoursOfFile", StringComparison.OrdinalIgnoreCase), "the file's colours are not part of the model a save compares");
        });

        yield return ("view colours: a frame's design type is its material's, or the procedure chosen for it", () =>
        {
            var m = Templates.ConcreteFrame("Colours", [6, 5], [4], 2, 3);
            var section = m.LineAssigns[0].Section!;
            Check(ViewColours.DesignTypes(m).Sections[section] == "Concrete", "a concrete section");
            DesignChoices.Set(m, "procedure", m.LineAssigns[0].Label + "@" + m.LineAssigns[0].Story, "No Design");
            Check(ViewColours.DesignTypes(m).Frames.Values.Single() == "No Design", "the chosen procedure");
        });

        yield return ("view colours: the page draws the printers' colours, and takes a definition's own before the Engine's list", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            var js = "let mode = 'printer', program = 'etabs', ownColours = {devices: [{DeviceType: 'Color Printer', ColorBeams: 'Red'}]}; const $ = () => ({value: mode}), rgb = x => x;\n" +
                Taken("const hmColorHex", "\n") + Taken("const sapColorWord", "\n") + "\n" + Taken("const sapColorHex", "\n") + "\n" + Taken("const sapInk = ", "\n") + "\n" + Taken("const printerDef", "function theme()") +
                "const a = deviceInk(); mode = 'bw'; const b = deviceInk(); program = 'sap2000'; const c = deviceInk(); mode = 'kind'; console.log([a.beam, a.column, b.column, b.wall, c.beam, c.floor, deviceInk()].join());";
            if (SpectrumFormCurveTests.Node(js) is not { } said) return; // a PC without node; GitHub's runners have it
            Check(said.Trim() == "#ff0000,#0000ff,#000000,#c0c0c0,#000000,#c0c0c0,", "the inks: " + said);
            Check(html.Contains("c = own(o.type, o.section) || palette") && html.Contains("c = own(\"mat\", m) || palette"), "the views lost the definitions' own colours");
        });
    }
}
