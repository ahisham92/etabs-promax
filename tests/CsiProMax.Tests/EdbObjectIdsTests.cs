using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using Kind = CsiProMax.ProgramFiles.EdbObjectIds.Kind;

/// <summary>An object's unique name and GUID in the file, as its Information form shows them, a name typed over and a joint
/// made special (Ahmed 2026-12-26, "still for version 127 the forms are still not the same").</summary>
static class EdbObjectIdsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly string? Base = new[] { "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB", "/tmp/models/etabs-small-00-base.EDB" }.FirstOrDefault(File.Exists);

    static Dictionary<EdbObjectIds.Key, EdbObjectIds.Id> Ids(string file) => EdbObjectIds.Read(ProgramFile.Read(file));

    static void Saved(Action<StructuralModel> change, Action<EdbSave.Result, StructuralModel, string> then)
    {
        var dir = Directory.CreateTempSubdirectory("cpm-ids").FullName;
        try
        {
            var m = EdbSave.Open(Base!);
            change(m);
            var next = Path.Combine(dir, "next.EDB");
            then(EdbSave.Save(Base!, m, next), m, next);
        }
        finally { Directory.Delete(dir, true); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("object ids: a typed name, then the file's, then the next free number; none while an object of the file is missing", () =>
        {
            var m = new StructuralModel();
            m.LineAssigns.AddRange([new() { Label = "B1", Story = "S1" }, new() { Label = "B2", Story = "S1", UniqueName = "Edge" }, new() { Label = "B3", Story = "S1" }, new() { Label = "B4", Story = "S1" }]);
            var file = new Dictionary<EdbObjectIds.Key, EdbObjectIds.Id> { [new(Kind.Frame, "B1", "S1")] = new("7", "g1"), [new(Kind.Frame, "B2", "S1")] = new("12", "g2") };
            string Names() => string.Join(" ", EdbObjectIds.Of(m, file).Where(x => x.Key.Kind == Kind.Frame).OrderBy(x => x.Key.Label).Select(x => $"{x.Value.Name}/{x.Value.Guid}"));
            Check(Names() == "7/g1 Edge/g2 13/ 14/", Names());
            file[new(Kind.Frame, "B9", "S1")] = new("20", "g9");
            Check(Names() == "7/g1 Edge/g2 / /", "with B9 gone: " + Names());
        });
        if (Base is null) yield break;
        yield return ("object ids: every object of ETABS's own small model has a unique name of its kind and a GUID", () =>
        {
            var ids = Ids(Base);
            foreach (var kind in ids.GroupBy(x => x.Key.Kind))
                Check(kind.All(x => x.Value.Name.Length > 0 && Guid.TryParse(x.Value.Guid, out _)) && kind.Select(x => x.Value.Name).Distinct().Count() == kind.Count(), $"{kind.Key}");
            Check(ids[new(Kind.Shell, "F1", "Story2")].Guid == "63791688-4d81-4d89-9e22-24c53716cbf0", "F1's GUID");
        });
        yield return ("edb save: unique names typed over, two of them swapped, and a joint made special are in the file and nothing else changes", () =>
        {
            var had = Ids(Base);
            var (f, s) = (had.Keys.Where(k => k.Kind == Kind.Frame).Take(2).ToList(), had.Keys.First(k => k.Kind == Kind.Shell));
            var j = had.First(x => x.Key.Kind == Kind.Joint && !x.Value.Special && x.Key.Story == "Base").Key;
            Saved(m =>
            {
                LineAssign Frame(EdbObjectIds.Key k) => m.LineAssigns.First(a => a.Label == k.Label && a.Story == k.Story);
                (Frame(f[0]).UniqueName, Frame(f[1]).UniqueName) = (had[f[1]].Name, had[f[0]].Name);
                m.AreaAssigns.First(a => a.Label == s.Label && a.Story == s.Story).UniqueName = "Slab one";
                var joint = m.PointAssigns.First(a => a.Point == j.Label && a.Story == j.Story);
                (joint.UniqueName, joint.Special) = ("Corner", true);
                PropertyDefs.Put(joint.Extra, "USERJOINT", "\"Yes\"");
            }, (r, m, next) =>
            {
                Check(r.Written, string.Join(" | ", r.Refused));
                var now = Ids(next);
                Check(now[f[0]].Name == had[f[1]].Name && now[f[1]].Name == had[f[0]].Name && now[s].Name == "Slab one" && now[j].Name == "Corner" && now[j].Special, "the names in the file");
                Check(now.Count == had.Count && now.All(x => x.Value.Guid == had[x.Key].Guid) && now.Where(x => x.Key != f[0] && x.Key != f[1] && x.Key != s && x.Key != j).All(x => x.Value == had[x.Key]), "another object changed");
                Check(EdbSave.Differences(EdbSave.Open(next), m).Where(d => !d.Contains("File saved as")).ToList() is { Count: 0 }, "reads back otherwise");
            });
        });
        yield return ("edb save: a unique name another object has is refused, and nothing is written", () =>
        {
            var had = Ids(Base);
            var f = had.Keys.Where(k => k.Kind == Kind.Frame).Take(2).ToList();
            Saved(m => m.LineAssigns.First(a => a.Label == f[0].Label && a.Story == f[0].Story).UniqueName = had[f[1]].Name, (r, _, _) => Check(!r.Written && r.Refused.Any(x => x.Contains("unique name")), string.Join(" | ", r.Refused)));
        });
    }
}
