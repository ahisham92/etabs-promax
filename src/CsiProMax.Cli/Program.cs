using System.Globalization;
using CsiProMax.Checks;
using CsiProMax.E2k;
using CsiProMax.Model;

const string Help = """
    cpm: CSI ProMax models without ETABS.

      cpm new-frame <out> --x 6,6,6 --y 5,5 --stories 4 [--height 3.2] [--sdl 2] [--live 3] [--title "Name"]
            A regular concrete frame building (kN, m), ready to import into ETABS.
      cpm convert <in> <out>     Between ETABS text files (.e2k, .$et) and CSI ProMax models (.cpme, .cpms, .cpmf), either way, or to SAP2000 (.s2k).
      cpm info <file>            What is in a model.
      cpm file-info <file>       A program's own model file (.edb, .sdb, .fdb) read without the program: its header,
                                 sections and the kinds of record in it, with each kind's format number.
      cpm file-repack <in> <out> Read a program's own model file and write it again, nothing changed (proves the reader
                                 keeps every byte of the model; the program opens the copy as the original).
      cpm file-check <file>      Read every section of a program's own model file by the record layouts CSI ProMax knows,
                                 write each back and say whether it is the same bytes, or which record is not known yet.
      cpm file-model <edb> <out.e2k> [--compare <export.e2k>] [--show n]
                                 The model in an .edb read without the program (units, stories, grids, properties,
                                 groups, functions, loads, cases, combinations; objects not yet), written as a text
                                 file; --compare says, section by section, whether it is the program's own export.
      cpm file-edit <in> <out> [--shapes <file>] "<edit>" ...
                                 Changes an ETABS model file without the program, record by record, as ETABS saves the
                                 same change; an edit not proven yet is refused by name and nothing is written. Edits:
                                 add-joint x y z | move-joint name dx dy dz | add-frame i j section | add-column x y z1 z2 section | add-wall-panel j1 j2 j3 j4 property | add-opening x1 y1 .. x4 y4 z | release-m3 frame i|j|both | set-end-offsets frame i j rigid | set-frame-mesh frame segments | set-frame-wind frame ice coefficient | add-panel-zone joint | set-ss-curve material strain:stress ... | add-pier-section name material | add-frame-hinge frame relative-distance M3|P-M2-M3 |
                                 add-hinge-axial-p name like-hinge A B C D E (force:displacement) io ls cp | add-th-function name time:value ... | set-auto-seismic|set-auto-wind pattern like-pattern|- code | add-staged-case name stage | add-other-material name [like] | add-rs-function name like-function code | set-frame-section
                                 frame section | delete-frame name | add-frame-section name like depth width |
                                 add-area j1 j2 j3 j4 property | add-load-pattern name type | add-frame-load frame
                                 pattern value | set-restraint joint fixed|pinned | add-joint-force joint pattern
                                 fx fy fz mx my mz | add-concrete name like fc | set-frame-modifiers frame m1..m8 |
                                 set-frame-angle frame degrees | add-area-load area pattern value | add-slab name like
                                 thickness | set-area-property area property | add-static-case name pattern:scale ... |
                                 set-mass-loads pattern:scale ... | add-group name joint:j frame:f ... |
                                 add-combination name case:scale ... | set-area-modifiers area m1..m10 |
                                 delete-area name | add-diaphragm name [semi-rigid] | set-area-diaphragm area d |
                                 add-frame-point-load frame pattern reldist value | add-frame-temperature frame pattern t |
                                 set-material-e material e | set-option name value | add-wall name like thickness | add-tendon name like area |
                                 add-link name like ke ce | add-gap name like ke k open | add-point-spring name like|first k1..k6 |
                                 add-area-spring name u1 u2 u3 | add-area-temperature area pattern t | add-area-nonuniform area pattern a b c d |
                                 add-load-set name pattern:value ... | set-area-load-set area set | set-cardinal-point frame n | add-pier-label name |
                                 set-material-damping material r | set-case-damping case r | set-analysis-option name value |
                                 set-pdelta tolerance pattern:scale ... | set-wall-mesh area nv nh |
                                 set-section-rebar section beam-cover-top|column-bars-3 value | set-grid id ordinate |
                                 add-grid id like ordinate | add-rs-case name like function | set-modal-ritz case pattern | set-wall-creep-ratio area r | set-area-option area floor-mesh|insertion value |
                                 set-area-pier area pier | set-column-splice frame height | set-min-stations frame n |
                                 set-joint-diaphragm joint d | set-joint-floor-mesh joint yes|no | set-material-strength material
                                 steel-fy|rebar-fy|tendon-fu value | set-acceptance-strain material e | set-creep-rebar-ratio frame r | delete-joint name | set-story-height story h | set-frame-pier frame pier |
                                 clear-results (in the file's own units). --shapes: a file of the same
                                 version to copy the shape of a record the model has none of.
      cpm file-dump <file> <section> [path]
                                 Every value of one section of a program's model file with its path (only under path).
      cpm file-diff <ours> <theirs> [--show n] [--skip 9,10,11]
                                 The records of two model files of one program compared value by value (GUIDs
                                 aside): the count of differences per section and the first few.
      cpm file-model <sdb> <out.s2k> [--compare <export.s2k>] [--show n]
                                 The same for a SAP2000 .sdb (saved by SAP2000 up to 24): its model as SAP2000's table
                                 text, joints, frames, areas and their loads included; --compare says, table by table
                                 and row by row, whether it is SAP2000's own export, and which fields are not read yet.
      cpm y-results <model.EDB> [--case name] [--modes n]
                                 ETABS's analysis results read from the .Y files next to the model, with no ETABS
                                 running: cases, base reactions, periods and mass ratios, and the time it took.
      cpm y-compare <model.EDB> <results folder>
                                 Every joint displacement and reaction the .Y files hold against the ones a run read
                                 through the program's API (the results folder beside the run copy), value by value;
                                 a multi-step case's Max and Min rows against the envelope of its steps.
      cpm check <file>           Completeness and connectivity checks. Exit code 1 when there are errors.
      cpm quantities <file>      Lengths, areas and concrete volumes by section.
      cpm instabilities <file> [--program etabs|sap2000|safe]
            What would stop the analysis from completing, found without running it: floating parts, missing
            supports, sections and materials, mechanisms, releases, duplicates, load cases and mass. Exit code 1 on errors.

    <out> ending in .cpme, .cpms or .cpmf is a CSI ProMax model for ETABS, SAP2000 or SAFE (.cpm: for the model's own
    program; an old .cpm is read as well), .s2k a SAP2000 text file; anything else is written as an ETABS text file.
    In ETABS: File > Import > ETABS .e2k Text File. In SAP2000: File > Import > SAP2000 .s2k Text File.
    """;

try
{
    if (args.Length == 0 || args[0] is "help" or "--help" or "-h" or "/?") { Console.WriteLine(Help); return 0; }
    switch (args[0])
    {
        case "new-frame":
        {
            var output = Positional(1, "the file to write");
            var model = Templates.ConcreteFrame(
                Option("--title") ?? Path.GetFileNameWithoutExtension(output),
                Numbers(Option("--x") ?? throw new UserError("Give the bay sizes along X, e.g. --x 6,6,6.")),
                Numbers(Option("--y") ?? throw new UserError("Give the bay sizes along Y, e.g. --y 5,5.")),
                (int)Number(Option("--stories") ?? throw new UserError("Give the number of stories, e.g. --stories 4."), "--stories"),
                Number(Option("--height") ?? "3.2", "--height"),
                Number(Option("--sdl") ?? "2", "--sdl"), Number(Option("--live") ?? "3", "--live"));
            output = Save(model, output);
            Console.WriteLine($"Wrote {output}: {Summary(model)}");
            return 0;
        }
        case "convert":
        {
            var model = Load(Positional(1, "the file to read"));
            var output = Positional(2, "the file to write");
            output = Save(model, output);
            Console.WriteLine($"Wrote {output}: {Summary(model)}");
            return 0;
        }
        case "instabilities":
        {
            var model = Load(Positional(1, "the file to read"));
            var report = CsiProMax.Checks.Stability.StabilityCheck.Run(CsiProMax.Checks.Stability.FromStructural.Read(model, Option("--program") ?? ProgramOf(Positional(1, "the file to read"), model)));
            foreach (var f in report.Findings)
                Console.WriteLine($"{f.Level.ToString().ToUpperInvariant(),-8} {f.Check,-13} {f.Message}\n{"",22}Fix: {f.Fix}");
            foreach (var n in report.Notes) Console.WriteLine("note: " + n);
            Console.WriteLine($"{report.Errors} error(s), {report.Warnings} warning(s); {report.Joints} joints, {report.Frames} frames, {report.Shells} areas, stiffness check {(report.StiffnessRan ? $"made ({report.Equations} equations)" : "not made")}.");
            return report.Errors > 0 ? 1 : 0;
        }
        case "file-info":
        {
            var path = Positional(1, "the program's model file to read");
            var file = CsiProMax.ProgramFiles.ProgramFile.Read(path);
            Console.WriteLine($"{file.Program}  {file.Version}  {file.Version2}  |  picture {(file.Picture is null ? "none" : file.Picture.Length + " bytes")}  |  model data {file.Data.Length:N0} bytes ({new FileInfo(path).Length:N0} packed)");
            if (file.Sections is not null)
                for (var i = 0; i < file.Sections.Length; i++)
                    Console.WriteLine($"  section {i + 1,2}  at {file.Sections[i],12:N0}  {file.Section(i).Length,12:N0} bytes");
            var kinds = CsiProMax.ProgramFiles.RecordScan.Kinds(file.Data);
            Console.WriteLine($"{kinds.Count} kinds of record:");
            foreach (var k in kinds) Console.WriteLine($"  {k.Class,-48} format {k.Format,3}  x{k.Count:N0}");
            return 0;
        }
        case "file-check":
        {
            var path = Positional(1, "the program's model file to check");
            var file = CsiProMax.ProgramFiles.ProgramFile.Read(path);
            var layouts = CsiProMax.ProgramFiles.RecordLayouts.For(file);
            var results = CsiProMax.ProgramFiles.RecordCoverage.Check(file, layouts);
            Console.WriteLine($"{file.Program} {file.Version} {file.Version2}: {layouts.Count} record layouts known.");
            foreach (var r in results)
                Console.WriteLine($"  section {r.Section,2}  {r.Length,12:N0} bytes  {(r.Same ? "read and written back the same" : r.Read ? "read, but written back DIFFERENT" : "not read: " + r.Stopped)}");
            var done = results.Count(r => r.Same);
            Console.WriteLine($"{done} of {results.Count} sections read whole and written back byte for byte.");
            return done == results.Count ? 0 : 1;
        }
        case "file-model":
        {
            // Ahmed 2026-12-04: the model of an .edb read without the program, written as its text file; with
            // --compare, each section this version reads is compared with the program's own export of the same file.
            var input = Positional(1, "the program's model file to read");
            var output = Positional(2, "the text file to write");
            var file = CsiProMax.ProgramFiles.ProgramFile.Read(input);
            if (file.Program.Equals("SAP2000", StringComparison.OrdinalIgnoreCase)) return SdbFileModel(file, output);
            var model = CsiProMax.ProgramFiles.EdbModel.Read(file);
            foreach (var note in E2kWriter.ExportFile(model, output)) Console.WriteLine("  left out: " + note);
            Console.WriteLine($"Wrote {output}: {Summary(model)}");
            if (Option("--compare") is not { } reference) return 0;
            var written = File.ReadAllText(output);
            var results = CsiProMax.ProgramFiles.E2kSectionDiff.Compare(File.ReadAllText(reference), written,
                null, CsiProMax.ProgramFiles.EdbModel.Reads);
            var show = Option("--show") is { } s ? int.Parse(s, CultureInfo.InvariantCulture) : 5;
            foreach (var r in results)
            {
                Console.WriteLine($"  {r.Heading,-36} {r.Matched,6} of {r.Expected,6} lines the same{(r.Same ? "" : $", {r.Missing.Count} missing, {r.Extra.Count} not in the export")}");
                foreach (var m in r.Missing.Take(show)) Console.WriteLine("      export:  " + m);
                foreach (var m in r.Extra.Take(show)) Console.WriteLine("      read:    " + m);
            }
            var same = results.Count(r => r.Same);
            Console.WriteLine($"{same} of {results.Count} sections the same as the program's export.");
            return same == results.Count ? 0 : 1;
        }
        case "file-edit":
        {
            var input = Positional(1, "the program's model file to change");
            var output = Positional(2, "the file to write");
            var model = CsiProMax.ProgramFiles.ProgramModel.Open(input);
            var shapes = Option("--shapes") is { } sh ? CsiProMax.ProgramFiles.ProgramModel.Open(sh) : null;
            // SAFE's .FDB holds the same records as ETABS's .EDB: --safe lets the edits work on one, for the read-back
            // proof on SAFE's own files (Ahmed 2026-12-06: build the SAFE writer from the files we have).
            if (args.Contains("--safe")) CsiProMax.ProgramFiles.EdbEdits.SafeProven = true;
            var edits = new CsiProMax.ProgramFiles.EdbEdits(model, shapes);
            var done = 0;
            for (var a = 3; a < args.Length; a++)
            {
                if (args[a] == "--shapes") { a++; continue; }
                if (args[a] == "--safe") continue;
                // Names with spaces, as real models have them ("Fcp =40", "TOP ROOF"), go in double quotes (big modelling test, 2026-12-05).
                var w = EditWords(args[a]);
                double D(int k) => Number(w.Length > k ? w[k] : throw new UserError($"'{args[a]}' needs more values."), w[0]);
                string S(int k) => w.Length > k ? w[k] : throw new UserError($"'{args[a]}' needs more values.");
                var said = w[0] switch
                {
                    "add-joint" => "joint " + edits.AddJoint(D(1), D(2), D(3)),
                    "move-joint" => Do(() => edits.MoveJoint(S(1), D(2), D(3), D(4))),
                    "add-frame" => "frame " + edits.AddFrame(S(1), S(2), S(3)),
                    "add-column" => "frame " + edits.AddColumn(D(1), D(2), D(3), D(4), S(5)),
                    "add-wall-panel" => "area " + edits.AddWall([S(1), S(2), S(3), S(4)], S(5)),
                    "release-m3" => Do(() => edits.SetFrameMomentRelease(S(1), S(2))),
                    "add-th-function" => Do(() => edits.AddTimeHistoryFunction(S(1), w.Skip(2).Select(t => t.Split(':')).Select(t => (Number(t[0], w[0]), Number(t.ElementAtOrDefault(1) ?? throw new UserError($"'{args[a]}' needs time:value pairs."), w[0]))).ToList())),
                    "add-sd-section" => Do(() => { if (w.Length > 3 && w[2] == "like") edits.AddSdSectionLike(S(1), S(3)); else edits.AddSdSection(S(1), S(2)); }),
                    "add-strip" => Do(() => edits.AddStrip(S(1), S(2), S(3), D(4), w.Length > 5 ? D(5) : D(4))),
                    "add-pier-section" => Do(() => edits.AddPierSection(S(1), S(2))),
                    "add-staged-case" => Do(() => edits.AddStagedConstructionCase(S(1), S(2))),
                    "add-other-material" => Do(() => edits.AddOtherMaterial(S(1), w.Length > 2 ? S(2) : "")),
                    "add-rs-function" => Do(() => edits.AddResponseSpectrumFunction(S(1), string.Join(' ', w.Skip(3)), S(2))),
                    "add-frame-hinge" => Do(() => edits.AddFrameHinge(S(1), D(2), S(3))),
                    "add-hinge-axial-p" => Do(() => edits.AddAxialPHinge(S(1), S(2), w.Skip(3).Take(5).Select(t => t.Split(':')).Select(t => (Number(t[0], w[0]), Number(t.ElementAtOrDefault(1) ?? throw new UserError($"'{args[a]}' needs force:displacement pairs A to E."), w[0]))).ToList(), D(8), D(9), D(10))),
                    "set-auto-seismic" or "set-auto-wind" => Do(() => edits.SetAutoLateralLoad(S(1), w[0] == "set-auto-wind", string.Join(' ', w.Skip(3)), S(2))),
                    "set-ss-curve" => Do(() => edits.SetUserStressStrain(S(1), w.Skip(2).Select(t => t.Split(':')).Select(t => (Number(t[0], w[0]), Number(t.ElementAtOrDefault(1) ?? throw new UserError($"'{args[a]}' needs strain:stress pairs."), w[0]))).ToList())),
                    "add-panel-zone" => "panel zone " + edits.AddPanelZone(S(1)),
                    "set-frame-wind" => Do(() => edits.SetOpenStructureWind(S(1), D(2), D(3))),
                    "set-frame-mesh" => Do(() => edits.SetFrameMeshSegments(S(1), (int)D(2))),
                    "set-end-offsets" => Do(() => edits.SetEndOffsets(S(1), D(2), D(3), D(4))),
                    "add-opening" => "area " + edits.AddOpening([(D(1), D(2)), (D(3), D(4)), (D(5), D(6)), (D(7), D(8))], D(9)),
                    "set-frame-section" => Do(() => edits.SetFrameSection(S(1), S(2))),
                    "delete-frame" => Do(() => edits.DeleteFrame(S(1))),
                    "delete-material" => Do(() => edits.DeleteMaterial(S(1))),
                    "delete-frame-section" => Do(() => edits.DeleteFrameSection(S(1))),
                    "delete-shell-property" => Do(() => edits.DeleteShellProperty(S(1))),
                    "delete-load-pattern" => Do(() => edits.DeleteLoadPattern(S(1))),
                    "delete-load-case" => Do(() => edits.DeleteLoadCase(S(1))),
                    "delete-combination" => Do(() => edits.DeleteCombination(S(1))),
                    "add-frame-section" => Do(() => edits.AddFrameSection(S(1), S(2), D(3), D(4))),
                    "add-area" => "area " + edits.AddArea([S(1), S(2), S(3), S(4)], S(5)),
                    "add-load-pattern" => Do(() => edits.AddLoadPattern(S(1), (int)D(2))),
                    "add-frame-load" => Do(() => edits.AddFrameDistributedLoad(S(1), S(2), D(3))),
                    "set-restraint" => Do(() => edits.SetRestraint(S(1), S(2) switch { "pinned" => true, "fixed" => false, _ => throw new UserError("Give fixed or pinned.") })),
                    "add-joint-force" => Do(() => edits.AddJointForce(S(1), S(2), D(3), D(4), D(5), D(6), D(7), D(8))),
                    "add-concrete" => Do(() => edits.AddConcreteMaterial(S(1), S(2), D(3))),
                    "set-frame-modifiers" => Do(() => edits.SetFrameModifiers(S(1), Enumerable.Range(2, 8).Select(D).ToList())),
                    "set-frame-angle" => Do(() => edits.SetFrameAngle(S(1), D(2))),
                    "add-area-load" => Do(() => edits.AddAreaGravityLoad(S(1), S(2), D(3))),
                    "add-slab" => Do(() => edits.AddSlabProperty(S(1), S(2), D(3))),
                    "set-area-property" => Do(() => edits.SetAreaProperty(S(1), S(2))),
                    "add-static-case" => Do(() => edits.AddLinearStaticCase(S(1), w.Skip(2).Select(t => t.Split(':')).Select(p => (p[0], Number(p[1], "scale"))).ToList())),
                    "set-mass-loads" => Do(() => edits.SetMassSourceLoads(w.Skip(1).Select(t => t.Split(':')).Select(p => (p[0], Number(p[1], "scale"))).ToList())),
                    "add-group" => Do(() => edits.AddGroup(S(1), w.Skip(2).Where(t => t.StartsWith("joint:")).Select(t => t[6..]).ToList(), w.Skip(2).Where(t => t.StartsWith("frame:")).Select(t => t[6..]).ToList())),
                    "add-combination" => Do(() => edits.AddCombination(S(1), w.Skip(2).Select(t => t.Split(':')).Select(p => (p[0], Number(p[1], "scale"))).ToList())),
                    "set-area-modifiers" => Do(() => edits.SetAreaModifiers(S(1), Enumerable.Range(2, 10).Select(D).ToList())),
                    "delete-area" => Do(() => edits.DeleteArea(S(1))),
                    "add-diaphragm" => Do(() => edits.AddDiaphragm(S(1), w.Length > 2 && w[2] == "semi-rigid")),
                    "set-area-diaphragm" => Do(() => edits.SetAreaDiaphragm(S(1), S(2))),
                    "add-frame-point-load" => Do(() => edits.AddFramePointLoad(S(1), S(2), D(3), D(4))),
                    "add-frame-temperature" => Do(() => edits.AddFrameTemperatureLoad(S(1), S(2), D(3))),
                    "delete-joint" => Do(() => edits.DeleteJoint(S(1))),
                    "set-story-height" => Do(() => edits.SetStoryHeight(S(1), D(2))),
                    "set-frame-pier" => Do(() => edits.SetFramePier(S(1), S(2))),
                    "add-wall" => Do(() => edits.AddWallProperty(S(1), S(2), D(3))),
                    "add-tendon" => Do(() => edits.AddTendonProperty(S(1), S(2), D(3))),
                    "add-link" => Do(() => edits.AddLink(S(1), S(2), false, D(3), D(4), 0)),
                    "add-gap" => Do(() => edits.AddLink(S(1), S(2), true, D(3), D(4), D(5))),
                    "add-point-spring" => Do(() => edits.AddPointSpring(S(1), S(2), Enumerable.Range(3, 6).Select(D).ToList())),
                    "add-area-spring" => Do(() => edits.AddAreaSpring(S(1), D(2), D(3), D(4))),
                    "add-area-temperature" => Do(() => edits.AddAreaTemperatureLoad(S(1), S(2), D(3))),
                    "add-load-set" => Do(() => edits.AddUniformLoadSet(S(1), w.Skip(2).Select(t => t.Split(':')).Select(p => (p[0], Number(p[1], "value"))).ToList())),
                    "set-area-load-set" => Do(() => edits.SetAreaLoadSet(S(1), S(2))),
                    "set-cardinal-point" => Do(() => edits.SetCardinalPoint(S(1), (int)D(2))),
                    "add-area-nonuniform" => Do(() => edits.AddAreaNonUniformLoad(S(1), S(2), D(3), D(4), D(5), D(6))),
                    "add-pier-label" => Do(() => edits.AddPierLabel(S(1))),
                    "set-material-damping" => Do(() => edits.SetMaterialModalDamping(S(1), D(2))),
                    "set-case-damping" => Do(() => edits.SetCaseModalDamping(S(1), D(2))),
                    "set-analysis-option" => Do(() => edits.SetAnalysisOption(S(1), S(2))),
                    "set-pdelta" => Do(() => edits.SetPDeltaIterative(w.Skip(2).Select(t => t.Split(':')).Select(p => (p[0], Number(p[1], "scale"))).ToList(), D(1))),
                    "set-wall-mesh" => Do(() => edits.SetWallMesh(S(1), (int)D(2), (int)D(3))),
                    "set-section-rebar" => Do(() => edits.SetConcreteSectionRebar(S(1), S(2), D(3))),
                    "set-grid" => Do(() => edits.SetGridOrdinate(S(1), D(2))),
                    "add-grid" => Do(() => edits.AddGridLine(S(1), S(2), D(3))),
                    "add-grid-line" => Do(() => edits.AddGridLine(S(1), S(2), S(3), D(4), w.Length > 5 ? S(5) == "end" : null, w.Length > 6 ? S(6) == "yes" : null)),
                    "delete-grid-line" => Do(() => edits.DeleteGridLine(S(1), S(2), S(3))),
                    "add-rs-case" => Do(() => edits.AddResponseSpectrumCase(S(1), S(2), S(3))),
                    "set-modal-ritz" => Do(() => edits.SetModalRitz(S(1), S(2))),
                    "set-wall-creep-ratio" => Do(() => edits.SetWallCreepRebarRatio(S(1), D(2))),
                    "set-option" => Do(() => edits.SetOption(S(1), string.Join(" ", w.Skip(2)))),
                    "set-area-option" => Do(() => edits.SetAreaOption(S(1), S(2), S(3))),
                    "set-area-pier" => Do(() => edits.SetAreaPier(S(1), S(2))),
                    "set-column-splice" => Do(() => edits.SetColumnSplice(S(1), D(2))),
                    "set-min-stations" => Do(() => edits.SetMinimumStations(S(1), (int)D(2))),
                    "set-joint-diaphragm" => Do(() => edits.SetJointDiaphragm(S(1), S(2))),
                    "set-joint-floor-mesh" => Do(() => edits.SetJointInFloorMesh(S(1), S(2) == "yes")),
                    "set-material-strength" => Do(() => edits.SetMaterialStrength(S(1), S(2), D(3))),
                    "set-acceptance-strain" => Do(() => edits.SetConcreteAcceptanceStrain(S(1), D(2))),
                    "set-creep-rebar-ratio" => Do(() => edits.SetColumnCreepRebarRatio(S(1), D(2))),
                    "set-material-e" => Do(() => edits.SetMaterialModulus(S(1), D(2))),
                    "clear-results" => string.Join("; ", CsiProMax.ProgramFiles.AnalysisResults.Clear(model)) is { Length: > 0 } c ? c : "no results to clear",
                    "model-changed" => string.Join("; ", CsiProMax.ProgramFiles.AnalysisResults.ModelChanged(model)) is { Length: > 0 } m ? m : "nothing generated to drop",
                    _ => throw new UserError($"There is no edit '{w[0]}'."),
                };
                Console.WriteLine($"{args[a]}: {said}");
                done++;
            }
            if (done == 0) throw new UserError("Give at least one edit.");
            model.Write(output);
            Console.WriteLine($"Wrote {output}: {done} edit(s), read back whole by the layouts.");
            return 0;
        }
        case "file-dump":
        {
            var model = CsiProMax.ProgramFiles.ProgramModel.ReadOnly(CsiProMax.ProgramFiles.ProgramFile.Read(Positional(1, "the program's model file")));
            var section = (int)Number(Positional(2, "the section number"), "section");
            foreach (var line in CsiProMax.ProgramFiles.ProgramFileDiff.Dump(model, section, args.Length > 3 ? args[3] : null)) Console.WriteLine(line);
            return 0;
        }
        case "file-diff":
        {
            var ours = CsiProMax.ProgramFiles.ProgramModel.Open(Positional(1, "the first model file"));
            var theirs = CsiProMax.ProgramFiles.ProgramModel.Open(Positional(2, "the second model file"));
            var show = (int)Number(Option("--show") ?? "10", "--show");
            var skip = (Option("--skip") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(t => int.Parse(t, CultureInfo.InvariantCulture)).ToHashSet();
            var diffs = CsiProMax.ProgramFiles.ProgramFileDiff.Of(ours, theirs, skip);
            foreach (var g in diffs.GroupBy(d => d.Section))
            {
                Console.WriteLine($"section {g.Key}: {g.Count()} difference(s)");
                foreach (var d in g.Take(show)) Console.WriteLine($"  {d.Path}: {d.Ours} | {d.Theirs}");
            }
            Console.WriteLine(diffs.Count == 0 ? "The same records (GUIDs aside)." : $"{diffs.Count} difference(s).");
            return diffs.Count == 0 ? 0 : 1;
        }
        case "file-repack":
        {
            var input = Positional(1, "the program's model file to read");
            var output = Positional(2, "the file to write");
            var file = CsiProMax.ProgramFiles.ProgramFile.Read(input);
            var bytes = file.Write();
            if (!CsiProMax.ProgramFiles.ProgramFile.Read(bytes).Data.AsSpan().SequenceEqual(file.Data))
                throw new UserError("The file written back does not hold the same model data; nothing was written.");
            File.WriteAllBytes(output, bytes);
            Console.WriteLine($"Wrote {output}: {file.Program} {file.Version} {file.Version2}, model data {file.Data.Length:N0} bytes, the same as {Path.GetFileName(input)}{(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(input)) ? " (the same file, byte for byte)" : "")}.");
            return 0;
        }
        case "info":
        {
            var model = Load(Positional(1, "the file to read"));
            Console.WriteLine($"{(model.Title.Length > 0 ? model.Title : "(no title)")}  |  units {model.Units.Force}, {model.Units.Length}  |  ETABS file version {model.ProgramVersion}");
            Console.WriteLine(Summary(model));
            Console.WriteLine("Stories, top first:");
            for (var i = model.Stories.Count - 1; i >= 0; i--)
                Console.WriteLine($"  {model.Stories[i].Name,-16} elevation {F(model.Elevation(i))}");
            Console.WriteLine($"Load patterns: {string.Join(", ", model.LoadPatterns.Select(p => p.Name))}");
            Console.WriteLine($"Combinations: {string.Join(", ", model.Combos.Select(c => c.Name))}");
            if (model.Passthrough.Count > 0)
                Console.WriteLine($"Kept as read (not interpreted): {string.Join(", ", model.Passthrough.Select(s => s.Heading.ToLowerInvariant()))}");
            return 0;
        }
        case "y-results":
        {
            // ETABS's own results from its .Y files (Ahmed 2026-12-06): fast, exact, and no licence used.
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using var r = CsiProMax.ProgramFiles.RunResults.Open(Positional(1, "the analysed model (.EDB)"));
            var opened = sw.Elapsed;
            var only = Option("--case");
            int modes = (int)Number(Option("--modes") ?? "12", "--modes");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string N(double v) => v.ToString("0.###E+0", inv);
            Console.WriteLine($"{Path.GetFileName(r.BasePath)}: {r.Joints.Count} joints, {r.Members.Frames.Count} frames, {r.Members.Shells.Count} shells, {r.Cases.Count} cases; units {r.Units.Force}, {r.Units.Length}");
            foreach (var c in r.Cases.Where(c => only == null || string.Equals(c.Name, only, StringComparison.OrdinalIgnoreCase)))
            {
                if (!c.HasResults) { Console.WriteLine($"{c.Name,-30} {c.KindText,-16} not run"); continue; }
                var b = r.GetBaseReaction(c);
                var frames = r.HasFrameForces(c) ? "frame end forces saved" : "no frame forces in the files";
                Console.WriteLine($"{c.Name,-30} {c.KindText,-16} {c.Steps,4} step(s)  base FX {(b == null ? "-" : N(b[0]))}  FY {(b == null ? "-" : N(b[1]))}  FZ {(b == null ? "-" : N(b[2]))}  {frames}");
                if (c.Kind == CsiProMax.ProgramFiles.RunCaseKind.Modal)
                {
                    if (r.GetModal(c) is not { } m) { Console.WriteLine("    its periods are not where they were expected in the files"); continue; }
                    foreach (var row in m.Modes.Take(modes))
                        Console.WriteLine($"    mode {row.Mode,3}  T {row.Period.ToString("0.0000", inv)} s" + (m.FromProgram ? $"  UX {row.Ratio[0].ToString("0.0000", inv)}  UY {row.Ratio[1].ToString("0.0000", inv)}  RZ {row.Ratio[5].ToString("0.0000", inv)}" : ""));
                    Console.WriteLine($"    mass ratios {(m.FromProgram ? "are the program's own" : "are not in the files")}");
                }
            }
            Console.WriteLine($"Opened in {opened.TotalSeconds.ToString("0.00", inv)} s, everything above in {sw.Elapsed.TotalSeconds.ToString("0.00", inv)} s.");
            return 0;
        }
        case "y-compare":
        {
            // The proof for Ahmed 2026-12-06: the .Y reader's joint results against the ones the run read through the
            // program's own API (the results folder beside the run copy), value by value, every load case.
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            using var r = CsiProMax.ProgramFiles.RunResults.Open(Positional(1, "the analysed model (.EDB)"));
            var folder = Positional(2, "the results folder the run wrote beside the model");
            var indexFile = new[] { "index.json", "reading.json" }.Select(n => Path.Combine(folder, n)).FirstOrDefault(File.Exists);
            // A folder without its index: the run's load cases are the program's, in its order, its own "~" cases aside.
            var caseNames = indexFile is not null
                ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(indexFile))!["cases"]!.AsArray().Select(x => x!.GetValue<string>()).ToList()
                : r.Cases.Where(c => c.HasResults && !c.Name.StartsWith('~')).Select(c => c.Name).ToList();
            if (indexFile is null) Console.WriteLine($"No index in the folder: its {caseNames.Count} files are taken as the load cases in the program's order.");
            var jointOf = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var j in r.Joints) jointOf.TryAdd(j.Name, j.Index);
            int rowsAll = 0, casesDone = 0, unmatched = 0; double worstAll = 0; string worstAt = "";
            foreach (var (call, kind) in new[] { ("JointDispl", "Displ"), ("JointReact", "React") })
            {
                double worstCall = 0; int rowsCall = 0, casesCall = 0;
                for (var ci = 0; ci < caseNames.Count; ci++)
                {
                    var file = Path.Combine(folder, call, ci.ToString(inv) + ".bin");
                    if (!File.Exists(file)) continue;
                    var (rows, texts, numbers) = YCompare.Load(folder, call, file);
                    // The file's own load case name, when it keeps one, wins over the order.
                    if (texts.TryGetValue("LoadCase", out var lc) && lc.Length > 0 && lc[0].Length > 0) caseNames[ci] = lc[0];
                    var c = r.Case(caseNames[ci]);
                    if (c is null || !c.HasResults) { Console.WriteLine($"{call} {caseNames[ci]}: not in the .Y files"); continue; }
                    // The analysis joint is the element joint (Elm); a point object's own name (Obj) is the same for its joint.
                    var elm = texts.GetValueOrDefault("Elm"); var objs = texts.GetValueOrDefault("Obj");
                    var matchElm = elm is null ? 0 : elm.Take(2000).Count(jointOf.ContainsKey);
                    var matchObj = objs is null ? 0 : objs.Take(2000).Count(jointOf.ContainsKey);
                    var obj = matchElm >= matchObj ? elm : objs;
                    if (ci == 0) Console.WriteLine($"{call}: texts {string.Join(",", texts.Keys)}; numbers {string.Join(",", numbers.Keys)}; first rows Obj/Elm {string.Join(" ", Enumerable.Range(0, Math.Min(5, rows)).Select(i => (objs?[i] ?? "-") + "/" + (elm?[i] ?? "-")))}; .Y joints {string.Join(" ", r.Joints.Take(5).Select(j => j.Name))}; matched of 2000: Elm {matchElm}, Obj {matchObj}");
                    var stepNum = numbers.GetValueOrDefault("StepNum");
                    var comps = kind == "Displ" ? new[] { "U1", "U2", "U3", "R1", "R2", "R3" } : new[] { "F1", "F2", "F3", "M1", "M2", "M3" };
                    var steps = stepNum is null ? new double[] { 0 } : stepNum.Distinct().OrderBy(x => x).ToArray();
                    var cache = new Dictionary<int, double[][]>();
                    var scale = new double[6];
                    for (var k = 0; k < 6; k++) if (numbers.TryGetValue(comps[k], out var col)) foreach (var v in col) scale[k] = Math.Max(scale[k], Math.Abs(v));
                    double worst = 0; string at = "";
                    for (var i = 0; i < rows; i++)
                    {
                        if (obj is null || !jointOf.TryGetValue(obj[i], out var jn)) { unmatched++; continue; }
                        var stepType = texts.TryGetValue("StepType", out var stt) ? stt[i]?.Trim() ?? "" : "";
                        // The program's Max and Min rows of a multi-step case: the envelope of the .Y file's steps.
                        var step = stepType is "Max" ? -1 : stepType is "Min" ? -2 : stepNum is null ? 0 : Array.IndexOf(steps, stepNum[i]);
                        if (!cache.TryGetValue(step, out var vals))
                        {
                            if (step >= 0) vals = (kind == "Displ" ? r.GetDisplacements(c, step) : r.GetReactions(c, step)) ?? [];
                            else
                            {
                                var all = Enumerable.Range(0, c.Steps).Select(k => (kind == "Displ" ? r.GetDisplacements(c, k) : r.GetReactions(c, k)) ?? []).ToList();
                                vals = Enumerable.Range(0, r.Joints.Count).Select(j => Enumerable.Range(0, 6).Select(q => step == -1 ? all.Max(a => a[j][q]) : all.Min(a => a[j][q])).ToArray()).ToArray();
                            }
                            cache[step] = vals;
                        }
                        if (jn >= vals.Length) { unmatched++; continue; }
                        for (var k = 0; k < 6; k++)
                        {
                            if (!numbers.TryGetValue(comps[k], out var col) || scale[k] == 0) continue;
                            var d = Math.Abs(col[i] - vals[jn][k]) / scale[k];
                            if (d > worst) { worst = d; at = $"{obj[i]} {comps[k]} {(step >= 0 ? "step " + (step + 1) : stepType)}: API {col[i].ToString("R", inv)}, .Y {vals[jn][k].ToString("R", inv)}"; }
                        }
                    }
                    rowsCall += rows; casesCall++;
                    if (worst > 1e-6) Console.WriteLine($"  {call} {caseNames[ci]} ({c.KindText}, {steps.Length} step(s)): {worst.ToString("0.###E+0", inv)} at {at}");
                    if (worst > worstCall) worstCall = worst;
                    if (worst > worstAll) { worstAll = worst; worstAt = $"{call} {caseNames[ci]}: {at}"; }
                }
                Console.WriteLine($"{call}: {casesCall} load cases, {rowsCall} rows, largest difference {worstCall.ToString("0.###E+0", inv)} of the case's largest value");
                rowsAll += rowsCall; casesDone += casesCall;
            }
            Console.WriteLine($"Rows not matched to a .Y joint: {unmatched}");
            Console.WriteLine($"Worst: {(worstAt.Length == 0 ? "none" : worstAt)}");
            return worstAll < 1e-9 && unmatched == 0 ? 0 : 1;
        }
        case "check":
        {
            var findings = ModelChecks.Run(Load(Positional(1, "the file to read")));
            foreach (var f in findings.OrderBy(f => f.Severity))
                Console.WriteLine($"{(f.Severity == Severity.Error ? "ERROR  " : "warning")}  {f.Check,-12}  {f.Message}");
            var errors = findings.Count(f => f.Severity == Severity.Error);
            Console.WriteLine(findings.Count == 0 ? "No findings." : $"{errors} error(s), {findings.Count - errors} warning(s).");
            return errors > 0 ? 1 : 0;
        }
        case "quantities":
        {
            var model = Load(Positional(1, "the file to read"));
            var l = model.Units.Length.ToLowerInvariant();
            Console.WriteLine($"{"Kind",-8} {"Section",-24} {"Material",-12} {"Count",6} {"Length " + l,12} {"Area " + l + "2",12} {"Volume " + l + "3",12}");
            foreach (var r in Quantities.Run(model))
                Console.WriteLine($"{r.Kind,-8} {r.Section,-24} {r.Material,-12} {r.Count,6} {(r.Length > 0 ? F(r.Length) : ""),12} {(r.Area > 0 ? F(r.Area) : ""),12} {(r.Volume is { } v ? F(v) : "size unknown"),12}");
            return 0;
        }
        default:
            throw new UserError($"There is no command '{args[0]}'.\n\n{Help}");
    }
}
catch (Exception ex) when (ex is UserError or E2kFormatException or InvalidDataException or ArgumentException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}

string Positional(int index, string what) =>
    index < args.Length && !args[index].StartsWith("--") ? args[index] : throw new UserError($"Give {what}.\n\n{Help}");

string? Option(string name)
{
    var at = Array.IndexOf(args, name);
    if (at < 0) return null;
    return at + 1 < args.Length ? args[at + 1] : throw new UserError($"{name} needs a value.");
}

// Ahmed 2026-12-04: the model of a SAP2000 .sdb read without SAP2000, written as SAP2000's own table text (.s2k); with
// --compare, each table written is compared with SAP2000's export of the same model, row by row.
int SdbFileModel(CsiProMax.ProgramFiles.ProgramFile file, string output)
{
    var result = CsiProMax.ProgramFiles.SdbModel.S2k(file);
    File.WriteAllText(output, result.Text);
    var model = CsiProMax.S2k.S2kReader.Read(result.Text, Path.GetFileNameWithoutExtension(output)).Model;
    Console.WriteLine($"Wrote {output}: {CsiProMax.CsiTables.CsiTableText.Names(result.Text).Count} tables, {result.Sources.Count:N0} values, each with the record it came from. {Summary(model)}");
    foreach (var note in result.Notes) Console.WriteLine("  left out: " + note);
    if (Option("--compare") is not { } reference) return 0;
    var results = CsiProMax.ProgramFiles.S2kTableDiff.Compare(File.ReadAllText(reference), result.Text);
    var show = Option("--show") is { } s ? int.Parse(s, CultureInfo.InvariantCulture) : 3;
    foreach (var r in results)
    {
        Console.WriteLine($"  {r.Table,-58} {r.Matched,6} of {r.Expected,6} rows the same{(r.SameOnRead ? "" : $", {r.Missing.Count} missing, {r.Extra.Count} not in the export")}");
        if (r.NotRead.Count > 0) Console.WriteLine("      fields not read: " + string.Join(", ", r.NotRead));
        foreach (var m in r.Missing.Take(show)) Console.WriteLine("      export:  " + m);
        foreach (var m in r.Extra.Take(show)) Console.WriteLine("      read:    " + m);
    }
    var exported = CsiProMax.CsiTables.CsiTableText.Names(File.ReadAllText(reference)).Distinct().ToList();
    var notWritten = exported.Except(results.Select(r => r.Table), StringComparer.OrdinalIgnoreCase).ToList();
    if (notWritten.Count > 0) Console.WriteLine($"  tables of the export not written: {string.Join(", ", notWritten)}");
    var same = results.Count(r => r.Same);
    var sameOnRead = results.Count(r => r.SameOnRead);
    Console.WriteLine($"{same} of {exported.Count} tables the same as the program's export; {sameOnRead} of {results.Count} written the same on the fields read.");
    return same == exported.Count ? 0 : 1;
}

static double Number(string text, string name) =>
    double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : throw new UserError($"{name}: '{text}' is not a number.");

/// <summary>The words of one file-edit step: split at spaces, except inside double quotes, which are taken off
/// ("add-concrete C35 \"Fcp =40\" 35000" gives four words, and \"DL 1\":1.4 gives DL 1:1.4).</summary>
static string[] EditWords(string text)
{
    var words = new List<string>();
    var word = new System.Text.StringBuilder();
    var quoted = false;
    var any = false;
    foreach (var c in text)
    {
        if (c == '"') { quoted = !quoted; any = true; }
        else if (c == ' ' && !quoted) { if (word.Length > 0 || any) words.Add(word.ToString()); word.Clear(); any = false; }
        else word.Append(c);
    }
    if (quoted) throw new UserError($"'{text}' has a quote that is not closed.");
    if (word.Length > 0 || any) words.Add(word.ToString());
    return words.ToArray();
}

static double[] Numbers(string text) => text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(t => Number(t, "bay size")).ToArray();

static string F(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

static bool IsEpm(string path) => ModelFile.IsModelFile(path);

// The program whose rules the check uses: the file's own (.s2k SAP2000, .f2k SAFE, .e2k ETABS), else the model's target.
static string ProgramOf(string path, StructuralModel model) => Path.GetExtension(path).ToLowerInvariant() switch
{
    ".s2k" or ".$2k" => "sap2000",
    ".f2k" or ".$fk" => "safe",
    ".e2k" or ".$et" => "etabs",
    _ => model.Target is { Length: > 0 } t ? t : "etabs",
};

static StructuralModel Load(string path)
{
    if (!File.Exists(path)) throw new UserError($"There is no file '{path}'.");
    if (IsEpm(path)) return ModelFile.Load(path);
    // SAP2000 and SAFE text files too (the instability check is for all three programs).
    var ext = Path.GetExtension(path).ToLowerInvariant();
    if (ext is ".s2k" or ".$2k") return CsiProMax.S2k.S2kReader.ReadFile(path).Model;
    if (ext is ".f2k" or ".$fk") return CsiProMax.F2k.F2kReader.ReadFile(path).Model;
    // ETABS's and SAFE's own files by the Engine's own reader. Read as text they gave an empty model with no word said
    // (cpm convert on a real SAFE 22.7 .FDB wrote an .e2k with no story in it, 2026-12-23).
    if (ext is ".edb" or ".fdb") return CsiProMax.ProgramFiles.EdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(path));
    if (ext is ".sdb") throw new UserError($"cpm does not read SAP2000's own file '{path}': export its .s2k from SAP2000, or open it in the Engine.");
    return E2kReader.ReadFile(path);
}

// A CSI ProMax model is written with its program's extension: .cpme, .cpms or .cpmf names the program, and the old
// .cpm (which every program shared) becomes the extension of the model's own program. Gives back the file written.
static string Save(StructuralModel model, string path)
{
    if (IsEpm(path))
    {
        if (ModelFile.TargetOfExtension(path) is { } target) model.Target = target;
        else path = ModelFile.PathFor(path, model.Target);
        ModelFile.Save(model, path);
    }
    else if (path.EndsWith(".s2k", StringComparison.OrdinalIgnoreCase))
        foreach (var note in CsiProMax.S2k.S2kWriter.WriteFile(model, path).Notes) Console.WriteLine("  left out: " + note);
    else foreach (var note in E2kWriter.ExportFile(model, path)) Console.WriteLine("  left out: " + note);
    return path;
}

static string Summary(StructuralModel m)
{
    var frames = Physical.Frames(m).ToList(); var areas = Physical.Areas(m).ToList();
    return $"{m.Stories.Count - 1} stories, {frames.Count(f => f.Kind == LineKind.Column)} columns, {frames.Count(f => f.Kind == LineKind.Beam)} beams, " +
           $"{frames.Count(f => f.Kind == LineKind.Brace)} braces, {areas.Count(a => a.Kind == AreaKind.Floor)} slabs, {areas.Count(a => a.Kind == AreaKind.Wall)} walls.";
}

static string Do(Action edit) { edit(); return "done"; }

internal sealed class UserError(string message) : Exception(message);

/// <summary>Reads one load case file of the run's results folder (NumericResults' own format, version 2 or 1).</summary>
static class YCompare
{
    public static (int Rows, Dictionary<string, string[]> Texts, Dictionary<string, double[]> Numbers) Load(string folder, string call, string file)
    {
        var texts = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var numbers = new Dictionary<string, double[]>(StringComparer.Ordinal);
        using var r = new BinaryReader(File.OpenRead(file), System.Text.Encoding.UTF8);
        var first = r.ReadInt32();
        int rows; int width;
        if (first >= 0)
        {
            rows = first; width = 4;
            var t = r.ReadInt32();
            for (var k = 0; k < t; k++) { var n = r.ReadString(); var v = new string[rows]; for (var i = 0; i < rows; i++) v[i] = r.ReadString(); texts[n] = v; }
        }
        else
        {
            rows = r.ReadInt32(); width = r.ReadByte();
            var id = r.ReadString();
            if (id.Length > 0)
            {
                using var k = new BinaryReader(File.OpenRead(Path.Combine(folder, call, "keys-" + id + ".bin")), System.Text.Encoding.UTF8);
                var kr = k.ReadInt32(); var count = k.ReadInt32();
                for (var j = 0; j < count; j++) { var n = k.ReadString(); var v = new string[kr]; for (var i = 0; i < kr; i++) v[i] = k.ReadString(); texts[n] = v; }
            }
        }
        var nums = r.ReadInt32();
        for (var j = 0; j < nums; j++) { var n = r.ReadString(); var v = new double[rows]; for (var i = 0; i < rows; i++) v[i] = width == 4 ? r.ReadSingle() : r.ReadDouble(); numbers[n] = v; }
        return (rows, texts, numbers);
    }
}
