using System.Text.RegularExpressions;
using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>Materials and load patterns written into SAFE 20.1's own file, as the SAFE every-command test on Ehab's RC-PN
/// (safe20-RC-PN-asis.FDB, branch ehab/safe20-own-saves) asked of them (Ahmed 2026-12-17): a rebar and a tendon material
/// copied from the file's own (its curves are SAFE 20.1's format 5), a rebar size or tendon section deleted, the live load
/// reduction form, a pattern of a type the file has no added pattern of, a pattern's type changed and a concrete's strength
/// changed. Each save reads the whole file back. Needs CPM_SAFE20_OWN = the saves folder (not in the repository).</summary>
static class Safe20LoadsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe20 loads: rebar, tendon and steel materials, deletes, live load reduction, pattern and material changes are SAFE 20.1 steps", () =>
        {
            foreach (var step in new[] { "add rebar CPM-R1", "add tendon CPM-A416", "add steel CPM-S355", "delete tendon section CPM-TD", "delete rebar size CPM17",
                         "live load reduction ASCE7-10", "load pattern CPM-LP5: type Super Dead (was Live)", "load pattern Dead: self weight 0.5", "material 4000Psi: values changed" })
                Check(EdbSave.Safe20Derived(step), $"'{step}' is not a SAFE 20.1 step");
            // SAFE 22.7's own files (s1, s2 of the Model-A project) take the definitions too, read back whole; a concrete's changed
            // strength and a frame section's rebar (which read back short on them) are not taken there.
            foreach (var step in new[] { "add rebar CPM-R1", "add tendon CPM-A416", "add rebar size CPM-25", "add tendon section CPM-TM1", "delete load pattern CPM-DEL", "delete load case CPM-DEL",
                         "delete material CPM-DELM", "live load reduction ASCE7-10", "load pattern CPM-LP5: type Super Dead (was Live)" })
                Check(EdbSave.SafeWrites(step), $"'{step}' is not a SAFE 22.7 step");
            Check(!EdbSave.SafeWrites("material 4000Psi: values changed") && !EdbSave.SafeWrites("section CPM-B1: rebar"), "a step not proven on SAFE 22.7's files was taken for them");
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;

        static List<string> Base(string start) => E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
        static void Saves(string start, List<string> text, params string[] edits)
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-loads-" + Guid.NewGuid().ToString("N")[..8] + ".FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", text)), output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                foreach (var e in edits) Check(r.Edits.Any(x => x.StartsWith(e, StringComparison.Ordinal)), $"no step '{e}': " + string.Join(" | ", r.Edits));
            }
            finally { File.Delete(output); }
        }
        // Each of the file's lines for a material, given another name.
        static List<string> Copy(List<string> text, string from, string to)
        {
            var lines = text.Where(l => l.TrimStart().StartsWith($"MATERIAL  \"{from}\"", StringComparison.Ordinal)).Select(l => l.Replace($"\"{from}\"", $"\"{to}\"")).ToList();
            Check(lines.Count > 0, $"the base has no material {from}");
            var at = text.FindLastIndex(l => l.TrimStart().StartsWith("MATERIAL  ", StringComparison.Ordinal));
            text.InsertRange(at + 1, lines);
            return text;
        }

        yield return ("safe20 loads: a rebar material copied from A615Gr60 is written into SAFE 20.1's RC-PN", () => Saves(start, Copy(Base(start), "A615Gr60", "CPM-R1"), "add rebar CPM-R1"));
        yield return ("safe20 loads: a tendon material copied from A416Gr270 is written into SAFE 20.1's RC-PN", () => Saves(start, Copy(Base(start), "A416Gr270", "CPM-A416"), "add tendon CPM-A416"));
        yield return ("safe20 loads: an Other pattern is written though SAFE 20.1's ~LLRF pattern has no case of its own", () =>
        {
            var text = Base(start);
            var at = text.FindLastIndex(l => l.TrimStart().StartsWith("LOADPATTERN  ", StringComparison.Ordinal));
            text.Insert(at + 1, "  LOADPATTERN \"CPM-OTH\"  TYPE  \"Other\"  SELFWEIGHT  0");
            Saves(start, text, "add load pattern CPM-OTH (Other)");
        });
        yield return ("safe20 loads: a pattern's type and self weight changed are written into SAFE 20.1's RC-PN", () =>
        {
            var text = Base(start);
            var at = text.FindIndex(l => Regex.IsMatch(l, "^\\s*LOADPATTERN\\s+\"Live\"\\s+TYPE\\s+\"Live\""));
            Check(at >= 0, "the base has no Live pattern");
            text[at] = Regex.Replace(text[at], "TYPE\\s+\"Live\"", "TYPE  \"Super Dead\"");
            var dead = text.FindIndex(l => Regex.IsMatch(l, "^\\s*LOADPATTERN\\s+\"Dead\""));
            text[dead] = Regex.Replace(text[dead], "SELFWEIGHT\\s+\\S+", "SELFWEIGHT  0.5");
            Saves(start, text, "load pattern Live: type Super Dead (was Live)", "load pattern Dead: self weight 0.5");
        });
        yield return ("safe20 loads: 4000Psi given another strength is written into SAFE 20.1's RC-PN", () =>
        {
            var text = Base(start);
            var at = text.FindIndex(l => Regex.IsMatch(l, "^\\s*MATERIAL\\s+\"4000Psi\"\\s+FC\\s"));
            Check(at >= 0, "the base has no FC line for 4000Psi");
            text[at] = Regex.Replace(text[at], "FC\\s+\\S+", "FC  5000");
            Saves(start, text, "material 4000Psi: values changed");
        });
    }
}
