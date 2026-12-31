using System.Diagnostics;

/// <summary>Windows that stay open follow the model, and the Model Explorer's right-click menus (Ahmed 2026-12-31).</summary>
static class WindowsFollowTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Between(string page, string from, string to)
    {
        int a = page.IndexOf(from, StringComparison.Ordinal), b = a < 0 ? -1 : page.IndexOf(to, a, StringComparison.Ordinal);
        Check(a >= 0 && b > a, $"'{from}' is gone from the page");
        return page[a..b];
    }

    static void Node(string script)
    {
        var file = Path.Combine(Path.GetTempPath(), "cpm-follow-" + Guid.NewGuid().ToString("N")[..8] + ".js");
        File.WriteAllText(file, script);
        try
        {
            Process? node;
            try { node = Process.Start(new ProcessStartInfo("node", $"\"{file}\"") { RedirectStandardError = true, UseShellExecute = false }); }
            catch (System.ComponentModel.Win32Exception) { return; } // no node here
            var error = node!.StandardError.ReadToEnd(); node.WaitForExit();
            Check(node.ExitCode == 0, error);
        }
        finally { File.Delete(file); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));

        yield return ("open windows: a list made again keeps what was picked, also under its new name", () =>
        {
            Node(Between(page, "const dlgFollow = {", "if (window.cpmOnModel) window.cpmOnModel(() => dlgFollow") + """

                globalThis.Event = class { };
                const made = names => ({multiple: true, tagName: "SELECT", options: names.map(value => ({value, selected: false})), dispatchEvent() {}});
                const picked = (was, many, now) => { const b = made(now); dlgFollow.put({querySelector: () => b}, [{at: "#x", names: was, many}]); return b.options.filter(o => o.selected).map(o => o.value).join(); };
                const is = (a, b) => { if (a !== b) throw new Error(a + " instead of " + b); };
                is(picked(["A", "B", "C"], ["B"], ["A", "B", "C", "D"]), "B");
                is(picked(["A", "B", "C"], ["B"], ["A", "New", "C"]), "New");
                is(picked(["A", "B", "C"], ["B", "C"], ["A", "C"]), "C");
                is(picked(["A", "B", "C"], ["B"], ["A", "X", "Y"]), "");
                for (const t of ["Select by Groups", "Beam Schedule", "Results Coverage", "Story Response", "Crack Width"]) if (!dlgFollow.kinds.test(t)) throw new Error(t + " does not follow the model");
                for (const t of ["Select Loads", "Material Property Data", "Run Report"]) if (dlgFollow.kinds.test(t)) throw new Error(t + " would be made again");
                """);
            Check(page.Contains("window.cpmOnModel(() => dlgFollow.changed())", StringComparison.Ordinal), "the open windows are not told of a change");
        });

        yield return ("open windows: Enter and Esc act on the form on top alone", () =>
            Check(page.Contains(".pop() !== d) return; if (e.key === \"Escape\")", StringComparison.Ordinal), "a key may press the buttons of two forms at once"));

        yield return ("elevation name: Set Elevation Name has the program's own name and its tick box, as pictured", () =>
        {
            foreach (var words in new[] { "dialog(\"Set Elevation Name\"", "<legend>Elevation Name</legend>", "Use Program Default Name", "} @ ${g.dir}=${num(L(g.at))} ${lu()}`" })
                Check(page.Contains(words, StringComparison.Ordinal), $"'{words}' is gone");
        });

        yield return ("model explorer: each command finds its own button in the programs' Define forms", () =>
        {
            Node("const explore = {" + Between(page, "  verbs: {add:", "\n") + """
                };
                const has = {add: ["Add New Material...", "Add New Load", "Add Section Cut...", "Add", "Add Vehicle..."], copy: ["Add Copy of Property..."],
                  mod: ["Modify/Show Material...", "Modify Load", "Change Name", "Modify Load Pattern"], del: ["Delete Material", "Delete"]};
                const not = {add: ["Add Copy of Property...", "Add Default Design Combos...", "Add Standard Vehicle...", "Add Common Bar Set..."], mod: ["Modify Lateral Load...", "Modify Multiple"], del: ["Delete Multiple Properties..."]};
                for (const v in has) for (const t of has[v]) if (!explore.verbs[v].test(t)) throw new Error(v + " does not find " + t);
                for (const v in not) for (const t of not[v]) if (explore.verbs[v].test(t)) throw new Error(v + " takes " + t);
                """);
            foreach (var kind in new[] { "material", "frame_section", "shell_section", "load_pattern", "load_case", "combination", "group" })
                Check(page.Contains($": \"{kind}\"", StringComparison.Ordinal) && CsiProMax.Model.NameKinds.Words.ContainsKey(kind), kind + " has no Rename");
        });
    }
}
