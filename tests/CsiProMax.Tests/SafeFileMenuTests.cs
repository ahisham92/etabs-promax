using System;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// SAFE 20.1's File forms in the Engine (pictures field/reference-forms/safe/File, Ehab's PC 2026-12-15): Print Graphics,
/// Project Information and Choose Tables for Export to Excel as SAFE shows them.
/// </summary>
static class SafeFileMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe file: SAFE models get SAFE's Print Graphics, Project Information and Choose Tables for Export to Excel", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("[[\"Print Graphics...\", \"m:etf:print\", \"Ctrl+P\"], 0, [\"Project Information...\", \"m:etf:info\"]]", StringComparison.Ordinal), "SAFE's File menu lacks Print Graphics or Project Information");
            Check(html.Contains("if (a === \"xlsxOut\" && program === \"safe\") return etfChooseTables(\"excel\");", StringComparison.Ordinal), "SAFE's Export to Excel is not the program's Choose Tables form");
            Check(html.Contains("tables selected)`);", StringComparison.Ordinal) && html.Contains("if (safe) q(d, \"#exUsed\").closest(\"label\").style.display = \"none\";", StringComparison.Ordinal), "SAFE's Choose Tables form is not SAFE's");
            Check(html.Contains("${program === \"safe\" ? \"SAFE 20.1.0\" : \"ETABS 23.2.0\"}", StringComparison.Ordinal) && html.Contains("if (q(d, \"#pgPrev\"))", StringComparison.Ordinal), "SAFE's Print Graphics is not SAFE's");
        });
    }
}
