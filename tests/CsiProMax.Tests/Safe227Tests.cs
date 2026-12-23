using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// SAFE 22.7's own file (format 23.01) written with ETABS's steps (Ahmed 2026-12-23): its frames, areas and groups are turned
/// into ETABS 23.2's records as they are read and turned back as they are written, so a file nothing changed comes back byte
/// for byte, and what SAFE 22.7 has no place for is refused. The tests on a file need CPM_SAFE22_FDB = a SAFE 22.7 .FDB
/// (Ahmed's, pc-captures/safe-samples/fdb-v23.01).
/// </summary>
static class Safe227Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>A model of the file with a change made, saved and opened again.</summary>
    static StructuralModel Saved(string path, Action<StructuralModel> change, string notProven)
    {
        var output = Path.Combine(Path.GetTempPath(), $"cpm-safe227-{Guid.NewGuid():N}.FDB");
        try
        {
            var model = EdbSave.Open(path);
            change(model);
            var r = EdbSave.Save(path, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            Check(r.Unproven?.Any(u => u.Contains(notProven, StringComparison.OrdinalIgnoreCase)) == true, $"not said to be not proven: {string.Join(" | ", r.Unproven ?? [])}");
            return EdbSave.Open(output);
        }
        finally { File.Delete(output); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe227: a group is turned into ETABS 23.2's record and back, and what SAFE 22.7 has no place for is refused", () =>
        {
            static Value Text(string t) => new() { Kind = Kind.Text, Name = "Name", Bytes = System.Text.Encoding.ASCII.GetBytes(t) };
            var section = new Value { Kind = Kind.Record, Items = [new Value { Kind = Kind.List, Items = [new Value { Kind = Kind.Record, Class = "Group", Format = 6, Items = [Text("CPM-G1")] }] }] };
            var up = Safe227Records.Up(7, section).Items![0].Items![0];
            Check(up.Format == 7 && up.Items!.Count == 5, "ETABS's group has four bytes more");
            var turned = Safe227Records.Up(7, section);
            Check(Safe227Records.Down(7, turned).Items![0].Items![0] is { Format: 6, Items.Count: 1 }, "it is turned back");
            turned.Items![0].Items![0].Items![4].Number = 1;
            var refused = false;
            try { Safe227Records.Down(7, turned); } catch (InvalidDataException) { refused = true; }
            Check(refused, "a value in a place SAFE 22.7 has not got is dropped");
            Check(Safe227Records.Is("SAFE", 2301) && !Safe227Records.Is("ETABS", 2301) && !Safe227Records.Is("SAFE", 1916), "only SAFE 22.7's file is turned");
        });

        yield return ("safe227: the joint a nonlinear case watches follows a renamed story", () =>
        {
            var m = new StructuralModel();
            m.LoadCases.Add(new LoadCase { Name = "Case-1", Lines = [["LOADCONTROL", "\"Full\"", "MONITOREDDISPL", "\"Joint\"", "DOF", "\"U1\"", "JOINT", "\"197\"", "\"Story1\""]] });
            StorySpans.Keep(m, ["Base", "Story1"], ["Base", "TOP"], new Dictionary<string, string> { ["Story1"] = "TOP" });
            Check(m.LoadCases[0].Lines[0][8] == "\"TOP\"" && m.LoadCases[0].Lines[0][7] == "\"197\"", string.Join(" ", m.LoadCases[0].Lines[0]));
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is not { Length: > 0 } path || !File.Exists(path)) yield break;

        yield return ("safe227: a floor taken away takes its own corner's punching overwrite with it, and a shared corner keeps its own", () =>
        {
            var m = EdbSave.Open(path);
            var with = SlabDefs.PunchingList(m).Select(p => p.Point).ToHashSet();
            bool Own(string n) => m.Areas.Count(x => x.PointNames.Contains(n)) == 1 && !m.Lines.Any(l => l.PointI == n || l.PointJ == n);
            var floor = m.AreaAssigns.Find(s => m.Areas.Find(x => x.Label == s.Label) is { } a && a.PointNames.Any(n => with.Contains(n) && Own(n)));
            if (floor is null) return; // Ahmed's file 1 has no such floor; file 2 has (F32)
            var gone = m.Areas.First(x => x.Label == floor.Label).PointNames.Where(n => with.Contains(n) && Own(n)).ToHashSet();
            var back = Saved(path, x => ModelOps.Remove(x, new ModelOps.Obj(false, floor.Label, floor.Story)), "");
            var left = SlabDefs.PunchingList(back).Select(p => p.Point).ToHashSet();
            Check(left.SetEquals(with.Except(gone)), $"overwrites gone: {string.Join(", ", with.Except(left))}, expected {string.Join(", ", gone)}");
        });

        yield return ("safe227: a file nothing changed comes back byte for byte", () =>
        {
            var m = ProgramModel.Open(path);
            for (var i = 1; i <= m.SectionCount; i++) m.Section(i);
            Check(m.Data(out _).AsSpan().SequenceEqual(m.File.Data), "the data is not the same");
        });

        yield return ("safe227: an SRSS combination, a concrete circle and a slab rebar are written and read back", () =>
        {
            var start = EdbSave.Open(path);
            var srss = Saved(path, m => m.Combos.Add(new LoadCombo { Name = "CPM-Q1", Lines = [["TYPE", "\"SRSS\""], ["LOADCASE", CsiProMax.E2k.E2kText.Quote(m.LoadCases.First(c => !c.Name.StartsWith('~')).Name), "SF", "1"]] }), "SRSS combination CPM-Q1");
            Check(srss.Combos.Find(c => c.Name == "CPM-Q1")?.Lines.Any(l => l.Contains("\"SRSS\"")) == true, "the combination reads otherwise");

            var concrete = start.Materials.First(m => m.IsConcrete).Name;
            var circle = Saved(path, m => m.FrameSections.Add(new FrameSection { Name = "CPM-CIR",
                Lines = [["MATERIAL", CsiProMax.E2k.E2kText.Quote(concrete), "SHAPE", "\"Concrete Circle\"", "D", "1"]] }), "circle CPM-CIR");
            Check(circle.FrameSections.Find(f => f.Name == "CPM-CIR")?.Shape == "Concrete Circle", "the circle reads otherwise");

            var rebar = start.Materials.First(m => m.Type == "Rebar").Name;
            var story = start.Stories[^1].Name;
            var bars = Saved(path, m => SlabDefs.SetSlabRebar(m, new SlabDefs.SlabRebar("CPM-SR", story, [1, 1], [5, 1], 0.6, 0.6, -0.05, "A", "20", rebar, 4, 0)), "CPM-SR");
            Check(SlabDefs.SlabRebars(bars).Single(b => b.Name == "CPM-SR") is { TotalBars: 4, WidthLeft: 0.6 }, "the slab rebar reads otherwise");
        });
    }
}
