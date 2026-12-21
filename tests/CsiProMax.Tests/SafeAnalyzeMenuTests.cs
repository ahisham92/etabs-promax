using System;
using System.Collections.Generic;
using System.IO;
using CsiProMax.Model;

/// <summary>
/// SAFE 20.1's Analyze menu forms in the Engine (pictures field/reference-forms/safe/Analyze, Ehab's PC 2026-12-15):
/// ETABS's option forms on SAFE's tables, Advanced Modeling Options, Reinforcement Options For Cracking Analysis, and
/// Set Load Cases to Run with SAFE's own defaults.
/// </summary>
static class SafeAnalyzeMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe analyze: SAFE models get SAFE's Analyze menu and its option forms as pictured", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("program === \"safe\" ? safeAnalyzeMenu(fm) : [", StringComparison.Ordinal), "SAFE models do not get SAFE's Analyze menu");
            Check(html.Contains("[\"Advanced Modeling Options...\", \"m:safeModeling\"]", StringComparison.Ordinal) && html.Contains("\"2D Plate - UZ, RX, RY Only\"", StringComparison.Ordinal), "SAFE's Analyze menu lacks Advanced Modeling Options");
            Check(html.Contains("if ((program === \"etabs\" || program === \"safe\") && etnOptionForm(f, was)) return;", StringComparison.Ordinal), "SAFE's option forms are not the program's own");
            Check(html.Contains("dialog(\"Reinforcement Options For Cracking Analysis\"", StringComparison.Ordinal) && html.Contains("Quick Tension Rebar Specification", StringComparison.Ordinal), "SAFE's cracking form is not SAFE's");
            Check(html.Contains("\"Run Load Cases in Parallel (Limited to 8)\"", StringComparison.Ordinal), "SAFE's SAPFire form is not SAFE's");
            Check(html.Contains("rigidity: program === \"safe\"", StringComparison.Ordinal), "SAFE's Set Load Cases to Run does not calculate diaphragm centres of rigidity by default");
            var safe = ProgramForms.AnalysisForms("safe");
            Check(safe.Count == 5 && safe[3].Table == "Analysis Options - Automatic Rectangular Mesh Options for Walls" && safe[4].Table == "Analysis Options - Design and Response Recovery Options", "SAFE's analysis forms lack the walls' mesh or design and response recovery");
            foreach (var f in safe) ProgramForms.Fields("safe", f.Table);
        });
    }
}
