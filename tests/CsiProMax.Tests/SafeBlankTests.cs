using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A new SAFE model saves straight into its own .FDB, from the start file that ships with the Engine (Ahmed 2026-12-23:
/// "don't publish unless the modelling is done"): each of the New Model form's ten templates, saved and read back.
/// </summary>
static class SafeBlankTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>
    /// Makes Seeds/blank-safe.fdb, the file a new SAFE model is saved from: SAFE 20.1's own save of RC-PN (SAFE's own
    /// verification example, Ehab's safe20-RC-PN-asis.FDB, 2026-12-13) with its dimension lines, group, combinations,
    /// table set, column section, title and log of saves taken out, so it holds SAFE's own default
    /// materials, sections, patterns, cases and preferences and no name of a person, a PC or a project.
    /// </summary>
    static void Make(string from, string to)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-blank-make-" + Guid.NewGuid().ToString("N") + ".FDB");
        File.Copy(from, work); File.SetAttributes(work, FileAttributes.Normal);
        try
        {
            // The table set names patterns, cases and combinations by place, so it goes first, with the log and the PC's name.
            var file = ProgramModel.Open(work);
            file.Section(10).Items!.First(v => v.Name == "TableSets").Items!.Clear();
            new EdbEdits(file).SetLog([]);
            new EdbEdits(file).SetProjectInformation(new Dictionary<string, string> { ["ModelName"] = "" });
            var usage = file.Section(1).Items![0].Items![2];
            usage.Bytes = [];
            file.Write(work);
            void Step(Action<StructuralModel> change)
            {
                var m = EdbSave.Open(work); change(m);
                var r = EdbSave.Save(work, m, work);
                Check(r.Written, string.Join("; ", r.Refused));
            }
            // Its slabs, columns, strips and grid stay: the first save of a new model takes them out (BlankFiles.FirstWrite),
            // and copies their records for the Engine's own.
            Step(m =>
            {
                m.Combos.Clear(); m.DimensionLines?.RemoveAll(d => d.DefaultSystem is null);
                foreach (var a in m.LineAssigns.Where(a => a.Section == "COL")) a.Section = "ConcCol";
                foreach (var s in m.Passthrough.Where(s => s.Heading == "GROUPS")) s.Lines.Clear();
            });
            Step(m =>
            {
                m.FrameSections.RemoveAll(s => s.Name == "COL");
                foreach (var p in m.Passthrough) p.Lines.RemoveAll(l => l.Contains("CONCRETESECTION", StringComparison.Ordinal) && l.Contains("\"COL\"", StringComparison.Ordinal));
            });
            File.Copy(work, to, true);
        }
        finally { File.Delete(work); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_MAKE_BLANK_SAFE") is { Length: > 0 } made && Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } saves)
            yield return ("safe blank: made from SAFE 20.1's own save", () => Make(Path.Combine(saves, "safe20-RC-PN-asis.FDB"), made));
        // The Quick Templates form's ten templates with the values it opens with (viewer.html nmDefaults, nmSafeDefaults), in m and kN.
        const string floor = "\"dead_pattern\":\"Dead\",\"live_pattern\":\"Live\",\"restraints\":\"fixed\",\"diaphragm\":\"rigid\",\"dead_load\":1,\"live_load\":4,\"left_edge\":0.3,\"right_edge\":0.3,\"top_edge\":0.3,\"bottom_edge\":0.3,\"column_size\":0.3,";
        const string drops = "\"drop_panels\":true,\"drop_size\":3,\"drop_thickness\":0.35,";
        const string ribs = "\"rib_depth\":0.35,\"rib_width_top\":0.125,\"rib_width_bottom\":0.12,\"rib_spacing\":0.8,";
        const string beams = "\"beam_x_depth\":0.6,\"beam_x_width\":0.3,\"beam_y_depth\":0.6,\"beam_y_width\":0.3,";
        const string soil = "\"dead_pattern\":\"Dead\",\"live_pattern\":\"Live\",\"left_edge\":1.8,\"right_edge\":1.8,\"top_edge\":1.8,\"bottom_edge\":1.8,\"footing_thickness\":0.6,\"subgrade\":27000,\"load_size\":0.6,";
        foreach (var (template, quick) in new[]
        {
            ("blank", ""), ("grid_only", ""),
            ("steel_deck", floor + "\"secondary_beams\":true,\"secondary_direction\":\"X\",\"secondary_max_spacing\":3,\"moment_frame\":\"intersecting\","),
            ("flat_slab", floor + drops + "\"slab_thickness\":0.2,\"stiff_at_columns\":true,"),
            ("flat_slab_perimeter_beams", floor + drops + beams + "\"slab_thickness\":0.2,"),
            ("two_way_or_ribbed_slab", floor + ribs + beams + "\"slab_thickness\":0.1,\"ribbed\":true,\"rib_direction\":\"X\","),
            ("waffle_slab", floor + ribs + drops + "\"slab_thickness\":0.1,"),
            ("single_footing", soil + "\"dead_p\":900,\"live_p\":450,"),
            ("combined_footing", soil + "\"load_direction\":\"X\",\"load_spacing\":7,\"l1_dead_p\":900,\"l1_live_p\":450,\"l2_dead_p\":900,\"l2_live_p\":450,"),
            ("base_mat", soil + "\"dead_p\":900,\"live_p\":450,"),
        })
            yield return ($"safe blank 12-23: a new SAFE model ({template}) saves as .FDB", () =>
            {
                var dir = Directory.CreateTempSubdirectory("cpm-blank-").FullName;
                try
                {
                    var link = new OfflineEtabs();
                    ModelerTools.All.Single(x => x.Name == "new_model").Run(JsonDocument.Parse("{\"title\":\"S\",\"program\":\"safe\",\"template\":\"" + template + "\",\"x_grids\":[{\"label\":\"A\",\"at\":0},{\"label\":\"B\",\"at\":8},{\"label\":\"C\",\"at\":16}],\"y_grids\":[{\"label\":\"1\",\"at\":0},{\"label\":\"2\",\"at\":8}],\"story_data\":[{\"name\":\"Story1\",\"height\":3}],\"quick\":{" + quick + (quick.Length > 0 ? "\"floor_story\":\"Story1\"" : "") + "}}").RootElement, link);
                    var m = link.Model;
                    link.SaveAsProgramFile(Path.Combine(dir, "new.FDB"));
                    var back = ProgramModelOpen.Open(Path.Combine(dir, "new.FDB")).Model;
                    Check(back.Areas.Count == m.Areas.Count && back.Lines.Count == m.Lines.Count, "objects lost");
                }
                finally { Directory.Delete(dir, true); }
            });
    }
}
