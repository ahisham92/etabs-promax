using System.Globalization;
using System.IO.Compression;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The forces summed along a cut - piers, spandrels, stories and design strips - made from a run's own files and held against the tables ETABS 23.2 itself
/// gave (Ahmed 2026-12-31: every result in seconds). Scratch models of our own: a small building whose walls have a panel between them, its floors and a mat of an
/// uneven mesh (RS3, 2027-01-01), and a floor with strips (strips, 2026-12-31). The texts of where they were saved are blanked.
/// </summary>
static class SolvedCutsTests
{
    private static readonly string[] Who = ["Story", "Pier", "Spandrel", "StripObject", "Station", "Location", "OutputCase", "StepType", "StepNumber"];

    private static string Compare(string sample, string name, string force, string length, double near, double share)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-cuts-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples", sample), folder);
            var file = Path.Combine(folder, name + ".EDB");
            var model = new OfflineEtabs(EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(file))));
            model.ShowIn(new() { Force = force, Length = length });
            var results = Directory.CreateDirectory(Path.Combine(folder, "results")).FullName;
            var solved = SolvedResults.Early(file, results, model.Model.LoadCases.Select(c => c.Name).ToList(), model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf), force, length, out var why)
                ?? throw new Exception(why);
            var made = EarlyResults.Cuts(solved, model, CsiProgram.Etabs, []).Concat(EarlyResults.Tables(model, CsiProgram.Etabs, file, []).Where(t => t.Name == "Base Reactions")).ToDictionary(t => t.Name, t => t.Data);
            var said = new List<string>();
            var wrong = new List<string>();
            foreach (var part in File.ReadAllText(Path.Combine(folder, name + " tables.txt")).Split("# ", StringSplitOptions.RemoveEmptyEntries))
            {
                var lines = part.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                var fields = lines[1].Split('\t');
                if (!made.TryGetValue(lines[0], out var own)) { wrong.Add(lines[0] + " was not made"); continue; }
                var keys = Who.Where(fields.Contains).ToArray();
                string Key(IReadOnlyList<string> of, string[] row) => string.Join("|", keys.Select(k => row[of.ToList().IndexOf(k)]));
                var rows = own.Rows.ToDictionary(r => Key(own.Fields, r));
                var values = fields.Where(f => !Who.Contains(f) && f != "CaseType").ToArray();
                static double Number(string s) => s.Length == 0 ? 0 : double.Parse(s, CultureInfo.InvariantCulture);
                var compared = 0;
                foreach (var row in lines[2..].Select(l => l.Split('\t')))
                {
                    if (!rows.TryGetValue(Key(fields, row), out var mine)) { wrong.Add($"{lines[0]} {Key(fields, row)}: no row"); continue; }
                    var most = values.Where(v => v is "P" or "VX" or "VY" or "V2" or "V3" or "T" or "MX" or "MY" or "M2" or "M3").Select(v => Math.Abs(Number(row[Array.IndexOf(fields, v)]))).DefaultIfEmpty(0).Max();
                    foreach (var v in values)
                    {
                        double theirs = Number(row[Array.IndexOf(fields, v)]), ours = Number(mine[own.Fields.ToList().IndexOf(v)]);
                        compared++;
                        if (Math.Abs(theirs - ours) > near + share * most) wrong.Add($"{lines[0]} {Key(fields, row)} {v}: {theirs} made {ours}");
                    }
                }
                said.Add($"{lines[0]} {compared}");
            }
            if (wrong.Count > 0) throw new Exception($"{wrong.Count} differ: {string.Join("; ", wrong.Take(5))}");
            return string.Join(", ", said);
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    private static void Same(string expected, string got) { if (expected != got) throw new Exception($"compared {got}, not {expected}"); }

    // The run is SAP2000 26.3's of 2027-01-01 (RS6): blocks of even and uneven solids, a soft stack that sways, and plane areas. Its planes of three joints, which
    // SAP2000 gives no stresses of, are named and have no rows; the others have theirs.
    private static void Solids()
    {
        var folder = Directory.CreateTempSubdirectory("cpm-solids").FullName;
        try
        {
            System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-solids.zip"), folder);
            var file = Path.Combine(folder, "RS6.sdb");
            var model = new OfflineEtabs(SdbModel.Read(ProgramFile.Read(File.ReadAllBytes(file))));
            model.ShowIn(new() { Force = "kN", Length = "m" });
            var cases = model.Model.LoadCases.Select(c => c.Name).ToList();
            var solved = SolvedResults.Early(file, folder, cases, model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf), "kN", "m", out var why) ?? throw new Exception(why);
            var three = solved.Members.Planes.Where(p => p.Joints.Length == 3).Select(p => p.Name).ToList();
            if (three.Count == 0 || !three.TrueForAll(EarlyPlanes.Without(solved, CsiProgram.Sap2000).Contains)) throw new Exception("the planes of three joints are not named");
            var made = new MadeTables();
            var given = EarlyResults.Cuts(solved, model, CsiProgram.Sap2000, []);
            if (given.First(t => t.Name == EarlyPlanes.Stresses).Data.Rows.Any(r => three.Contains(r[1]))) throw new Exception("a plane of three joints has rows");
            made.Add(given, "");
            var own = new JsonObject();
            foreach (var table in Directory.GetFiles(folder, "Element *.txt"))
            {
                var rows = File.ReadAllLines(table).Select(l => l.Split('\t')).ToList();
                var name = Path.GetFileNameWithoutExtension(table);
                var data = MadeTables.Json(name, new(rows[0], rows.Skip(1).ToList()), "")!;
                data.Remove("said");
                own[name] = data;
            }
            Same("7,680 of 7,680; 12,800 of 12,800; 3,840 of 3,840; 12,800 of 12,800", string.Join("; ", made.Against(own, CsiProgram.Sap2000).Order(StringComparer.Ordinal).Select(l => l[(l.IndexOf(':') + 2)..l.IndexOf(" values")])));
        }
        finally { Directory.Delete(folder, true); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        // dampers in every story, and in the second a concrete with 0.03 of its own (our own models RX3 and RX4, ETABS 23.2); five spectra, three of two directions
        yield return ("results from the run's files: a spectrum's base reactions with damping links, and with a material's damping too, are ETABS's own (RX3, RX4, 2027-01-01)", () =>
        {
            foreach (var n in new[] { 3, 4 }) Same("Base Reactions 45", Compare($"solved-etabs-damped-{n}.zip", $"RX{n}", "kN", "m", 6e-5, 1e-6));
        });

        yield return ("results from the run's files: piers, spandrel walls, stories and strips on a mat are ETABS's own, in load cases, modes, spectra and combinations (RS3, 2027-01-01)", () =>
            Same("Pier Forces 1584, Spandrel Forces 396, Story Forces 396, Strip Forces 3872", Compare("solved-walls.zip", "RS3", "kN", "m", 1.6e-4, 1e-7)));
        yield return ("results from the run's files: design strips of a floor are ETABS's own, in load cases and a mode (strips, 2026-12-31)", () =>
            Same("Strip Forces 6528", Compare("solved-strips.zip", "strips", "N", "mm", 0.0052, 1e-6)));
        yield return ("results from the run's files: uneven solids' stresses, strains and joint forces and plane areas' stresses are SAP2000's own (RS6, 2027-01-01)", Solids);
    }
}
