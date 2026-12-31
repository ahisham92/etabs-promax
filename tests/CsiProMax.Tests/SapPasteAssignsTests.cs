using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000 26.3's Assign > Copy Assigns and Paste Assigns (Joint, Frame/Cable/Tendon, Area) as pictured on Ahmed's PC
/// 2026-12-17 (field/reference-forms/sap2000/Assign: Assign menu (Copy Assigns enabled), Paste Assigns submenu, Joint
/// and Area Assigns Paste Options). The page is checked in CI; each paste is run on copies of the real models named by
/// CPM_SAP_BUTTONS (P01 and Model-B), saved into the .SDB and read back, as the form's OK runs it.
/// </summary>
static class SapPasteAssignsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Fn(string html, string head)
    {
        var at = html.IndexOf(head, StringComparison.Ordinal);
        Check(at > 0, "no " + head);
        return html[at..html.IndexOf("\n}\n", at, StringComparison.Ordinal)];
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap paste assigns: Joint and Area Assigns Paste Options are SAP2000 26.3's (pictures), and the submenu opens them", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var at = html.IndexOf("const sapPasteOther = {", StringComparison.Ordinal);
            Check(at > 0, "no sapPasteOther");
            var cfg = html[at..html.IndexOf("async function hmSapPasteOther", at, StringComparison.Ordinal)];
            string[][] want =
            [
                ["[\"Constraints\"", "[\"Restraints\"", "[\"Local Axes\"", "[\"Springs\"", "[\"Added Mass\"", "[\"Panel Zones\"", "[\"Patterns\"", "[\"Merge Numbers\"", "[\"Joint Force\"", "[\"Ground Displ\"", "[\"Veh Resp Comp\""],
                ["[\"Sections\"", "[\"Stiffness Modifiers\"", "[\"Local Axes\"", "[\"Springs\"", "[\"Added Mass\"", "[\"Automatic Meshing\"", "[\"Edge Constraints\"", "[\"Material Temps\"", "[\"Gravity\"", "[\"Uniform\"", "[\"Uniform to Frame\"",
                    "[\"Surface Pressure\"", "[\"Pore Pressure\"", "[\"Temperature\"", "[\"Strain\"", "[\"Rotate\"", "[\"Wind Press Coeff\"", "[\"Veh Resp Comp\""],
                // The solid's and the link's (pictures wall-stack-paste/2-* and 3-*, 2026-12-31).
                ["[\"Properties\"", "[\"Local Axes\"", "[\"Springs\"", "[\"Automatic\"", "[\"Edge Constraints\"", "[\"Material Temps\"", "[\"Gravity\"", "[\"Surface Pressure\"", "[\"Pore Pressure\"", "[\"Temperature\"", "[\"Veh Resp Comp\""],
                ["[\"Properties\"", "[\"Local Axes\"", "[\"Gravity\"", "[\"Deformation\"", "[\"Target Force\"", "[\"Veh Resp Comp\""],
            ];
            var last = -1;
            foreach (var part in want.SelectMany(x => x))
            {
                var i = cfg.IndexOf(part, last + 1, StringComparison.Ordinal);
                Check(i > last, "Paste Options: " + part + (i < 0 ? " is missing" : " is out of SAP2000's order"));
                last = i;
            }
            var form = Fn(html, "async function hmSapPasteOther(kind)");
            foreach (var part in new[] { "Assigns Paste Options (Copied From ${cfg.title} ${etsLabel(c.from)})", "<legend>${cfg.title} Assigns</legend>", "<legend>${cfg.title} Loads</legend>", "<legend>Selected Load Patterns</legend>", "Select Load", "Select All",
                "<legend>Groups</legend>", "Group Assigns", "Select Groups...", "Check/Uncheck All", "b.disabled = !d.querySelector(\"[data-p]:checked\")" })
                Check(form.Contains(part, StringComparison.Ordinal), "Paste Options lacks " + part);
            Check(html.Contains("pasteJ: () => hmSapPasteOther(\"j\"), pasteA: () => hmSapPasteOther(\"a\"), pasteS: () => hmSapPasteOther(\"s\"), pasteL: () => hmSapPasteOther(\"l\"), pasteF: () => hmSapPasteFrame()", StringComparison.Ordinal), "the submenu does not open the Paste Options forms");
            var menu = Fn(html, "function hmSapAssignMenu()");
            foreach (var part in new[] { "[...it(\"Copy Assigns\", \"copy\"), !sel.size && !selJ.size]", "[...it(\"Joint...\", \"pasteJ\"), !sapCopied(\"j\")]", "[...it(\"Frame/Cable/Tendon...\", \"pasteF\"), !sapCopied(\"f\")]", "[...it(\"Area...\", \"pasteA\"), !sapCopied(\"a\")]", "[...it(\"Solid...\", \"pasteS\"), !sapCopied(\"s\")]", "[...it(\"Link...\", \"pasteL\"), !sapCopied(\"l\")]" })
                Check(menu.Contains(part, StringComparison.Ordinal), "the Assign menu lacks " + part);
        });

        foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).Where(File.Exists))
        {
            var name = Path.GetFileName(model);
            yield return ($"sap paste assigns: a joint's Restraints and Joint Force pasted on another joint are saved into {name} and read back", () =>
            {
                string? to = null, restraint = null;
                Saved(model, m =>
                {
                    // The copied joint and the joint pasted on end up with a restraint the other joint had not (pinned or fixed:
                    // the .SDB writer refuses other restraints by name until a SAP2000 save shows their code).
                    var from = m.PointAssigns[0];
                    var target = m.PointAssigns.First(p => p.Point != from.Point);
                    to = target.Point + "@" + target.Story;
                    restraint = target.Restraint == "UX UY UZ" ? "UX UY UZ RX RY RZ" : "UX UY UZ";
                    var words = string.Join(",", restraint.Split(' ').Select(w => $"\"{w}\""));
                    return [("assign_joint_data", $$"""{"objects":["{{from.Point}}@{{from.Story}}"],"restraint":[{{words}}]}"""),
                        ("assign_object_loads", $$$"""{"kind":"joint_force","pattern":"{{{m.LoadPatterns[0].Name}}}","objects":["{{{from.Point}}}@{{{from.Story}}}"],"values":{"fz":-7}}"""),
                        ("assign_joint_data", $$"""{"objects":["{{to}}"],"restraint":[{{words}}]}"""),
                        ("paste_object_loads", $$"""{"from":"{{from.Point}}@{{from.Story}}","objects":["{{to}}"],"types":["FORCE"]}""")];
                }, back =>
                {
                    var p = back.PointAssigns.FirstOrDefault(x => x.Point + "@" + x.Story == to);
                    Check(p is not null && p.Restraint == restraint, $"the pasted restraint was not read back: {p?.Restraint}");
                    Check(back.PointLoads.Any(l => l.Object + "@" + l.Story == to), "the pasted joint force was not read back");
                });
            });
            yield return ($"sap paste assigns: an area's Sections and Stiffness Modifiers pasted on another area are saved into {name} and read back", () =>
            {
                string? to = null, section = null;
                Saved(model, m =>
                {
                    var from = m.AreaAssigns.First(a => a.Section is not null);
                    // another area, of another section where the model has one, so the paste changes it
                    var target = m.AreaAssigns.FirstOrDefault(a => a != from && a.Section is not null && a.Section != from.Section) ?? m.AreaAssigns.First(a => a != from && a.Section is not null);
                    to = target.Label + "@" + target.Story; section = from.Section;
                    return [("assign_shell_data", $$$"""{"objects":["{{{from.Label}}}@{{{from.Story}}}"],"modifiers":{"M11MOD":0.35,"M22MOD":0.35}}"""),
                        ("set_section", $$"""{"areas":["{{to}}"],"section":"{{from.Section}}"}"""),
                        ("assign_shell_data", $$$"""{"objects":["{{{to}}}"],"modifiers":{"M11MOD":0.35,"M22MOD":0.35}}""")];
                }, back =>
                {
                    var a = back.AreaAssigns.FirstOrDefault(x => x.Label + "@" + x.Story == to);
                    Check(a is not null && a.Section == section, $"the pasted section was not read back: {a?.Section}");
                    var mods = PropertyDefs.Modifiers(a!.Extra, PropertyDefs.ShellModifiers);
                    Check(mods.TryGetValue("M11MOD", out var v) && Math.Abs(v - 0.35) < 1e-9, "the pasted modifiers were not read back");
                });
            });
        }
    }

    static void Saved(string model, Func<StructuralModel, (string Tool, string Args)[]> make, Action<StructuralModel> check)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-paste-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        File.Copy(model, work);
        try
        {
            var engine = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself")).Model);
            foreach (var (tool, args) in make(engine.Model))
            {
                var r = new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(engine), new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(args)!));
                if (r.IsError) throw new Exception($"{tool} failed: " + r.Text[..Math.Min(300, r.Text.Length)]);
            }
            engine.Save();
            if (!engine.LastSave.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("not saved: " + engine.LastSave);
            check((ProgramModelOpen.ReadItself(work) ?? throw new Exception("the saved .SDB is not read back")).Model);
        }
        finally { File.Delete(work); }
    }
}
