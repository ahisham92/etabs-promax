/// <summary>
/// SAP2000 26.3's Display menu, Show Object Load Assigns forms and Show Tables (Choose Tables) in the Engine, as
/// pictured on Ahmed's PC 2026-12-17 (field/reference-forms/sap2000/Display). Display changes nothing in the model, so
/// the page is checked item for item.
/// </summary>
static class SapDisplayMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Fn(string html, string head)
    {
        var at = html.IndexOf(head, StringComparison.Ordinal);
        Check(at > 0, "no " + head);
        return html[at..html.IndexOf("\n}\n", at, StringComparison.Ordinal)];
    }
    static void InOrder(string body, string what, params string[] parts)
    {
        var last = -1;
        foreach (var o in parts)
        {
            var i = body.IndexOf(o, StringComparison.Ordinal);
            Check(i > last, what + ": " + o + (i < 0 ? " is missing" : " is out of SAP2000's order"));
            last = i;
        }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap display: the Display menu and Show Object Load Assigns submenu are SAP2000 26.3's item for item", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            InOrder(Fn(html, "function sapDisplayMenu(has)"), "Display menu", "[\"Show Undeformed Shape\", \"r:model\", \"F4\"]", "[\"Show Misc Object Assigns\"", "[\"Show Misc Element Assigns\"",
                "[\"Show Object Load Assigns\", [[\"Joint...\"", "[\"Frame...\", \"sdl:frame\"", "[\"Cable...\", \"sdl:cable\"", "[\"Tendon...\", \"sdl:tendon\"", "[\"Area...\", \"sdl:shell\"", "[\"Solid...\", \"sdl:solid\"", "[\"Link...\", \"sdl:link\"", "[\"Load Pattern...\"", "[\"Load Case...\"",
                "[\"Show Element Load Assigns\"", "[\"Show Paths...\"", "[\"Show Load Case Tree...\"", "[\"Show Deformed Shape...\", \"dlg:deformed\", \"F6\"", "[\"Show Forces/Stresses\"",
                "[\"Show Virtual Work Diagram...\"", "[\"Show Influence Lines...\"", "[\"Show Response Spectrum Curves...\"", "[\"Show Plot Functions...\", \"xy:history\", \"F12\"",
                "[\"Show Static Pushover Curve...\"", "[\"Show Hinge Results...\"", "[\"Show Floor Vibration Results...\"", "[\"Show Tables...\", \"tables\", \"Ctrl+T\"]",
                "[\"Save Named Display...\"", "[\"Show Named Display...\"", "[\"Show Named View...\"");
            Check(html.Contains("if (program === \"sap2000\" && window.cpmLive) return sapDisplayMenu(has);", StringComparison.Ordinal), "the SAP2000 Display menu is not used on SAP2000 models");
            Check(html.Contains("if (name.startsWith(\"sdl:\")) return sapDisplay(name.slice(4));", StringComparison.Ordinal), "the Display actions are not wired");
        });
        // The forms pictured 2026-12-22 (Edit, View, Select, Options and Display menus): each title and its groups and words.
        yield return ("sap2000 forms: the Edit, View, Select, Options and Display forms of the 2026-12-22 pictures have SAP2000's titles and boxes", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            void Form(string head, params string[] words)
            {
                var body = Fn(html, head);
                foreach (var w in words) Check(body.Contains(w, StringComparison.Ordinal), head + " lacks " + w);
            }
            Form("function sapGridAtPoints(", "Add Grid Lines at Selected Points", "Constant X", "Constant Y", "Constant Z");
            Form("function sapMergeJoints(", "Merge Selected Points", "Merge Tolerance");
            Form("function sapAlign(", "Align Selected Points", "Align Points to X-Ordinate", "Align Points to Nearest Line");
            Form("function sapTrim(", "Trim or Extend Selected Frames", "Trim Frames", "Extend Frames");
            Form("function sapDivideAreas(", "Divide Selected Areas", "Divide Area Using General Divide Tool Based on Selected Points and Frames", "Local Axes for Added Points", "Restraints and Constraints for Added Points");
            Form("function sapDivideSolids(", "Divide Selected Solids", "Number of Solids Between Faces");
            Form("function sapExpandAreas(", "Expand or Shrink Selected Areas", "Offset All Area Edges", "Offset Distance (Positive Distance Expands)");
            Form("function sapMergeDuplicates(", "\"MergeDuplicates\"", "Assignments that Can Be Merged", "Keep Assignments on Oldest Object");
            Form("function sapChangeLabels(", "Interactive Name Change", "Choose A Named Item Type", "Auto Relabel Control", "Minimum Number of Digits", "relabel_objects");
            Form("function sapLimits(", "Set Limits", "Set Axis Limits", "Draw Limits on Plane", "Ignore Limit Settings", "Apply to All Windows");
            Form("function sapLinesParallel(", "Select Lines Parallel to Coordinate Axes or Plane", "Compare Line Orientation To", "Tolerance Angle");
            Form("async function sapOptAct(", "Set Database Table Formats File", "Set Table Name Source", "Graphics Mode Settings", "Set Calculator Memory", "Model Auto Save Options", "Save Model Settings");
        });
        yield return ("sap display: Display Load Assigns forms and SAP2000's Choose Tables (Named Sets, Table Formats File, Options/Preferences Data)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var loads = Fn(html, "function sapShowLoads(kind, old)");
            foreach (var part in new[] { "Display Load Assigns - ", "Load Pattern Name", "Resolve Forces in this Coordinate System", "Load Type" })
                Check(loads.Contains(part, StringComparison.Ordinal), "Display Load Assigns lacks " + part);
            var ct = Fn(html, "function etrChooseTables");
            foreach (var part in new[] { "sapT = !ed && program === \"sap2000\"", "<button disabled>Save Named Set...</button>", "<button disabled>Delete Named Set...</button>", "Table Formats File...", "Current Table Formats File:  ", "\"Program Default\"", "\"Options/Preferences Data\"" })
                Check(ct.Contains(part, StringComparison.Ordinal), "SAP2000 Choose Tables lacks " + part);
        });
        yield return ("sap options: the Options menu is SAP2000 26.3's item for item (Options menu.jpg), its ticks on as pictured", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            InOrder(Fn(html, "function sapOptionsMenu(forms, engine)"), "Options menu", "at(\"Dimensions/Tolerances...\", \"Preferences - Dimensional\")", "[\"Colors\", [at(\"Display...\"", "at(\"Output...\"",
                "[\"Set Program Default Display Units...\", \"u:form\", \"Ctrl+U\"]", "[\"Database\"", "[\"Graphics Mode\"", "[\"Set Calculator Memory...\"", "t(\"AutoRefresh\")", "t(\"BoundPlane\")", "t(\"MomentTens\")", "t(\"Sound\")",
                "[\"3D View Up Direction\"", "[\"Lock Model\", \"m:etn:lock\"]", "[\"Auto Save Model...\"", "t(\"FloatProps\")", "t(\"ScrollValues\")", "t(\"ToolTips\")", "[\"Show Model Explorer\", \"explorer\"]",
                "[\"Save Model Settings...\"", "[\"Customize Keyboard Shortcuts\"", "[\"Reset Toolbars\"");
            Check(html.Contains("const sapOptDefault = {AutoRefresh: true, BoundPlane: true, MomentTens: true, Sound: true, FloatProps: true, ScrollValues: true, ToolTips: false};", StringComparison.Ordinal), "the ticks are not on as the picture shows them");
            Check(html.Contains("if (program === \"sap2000\" && window.cpmLive) m.Options = sapOptionsMenu(of, viewerMenus().Options);", StringComparison.Ordinal), "the SAP2000 Options menu is not used on SAP2000 models");
            Check(html.Contains("if (name.startsWith(\"sop:\")) return sapOptToggle(name.slice(4));", StringComparison.Ordinal) && html.Contains("if (a.startsWith(\"sop:\")) return sapOpt(a.slice(4));", StringComparison.Ordinal), "the Options ticks are not wired");
        });
    }
}
