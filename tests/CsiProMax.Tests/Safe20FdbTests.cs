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
                Check(etabs.Of(cls, format, 1916) is null, $"{cls}@{format}, SAFE's own, reached ETABS");
            }
            // A line for format 19.16 only wins there; any other version reads as before.
            Check(safe.OfSection(1, 1916)!.Count == etabs.OfSection(1, 2001)!.Count && safe.OfSection(3, 1916)!.Count == 8, "SAFE 20.1's sections 1 and 3");
            Check(safe.Of("Shell", 28, 1916)!.Count == etabs.Of("Shell", 28, 2305)!.Count && etabs.Of("Shell", 28, 1916) != safe.Of("Shell", 28, 1916),
                "SAFE 20.1's areas hold their legs' record where ETABS 20.01 on holds an int");
            Check(safe.Of("S_FrameAutoMesh", 1, 1916)!.Count == etabs.Of("S_FrameAutoMesh", 1, 1904)!.Count, "SAFE 20.1's frame mesh is ETABS 19.04's");
        });

        yield return ("SAFE 20.1 .FDB: only the steps SAFE 20.1 itself opened are written into its own file", () =>
        {
            Check(EdbSave.Safe20Writes("add load pattern SDL (Super Dead)") && EdbSave.Safe20Writes("add linear add combination U1") && EdbSave.Safe20Writes("add linear static case C1")
                && EdbSave.Safe20Writes("joint 12 at Story1: pinned") && EdbSave.Safe20Writes("joint 12 at Story1: force in LL"), "a step SAFE 20.1 opened is refused");
            Check(EdbSave.Safe20Writes("add point spring PS1") && EdbSave.Safe20Writes("add area spring AS1"), "springs, as SAFE 20.1 saves them, are refused");
            Check(!EdbSave.Safe20Writes("add envelope combination E1")
                && !EdbSave.Safe20Writes("add concrete C40") && !EdbSave.Safe20Writes("new beam B1 at Story1: W14X500"), "a step SAFE 20.1 closed on, or never saw, is let through");
            // SAFE 23's list is as PR 619 left it.
            Check(EdbSave.SafeWrites("add point spring PS1") && EdbSave.SafeWrites("add area spring AS1"), "SAFE 23's proven steps changed");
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
