using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A definition of SAFE's renamed while something uses it (EdbSave.SafeRenames.cs, 2026-12-23): on Ehab's SAFE 20.1 file and
/// Ahmed's SAFE 22.7 file, with the Engine's own tools, the record's Name alone changes, its GUID and place stay, and what
/// uses it still does. Before it, each was refused as "delete shell property ..." or the like. The files need CPM_SAFE20_OWN (the saves
/// folder) and CPM_SAFE22_FDB (the .FDB).
/// </summary>
static class SafeRenameTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    sealed record Own(string Program, string Path);

    static IEnumerable<Own> Files()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } folder && Path.Combine(folder, "safe20-RC-PN-asis.FDB") is var a && File.Exists(a)) yield return new("safe20", a);
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is { Length: > 0 } b && File.Exists(b)) yield return new("safe227", b);
    }

    /// <summary>The file changed with the Engine's tools and saved into itself; what the save says, the model read back and both files' records.</summary>
    static void Saved(Own own, Action<CsiProMax.Assistant.FieldContext, StructuralModel> change, Action<string, StructuralModel, List<ProgramFileDiff.Difference>, ProgramModel> look)
    {
        var folder = Directory.CreateTempSubdirectory("cpm-safe-rename-").FullName;
        try
        {
            var work = Path.Combine(folder, "rename.FDB");
            File.Copy(own.Path, work);
            File.SetAttributes(work, FileAttributes.Normal);
            var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model);
            var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Safe, folder, engine);
            ctx.Offer(HandModel.Tools.Values.ToList());
            change(ctx, engine.Model);
            var said = engine.SaveIntoOpenedFile() ?? "nothing";
            var cleared = ProgramModel.Open(own.Path);
            AnalysisResults.Clear(cleared);
            AnalysisResults.ModelChanged(cleared);
            var written = ProgramModel.Open(work);
            // The writer's own mark that the model changed (EdbEdits.Changed) is no part of the change.
            look(said, EdbSave.Open(work), [.. ProgramFileDiff.Of(written, cleared).Where(d => d is not { Section: 8, Path: "/12/7" })], written);
            var again = engine.SaveIntoOpenedFile() ?? "";
            Check(!again.StartsWith("Saved", StringComparison.Ordinal), "a second save writes again: " + again);
        }
        finally { Directory.Delete(folder, true); }
    }

    static string J(object o) => System.Text.Json.JsonSerializer.Serialize(o);

    public static IEnumerable<(string, Action)> All()
    {
        foreach (var own in Files())
        {
            var m = EdbSave.Open(own.Path);
            var slab = m.AreaAssigns.Where(a => a.Section is { Length: > 0 } s && m.ShellSections.Find(x => x.Name == s) is { IsWall: false, IsDeck: false }).GroupBy(a => a.Section!).OrderBy(g => g.Key == "COL").ThenByDescending(g => g.Count()).First().Key;
            var column = m.LineAssigns.Where(a => m.FrameSections.Find(f => f.Name == a.Section) is { } f && f.Shape.Equals("Concrete Rectangular", StringComparison.OrdinalIgnoreCase)).GroupBy(a => a.Section!).OrderByDescending(g => g.Count()).First().Key;
            var concrete = m.ShellSections.First(x => x.Name == slab).Material!;
            var pattern = m.LoadPatterns.First(p => !p.Name.StartsWith('~')).Name;
            var combo = m.Combos[0].Name;
            string N(string? v) => v ?? throw new Exception("no size");
            double D(Definition d, string word) => double.Parse(N(d.Get(word)), System.Globalization.CultureInfo.InvariantCulture);

            void Slab(CsiProMax.Assistant.FieldContext c, StructuralModel e, string was, string name, double times = 1) { var s = e.ShellSections.First(x => x.Name == was); c.Call("define_shell_section", J(new { name, was, kind = "slab", thickness = D(s, "SLABTHICKNESS") * times, material = s.Material })); }
            // The kind the file's section has: a beam's section asked for as a column's gets a column's bars, which is a change and not a rename.
            void Frame(CsiProMax.Assistant.FieldContext c, StructuralModel e, string was, string name, double times = 1) { var s = e.FrameSections.First(x => x.Name == was); c.Call("define_frame_section", J(new { name, was, kind = DefineTables.Rebar(e, was)?.GetValueOrDefault("TYPE") == "Beam" ? "beam" : "column", depth = D(s, "D") * times, width = D(s, "B"), material = s.Material })); }
            void Case(CsiProMax.Assistant.FieldContext c, StructuralModel e, string was, string name)
            {
                var l = e.LoadCases.First(x => x.Name == was).Lines;
                string? Word(List<string> t, string w) => CsiProMax.E2k.E2kText.Value(t, w) is { } v ? CsiProMax.E2k.E2kText.Unquote(v) : null;
                c.Call("define_load_case", J(new { name, was, type = "Linear Static", loads = l.Where(t => t.Contains("LOADPAT")).Select(t => new { pattern = Word(t, "LOADPAT"), factor = double.Parse(N(Word(t, "SF")), System.Globalization.CultureInfo.InvariantCulture) }) }));
            }
            void Combo(CsiProMax.Assistant.FieldContext c, StructuralModel e, string was, string name)
            {
                var l = e.Combos.First(x => x.Name == was).Lines;
                c.Call("define_combination", J(new { name, was, type = e.Combos.First(x => x.Name == was).Lines.Where(t => t[0] == "TYPE").Select(t => CsiProMax.E2k.E2kText.Unquote(t[1])).First(),
                    cases = l.Where(t => t[0] is "LOADCASE" or "LOADCOMBO").Select(t => new { @case = CsiProMax.E2k.E2kText.Unquote(t[1]), factor = double.Parse(t[3], System.Globalization.CultureInfo.InvariantCulture) }) }));
            }

            // A tendon section has no "was" in its tool: the Engine's Model Text renames it.
            void Tendon(CsiProMax.Assistant.FieldContext c, StructuralModel e, string was, string name)
            {
                foreach (var r in e.Passthrough) for (var i = 0; i < r.Lines.Count; i++) if (r.Lines[i].Contains("TENDON", StringComparison.Ordinal)) r.Lines[i] = r.Lines[i].Replace($"\"{was}\"", $"\"{name}\"");
            }
            var inCombo = m.Combos.SelectMany(c => c.Lines).Where(l => l[0] == "LOADCASE").Select(l => CsiProMax.E2k.E2kText.Unquote(l[1])).First(n => m.LoadCases.Find(c => c.Name == n) is { } used && AnalysisDefs.CaseType(used) == "Linear Static");
            var tendon = SlabDefs.TendonSectionList(m)[0].Name;

            var single = new List<(string What, string Kind, string From, Action<CsiProMax.Assistant.FieldContext, StructuralModel> Do)>
            {
                ("slab property", "slab or wall property", slab, (c, e) => Slab(c, e, slab, "CPM-New")),
                ("slab property (define_shell_type)", "slab or wall property", slab, (c, e) => { var s = e.ShellSections.First(x => x.Name == slab); c.Call("define_shell_type", J(new { name = "CPM-New", was = slab, kind = "slab", slab_type = s.Get("SLABTYPE") ?? "Slab", modeling = s.Get("MODELINGTYPE") ?? "ShellThin", thickness = D(s, "SLABTHICKNESS"), material = s.Material })); }),
                ("column section", "frame section", column, (c, e) => Frame(c, e, column, "CPM-New")),
                ("column section (define_frame_shape)", "frame section", column, (c, e) => { var s = e.FrameSections.First(x => x.Name == column); c.Call("define_frame_shape", J(new { name = "CPM-New", was = column, shape = s.Shape, material = s.Material, dims = new Dictionary<string, double> { ["D"] = D(s, "D"), ["B"] = D(s, "B") } })); }),
                ("material", "material", concrete, (c, e) => { var x = e.Materials.First(q => q.Name == concrete); c.Call("define_material", J(new { name = "CPM-New", was = concrete, fc = D(x, "FC"), elastic_modulus = D(x, "E") })); }),
                ("load pattern and its case", "load pattern", pattern, (c, e) => { var p = e.LoadPatterns.First(x => x.Name == pattern); c.Call("define_load_pattern", J(new { name = "CPM-New", was = pattern, type = p.Type, self_weight = p.SelfWeight })); }),
                ("load case", "load case", inCombo, (c, e) => Case(c, e, inCombo, "CPM-New")),
                ("combination", "combination", combo, (c, e) => Combo(c, e, combo, "CPM-New")),
                ("tendon section", "tendon section", tendon, (c, e) => Tendon(c, e, tendon, "CPM-New")),
            };
            foreach (var s in PropertyDefs.Springs(m))
                single.Add(($"{s.Kind} spring", $"{s.Kind} spring", s.Name, (c, e) => c.Call("define_spring", J(new { kind = s.Kind, name = "CPM-New", was = s.Name, values = s.Values }))));
            foreach (var (what, kind, from, run) in single)
                yield return ($"{own.Program} rename: a {what} keeps its record and place, only the name differs", () => Saved(own, run, (said, back, differ, _) =>
                {
                    Check(said.StartsWith("Saved", StringComparison.Ordinal) && said.Contains($"rename {kind} {from} to CPM-New", StringComparison.Ordinal), said);
                    Check(said.IndexOf("Not proven", StringComparison.Ordinal) is var at and > 0 && said.IndexOf($"rename {kind}", at, StringComparison.Ordinal) > 0, "not said to be not proven: " + said);
                    var others = differ.Where(d => !(d.Ours == "\"CPM-New\"" && d.Theirs == $"\"{from}\"" && (d.Path.EndsWith("/Name", StringComparison.Ordinal) || d.Path.Contains("AutoDeskModel", StringComparison.Ordinal)))).ToList();
                    Check(differ.Count > 0 && others.Count == 0, $"{others.Count} of {differ.Count} differ otherwise: " + string.Join(" | ", others.Take(12)));
                }));

            // Used as before, by count: the objects on each section, under the names given.
            void Areas(StructuralModel back, string now, string was) => Check(back.AreaAssigns.Where(a => a.Section == now).Select(a => a.Label).SequenceEqual(m.AreaAssigns.Where(a => a.Section == was).Select(a => a.Label)), $"the areas {was} was on are not on {now}");
            void Frames(StructuralModel back, string now, string was) => Check(back.LineAssigns.Where(a => a.Section == now).Select(a => a.Label).SequenceEqual(m.LineAssigns.Where(a => a.Section == was).Select(a => a.Label)), $"the frames {was} was on are not on {now}");
            List<string> Names(ProgramModel file, string list) => [.. file.Section(2).Field(list)!.Items!.Select(x => x.Field("Name")!.Text!)];

            yield return ($"{own.Program} rename: a slab property and a column section renamed with another thickness and depth in one save", () => Saved(own, (c, e) => { Slab(c, e, slab, "CPM-S", 1.25); Frame(c, e, column, "CPM-C", 1.25); }, (said, back, differ, _) =>
            {
                Check(said.StartsWith("Saved", StringComparison.Ordinal) && said.Contains("rename slab or wall property ", StringComparison.Ordinal), said);
                Areas(back, "CPM-S", slab); Frames(back, "CPM-C", column);
                Check(Math.Abs(D(back.ShellSections.First(x => x.Name == "CPM-S"), "SLABTHICKNESS") / D(m.ShellSections.First(x => x.Name == slab), "SLABTHICKNESS") - 1.25) < 1e-9
                    && Math.Abs(D(back.FrameSections.First(x => x.Name == "CPM-C"), "D") / D(m.FrameSections.First(x => x.Name == column), "D") - 1.25) < 1e-9, "the new sizes");
                Check(back.ShellSections.Count == m.ShellSections.Count && back.FrameSections.Count == m.FrameSections.Count && differ.All(d => d.Section == 2 || !d.Path.Contains("GUID", StringComparison.OrdinalIgnoreCase)), "a section more or less");
            }));
            yield return ($"{own.Program} rename: the old name given to a new slab property and column section in the same save", () => Saved(own, (c, e) =>
            {
                Slab(c, e, slab, "CPM-S"); Frame(c, e, column, "CPM-C");
                var (s, f) = (e.ShellSections.First(x => x.Name == "CPM-S"), e.FrameSections.First(x => x.Name == "CPM-C"));
                c.Call("define_shell_section", J(new { name = slab, kind = "slab", thickness = D(s, "SLABTHICKNESS") * 1.5, material = s.Material }));
                c.Call("define_frame_section", J(new { name = column, kind = "column", depth = D(f, "D") * 1.5, width = D(f, "B"), material = f.Material }));
            }, (said, back, _, written) =>
            {
                Check(said.StartsWith("Saved", StringComparison.Ordinal) && said.Contains("rename slab or wall property ", StringComparison.Ordinal), said);
                Areas(back, "CPM-S", slab); Frames(back, "CPM-C", column);
                Check(back.AreaAssigns.All(a => a.Section != slab) && back.LineAssigns.All(a => a.Section != column), "something is on the new one");
                var first = ProgramModel.Open(own.Path);
                foreach (var (list, was, now) in new[] { ("Shells", slab, "CPM-S"), ("FrameSections", column, "CPM-C") })
                    Check(Names(written, list).SequenceEqual([.. Names(first, list).Select(n => n == was ? now : n), was]), $"the places in {list}: {string.Join(", ", Names(written, list))}");
            }));
            var slab2 = m.ShellSections.First(x => x.Name != slab && x is { IsWall: false, IsDeck: false } && x.Get("SLABTHICKNESS") is not null).Name;
            yield return ($"{own.Program} rename: two slab properties swap their names", () => Saved(own, (c, e) => { Slab(c, e, slab, "CPM-T"); Slab(c, e, slab2, slab); Slab(c, e, "CPM-T", slab2); }, (said, back, differ, _) =>
            {
                Check(said.StartsWith("Saved", StringComparison.Ordinal) && said.Contains("rename slab or wall property ", StringComparison.Ordinal), said);
                Areas(back, slab, slab2); Areas(back, slab2, slab);
                Check(differ.Count == 2 && differ.All(d => d.Path.EndsWith("/Name", StringComparison.Ordinal)), string.Join(" | ", differ.Take(8)));
            }));
            yield return ($"{own.Program} rename: one that cannot go with the rest of the save is refused as a rename, not as a delete", () =>
            {
                var said = "";
                try { Saved(own, (c, e) => { Slab(c, e, slab, "CPM-New"); e.Extras ??= new(); (e.Extras.Strips ??= []).Add(new() { Name = "CPM-Strip" }); }, (_, _, _, _) => { }); }
                catch (Exception ex) { said = ex.Message; }
                Check(said.Contains($"rename slab or wall property {slab} to CPM-New", StringComparison.Ordinal) && !said.Contains("delete shell property", StringComparison.Ordinal), "said: " + said);
            });
        }
    }
}
