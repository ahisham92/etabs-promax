using CsiProMax.ProgramFiles;

/// <summary>
/// SAFE 20.1's own .FDB (file format 19.16) read and written back byte for byte, and the Engine's proven SAFE edits
/// written into it (Ehab 2026-12-06, taking over SAFE from docs/SAFE-HANDOFF.md: "SAFE 20.1 .FDB is read in part").
/// The 14 files the layouts were learnt from are SAFE 20.1's saves of the field test's scratch model and of the repo's
/// safe-PT-SL and safe-RC-PN samples, from the colleague's PC; CSI program files are not put in the repo, so that part
/// runs only when CPM_SAFE20_FDB names a folder of them.
/// </summary>
static class Safe20FdbTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.1 .FDB: SAFE's own layouts for file format 19.16 are SAFE's only, and ETABS's are as they were", () =>
        {
            var safe = RecordLayouts.Shipped("SAFE");
            var etabs = RecordLayouts.Shipped("ETABS");
            foreach (var (cls, format) in new[] { ("S_TendonObject", 3), ("S_TendonDrawingPoint", 1), ("ConcretePreferences", 12), ("ConcreteSlabPreferences", 12), ("AreaHingeProperty", 2) })
            {
                Check(safe.Of(cls, format, 1916) is not null, $"SAFE has no layout for {cls}@{format}");
                // ETABS 23.2 saves a tendon's drawing points in the same record (W01/W02 of request W, 2026-12-06): ETABS has
                // its own line for it, field for field SAFE's.
                if (cls == "S_TendonDrawingPoint") { Check(etabs.Of(cls, format, 1916)?.Count == safe.Of(cls, format, 1916)!.Count, $"{cls}@{format} is not SAFE's in ETABS"); continue; }
                // ETABS 20.1 writes this one too, in a line of its own learnt from its own files (2026-12-30).
                if (cls == "ConcreteSlabPreferences") { Check(!ReferenceEquals(etabs.Of(cls, format, 1916), safe.Of(cls, format, 1916)), $"{cls}@{format}, SAFE's own, reached ETABS"); continue; }
                Check(etabs.Of(cls, format, 1916) is null, $"{cls}@{format}, SAFE's own, reached ETABS");
            }
            // A line for format 19.16 only wins there; any other version reads as before.
            Check(safe.OfSection(1, 1916)!.Count == etabs.OfSection(1, 2001)!.Count && safe.OfSection(3, 1916)!.Count == 8, "SAFE 20.1's sections 1 and 3");
            Check(safe.Of("Shell", 28, 1916)!.Count == 171 && !ReferenceEquals(etabs.Of("Shell", 28, 1916), safe.Of("Shell", 28, 1916)),
                "SAFE 20.1's areas hold their legs' record where ETABS 20.01 on holds an int");
            Check(safe.Of("S_FrameAutoMesh", 1, 1916)!.Count == etabs.Of("S_FrameAutoMesh", 1, 1904)!.Count, "SAFE 20.1's frame mesh is ETABS 19.04's");
        });

        yield return ("SAFE 20.1 .FDB: only the steps SAFE 20.1 itself opened are written into its own file", () =>
        {
            Check(EdbSave.Safe20Writes("add load pattern SDL (Super Dead)") && EdbSave.Safe20Writes("add linear add combination U1") && EdbSave.Safe20Writes("add linear static case C1")
                && EdbSave.Safe20Writes("joint 12 at Story1: pinned") && EdbSave.Safe20Writes("joint 12 at Story1: force in LL"), "a step SAFE 20.1 opened is refused");
            Check(EdbSave.Safe20Writes("add point spring PS1") && EdbSave.Safe20Writes("add area spring AS1"), "springs, as SAFE 20.1 saves them, are refused");
            // Envelope, absolute add and SRSS: SAFE 20.1's own saves of one of each differ from its linear add in the type only
            // (RespCombo.Add 0 to 3 on Ehab's PC, 2026-12-14), and the writer now writes that record.
            Check(EdbSave.Safe20Writes("add envelope combination E1") && EdbSave.Safe20Writes("add absolute add combination A1") && EdbSave.Safe20Writes("add SRSS combination Q1"), "the combination types SAFE 20.1 saved are refused");
            Check(EdbSave.Safe20Writes("add modal eigen case CPM-MOD (12 to 1 modes)"), "a Modal - Eigen case, as SAFE 20.1 saved its own, is refused");
            Check(!EdbSave.Safe20Writes("new brace D1 at Story1: COL")
                && !EdbSave.Safe20Writes("frame B1 at Story1: UNIFF X in LL"), "a step SAFE 20.1 closed on, or never saw, is let through");
            // The object edits matched to SAFE 20.1's own one-change saves (Ehab 2026-12-06).
            foreach (var step in new[] { "add concrete CPM-C40", "add frame section CPM-B1 23.6 x 11.8", "section CPM-B1: rebar", "add slab property S1 11.8",
                "add group G1 (1 joints, 0 frames, 1 areas)", "delete frame B1 at Story1", "delete area F18 at Story1", "new beam B1 at Story1: W14X500",
                "new beam B1 at Story1: W14X500 (with its new joints)", "new area F18 at Story1: floor SLAB (with its new corner joints)",
                "frame B1 at Story1: TRAPF GRAV in LP", "frame B1 at Story1: 0.01 in LP", "area F18 at Story1: property SLAB", "frame B1 at Story1: section W14X455",
                // and those of safe20-edits3: a column, a wall and its property, a slab opening, a drop property, local and point loads.
                "new column C17 at Story1: COL", "add wall property CPM-W8 8", "new area W1 at Story1: wall CPM-W8 (with its new corner joints)",
                "new area A1 at Story1: opening", "add drop slab property CPM-D12 12", "frame B1 at Story1: TRAPF 2 in Live", "frame B1 at Story1: point load 2.5 at 0.5 in LP",
                // and safe20-edits4: springs assigned, modifiers, a release, a temperature load, a deleted combination, a thickness.
                "area F12 at Story1: area spring CPM-AS1", "joint 6 at Story1: point spring CPM-PS1", "area F12 at Story1: modifiers 1 1 1 0.25 0.25 0.25 1 1 1 1",
                "frame B1 at Story1: modifiers 1 1 1 0.35 0.35 0.35 1 1", "frame B1 at Story1: release M3J", "area F12 at Story1: temperature 20 in Live",
                "delete combination CPM-C2", "slab property SLAB thickness 9",
                // and safe20-edits5: a point moved, a pattern in use deleted with its loads, footing and mat properties.
                "move point 113 to 464.64 866.64 as 114, beam B1 relabelled B2", "remove the loads in pattern CPM-LP", "delete load pattern CPM-LP",
                "delete load case CPM-LP", "add footing slab property CPM-F24 24", "add mat slab property CPM-M30 30", "new frame B2 at Story1: modifiers 1 1 1 0.35 0.35 0.35 1 1",
                // and safe20-edits6: a one-segment design strip.
                "add strip CPM-S1 on Story1",
                // and safe20-edits4/12 rerun: a column's top moved in plan, which SAFE makes a brace.
                "move column C8 top at Story1 to 870 870 as point 114, now brace D1" })
                Check(EdbSave.Safe20Writes(step), $"{step} is refused on SAFE 20.1");
            // A label a deleted bay freed taken again by a beam moved down (move_objects dz, Ahmed 2026-12-17).
            Check(EdbSave.Safe20Derived("labels B1 taken again after their deletes") && EdbSave.Safe20Derived("new objects take the labels B1 their deleted bays freed"),
                "a freed label taken again is refused on SAFE 20.1");
            // A beam's end moved to a new plan point under its own label (align_joints, reshape_object, Ahmed 2026-12-17).
            Check(EdbSave.Safe20Derived("move point 102 to 346 0.5 as 103, beam B1 keeps its label"), "a beam end moved under its label is refused on SAFE 20.1");
            // SAFE 23's list is as PR 619 left it.
            Check(EdbSave.SafeWrites("add point spring PS1") && EdbSave.SafeWrites("add area spring AS1"), "SAFE 23's proven steps changed");
        });

        yield return ("SAFE 20.1 .FDB: a rectangle's torsion constant is SAFE 20.1's own series formula", () =>
        {
            // COL 12 x 36 and CPM-B1 23.6 x 11.8 as SAFE 20.1 saved them (Ehab 2026-12-06).
            Check(Math.Abs(EdbEdits.Safe20RectangleTorsion(12, 36) - 16385.920000000002) < 1e-9, "COL's J");
            Check(Math.Abs(EdbEdits.Safe20RectangleTorsion(23.6, 11.8) - 8874.95715241667) < 1e-9, "CPM-B1's J");
        });

        yield return ("SAFE 20.1 .FDB: each of SAFE 20.1's one-change saves is written by the Engine into the save before, and all at once", () =>
        {
            // The 20 one-change saves (00 as it is, 01 a point added, ... 19 a beam between two existing points) are on
            // Ehab's PC; set CPM_SAFE20_EDITS to their folder to run this.
            // CPM_SAFE20_EDITS may name several such folders, separated by ';' (safe20-edits and safe20-edits3).
            foreach (var folder in (Environment.GetEnvironmentVariable("CPM_SAFE20_EDITS") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
            if (!Directory.Exists(folder)) continue;
            var dirs = Directory.GetDirectories(folder).OrderBy(d => d, StringComparer.Ordinal).ToList();
            string F(string d) => Directory.GetFiles(d, "*.FDB").First();
            var pairs = dirs.Skip(1).Select((d, i) => (dirs[i], d)).Concat(dirs.Skip(1).Select(d => (dirs[0], d)));
            foreach (var (a, b) in pairs)
            {
                var target = EdbSave.Open(F(b));
                var source = EdbSave.Open(F(a));
                target.Passthrough.RemoveAll(x => x.Heading == "LOG");
                target.Passthrough.AddRange(source.Passthrough.Where(x => x.Heading == "LOG"));
                var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-" + Guid.NewGuid().ToString("N") + ".FDB");
                try
                {
                    var r = EdbSave.Save(F(a), target, output);
                    Check(r.Refused.Count == 0, $"{Path.GetFileName(a)} -> {Path.GetFileName(b)}: {string.Join(" | ", r.Refused)}");
                }
                finally { if (File.Exists(output)) File.Delete(output); }
            }
            }
        });

        yield return ("SAFE 20.1 .FDB: an analysed model's results are cleared as SAFE 20.1 clears them on unlock", () =>
        {
            // safe20-edits3's 13 (analysed) and 14 (unlocked by SAFE 20.1): set CPM_SAFE20_ANALYSED to that folder.
            var folder = Environment.GetEnvironmentVariable("CPM_SAFE20_ANALYSED");
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            string F(string prefix) => Directory.GetFiles(Directory.GetDirectories(folder).First(d => Path.GetFileName(d).StartsWith(prefix, StringComparison.Ordinal)), "*.FDB").First();
            var analysed = ProgramModel.Open(F("13 "));
            Check(AnalysisResults.Has(analysed), "the analysed save has no results");
            var done = AnalysisResults.Clear(analysed);
            Check(!AnalysisResults.Has(analysed) && !done.Any(d => d.Contains("~LLRF")), "results not cleared: " + string.Join("; ", done));
            var unlocked = ProgramModel.Open(F("14 "));
            var left = ProgramFileDiff.Of(analysed, unlocked, new HashSet<int> { 3, 9, 10, 11 }).Where(x => x.Section == 6
                // SAFE 20.1 dropped the run's ~LLRF pair here, set the cases' fields 61 to 63 and cleared the combinations'
                // 55 to 57; its 59 later saves of another analysed file keep all of them, and are followed (Safe20Clear, 2026-12-23).
                && !System.Text.RegularExpressions.Regex.IsMatch(x.Path, @"^/\d+$|/LoadCase@13/6[123]$|/Combo@8/5[567]$")).ToList();
            Check(left.Count == 0, "section 6 differs from SAFE's unlock: " + string.Join("; ", left.Take(5).Select(x => $"{x.Path} {x.Ours} | {x.Theirs}")));
        });

        yield return ("SAFE 20.1 .FDB: a new concrete's mass is SAFE 20.1's: g to 7 digits, the mass cut to 10", () =>
        {
            // CPM-C40 of safe20-edits/12: 0.08680555556 / 386.0886 kept as 2.248332521E-4.
            var m = typeof(EdbEdits).GetMethod("Significant", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            double Sig(double v, int d, bool t) => (double)m.Invoke(null, [v, d, t])!;
            Check(Sig(0.08680555556 / Sig(0.0869212962962963 / 0.00022513303533703194, 7, false), 10, true) == 0.0002248332521, "CPM-C40's mass");
        });

        yield return ("SAFE 20.1 .FDB: the version opened is SAFE's own, whichever of the header's two texts names it", () =>
        {
            Check(CsiProMax.Assistant.Etabs.ProgramModelOpen.SafeVersion("19.16", "20.1.0") == "20.1.0", "SAFE 20.1 read as " + CsiProMax.Assistant.Etabs.ProgramModelOpen.SafeVersion("19.16", "20.1.0"));
            Check(CsiProMax.Assistant.Etabs.ProgramModelOpen.SafeVersion("23.01", "22.7.0") == "23.01", "SAFE 23.01 read as another version");
        });

        var folder = Environment.GetEnvironmentVariable("CPM_SAFE20_FDB");
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) yield break;
        var files = Directory.GetFiles(folder, "*.FDB").Concat(Directory.GetFiles(folder, "*.fdb")).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f).ToList();

        foreach (var path in files)
            yield return ($"SAFE 20.1 .FDB {Path.GetFileName(path)}: every section read and written back byte for byte, and its model read", () =>
            {
                var file = ProgramFile.Read(path);
                var failed = RecordCoverage.Check(file, RecordLayouts.Shipped(file.Program)).Where(r => !r.Same).ToList();
                Check(failed.Count == 0, string.Join("; ", failed.Select(r => $"section {r.Section}: {r.Stopped ?? "not the same"}")));
                EdbModel.Read(file);
                // The Engine opens it itself as SAFE 20.1, not refused as older than 20.
                var opened = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(path);
                Check(opened is not null && opened.Model.ProgramVersion == "20.1.0", "the Engine did not open it itself as SAFE 20.1");
            });

        // The steps SAFE files take (EdbSave.SafeWrites), each written into a SAFE 20.1 file that holds what it needs
        // and read back whole: the changed file goes through the same check as the program's own.
        yield return ("SAFE 20.1 .FDB: the steps SAFE 20.1 opened (pattern, combination, static case, springs, restraint) are written and read back, combination and springs as SAFE 20.1 writes them", () =>
        {
            // The largest file: a real model, with joints and load patterns (the RC flat slab).
            var path = files.OrderByDescending(f => new FileInfo(f).Length).First();
            var model = ProgramModel.Open(path);
            var edits = new EdbEdits(model);
            edits.AddLoadPattern("CPM SDL", 2);
            edits.AddCombination("CPM U1", [(EdbModel.Read(model.File).LoadPatterns[0].Name, 1.4)]);
            edits.AddLinearStaticCase("CPM SDLC", [("CPM SDL", 1)]);
            edits.SetRestraint("1", true);
            edits.AddPointSpring("CPM PS1", "first", [1, 1, 1000, 0, 0, 0]);
            edits.AddAreaSpring("CPM AS1", 0, 0, 100);
            var bytes = model.Write();
            var back = ProgramFile.Read(bytes);
            Check(RecordCoverage.Check(back, RecordLayouts.Shipped("SAFE")).All(r => r.Same), "the changed file does not read back whole");
            var read = EdbModel.Read(back);
            Check(read.LoadPatterns.Any(p => p.Name == "CPM SDL") && read.Combos.Any(c => c.Name == "CPM U1"), "pattern and combination read back");
            // The combination as SAFE 20.1 wrote its own CPM-C1: format 8 with SAFE's settings (format 10 closes SAFE 20.1).
            var combo = ProgramModel.Open(bytes is { } b ? ProgramFile.Read(b) : throw new Exception()).Section(6).Items![5].Items!.Last();
            Check(combo.Class == "Combo" && combo.Format == 8, $"the combination is {combo.Class}@{combo.Format}, not SAFE 20.1's Combo@8");
            foreach (var (i, v) in new[] { (15, 0), (23, 0), (36, 0), (42, 1), (44, 1), (47, 1), (52, 1), (54, 1), (55, 4), (56, 1), (57, -1) })
                Check(combo.Items![i].Number == v, $"combination field {i} is {combo.Items[i].Number}, SAFE 20.1 wrote {v}");
            // The springs as SAFE 20.1 saved its own CPM-PS1 and CPM-AS1 (formats 5 and 7 of ETABS 23.2 close SAFE 20.1).
            var springs = ProgramModel.Open(ProgramFile.Read(bytes)).Section(2);
            var point = springs.Field("PointSprings")!.Items!.Last();
            var area = springs.Field("AreaSprings")!.Items!.Last();
            Check(point.Format == 4 && point.Field("Color")!.Number == 16776960, $"the point spring is format {point.Format}");
            Check(area.Format == 6 && area.Field("U3")!.Double == 100 && area.Items![15].Double == 100 && area.Items[17].Number == 2, $"the area spring is format {area.Format}");
        });
    }
}
