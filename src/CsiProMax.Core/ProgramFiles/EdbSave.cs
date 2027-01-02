using System.Globalization;
using System.Text.RegularExpressions;
using CsiProMax.E2k;
using CsiProMax.Lateral;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Saves the Engine's model into the ETABS model file it was opened from, without the program (Ahmed 2026-12-05,
/// "proceed": the Engine works on the .EDB itself). The model as the file holds it and the model as the Engine has it
/// are compared object by object; each difference becomes the writer's own edit (<see cref="EdbEdits"/>), applied to
/// the file's records. The written file is then read back and its model must be the Engine's, line for line: anything
/// the writer does not know, or a read-back that differs, is named and nothing is written, so the caller falls back to
/// the text file (.e2k) route.
/// </summary>
public static partial class EdbSave
{
    /// <summary><paramref name="Saved"/> is the written file's model, read back: what the Engine holds from then on
    /// (ETABS's own consequences of an edit, such as the load case a new pattern gets, are in it).</summary>
    /// <paramref name="Dropped"/> lists the joints a delete left alone, which ETABS takes away with the object (R10-R12):
    /// the Engine drops them too (<see cref="DropLoneJoints"/>).</summary>
    /// <paramref name="Unproven"/> lists what was written into SAFE's file with no save of SAFE's own to show it (EdbEdits.Unproven).
    public sealed record Result(bool Written, IReadOnlyList<string> Edits, IReadOnlyList<string> Refused, StructuralModel? Saved = null, IReadOnlyList<string>? Dropped = null, IReadOnlyList<string>? Held = null, IReadOnlyList<string>? Unproven = null);

    /// <summary>A new plan point of the Engine at exactly the place of one it no longer has (joints merged and an object
    /// drawn there again before one save): the writer draws the object on the file's point still there, under its old name,
    /// so that point takes the Engine's name (every-command test on Ahmed's run copy, 2026-12-22: merge_joints then a flat
    /// slab from a template was refused as POINT "20957" only in the Engine and POINT "830" only in the file).</summary>
    static void RenameReusedPoints(StructuralModel before, StructuralModel target, EdbEdits writer)
    {
        var had = before.Points.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var has = target.Points.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var gone = before.Points.Where(p => !has.Contains(p.Name)).ToLookup(p => (p.X, p.Y, p.Below));
        foreach (var p in target.Points.Where(p => !had.Contains(p.Name)))
            if (gone[(p.X, p.Y, p.Below)].FirstOrDefault() is { } old) writer.RenamePlanPoint(old.Name, p.Name);
    }

    /// <summary>A POINT line whose plan point no joint assignment, frame, area or carried line of <paramref name="m"/> names.</summary>
    static bool LonePlanPoint(string line, StructuralModel m)
    {
        var t = E2kText.Tokenize(line);
        if (t.Count < 3 || t[0] != "POINT") return false;
        var n = t[1].Trim('"');
        if (m.PointAssigns.Any(a => a.Point == n) || m.Lines.Any(l => l.PointI == n || l.PointJ == n) || m.Areas.Any(a => a.PointNames.Contains(n))) return false;
        // A carried line names the point unless the name is only the line's own (REBARDEFINITION "25" is a rebar size, not
        // point 25: every-command test on 00-base 2026-12-06, replace_floors refused over a lone POINT "25"), or a bar size (the slab
        // preferences' BARSIZE "18" kept a strip's lone end 18 when its story was deleted, single changes 2026-12-23).
        var quoted = "\"" + n + "\"";
        return !m.Passthrough.Any(r => r.Lines.Any(l => l.Contains(quoted, StringComparison.Ordinal) && NamesPoint(E2kText.Tokenize(l), quoted)));
        static bool NamesPoint(List<string> t, string quoted) =>
            Enumerable.Range(2, Math.Max(0, t.Count - 2)).Any(k => t[k] == quoted && !t[k - 1].EndsWith("BARSIZE", StringComparison.Ordinal)) || t.Count > 1 && t[1] == quoted && (t[0].StartsWith("POINT", StringComparison.Ordinal) || t[0].StartsWith("JOINT", StringComparison.Ordinal));
    }

    /// <summary>Takes out of the Engine's model what ETABS deleted with the objects: the lines read back without them
    /// (plan points, joint assignments, joint loads, group entries) of the deleted objects' ends.</summary>
    public static void DropLoneJoints(StructuralModel m, IReadOnlyList<string> dropped)
    {
        var gone = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in dropped)
        {
            var t = E2kText.Tokenize(line);
            string U(int i) => t.Count > i ? t[i].Trim('"') : "";
            switch (t[0])
            {
                case "POINT": m.Points.RemoveAll(p => p.Name == U(1)); break;
                case "POINTASSIGN": m.PointAssigns.RemoveAll(a => a.Point == U(1) && a.Story == U(2)); break;
                case "POINTLOAD": m.PointLoads.RemoveAll(l => l.Object == U(1) && l.Story == U(2)); break;
                case "GROUP" or "PUNCHINGSHEAROVERWRITES" or "PUNCHINGSHEARPERIMETER" or "PUNCHINGSHEAROPENINGS":
                    gone.Add(Normal(line));
                    break;
            }
        }
        // The dropped lines come with their numbers written one way (Normal), so the kept ones are compared so too: 0.50 is 0.5.
        if (gone.Count > 0)
            foreach (var r in m.Passthrough)
                r.Lines.RemoveAll(l => l.TrimStart() is var s && (s.StartsWith("GROUP", StringComparison.Ordinal) || s.StartsWith("PUNCHINGSHEAR", StringComparison.Ordinal)) && gone.Contains(Normal(s)));
    }

    /// <summary>The link lines the Engine's linear values make: its type, an active direction, a stiffness or damping.</summary>
    // A nonlinear link's effective stiffness and damping are on its direction's line as ETABS writes it, DOF "U1" KE 10000
    // CE 2 (PropertyDefs.LinksForEtabs, PR 787 of 2026-12-14; a friction isolator's U1 adds NONLIN "Yes" K): the same values, so the same link.
    static readonly Regex LinkWords = new(@"^LINKPROP ""[^""]*"" (TYPE ""[^""]*""|DOF ""[UR][123]""( KE \S+)?( CE \S+)?( NONLIN ""Yes"" K \S+)?|[UR][123](STIFF|DAMP) \S+( [UR][123](STIFF|DAMP) \S+)*)$", RegexOptions.CultureInvariant);

    static readonly string[] LinkDofNames = ["U1", "U2", "U3", "R1", "R2", "R3"];

    static string[] PatternTypes => EdbModel.Writer.PatternTypes;

    /// <summary>The file's model, read without the program, as the Engine opens it.</summary>
    public static StructuralModel Open(string path)
    {
        var file = ProgramFile.Read(path);
        var model = EdbModel.Read(file);
        model.Target = file.Program.StartsWith("SAFE", StringComparison.Ordinal) ? "safe" : "etabs";
        // The cases set not to run (field 58 of each case: run-flags R01), so a save compares like with like. SAFE's
        // case record keeps the flag in the same field (Ahmed's SAFE 22.7 file 2: Case-1 to Case-3 at 0, 2026-12-17).
        var records = ProgramModel.Open(file);
        TakeNotRun(model, records);
        TakeColumnBars(model, records);
        TakeMaterialValues(model, records);
        TakeAutoSelect(model, records);
        if (HoldsSlabRebar(file)) TakeSlabRebars(model, records);
        TakeSafeCodeFactors(model, records);
        if (HoldsGauges(file)) TakeGauges(model, records);
        TakeTargets(model, records);
        if (file.Program.StartsWith("ETABS", StringComparison.Ordinal)) TakeAllGroup(model, records); // ETABS itself
        TakeGroupColours(model, records);
        EtabsFunctionRecords.IntoModel(model, records);
        TakePanels(model, records);
        TakeConnection(model, records);
        TakeJoistCode(model, records); // DesignCodes.cs
        // What SAFE's own forms set and its text has no line for: without it, saving a file opened here took an area spring's
        // nonlinear option and a slab's orthotropic thicknesses out of it (Model-A 061520, 2026-12-23).
        EdbSafeValues.Take(model, records);
        EdbObjectIds.Keep(path, records);
        return model;
    }

    /// <summary>Puts the file's cases set not to run (field 58 of each case record) into the model read from it; a case
    /// the model does not list (SAFE's hidden ~LLRF) is left out.</summary>
    public static void TakeNotRun(StructuralModel model, ProgramModel records)
    {
        var have = RunCases.List(model).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        RunCases.SetNotRun(model, EdbEdits.CasesNotRun(records).Where(have.Contains));
    }

    /// <summary>Writes <paramref name="target"/> into a copy of <paramref name="source"/> at <paramref name="output"/>
    /// (which may be the source itself). Nothing is written unless every difference is one the writer makes and the
    /// file read back gives the target's model. <paramref name="shapes"/>: another file the same program version saved,
    /// where a record the source has none of is copied from (a new model saved into the program's own generic file once
    /// that file's own objects are deleted: the file before the delete, Ehab 2026-12-07).</summary>
    public static Result Save(string source, StructuralModel target, string output, byte[]? shapes = null)
    {
        var r = SaveInto(source, target, output, shapes);
        if (shapes is null && BlankFiles.Firsts(source, r.Refused) is { } firsts && SaveInto(source, target, output, firsts) is { Refused.Count: 0 } again) r = again;
        // SAFE's file is a .FDB: what is not written says the file the engineer has.
        return source.EndsWith(".fdb", StringComparison.OrdinalIgnoreCase) ? r with { Refused = [.. r.Refused.Select(x => x.Replace("the .EDB", "the .FDB", StringComparison.Ordinal))] } : r;
    }

    static Result SaveInto(string source, StructuralModel target, string output, byte[]? shapes)
    {
        var file = ProgramFile.Read(source);
        if (!EdbEdits.Writes(file.Program))
            return new Result(false, [], [$"{file.Program.Trim()}'s own file is not written by the Engine until {file.Program.Trim()}'s own saves of single changes prove each edit"]);
        // A definition of SAFE's renamed while something uses it: in place, before the rest (EdbSave.SafeRenames.cs).
        return file.Program.StartsWith("SAFE", StringComparison.Ordinal) && (SafeVersions.Is20(file) || Safe227Records.Is(file.Program, RecordCoverage.FormatVersion(file)))
            ? SaveWithRenames(file, target, output, shapes) : Save(file, target, output, shapes, [], source: source);
    }

    /// <summary>Depth, width and thicknesses of each frame section the file has, of its library too.</summary>
    static Dictionary<string, double[]> SectionSizes(ProgramFile file) =>
        (ProgramModel.Open(file).Section(2).Field("FrameSections")?.Items ?? []).Where(f => f.Field("Shape")?.Number == 1 && f.Items is { Count: > 15 })
            .GroupBy(f => f.Field("Name")!.Text).ToDictionary(g => g.Key, g => new[] { 12, 13, 14, 15 }.Select(at => g.First().Items![at].Double).ToArray());

    /// <summary>The save of a file already read. <paramref name="inPlace"/>: SAFE's definitions renamed in it already.
    /// <paramref name="source"/>: the file's path, given for ETABS, whose own renames read it again. <paramref name="settled"/>: given for
    /// the second half of a save (EdbSave.DrawnAssigns.cs), the differences its first half found to be the program's own.</summary>
    static Result Save(ProgramFile file, StructuralModel target, string output, byte[]? shapes, IReadOnlyList<SafeRename> inPlace, (string Text, EdbModel.ObjectNames Names)? read = null, string source = "", IReadOnlySet<string>? settled = null)
    {
        var (text, names) = read ?? EdbModel.E2kWithNames(file);
        var before = E2kReader.Read(text);
        EdbModel.PutAssignRows(file, before);
        TakeColumnBars(before, names.ColumnBars);
        var safe20 = SafeVersions.Is20(file);
        var safe227 = Safe227Records.Is(file.Program, RecordCoverage.FormatVersion(file));
        if (HoldsSlabRebar(file)) TakeSlabRebars(before, ProgramModel.Open(file));
        if (file.Program.StartsWith("SAFE", StringComparison.Ordinal)) TakeSafeCodeFactors(before, ProgramModel.Open(file));
        if (HoldsGauges(file)) TakeGauges(before, ProgramModel.Open(file));
        if (file.Program.StartsWith("ETABS", StringComparison.Ordinal)) NameByMaterial(target); // ETABS itself
        if (file.Program.StartsWith("ETABS", StringComparison.Ordinal) && ProgramModel.Open(file) is var own) { TakeJoistCode(before, own); TakeTargets(before, own); TakeAllGroup(before, own); TakeMadeHinges(before, target, own); } // ETABS itself
        if (HoldsCodeFunctions(before)) EtabsFunctionRecords.IntoModel(before, ProgramModel.Open(file));
        if (HoldsPanels(file)) TakePanels(before, ProgramModel.Open(file));
        if (source.Length > 0) DesignKept.Read(before, source, placelessOnly: true); // the file has them already: no change, and nothing to say again
        if (file.Program.StartsWith("ETABS", StringComparison.Ordinal)) // ETABS itself
        {
            // The shapes no save shows go in as sections the file can hold (FrameStandIns.cs, 2026-12-30).
            FrameStandIns.Composites(target, EdbEdits.HoldsCompositeTemplate(ProgramModel.Open(file)));
            FrameStandIns.AsMadeIn(before, target);
            CutSectionMaterials(before, target);
            if (target.FrameSections.Exists(f => FrameStandIns.GoesIn(target, f)))
            {
                var no = new List<string>();
                var made = FrameStandIns.Into(target, SectionSizes(file), no);
                if (no.Count > 0) return new Result(false, [], no);
                var r = Save(file, made, output, shapes, inPlace, (text, names), source, settled);
                if (r.Saved is not null) DesignKept.ShapesBack(r.Saved);
                return r with { Edits = [.. r.Edits.Select(e => FrameStandIns.Said(target, e))] };
            }
            DesignKept.IntoLog(target);
        }
        if (SaveTowers(file, source, before, target, output, shapes) is { } towersFirst) return towersFirst; // EdbSave.Towers.cs
        if (SaveRenamed(file, source, before, target, output, shapes) is { } renamedFirst) return renamedFirst; // EdbSave.DefinitionRenames.cs
        if (SaveUndeformed(file, source, before, target, output, shapes) is { } movedFirst) return movedFirst; // EdbUndeformed.cs
        SlabDefs.TendonsFollowStories(target, SlabDefs.StoryLevels(before)); // a model whose stories were moved by an older Engine
        OutputStationsToText(target);
        OpenWindToText(target);
        foreach (var a in target.LineAssigns.Where(a => a.Tables?.ContainsKey(MomentBeam.Table) == true)) MomentBeam.PutWords(a);
        AreaLocalAxesToText(target);
        AssignRowsToText(target); // EdbSave.AssignWords.cs
        var refused = new List<string>();
        var edits = inPlace.Select(r => r.What).ToList();
        // What the text file has no place for (rows of ETABS's own definition tables, SAP2000/SAFE extras) is not in the
        // read-back comparison, so a change to it is refused here rather than left out unsaid.
        // A function of a code or a generated time history goes to the file as ETABS's own (batch I): its lines first.
        CodeFunctions(target);
        if (file.Program.StartsWith("ETABS", StringComparison.Ordinal)) GroupUsesToText(target); // EdbSave.GroupUses.cs
        CutWords(target);
        WatchedJointsGone(target);
        PunchingDefaults(target); // EdbSave.Punching.cs
        if (safe20 || safe227) SafeTemperatures(target);
        SpliceWords(target);
        OptionWords(target);
        NumbersAsInFile(before, target); // EdbSave.NamedSets.cs
        TableSetWords(target);
        if (file.Program.StartsWith("SAFE", StringComparison.Ordinal)) SafeTables.IntoModel(target);
        if (safe20 || safe227) Safe20OptionWords(file, before, target); // EdbSave.Safe20Preferences.cs
        var preferenceRows = file.Program.StartsWith("ETABS", StringComparison.Ordinal) ? PreferenceRows(before, target) : []; // ETABS itself, DesignPreferences.cs
        RunOptionWords(file, before, target); // EdbSave.RunOptions.cs
        LlrfWords(target);
        AutoSelectLines(before, target); // EdbSave.AutoSelect.cs
        LayerLines(target);
        target.ShellSections.ForEach(PropertyDefs.OwnWords);
        TrapezoidLines(before, target);
        ConnectionHeld(file, before, target);
        PipeWalls(target);
        Safe20CircleBars(before, target);
        StartSections(file, before, target); // EdbSave.StartSections.cs
        SafeShapeRebar(before, target, safe20 || safe227); // EdbSave.SafeShapes.cs
        NonprismaticLines(before, target);
        OnceInGroups(target);
        VerticalBracesAsColumns(before, target);
        // A notional pattern's row (Auto Notional Loads) goes on the pattern's line, as ETABS's .e2k says it (J02).
        NotionalWords(target);
        MaterialDampingWords(target);
        MaterialFormWords(target);
        ProgramCurves(file, target);
        NotionalFormWords(target);
        UnitModifiers(target);
        RowPatterns(target);
        HingesInFile(file, before, target);
        LoadSetLines(target);
        var wallReverses = WallReverses(file, before, target, names); // Reverse Wall Local 3 Axis (G03, E6)
        refused.AddRange(TableRowRefusals(before, target, safe20 || safe227));
        refused.AddRange(GeometryRefusals(before, UnderFileNames(before, target)));
        // Joint constraints and moving loads are SAP2000's own (kept while the model was made for it): no ETABS input.
        static string EtabsExtras(StructuralModel m) => System.Text.Json.JsonSerializer.Serialize(m.Extras?.Strips ?? []);
        if (EtabsExtras(before) != EtabsExtras(target)) refused.Add("a change to program extras is not written into the .EDB by the Engine yet");
        refused.AddRange(ObjectTableRefusals(before, target));
        refused.AddRange(KeptExtraRefusals(before, target)); // slab rebar, SAP2000's own objects (EdbSave.KeptExtras.cs)
        // ETABS keeps every new wall with joints added where restraints are: one the Engine gave "No" is written "Yes", as each of
        // the 481 walls of Ahmed's run copy is. A wall the file has keeps the word it is given (AS1a's W3 says No), and one drawn
        // again under its label keeps the file's. SAFE's walls have no such switch that we know.
        // Also under a label the file's own wall has until a relabel in the same save (W19 of Model-A 062530, SAFE 22.7, 2026-12-23).
        foreach (var a in target.AreaAssigns.Where(a => target.Areas.Find(x => x.Label == a.Label)?.Kind == AreaKind.Wall))
            foreach (var l in a.Extra)
                for (var i = 0; i + 1 < l.Count; i += 2)
                    if (l[i] == "ADDRESTRAINT" && !(!safe20 && !safe227 && SameWall(a))) l[i + 1] = FileWord(a);
        bool SameWall(AreaAssign a) => before.AreaOn(a.Label, a.Story) is not null
            && before.Areas.Find(x => x.Label == a.Label) is { } was && target.Areas.Find(x => x.Label == a.Label) is { } now
            && was.PointNames.SequenceEqual(now.PointNames) && was.StoriesBelow.SequenceEqual(now.StoriesBelow);
        string FileWord(AreaAssign a) => Text(before.AreaOn(a.Label, a.Story)?.Extra ?? [], "ADDRESTRAINT") is { } word && !SaysYes(word) ? "\"No\"" : "\"Yes\"";
        // Stories renamed in place: the rest of the plan sees the Engine's model under the file's story names, and the
        // renames go last (the read-back is still compared with the Engine's own model).
        var renamed = StoryRenames(before, target);
        var planned = target;
        if (renamed.Count > 0 && Towers.Several(target)) Towers.RenameStories(planned = Clone(target), renamed.ToDictionary(r => r.To, r => r.From)); // the text's own lines have the plain names
        else if (renamed.Count > 0)
        {
            var renamedText = E2kWriter.Write(target);
            foreach (var (from, to) in renamed) renamedText = ChangeWords(renamedText, to, (t, k) => MaybeStory(t, k) ? "\u0001" + from : null);
            planned = WithTables(E2kReader.Read(renamedText.Replace("\u0001", "")), target);
        }
        // Stories deleted with their structure kept: the file's own model is read as after them, and they go first (EdbSave.KeptStories.cs).
        var keptStories = KeptStories(before, planned, names);
        // Pier and spandrel labels renamed in place, the same way (EdbSave.Labels.cs).
        var labelRenames = PierSpandrelRenames(before, target);
        if (labelRenames.Count > 0) planned = WithTables(E2kReader.Read(WithFileLabels(E2kWriter.Write(planned), labelRenames)), target);
        // A plan point moved in SAFE 20.1 (Edit > Move of a beam's end: safe20-edits5/01, Ehab 2026-12-06): SAFE renames the
        // point to the next number and the beam's bay to the next label, and may give the old point name to the next point
        // drawn (its save 04). The Engine sees a beam deleted and another drawn, one end shared. The file's own model is
        // read as after the move (the point and beam under their new names, the point at its new place) and the move
        // goes first. Only a point that one beam alone uses is moved so.
        var pointMoves = new List<(string From, string To, double X, double Y, string Beam, string NewBeam)>();
        var columnMoves = new List<(string Column, string Brace, string From, string To, double X, double Y, string Story, string Unique)>();
        if (file.Program.StartsWith("SAFE", StringComparison.Ordinal))
        {
            var usedNow = planned.Lines.SelectMany(l => new[] { l.PointI, l.PointJ }).Concat(planned.Areas.SelectMany(a => a.PointNames)).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            var usedWas = before.Lines.SelectMany(l => new[] { l.PointI, l.PointJ }).Concat(before.Areas.SelectMany(a => a.PointNames)).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            foreach (var o in before.Lines.Where(l => planned.Lines.All(n => n.Label != l.Label)))
                foreach (var n in planned.Lines.Where(n => before.Lines.All(w => w.Label != n.Label) && n.Kind == o.Kind))
                {
                    var (keep, gone, come) = o.PointI == n.PointI ? (o.PointI, o.PointJ, n.PointJ) : o.PointJ == n.PointJ ? (o.PointJ, o.PointI, n.PointI) : ("", "", "");
                    if (keep == "" || gone == come || before.Point(come) is not null || pointMoves.Any(m => m.From == gone)) continue;
                    if (usedWas.GetValueOrDefault(gone) != 1 || usedNow.GetValueOrDefault(come) != 1 || planned.Point(come) is not { } at) continue;
                    if (planned.LineAssigns.Where(x => x.Label == n.Label).Select(x => x.Story).OrderBy(x => x).SequenceEqual(before.LineAssigns.Where(x => x.Label == o.Label).Select(x => x.Story).OrderBy(x => x)) is false) continue;
                    pointMoves.Add((gone, come, at.X, at.Y, o.Label, n.Label));
                }
            // A beam's end moved to a new plan point under its own label (align_joints, reshape_object's beam end: the SAFE
            // every-option rerun on Ehab's SAFE 20.1 RC-PN, 7 refusals, Ahmed 2026-12-17): the same plan point move SAFE 20.1
            // saved (safe20-edits5/01: the point record renamed and put at its new place, its joints and the beam's curve,
            // length and axes with it), with the beam's label kept as the Engine has it instead of SAFE's next one.
            foreach (var n in planned.Lines.Where(l => l.Kind == LineKind.Beam && l.StoriesBelowI == 0))
            {
                if (before.Line(n.Label) is not { Kind: LineKind.Beam, StoriesBelowI: 0 } o || (o.PointI == n.PointI) == (o.PointJ == n.PointJ)) continue;
                var (gone, come) = o.PointI == n.PointI ? (o.PointJ, n.PointJ) : (o.PointI, n.PointI);
                if (before.Point(come) is not null || pointMoves.Any(m => m.From == gone || m.To == come)) continue;
                if (usedWas.GetValueOrDefault(gone) != 1 || usedNow.GetValueOrDefault(come) != 1 || planned.Point(come) is not { } at) continue;
                if (!planned.LineAssigns.Where(x => x.Label == n.Label).Select(x => x.Story).OrderBy(x => x).SequenceEqual(before.LineAssigns.Where(x => x.Label == o.Label).Select(x => x.Story).OrderBy(x => x))) continue;
                pointMoves.Add((gone, come, at.X, at.Y, o.Label, n.Label));
            }
            // A column's top moved in plan (safe20-edits4/12, rerun for Ehab's friend 2026-12-06): SAFE puts the top joint on a
            // new plan point and makes the column a brace from the old point to the new one, under the next brace label.
            // The Engine sees the column deleted and a brace drawn: the file's model is read as after the move.
            foreach (var o in before.Lines.Where(l => l.Kind == LineKind.Column && l.PointI == l.PointJ && planned.Lines.All(n => n.Label != l.Label)))
                foreach (var n in planned.Lines.Where(n => n.Kind == LineKind.Brace && n.PointI == o.PointI && n.PointJ != o.PointI && before.Lines.All(w => w.Label != n.Label)))
                {
                    if (before.Point(n.PointJ) is not null || usedNow.GetValueOrDefault(n.PointJ) != 1 || planned.Point(n.PointJ) is not { } at) continue;
                    if (columnMoves.Any(m => m.Column == o.Label || m.Brace == n.Label)) continue;
                    var stories = before.LineAssigns.Where(x => x.Label == o.Label).Select(x => x.Story).ToList();
                    if (stories.Count != 1 || !planned.LineAssigns.Where(x => x.Label == n.Label).Select(x => x.Story).SequenceEqual(stories)) continue;
                    if (!names.Frames.TryGetValue((o.Label, stories[0]), out var unique)) continue;
                    columnMoves.Add((o.Label, n.Label, o.PointI, n.PointJ, at.X, at.Y, stories[0], unique));
                }
            if (pointMoves.Count + columnMoves.Count > 0)
            {
                var movedText = E2kWriter.Write(before);
                var storyNames = before.Stories.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
                foreach (var (from, to, x, y, beam, newBeam) in pointMoves)
                {
                    var was = before.Point(from)!;
                    movedText = System.Text.RegularExpressions.Regex.Replace(movedText, @"^(\s*POINT\s+)""" + System.Text.RegularExpressions.Regex.Escape(from) + @"""\s.*$",
                        m => $"{m.Groups[1].Value}\"{to}\"  {E2kText.Number(x)}  {E2kText.Number(y)}" + (was.Below != 0 ? $"  {E2kText.Number(was.Below)}" : ""), System.Text.RegularExpressions.RegexOptions.Multiline);
                    movedText = RenameFrameInText(RenamePointInText(movedText, from, to), beam, newBeam, storyNames);
                    foreach (var key in names.Joints.Keys.Where(k => k.Point == from).ToList()) { names.Joints[(to, key.Story)] = names.Joints[key]; names.Joints.Remove(key); }
                    foreach (var key in names.Frames.Keys.Where(k => k.Label == beam && beam != newBeam).ToList()) { names.Frames[(newBeam, key.Story)] = names.Frames[key]; names.Frames.Remove(key); }
                }
                foreach (var (col, brace, from, to, x, y, story, _) in columnMoves)
                {
                    movedText = System.Text.RegularExpressions.Regex.Replace(movedText, @"^(\s*LINE\s+)""" + System.Text.RegularExpressions.Regex.Escape(col) + @"""\s+COLUMN\s+""" + System.Text.RegularExpressions.Regex.Escape(from) + @"""\s+""" + System.Text.RegularExpressions.Regex.Escape(from) + @"""(.*)$",
                        m => $"{m.Groups[1].Value}\"{col}\"  BRACE  \"{from}\"  \"{to}\"{m.Groups[2].Value}", System.Text.RegularExpressions.RegexOptions.Multiline);
                    movedText = System.Text.RegularExpressions.Regex.Replace(movedText, @"^(\s*POINT\s+)""" + System.Text.RegularExpressions.Regex.Escape(from) + @"""\s.*$",
                        m => m.Value + "\n" + $"{m.Groups[1].Value}\"{to}\"  {E2kText.Number(x)}  {E2kText.Number(y)}", System.Text.RegularExpressions.RegexOptions.Multiline);
                    movedText = RenamePointInText(movedText, from, to, story);
                    movedText = RenameFrameInText(movedText, col, brace, storyNames);
                    if (names.Joints.Remove((from, story), out var joint)) names.Joints[(to, story)] = joint;
                    if (names.Frames.Remove((col, story), out var frame)) names.Frames[(brace, story)] = frame;
                }
                before = WithTables(E2kReader.Read(movedText), before);
            }
        }
        // A plan line of beams whose one end the Engine moved to another plan point, the label kept (reshape_object,
        // align_joints: every Engine command on 00-base wrote nothing, 2026-12-06): each beam's end goes onto the joint at
        // that point on its story (added first where the file has none), as ETABS 23.2's ChangeConnectivity saved it
        // (joint-moves M03), and the bay keeps its label. The rest of the plan sees the file's model with the line moved.
        var endMoves = new List<(string Label, int End, string Point, List<string> Stories)>();
        var endPointsNew = new HashSet<string>(StringComparer.Ordinal);
        if (safe20 || safe227 || !file.Program.StartsWith("SAFE", StringComparison.Ordinal))
        {
            // Not a beam the Engine relabelled (Auto Relabel All): its label on another of the file's beams that shares an end
            // is no move, and the file's beam stands whole under another label (every-command rerun on the run copy
            // 2026-12-15: B82 on 7-5 became B45 and the file's B38 on 1-5 became B82, read as B82's end moved to 1).
            var relabelled = RelabelledBeams(before, planned);
            foreach (var n in planned.Lines.Where(l => l.Kind == LineKind.Beam && l.StoriesBelowI == 0 && !relabelled.Contains(l.Label)))
                if (before.Line(n.Label) is { Kind: LineKind.Beam, StoriesBelowI: 0 } w && (w.PointI == n.PointI) != (w.PointJ == n.PointJ)
                    && names.Frames.Keys.Where(k => k.Label == n.Label).Select(k => k.Story).ToList() is { Count: > 0 } stories
                    && stories.All(st => planned.LineOn(n.Label, st) is not null))
                    endMoves.Add((n.Label, w.PointI == n.PointI ? 1 : 0, w.PointI == n.PointI ? n.PointJ : n.PointI, stories));
            // Both ends moved (moves put back, or a beam aligned at each end): one end after the other, SAFE 20.1 only (Ahmed 2026-12-23).
            if (safe20 || safe227)
                foreach (var n in planned.Lines.Where(l => l.Kind == LineKind.Beam && l.StoriesBelowI == 0 && !relabelled.Contains(l.Label)))
                    if (before.Line(n.Label) is { Kind: LineKind.Beam, StoriesBelowI: 0 } w && w.PointI != n.PointI && w.PointJ != n.PointJ && w.PointI != n.PointJ && w.PointJ != n.PointI
                        // Both ends on another level is another beam that has the label now (Auto Relabel All undone after a save, the
                        // file's B37 a mezzanine beam: SAFE 22.7 command test, 2026-12-23): the file's goes and the Engine's is drawn.
                        && before.Point(w.PointI)?.Below == planned.Point(n.PointI)?.Below && before.Point(w.PointJ)?.Below == planned.Point(n.PointJ)?.Below
                        && names.Frames.Keys.Where(k => k.Label == n.Label).Select(k => k.Story).ToList() is { Count: > 0 } stories
                        && stories.All(st => planned.LineOn(n.Label, st) is not null))
                    { endMoves.Add((n.Label, 0, n.PointI, stories)); endMoves.Add((n.Label, 1, n.PointJ, stories)); }
            endMoves.AddRange(ReversedEndMoves(before, planned, names, relabelled, endMoves.Select(m => m.Label)));
            if (endMoves.Count > 0)
            {
                var movedText = E2kWriter.Write(before);
                var endsNow = new Dictionary<string, (string I, string J)>(StringComparer.Ordinal);
                foreach (var (label, end, point, _) in endMoves)
                {
                    var (wi, wj) = endsNow.TryGetValue(label, out var moved) ? moved : (before.Line(label)!.PointI, before.Line(label)!.PointJ);
                    var (pi, pj) = endsNow[label] = end == 0 ? (point, wj) : (wi, point);
                    movedText = Regex.Replace(movedText, @"^(\s*LINE\s+)""" + Regex.Escape(label) + @"""(\s+BEAM\s+)""[^""]*""(\s+)""[^""]*""", m => $"{m.Groups[1].Value}\"{label}\"{m.Groups[2].Value}\"{pi}\"{m.Groups[3].Value}\"{pj}\"", RegexOptions.Multiline);
                    if (before.Point(point) is null) endPointsNew.Add(point);
                    if (before.Point(point) is null && planned.Point(point) is { } np && Regex.Match(movedText, @"^\s*POINT\s+"".*$", RegexOptions.Multiline) is { Success: true } first)
                        movedText = movedText.Insert(first.Index + first.Length, $"\n  POINT  \"{point}\"  {E2kText.Number(np.X)}  {E2kText.Number(np.Y)}" + (np.Below != 0 ? $"  {E2kText.Number(np.Below)}" : ""));
                }
                before = WithTables(E2kReader.Read(movedText), before);
            }
        }
        var takenNames = TakenPointNames(before, planned, names); // EdbSave.LoneJoints.cs
        // Line springs renamed: the file's model is read as after the rename, which goes first (EdbSave.SpringDeletes.cs).
        var springRenames = safe20 || safe227 ? LineSpringRenames(before, planned) : [];
        if (springRenames.Count > 0) before = WithTables(E2kReader.Read(WithLineSprings(E2kWriter.Write(before), springRenames)), before);
        // A story's joint moved with the wall corner, beams and column top on it (G02b, ETABS 23.2 Ultimate 2026-12-14).
        var storyJointMoves = new List<StoryJointMove>();
        if (safe227 || !file.Program.StartsWith("SAFE", StringComparison.Ordinal)) (before, storyJointMoves) = StoryJointMoves(before, planned, names);
        // Beams reversed (reverse_frames, Edit > Edit Frames > Reverse Frame Connectivity): the file's own model is read as
        // after the reverse, and the reverses go first (EdbEdits.ReverseFrame, ETABS 23.2's saves X01 and X02).
        var reverses = Reverses(file, before, planned, names, refused);
        if (reverses.Count > 0)
        {
            var reversedText = E2kWriter.Write(before);
            foreach (var r in reverses)
            {
                // Its hinges stay where they are along it: each relative distance x becomes 1 - x (ModelOps.Reverse).
                reversedText = Regex.Replace(reversedText, @"^(\s*HINGEASSIGN\s+""" + Regex.Escape(r.From) + @"""\s+""" + Regex.Escape(r.Story) + @"""\s.*?\bRDISTANCE\s+)(\S+)",
                    m => m.Groups[1].Value + (double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? E2kText.Number(1 - x) : m.Groups[2].Value), RegexOptions.Multiline);
                string Connect(string label, string from, string to) => @"^(\s*LINE\s+)""" + Regex.Escape(label) + @"""(\s+BEAM\s+)""" + Regex.Escape(from) + @"""(\s+)""" + Regex.Escape(to) + @"""(.*)$";
                if (r.From == r.To)
                    reversedText = Regex.Replace(reversedText, Connect(r.From, r.PointI, r.PointJ),
                        m => $"{m.Groups[1].Value}\"{r.From}\"{m.Groups[2].Value}\"{r.PointJ}\"{m.Groups[3].Value}\"{r.PointI}\"{m.Groups[4].Value}", RegexOptions.Multiline);
                else
                {
                    // Another story's beam keeps the bay (X02): the reversed one is a line of its own under the Engine's label.
                    if (!Regex.IsMatch(reversedText, Connect(r.To, r.PointJ, r.PointI), RegexOptions.Multiline)) reversedText = Regex.Replace(reversedText, Connect(r.From, r.PointI, r.PointJ),
                        m => m.Value + "\n" + $"  LINE  \"{r.To}\"  BEAM  \"{r.PointJ}\"  \"{r.PointI}\"  0", RegexOptions.Multiline);
                    reversedText = Regex.Replace(reversedText, @"""" + Regex.Escape(r.From) + @"""(\s+)""" + Regex.Escape(r.Story) + @"""", m => $"\"{r.To}\"{m.Groups[1].Value}\"{r.Story}\"");
                    names.Frames[(r.To, r.Story)] = names.Frames[(r.From, r.Story)];
                    names.Frames.Remove((r.From, r.Story));
                    // The further frames on its line go with it (reverse_frames after add_dxf_model on 00-base, 2026-12-23).
                    if (names.Seconds.Remove((r.From, r.Story), out var along)) names.Seconds[(r.To, r.Story)] = along;
                }
            }
            before = WithTables(E2kReader.Read(reversedText), before);
            foreach (var c in before.Curves ?? []) if (c.Kind == "line" && reverses.Any(r => r.To == c.Label && r.Story == c.Story)) EtabsObjects.Turn(c);
        }
        // Frames given a label of their own because a story deleted or inserted runs past them alone (EdbSave.LineSplits.cs).
        var lineSplits = LineSplits(before, planned, names);
        // A wall, slab or deck given no section, or an area that had none a section, goes by a label of the other kind.
        lineSplits.AddRange(NoSectionTurns(before, planned, names));
        // Frames and areas relabelled in place (relabel_objects, Edit > Auto Relabel All): the same objects under other
        // labels. The bays are renamed first and the rest of the plan sees the Engine's model under the file's labels.
        var (lineLabels, areaLabels) = LabelRenames(before, planned);
        // A relabel onto the label of an object the save deletes (replace_floors took F57 away, Auto Relabel gave F57 to
        // another floor: every-button rerun 2026-12-06): the deleted one's bay takes a stand-in label first, so no two bays
        // share a label before the delete.
        // Only an object the save deletes: one whose place (kind, corners, stories) the Engine's model no longer has. One
        // still there under a label the relabel did not match is left to the clash check (rerun 2026-12-06 11:05 UTC: a
        // floor that stayed got a stand-in label).
        var (lineKeys, areaKeys) = (planned.Lines.Select(l => LineKey(planned, l)).ToHashSet(StringComparer.Ordinal), planned.Areas.Select(a => AreaKey(planned, a)).ToHashSet(StringComparer.Ordinal));
        foreach (var (map, labels) in new[] {
            (lineLabels, before.Lines.Where(l => !lineKeys.Contains(LineKey(before, l))).Select(l => l.Label)),
            (areaLabels, before.Areas.Where(a => !areaKeys.Contains(AreaKey(before, a))).Select(a => a.Label)) })
        {
            var taken = labels.ToHashSet(StringComparer.Ordinal);
            foreach (var to in map.Values.Where(v => taken.Contains(v) && !map.ContainsKey(v)).ToList())
            {
                var t = "CPM~" + to; while (taken.Contains(t) || map.ContainsValue(t)) t += "~";
                map[to] = t;
            }
        }
        // A beam of the Engine's under the label of a file beam that is another one, both ends on other levels (Auto Relabel All
        // saved, then undone: the file's B37 is a mezzanine beam, SAFE 22.7 command test, 2026-12-23): the file's takes a
        // stand-in label and goes, and the Engine's is drawn new.
        if (safe20 || safe227)
            foreach (var n in planned.Lines.Where(l => l.Kind == LineKind.Beam && l.StoriesBelowI == 0 && !lineLabels.ContainsKey(l.Label) && !lineLabels.ContainsValue(l.Label)))
                if (before.Line(n.Label) is { Kind: LineKind.Beam, StoriesBelowI: 0 } w && w.PointI != n.PointI && w.PointJ != n.PointJ
                    && before.Point(w.PointI)?.Below != planned.Point(n.PointI)?.Below && before.Point(w.PointJ)?.Below != planned.Point(n.PointJ)?.Below && !lineKeys.Contains(LineKey(before, w)))
                    lineLabels[n.Label] = "CPM~gone~" + n.Label;
        // A brace or a sloping beam with an end at another joint (Draw > Reshape Object, 2027-01-01): the same way, the file's goes and the
        // Engine's is drawn new under its label.
        if (safe20 || safe227)
            foreach (var n in planned.Lines.Where(l => (l.Kind == LineKind.Brace || l.Kind == LineKind.Beam && l.StoriesBelowI != 0) && !lineLabels.ContainsKey(l.Label) && !lineLabels.ContainsValue(l.Label)))
                if (before.Line(n.Label) is { } w && w.Kind == n.Kind && (w.PointI != n.PointI || w.PointJ != n.PointJ || w.StoriesBelowI != n.StoriesBelowI) && !lineKeys.Contains(LineKey(before, w)))
                    lineLabels[n.Label] = "CPM~gone~" + n.Label;
        // The same for a wall or floor whose label now stands for one at another place, in a way no reshape writes (a wall divided
        // and Auto Relabel All in one save: W42 is another piece, the same test, 2026-12-23).
        // And in ETABS for a floor with more or fewer corners under its own label (edges split, then Auto Relabel All gave F3 back to it: line 752 of the full test
        // of 0.5.3, 2027-01-02): drawn new as the split alone is, under its next label.
        {
            foreach (var a in planned.Areas.Where(a => !areaLabels.ContainsKey(a.Label) && !areaLabels.ContainsValue(a.Label)))
                if (before.Areas.Find(x => x.Label == a.Label) is { } w && w.Kind == a.Kind && (safe20 || safe227 || w.Kind == AreaKind.Floor && w.PointNames.Count != a.PointNames.Count) && !areaKeys.Contains(AreaKey(before, w)) && Unreshapable(before, planned, w, a, true) && !SameCorners(w, a))
                    areaLabels[a.Label] = "CPM~gone~" + a.Label;
        }
        var clash = planned.Lines.Select(l => l.Label).Where(l => !lineLabels.ContainsValue(l) && lineLabels.ContainsKey(l))
            .Concat(planned.Areas.Select(a => a.Label).Where(l => !areaLabels.ContainsValue(l) && areaLabels.ContainsKey(l))).ToList();
        // A new object under a label the relabel took away (relabel_objects then a new wall W259 where W259 became W300,
        // every-button test 2026-12-06): it is planned under a stand-in label that no object has, and takes its own label
        // at the end, once the relabel has freed it.
        var (lineStandIns, areaStandIns) = (new Dictionary<string, string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal));
        string StandIn(string label, IEnumerable<string> taken) { var t = "CPM~" + label; while (taken.Contains(t)) t += "~"; return t; }
        foreach (var l in planned.Lines.Select(l => l.Label).Where(l => !lineLabels.ContainsValue(l) && lineLabels.ContainsKey(l)).Distinct().ToList())
            lineStandIns[l] = StandIn(l, before.Lines.Select(x => x.Label).Concat(planned.Lines.Select(x => x.Label)));
        foreach (var l in planned.Areas.Select(a => a.Label).Where(l => !areaLabels.ContainsValue(l) && areaLabels.ContainsKey(l)).Distinct().ToList())
            areaStandIns[l] = StandIn(l, before.Areas.Select(x => x.Label).Concat(planned.Areas.Select(x => x.Label)));
        if (lineLabels.Count + areaLabels.Count > 0)
        {
            planned = WithTables(E2kReader.Read(E2kWriter.Write(planned)), planned);
            if (lineStandIns.Count + areaStandIns.Count > 0) ModelOps.RenameLabels(planned, lineStandIns, areaStandIns);
            ModelOps.RenameLabels(planned, lineLabels.ToDictionary(x => x.Value, x => x.Key), areaLabels.ToDictionary(x => x.Value, x => x.Key));
        }
        var autos = new Dictionary<string, string>(StringComparer.Ordinal);
        // The frame sections ETABS computed (an outline of their own): a section the program only defaults (ConcBm and
        // ConcCol of a new model, which have no outline and the program's rough values) is never copied.
        var fileModel = new Lazy<ProgramModel>(() => ProgramModel.Open(file));
        var madeHere = new MadeInSave();
        var (madeAnew, sectionsBack) = SectionStandIns(before, planned, safe20 || safe227);
        var plan = Plan(before, planned, names with { Safe20 = safe20, Safe227 = safe227 }, refused, edits, autos, name => IsStartSection(name) || EdbEdits.HasOutline(fileModel.Value, name), madeHere);
        sectionsBack();
        SectionsInPlace(madeAnew, planned, plan, edits, refused);
        SectionChangePlan(before, planned, safe20 || safe227, madeAnew, file, plan, edits);
        refused.AddRange(AreaReshapes(before, planned, names, safe20 || safe227));
        AssignRowSteps(before, planned, names, madeHere, plan, edits, refused);
        // Analyze > Set Load Cases to Run: each case whose run flag changed (run-flags R01, R02; the every-command test on
        // 00-base wrote nothing for set_load_cases_to_run, 2026-12-06).
        var (offWas, offNow) = (EdbEdits.CasesNotRun(fileModel.Value), RunCases.NotRun(target));
        foreach (var c in target.LoadCases.Where(c => offWas.Contains(c.Name) != offNow.Contains(c.Name)))
        {
            var (name, run) = (c.Name, !offNow.Contains(c.Name));
            var first = c.Lines.Select(l => E2kText.Value(l, "LOADPAT")).FirstOrDefault(v => v is not null) is { } q ? E2kText.Unquote(q) : null;
            var what = $"load case {name}: {(run ? "run" : "do not run")}";
            plan.Add((what, e => e.SetRunCase(name, run, first)));
            edits.Add(what);
        }
        PanelEdgePlan(before, planned, file, names, plan, edits, refused);
        SlabRebarPlan(before, target, plan, edits, refused, safe20 || safe227);
        GaugePlan(before, planned, file, plan, edits, refused); // EdbSave.Gauges.cs
        PanelPlan(before, planned, file, plan, edits); // EdbSave.Panels.cs
        NotesPlan(planned, file, plan, edits, refused);
        MaterialRowsPlan(before, planned, file, plan, edits);
        AutoSelectPlan(planned, file, plan, edits, refused);
        RigidZonePlan(planned, file, plan, edits); // EdbSave.RigidZone.cs
        NewRigidZonesOff(before, target, plan);
        if (safe20 || safe227 || target.Target == ProgramOptions.Etabs) foreach (var step in EdbSafeValues.Plan(target, fileModel.Value, springRenames, beams: false)) { plan.Add(step); edits.Add(step.What); }
        foreach (var step in EdbSoil.Plan(target, fileModel.Value).Concat(EdbWorkPlanes.Plan(target, fileModel.Value)).Concat(EdbUndeformed.Plan(target, fileModel.Value))) { plan.Add(step); edits.Add(step.What); }
        SpandrelMultistoryPlan(before, target, plan, edits);
        if (lineLabels.Count + areaLabels.Count > 0) { plan.Insert(0, ($"relabel {lineLabels.Count} frames and {areaLabels.Count} areas", e => e.RenameLabels(lineLabels, areaLabels))); edits.Insert(0, $"relabel {lineLabels.Count} frames and {areaLabels.Count} areas"); }
        for (var i = takenNames.Count - 1; i >= 0; i--) { plan.Insert(0, takenNames[i]); edits.Insert(0, takenNames[i].What); }
        foreach (var (from, to) in springRenames) { plan.Insert(0, ($"rename line spring {from} to {to}", e => e.RenameLineSpring(from, to))); edits.Insert(0, $"rename line spring {from} to {to}"); }
        // The renames go last: every other step names the stories as the file still does (a story renamed and given
        // another height, a new model saved into the program's own generic file: Story1 3 m to L1 3.5 m, Ehab 2026-12-07).
        foreach (var (from, to) in renamed) { plan.Add(($"rename story {from} to {to}", e => e.RenameStory(from, to))); edits.Add($"rename story {from} to {to}"); }
        UniqueNameSteps(target, names, (what, step) => { plan.Add((what, step)); edits.Add(what); }); // EdbSave.ObjectNames.cs
        // The beams' overwrites after them: a beam is found by the label and story it has in the end.
        if (safe20 || safe227) foreach (var step in EdbSafeValues.Plan(target, fileModel.Value, springRenames, beams: true)) { plan.Add(step); edits.Add(step.What); }
        foreach (var step in LabelRenameSteps(labelRenames).Reverse()) { plan.Insert(0, step); edits.Insert(0, step.What); }
        foreach (var (col, brace, _, to, x, y, story, unique) in Enumerable.Reverse(columnMoves))
        {
            var what = $"move column {col} top at {story} to {N(x)} {N(y)} as point {to}, now brace {brace}";
            plan.Insert(0, (what, e => e.Safe20MoveColumnTop(unique, to, x, y, brace)));
            edits.Insert(0, what);
        }
        foreach (var (from, to, x, y, beam, newBeam) in Enumerable.Reverse(pointMoves))
        {
            var what = beam == newBeam ? $"move point {from} to {N(x)} {N(y)} as {to}, beam {beam} keeps its label" : $"move point {from} to {N(x)} {N(y)} as {to}, beam {beam} relabelled {newBeam}";
            Action<EdbEdits> move = beam == newBeam ? e => e.Safe20MovePoint(from, to, x, y)
                : e => { e.Safe20MovePoint(from, to, x, y); e.RenameLabels(new Dictionary<string, string> { [beam] = newBeam }, new Dictionary<string, string>()); };
            plan.Insert(0, (what, move));
            edits.Insert(0, what);
        }
        foreach (var m in Enumerable.Reverse(storyJointMoves))
        {
            var what = $"move joint {m.From} at {m.Story} to {N(m.X)} {N(m.Y)} as point {m.To} with {string.Join(", ", m.Frames.Select(f => f.Key + " -> " + f.Value).Concat(m.Walls))}";
            var labels = m.Frames.ToDictionary(f => names.Frames[(f.Value, m.Story)], f => f.Value);
            plan.Insert(0, (what, e => e.MoveStoryJoint(m.Joint, m.X, m.Y, m.To, labels, m.Walls[0])));
            edits.Insert(0, what);
        }
        foreach (var (label, fileEnd, point, stories) in Enumerable.Reverse(endMoves))
        {
            // A beam also reversed is reversed first (the reverses go first), so its end is the other one by then.
            var end = reverses.Any(r => r.From == label && r.To == label) ? 1 - fileEnd : fileEnd;
            var what = $"move end {(end == 0 ? "I" : "J")} of plan line {label} to point {point}";
            var at = planned.Point(point)!;
            var beams = stories.Select(st => (Frame: names.Frames[(label, st)], Story: st)).ToList();
            plan.Insert(0, (what, e =>
            {
                var list = new List<(string, string)>();
                foreach (var (frame, st) in beams)
                {
                    // The story's level as the file has it by now: these moves go before the story heights, so a top story
                    // raised in the same save is still at its old one (40 commands of the run copy in one save, 2026-12-23).
                    var z = e.LevelOf(st) ?? planned.Elevation(planned.StoryIndex(st));
                    var j = names.Joints.GetValueOrDefault((point, st)) ?? e.JointAt(at.X, at.Y, z, at.Below);
                    if (j is null) { e.NewPointName = endPointsNew.Contains(point) ? point : null; j = e.AddJoint(at.X, at.Y, z, dz: at.Below); e.NewPointName = null; }
                    list.Add((frame, j));
                }
                e.ReconnectBayEnd(list, end);
            }));
            edits.Insert(0, what);
        }
        foreach (var r in Enumerable.Reverse(reverses))
        {
            var what = $"reverse beam {r.To} at {r.Story} (joint {r.PointJ} to {r.PointI})";
            var unique = names.Frames[(r.To, r.Story)];
            var seconds = names.Seconds.GetValueOrDefault((r.To, r.Story));
            if (seconds is not null) what += ", with the second frame on it" + NotProvenMark;
            plan.Insert(0, (what, e => { e.NewLabel = r.To; e.ReverseFrame(unique, seconds); e.NewLabel = null; }));
            edits.Insert(0, what);
        }
        WallReversePlan(wallReverses, plan, edits);
        foreach (var (what, step) in Enumerable.Reverse(lineSplits)) { plan.Insert(0, (what, step)); edits.Insert(0, what); }
        if (lineStandIns.Count + areaStandIns.Count > 0)
        {
            var (ls, ars) = (lineStandIns.ToDictionary(x => x.Value, x => x.Key), areaStandIns.ToDictionary(x => x.Value, x => x.Key));
            plan.Add(($"label {ls.Count + ars.Count} new objects with the labels the relabel freed", e => e.RenameLabels(ls, ars)));
            edits.Add($"label {ls.Count + ars.Count} new objects with the labels the relabel freed");
        }
        foreach (var (what, step) in Enumerable.Reverse(keptStories)) { plan.Insert(0, (what, step)); edits.Insert(0, what); }
        // SAFE's .FDB takes only the edits proven on SAFE's own files: each written into the 12 SAFE 23.01 project
        // files and SAFE 22.7's and 23.1's own saves (colleague's field test, 2026-12-05), read back as the change and
        // every section written back byte for byte (Ahmed 2026-12-06). Any other step is refused by name.
        // SAFE 20.1's own file (format 19.16) takes only the steps SAFE 20.1 itself opened (Ehab 2026-12-06): it closed
        // at once on ETABS 23.2's combination and spring records, which are now written as SAFE 20.1 saves them.
        if (file.Program.StartsWith("SAFE", StringComparison.Ordinal))
        {
            // safe20: SAFE 20.1 (format 19.16), set at the top
            foreach (var (what, _) in plan.Where(x => !(safe20 ? SafeVersions.Unchecked(file) || Safe20Writes(x.What) || Safe20Derived(x.What) || Safe20Unproven(x.What) : safe227 || SafeWrites(x.What) || SafeDerived(x.What))).ToList())
                refused.Add($"{what} is not written into {file.Program.Trim()}{(safe20 ? " 20.1" : "")}'s own file by the Engine yet");
        }
        SdRefusalsByName(before, target, refused); // a new section designer section named once, with why (EdbSave.Fsd.cs)
        if (refused.Count > 0) return new Result(false, edits, refused);
        LibraryWords(before, target); // for the read-back only: the sections it names are not changed
        // Nothing planned is no proof that nothing changed: a change the plan has no step for (merge_joints, a floor's
        // corner moved, an area's corners in the other order) left the file as it was and was called "nothing to save"
        // (0.4.113 every-command test, silent drops; Ehab 2026-12-07). The file as it is goes through the same read-back
        // proof below, and any difference left is named instead of dropped.
        var nothingPlanned = plan.Count == 0 && inPlace.Count == 0;
        if (!nothingPlanned && SafeVersions.NotWritten(file) is { } notWritten) return new Result(false, edits, [notWritten]);

        ProgramModel model;
        var resultsCleared = false;
        try
        {
            model = ProgramModel.Open(file);
            // A changed model has no results any more, as ETABS drops them when the engineer unlocks it.
            if (!nothingPlanned)
            {
                var cleared = AnalysisResults.Clear(model);
                resultsCleared = cleared.Count > 0;
                edits.AddRange(cleared.Select(line => "results cleared: " + line));
                edits.AddRange(AnalysisResults.ModelChanged(model).Select(line => "results cleared: " + line));
            }
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException) { return new Result(false, edits, [e.Message]); }
        var writer = new EdbEdits(model, shapes is null ? null : ProgramModel.Open(ProgramFile.Read(shapes)));
        if (Towers.Several(before))
            foreach (var p in target.PointAssigns) if (p.Restraint is { Length: > 0 } && names.Joints.TryGetValue((p.Point, p.Story), out var kept)) writer.SupportsKept.Add(kept);
        // SAFE 22.7 has no save of one model before and after it was unlocked, and two of its unlocked files keep the ~LLRF
        // pattern and the run marks this takes off (real-file fault hunt, 2026-12-23).
        var notChecked = SafeVersions.Unchecked(file);
        if (safe20 && notChecked && resultsCleared) writer.SayNotProven("the old analysis results cleared as SAFE 20.1 clears them");
        if (safe227 && resultsCleared) writer.SayNotProven("the old analysis results cleared as ETABS clears them (the cases marked not run, the run's own ~LLRF pattern and case taken off)");
        foreach (var r in inPlace) writer.SayNotProven(r.What); // no save of SAFE's own shows one
        foreach (var (what, step) in plan)
        {
            var known = writer.Unproven.Count;
            try
            {
                writer.Run(what, step); // on the stories of the tower it names alone (EdbEdits.Towers.cs)
                if (safe20 && writer.Unproven.Count == known && (notChecked || Safe20Unproven(what))) writer.SayNotProven(what);
                // A derived step is one no SAFE save shows (SafeDerived), so it is named too: a first modal case, a used pattern's loads.
                if (safe227 && (notChecked || shapes is not null || !SafeWrites(what))) writer.SayNotProven(what);
            }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or NotSupportedException)
            {
                refused.Add($"{what}: {e.Message}");
            }
        }
        writer.Whole();
        if (edits.Count > 0) foreach (var beam in writer.BeamsOutsideTheCompositeList()) writer.SayNotProven($"beam {beam}: its design procedure is left for the program to choose (steel until it finds it composite)");
        foreach (var record in writer.Model.Assumed) writer.SayNotProven($"{record}, which no file of this version shows, written as the next version known writes it");
        if (!writer.IsSafeFile && edits.Count > 0) TowerEdits.ViewsInRange(writer.Model);
        if (refused.Count > 0) return new Result(false, edits, refused);
        // A steel section an Engine from 0.4.113 to 0.4.119 saved closes ETABS at Define > Frame Sections (EdbEdits.SteelOutlines.cs).
        var mended = writer.MendOutlines(ModelUnits.LengthM(before.Units.Length) ?? 1);
        edits.AddRange(mended.Select(name => $"outline of frame section {name} put right"));
        nothingPlanned &= mended.Count == 0;
        writer.AutoNotional([.. NewDefinitionKeys(before, target).Where(d => !d.Value.Contains("NOTIONALUSERVALUE")).Select(d => d.Key),
            // A SAFE section made another shape, or a mirrored tee or L given other sizes, is a copy of the file's section of that shape, whose own notional size came with it (2026-12-23).
            .. target.FrameSections.Where(f => safe227 && f.Get("NOTIONALUSERVALUE") is null && before.FrameSections.Find(w => w.Name == f.Name) is { } was && (was.Shape != f.Shape || SafeShape(f.Shape))).Select(f => "FRAMESECTION " + E2kText.Quote(f.Name))], safe20 || safe227);
        if (safe20 || safe227) StripEndsAlone(before, target, names, writer); // EdbSave.LoneJoints.cs
        RenameReusedPoints(before, target, writer);
        WallReverseLabels(wallReverses, target);
        var bytes = model.Write();

        // The proof: the written file, read back, is the Engine's model.
        var back = EdbModel.Read(ProgramFile.Read(bytes));
        var ends = DeletedEnds(before, target);
        var joints = new Lazy<Dictionary<(string Point, string Story), string>>(() => EdbModel.E2kWithNames(ProgramFile.Read(bytes)).Names.Joints);
        // A joint's added mass is a row, not a line of the text, so it is looked for by itself: the joint went with the column,
        // and the mass left in the Engine refused the save (SAFE 20.1's joint-mass.FDB, real-file fault hunt, 2026-12-23).
        var massGone = ends.Count == 0 ? [] : target.PointAssigns.Where(a => ends.Contains(a.Point) && EdbModel.MeaningOf(a, EdbModel.JointMassTable).Count > 0 && !joints.Value.ContainsKey((a.Point, a.Story)))
            .Select(a => $"POINTASSIGN {E2kText.Quote(a.Point)} {E2kText.Quote(a.Story)}").ToList();
        if (massGone.Count > 0) DropLoneJoints(target, massGone);
        refused.AddRange(AssignRowsReadBack(back, target));
        refused.AddRange(SafeShapesReadBack(back, target, safe20 || safe227));
        refused.AddRange(CompositesReadBack(back, target));
        if (safe20 || safe227 || file.Program.StartsWith("ETABS", StringComparison.Ordinal)) refused.AddRange(OverwritesReadBack(back, target, frames: !safe20 && !safe227)); // ETABS itself
        if (safe20 || safe227 || target.Target == ProgramOptions.Etabs) { var written = ProgramModel.Open(ProgramFile.Read(bytes)); refused.AddRange(EdbSafeValues.ReadBack(target, written)); refused.AddRange(EdbSoil.ReadBack(target, written)); refused.AddRange(EdbWorkPlanes.ReadBack(target, written)); refused.AddRange(EdbUndeformed.ReadBack(target, written)); }
        // A code change shows that code's own values: every code keeps its own in the file, and ETABS 23.2 puts some of 360-16's
        // back itself (H15a: AISC 360-22 to 360-16 set SRLimit 0.95). What the Engine left as it was follows the file, as
        // ETABS's form shows it after the change (every-button test on Ahmed's run copy, 2026-12-06).
        if (file.Program.StartsWith("ETABS", StringComparison.Ordinal)) PreferencesAfterCode(before, target, back, () => ProgramModel.Open(ProgramFile.Read(bytes))); // ETABS itself, DesignPreferences.cs
        // A new load pattern gets its own linear static case, and a gravity one goes into the P-Delta load set, as ETABS
        // does it (EdbEdits.AddLoadPattern): those lines are the program's, not a difference.
        var added = target.LoadPatterns.Select(p => $"\"{p.Name}\"").Except(before.LoadPatterns.Select(p => $"\"{p.Name}\"")).ToList();
        static bool Own(string line, string quoted) => line.StartsWith("LOADCASE " + quoted + " ", StringComparison.Ordinal)
            || line.StartsWith("PDELTA ", StringComparison.Ordinal) && line.Contains(" " + quoted + " ", StringComparison.Ordinal);
        const string fileOnly = "only in the file: ";
        // A new material, frame section or slab/wall property gets the lines ETABS keeps for every one (a concrete's time
        // dependence and hysteresis): a file-only line of a new definition whose keywords the Engine gave none of is the
        // program's own default, not a difference. Every value the Engine gave is still compared.
        var newDefs = NewDefinitionKeys(before, target);
        bool Default(string line)
        {
            var t = E2kText.Tokenize(line);
            if (t.Count < 3 || !newDefs.TryGetValue(t[0] + " " + t[1], out var keys)) return false;
            for (var i = 2; i < t.Count; i += 2) if (keys.Contains(t[i])) return false;
            return true;
        }
        // A new null line gets ETABS's own stations and mesh (MAXSTASPC, AUTOMESH, as R26's .$et): the Engine takes the
        // file's, as it takes ETABS's defaults for a new definition.
        foreach (var n in SlabDefs.NullLines(target).Where(n => !SlabDefs.NullLines(before).Any(b => b.Name == n.Name && b.Story == n.Story)))
            if (target.LineOn(n.Name, n.Story) is { Extra.Count: 0 } mine
                && back.LineOn(n.Name, n.Story) is { } theirs && theirs.Section == mine.Section)
                mine.Extra = theirs.Extra.Select(x => x.ToList()).ToList();
        // A new case of a kind beyond linear static is said in ETABS's own words in the file (MASSSOURCE, LOADCONTROL,
        // CONSTDAMP...): its lines are compared by what they mean (OfflineEtabs adopts the saved cases, so the next save
        // compares the file's words with the file's).
        var meant = target.LoadCases.Where(c => before.LoadCases.All(b => b.Name != c.Name) && (CaseKinds.Contains(AnalysisDefs.CaseType(c)) || AnalysisDefs.CaseType(c) == "Modal - Ritz" || (safe20 || safe227) && AnalysisDefs.CaseType(c) == StagedCases.Type)
            || AnalysisDefs.CaseType(c) == "Response Spectrum" && RowDamping(target, c.Name) is not null).ToList();
        // A case SAFE's file has that the Engine changed: by what it means too (EdbSave.CaseChanges.cs).
        var changed = ChangedCases(before, target).Concat(RetypedCases(before, target)).Select(x => x.Now).Except(meant).ToList();
        foreach (var c in changed)
            if (back.LoadCases.Find(b => b.Name == c.Name) is not { } got) refused.Add($"read back: case {c.Name} is not in the file");
            else if (CaseNotWritten(got, c) is { } wrong) refused.Add(wrong);
        foreach (var c in meant)
            if (back.LoadCases.Find(b => b.Name == c.Name) is not { } got) refused.Add($"read back: case {c.Name} is not in the file");
            else if (Meaning(got) != Meaning(c, RowDamping(target, c.Name))) refused.Add($"read back: case {c.Name} is {Meaning(got)}, the Engine's {Meaning(c, RowDamping(target, c.Name))}");
        if (refused.Count > 0) return new Result(false, edits, refused);
        bool Meant(string d) => meant.Concat(changed).Any(c => d.Contains("LOADCASE " + E2kText.Quote(c.Name) + " ", StringComparison.Ordinal));
        var differ = Differences(back, target).Where(d => !Meant(d)).Where(d => !(d.StartsWith(fileOnly, StringComparison.Ordinal) && (added.Any(a => Own(d[fileOnly.Length..], a)) || Default(d[fileOnly.Length..])))
            // The Engine's own case for its new pattern (add_load_pattern makes one, linear static of that pattern) is
            // ETABS's own case in other words: the file's is taken (OfflineEtabs adopts the saved cases).
            && !(d.StartsWith("only in the Engine: LOADCASE ", StringComparison.Ordinal) && added.Any(a => d["only in the Engine: ".Length..].StartsWith("LOADCASE " + a + " ", StringComparison.Ordinal)))).ToList();
        // A deleted object's ends that nothing else holds go with it in ETABS, with their assignments, loads and group
        // places (R10-R12): read back without them is right, and the Engine drops them the same way.
        const string engineOnly = "only in the Engine: ";
        var dropped = differ.Where(d => d.StartsWith(engineOnly, StringComparison.Ordinal) && LoneEnd(d[engineOnly.Length..], ends, (p, s) => joints.Value.ContainsKey((p, s)))).Select(d => d[engineOnly.Length..]).ToList();
        if (dropped.Count > 0)
        {
            DropLoneJoints(target, dropped);
            differ = Differences(back, target).Where(d => !Meant(d)).Where(d => !(d.StartsWith(fileOnly, StringComparison.Ordinal) && (added.Any(a => Own(d[fileOnly.Length..], a)) || Default(d[fileOnly.Length..])))
            // The Engine's own case for its new pattern (add_load_pattern makes one, linear static of that pattern) is
            // ETABS's own case in other words: the file's is taken (OfflineEtabs adopts the saved cases).
            && !(d.StartsWith("only in the Engine: LOADCASE ", StringComparison.Ordinal) && added.Any(a => d["only in the Engine: ".Length..].StartsWith("LOADCASE " + a + " ", StringComparison.Ordinal)))).ToList();
        }
        // A plan point nothing stands on (no joint, frame, area or other line names it) is no part of the model: the
        // Engine keeps such points after some tools (join frames, replace floors) and ETABS keeps one after others; a
        // POINT line one side has with nothing on it is no loss (every-button test 2026-12-06: POINT 20941/20948/20954).
        var loneEngine = differ.Where(d => d.StartsWith(engineOnly, StringComparison.Ordinal) && LonePlanPoint(d[engineOnly.Length..], target)).ToList();
        var loneFile = differ.Where(d => d.StartsWith(fileOnly, StringComparison.Ordinal) && LonePlanPoint(d[fileOnly.Length..], back)).ToList();
        if (loneEngine.Count + loneFile.Count > 0)
        {
            foreach (var d in loneEngine) { var n = E2kText.Tokenize(d[engineOnly.Length..])[1].Trim('"'); target.Points.RemoveAll(p => p.Name == n); }
            differ = differ.Except(loneEngine).Except(loneFile).ToList();
        }
        // A code load reads back as ETABS's own automatic load line, not as the Engine's story forces: the forces are the
        // Engine's preview of what ETABS works out on its run, and its line must be in the file as planned.
        differ = differ.Where(d => !AutoDifference(d, target, autos) && !StrainLoadLine(d)).ToList();
        var backAuto = AutoLines(back);
        foreach (var (pattern, expected) in autos)
            if (expected.Length > 0 ? !(backAuto.TryGetValue(pattern, out var got) && Covers(got, expected)) : backAuto.ContainsKey(pattern))
                differ.Add(expected.Length > 0 ? $"the code load of {pattern} did not read back as {expected}" : $"the code load of {pattern} is still in the file");
        static string Releases(StructuralModel m) => string.Join("\n", SlabDefs.LineReleases(m).Select(r => r.ToString()).Order(StringComparer.Ordinal));
        var rowLinks = RowLinks(before, target);
        var sapLinks = SapLinks(before, target);
        differ = differ.Where(d => !FixedLinkLine(d, target, rowLinks) && !FixedLinkLine(d, target, sapLinks)).ToList();
        differ.AddRange(LinkRowDifferences(target, rowLinks, bytes));
        differ.AddRange(SapLinkDifferences(target, sapLinks, bytes));
        differ.AddRange(NotesDifferences(target, bytes));
        differ.AddRange(RigidZoneDifferences(target, bytes));
        differ.AddRange(MaterialRowDifferences(target, bytes));
        differ.AddRange(NotionalDifferences(target, bytes));
        differ.AddRange(AutoSelectDifferences(target, bytes));
        differ.AddRange(AcceptLinkDifferences(target, AcceptLinks(before, target).Keys, bytes));
        var writtenHinges = new Lazy<ProgramModel>(() => ProgramModel.Open(ProgramFile.Read(bytes)));
        differ.AddRange(HingeRowDifferences(target, RowHinges(before, target), writtenHinges));
        differ.AddRange(ParametricRowDifferences(target, RowParametricHinges(before, target), writtenHinges));
        differ.AddRange(ForceControlledRowDifferences(target, RowForceControlled(before, target), writtenHinges));
        differ.AddRange(InteractingRowDifferences(target, RowInteractingHinges(before, target), writtenHinges));
        differ.AddRange(FiberHingeRowDifferences(target, RowFiberHinges(before, target), writtenHinges));
        differ.AddRange(UserHingeDifferences(before, target, writtenHinges));
        differ.AddRange(DesignPrefRowDifferences(before, target, bytes));
        differ.AddRange(AcceptanceDifferences(before, target, bytes));
        differ = PanelEdgeDifferences(before, planned, names, bytes, differ);
        differ.AddRange(SlabRebarDifferences(target, bytes));
        differ.AddRange(GaugeDifferences(planned, bytes));
        if (file.Program.StartsWith("ETABS", StringComparison.Ordinal)) differ.AddRange(JoistCodeDifferences(target, ProgramModel.Open(ProgramFile.Read(bytes)))); // ETABS itself
        differ.AddRange(PanelDifferences(planned, bytes));
        if (safe20 || safe227) differ.AddRange(Safe20CrackingDifferences(before, target, bytes).Concat(Safe20FactorDifferences(before, target, bytes)));
        differ.AddRange(RunOptionDifferences(before, target, bytes));
        differ.AddRange(TargetRowDifferences(before, target, bytes));
        if (PatternOrder(back, target) is { } wanted) differ.Add("load pattern order: the file reads back " + string.Join(", ", back.LoadPatterns.Select(p => p.Name)) + ", the Engine has " + string.Join(", ", wanted));
        if (Releases(back) != Releases(target)) differ.Add("slab line releases: the file reads back " + Releases(back).Replace("\n", "; ") + ", the Engine has " + Releases(target).Replace("\n", "; "));
        // A joint with nothing but USERJOINT "Yes" (add_joints) has no line in the program's own text: ETABS 23.2 writes
        // none for the 16 lone user joints of its G01-L04 saves of Ahmed's run copy. Such a line is the Engine's only,
        // once the written file holds that joint.
        var userOnly = differ.Where(d => d.StartsWith(engineOnly, StringComparison.Ordinal) && E2kText.Tokenize(d[engineOnly.Length..]) is [ "POINTASSIGN", _, _, "USERJOINT", "\"Yes\"" ]).ToList();
        if (userOnly.Count > 0)
        {
            var written = EdbModel.E2kWithNames(ProgramFile.Read(bytes)).Names.Joints;
            differ.RemoveAll(d => userOnly.Contains(d) && E2kText.Tokenize(d[engineOnly.Length..]) is var t && written.ContainsKey((t[1].Trim('"'), t[2].Trim('"'))));
        }
        differ.RemoveAll(d => d.StartsWith(fileOnly, StringComparison.Ordinal) && (TendonUserJoint(d[fileOnly.Length..], target) || TendonDefaultLoad(d[fileOnly.Length..], target)));
        differ.RemoveAll(d => d.StartsWith(fileOnly, StringComparison.Ordinal) && LeftAsNew(d[fileOnly.Length..], target)); // EdbSave.Labels.cs
        if (settled is not null) differ.RemoveAll(settled.Contains);
        // Nothing to write and nothing differs: the definition-table rows that changed say what the file holds (EdbSave.HeldRows.cs).
        if (nothingPlanned && differ.Count == 0) return new Result(false, edits, [], Held: [.. HeldRows(before, target).Union(preferenceRows).Union((safe20 || safe227) && target.DefinitionTables?.ContainsKey(CrackingTable) == true ? [CrackingTable] : []).Union(RunTables(target).Where(t => RunItems(target, t).Count > 0))]);
        if (nothingPlanned)
            return new Result(false, edits, differ.Select(d => d.Replace("only in the Engine: ", "the Engine's line ").Replace("only in the file: ", "the file's line ")
                + " is a change the Engine has no step for, so it is not written into the .EDB yet").OrderBy(d => d.Contains("Engine's") ? 0 : 1).Take(12).ToList());
        // A column's bars by name are the file's: one the Engine gave and the file holds otherwise is a difference; one nobody
        // gave (a new column's tie) is the program's, and the Engine takes it (2026-12-23).
        var columnBars = ColumnBarNames(ProgramModel.Open(ProgramFile.Read(bytes)).Section(2));
        TakeColumnBars(back, columnBars);
        differ.AddRange(ColumnBarDifferences(columnBars, target));
        // An object drawn in this save gets its first values above; an assignment those leave out is given to it as to any
        // object the file has, from the file just made (EdbSave.DrawnAssigns.cs).
        if (differ.Count > 0 && settled is null && OnlyDrawnAssigns(differ, before))
            return SaveDrawnAssigns(bytes, Differences(back, target).Except(differ).ToHashSet(StringComparer.Ordinal), target, output, shapes, edits, writer.Unproven, [.. dropped, .. massGone]);
        if (differ.Count > 0) return new Result(false, edits, differ.Select(d => "read back: " + d).OrderBy(d => d.Contains("Engine") ? 0 : 1).Take(12).ToList());
        var temp = output + ".writing";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, output, overwrite: true);
        TakeColumnBars(target, columnBars);
        return new Result(true, edits, [], back, [.. dropped, .. massGone], Unproven: writer.Unproven);
    }

    /// <summary>The file's lines of a pattern's code load hold every word the Engine's give, with the same value (ETABS
    /// keeps the other codes' and options' values in the record; those the Engine does not give are its own).</summary>
    static bool Covers(List<string> file, string expected)
    {
        foreach (var line in expected.Split('\n'))
        {
            var want = E2kText.Tokenize(line);
            // A user load row names its story and diaphragm by place in the line: the whole line must be there.
            if (want.Count > 2 && E2kText.Unquote(want[2]) == "USERLOAD") { if (!file.Any(f => E2kText.Tokenize(f).SequenceEqual(want))) return false; continue; }
            var head = want[0] == "WINDEXPOSURE" ? 4 : 3;
            bool Has(string have)
            {
                var t = E2kText.Tokenize(have);
                if (t.Count < head || !t.Take(head).SequenceEqual(want.Take(head))) return false;
                var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
                for (var i = head; i + 1 < t.Count; i += 2) pairs[t[i]] = t[i + 1];
                for (var i = head; i + 1 < want.Count; i += 2) if (pairs.GetValueOrDefault(want[i]) != want[i + 1]) return false;
                return true;
            }
            if (!file.Any(Has)) return false;
        }
        return true;
    }

    /// <summary>A read-back difference that is a code load's: the Engine's story forces of a pattern with a code load, the
    /// file's own line for it (checked on its own), or an older line of it the Engine still holds.</summary>
    static bool AutoDifference(string d, StructuralModel target, Dictionary<string, string> autos)
    {
        if (autos.Count == 0) return false;
        var line = d.Split(": ", 2)[1];
        var t = E2kText.Tokenize(line);
        if (t.Count < 2) return false;
        if (t[0] == "POINTLOAD") return E2kText.Value(t, "LC") is { } lc && autos.ContainsKey(lc) && target.LoadPatterns.Find(p => p.Name == lc)?.Auto is not null;
        return t[0] is "SEISMIC" or "WIND" or "WINDEXPOSURE" && autos.ContainsKey(E2kText.Unquote(t[1]));
    }

    /// <summary>The plan points at the ends and corners of the frames and areas the Engine deleted, and the objects
    /// themselves as LINE|label|story and AREA|label|story (their places in groups go with them).</summary>
    static HashSet<string> DeletedEnds(StructuralModel was, StructuralModel now)
    {
        var ends = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in was.LineAssigns.Where(a => now.LineOn(a.Label, a.Story) is null))
        {
            ends.Add($"LINE|{a.Label}|{a.Story}");
            if (was.Lines.Find(l => l.Label == a.Label) is { } l) { ends.Add(l.PointI); ends.Add(l.PointJ); }
        }
        foreach (var a in was.AreaAssigns.Where(a => now.AreaOn(a.Label, a.Story) is null))
        {
            ends.Add($"AREA|{a.Label}|{a.Story}");
            if (was.Areas.Find(x => x.Label == a.Label) is { } area) ends.UnionWith(area.PointNames);
        }
        return ends;
    }

    /// <summary>Whether a line the file read back lacks went with the objects the Engine deleted. <paramref name="stands"/> says
    /// whether the written file still has a joint, by its plan point and story.</summary>
    public static bool LoneEnd(string line, HashSet<string> ends, Func<string, string, bool> stands)
    {
        if (ends.Count == 0) return false;
        var t = E2kText.Tokenize(line);
        if (t.Count < 2) return false;
        return t[0] switch
        {
            "POINT" => ends.Contains(t[1].Trim('"')),
            // A support or a load of a joint the file still has is a loss, not a joint that went (the lowest story deleted took 9 supports
            // of 00-base's and 413 of the run copy's without a word, 2026-12-23).
            "POINTASSIGN" or "POINTLOAD" => ends.Contains(t[1].Trim('"')) && !(t.Count > 2 && (t[0] == "POINTLOAD" || t.Contains("RESTRAINT")) && stands(t[1].Trim('"'), t[2].Trim('"'))),
            // A deleted floor's or column's own corner takes its punching overwrite with it, when no object left stands on the
            // point at that story (Ahmed's SAFE 22.7 file 2, whose floor corners have overwrites: replace_floors, 2026-12-23).
            // The overwrite is the joint's, so what stands on the same plan point at another story does not keep it (ETABS's FS26).
            "PUNCHINGSHEAROVERWRITES" or "PUNCHINGSHEARPERIMETER" or "PUNCHINGSHEAROPENINGS" => t.Count > 2 && ends.Contains(t[1].Trim('"')) && !stands(t[1].Trim('"'), t[2].Trim('"')),
            "GROUP" => t.Count >= 4 && (t[2] == "POINT" && ends.Contains(t[3].Trim('"')) || t[2] is "LINE" or "AREA" && t.Count >= 5 && ends.Contains(t[2] + "|" + t[3].Trim('"') + "|" + t[4].Trim('"'))),
            _ => false,
        };
    }

    /// <summary>The joints under a deleted story keep their supports and mesh flags. A column of that story takes its foot with it, and
    /// the joint that comes down in its place has neither (the lowest story of 00-base and the run copy, 2026-12-23).</summary>
    static void UnderDeletedStories(StructuralModel was, StructuralModel now, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits)
    {
        var kept = now.Stories.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var under = Enumerable.Range(0, was.Stories.Count - 1).Where(i => kept.Contains(was.Stories[i].Name) && !kept.Contains(was.Stories[i + 1].Name)).Select(i => was.Stories[i].Name).ToHashSet(StringComparer.Ordinal);
        var joints = now.PointAssigns.Where(a => under.Contains(a.Story) && now.Point(a.Point) is not null && StandsAt(now, a.Point, a.Story)).ToList();
        if (joints.Count == 0) return;
        plan.Insert(0, ("keep a support's record", e => e.KeepRestraintRecord()));
        var what = $"supports and mesh flags of {joints.Count} joints under the deleted story";
        plan.Add((what, e =>
        {
            foreach (var a in joints)
            {
                var p = now.Point(a.Point)!;
                if (e.JointAt(p.X, p.Y, now.Elevation(now.StoryIndex(a.Story)), p.Below) is not { } joint) continue; // the read-back names it
                var set = (a.Restraint ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (set.Count > 0) e.SetRestraint(joint, set);
                e.SetJointInFloorMesh(joint, InMesh(a));
            }
        }));
        edits.Add(what);
    }

    /// <summary>The joints under a deleted story that leave the file with its objects, before the story itself does (ST3D): a joint
    /// there afterwards is another one, come down with what stood on it, and nothing is asked of the old one.</summary>
    static HashSet<(string Point, string Story)> JointsThatGo(StructuralModel was, StructuralModel now)
    {
        var gone = was.Stories.Select(st => st.Name).Where(n => now.StoryIndex(n) < 0).ToHashSet(StringComparer.Ordinal);
        if (gone.Count == 0) return [];
        var there = now.LineAssigns.Select(a => (a.Label, a.Story)).Concat(now.AreaAssigns.Select(a => (a.Label, a.Story))).ToHashSet();
        return StorySpans.JointsThatGo(was, gone, (label, story) => there.Contains((label, story)));
    }

    static bool InMesh(PointAssign? a) => a?.Extra.Any(l => l.FindIndex(w => w.Equals("INCLUDEINANALYSISMESH", StringComparison.OrdinalIgnoreCase)) is >= 0 and var i
        && i + 1 < l.Count && E2kText.Unquote(l[i + 1]).Equals("Yes", StringComparison.OrdinalIgnoreCase)) == true;

    /// <summary>Whether a frame's end or an area's corner is at this plan point on this story.</summary>
    public static bool StandsAt(StructuralModel m, string point, string story)
    {
        var at = m.StoryIndex(story);
        return m.LineAssigns.Any(a => m.Line(a.Label) is { } l && m.StoryIndex(a.Story) is var s && (l.PointJ == point && s - l.BelowJ == at || l.PointI == point && s - l.BelowI == at))
            || m.AreaAssigns.Any(a => m.Areas.Find(x => x.Label == a.Label) is { } f && m.StoryIndex(a.Story) is var s
                && f.PointNames.Where((p, k) => p == point && s - f.StoriesBelow.ElementAtOrDefault(k) == at).Any());
    }

    /// <summary>For each definition the Engine added ("MATERIAL \"name\""), the keywords the Engine's own lines give it.</summary>
    static Dictionary<string, HashSet<string>> NewDefinitionKeys(StructuralModel was, StructuralModel now)
    {
        var map = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        void Add(string keyword, IEnumerable<Definition> before, IEnumerable<Definition> after)
        {
            foreach (var d in after.Where(d => before.All(b => b.Name != d.Name)))
                map[keyword + " " + E2kText.Quote(d.Name)] = d.Lines.SelectMany(l => l.Where((_, i) => i % 2 == 0)).ToHashSet(StringComparer.Ordinal);
        }
        Add("MATERIAL", was.Materials, now.Materials);
        Add("FRAMESECTION", was.FrameSections, now.FrameSections);
        Add("SHELLPROP", was.ShellSections, now.ShellSections);
        return map;
    }

    /// <summary>The lines in which two models' text files differ (each line once, as "only in file" / "only in Engine").</summary>
    /// <summary>Whether a point in space is on a wall's face (its four corners): in its upright plane, within its ends,
    /// bottom and top.</summary>
    static bool OnWall(List<(double X, double Y, double Z)> c, double x, double y, double z)
    {
        var low = c.Min(p => p.Z); var high = c.Max(p => p.Z);
        var b = c.Where(p => Math.Abs(p.Z - low) < 1e-6).ToList();
        if (b.Count != 2) return false;
        double dx = b[1].X - b[0].X, dy = b[1].Y - b[0].Y, len2 = dx * dx + dy * dy;
        if (len2 < 1e-12) return false;
        var t = ((x - b[0].X) * dx + (y - b[0].Y) * dy) / len2;
        var off = Math.Abs((x - b[0].X) * dy - (y - b[0].Y) * dx) / Math.Sqrt(len2);
        return off < 1e-4 && t > -1e-9 && t < 1 + 1e-9 && z > low - 1e-6 && z < high + 1e-6;
    }

    /// <summary>Whether a plan point is on the upright plane of a wall's face (its four corners).</summary>
    static bool InPlane(List<(double X, double Y, double Z)> c, double x, double y)
    {
        var low = c.Min(p => p.Z);
        var b = c.Where(p => Math.Abs(p.Z - low) < 1e-6).ToList();
        if (b.Count != 2) return false;
        double dx = b[1].X - b[0].X, dy = b[1].Y - b[0].Y, len = Math.Sqrt(dx * dx + dy * dy);
        return len > 1e-6 && Math.Abs((x - b[0].X) * dy - (y - b[0].Y) * dx) / len < 1e-4;
    }

    public static List<string> Differences(StructuralModel file, StructuralModel engine)
    {
        var a = Lines(file);
        // Both as the file's version words them: a tendon's support points and heights are said from version 23 on only, and
        // an Engine model may carry another version than the SAFE 22.7 file it is saved into.
        var version = engine.ProgramVersion;
        engine.ProgramVersion = file.ProgramVersion;
        Dictionary<string, int> b;
        try { b = Lines(engine); }
        finally { engine.ProgramVersion = version; }
        // A brace's and a standard joist's own values are compared field by field (CompositeLeft): the file has ETABS's defaults for the ones the form left empty.
        foreach (var lines in new[] { a, b }) foreach (var own in lines.Keys.Where(l => l.StartsWith("BRBSECTION ", StringComparison.Ordinal) || l.StartsWith("JOISTSECTION ", StringComparison.Ordinal)).ToList()) lines.Remove(own);
        var list = new List<string>();
        foreach (var (line, n) in a) if (b.GetValueOrDefault(line) < n) list.Add("only in the file: " + line);
        foreach (var (line, n) in b) if (a.GetValueOrDefault(line) < n) list.Add("only in the Engine: " + line);
        // A line that differs only in numbers equal to a part in 10^13 is the same: a model read in other display units
        // (kN, m on an N, mm file) holds the file's value back from the units change only to the last of 17 digits
        // (2.3563121616185453E-05 for the file's 2.356312161618545E-05; every-option run of 0.4.113, bug 1, 2026-12-07).
        foreach (var f in list.Where(d => d.StartsWith("only in the file: ", StringComparison.Ordinal)).ToList())
            if (list.FirstOrDefault(d => d.StartsWith("only in the Engine: ", StringComparison.Ordinal) && SameButDigits(f["only in the file: ".Length..], d["only in the Engine: ".Length..])) is { } match)
            { list.Remove(f); list.Remove(match); }
        // A joint with SAFE's user joint mark and nothing else has no line in the file's text, so the Engine never knew the
        // mark. The first restraint gives it a line, which then says USERJOINT "Yes" too: the mark was the file's before the
        // save and stays (Model-A 061520, joint 520 pinned, 2026-12-23).
        foreach (var f in list.Where(d => d.StartsWith("only in the file: ", StringComparison.Ordinal)).ToList())
            if (E2kText.Tokenize(f["only in the file: ".Length..]) is ["POINTASSIGN", _, _, _, .., "USERJOINT", "\"Yes\""] marked
                && list.FirstOrDefault(d => d.StartsWith("only in the Engine: ", StringComparison.Ordinal) && E2kText.Tokenize(d["only in the Engine: ".Length..]).SequenceEqual(marked.Take(marked.Count - 2))) is { } plain)
            { list.Remove(f); list.Remove(plain); }
        return list;
    }

    static bool SameButDigits(string x, string y)
    {
        var (a, b) = (E2kText.Tokenize(x), E2kText.Tokenize(y));
        if (a.Count != b.Count) return false;
        var near = false;
        // A tendon's heights are kept from the ground and read back less its datum, so the last digits go: a metric tendon in
        // an inch file (SAFE's New Model with Add P/T, 2026-12-23) reads equal to a part in 10^12 only.
        var part = a.Count > 0 && a[0].StartsWith("TENDON", StringComparison.Ordinal) ? 1e-10 : 1e-13;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] == b[i]) continue;
            if (a[i].StartsWith('"') || !double.TryParse(a[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var u) || !double.TryParse(b[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                || Math.Abs(u - v) > part * Math.Max(Math.Abs(u), Math.Abs(v))) return false;
            near = true;
        }
        return near;
    }

    static Dictionary<string, int> Lines(StructuralModel m)
    {
        var count = new Dictionary<string, int>(StringComparer.Ordinal);
        // An assignment can be written over one line or several, its words in any order (the Engine puts a release on
        // a line of its own, the file's reading on the section's line): each object's assignment is compared as its
        // keyword-value pairs, sorted, so only a real difference counts.
        var assigns = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        // A combination's notes are on its TYPE line in the file (request 13, K05): the Engine's (kept apart) are put there too.
        var notes = m.Combos.Where(c => c.Notes is { Length: > 0 } && c.Lines.All(l => E2kText.Value(l, "NOTES") is null)).ToDictionary(c => E2kText.Quote(c.Name), c => c.Notes!);
        string WithNotes(string raw) => notes.Count > 0 && raw.StartsWith("COMBO ", StringComparison.Ordinal) && E2kText.Tokenize(raw) is { Count: 4 } ct && ct[2] == "TYPE" && notes.TryGetValue(ct[1], out var cn)
            ? raw + " NOTES " + E2kText.Quote(cn) : raw;
        // An area that is only ever an opening is one whatever its type word: ETABS 23.2 keeps a floor made an opening as
        // AREA "A2" AREA ... with no property (F1, 2026-12-14), its own export writes openings as FLOOR (Ahmed's real model).
        // A wall made one is AREA too (AS1b's W7, 2026-12-23).
        var openings = m.AreaAssigns.GroupBy(x => x.Label).Where(g => g.All(SlabDefs.IsOpening)).Select(g => E2kText.Quote(g.Key)).ToHashSet(StringComparer.Ordinal);
        var noSection = NoSectionAreas(m, openings);
        foreach (var raw in JoinTimeValues(E2kWriter.Write(m).Split('\n').Select(l => WithNotes(Regex.Replace(l.Trim(), @"\s+", " ")))))
        {
            var line = raw;
            if (line.Length == 0 || line.StartsWith('$') || line.StartsWith("PROGRAM ", StringComparison.Ordinal) || PanelObjectsText.IsLine(line) || SoilText.IsLine(line) || WallAcceptance.IsLine(line)) continue; // the gauges: EdbSave.Gauges.cs; soil profiles and footings by their rows
            line = Normal(line);
            if (openings.Count > 0 && line.StartsWith("AREA ", StringComparison.Ordinal) && E2kText.Tokenize(line) is { Count: > 3 } at && at[2] is "FLOOR" or "PANEL" && openings.Contains(at[1]))
                line = "AREA " + at[1] + " AREA " + string.Join(" ", at.Skip(3));
            // A steel I's own bottom flange: BB and TFB as the file reads, BBOTTOM and TFBOTTOM as define_frame_shape gives it.
            if (line.StartsWith("FRAMESECTION ", StringComparison.Ordinal)) line = line.Replace(" BBOTTOM ", " BB ", StringComparison.Ordinal).Replace(" TFBOTTOM ", " TFB ", StringComparison.Ordinal);
            // One as wide or as thick as the top flange is what the file says by leaving it out.
            if (line.Contains("\"Steel I/Wide Flange\"", StringComparison.Ordinal) && E2kText.Tokenize(line) is var it)
                foreach (var (own, like) in new[] { ("BB", "B"), ("TFB", "TF") })
                    if (E2kText.TryNumber(E2kText.Value(it, own), out var ownSize) && E2kText.TryNumber(E2kText.Value(it, like), out var topSize) && ownSize == topSize)
                        line = Regex.Replace(line, $" {own} [^ ]+", "");
            line = NoSectionNormal(line, noSection);
            line = TendonNormal(line, m.Units);
            line = HingeNormal(line); // ETABS's defaults of an auto hinge (EdbSave.HingeAssigns.cs)
            if (line.Length == 0) continue;
            // A slab/wall property's stiffness modifiers: 1 is the value the file holds when none is set, and the reader
            // leaves it unsaid (CPM-DROP of the every-button run 2026-12-06: the Engine said all ten, the file M11 and M22).
            if (line.StartsWith("SHELLPROP ", StringComparison.Ordinal))
                line = Regex.Replace(line, " (F11|F22|F12|M11|M22|M12|V13|V23|M|W)MOD 1(?= |$)", "");
            // An area spring as the Engine's form writes it and as the file reads (no user-defined option, no zero terms):
            // the same spring (every-button run 2026-12-05).
            if (line.StartsWith("AREASPRING ", StringComparison.Ordinal))
                line = Regex.Replace(Regex.Replace(line, " STIFFNESSOPTION \"USERDEFINED\"", ""), " U[123] 0(?= |$)", "");
            // A line spring the same way (SAFE 20.1's CPM-LS1, 2026-12-14): zero terms unsaid.
            if (line.StartsWith("LINESPRING ", StringComparison.Ordinal))
                line = Regex.Replace(Regex.Replace(line, " STIFFNESSOPTION \"USERDEFINED\"", ""), " (U[123]|R1) 0(?= |$)", "");
            // A point spring the same way (N05 of 2026-12-05): the form's user stiffnesses are the file's quick linear spring.
            if (line.StartsWith("POINTSPRING ", StringComparison.Ordinal))
            {
                if (line.EndsWith(" NONLINEAROPTION \"NONE\"", StringComparison.Ordinal)) continue;
                line = Regex.Replace(Regex.Replace(line, " STIFFNESSOPTION \"USERDEFINED\"", " NONLINEARSPECOPTION \"QUICK\""), " [UR][XYZ] 0(?= |$)", "");
            }
            if (line.StartsWith("LINEASSIGN ", StringComparison.Ordinal) || line.StartsWith("AREAASSIGN ", StringComparison.Ordinal) || line.StartsWith("POINTASSIGN ", StringComparison.Ordinal))
            {
                var t = E2kText.Tokenize(line);
                if (t.Count >= 3)
                {
                    var key = string.Join(" ", t.Take(3));
                    if (!assigns.TryGetValue(key, out var pairs)) assigns[key] = pairs = [];
                    for (var i = 3; i + 1 < t.Count; i += 2)
                        pairs.Add(t[i] == "RELEASE" && ReleaseMasks(E2kText.Unquote(t[i + 1])) is { } rm ? "RELEASE \"" + ReleaseText(rm) + "\"" : t[i] + " " + t[i + 1]);
                    if ((t.Count - 3) % 2 == 1) pairs.Add(t[^1]);
                    continue;
                }
            }
            count[line] = count.GetValueOrDefault(line) + 1;
        }
        foreach (var (key, all) in assigns)
        {
            // An opening holds nothing but its flag: ETABS drops a floor's property and mesh when it is made one (F1).
            var pairs = key.StartsWith("AREAASSIGN ", StringComparison.Ordinal) && all.Contains("OPENING \"Yes\"") ? ["OPENING \"Yes\""] : all;
            pairs.Sort(StringComparer.Ordinal);
            var line = key + " " + string.Join(" ", pairs);
            count[line] = count.GetValueOrDefault(line) + 1;
        }
        return count;
    }

    /// <summary>A line as the comparison holds it: one space between words, a number by its value, not its spelling
    /// (0.0000099 and 9.9E-06).</summary>
    /// <summary>Whether an automatic load line differs from the file's only in a TOPSTORY or BOTTOMSTORY that named a
    /// story the model no longer has.</summary>
    static bool OnlyStoryGone(string file, string engine, HashSet<string> storyNow)
    {
        const string words = "(TOPSTORY|BOTTOMSTORY) (\"[^\"]*\"|\\S+)";
        if (Regex.Replace(file, words, "$1 _") != Regex.Replace(engine, words, "$1 _")) return false;
        return Regex.Matches(file, words).Zip(Regex.Matches(engine, words)).All(x => x.First.Value == x.Second.Value || !storyNow.Contains(E2kText.Unquote(x.First.Groups[2].Value)));
    }

    static readonly string[] ReleaseDirections = ["P", "V2", "V3", "T", "M2", "M3"];

    /// <summary>The releases a RELEASE word names as end masks (1 I, 2 J, 3 both) of P, V2, V3, T, M2 and M3, or null when it names
    /// something else. ETABS 23.2 writes M2 and M3 at both ends as "PINNED" (R30, 2026-12-05).</summary>
    public static int[]? ReleaseMasks(string? text)
    {
        if (text is not { Length: > 0 }) return null;
        var masks = new int[6];
        foreach (var w in text.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (w == "PINNED") { masks[4] = 3; masks[5] = 3; }
            else if (w[^1] is 'I' or 'J' && Array.IndexOf(ReleaseDirections, w[..^1]) is >= 0 and var k) masks[k] |= w[^1] == 'I' ? 1 : 2;
            else return null;
        return masks.All(m => m == 0) ? null : masks;
    }

    /// <summary>A RELEASE word as ETABS 23.2 writes it: "PINNED" for M2 and M3 at both ends alone (R30), else each direction's I end
    /// and J end in turn ("M2I" in R31, "M3I M3J" in series 2, "TI M2I M2J M3I M3J" in its save of ETABS 20.2's Default).</summary>
    public static string ReleaseText(int[] masks) =>
        masks is [0, 0, 0, 0, 3, 3] ? "PINNED"
            : string.Join(" ", masks.SelectMany((m, k) => new[] { (m & 1) != 0 ? ReleaseDirections[k] + "I" : "", (m & 2) != 0 ? ReleaseDirections[k] + "J" : "" }).Where(w => w.Length > 0));

    static double Polygon2(IReadOnlyList<(double X, double Y)> c) => Enumerable.Range(0, c.Count).Sum(i => c[i].X * c[(i + 1) % c.Count].Y - c[(i + 1) % c.Count].X * c[i].Y);

    static string Normal(string line) =>
        string.Join(" ", E2kText.Tokenize(Regex.Replace(line.Trim(), @"\s+", " ")).Select(t => !t.StartsWith('"') && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? E2kText.Number(v) : t));

    /// <summary>The automatic lateral load lines a model holds for each pattern (SEISMIC, WIND and WINDEXPOSURE "pattern"
    /// ...), as kept from the file it was read from.</summary>
    static Dictionary<string, List<string>> AutoLines(StructuralModel m)
    {
        var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var line in m.UnparsedLines.Values.SelectMany(l => l))
        {
            var t = E2kText.Tokenize(line.Trim());
            if (t.Count < 2 || t[0] is not ("SEISMIC" or "WIND" or "WINDEXPOSURE")) continue;
            var pattern = E2kText.Unquote(t[1]);
            if (!map.TryGetValue(pattern, out var list)) map[pattern] = list = [];
            list.Add(Normal(line));
        }
        return map;
    }

    /// <summary>Each difference between the two models as the writer's edit, or a refusal naming it.</summary>
    /// <summary>The steps proven on SAFE's own .FDB files (see <see cref="Save"/>).</summary>
    public static bool SafeWrites(string what) => SafeProvenStep.IsMatch(what);
    static readonly System.Text.RegularExpressions.Regex SafeProvenStep = new(
        @"^(add load pattern |add linear add combination |add envelope combination |add concrete |add frame section |add slab property |add linear static case |add point spring |add area spring )|^joint .+: (pinned|fixed)$|: force in "
        // Definitions read back whole on SAFE 22.7's own files (s1, s2 of the Model-A project; SAFE every-command test, Ahmed
        // 2026-12-17): each is ETABS 23.2's own record, of the same class and format these files hold.
        + @"|^add rebar size |^add (rebar|tendon|steel) |^add tendon section |^delete (load (pattern|case)|material|tendon section|rebar size) |^live load reduction |^load pattern .+: (type|self weight) ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// The load case and combination steps written into SAFE 22.7's and 23's own files (format 23.01) that no SAFE save of
    /// that version shows exactly, derived as Ehab derived SAFE 20.1's (<see cref="Safe20Derived"/>): each copies a record
    /// of the same class and format the file already holds (its own load cases and combinations, ETABS's writer steps of
    /// the same records), and the save then reads the whole file back, every section byte for byte and the model line by
    /// line against the Engine's, or it is refused by name. Added for the SAFE every-command test on Ahmed's SAFE 22.7
    /// project files, where every case and combination change was refused (Ahmed 2026-12-17).
    /// </summary>
    public static bool SafeDerived(string what) => SafeDerivedStep.IsMatch(what);
    static readonly System.Text.RegularExpressions.Regex SafeDerivedStep = new(
        @"^add modal eigen case |^add (nonlinear static|hyperstatic) case |^convert combination |^add combination .+ and convert it |^delete load case |^delete combination |^combination .+: notes$|^load pattern .+: (type|self weight) |^delete load pattern |^remove the loads in pattern ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The steps written into SAFE 20.1's own .FDB (file format 19.16) as SAFE 20.1 itself saves them (Ehab
    /// 2026-12-06, the RC flat slab sample): each written into the save before SAFE 20.1's own save of the same change
    /// reads back as that save, record for record, and the files were opened by SAFE 20.1, read back through its API
    /// and analysed. New beams and floors, their deletes, groups and slab properties came from its one-change saves.</summary>
    public static bool Safe20Writes(string what) => Safe20ProvenStep.IsMatch(what);
    static readonly System.Text.RegularExpressions.Regex Safe20ProvenStep = new(
        @"^(add concrete |add frame section |section .+: rebar$|add load pattern |add (linear add|envelope|absolute add|SRSS) combination |add linear static case |add modal eigen case |add point spring |add area spring |add line spring |add tendon section |add slab property |add group |delete group |rename group |delete frame |delete area )"
        + @"|^joint .+: (pinned|fixed)$|: force in |^area .+: property |^frame .+: section |^area .+: -?[0-9][0-9.eE+-]* in |^frame .+: (-?[0-9][0-9.eE+-]*|(UNIFF|TRAPF) GRAV) in "
        + @"|^new beam .+ at .+: [^()]+( \(with its new joints\))?$|^new area .+ at .+: floor [^()]+ \(with its new corner joints\)$"
        + @"|^add strip |^strip .+: design overwrites \(|^move point .+, beam .+ relabelled |^move column .+ top at .+, now brace |^relabel [0-9]+ frames and [0-9]+ areas$|^remove the loads in pattern |^delete load (pattern|case) |^new frame .+: (release|modifiers) |^area .+: area spring |^joint .+: point spring |^(area|frame) .+: modifiers |^frame .+: release |^area .+: temperature |^delete combination |^slab property .+ thickness "
        + @"|^new column |^add wall property |^add (drop|footing|mat) slab property |^new area .+ at .+: (wall [^()]+ \(with its new corner joints\)|opening)$|^frame .+: (UNIFF|TRAPF) [123] in |^frame .+: point load ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// The steps written into SAFE 20.1's own file that no SAFE 20.1 one-change save shows exactly, derived from the
    /// nearest records of the file itself (Ehab 2026-12-07, the final push: "learn it from the saves; if no save shows it
    /// exactly, derive it from the nearest saves and prove it by round trip"). Each step copies a record of the same class
    /// and format the file already holds (a slab property of another type, a rebar size, a grid line, a story, a joint, a
    /// group's members, a frame's angle, cardinal point or end offsets...), and the save then reads the whole file back:
    /// every section byte for byte, and the model it holds against the Engine's, line by line, or the save is refused by
    /// name. The SAFE every-command test (SafeEveryOptionTests) runs each one on SAFE 20.1's own files.
    /// </summary>
    public static bool Safe20Derived(string what) => Safe20DerivedStep.IsMatch(what);
    static readonly System.Text.RegularExpressions.Regex Safe20DerivedStep = new(
        @"^add (rebar|tendon|steel) |^delete (tendon section|rebar size) |^live load reduction |^load pattern .+: (type|self weight) |^material .+: values changed$|^(material|frame section|shell property) .+: .+ \[not proven\]$|^add (stiff|ribbed|waffle) slab property |^add rebar size |^add diaphragm |^add section cut |^add function |^mass source |^delete (shell property|material) "
        // Read back by SAFE 20.1 as they were made (Ehab's reading of safe20-not-proven.FDB, issue 784, 2026-12-23).
        + @"|^new brace |^move end [IJ] of plan line |^frame .+: (added mass |partial fixity |insertion point|output stations at least |line spring )|^reverse floor |^area .+: made an opening$|^(reshape|move) floor "
        + @"|^add (nonlinear static|hyperstatic) case |^convert combination |^load case .+: (do not run|run)$|^joint [^ ]+ at [^:]+$|^new area .+ at .+: wall opening in |^new null line |^slab line release on "
        + @"|^add grid line |^add story |^rename story |^joint .+: free$|^frame .+: (angle|cardinal point|end offsets|temperature) |^group .+: [0-9]+ (new )?member\(s\) (added|taken out)$|^joint .+: ground displacement in "
        // A load taken off an object: its record out of the object's own list, the exact undoing of a load SAFE 20.1 put
        // on (EdbEdits.LoadRemoves). set_loads, assign_object_loads (delete existing) and paste_object_loads on SAFE 20.1's
        // RC-PN were refused for it (every-option test, Ehab 2026-12-14).
        + @"|^(area|frame) .+ at .+: load off \("
        // A floor on corners that are joints of the file already (add_areas_between_lines, add_template's flat slab): the
        // same floor record SAFE 20.1 saved for one on new corners (02, 03), the corners' lists of connected objects taking
        // it as a beam's ends take a new beam (every-option rerun on SAFE 20.1's RC-PN, Ahmed 2026-12-17).
        + @"|^new area .+ at .+: floor [^()]+$"
        // A joint nothing stands on taken out with its plan point (merge_joints, a lone joint deleted): the exact undoing
        // of a lone joint put in (the derived "joint x at story" step above), its record and plan point out of their lists
        // (every-option rerun on SAFE 20.1's RC-PN, Ahmed 2026-12-17).
        + @"|^joint .+ at .+: taken out \(nothing stands on it\)$"
        // A beam's end moved under its own label: SAFE 20.1's own point move (safe20-edits5/01) without its relabel
        // (align_joints, reshape_object's beam end on SAFE 20.1's RC-PN, Ahmed 2026-12-17).
        + @"|^move point .+, beam .+ keeps its label$"
        // A joint's force taken off, one of several or the last: its record out of the joint's own list, as an area's and a
        // frame's load is above, and no list where none is left, as every joint of RC-PN with no force has it.
        + @"|^joint .+ at .+: force off in "
        + @"|^delete grid line |^rename grid system |^grid system .+: bubble size |^story .+: colour "
        // A label a deleted bay freed, taken by the new bay drawn in the same save (move_objects dz: the beam deleted at its
        // story and drawn again lower under its label): the new bay's label field put back from its stand-in, the same bay
        // label field the proven relabel step writes (EdbEdits.FreedLabels; every-option rerun on SAFE 20.1's RC-PN, Ahmed 2026-12-17).
        + @"|^labels .+ taken again after their deletes$|^new objects take the labels .+ their deleted bays freed$"
        // A story's height and the base's elevation: joints, frames and areas move in the leading fields SAFE's frame (14)
        // and shell (28) records keep where ETABS's do (EdbEdits.cs, from the SAFE thread's fork, Ahmed 2026-12-17).
        + @"|^story [^:]+ height |^base .+ elevation "
        // A slab property the file has, changed in place, and a deck, from the records SAFE 20.1's own RC-PN file holds
        // (its .f2k: COL with m11-m12 modifiers 100, Plank1 with one-way load distribution, Wall1 a wall, Deck1 a filled
        // deck) and the drop panel SAFE 20.1 itself saved (add drop slab property above): the same fields, set on another
        // record of the same class (define_shell_type and define_deck on RC-PN, SAFE every-option test, Ahmed 2026-12-17).
        + @"|^slab property .+ (slab type (Slab|Drop)|modelling type Shell(Thin|Thick)|one-way load distribution (on|off)|modifiers|material .+|made a wall \(Shell(Thin|Thick), [0-9.eE+-]+\))$|^wall property .+ (modifiers|material .+)$|^add deck property "
        // A slab, wall or deck property's notes: field 2 of its record, named Notes in SAFE 20.1's as in ETABS 23.2's (request
        // 17's U05), "" on every property of RC-PN (define_deck in the SAFE every-command test on RC-PN, Ahmed 2026-12-17).
        + @"|^shell property .+: (notes|colour) "
        // A point spring or section cut taken out of its list: the exact undoing of one put in (add point spring, add
        // section cut above), the last spring no joint uses or a cut of a proven shape (define_spring delete and
        // define_section_cut delete, every-option rerun on SAFE 20.1's RC-PN, Ahmed 2026-12-17).
        + @"|^delete (point spring|section cut) "
        // A material's modal damping ratio and notes: fields of the MaterialProperty record (format 3) SAFE 20.1 itself
        // keeps, with the same names ETABS's has (Notes, Damping > MaterialDamping format 1 > ModalRatio); and the merge
        // tolerance, field 1 of SAFE 20.1's DimensionData record, which SAFE's own export of the same RC-PN model gives as
        // PREFERENCES - TOLERANCE MergeTol=0.1 next to MaxInclVertCol=1 and MaxInclHorzBmFlr=20 (fields 2 and 3), in the
        // file's own length unit (define_material_data and set_program_form, every-command test on SAFE 20.1's RC-PN,
        // Ahmed 2026-12-17).
        + @"|^material .+: (modal damping |notes "")|^merge tolerance "
        // A level beam reversed: its two joints swapped, axes 1 and 3 turned round and a bay of its plan points the other
        // way, the records SAFE 20.1's own beams (02, its beam bay list) hold as ETABS's do (EdbEdits.ReverseFrame; reverse
        // on SAFE 20.1's RC-PN, Ahmed 2026-12-17).
        + @"|^reverse beam .+ at .+ \(joint "
        // A joint's added mass: the JointMass record SAFE 20.1 itself saved on joint 1 (Ehab's joint-mass.FDB, issue 784,
        // 2026-12-17), written as ETABS's with SAFE's last two numbers (EdbEdits.SetJointMass).
        + @"|^joint .+: added mass [0-9]"
        // A slab rebar object drawn, changed or deleted: the SlabRebar@3 record SAFE 20.1 itself saved (Ehab's slab-rebar,
        // -b, -size and -spacing saves, issue 784, 2026-12-21; EdbEdits.SetSafe20SlabRebar).
        + @"|^slab rebar .+ (drawn|changed|deleted)$"
        // A slab panel and a support line, a guess in every program's file, said so by the step itself (EdbSave.Panels.cs, 2026-12-24).
        + @"|^(slab panel|support line) .+ (drawn|changed|deleted)( \[not proven\])?$"
        // A tendon's strands, jacking stress and losses changed in place, as SAFE 20.1 saved tendon-2 and tendon-loss (Ehab's
        // saves, issue 784, 2026-12-21; EdbEdits.SetSafe20TendonLoad).
        + @"|^tendon .+ at .+: strands [0-9]+, jacking [-0-9.E+]+, (Percent|Fixed|Detailed) losses(, layer (Other|A|B))?$"
        // A tendon drawn: the S_TendonObject@3 record SAFE 20.1 itself saved, its two new joints joined to it (Ehab's
        // tendon-new.FDB, issue 784, 2026-12-20; EdbEdits.DrawSafe20Tendon). Deleted: the same save the other way round, the
        // tendon off the list and off its joints as ETABS deletes one (EdbEdits.DeleteTendon).
        + @"|^draw tendon .+ at .+: .+ x [0-9]+$|^delete tendon .+ at "
        // A strip taken off: his strip-new.FDB the other way round (issue 784, 2026-12-17; EdbEdits.CheckSafe20StripUncrossed).
        + @"|^strip .+ taken off$"
        // An area's moment release along one edge: the ShellEdgeRelease record SAFE 20.1 itself saved for edge 1 of slab 1
        // (Ehab's area-edge-release.FDB, issue 784, 2026-12-21), the same record as ETABS's (EdbEdits.SetEdgeRelease).
        + @"|^area .+: edge release edge [0-9]+ moment( taken off)?$"
        // A point's punching shear location (and check): joint field 49 and PunchResult@1 field 197, as SAFE 20.1 itself
        // saved joint 1 made Interior (Ehab's punching-ow.FDB, issue 784, 2026-12-17; EdbEdits.SetSafe20Punching).
        + @"|^(set|take away) the punching shear overwrite at point "
        // An area's added mass: the ShellMass record SAFE 20.1 itself saved on slab 1 (Ehab's area-mass.FDB, issue 784,
        // 2026-12-21), the same record as ETABS's (EdbEdits.SetAreaMass).
        + @"|^area .+: added mass [0-9]"
        // A second mass source: Define > Mass Source > Add New as SAFE 20.1 itself saved MsSrc2 (Ehab's mass-source.FDB, issue
        // 784, 2026-12-17), a copy of MsSrc1 with its own name, GUID and values (EdbEdits.AddMassSource).
        // The slab design preferences' shear factor, top clear cover and code, and the least tension rebar for cracking, as SAFE
        // 20.1 itself saved slab-pref, slab-pref-cover, slab-pref-code and cracking (Ehab's saves, issue 784, 2026-12-22;
        // EdbEdits.SetSafe20SlabPreference, SetSafe20DesignCode, SetAnalysisOption).
        + @"|^slab design (preference|code) |^least (tension|compression) rebar for cracking "
        + @"|^add mass source "
        // A column section's drop panel and capital, a tee's design flange, a beam's design overwrites, Rigid Diaphragm At
        // Top, Ignore Vertical Offsets, and a long term crack's creep from the material with its age: each value of SAFE 20.1's
        // own forms as it saved them (Ehab's last-values-1 and -2.FDB, 2026-12-23; EdbSafeValues).
        // A new concrete tee as SAFE 20.1 saved its own (TEE2 of the same file); EdbEdits.SafeShapes.cs says which tees and General
        // sections no save has confirmed.
        + @"|^add SAFE section "
        + @"|^frame section .+: (drop panel and column capital|design flange)$|^beam .+: design overwrites$|^analysis modeling options: |^load case .+: floor cracking analysis, long term$"
        // A concrete trapezoid or circle and a steel I's fillet radius (and the steel I itself, "add steel " above): the
        // FrameSection@14 records SAFE 20.1 itself saved (Ehab's sec-trapezoid, sec-circle, sec-steel-i and
        // sec-steel-i-fillet.FDB, issue 784, 2026-12-22, and sec-steel-i-2.FDB with its notes, 2026-12-23; EdbEdits.Safe20Sections.cs). A section's colour is the Color
        // field each of them has.
        + @"|^add (trapezoid|circle) section |^frame section .+: (fillet radius |colour |notes )",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The steps written into SAFE 20.1's file that no SAFE save shows and that rest on another program's save of the
    /// same record (Ahmed 2026-12-23, EdbEdits.Unproven.cs). The writer names each one, and the save tells the engineer.</summary>
    public static bool Safe20Unproven(string what) => Safe20UnprovenStep.IsMatch(what);
    static readonly System.Text.RegularExpressions.Regex Safe20UnprovenStep = new(
        @"^(wall|slab) property .+ of [0-9]+ layers$|^wall property .+: automatic rigid zone (Yes|No)$|^add auto select list |^display colours: |^add linear link |^(add|change|delete) table set |^new column .+ \(brace\)$|^new area .+: made an opening$|^area .+: no opening any more$|^new area .+: wall [^(]+$|^label [0-9]+ new objects with the labels the relabel freed$|^add slab slab property |^label [^ ]+ for area [^ ]+ on |^section .+: bar sizes |^strip .+: widths|^wall property .+ (thickness|modelling type) "
        // A slab made another type or a membrane, and a deck given another type or other values: ETABS 23.2's own changes (GP5b), in
        // the same fields of SAFE 20.1's record (EdbEdits.ShellReshape.cs, 2026-12-23).
        + @"|^slab property .+ (slab type (Stiff|Mat|Footing|Ribbed|Waffle|Slab|Drop), .+|modelling type Membrane)$|^deck property .+ (changed \(.+\)|material .+|modifiers)$"
        // ETABS's own saves of the same records (E8 project information and log, E6 case order, the small sample's dimension
        // lines), which SAFE 20.1's file holds in the same shape (a new SAFE model's first save, 2026-12-23).
         // A grid line moved, or its bubble's side and the line shown or hidden: the places in its record a new grid line's go
         // to, which SAFE keeps as ETABS does. No save of SAFE shows either changed.
         + @"|^move grid line |^grid line .+: bubble "
        + @"|^project information |^comments and log$|^load case order |^(add|delete) dimension line |^joint .+: (load size|include in analysis mesh) |^area .+ at .+: slab design overwrites, |^SAFE section |^frame section .+: (size|material) "
        // The values of SAFE's own forms whose place is found from the nearest evidence (EdbSafeValues, 2026-12-23).
        + @"|^(point|line|area) spring .+: |^slab property .+: orthotropic |^load case .+: (floor cracking analysis$|Load Case Data, )|^beam .+: design overwrites, cover from the preferences$|^active degrees of freedom "
        // The run record's and the dimension record's items (EdbEdits.RunOptions.cs), rebar and tendon sizes changed, a strip moved.
        + @"|^analysis option |^tolerance |^rebar size .+: |^tendon section .+: |^strip .+: other points"
        // An area's assignments whose fields SAFE 20.1's record has with ETABS's values in them (RC-PN, 2026-12-24).
        + @"|^area .+: (auto edge constraint|restraints added on its edges|local axis angle|rib location) "
        // A load case changed (EdbEdits.CaseChanges.cs) and a line spring renamed or deleted (EdbEdits.LineSprings.cs).
        + @"|^add (modal Ritz|staged construction) case |^load case .+: (made |loads |starts from |geometric nonlinearity |MAXMODES |MINMODES |EIGEN|hyperstatic of |taken off )|^(rename|delete) line spring "
        // A combination of the file given another type, other loads or notes (EdbEdits.ChangeCombination), and the patterns' order.
        + @"|^combination .+: |^add range add combination |^load pattern order "
        // A group's colour is the number SAFE's own saves give a new group (EdbEdits.SetGroupColour).
        + @"|^group .+: colour "
        // An assignment or load an object has, given another value (EdbSave.AssignWords.cs and EdbEdits.AssignChanges.cs, 2026-12-23):
        // ETABS's own places of the same fields in SAFE's frame, area and joint records, read back after the write.
        + @"|^frame .+: (nonprismatic parameters |auto mesh |floor mesh |column splice |rebar ratio for creep |output stations every |(UNIFF|TRAPF|UNIFM|TRAPM) [XY] in )|^area .+: (local axis angle |insertion point |non-uniform load |material overwrite |floor mesh |wall mesh |rebar ratio for creep |[^ ]+ in direction )"
        // Shell uniform load sets, grid systems with their place, and reference points and planes: SAFE's own forms have each
        // (Ehab's SAFE 20.1 pictures), and its records are ETABS's class and format (every-button run, Ahmed 2026-12-30).
        + @"|^(add )?shell uniform load set |^area .+: load set |^add (a |cartesian |cylindrical )?grid system |^grid system .+: (origin |stories )|^delete grid system |^(add|delete) (reference (plane|point)|general grid line) "
        + @"|^joint .+: (UX|UY|UZ|RX|RY|RZ)( (UX|UY|UZ|RX|RY|RZ))*$|^joint .+: ground displacement off in "
        // The kinds ETABS's AS1a to AS1c showed the same day (EdbEdits.AssignKinds.cs, EdbEdits.EdgeRelease.cs).
        + @"|^frame .+: (tension limit |material overwrite |considered for floor cracking |insertion point .*(mirror [23]|local offsets)|stiffness (not )?transformed |self weight option |end offsets back to automatic)"
        // A beam, a floor's edge or a wall's edge made a curve, as ETABS's own saves have it (EdbSave.Geometry.cs; Ahmed 2027-01-02).
        + @"|^(beam .+ at .+|edge [0-9]+ of (floor|wall) .+): ((Circular|Multilinear|Spline|Bezier) Curve through [0-9]+ points|Straight Line)$"
        + @"|^area .+: (considered for floor cracking |thickness overwrites |joint offsets |edge release )|^joint .+: temperature ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    static EdbEdits.DeckOfType DeckOf(ShellSection sp) =>
        new EdbEdits.DeckOfType(sp.Get("DECKTYPE")!, sp.Get("CONCMATERIAL"), sp.Get("DECKMATERIAL"), sp.Number("DECKSLABDEPTH"), sp.Number("DECKRIBDEPTH"),
            sp.Number("DECKRIBWIDTHTOP"), sp.Number("DECKRIBWIDTHBOTTOM"), sp.Number("DECKRIBSPACING"), sp.Number("DECKSHEARTHICKNESS"), sp.Number("DECKUNITWEIGHT"),
            sp.Number("SHEARSTUDDIAM"), sp.Number("SHEARSTUDHEIGHT"), sp.Number("SHEARSTUDFU"));

    static List<(string What, Action<EdbEdits> Step)> Plan(StructuralModel was, StructuralModel now, EdbModel.ObjectNames names, List<string> refused, List<string> edits, Dictionary<string, string> autos, Func<string, bool> outlined, MadeInSave madeHere)
    {
        var plan = new List<(string, Action<EdbEdits>)>();
        void Do(string what, Action<EdbEdits> step) { plan.Add((what, step)); edits.Add(what); }
        void No(string what) => refused.Add(what + " is not written into the .EDB by the Engine yet");
        // Definition deletes run before every other step, users before what they use (combinations, cases, patterns,
        // slab/wall properties, frame sections, materials), each list from its end: a definition is taken from the end of
        // its list (EdbEdits.DeleteMaterial and the rest), so nothing added in the same save may come after it first.
        // A section or material still in use in the file goes last instead (InUse, 2026-12-30).
        var deletes = new List<(int Order, string What, Action<EdbEdits> Step)>();
        var storyDeletes = new List<(string What, Action<EdbEdits> Step)>();
        var goneJoints = JointsThatGo(was, now);
        var afterLabels = new List<(string What, Action<EdbEdits> Step)>(); // assignments of labels defined in the same save
        void Delete(int order, string what, Action<EdbEdits> step) { deletes.Add((order, what, step)); edits.Add(what); }
        const int InUse = 10; // added to the order of a section or material the file's own objects or sections still use
        void Late(string what, Action<EdbEdits> step) => afterLabels.Add((what, step));
        // A code load names stories (its top and bottom, a user load's story and diaphragm): on a story this save adds it is
        // written after the story is there (every command of the run copy in one save, 2026-12-23: "The model has no story").
        // The same for a diaphragm made in this save, which user loads name (Ahmed 2026-12-24).
        var newStories = now.Stories.Any(st => was.Stories.All(x => x.Name != st.Name)) || now.Diaphragms.Any(d => was.Diaphragms.All(x => x.Name != d.Name));
        void CodeLoad(string what, Action<EdbEdits> step) { if (newStories) Late(what, step); else Do(what, step); }
        // On SAFE 20.1 a new object's corners are found by where they are, never by name: SAFE renames a plan point it
        // moves and gives the old name to the next point drawn (safe20-edits5/01 to 04, Ehab 2026-12-06).
        // A joint the writer adds on the base story gets the pinned restraint ETABS gives a new base joint (R02); the
        // Engine's own restraint for that point is then put on it, free or fixed as well (a wall or floor drawn on new
        // corners at the base, divided walls: every-button test 2026-12-06).
        void EngineBaseRestraint(EdbEdits e, string joint, string point, string story)
        {
            if (now.StoryIndex(story) != 0) return;
            var r = now.PointOn(point, story)?.Restraint ?? "";
            var set = r.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (set.Count == 0) e.RemoveRestraint(joint);
            else if (EdbEdits.RestraintCode(set) is null) throw new NotSupportedException($"restraint {r} on a new base joint is not written into the .EDB by the Engine yet");
            else e.SetRestraint(joint, set);
        }

        // Load patterns: new ones of a type the model has.
        var patterns = was.LoadPatterns.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var p in now.LoadPatterns.Where(p => !patterns.Contains(p.Name)))
        {
            var type = Array.FindIndex(PatternTypes, t => t.Equals(p.Type, StringComparison.OrdinalIgnoreCase));
            // A notional pattern carries its base pattern, ratio and direction (L08); no other pattern has words of its own.
            var notional = type == 12 ? Notional(p) : null;
            if (type <= 0 || p.Extra.Count > 0 && notional is null) { No($"load pattern {p.Name} ({p.Type})"); continue; }
            var sw = p.SelfWeight;
            Do($"add load pattern {p.Name} ({p.Type})", e => { if (type == EdbEdits.PrestressFinalPattern) e.AddPrestressFinalPattern(p.Name, sw); else e.AddLoadPattern(p.Name, type, sw); if (notional is { } n) e.SetNotional(p.Name, n.Base, n.Ratio, n.Dir); });
        }
        // A pattern the file has, given another type or self weight multiplier in Define > Load Patterns (EdbEdits.ChangeLoadPattern;
        // SAFE every-option test on Ehab's SAFE 20.1 RC-PN, Ahmed 2026-12-17).
        foreach (var p in now.LoadPatterns.Where(p => patterns.Contains(p.Name)))
        {
            if (was.LoadPatterns.Find(x => x.Name == p.Name) is not { } old) continue;
            var typeChanged = !old.Type.Equals(p.Type, StringComparison.OrdinalIgnoreCase);
            var weightChanged = Math.Abs(old.SelfWeight - p.SelfWeight) > 1e-12;
            if (!typeChanged && !weightChanged) continue;
            var nt = Array.FindIndex(PatternTypes, t => t.Equals(p.Type, StringComparison.OrdinalIgnoreCase));
            var newNotional = typeChanged && nt == 12 ? Notional(p) : null;
            if (typeChanged && (nt <= 0 || p.Extra.Count > 0 && newNotional is null || old.Extra.Count > 0 && Notional(old) is null)) { No($"changing load pattern {p.Name} from {old.Type} to {p.Type}"); continue; }
            var (pn, sw) = (p.Name, p.SelfWeight);
            if (typeChanged) Do($"load pattern {pn}: type {p.Type} (was {old.Type})", e => { e.ChangeLoadPattern(pn, nt, weightChanged ? sw : null); if (newNotional is { } n) e.SetNotional(pn, n.Base, n.Ratio, n.Dir); });
            else Do($"load pattern {pn}: self weight {E2kText.Number(sw)}", e => e.ChangeLoadPattern(pn, null, sw));
        }
        // A notional pattern the file has, with another base pattern, ratio or direction: its fields 12-14 (J02).
        foreach (var p in now.LoadPatterns.Where(p => patterns.Contains(p.Name) && p.Type.Equals("Notional", StringComparison.OrdinalIgnoreCase)))
        {
            if (was.LoadPatterns.Find(x => x.Name == p.Name) is not { } old || old.Extra.SequenceEqual(p.Extra) || !old.Type.Equals(p.Type, StringComparison.OrdinalIgnoreCase)) continue;
            if (Notional(p) is not { } n) { No($"changing load pattern {p.Name} ({string.Join(" ", p.Extra)})"); continue; }
            Do($"set notional load {p.Name} ({n.Base}, {E2kText.Number(n.Ratio)}, {n.Dir})", e => e.ChangeNotional(p.Name, n.Base, n.Ratio, n.Dir));
        }

        // Code loads on patterns (set_lateral_load): ETABS's own automatic lateral load record, written when the line it
        // reads back to is not the file's already; one the file has that the Engine took off is taken off. The Engine's
        // story forces (the pattern's joint loads) are its preview and are not written: ETABS works them out on its run.
        var fileAuto = AutoLines(was);
        var nowAuto = AutoLines(now);
        foreach (var p in now.LoadPatterns.Where(p => p.Auto is not null))
        {
            if (EdbAutoLoads.Line(now, p, out var why) is not { } line) { No($"the {p.Auto!.Kind.ToLowerInvariant()} code {p.Auto.Code} on {p.Name} ({why})"); continue; }
            var normal = string.Join("\n", line.Split('\n').Select(Normal));
            autos[p.Name] = normal;
            if (fileAuto.TryGetValue(p.Name, out var have) && Covers(have, normal)) continue;
            var parts = normal.Split('\n');
            var (name, tokens) = (p.Name, E2kText.Tokenize(parts[0]));
            double? angle = parts.Length > 1 && E2kText.TryNumber(E2kText.Value(E2kText.Tokenize(parts[1]), "ANGLE"), out var an) ? an : null;
            if (E2kText.Unquote(tokens[2]) == "User Loads")
            {
                var all = parts.Select(x => (IReadOnlyList<string>)E2kText.Tokenize(x)).ToList();
                CodeLoad($"{name}: user loads, as ETABS's own User Loads, one row per story and diaphragm", e => e.SetUserLoads(name, all));
                continue;
            }
            CodeLoad($"{name}: {p.Auto!.Code} {p.Auto.Kind.ToLowerInvariant()}, as ETABS's own automatic load {E2kText.Unquote(tokens[2])}", e => e.SetAutoLateral(name, tokens, angle));
        }
        // A code load the forms set as rows of ETABS's auto load tables (EdbSave.AutoLoadRows.cs, Ahmed 2026-12-05).
        AutoRowPlan(now, fileAuto, nowAuto, autos, CodeLoad);
        foreach (var (pattern, lines) in fileAuto)
        {
            // A deleted pattern's own code load goes with it, taken off before the pattern is deleted (every-button test,
            // 2026-12-06: CPM-EQ and CPM-WIND deleted with their codes on).
            if (!now.LoadPatterns.Exists(x => x.Name == pattern) && lines.Any(l => l.StartsWith("SEISMIC ", StringComparison.Ordinal) || l.StartsWith("WIND ", StringComparison.Ordinal)))
            {
                autos[pattern] = "";
                Delete(3, $"{pattern}: its code load taken off with it", e => e.RemoveAutoLateral(pattern));
                continue;
            }
            if (now.LoadPatterns.Find(x => x.Name == pattern) is not { Auto: null }) continue;
            if (autos.ContainsKey(pattern)) continue;
            if (nowAuto.TryGetValue(pattern, out var keptAuto) && keptAuto.SequenceEqual(lines)) continue;
            // Only the top or bottom story moved off a story that is deleted (S04): the story delete moves it as ETABS did.
            if (keptAuto is not null && keptAuto.Count == lines.Count && keptAuto.Zip(lines).All(x => x.First == x.Second || OnlyStoryGone(x.Second, x.First, now.Stories.Select(st => st.Name).ToHashSet(StringComparer.Ordinal)))) continue;
            if (nowAuto.ContainsKey(pattern)) { Kept(pattern, keptAuto!); continue; }
            autos[pattern] = "";
            Do($"{pattern}: its code load taken off", e => e.RemoveAutoLateral(pattern));
        }
        // A code load the Engine holds only as its text lines (a model put in place from text, edit_model_text), new to the
        // file: written from those lines too.
        foreach (var (pattern, lines) in nowAuto)
            if (!fileAuto.ContainsKey(pattern) && !autos.ContainsKey(pattern) && now.LoadPatterns.Find(x => x.Name == pattern) is { Auto: null }) Kept(pattern, lines);
        // The Engine's own lines of a code load (the reader's words) written as ETABS's record, as set_lateral_load's are.
        void Kept(string pattern, List<string> lines)
        {
            var main = lines.Where(l => !l.StartsWith("WINDEXPOSURE ", StringComparison.Ordinal)).ToList();
            if (main.Count == 0) { No($"the automatic load lines of {pattern} (exposure only)"); return; }
            var tokens = E2kText.Tokenize(main[0]);
            autos[pattern] = string.Join("\n", lines);
            if (tokens.Count > 2 && E2kText.Unquote(tokens[2]) == "User Loads")
            {
                var all = main.Select(x => (IReadOnlyList<string>)E2kText.Tokenize(x)).ToList();
                CodeLoad($"{pattern}: user loads from its lines, as ETABS's own User Loads", e => e.SetUserLoads(pattern, all));
                return;
            }
            var exposure = lines.Where(l => l.StartsWith("WINDEXPOSURE ", StringComparison.Ordinal)).ToList();
            if (exposure.Count > 1) { No($"the automatic wind load of {pattern} at {exposure.Count} angles"); return; }
            double? angle = exposure.Count == 1 && E2kText.TryNumber(E2kText.Value(E2kText.Tokenize(exposure[0]), "ANGLE"), out var an) ? an : null;
            CodeLoad($"{pattern}: its code load from its lines, as ETABS's own automatic load {E2kText.Unquote(tokens[2])}", e => e.SetAutoLateral(pattern, tokens, angle));
        }
        foreach (var p in Enumerable.Reverse(was.LoadPatterns).Where(p => now.LoadPatterns.All(q => q.Name != p.Name)))
        {
            // A pattern still in use takes its frame, area and joint loads with it, as SAFE 20.1 deletes one (safe20-edits5/02,
            // Ehab 2026-12-06): they go first, and the load lines are not asked for again below.
            var pname = p.Name;
            if (was.LineLoads.Any(l => l.Pattern == pname) || was.AreaLoads.Any(l => l.Pattern == pname) || was.PointLoads.Any(l => l.Pattern == pname))
                Delete(1, $"remove the loads in pattern {pname}", e => e.RemovePatternLoads(pname));
            Delete(3, $"delete load pattern {pname}", e => e.DeleteLoadPattern(pname));
        }
        var goneLoadPatterns = was.LoadPatterns.Where(p => now.LoadPatterns.All(q => q.Name != p.Name)).Select(p => "LC \"" + p.Name + "\"").ToList();

        // Combinations: new linear-add or envelope ones of cases and other combinations, their notes and the default
        // design ones (Is Auto), as ETABS 23.2 saved each (request 13, K01-K06). A default design combination is not in
        // the text file (ETABS's .e2k leaves it out), so the file's are known by name (names.AutoCombos).
        var combos = was.Combos.Select(c => c.Name).Concat(names.AutoCombos).ToHashSet(StringComparer.Ordinal);
        // One of a load case this save makes too (or of another such combination) is written after the cases (2026-12-23).
        var newCases = now.LoadCases.Select(c => c.Name).Where(n => was.LoadCases.All(w => w.Name != n) && now.LoadPatterns.All(p => p.Name != n)).ToHashSet(StringComparer.Ordinal);
        var lateCombos = new HashSet<string>(StringComparer.Ordinal);
        static (int Kind, List<(string, bool, double)> Loads)? ComboOf(LoadCombo c)
        {
            var loads = new List<(string, bool, double)>();
            var ok = true;
            var kind = EdbEdits.LinearAddCombo;
            foreach (var l in c.Lines)
            {
                if (E2kText.Value(l, "TYPE") is { } type)
                {
                    kind = type.ToLowerInvariant() switch { "linear add" => EdbEdits.LinearAddCombo, "envelope" => EdbEdits.EnvelopeCombo, "absolute add" => EdbEdits.AbsoluteAddCombo, "srss" => EdbEdits.SrssCombo, "range add" => EdbEdits.RangeAddCombo, _ => -1 };
                    ok &= kind >= 0 && (l.Count == 2 || l.Count == 4 && l[2] == "NOTES");
                    continue;
                }
                // What design it is picked for is below (refused for all but the connection design until 2026-12-30).
                if (E2kText.Value(l, "DESIGN") is not null) continue;
                var combo = E2kText.Value(l, "LOADCOMBO");
                if ((E2kText.Value(l, "LOADCASE") ?? combo) is { } name && E2kText.Value(l, "SF") is { } sf && E2kText.TryNumber(sf, out var scale) && l.Count == 4) loads.Add((name, combo is not null, scale));
                else ok = false;
            }
            return ok && loads.Count > 0 ? (kind, loads) : null;
        }
        static string ComboWord(int kind) => kind switch { EdbEdits.EnvelopeCombo => "envelope", EdbEdits.AbsoluteAddCombo => "absolute add", EdbEdits.SrssCombo => "SRSS", EdbEdits.RangeAddCombo => "range add", _ => "linear add" };
        foreach (var c in now.Combos.Where(c => !combos.Contains(c.Name)))
        {
            if (ComboOf(c) is not var (kind, loads)) { No($"combination {c.Name}"); continue; }
            // A new combination converted to a nonlinear case in the same save (define_combination then Convert Combos to
            // Nonlinear Cases, every-button test 2026-12-06): it holds only that new case, so the case plan below makes both.
            if (loads is [(var only, false, 1.0)] && was.LoadCases.All(x => x.Name != only) && now.LoadCases.Find(x => x.Name == only) is { } nl
                && AnalysisDefs.ReadCase(nl).Type == "Nonlinear Static" && NotesOf(c) is null && !c.Auto) continue;
            var (cn, notes, auto, ct) = (c.Name, NotesOf(c), c.Auto, kind);
            var word = ComboWord(ct);
            if (loads.Any(l => l.Item2 ? lateCombos.Contains(l.Item1) : newCases.Contains(l.Item1))) lateCombos.Add(cn);
            Action<string, Action<EdbEdits>> add = lateCombos.Contains(cn) ? Late : Do;
            add($"add {word} combination {cn}{(auto ? " (default design)" : "")}", e =>
            {
                e.AddCombination(cn, loads, ct);
                if (notes is not null) e.SetCombinationNotes(cn, notes);
                if (auto) e.SetCombinationAuto(cn, true);
            });
        }
        // One the file has given another type or other loads (Modify/Show Combo), refused until 2026-12-23. One converted to a
        // nonlinear case is the case plan's below, and one that only lost what this save deletes is the deletes'.
        foreach (var c in now.Combos)
        {
            if (was.Combos.Find(w => w.Name == c.Name) is not { } before || ComboOf(before) is not var (kindWas, loadsWas) || ComboOf(c) is not var (kind, loads)) continue;
            if (kind == kindWas && loads.Count == loadsWas.Count && loads.Zip(loadsWas).All(p => p.First.Item1 == p.Second.Item1 && p.First.Item2 == p.Second.Item2 && Math.Abs(p.First.Item3 - p.Second.Item3) <= 1e-9 * Math.Max(1, Math.Abs(p.First.Item3)))) continue;
            if (loads is [(var only, false, 1.0)] && newCases.Contains(only) && now.LoadCases.Find(x => x.Name == only) is { } nl && AnalysisDefs.ReadCase(nl).Type == "Nonlinear Static") continue;
            var gone = loadsWas.Where(l => l.Item2 ? now.Combos.All(x => x.Name != l.Item1) && !names.AutoCombos.Contains(l.Item1) : now.LoadCases.All(x => x.Name != l.Item1) && (now.LoadPatterns.All(x => x.Name != l.Item1) || was.LoadCases.Exists(x => x.Name == l.Item1))).Select(l => (l.Item1, l.Item2)).ToList();
            var cn = c.Name;
            if (gone.Count > 0) Delete(0, $"combination {cn}: without {string.Join(", ", gone.Select(g => g.Item1))}, deleted in this save", e => e.FreeCombination(cn, gone));
            Action<string, Action<EdbEdits>> change = loads.Any(l => l.Item2 ? lateCombos.Contains(l.Item1) || was.Combos.All(w => w.Name != l.Item1) : newCases.Contains(l.Item1)) ? Late : Do;
            change($"combination {cn}: {ComboWord(kind)} of {string.Join(" + ", loads.Select(l => $"{N(l.Item3)} {l.Item1}"))}", e => e.ChangeCombination(cn, loads, kind));
        }
        // Picked for a design, or taken out of it (W30e's connection design, 2026-12-23; every design, 2026-12-30).
        foreach (var c in now.Combos)
            foreach (var (_, word, _) in DesignChoices.Combinations)
                if (DesignChoices.UsesOf(c, word) is var picked && !picked.SequenceEqual(was.Combos.Find(w => w.Name == c.Name) is { } old ? DesignChoices.UsesOf(old, word) : []))
                {
                    var cn = c.Name;
                    Action<string, Action<EdbEdits>> pick = lateCombos.Contains(cn) ? Late : Do;
                    pick($"combination {cn}: {(picked.Length > 0 ? $"in the {word} design, {string.Join(" and ", picked)}" : $"out of the {word} design")}", e => e.SetCombinationDesign(cn, word, picked));
                }
        // Notes given to, or taken from, a combination the file has.
        foreach (var c in now.Combos.Where(c => was.Combos.Any(w => w.Name == c.Name)))
            if (NotesOf(c) != NotesOf(was.Combos.First(w => w.Name == c.Name)))
            {
                var (cn, notes) = (c.Name, NotesOf(c));
                Do($"combination {cn}: notes", e => e.SetCombinationNotes(cn, notes));
            }
        foreach (var c in now.Combos.Where(c => c.Auto && was.Combos.Any(w => w.Name == c.Name))) { var cn = c.Name; Do($"combination {cn}: made a default design one", e => e.SetCombinationAuto(cn, true)); }
        foreach (var c in Enumerable.Reverse(was.Combos).Where(c => now.Combos.All(q => q.Name != c.Name))) Delete(1, $"delete combination {c.Name}", e => e.DeleteCombination(c.Name));

        // Materials: a new concrete, copied from a concrete the file has, with its own strength.
        foreach (var m in now.Materials.Where(m => was.Materials.All(w => w.Name != m.Name)))
        {
            // A rebar or tendon: a copy of one of the file's of that type (H07, H09 of batch H), given the Engine's values.
            if (m.Type is "Rebar" or "Tendon")
            {
                string[] values = ["GRADE", "WEIGHTPERVOLUME", "E", "A", "FY", "FU", "FYE", "FUE"];
                var kin = was.Materials.Where(w => w.Type == m.Type && now.Materials.Any(n => n.Name == w.Name)).ToList(); // kept ones: a renamed one is gone first
                var uni = Like(kin, m, values) ?? kin.FirstOrDefault();
                if (uni is null || m.Number("E") is null) { No($"material {m.Name} ({m.Type})"); continue; }
                var (g, wt, ev, av, fy, fu, fye, fue) = (m.Get("GRADE"), m.Number("WEIGHTPERVOLUME"), m.Number("E"), m.Number("A"), m.Number("FY"), m.Number("FU"), m.Number("FYE"), m.Number("FUE"));
                var (rebar, hard, ultimate, slope) = (m.Type == "Rebar", m.Number("STRAINATHARDENING"), m.Number("STRAINATULTIMATE"), m.Number("FINALSLOPE"));
                Do($"add {m.Type.ToLowerInvariant()} {m.Name}", e => { e.AddUniaxialMaterial(m.Name, uni!.Name); e.SetUniaxialMaterial(m.Name, g, wt, ev, av, fy, fu, fye, fue); if (rebar) e.SetRebarCurve(m.Name, hard, ultimate, slope); });
                continue;
            }
            // A steel: a copy of one of the file's steels (the run copy has A992Fy50 and A572Gr50), given the Engine's values.
            if (m.Type == "Steel")
            {
                // Only a steel the save keeps: a renamed one goes before the copy is made (every-option rerun 2026-12-15, CPM-MW1 -> CPM-MW2).
                var steels = was.Materials.Where(w => w.Type == "Steel" && now.Materials.Any(n => n.Name == w.Name)).ToList();
                var sl = Like(steels, m, ["FY", "FU", "GRADE"]) ?? steels.LastOrDefault();
                if (sl is null) { No($"material {m.Name} ({m.Type}, and the file has no steel to copy)"); continue; }
                var (g, wt, ev, uv, av) = (m.Get("GRADE"), m.Number("WEIGHTPERVOLUME"), m.Number("E"), m.Number("U"), m.Number("A"));
                var (fy, fu, fye, fue) = (m.Number("FY"), m.Number("FU"), m.Number("FYE"), m.Number("FUE"));
                var (hys, sst) = (m.Get("HYSTYPE"), m.Get("SSTYPE"));
                var (h1, h2, h3, h4) = (m.Number("STRAINATHARDENING"), m.Number("STRAINATMAXSTRESS"), m.Number("STRAINATRUPTURE"), m.Number("FINALSLOPE"));
                double?[] acc = [m.Number("IOTENSION"), m.Number("LSTENSION"), m.Number("CPTENSION"), m.Number("IOCOMPRESSION"), m.Number("LSCOMPRESSION"), m.Number("CPCOMPRESSION")];
                Do($"add steel {m.Name}", e =>
                {
                    e.AddSteelMaterial(m.Name, sl.Name);
                    e.SetMaterialValues(m.Name, g, wt, ev, uv, av);
                    e.SetSteelValues(m.Name, fy, fu, fye, fue, hys, sst, h1, h2, h3, h4, acc);
                });
                continue;
            }
            // Copied from a concrete the save keeps: one the Engine renamed or deleted goes before the copy is made (a
            // material renamed in the Engine reads as deleted plus added: every-button test 2026-12-06, CPM-C40 -> CPM-C45).
            var keptConcrete = was.Materials.Where(w => w.IsConcrete && now.Materials.Any(n => n.Name == w.Name)).ToList();
            var like = Like(keptConcrete, m, ["FC", "GRADE"]) ?? keptConcrete.LastOrDefault();
            if (!m.IsConcrete || like is null || m.Number("FC") is not { } fc) { No($"material {m.Name} ({m.Type})"); continue; }
            var (grade, weight, em, um, am) = (m.Get("GRADE"), m.Number("WEIGHTPERVOLUME"), m.Number("E"), m.Number("U"), m.Number("A"));
            var (chys, csst, cfc, cult, cslope) = (m.Get("HYSTYPE"), m.Get("SSTYPE"), m.Number("STRAINATFC"), m.Number("STRAINATULTIMATE"), m.Number("FINALSLOPE"));
            // The rest of its nonlinear line where it is not the copied concrete's: C30/37's strain at f'c beside 4000Psi's (a new ETABS model, 2027-01-01).
            var curveLike = NonlinearWords(like);
            var curveWords = names.Safe20 ? [] : NonlinearWords(m).Where(kv => curveLike.GetValueOrDefault(kv.Key) != kv.Value).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
            Do($"add concrete {m.Name}", e =>
            {
                e.AddConcreteMaterial(m.Name, like.Name, fc);
                e.SetMaterialValues(m.Name, grade, weight, em, um, am);
                e.SetSafe20ConcreteCurve(m.Name, chys, csst, cfc, cult, cslope); // SAFE 20.1 only (Ehab 2026-12-06)
                if (curveWords.Count > 0) e.SetMaterialNonlinear(m.Name, "Concrete", curveWords);
            });
        }
        foreach (var m in Enumerable.Reverse(was.Materials).Where(m => now.Materials.All(w => w.Name != m.Name))) Delete(was.FrameSections.Exists(f => f.Material == m.Name) || was.ShellSections.Exists(x => x.Get("MATERIAL") == m.Name) || SlabDefs.TendonSectionList(was).Exists(t => t.Material == m.Name) ? InUse + 6 : 6, $"delete material {m.Name}", e => e.DeleteMaterial(m.Name));
        // A material the file has, changed anywhere in its form (EdbSave.MaterialChanges.cs).
        MaterialChangePlan(was, now, names.Safe20 || names.Safe227, Do, No);

        // A material's modal damping ratio (its Damping Parameters row, MaterialDampingWords), on a new material after it is
        // added and on one the file has when it changed (series 3, 149b).
        foreach (var m in now.Materials)
        {
            var w = was.Materials.Find(x => x.Name == m.Name);
            var ratio = ModalRatio(m);
            if (w is null ? ratio == 0 : ratio == ModalRatio(w)) continue;
            var mn = m.Name;
            Do($"material {mn}: modal damping {N(ratio)}", e => e.SetMaterialModalDamping(mn, ratio));
        }

        // Frame sections: a new concrete rectangle, from a rectangle of the same material the file has.
        var nonprismaticWritten = new HashSet<string>(StringComparer.Ordinal);
        // Copies to a section designer section are written after every new section, as one may copy a section new in the
        // same save (every-button test 2026-12-06: CPM-ANGLE made, then Copy to SD Section on it).
        var sdCopies = new List<(string Name, string Source, List<double> Mods)>();
        var autoLists = new List<(FrameSection List, List<string> Sizes)>();
        var sdDrawn = new HashSet<string>(StringComparer.Ordinal);
        var composites = new List<FrameSection>(); // after every new section too, as an encased one names the steel in it
        var lengthM = ModelUnits.LengthM(was.Units.Length) ?? 1;
        StartSectionsPlan(was, Do);
        foreach (var f in now.FrameSections.Where(f => was.FrameSections.All(w => w.Name != f.Name)))
        {
            if (SafeShapePlan(was, now, f, outlined, Do, refused, names.Safe20 || names.Safe227)) continue;
            if (EdbEdits.OwnShape(f.Shape) > 0) { composites.Add(f); continue; }
            if (AutoSizes(f) is { Count: > 0 } listed) { autoLists.Add((f, listed)); continue; } // after every new section, as it takes them by name
            if (SdCopySource(now, f) is { } sdSource) { sdCopies.Add((f.Name, sdSource, FrameModifiers(f.Lines))); continue; }
            if (SdOneRectangle(now, f) is not null || SdDrawnShapes(now, f, out var sdWhy) is not null) { sdDrawn.Add(f.Name); continue; }
            if (sdWhy.Length > 0) { No($"frame section {f.Name} (SD Section: {sdWhy})"); continue; }
            static bool Rect(FrameSection x) => x.Shape.Equals("Concrete Rectangular", StringComparison.OrdinalIgnoreCase);
            // A nonprismatic section from its NONPRISMATICSECTION lines (NonprismaticLines), as ETABS 23.2 saved V02 and V02b
            // of the big test (every-button test 2026-12-06). ETABS's placeholder sizes in the record were saved in metres.
            if (f.Shape.Equals(NonprismaticShape, StringComparison.OrdinalIgnoreCase) && f.Tables is null)
            {
                if (NonprismaticSegments(now, f.Name) is not { } segments) { No($"frame section {f.Name} (Nonprismatic, its segments)"); continue; }
                if (EdbEdits.NonprismaticSeed(was.Units.Force, was.Units.Length) is not { } npSeed) { No($"frame section {f.Name} (Nonprismatic) in a model in {was.Units.Force}, {was.Units.Length}: ETABS's own record is known in kN, m (V02) and N, mm (E1) only"); continue; } // ETABS itself
                var npMods = FrameModifiers(f.Lines);
                nonprismaticWritten.Add(f.Name);
                Do($"add nonprismatic section {f.Name} of {segments.Count} segment(s)", e => { e.AddNonprismaticSection(f.Name, segments, npSeed); e.SetFrameSectionModifiers(f.Name, npMods); });
                continue;
            }
            // A steel channel or tube by the values of the shape drawn alone (EdbEdits.AddSteelProfile, 2026-12-23).
            // On a SAFE file the copy is of a concrete column: a beam rectangle after it in the list stopped the save (2026-12-30).
            if (f.Shape is "Steel Channel" or "Steel Tube" && ((names.Safe20 || names.Safe227 ? was.FrameSections.LastOrDefault(w => Rect(w) && outlined(w.Name) && DefineTables.Rebar(was, w.Name)?.GetValueOrDefault("TYPE") == "Column") : null)
                ?? was.FrameSections.LastOrDefault(w => Rect(w) && (!names.Safe20 || outlined(w.Name))) ?? was.FrameSections.LastOrDefault()) is { } profileLike)
            {
                var tube = f.Shape == "Steel Tube";
                if (f.Number("D") is not { } pd || f.Number("B") is not { } pb || f.Number("TF") is not { } ptf || f.Number("TW") is not { } ptw) { No($"frame section {f.Name} ({f.Shape})"); continue; }
                var profileMods = FrameModifiers(f.Lines);
                Do($"add {f.Shape.ToLowerInvariant()} {f.Name} {N(pd)} x {N(pb)}{SizeNotProven(EdbEdits.SteelProfileDoubt)}", e => { e.AddSteelProfile(f.Name, profileLike.Name, f.Material, tube, pd, pb, ptf, ptw, lengthM); e.SetFrameSectionModifiers(f.Name, profileMods); });
                continue;
            }
            // SAFE 20.1's own steel I, trapezoid and circle (EdbEdits.Safe20Sections.cs, Ehab's four section saves of 2026-12-22),
            // on a copy of a concrete column rectangle.
            if (names.Safe20 && f.Shape is "Steel I/Wide Flange" or "Concrete Trapezoid" or "Concrete Circle" || !names.Safe20 && f.Shape == "Concrete Circle")
            {
                var columns = was.FrameSections.Where(w => Rect(w) && outlined(w.Name) && DefineTables.Rebar(was, w.Name)?.GetValueOrDefault("TYPE") == "Column").ToList();
                var column = columns.LastOrDefault(w => w.Material == f.Material) ?? columns.LastOrDefault();
                if (column is null) { No($"frame section {f.Name} ({f.Shape}: the file has no concrete column rectangle to copy)"); continue; }
                var safeMods = FrameModifiers(f.Lines);
                if (f.Shape == "Steel I/Wide Flange")
                {
                    if (f.Number("D") is not { } h || f.Number("B") is not { } w || f.Number("TF") is not { } fl || f.Number("TW") is not { } web) { No($"frame section {f.Name} ({f.Shape})"); continue; }
                    // A bottom flange of its own as SAFE 20.1 saved sec-steel-i-2.FDB (Ehab, 2026-12-23); a fillet comes after it.
                    double bw = f.Number("BB") ?? f.Number("BBOTTOM") ?? w, bf = f.Number("TFB") ?? f.Number("TFBOTTOM") ?? fl;
                    if (EdbEdits.Safe20SteelIUnknown(h, w, fl, web, bw, bf) is { } why) { refused.Add($"frame section {f.Name}: {why}"); continue; }
                    Do($"add steel I {f.Name} {N(h)} x {N(w)} like {column.Name}", e => { e.AddSafe20SteelI(f.Name, column.Name, f.Material, h, w, fl, web, lengthM, bw, bf); e.SetFrameSectionModifiers(f.Name, safeMods); });
                }
                else if (f.Shape == "Concrete Circle")
                {
                    if (f.Number("D") is not { } dia) { No($"frame section {f.Name} ({f.Shape})"); continue; }
                    var ring = DefineTables.Rebar(now, f.Name);
                    if (ring is not null && ring.GetValueOrDefault("TYPE") == "Beam") { No($"frame section {f.Name} ({f.Shape} as a beam, which the program's form does not offer)"); continue; }
                    if (EdbEdits.Safe20CircleUnknown(dia) is { } why) { refused.Add($"frame section {f.Name}: {why}"); continue; }
                    Do($"add circle section {f.Name} {N(dia)} like {column.Name}", e => { e.AddSafe20Circle(f.Name, column.Name, f.Material, dia, ring, lengthM); e.SetFrameSectionModifiers(f.Name, safeMods); });
                }
                else
                {
                    if (f.Number("D") is not { } h || f.Number("B") is not { } wt || f.Number("BB") is not { } wb) { No($"frame section {f.Name} ({f.Shape})"); continue; }
                    if (EdbEdits.Safe20TrapezoidUnknown(h, wt, wb) is { } why) { refused.Add($"frame section {f.Name}: {why}"); continue; }
                    Do($"add trapezoid section {f.Name} {N(h)} x {N(wt)} / {N(wb)} like {column.Name}", e => { e.AddSafe20Trapezoid(f.Name, column.Name, f.Material, h, wt, wb, lengthM); e.SetFrameSectionModifiers(f.Name, safeMods); });
                }
                continue;
            }
            // A steel angle (EdbEdits.AddSteelAngle, V01 and V04-V06 of the big test; every-button test 2026-12-06, CPM-ANGLE),
            // on the same copy as a steel I. ETABS's own values since 2026-12-22 (Ahmed: "it should be matched").
            if (f.Shape == "Steel Angle" && (was.FrameSections.LastOrDefault(Rect) ?? was.FrameSections.LastOrDefault()) is { } angleLike)
            {
                if (f.Number("D") is not { } ad || f.Number("B") is not { } ab || f.Number("TF") is not { } atf || f.Number("TW") is not { } atw) { No($"frame section {f.Name} ({f.Shape})"); continue; }
                if (!(atf > 0 && atw > 0 && atf < ad && atw < ab)) { No($"frame section {f.Name} ({f.Shape} of these sizes)"); continue; }
                var angleSaid = SizeNotProven(EdbEdits.AngleUnknown(ad, ab, atf, atw, lengthM));
                var angleMods = FrameModifiers(f.Lines);
                Do($"add steel angle {f.Name} {N(ad)} x {N(ab)} x {N(atf)} like {angleLike.Name}{angleSaid}", e => { e.AddSteelAngle(f.Name, angleLike.Name, f.Material, ad, ab, atf, atw, lengthM); e.SetFrameSectionModifiers(f.Name, angleMods); });
                continue;
            }
            // A tee, a double angle, a double channel or a rod of the engineer's own sizes, as ETABS's own (SHAPES, 2026-12-31).
            if (was.Target == ProgramOptions.Etabs && f.Shape is "Steel Tee" or "Steel Double Angle" or "Steel Double Channel" or "Steel Rod")
            {
                if (f.Number("D") is not { } depth || f.Shape != "Steel Rod" && (f.Number("B") is null || f.Number("TF") is null || f.Number("TW") is null)) { No($"frame section {f.Name} ({f.Shape})"); continue; }
                var (width, flange, wall, gap, shapeMods) = (f.Number("B") ?? depth, f.Number("TF") ?? 0, f.Number("TW") ?? 0, f.Number("DIS") ?? 0, FrameModifiers(f.Lines));
                Do($"add {f.Shape.ToLowerInvariant()} {f.Name} {N(depth)}{(f.Shape == "Steel Rod" ? "" : " x " + N(width))}", e => { e.AddSteelShape(f.Name, f.Shape, f.Material, depth, width, flange, wall, gap, lengthM); e.SetFrameSectionModifiers(f.Name, shapeMods); });
                continue;
            }
            // A steel I with equal flanges or a steel pipe, built on a copy of the last frame section of the file
            // (EdbEdits.AddSteelSection), with ETABS's own values since 2026-12-22 (Ahmed: "it should be matched").
            if (f.Shape is "Steel I/Wide Flange" or "Steel Pipe" && (was.FrameSections.LastOrDefault(Rect) ?? was.FrameSections.LastOrDefault()) is { } anyLike)
            {
                var sp = f.Shape == "Steel Pipe";
                // A pipe's wall is T in ETABS's own line (T02) and TW in the Engine's define_frame_shape (every-button test
                // 2026-12-06: CPM-PIPE refused on the run copy): either is the wall.
                var (sd, sb, stf, stw) = sp ? (f.Number("D"), f.Number("D"), 0.0, f.Number("T") ?? f.Number("TW")) : (f.Number("D"), f.Number("B"), f.Number("TF") ?? double.NaN, f.Number("TW"));
                // The bottom flange, when it is not the top one (RI3 of NPZ8, 2026-12-31).
                var (low, lowT) = sp ? (0, 0) : (f.Number("BB") ?? f.Number("BBOTTOM") ?? sb ?? 0, f.Number("TFB") ?? f.Number("TFBOTTOM") ?? stf);
                var unequal = !sp && (low != sb || lowT != stf);
                if (sd is not { } dd || sb is not { } bb || stw is not { } tww || double.IsNaN(stf)) { No($"frame section {f.Name} ({f.Shape})"); continue; }
                var smods = FrameModifiers(f.Lines);
                if (!(tww > 0 && (sp ? 2 * tww < dd : stf > 0 && lowT > 0 && stf + lowT < dd && tww < bb && tww < low))) { No($"frame section {f.Name} ({f.Shape} of these sizes)"); continue; }
                // Its fillet radius, when ETABS's own values for it are known (NotesPlan writes the others after it).
                var fillet = !sp && !unequal && RowFillets(now).TryGetValue(f.Name, out var fr) && EdbEdits.FilletKnown(lengthM, dd, bb, stf, tww, fr.R) ? fr.R : 0;
                var steelSaid = SizeNotProven(sp ? EdbEdits.PipeUnknown(dd, tww, lengthM) : fillet > 0 ? null : EdbEdits.SteelIUnknown(dd, bb, stf, tww, lengthM) ?? (unequal ? EdbEdits.SteelIUnknown(dd, low, lowT, tww, lengthM) : null));
                Do($"add {(sp ? "steel pipe" : "steel I")} {f.Name} {N(dd)} x {N(sp ? tww : bb)} like {anyLike.Name}{steelSaid}", e => { e.AddSteelSection(f.Name, anyLike.Name, f.Material, sp, dd, bb, stf, tww, lengthM, fillet, low, lowT); e.SetFrameSectionModifiers(f.Name, smods); });
                continue;
            }
            // From a rectangle of the same material and the same kind of rebar (beam or column), so the copy's other values are
            // the Engine's; its modifiers and a beam's bar materials and covers are then set to the Engine's own.
            var bars = DefineTables.Rebar(now, f.Name);
            // From a section the save keeps (a section renamed in the Engine reads as deleted plus added: CPM-B300 -> CPM-B350).
            // From a section ETABS computed (00-base, every-command test 2026-12-06: ConcBm has no outline to copy).
            bool KeptSection(FrameSection w) => IsStartSection(w.Name) || now.FrameSections.Any(n => n.Name == w.Name) && outlined(w.Name);
            var kin = was.FrameSections.Where(w => Rect(w) && KeptSection(w) && w.Material == f.Material && DefineTables.Rebar(was, w.Name)?.GetValueOrDefault("TYPE") == bars?.GetValueOrDefault("TYPE")).ToList();
            var like = Like(kin, f, ["D", "B"]) ?? kin.LastOrDefault();
            // A material with no rectangle of its own yet (just added): a rectangle of another concrete, given this material.
            var otherMaterial = like is null;
            like ??= was.FrameSections.LastOrDefault(w => Rect(w) && KeptSection(w) && DefineTables.Rebar(was, w.Name)?.GetValueOrDefault("TYPE") == bars?.GetValueOrDefault("TYPE"));
            // A beam where the file has no computed beam rectangle (00-base: ConcBm only defaulted): a column rectangle, of the
            // same material where there is one, made a beam by SetBeamRebar below as ETABS's own SetRebarBeam does (153 of series 3).
            var beam = bars is not null && bars.GetValueOrDefault("TYPE") == "Beam";
            if (like is null && beam)
            {
                var columns = was.FrameSections.Where(w => Rect(w) && KeptSection(w) && DefineTables.Rebar(was, w.Name)?.GetValueOrDefault("TYPE") == "Column").ToList();
                like = Like(columns.Where(w => w.Material == f.Material).ToList(), f, ["D", "B"]) ?? columns.LastOrDefault(w => w.Material == f.Material);
                otherMaterial = like is null;
                like ??= columns.LastOrDefault();
            }
            // A concrete trapezoid, with ETABS's own values since 2026-12-22 (Ahmed: "it should be matched"),
            // from a column rectangle with bars, of the same material where the file has one.
            if (f.Shape.Equals("Concrete Trapezoid", StringComparison.OrdinalIgnoreCase) && f.Number("D") is { } td && f.Number("B") is { } tb && f.Number("BB") is { } tbb)
            {
                var columns = was.FrameSections.Where(w => Rect(w) && DefineTables.Rebar(was, w.Name)?.GetValueOrDefault("TYPE") == "Column").ToList();
                var column = columns.LastOrDefault(w => w.Material == f.Material) ?? columns.LastOrDefault();
                if (column is null) { No($"frame section {f.Name} (a trapezoid, and the file has no concrete column rectangle to copy)"); continue; }
                if (!(td > 0 && tb > 0 && tbb > 0)) { No($"frame section {f.Name} ({f.Shape} of these sizes)"); continue; }
                var trapezoidSaid = SizeNotProven(EdbEdits.TrapezoidUnknown(td, tb, tbb, lengthM));
                var trapezoidMods = FrameModifiers(f.Lines);
                Do($"add trapezoid section {f.Name} {N(td)} x {N(tb)} / {N(tbb)} like {column.Name}{trapezoidSaid}", e =>
                {
                    e.AddTrapezoidSection(f.Name, column.Name, td, tb, tbb, lengthM);
                    if (column.Material != f.Material) e.SetSectionMaterial(f.Name, f.Material, frame: true);
                    e.SetFrameSectionModifiers(f.Name, trapezoidMods);
                });
                continue;
            }
            if (Model.PropertyDefs.Shape(f.Shape) is null && was.FrameSections.Exists(w => w.Shape == f.Shape && w.Number("D") is null) && !names.Safe20 && !names.Safe227)
            {
                var libraryMods = FrameModifiers(f.Lines);
                var fileWord = f.Lines.Select(l => l.IndexOf("FILE") is var i and >= 0 && i + 1 < l.Count ? l[i + 1].Trim('"') : null).FirstOrDefault(w => w is not null);
                Do($"add frame section {f.Name}, {f.Shape} of the property file, of {f.Material}", e =>
                {
                    e.AddLibrarySection(f.Name, f.Shape, f.Material, fileWord);
                    e.SetFrameSectionModifiers(f.Name, libraryMods);
                });
                continue;
            }
            if (!Rect(f) || like is null || f.Number("D") is not { } d || f.Number("B") is not { } b) { No($"frame section {f.Name} ({f.Shape})"); continue; }
            var mods = FrameModifiers(f.Lines);
            Do($"add frame section {f.Name} {N(d)} x {N(b)}", e =>
            {
                e.AddFrameSection(f.Name, like.Name, d, b);
                if (otherMaterial) e.SetSectionMaterial(f.Name, f.Material, frame: true);
                e.SetFrameSectionModifiers(f.Name, mods);
                if (bars is not null && bars.GetValueOrDefault("TYPE") == "Beam" && E2kText.TryNumber(bars.GetValueOrDefault("COVERTOP"), out var top) && E2kText.TryNumber(bars.GetValueOrDefault("COVERBOTTOM"), out var bottom))
                    e.SetBeamRebar(f.Name, bars["LONGBARMATERIAL"], bars["CONFINEBARMATERIAL"], top, bottom);
            });
        }
        // A concrete rectangle the file has, given another size or concrete (EdbEdits.ResizeFrameSection; a new SAFE model's
        // own ConcCol, 2026-12-23).
        var reshaped = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in now.FrameSections)
        {
            static bool Rect(FrameSection x) => x.Shape.Equals("Concrete Rectangular", StringComparison.OrdinalIgnoreCase);
            static bool Same(double? a, double? b) => a is { } x && b is { } y && Math.Abs(x - y) <= 1e-9 * Math.Abs(y);
            if ((names.Safe20 || names.Safe227) && was.FrameSections.Exists(w => w.Name == f.Name) && SafeShapePlan(was, now, f, outlined, Do, refused, safe: true)) { if (was.FrameSections.Find(w => w.Name == f.Name)!.Shape != f.Shape) reshaped.Add(f.Name); continue; }
            if (was.FrameSections.Find(w => w.Name == f.Name) is not { } old || !Rect(f) || !Rect(old) || f.Number("D") is not { } d || f.Number("B") is not { } b) continue;
            var resized = !(Same(d, old.Number("D")) && Same(b, old.Number("B")));
            if (!resized && f.Material == old.Material) continue;
            var like = outlined(f.Name) ? f.Name : was.FrameSections.LastOrDefault(w => Rect(w) && outlined(w.Name) && now.FrameSections.Any(n => n.Name == w.Name))?.Name;
            if (resized && like is null) { No($"frame section {f.Name}: another size, and the file has no concrete rectangle to copy"); continue; }
            var mods = FrameModifiers(f.Lines);
            Do($"frame section {f.Name}: {(resized ? $"size {N(d)} x {N(b)}, " : "")}material {f.Material}{(names.Safe20 || f.Material == old.Material ? "" : NotProvenMark)}", e => // another size alone is as ETABS's own RN6 (2026-12-23)
            {
                if (resized) e.ResizeFrameSection(f.Name, like!, d, b);
                // Sized from another section, it has that one's bars: its own go back (ConcBm from the column ConcCol1, a new ETABS model's ribbed slab, 2027-01-01).
                if (resized && like != f.Name && !names.Safe20 && !names.Safe227 && DefineTables.Rebar(now, f.Name) is { } own)
                    if (own.GetValueOrDefault("TYPE") == "Beam" && E2kText.TryNumber(own.GetValueOrDefault("COVERTOP"), out var top) && E2kText.TryNumber(own.GetValueOrDefault("COVERBOTTOM"), out var bottom))
                        e.SetBeamRebar(f.Name, own["LONGBARMATERIAL"], own["CONFINEBARMATERIAL"], top, bottom);
                    else e.SetConcreteRebar(f.Name, own);
                e.SetSectionMaterial(f.Name, f.Material, frame: true);
                e.SetFrameSectionModifiers(f.Name, mods);
            });
        }
        // Concrete section rebar the Engine changed or gave a new section (bar materials, cover, bars, areas), as read back; a SAFE section given another shape has it already.
        foreach (var f in now.FrameSections)
        {
            var bars = DefineTables.Rebar(now, f.Name);
            if (bars is null || reshaped.Contains(f.Name)) continue;
            var old = was.FrameSections.Any(w => w.Name == f.Name) ? DefineTables.Rebar(was, f.Name) : null;
            if (old is not null && old.Count == bars.Count && old.All(kv => bars.GetValueOrDefault(kv.Key) == kv.Value)) continue;
            var (fn, words) = (f.Name, bars);
            Do($"section {fn}: rebar", e => e.SetConcreteRebar(fn, words));
        }
        // An auto select list that is new, or that a section is made into (EdbSave.AutoSelect.cs).
        foreach (var f in composites) CompositePlan(was, f, Do, refused.Add);
        foreach (var (list, sizes) in autoLists)
        {
            if (sizes.FirstOrDefault(n => !now.FrameSections.Exists(x => x.Name == n)) is { } gone) { No($"auto select list {list.Name}: there is no frame section {gone}; the list"); continue; }
            var (listName, listStart, listMods) = (list.Name, AutoStart(list), FrameModifiers(list.Lines));
            Do($"add auto select list {listName} of {sizes.Count} sizes{NotProvenMark}", e => { e.AddAutoSelectList(listName, sizes, listStart, lengthM); e.SetFrameSectionModifiers(listName, listMods); });
        }
        // Copy to SD Section on a steel angle, I or pipe, as ETABS 23.2 saved it (V03, V03b of the big test, 2026-12-06).
        foreach (var (sdName, sdSource, sdMods) in sdCopies)
            if (SdColumnSource(now, now.FrameSections.First(x => x.Name == sdName)) is not null)
                Do($"copy frame section {sdSource} with its column bars to section designer section {sdName}", e => { e.CopyConcreteColumnToSdSection(sdName, sdSource); e.SetFrameSectionModifiers(sdName, sdMods); });
            else if (now.FrameSections.Find(w => w.Name == sdSource)?.Shape == "Concrete Rectangular")
                Do($"copy frame section {sdSource} to section designer section {sdName}", e => { e.CopyConcreteToSdSection(sdName, sdSource); e.SetFrameSectionModifiers(sdName, sdMods); });
            else
                Do($"copy frame section {sdSource} to section designer section {sdName}", e => { e.CopyToSdSection(sdName, sdSource); e.SetFrameSectionModifiers(sdName, sdMods); });
        var sdWritten = sdCopies.Select(c => E2kText.Quote(c.Name)).ToHashSet(StringComparer.Ordinal);
        // Drawn from its lines: one concrete rectangle at the origin (W11 of FINALSAVES2).
        foreach (var f in now.FrameSections.Where(f => sdDrawn.Contains(f.Name)))
        {
            var (fn, fm) = (f.Name, FrameModifiers(f.Lines));
            if (SdOneRectangle(now, f) is not { } r)
            {
                // Any other shapes, by the records E9, V03, V03b, SD2, SDALL and a real model hold (Ahmed 2026-12-23).
                if (SdDrawnShapes(now, f, out _) is not { } drawn) continue;
                var from = drawn.Steel ? was.FrameSections.FirstOrDefault(x => x.Shape is "Steel I/Wide Flange" or "Steel Pipe" or "Steel Tube" or "Steel Angle")?.Name
                    : was.FrameSections.Where(Rectangle).OrderBy(c => outlined(c.Name) ? 0 : 1).FirstOrDefault()?.Name;
                if (from is null) { No($"frame section {fn} (SD Section: the file has no {(drawn.Steel ? "steel section" : "concrete rectangle")} to copy)"); continue; }
                Do($"draw section designer section {fn} of {drawn.Shapes.Count} shape{(drawn.Shapes.Count == 1 ? "" : "s")}{(SdShapes.Seen(drawn.Shapes) && (!drawn.Steel || drawn.Type == 1) ? "" : NotProvenMark)}", e =>
                {
                    e.AddSdShapes(fn, from, f.Material, drawn.Shapes, drawn.Steel, drawn.Design, lengthM, drawn.Type);
                    e.SetFrameSectionModifiers(fn, fm);
                });
                sdWritten.Add(E2kText.Quote(fn));
                continue;
            }
            var like = was.FrameSections.Where(Rectangle).OrderBy(c => outlined(c.Name) ? 0 : 1).FirstOrDefault()?.Name;
            if (like is null) { No($"frame section {fn} (SD Section: the file has no concrete rectangle to copy)"); continue; }
            Do($"draw section designer section {fn} {N(r.D)} x {N(r.B)}", e =>
            {
                e.AddSdConcreteRectangle(fn, like, r.Material, r.D, r.B, r.Design, lengthM);
                e.SetFrameSectionModifiers(fn, fm);
            });
            sdWritten.Add(E2kText.Quote(fn));
        }
        static bool Rectangle(FrameSection x) => x.Shape.Equals("Concrete Rectangular", StringComparison.OrdinalIgnoreCase);
        // Convert to SD Section of a concrete rectangle with beam rebar, as ETABS 23.2 saved E2 (EdbEdits.SdConcrete.cs).
        foreach (var sdConvert in SdConcreteConverts(was, now))
        {
            Do($"convert frame section {sdConvert} to a section designer section", e => e.ConvertConcreteToSdSection(sdConvert));
            sdWritten.Add(E2kText.Quote(sdConvert));
        }
        foreach (var s in was.FrameSections.Where(w => IsStartSection(w.Name)))
        {
            var gone = s.Name;
            Do($"take out start section {gone}", e => e.DeleteFrameSection(gone));
        }
        foreach (var f in Enumerable.Reverse(was.FrameSections).Where(f => !IsStartSection(f.Name) && now.FrameSections.All(w => w.Name != f.Name))) Delete(was.LineAssigns.Exists(a => a.Section == f.Name) ? InUse + 4 : 4, $"delete frame section {f.Name}", e => e.DeleteFrameSection(f.Name));

        // Slab and wall properties: a new one of a kind the file has, with its own thickness.
        foreach (var sp in now.ShellSections.Where(x => was.ShellSections.All(w => w.Name != x.Name) && !IsWallAutoSelect(x)))
        {
            var kind = sp.Get("PROPTYPE");
            // A layered slab or wall: from the file's default slab or wall, given its layers (defs-L L10-L12).
            if (Layered(sp)) { LayeredPlan(now, sp, AreaModifiers(sp.Lines), Do, No); continue; }
            // A composite wall (W01 of FINALSAVES2, EdbSave.CompositeWall.cs).
            if (CompositeWall(sp)) { CompositeWallPlan(sp, AreaModifiers(sp.Lines), Do, No); continue; }
            // From one of the same kind, material, modelling type and slab type, so the copy's other values are the Engine's.
            // From a property the save keeps (one renamed in the Engine reads as deleted plus added, and is deleted first:
            // define_shell_type was, every-option test 2026-12-15).
            var kin = was.ShellSections.Where(w => now.ShellSections.Any(n => n.Name == w.Name) && w.Get("PROPTYPE") == kind && w.Material == sp.Material && w.Get("MODELINGTYPE") == sp.Get("MODELINGTYPE") && w.Get("SLABTYPE") == sp.Get("SLABTYPE")).ToList();
            var like = Like(kin, sp, ["SLABTHICKNESS", "WALLTHICKNESS"]) ?? kin.LastOrDefault();
            // A material with none of this kind yet: one of another material, given this one.
            var shellOther = like is null;
            like ??= was.ShellSections.LastOrDefault(w => now.ShellSections.Any(n => n.Name == w.Name) && w.Get("PROPTYPE") == kind && w.Get("MODELINGTYPE") == sp.Get("MODELINGTYPE") && w.Get("SLABTYPE") == sp.Get("SLABTYPE"));
            var shellMods = AreaModifiers(sp.Lines);
            // A slab of a slab or modelling type the file has none of (a drop panel, a ribbed slab, a plate): from a plain
            // slab, given its type, as ETABS 23.2 saved H11-H13 of batch H. A ribbed slab always so, for its ribs.
            if (kind == "Slab" && (like is null || sp.Get("SLABTYPE") is "Ribbed" or "Waffle" || names.Safe20 && sp.Get("SLABTYPE") == "Stiff") && sp.Thickness is { } st && sp.Get("SLABTYPE") is { } slabType && sp.Get("MODELINGTYPE") is { } modeling
                && was.ShellSections.Where(w => now.ShellSections.Any(n => n.Name == w.Name) && w.Get("PROPTYPE") == "Slab" && w.Get("SLABTYPE") == "Slab" && w.Get("MODELINGTYPE") is "ShellThin" or "ShellThick" && w.Get("ONEWAYLOADDIST") is null)
                    .OrderBy(w => w.Material == sp.Material ? 0 : 1).FirstOrDefault() is { } plain)
            {
                EdbEdits.Ribs? ribs = null;
                if (slabType == "Ribbed")
                {
                    if (sp.Number("OVERALLDEPTH") is not { } depth || sp.Number("SLABRIBWIDTHTOP") is not { } top || sp.Number("SLABRIBWIDTHBOTTOM") is not { } bottom
                        || sp.Number("SLABRIBSPACING") is not { } spacing || sp.Number("SLABRIBPARALLELTOAXIS") is not { } axis)
                    { No($"shell property {sp.Name} (Ribbed)"); continue; }
                    ribs = new EdbEdits.Ribs(depth, top, bottom, spacing, (int)axis);
                }
                var waffle = slabType == "Waffle" ? WaffleRibsOf(sp) : null; // FS21 of FINALSAVES, EdbSave.Waffle.cs
                if (slabType == "Waffle" && waffle is null) { No($"shell property {sp.Name} (Waffle)"); continue; }
                var (spMat, otherMat) = (sp.Material, plain.Material != sp.Material);
                Do($"add {slabType.ToLowerInvariant()} slab property {sp.Name} {N(st)}", e =>
                {
                    if (waffle is not null) e.AddWaffleSlabProperty(sp.Name, plain.Name, modeling, st, waffle);
                    else e.AddSlabPropertyOfType(sp.Name, plain.Name, slabType, modeling, st, ribs);
                    if (otherMat) e.SetSectionMaterial(sp.Name, spMat, frame: false);
                    if (sp.Get("ONEWAYLOADDIST") == "Yes" && slabType == "Slab") e.SetSlabOneWay(sp.Name, true); // the plain slab copied has none
                    e.SetShellPropertyModifiers(sp.Name, shellMods);
                });
                continue;
            }
            // A deck of any type: from a deck of the same type in the file, else a filled one, given the values its type
            // writes (H20 of batch H; FS07-FS09 of FINALSAVES, EdbEdits.Decks.cs).
            if (kind == "Deck" && EdbEdits.DeckTypeCode(sp.Get("DECKTYPE")) > 0 && names.Safe227 && !was.ShellSections.Any(w => w.Get("PROPTYPE") == "Deck" && now.ShellSections.Any(n => n.Name == w.Name)))
            {
                var first = DeckOf(sp);
                Do($"add deck property {sp.Name}", e => { e.AddDeckOfType(sp.Name, null, first); e.SetShellPropertyModifiers(sp.Name, shellMods); });
                continue;
            }
            if (kind == "Deck" && EdbEdits.DeckTypeCode(sp.Get("DECKTYPE")) > 0
                && was.ShellSections.Where(w => w.Get("PROPTYPE") == "Deck" && now.ShellSections.Any(n => n.Name == w.Name)).ToList() is var decks // one the save keeps (a renamed deck is deleted first)
                && (decks.LastOrDefault(w => w.Get("DECKTYPE") == sp.Get("DECKTYPE")) ?? decks.LastOrDefault(w => w.Get("DECKTYPE") == "Filled")) is { } deckLike)
            {
                var deck = DeckOf(sp);
                Do($"add deck property {sp.Name}", e => { e.AddDeckOfType(sp.Name, deckLike.Name, deck); e.SetShellPropertyModifiers(sp.Name, shellMods); });
                continue;
            }
            // A wall of a modelling type no wall in the file has, from any wall there, given its type (SAFE 22.7; ETABS 23.2
            // since 2026-12-23, whose slabs and walls hold the type in the same field, H13 and E2).
            if (like is null && kind == "Wall" && sp.Thickness is { } wt && sp.Get("MODELINGTYPE") is "ShellThin" or "ShellThick" or "Membrane"
                && was.ShellSections.FirstOrDefault(w => w.IsWall && w.Thickness is not null && w.Get("MODELINGTYPE") is "ShellThin" or "ShellThick" && now.ShellSections.Any(n => n.Name == w.Name)) is { } anyWall)
            {
                var (wallMaterial, wallType) = (sp.Material, sp.Get("MODELINGTYPE")!);
                Do($"add wall property {sp.Name} {N(sp.Thickness.Value)}", e =>
                {
                    e.AddWallProperty(sp.Name, anyWall.Name, sp.Thickness.Value);
                    e.SetWallModeling(sp.Name, wallType);
                    if (anyWall.Material != wallMaterial) e.SetSectionMaterial(sp.Name, wallMaterial, frame: false);
                    e.SetShellPropertyModifiers(sp.Name, shellMods);
                });
                continue;
            }
            // No wall property at all to copy: a slab's, made a wall in place as the Engine makes one (EdbSave.SlabChanges.cs; a SAFE 20.3 model of slabs, 2027-01-02).
            if (like is null && kind == "Wall" && sp.Thickness is { } madeWall && sp.Get("MODELINGTYPE") is "ShellThin" or "ShellThick"
                && was.ShellSections.LastOrDefault(w => w.Get("PROPTYPE") == "Slab" && w.Get("SLABTYPE") == "Slab" && w.Thickness is not null && now.ShellSections.Any(n => n.Name == w.Name)) is { } slabLike)
            {
                var (wallMaterial, wallType) = (sp.Material, sp.Get("MODELINGTYPE")!);
                Do($"add wall property {sp.Name} {N(madeWall)} from a slab's{NotProvenMark}", e =>
                {
                    e.AddSlabProperty(sp.Name, slabLike.Name, madeWall);
                    e.SetSlabToWall(sp.Name, wallType, madeWall);
                    if (slabLike.Material != wallMaterial) e.SetSectionMaterial(sp.Name, wallMaterial, frame: false);
                    e.SetShellPropertyModifiers(sp.Name, shellMods);
                });
                continue;
            }
            if (like is null || sp.Thickness is not { } t || kind is not ("Slab" or "Wall")) { No($"shell property {sp.Name} ({kind}{(sp.Get("MODELINGTYPE") == "Composite" ? ", Composite: no ETABS save of a composite wall read yet" : "")})"); continue; } // ETABS itself
            var spMaterial = sp.Material;
            if (kind == "Slab") Do($"add slab property {sp.Name} {N(t)}", e => { e.AddSlabProperty(sp.Name, like.Name, t); if ((like.Get("ONEWAYLOADDIST") == "Yes") != (sp.Get("ONEWAYLOADDIST") == "Yes")) e.SetSlabOneWay(sp.Name, sp.Get("ONEWAYLOADDIST") == "Yes"); if (shellOther) e.SetSectionMaterial(sp.Name, spMaterial, frame: false); e.SetShellPropertyModifiers(sp.Name, shellMods); });
            else Do($"add wall property {sp.Name} {N(t)}", e => { e.AddWallProperty(sp.Name, like.Name, t); if (shellOther) e.SetSectionMaterial(sp.Name, spMaterial, frame: false); e.SetShellPropertyModifiers(sp.Name, shellMods); });
        }
        // Wall auto select lists, after the walls they name (L13 of samples/defs-L, 2026-12-05). A changed list is not
        // written yet; the read-back comparison says so.
        foreach (var sp in now.ShellSections.Where(x => was.ShellSections.All(w => w.Name != x.Name) && IsWallAutoSelect(x)))
        {
            var start = sp.Get("AUTOSELECTWALLSTARTPROP");
            var walls = sp.Lines.Where(l => l.Count > 0 && l[0] == "AUTOSELECTWALLSECTION").SelectMany(l => l.Skip(1)).Select(E2kText.Unquote).ToList();
            var other = sp.Lines.SelectMany(l => l.Where((w, i) => i % 2 == 0 && !E2kText.IsQuoted(w))).Where(w => w is not ("PROPTYPE" or "AUTOSELECTLIST" or "AUTOSELECTWALLSTARTPROP" or "AUTOSELECTWALLSECTION")).ToList();
            if (start is null || walls.Count == 0 || !sp.IsWall || other.Count > 0) { No($"wall auto select list {sp.Name}{(other.Count > 0 ? " with " + string.Join(", ", other.Distinct()) : "")}"); continue; }
            var (n, s0) = (sp.Name, start);
            Do($"add wall auto select list {n} of {string.Join(", ", walls)}", e => e.AddWallAutoSelectList(n, s0, walls));
        }
        // A slab property the file has, changed in place (thickness, modelling type, material, one-way load, modifiers).
        SlabPropertyChanges(was, now, Do, No, names.Safe20);
        foreach (var x in Enumerable.Reverse(was.ShellSections).Where(x => now.ShellSections.All(w => w.Name != x.Name))) Delete(was.AreaAssigns.Exists(a => a.Section == x.Name) ? InUse + 5 : 5, $"delete shell property {x.Name}", e => e.DeleteShellProperty(x.Name));

        // Story heights. A tendon goes with its story (EdbEdits.TendonAndRebarHeights), which no ETABS save shows; the writer says so in SAFE's files.
        var withTendons = names.Safe20 || names.Safe227 || SlabDefs.Tendons(was).Count == 0 ? "" : $" (the tendons on and above it with it){NotProvenMark}";
        foreach (var st in now.Stories)
            if (was.Stories.FirstOrDefault(w => w.Name == st.Name) is { } ws && ws.Height != st.Height && st.Height > 0)
                Do($"story {st.Name} height {N(st.Height)}{withTendons}", e => e.SetStoryHeight(st.Name, st.Height));
        BaseElevationPlan(was, now, Do);
        // New stories (add_stories on top, or a story inserted lower down), each directly above the story under it, lowest
        // first, as ETABS saved S01 and S02; the file's stories keep their order.
        var kept = now.Stories.Where(st => was.Stories.Any(w => w.Name == st.Name)).Select(st => st.Name).ToList();
        if (now.Stories.Count > was.Stories.Count && kept.SequenceEqual(was.Stories.Select(w => w.Name)) && now.Stories.Count > 0 && kept.Contains(now.Stories[0].Name))
            for (var i = 1; i < now.Stories.Count; i++)
            {
                if (kept.Contains(now.Stories[i].Name)) continue;
                var (name, height, below) = (now.Stories[i].Name, now.Stories[i].Height, now.Stories[i - 1].Name);
                Do($"add story {name} above {below}, height {N(height)}", e => e.InsertStory(name, height, below));
            }
        // Stories deleted with what stood on them (define_stories, as ETABS saved S04): after the objects' deletes, top first.
        else if (now.Stories.Count < was.Stories.Count && was.Stories.Where(w => now.Stories.Any(st => st.Name == w.Name)).Select(w => w.Name).SequenceEqual(now.Stories.Select(st => st.Name)))
        {
            var gones = Enumerable.Reverse(was.Stories).Where(w => now.Stories.All(st => st.Name != w.Name)).ToList();
            foreach (var gone in gones) storyDeletes.Add(($"delete story {gone.Name}", e => e.DeleteStory(gone.Name, more: gone != gones[^1])));
        }
        else if (now.Stories.Count != was.Stories.Count || now.Stories.Any(st => was.Stories.All(w => w.Name != st.Name))) No("adding, removing or reordering stories");
        // Master stories and similar-to (EdbSave.Stories.cs).
        StoryOptionPlan(was, now, Do);

        // Grid lines (Ahmed 2026-12-05, add_grids and define_grids in the every-button test): new, moved, re-bubbled
        // and deleted lines of the systems the file has, each by its system, direction and label.
        // Grid systems first (EdbSave.GridSystems.cs, 2026-12-14): a copy brings its lines, a deleted one takes them.
        var systemsDone = GridSystemPlan(was, now, Do, No);
        GridPlan(was, now, Do, No, systemsDone);

        // Functions before the cases that name them (a spectrum or history case of a new function).
        FunctionPlan(was, now, Do, No);

        // Linear static load cases.
        var stagedCases = 0;
        foreach (var c in now.LoadCases.Where(c => was.LoadCases.All(w => w.Name != c.Name) && now.LoadPatterns.All(p => p.Name != c.Name)))
        {
            var loads = new List<(string, double)>();
            var ok = true;
            foreach (var l in c.Lines)
            {
                if (E2kText.Value(l, "TYPE") is { } type) { ok &= type == "Linear Static"; continue; }
                if (E2kText.Value(l, "LOADPAT") is { } pat && Number(l, "SF") is { } sf) loads.Add((pat, sf));
            }
            // ETABS's own Ritz case is GP RITZ (results/GAPS/GP2, 2026-12-23), the same record.
            if (!ok && (AnalysisDefs.CaseType(c) == "Modal - Ritz" || AnalysisDefs.CaseType(c) == StagedCases.Type))
            {
                // A staged case goes before the late combinations that add it, and after the groups its stages name.
                if (SafeCaseStep(c, c.Name, No) is not { } own) continue;
                if (own.What.StartsWith("staged", StringComparison.Ordinal)) afterLabels.Insert(stagedCases++, ("add " + own.What, own.Add)); else Do("add " + own.What, own.Add);
                continue;
            }
            if (!ok) { CasePlan(was, now, c, Do, No); continue; }
            if (loads.Count == 0) { No($"load case {c.Name}"); continue; }
            Do($"add linear static case {c.Name}", e => e.AddLinearStaticCase(c.Name, loads));
        }
        // The Modal Damping form's constant damping on a response spectrum case the file has (the field test's CPM-RSE).
        foreach (var c in now.LoadCases.Where(c => AnalysisDefs.CaseType(c) == "Response Spectrum"))
            if (was.LoadCases.Find(w => w.Name == c.Name) is { } wc && RowDamping(now, c.Name) is { } rd && Math.Abs(AnalysisDefs.ReadCase(wc).Damping - rd) > 1e-12)
            {
                var cn = c.Name;
                Do($"load case {cn}: constant damping {E2kText.Number(rd)}", e => e.SetCaseModalDamping(cn, rd));
            }
        foreach (var c in Enumerable.Reverse(was.LoadCases).Where(c => now.LoadCases.All(w => w.Name != c.Name))) Delete(2, $"delete load case {c.Name}", e => e.DeleteLoadCase(c.Name));
        // Cases the file has, changed, and new ones that start from a nonlinear case (EdbSave.CaseChanges.cs).
        CaseChangePlan(was, now, Do, Delete, Late, No);
        // The cases' order (Define > Load Cases, its up and down arrows; E6 of 2026-12-14): when the cases both models
        // have come in another order, the file's case records are put in the Engine's order.
        {
            var caseOrder = now.LoadCases.Select(c => c.Name).Where(n => was.LoadCases.Any(w => w.Name == n)).ToList();
            if (!caseOrder.SequenceEqual(was.LoadCases.Select(c => c.Name).Where(n => now.LoadCases.Any(x => x.Name == n))))
            {
                var order = now.LoadCases.Select(c => c.Name).ToList();
                Do($"load case order {string.Join(", ", order)}", e => e.OrderLoadCases(order));
            }
        }
        // The patterns' order (Define > Load Patterns, its arrows; define_load_pattern's position), new ones after the file's.
        if (PatternOrder(was, now) is { } patternOrder) Do($"load pattern order {string.Join(", ", patternOrder)}", e => e.OrderLoadPatterns(patternOrder));
        // File > Project Information and Comments and Log (E8 of 2026-12-14). The fields whose place ETABS's own save
        // showed are written; any other field changed is refused by name.
        {
            var infoWas = ProjectInformation.Read(was); var infoNow = ProjectInformation.Read(now);
            var changedInfo = infoNow.Where(kv => kv.Key != ProjectInformation.GuidKey && infoWas.GetValueOrDefault(kv.Key) != kv.Value).ToDictionary(kv => kv.Key, kv => kv.Value);
            foreach (var key in changedInfo.Keys.Where(k => !EdbEdits.ProjectInfoPlaces.ContainsKey(k)).ToList())
            {
                No($"the Project Information field {ProjectInformation.Fields.First(f => f.Key == key).Label.TrimEnd('*')}");
                changedInfo.Remove(key);
            }
            if (changedInfo.Count > 0) Do("project information " + string.Join(", ", changedInfo.Keys), e => e.SetProjectInformation(changedInfo));
            // With the lines of the design values the program does not keep itself (DesignKept).
            var logNow = ProjectInformation.LogLines(now);
            if (!logNow.SequenceEqual(ProjectInformation.LogLines(was)))
                Do("comments and log", e => e.SetLog(logNow.Where(l => l.Trim().Length > 0).ToList()));
        }

        // New objects: beams and columns, floors and walls, each with the Engine's own label and the section it has.
        var newJoints = new Dictionary<(string, string), string>();
        var (newFrames, newAreas) = (madeHere.Frames, madeHere.Areas);
        var planned = new HashSet<(string, string, string)>();
        string? Joint(string point, string story) => names.Joints.GetValueOrDefault((point, story)) ?? newJoints.GetValueOrDefault((point, story));
        int StoryIndex(string story) => now.Stories.FindIndex(x => x.Name == story);
        foreach (var a in now.LineAssigns)
        {
            if (names.Frames.ContainsKey((a.Label, a.Story))) continue;
            var line = now.Line(a.Label);
            var label = $"new {line?.Kind.ToString().ToLowerInvariant() ?? "frame"} {a.Label} at {a.Story}";
            // A null line (draw_null_line): the Engine keeps it as LINE "x" LINE i j 0 with SECTION "NONE" (SlabDefs); its
            // joints are added first where the file has none, as ETABS's AddByCoord saved R26 (2026-12-05).
            if (line is null && SlabDefs.NullLines(now).Find(n => n.Name == a.Label && n.Story == a.Story) is { } nullLine && StoryIndex(a.Story) is var ni && ni > 0)
            {
                var (nlab, nstory) = (a.Label, a.Story);
                planned.Add(("frame", nlab, nstory));
                var tokens = (now.UnparsedLines.GetValueOrDefault("LINE CONNECTIVITIES") ?? []).Select(E2kText.Tokenize)
                    .First(t => t.Count >= 5 && t[0] == "LINE" && t[2] == "LINE" && t[1].Trim('"') == nlab);
                var (np1, np2) = (now.Point(tokens[3].Trim('"'))!, now.Point(tokens[4].Trim('"'))!);
                var nz = now.Elevation(ni);
                // From some stories below (LINE "L1" LINE i j 1: F02 to F04 of refused-5, 2027-01-01).
                var nbelow = Math.Clamp(int.TryParse(tokens.ElementAtOrDefault(5), out var nb) ? nb : 0, 0, ni);
                var (nfoot, nlow) = (now.Stories[ni - nbelow].Name, now.Elevation(ni - nbelow));
                Do($"new null line {nlab} at {nstory}", e =>
                {
                    string End(PlanPoint p, string at, double z)
                    {
                        if (((e.IsSafe20 ? null : Joint(p.Name, at)) ?? e.JointAt(p.X, p.Y, z, p.Below)) is { } j) return j;
                        e.NewPointName = was.Point(p.Name) is null && !newJoints.Keys.Any(k => k.Item1 == p.Name) ? p.Name : null;
                        j = e.AddJoint(p.X, p.Y, z, dz: p.Below);
                        e.NewPointName = null;
                        if (nbelow > 0) EngineBaseRestraint(e, j, p.Name, at);
                        return newJoints[(p.Name, at)] = j;
                    }
                    var (n1, n2) = (End(np1, nfoot, nlow), End(np2, nstory, nz));
                    e.NewLabel = nlab; newFrames[(nlab, nstory)] = e.OwnMesh(e.AddNullLine(n1, n2)); e.NewLabel = null;
                });
                continue;
            }
            if (line is null || a.Section is not { Length: > 0 } section) { No(label); continue; }
            var si = StoryIndex(a.Story);
            var (lab, story) = (a.Label, a.Story);
            planned.Add(("frame", lab, story));
            if (line.Kind == LineKind.Column && line.PointI == line.PointJ && line.StoriesBelowI >= 1 && (line.StoriesBelowI == 1 || !(names.Safe20 || names.Safe227)) && si >= line.StoriesBelowI && now.Point(line.PointI) is { Below: 0 } p)
            {
                var foot = si - line.StoriesBelowI;
                var (zb, zt) = (now.Elevation(foot), now.Elevation(si));
                var pointName = was.Point(p.Name) is null ? p.Name : null;
                var below = now.Stories[foot].Name;
                // ETABS gives a new base joint the pinned restraint (R02); a copy (Replicate radial or mirror of a column
                // standing on the base) keeps what the Engine gave it, free or otherwise, and its local axis angle.
                var baseRestraint = now.IsBase(foot) ? (now.PointOn(p.Name, below)?.Restraint ?? "") : null;
                var angle = Number(a.Extra, "ANG") ?? 0;
                Do($"{label}: {section}", e =>
                {
                    e.NewLabel = lab; e.NewPointName = pointName;
                    var made = newFrames[(lab, story)] = e.OwnMesh(e.AddColumn(p.X, p.Y, zb, zt, section));
                    e.NewLabel = null; e.NewPointName = null;
                    // Its joints, for a beam of the same save that ends on them (every-button run, CPM-Roof 2026-12-05).
                    if (e.LastColumnJoints is [var jb, var jt]) { newJoints.TryAdd((p.Name, below), jb); newJoints.TryAdd((p.Name, story), jt); }
                    if (angle != 0) e.SetFrameAngle(made, angle);
                    // As for a beam below: no CARDINALPT is 10, whatever the column copied has.
                    if (Number(a.Extra, "CARDINALPT") is null && e.CardinalPointOf(made) is not 10) e.SetDrawnCardinalPoint(made, 10);
                    if (baseRestraint is not null && e.LastColumnBase is { } bj)
                    {
                        var set = baseRestraint.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        if (set.Count == 0) e.RemoveRestraint(bj);
                        else if (EdbEdits.RestraintCode(set) is null) throw new NotSupportedException($"restraint {baseRestraint} on a new column's base joint is not written into the .EDB by the Engine yet");
                        else if (!set.SetEquals(["UX", "UY", "UZ"])) e.SetRestraint(bj, set); // pinned: the copied base joint's own (G07: fixed, UZ)
                    }
                });
                continue;
            }
            if (line.Kind == LineKind.Beam && line.StoriesBelowI == 0 && Joint(line.PointI, story) is { } ji && Joint(line.PointJ, story) is { } jj)
            {
                var beamAngle = Number(a.Extra, "ANG") ?? 0;
                // The Engine's cardinal point where the beam copied holds another (00-base's beams hold none, the Engine's
                // new beam 8, top centre: every-command test 2026-12-06), as on the beams ETABS drew on the run copy.
                var beamCardinal = Number(a.Extra, "CARDINALPT");
                var beamOffsets = UserOffsets(a);
                var beamSpacing = Number(a.Extra, "MAXSTASPC");
                Do($"{label}: {section}", e =>
                {
                    e.NewLabel = lab; var made = newFrames[(lab, story)] = e.OwnMesh(e.DrawBeam(ji, jj, section)); e.NewLabel = null;
                    NewFrameSpacing(e, made, beamSpacing);
                    if (beamAngle != 0) e.SetFrameAngle(made, beamAngle);
                    // No CARDINALPT in the Engine is 10, centroid: a copied beam that had one drawn at 8 goes back (replicate after a
                    // beam drawn in the same save, every-option rerun 2026-12-15).
                    if ((int)(beamCardinal ?? 10) is var cp && e.CardinalPointOf(made) != cp) e.SetDrawnCardinalPoint(made, cp);
                    if (beamOffsets is var (oi, oj, rz)) EndOffsets(e, made, a, oi, oj, rz);
                });
                continue;
            }
            // A beam whose ends are not joints in the file yet: the joints are added first, at the story's level, on the
            // Engine's plan points (a plan point the file has already is shared).
            if (line.Kind == LineKind.Beam && line.StoriesBelowI == 0 && si >= 0 && now.Point(line.PointI) is { } pi && now.Point(line.PointJ) is { } pj)
            {
                var z = now.Elevation(si);
                var newCardinal = Number(a.Extra, "CARDINALPT");
                var newOffsets = UserOffsets(a);
                var newSpacing = Number(a.Extra, "MAXSTASPC");
                Do($"{label}: {section} (with its new joints)", e =>
                {
                    string End(PlanPoint p)
                    {
                        if (((e.IsSafe20 ? null : Joint(p.Name, story)) ?? e.JointAt(p.X, p.Y, z, p.Below)) is { } j) return j;
                        e.NewPointName = was.Point(p.Name) is null ? p.Name : null;
                        j = e.AddJoint(p.X, p.Y, z, dz: p.Below);
                        e.NewPointName = null;
                        // SAFE 20.1 copies a new base joint from a supported one (its column bottoms): a beam drawn on the base whose
                        // joints the Engine leaves free has the support taken off, the proven "joint: free" step (move_objects dz
                        // on SAFE 20.1's RC-PN, every-option rerun, Ahmed 2026-12-17).
                        if (!e.IsSafe20) EngineBaseRestraint(e, j, p.Name, story);
                        else if (now.IsBase(now.StoryIndex(story)) && string.IsNullOrWhiteSpace(now.PointOn(p.Name, story)?.Restraint)) e.RemoveRestraint(j);
                        return newJoints[(p.Name, story)] = j;
                    }
                    var (a1, a2) = (End(pi), End(pj));
                    e.NewLabel = lab; var made = newFrames[(lab, story)] = e.OwnMesh(e.DrawBeam(a1, a2, section)); e.NewLabel = null;
                    NewFrameSpacing(e, made, newSpacing);
                    if ((int)(newCardinal ?? 10) is var cp && e.CardinalPointOf(made) != cp) e.SetDrawnCardinalPoint(made, cp);
                    if (newOffsets is var (oi, oj, rz)) EndOffsets(e, made, a, oi, oj, rz);
                });
                continue;
            }
            // A brace from a level below (one story or several) to this story's level, or on this story between points below
            // its level (DZ): its joints are added first where the file has none.
            // A column inside one story between two points (a vertical member drawn as a brace, kept as ETABS keeps it, R32)
            // goes the same way: the writer makes a vertical one a column.
            if ((line.Kind == LineKind.Brace || line.Kind == LineKind.Beam && line.StoriesBelowI != 0 || line.Kind == LineKind.Column && (line.PointI != line.PointJ || line.StoriesBelowI > 1 || line.StoriesBelowI < 0 || now.Point(line.PointI) is { Below: not 0 })) && si - Math.Abs(line.StoriesBelowI) >= 0 && now.Point(line.PointI) is { } bi && now.Point(line.PointJ) is { } bj2)
            {
                var (below, upTo) = (now.Stories[si - line.BelowI].Name, now.Stories[si - line.BelowJ].Name); // a reversed one has its I end on top (REV1)
                var (zb, zt) = (now.Elevation(si - line.BelowI), now.Elevation(si - line.BelowJ));
                var braceAngle = Number(a.Extra, "ANG") ?? 0;
                Do($"{label}: {section}{(line.Kind == LineKind.Brace ? " (brace)" : "")}", e =>
                {
                    string End(PlanPoint p, string st, double z)
                    {
                        if (((e.IsSafe20 ? null : Joint(p.Name, st)) ?? e.JointAt(p.X, p.Y, z, p.Below)) is { } j) return j;
                        e.NewPointName = was.Point(p.Name) is null && !newJoints.Keys.Any(k => k.Item1 == p.Name) ? p.Name : null;
                        j = e.AddJoint(p.X, p.Y, z, dz: p.Below);
                        e.NewPointName = null;
                        // A new base joint takes the Engine's own restraint (add_frames_by_points on 00-base, 2026-12-06).
                        EngineBaseRestraint(e, j, p.Name, st);
                        return newJoints[(p.Name, st)] = j;
                    }
                    var (j1, j2) = (End(bi, below, zb), End(bj2, upTo, zt));
                    e.NewLabel = lab; var made = newFrames[(lab, story)] = e.OwnMesh(e.AddBrace(j1, j2, section, beam: line.Kind == LineKind.Beam)); e.NewLabel = null;
                    if (braceAngle != 0) e.SetFrameAngle(made, braceAngle);
                    if (line.Kind == LineKind.Column && Number(a.Extra, "CARDINALPT") is null && e.CardinalPointOf(made) is not 10) e.SetDrawnCardinalPoint(made, 10);
                });
                continue;
            }
            // Not made: a load or group on it is then refused by name, not left to fail on a missing frame.
            planned.Remove(("frame", lab, story));
            No($"{label} ({line.Kind}, its joints not in the file yet or over more than one level)");
        }
        // Moment releases and spandrel labels of new frames (truss and eccentric frame templates, define_group): written
        // once the frame is in, as R30, R31 and R33 saved them (2026-12-05).
        foreach (var a in now.LineAssigns.Where(a => !names.Frames.ContainsKey((a.Label, a.Story))))
        {
            // One copied from a SAFE 22.7 frame keeps that frame's typed offsets, insertion point and stations (Safe227NewFrame
            // gives a frame just drawn SAFE's own).
            if (names.Safe227 && Number(a.Extra, "LENGTHOFFI") is not null)
            {
                var (nk, noff, ncp, ntr, nst, nmin) = ((a.Label, a.Story), UserOffsets(a)!.Value, Number(a.Extra, "CARDINALPT"), E2kText.Unquote(Text(a.Extra, "TRANSFORMSTIFF") ?? "") == "Yes", Number(a.Extra, "MAXSTASPC"), Number(a.Extra, "MINNUMSTA"));
                Do($"new frame {a.Label} at {a.Story}: offsets, insertion point and stations of the one copied", e => { if (newFrames.GetValueOrDefault(nk) is { } f) { e.Safe227CopiedFrame(f, noff, ncp, ntr); e.Safe227Stations(f, nst, nmin); } });
            }
            // One with automatic end offsets starts as a new one: only stations other than a new frame's are set.
            else if (names.Safe227 && now.Line(a.Label) is { } drawn && (Number(a.Extra, "MINNUMSTA") is { } least && (least != 3 || drawn.Kind == LineKind.Beam)
                || Number(a.Extra, "MAXSTASPC") is not null && drawn.Kind != LineKind.Beam))
            {
                var (nk, nst, nmin) = ((a.Label, a.Story), Number(a.Extra, "MAXSTASPC"), Number(a.Extra, "MINNUMSTA"));
                Do($"new frame {a.Label} at {a.Story}: output stations", e => { if (newFrames.GetValueOrDefault(nk) is { } f) e.Safe227Stations(f, nst, nmin); });
            }
            var key = (a.Label, a.Story);
            if (Text(a.Extra, "RELEASE") is { } rel)
            {
                if (ReleaseMasks(rel) is { } m) Do($"new frame {a.Label} at {a.Story}: release {rel}", e => { if (newFrames.GetValueOrDefault(key) is { } f) e.SetFrameReleases(f, m); });
                else No($"new frame {a.Label} at {a.Story}: release {rel}");
            }
            // A new frame's stiffness modifiers (a beam rebuilt after its joint moved keeps its own: SAFE 20.1's
            // safe20-edits5/01, Ehab 2026-12-06).
            if (FrameModifiers(a.Extra) is var nmods && nmods.Any(x => x != 1))
                Do($"new frame {a.Label} at {a.Story}: modifiers {string.Join(" ", nmods.Select(N))}", e => { if (newFrames.GetValueOrDefault(key) is { } f) e.SetFrameModifiers(f, nmods); });
            if (Text(a.Extra, AssignTables.FloorMeshWord) is { } inMesh)
                Do($"new frame {a.Label} at {a.Story}: floor mesh {(SaysYes(inMesh) ? "included" : "left out")}", e => { if (newFrames.GetValueOrDefault(key) is { } f) e.SetFrameInFloorMesh(f, SaysYes(inMesh)); });
            if (Text(a.Extra, "SPANDREL") is { } span) Late($"new frame {a.Label} at {a.Story}: spandrel {span}", e => { if (newFrames.GetValueOrDefault(key) is { } f) e.SetFrameSpandrel(f, span); });
            if (Text(a.Extra, "PIER") is { } pier) Late($"new frame {a.Label} at {a.Story}: pier {pier}", e => { if (newFrames.GetValueOrDefault(key) is { } f) e.SetFramePier(f, pier); });
        }
        // Slab line releases (set_slab_line_release) on null lines, new or in the file: R27 (2026-12-05).
        foreach (var r in SlabDefs.LineReleases(now).Concat(SlabDefs.LineReleases(was).Where(o => !SlabDefs.LineReleases(now).Any(n => n.Line == o.Line && n.Story == o.Story))
            .Where(o => now.LineOn(o.Line, o.Story) is not null).Select(o => o with { ShearLeft = false, MomentLeft = false, ShearRight = false, MomentRight = false })))
        {
            var old = SlabDefs.LineReleases(was).Find(o => o.Line == r.Line && o.Story == r.Story);
            // A line with nothing released is what the file says by saying nothing: it was written again at every save.
            if (old is not null && old == r || old is null && r is { ShearLeft: false, MomentLeft: false, ShearRight: false, MomentRight: false }) continue;
            var (rl, rs) = (r.Line, r.Story);
            Do($"slab line release on {rl} at {rs}", e => e.SetSlabLineRelease(names.Frames.GetValueOrDefault((rl, rs)) ?? newFrames.GetValueOrDefault((rl, rs))
                ?? throw new NotSupportedException($"a slab line release on {rl} at {rs}, a line the file does not have"), r.ShearLeft, r.MomentLeft, r.ShearRight, r.MomentRight));
        }
        var holes = new HashSet<(string, string)>();
        foreach (var a in now.AreaAssigns)
        {
            if (names.Areas.ContainsKey((a.Label, a.Story))) continue;
            var area = now.Areas.Find(x => x.Label == a.Label);
            // A wall opening kept as its own AREA line (after Divide Walls for Openings and Auto Relabel All: every-command
            // test 2026-12-06), taken as the null area it is, so it goes as a wall opening below.
            if (area is null && SlabDefs.IsOpening(a) && SlabDefs.OpeningAreas(now).Find(o => o.Area.Label == a.Label && o.Story == a.Story).Area is { } lineOpening
                && lineOpening.PointNames.Select(n => now.Point(n)?.Below).Distinct().Count() == 2)
                area = lineOpening;
            var label = $"new area {a.Label} at {a.Story}";
            // An opening on four new plan points of one level (draw_opening), as series 3's 120 added one; the Engine and
            // the reader both keep it as AREA "x" AREA n (SlabDefs.Openings).
            var opening = area is null && SlabDefs.IsOpening(a) ? SlabDefs.Openings(now).Find(o => o.Name == a.Label && o.Story == a.Story) : null;
            if (opening is not null && opening.Plan.Count == 4 && Polygon2(opening.Plan.Select(p => (p[0], p[1])).ToList()) > 0 && opening.Plan.All(p => was.Points.All(w => Math.Abs(w.X - p[0]) > 1e-9 || Math.Abs(w.Y - p[1]) > 1e-9))
                && StoryIndex(a.Story) is var osi and > 0)
            {
                var corners = opening.Plan.Select(p => (p[0], p[1])).ToList();
                var onames = corners.Select(c => (string?)now.Points.First(p => p.Below == 0 && p.X == c.Item1 && p.Y == c.Item2).Name).ToList();
                var (olab, ost, oz) = (a.Label, a.Story, now.Elevation(osi));
                planned.Add(("area", olab, ost));
                Do($"{label}: opening", e => { e.NewLabel = olab; newAreas[(olab, ost)] = e.AddOpening(corners, oz, null, onames); e.NewLabel = null; });
                continue;
            }
            // A wall opening (add_wall_openings): a null area of four corners on one story, two low and two high, in a wall's
            // plane, kept by ETABS as a null area of the wall's property with an opening flag (R34, R35, 2026-12-06).
            if (area is { Kind: AreaKind.Null } && SlabDefs.IsOpening(a) && area.PointNames.Count == 4 && area.StoriesBelow.All(b => b == 0)
                && StoryIndex(a.Story) is var wsi and > 0 && area.PointNames.All(n => now.Point(n) is not null)
                && area.PointNames.Select(n => now.Point(n)!.Below).Distinct().Count() == 2)
            {
                var wz = now.Elevation(wsi);
                var pts = area.PointNames.Select(n => now.Point(n)!).ToList();
                var host = now.AreaAssigns.Where(w => !SlabDefs.IsOpening(w) && w.Section is { Length: > 0 })
                    .Select(w => (w, ar: now.Areas.Find(x => x.Label == w.Label))).Where(x => x.ar is { Kind: AreaKind.Wall, PointNames.Count: 4 })
                    .Select(x => (x.w, c: WallOpenings.Corners(now, x.ar!, x.w.Story)))
                    // The wall whose face holds it, or once Divide Walls for Openings has cut the wall round it, a piece
                    // in its plane that touches it (every-button rerun 2026-12-06: A144 after the divide).
                    .Select(x => (x.w, x.c, on: pts.Count(p => OnWall(x.c, p.X, p.Y, wz - p.Below)), plane: pts.All(p => InPlane(x.c, p.X, p.Y))))
                    .Where(x => x.plane && x.on > 0).OrderByDescending(x => x.on).Select(x => (x.w, x.c)).FirstOrDefault();
                if (host.w is null) { No($"{label} (a wall opening in no wall)"); continue; }
                var (wlab, wst, wprop) = (a.Label, a.Story, host.w.Section!);
                planned.Add(("area", wlab, wst));
                Do($"{label}: wall opening in {host.w.Label}", e =>
                {
                    var list = pts.Select(p =>
                    {
                        if (((e.IsSafe20 ? null : Joint(p.Name, wst)) ?? e.JointAt(p.X, p.Y, wz, p.Below)) is { } j) return j;
                        e.NewPointName = was.Point(p.Name) is null ? p.Name : null;
                        j = e.AddJoint(p.X, p.Y, wz, dz: p.Below);
                        e.NewPointName = null;
                        return newJoints[(p.Name, wst)] = j;
                    }).ToList();
                    // Bottom, bottom, top, top, as the Engine draws them and ETABS keeps them (R35); AddWallOpening refuses others.
                    e.NewLabel = wlab; newAreas[(wlab, wst)] = e.AddWallOpening(list, wprop); e.NewLabel = null;
                });
                continue;
            }
            // A cladding panel (auto_draw_cladding), as ETABS 23.2 saved E1 (EdbEdits.Cladding.cs): its joints, the ones the
            // file has not got yet added at their own story's level on the Engine's plan points, as a new wall's are.
            if (area is { Kind: AreaKind.Null } && a.Section == "None" && EdbEdits.IsCladding(area.PointNames, area.StoriesBelow) && StoryIndex(a.Story) is var csi and >= 1
                && area.PointNames.All(n => now.Point(n) is not null))
            {
                var (clab, cst) = (a.Label, a.Story);
                var corners = area.PointNames.Select((n, k) => (P: now.Point(n)!, Story: now.Stories[csi - area.StoriesBelow[k]].Name, Z: now.Elevation(csi - area.StoriesBelow[k]))).ToList();
                planned.Add(("area", clab, cst));
                Do($"{label}: cladding", e =>
                {
                    var list = corners.Select(c =>
                    {
                        if ((Joint(c.P.Name, c.Story) ?? e.JointAt(c.P.X, c.P.Y, c.Z, c.P.Below)) is { } j) return j;
                        e.NewPointName = was.Point(c.P.Name) is null ? c.P.Name : null;
                        j = e.AddJoint(c.P.X, c.P.Y, c.Z, dz: c.P.Below);
                        e.NewPointName = null;
                        EngineBaseRestraint(e, j, c.P.Name, c.Story);
                        return newJoints[(c.P.Name, c.Story)] = j;
                    }).ToList();
                    e.NewLabel = clab; newAreas[(clab, cst)] = e.AddCladding(list); e.NewLabel = null;
                });
                continue;
            }
            // Any other opening (O01 to O08 of refused-5, 2027-01-01): three corners or five, clockwise, on joints the file has, or upright
            // over a story's level: an area with no section, drawn as one is, and then marked an opening.
            // So is a slab or wall drawn and made an opening before the first save: the Engine keeps its kind, and it was written as a slab (2027-01-02).
            var hole = SlabDefs.IsOpening(a);
            // SAFE's, which has no save of an area without a section: drawn as a slab or wall is, and turned into an opening where it
            // stands, the step ETABS's FS17 and AS1b's W7 show (not proven in SAFE, Ahmed 2027-01-01).
            var safeHole = hole && (names.Safe20 || names.Safe227) ? now.ShellSections.FirstOrDefault()?.Name ?? "" : null;
            if (hole && area is null) area = SlabDefs.OpeningAreas(now).Find(o => o.Area.Label == a.Label && o.Story == a.Story).Area;
            if (area is null || (hole ? safeHole ?? "None" : a.Section) is not { Length: > 0 } prop) { No(label); continue; }
            // A level area with no section (Property None) is drawn as a floor is (F6 of refused-3, 2026-12-31).
            // So is an upright one, as a wall is (N2 of refused-4, 2027-01-01).
            var upright = area.Kind == AreaKind.Wall || area.Kind == AreaKind.Null && (hole || prop == "None" && !SlabDefs.IsOpening(a)) && (area.StoriesBelow.Any(b => b != 0) || area.PointNames.Select(n => now.Point(n)?.Below ?? 0).Distinct().Count() > 1);
            var level = area.Kind == AreaKind.Floor || area.Kind == AreaKind.Null && (hole || prop == "None" && !SlabDefs.IsOpening(a)) && !upright;
            var si = StoryIndex(a.Story);
            var (lab, astory) = (a.Label, a.Story);
            // A wall's insertion point as the Engine has it (add_walls gives MIDDLE; the floor the wall copies has TOP).
            var wallTop = Text(a.Extra, "CARDINALPOINT") is { } wcp && wcp == "TOP";
            var wallMesh = (Text(a.Extra, "OBJMESHTYPE"), Number(a.Extra, "MESHVERT"), Number(a.Extra, "MESHHORIZ"));
            var wallNoEdges = Text(a.Extra, "ADDRESTRAINT") is { } wallEdges && !SaysYes(wallEdges);
            planned.Add(("area", lab, astory));
            if (hole) holes.Add((lab, astory));
            // A new wall's pier label, as an existing wall's is given below (pieces of a divided wall keep the wall's:
            // every-button test 2026-12-06), once the labels this save defines are in.
            if (area.Kind == AreaKind.Wall && Text(a.Extra, "PIER") is { Length: > 0 } newPier)
                Late($"{label}: pier {newPier}", e => { if (newAreas.GetValueOrDefault((lab, astory)) is { } w) e.SetAreaPier(w, newPier); });
            var joints = area.PointNames.Select((pt, k) => si - area.StoriesBelow.ElementAtOrDefault(k) is var at && at >= 0 ? Joint(pt, now.Stories[at].Name) : null).ToList();
            // A floor whose corners are not joints in the file yet (replace floors, a slab drawn on new points): the
            // joints are added first at the story's level, on the Engine's plan points, as a new beam's ends are.
            if (joints.Any(j => j is null) && level && area.StoriesBelow.All(b => b >= 0 && b <= si) && si >= 0
                && area.PointNames.All(n => now.Point(n) is not null))
            {
                var top = Text(a.Extra, "CARDINALPOINT") is not { } cp0 || cp0 == "TOP";
                // Each at its own story's level: a floor on a slope has corners on stories below (A19 of refused-5, 2027-01-01).
                var corners = area.PointNames.Select((n, k) => (P: now.Point(n)!, Story: now.Stories[si - area.StoriesBelow.ElementAtOrDefault(k)].Name, Z: now.Elevation(si - area.StoriesBelow.ElementAtOrDefault(k)))).ToList();
                var floorAngle = Number(a.Extra, "ANG") ?? 0;
                var floorDiaphragm = a.Diaphragm;
                var floorMesh = Text(a.Extra, "OBJMESHTYPE") ?? (area.Kind == AreaKind.Null ? "DEFAULT" : null); // no word for it on a null area
                Do($"{label}: floor {prop} (with its new corner joints)", e =>
                {
                    var list = corners.Select(c =>
                    {
                        var (p, at, z) = c;
                        if (((e.IsSafe20 ? null : Joint(p.Name, at)) ?? e.JointAt(p.X, p.Y, z, p.Below)) is { } j) return j;
                        e.NewPointName = was.Point(p.Name) is null ? p.Name : null;
                        j = e.AddJoint(p.X, p.Y, z, dz: p.Below);
                        e.NewPointName = null;
                        EngineBaseRestraint(e, j, p.Name, at);
                        return newJoints[(p.Name, at)] = j;
                    }).ToList();
                    e.NewLabel = lab; var made = newAreas[(lab, astory)] = e.AddArea(list, prop); e.NewLabel = null; e.SetAreaInsertionTop(made, top);
                    e.SetFloorMeshType(made, floorMesh);
                    e.SetFloorAngle(made, floorAngle);
                    if (floorDiaphragm is { Length: > 0 } d) e.SetAreaDiaphragm(made, d);
                });
                continue;
            }
            // A wall whose corners are not joints in the file yet (add_walls on a new story): each joint is added at its
            // own story's level on the Engine's plan point, as a floor's are above.
            // Pieces of a wall divided for its openings (R37) have corners on plan points with DZ, and their own story offsets.
            if (joints.Any(j => j is null) && upright && area.StoriesBelow.Count >= 3 && area.StoriesBelow.All(b => b >= 0 && b <= si) && si >= 1
                && area.PointNames.All(n => now.Point(n) is not null))
            {
                var corners = area.PointNames.Select((n, k) => (P: now.Point(n)!, Story: now.Stories[si - area.StoriesBelow[k]].Name, Z: now.Elevation(si - area.StoriesBelow[k]))).ToList();
                Do($"{label}: wall {prop} (with its new corner joints)", e =>
                {
                    var list = corners.Select(c =>
                    {
                        if (((e.IsSafe20 ? null : Joint(c.P.Name, c.Story)) ?? e.JointAt(c.P.X, c.P.Y, c.Z, c.P.Below)) is { } j) return j;
                        e.NewPointName = was.Point(c.P.Name) is null ? c.P.Name : null;
                        j = e.AddJoint(c.P.X, c.P.Y, c.Z, dz: c.P.Below);
                        e.NewPointName = null;
                        EngineBaseRestraint(e, j, c.P.Name, c.Story);
                        return newJoints[(c.P.Name, c.Story)] = j;
                    }).ToList();
                    e.NewLabel = safeHole is null ? lab : null; var wall = newAreas[(lab, astory)] = e.AddWall(list, prop); e.NewLabel = null; e.SetAreaInsertionTop(wall, wallTop); if (!hole) e.SetWallMeshType(wall, wallMesh); if (wallNoEdges) e.SetWallEdgeRestraints(wall, false);
                });
                continue;
            }
            if (joints.Any(j => j is null)) { No($"{label} (a corner joint not in the file yet)"); continue; }
            var list = joints.Select(j => j!).ToList();
            if (level && area.StoriesBelow.All(b => b >= 0))
            {
                var top = Text(a.Extra, "CARDINALPOINT") is not { } cp || cp == "TOP";
                var (fa, fd, fm) = (Number(a.Extra, "ANG") ?? 0, a.Diaphragm, Text(a.Extra, "OBJMESHTYPE") ?? (area.Kind == AreaKind.Null ? "DEFAULT" : null));
                Do($"{label}: floor {prop}", e =>
                {
                    e.NewLabel = lab; var made = newAreas[(lab, astory)] = e.AddArea(list, prop); e.NewLabel = null; e.SetAreaInsertionTop(made, top);
                    e.SetFloorMeshType(made, fm);
                    if (fa != 0) e.SetFloorAngle(made, fa);
                    if (fd is { Length: > 0 } d) e.SetAreaDiaphragm(made, d);
                });
            }
            else if (upright && area.StoriesBelow.Count >= 3 && area.StoriesBelow.All(b => b >= 0))
                Do($"{label}: wall {prop}", e => { e.NewLabel = safeHole is null ? lab : null; var wall = newAreas[(lab, astory)] = e.AddWall(list, prop); e.NewLabel = null; e.SetAreaInsertionTop(wall, wallTop); if (!hole) e.SetWallMeshType(wall, wallMesh); if (wallNoEdges) e.SetWallEdgeRestraints(wall, false); });
            else No($"{label} ({area.Kind})");
        }
        foreach (var a in now.AreaAssigns)
            if (holes.Contains((a.Label, a.Story)))
                Do($"new area {a.Label} at {a.Story}: made an opening", e =>
                {
                    var made = newAreas[(a.Label, a.Story)];
                    if (names.Safe20 || names.Safe227) e.FloorToOpeningInPlace(made, a.Label); else e.NullAreaToOpening(made);
                });

        SecondFrameSteps(was, now, names, newFrames, Do, No);

        // Deleted objects.
        foreach (var a in was.LineAssigns.Where(a => now.LineOn(a.Label, a.Story) is null))
        {
            foreach (var second in names.Seconds.GetValueOrDefault((a.Label, a.Story)) ?? []) Do($"delete the second frame on {a.Label} at {a.Story}", e => e.DeleteFrame(second));
            if (names.Frames.TryGetValue((a.Label, a.Story), out var u)) Do($"delete frame {a.Label} at {a.Story}", e => e.DeleteFrame(u));
        }
        foreach (var a in was.AreaAssigns.Where(a => now.AreaOn(a.Label, a.Story) is null))
            if (names.Areas.TryGetValue((a.Label, a.Story), out var u)) Do($"delete area {a.Label} at {a.Story}", e => e.DeleteArea(u));
        LoneJointRemovals(was, now, names, Do);
        SupportsLeftAlone(was, now, names, Do);

        // Frames: section, angle and modifiers on frames the file has.
        var wasLines = was.LineAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.LineAssigns)
        {
            if (!wasLines.TryGetValue((a.Label, a.Story), out var old))
            {
                // A new frame with a line spring: a copy (Replicate) of a beam that has one (every option in one run on the run
                // copy, Ahmed 2026-12-23). The spring's property goes in first, so this comes with the late steps.
                if (Text(a.Extra, "SPRINGPROP") is { Length: > 0 } springOf)
                    Late($"frame {a.Label} at {a.Story}: line spring {springOf}", e => { if (newFrames.GetValueOrDefault((a.Label, a.Story)) is { } drawn) e.SetLineSpring(drawn, springOf); });
                continue;
            }
            if (!names.Frames.TryGetValue((a.Label, a.Story), out var unique)) { No($"frame {a.Label} at {a.Story} (not found in the file)"); continue; }
            var label = $"frame {a.Label} at {a.Story}";
            if (a.Section != old.Section && a.Section is { Length: > 0 } section) Do($"{label}: section {section}", e => e.SetFrameSection(unique, section));
            var (angleWas, angleNow) = (Number(old.Extra, "ANG") ?? 0, Number(a.Extra, "ANG") ?? 0);
            if (angleWas != angleNow) Do($"{label}: angle {N(angleNow)}", e => e.SetFrameAngle(unique, angleNow));
            var (modsWas, modsNow) = (FrameModifiers(old.Extra), FrameModifiers(a.Extra));
            if (!modsWas.SequenceEqual(modsNow)) Do($"{label}: modifiers {string.Join(" ", modsNow.Select(N))}", e => e.SetFrameModifiers(unique, modsNow));
            var (relWas, relNow) = (Text(old.Extra, "RELEASE"), Text(a.Extra, "RELEASE"));
            var (masksWas, masksNow) = (ReleaseMasks(relWas), ReleaseMasks(relNow));
            if (relWas != relNow && !(masksWas is not null && masksNow is not null && masksWas.SequenceEqual(masksNow)))
            {
                if ((relWas is null || masksWas is not null) && (relNow is null || masksNow is not null))
                    Do($"{label}: release {relNow ?? "none"}{(relWas is null ? "" : NotProvenMark)}", e => e.SetFrameReleases(unique, masksNow ?? new int[6], over: true));
                else No($"{label}: release {relNow ?? "none"} (was {relWas ?? "none"})");
            }
            var (pierWas, pierNow) = (Text(old.Extra, "PIER"), Text(a.Extra, "PIER"));
            if (pierWas != pierNow)
            {
                if (pierNow is { Length: > 0 } pier) Late($"{label}: pier {pier}", e => { if (pierWas is null) e.SetFramePier(unique, pier); else e.ChangeFrameLabel(unique, pier, true); });
                else Late($"{label}: no pier label", e => e.ChangeFrameLabel(unique, "", true));
            }
            var (spWas, spNow) = (Text(old.Extra, "SPANDREL"), Text(a.Extra, "SPANDREL"));
            if (spWas != spNow)
            {
                if (spNow is { Length: > 0 } spandrel) afterLabels.Add(($"{label}: spandrel {spandrel}", e => { if (spWas is null) e.SetFrameSpandrel(unique, spandrel); else e.ChangeFrameLabel(unique, spandrel, false); }));
                else Late($"{label}: no spandrel label", e => e.ChangeFrameLabel(unique, "", false));
            }
            var (cpWas, cpNow) = (Number(old.Extra, "CARDINALPT"), Number(a.Extra, "CARDINALPT"));
            if (cpWas != cpNow)
            {
                // The Engine's words say which of ETABS's two ways it is: CARDINALPT alone is the point with no offset record and
                // the stiffness flag 0, as ETABS 23.2 keeps beams drawn in its window (B608, B611, B613 of the run copy); with
                // TRANSFORMSTIFF "Yes" and OFFSETSYS LOCAL it is the point, the flag and an offset record, as SetInsertionPoint
                // saved it (135 of series 3). Either reads back as the Engine has it (every-command test on 00-base
                // 2026-12-06: assign_frame_data cardinal 8 read back with OFFSETSYS LOCAL and TRANSFORMSTIFF the Engine lacked).
                var transformed = E2kText.Unquote(Text(a.Extra, "TRANSFORMSTIFF") ?? "").Equals("Yes", StringComparison.OrdinalIgnoreCase);
                if (cpWas is null && cpNow is { } cp && transformed) Do($"{label}: cardinal point {N(cp)}, stiffness transformed", e => e.SetCardinalPoint(unique, (int)cp));
                else if (cpWas is null && cpNow is { } cp2) Do($"{label}: cardinal point {N(cp2)}", e => e.SetDrawnCardinalPoint(unique, (int)cp2));
                // A frame that holds a point already takes the new one in the same field, its offset record and stiffness flag
                // as they are (real SAFE 22.7 file, Model-A 2026-12-23: beam B1 drawn at 8, assign_frame_data cardinal 5).
                else Do($"{label}: cardinal point {N(cpNow ?? 10)}", e => e.ChangeCardinalPoint(unique, (int)(cpNow ?? 10)));
            }
            // End length offsets of the user's (assign_frame_data / assign_joint_data), where the frame had none.
            var (offIWas, offINow) = (Number(old.Extra, "LENGTHOFFI"), Number(a.Extra, "LENGTHOFFI"));
            var (offJNow, rigidNow, rigidWas) = (Number(a.Extra, "LENGTHOFFJ"), Number(a.Extra, "RIGIDZONE"), Number(old.Extra, "RIGIDZONE"));
            if (offIWas != offINow || Number(old.Extra, "LENGTHOFFJ") != offJNow || Number(old.Extra, "RIGIDZONE") != rigidNow)
            {
                if (offIWas is null && Number(old.Extra, "LENGTHOFFJ") is null && Number(old.Extra, "RIGIDZONE") is null)
                    Do($"{label}: end offsets {N(offINow ?? 0)} {N(offJNow ?? 0)} {N(rigidNow ?? 0)}", e => EndOffsets(e, unique, a, offINow ?? 0, offJNow ?? 0, rigidNow ?? 0));
                // Offsets of the user's it has already, given other values: the same three doubles after the automatic flag
                // (133 of series 3), so they are set over (0.4.115 every-option test: offset_j and rigid_zone after offset_i).
                else if (offINow is not null || offJNow is not null || rigidNow is not null)
                    Do($"{label}: end offsets {N(offINow ?? 0)} {N(offJNow ?? 0)} {N(rigidNow ?? 0)}", e => EndOffsets(e, unique, a, offINow ?? 0, offJNow ?? 0, rigidNow ?? 0));
                else Do($"{label}: end offsets back to automatic", e => { e.AutomaticEndOffsets(unique); if (rigidWas is not null) e.SetAutomaticRigidZone(unique, 0); });
            }
            // Output stations (Assign > Frame > Output Stations; A05 of request 18): a least number is written.
            var (staWas, staNow) = (Text(old.Extra, "MINNUMSTA") + "|" + Text(old.Extra, "MAXSTASPC"), Text(a.Extra, "MINNUMSTA") + "|" + Text(a.Extra, "MAXSTASPC"));
            if (staWas != staNow)
            {
                if (Number(a.Extra, "MINNUMSTA") is { } count && count == Math.Floor(count) && count >= 1 && Text(a.Extra, "MAXSTASPC") is null)
                    Do($"{label}: output stations at least {N(count)}", e => e.SetMinimumStations(unique, (int)count));
                // A largest spacing, kept as every beam drawn in ETABS keeps it (SetNewFrameStationSpacing), with the count it gives.
                else if (Number(a.Extra, "MAXSTASPC") is { } spacing && spacing > 0) Do($"{label}: output stations every {N(spacing)} at most", e => e.SetNewFrameStationSpacing(unique, spacing));
                else No($"{label}: output stations ({Text(a.Extra, "MINNUMSTA")} {Text(a.Extra, "MAXSTASPC")})");
            }
            // A line spring (Assign > Frame > Line Springs), as ETABS 23.2 keeps it (FINALSAVES FS20, EdbEdits.FSpring.cs).
            var (lsWas, lsNow) = (Text(old.Extra, "SPRINGPROP"), Text(a.Extra, "SPRINGPROP"));
            if (lsWas != lsNow) Late($"{label}: line spring {lsNow ?? "none"}", e => e.SetLineSpring(unique, lsNow));
            FrameWordSteps(label, unique, old.Extra, a.Extra, Do);
            string[] handled = [.. FrameWordsWritten, .. FrameModifierKeys, "RELEASE", "PIER", "SPANDREL", "CARDINALPT", "LENGTHOFFI", "LENGTHOFFJ", "RIGIDZONE", "MINNUMSTA", "MAXSTASPC", "SPRINGPROP", .. MomentBeam.Words];
            if (!SameRest(old.Extra, a.Extra, "ANG", handled)) No($"{label}: other assignments ({Rest(a.Extra, "ANG", handled)})");
        }

        // Areas: property, diaphragm and pier label on areas the file has (a diaphragm or pier label the same save adds goes
        // in first, so those two come after the labels: every-button test 2026-12-06, CPM-D2 and CPM-P1).
        var wasAreas = was.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.AreaAssigns)
        {
            if (!wasAreas.TryGetValue((a.Label, a.Story), out var old))
            {
                // A new area on its soil support (a mat template's slabs, 2026-12-23).
                if (Text(a.Extra, "SPRINGPROP") is { Length: > 0 } soil && StoryIndex(a.Story) > 0)
                    Late($"area {a.Label} at {a.Story}: area spring {soil}", e => { if (newAreas.GetValueOrDefault((a.Label, a.Story)) is { } drawn) e.SetAreaSpring(drawn, soil); });
                continue;
            }
            if (!names.Areas.TryGetValue((a.Label, a.Story), out var unique)) { No($"area {a.Label} at {a.Story} (not found in the file)"); continue; }
            var label = $"area {a.Label} at {a.Story}";
            // A floor made an opening (assign_shell_data opening): ETABS 23.2's SetOpening turns it into a null opening area
            // on the same corners with no property (F1, 2026-12-14: CPM-OP1's F3 became AREA "A2" AREA, OPENING "Yes"). Written
            // as the floor deleted and the opening drawn on its corners, under the Engine's label (ETABS's own label rule
            // gave A2 there and is not learnt). Only a flat four-corner floor of one story whose plan points no other object uses.
            if (!SlabDefs.IsOpening(old) && SlabDefs.IsOpening(a))
            {
                var fl = now.Areas.Find(x => x.Label == a.Label);
                var others = now.AreaAssigns.Count(x => x.Label == a.Label);
                var sharedPoints = fl is null ? [] : fl.PointNames.Where(pn => now.Areas.Any(o => o.Label != a.Label && o.PointNames.Contains(pn))
                    || now.Lines.Any(l => l.PointI == pn || l.PointJ == pn)).ToList();
                // A floor with loads or rows of its own is turned where it stands, which keeps them as the Engine does (single changes, 2026-12-23).
                var bare = !now.AreaLoads.Any(x => x.Object == a.Label && x.Story == a.Story) && a.Tables is not { Count: > 0 };
                if (bare && fl is { Kind: AreaKind.Floor, PointNames.Count: 4 } && fl.StoriesBelow.All(b => b == 0) && others == 1 && sharedPoints.Count == 0 && !names.Safe20
                    && StoryIndex(a.Story) is var osi and > 0)
                {
                    var corners = fl.PointNames.Select(pn => now.Point(pn)!).Select(p => (p.X, p.Y)).ToList();
                    var onames = fl.PointNames.Select(pn => (string?)pn).ToList();
                    var (olab, oz) = (a.Label, now.Elevation(osi));
                    if (Polygon2(corners) < 0) { corners.Reverse(); onames.Reverse(); }
                    Do($"{label}: made an opening", e => { e.NewLabel = olab; e.FloorToOpening(unique, corners, oz, onames); e.NewLabel = null; });
                }
                // Corners other objects share: the floor turned where it stands, as ETABS 23.2 saved FS17 (EdbEdits.OpeningInPlace.cs);
                // SAFE 20.1's always so, which keeps its loads.
                // A wall too: AS1b's W7 (2026-12-23).
                else if (fl is { Kind: AreaKind.Floor or AreaKind.Wall } && others == 1 && (fl.Kind == AreaKind.Wall || sharedPoints.Count > 0 || names.Safe20 || !bare)) { var olab = a.Label; Do($"{label}: made an opening", e => e.FloorToOpeningInPlace(unique, olab)); }
                // An area with no section the file has (an opening made an area again, or one drawn so): its own record only says it is an opening.
                else if (fl is { Kind: AreaKind.Null }) Do($"{label}: made an opening", e => e.NullAreaToOpening(unique));
                else No($"{label}: made an opening ({(fl?.Kind == AreaKind.Floor ? sharedPoints.Count > 0 ? "its corners are other objects' too" : "not a flat four-corner floor of one story" : $"a {fl?.Kind}")})");
                continue;
            }
            // An opening made a floor or wall again: an area with no section on the same bay, given its section below if it has one.
            var closed = SlabDefs.IsOpening(old) && !SlabDefs.IsOpening(a);
            if (closed) Do($"{label}: no opening any more", e => e.OpeningToNullArea(unique));
            // An opening has no property and no diaphragm in the file; the Engine keeps the ones of the slab it was made from (2027-01-02).
            var stillOpen = SlabDefs.IsOpening(old) && SlabDefs.IsOpening(a);
            if (!stillOpen && a.Section != old.Section && a.Section is { Length: > 0 } section && !(closed && section == "None")) Do($"{label}: property {section}", e => e.SetAreaProperty(unique, section));
            if (!stillOpen && a.Diaphragm != old.Diaphragm)
            {
                if (a.Diaphragm is { Length: > 0 } d) Late($"{label}: diaphragm {d}", e => e.SetAreaDiaphragm(unique, d));
                else Do($"{label}: no diaphragm", e => e.NoAreaDiaphragm(unique));
            }
            var (pierWas, pierNow) = (Text(old.Extra, "PIER"), Text(a.Extra, "PIER"));
            if (pierWas != pierNow)
            {
                if (pierNow is { Length: > 0 } p) Late($"{label}: pier {p}", e => e.SetAreaPier(unique, p));
                else Do($"{label}: no pier label", e => e.NoAreaPier(unique));
            }
            var (modsWas, modsNow) = (AreaModifiers(old.Extra), AreaModifiers(a.Extra));
            if (!modsWas.SequenceEqual(modsNow))
            {
                Do($"{label}: modifiers {string.Join(" ", modsNow.Select(N))}", e => e.SetAreaModifiers(unique, modsNow));
            }
            // A flat floor's local axis angle (Assign > Shell > Local Axes; every-button test 2026-12-06 on F695): turned in
            // plan as replace floors turns a new one (SetFloorAngle). A wall or sloped area turns about its own axis 3 (SetAreaAngle).
            var (angWas, angNow) = (Number(old.Extra, "ANG") ?? 0, Number(a.Extra, "ANG") ?? 0);
            if (angWas != angNow)
            {
                if (now.Areas.Find(x => x.Label == a.Label) is { Kind: AreaKind.Floor } floor && floor.StoriesBelow.All(b => b == 0))
                    Do($"{label}: local axis angle {N(angNow)}", e => e.SetFloorAngle(unique, angNow));
                else Do($"{label}: local axis angle {N(angNow)}", e => e.SetAreaAngle(unique, angNow));
            }
            // An area spring (soil support), as SAFE 20.1 keeps it (safe20-edits4/02, Ehab 2026-12-06).
            var (asWas, asNow) = (Text(old.Extra, "SPRINGPROP"), Text(a.Extra, "SPRINGPROP"));
            if (asWas != asNow) Late($"{label}: area spring {asNow ?? "none"}", e => e.SetAreaSpring(unique, asNow));
            var isWall = now.Areas.Find(x => x.Label == a.Label)?.Kind == AreaKind.Wall;
            AreaWordSteps(label, unique, isWall, old.Extra, a.Extra, Do, Late, No, EdbModel.IsRigidMesh(a));
            string[] areaHandled = isWall ? [.. AreaWordsWritten, .. AreaModifierKeys, "ANG", "SPRINGPROP"] : [.. AreaWordsWritten, .. AreaModifierKeys, "ANG", "SPRINGPROP"];
            if (closed) areaHandled = [.. areaHandled, "OPENING"];
            if (!SameRest(old.Extra, a.Extra, "PIER", areaHandled)) No($"{label}: other assignments ({Rest(a.Extra, "PIER", areaHandled)})");
        }

        // Joint restraints: fixed or pinned.
        var wasJoints = was.PointAssigns.GroupBy(a => (a.Point, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.PointAssigns)
        {
            // The joint of the file went with the deleted story's columns (ST3D): the one that comes down in its place is another, which
            // the story delete puts there and UnderDeletedStories gives its support and mesh.
            if (goneJoints.Contains((a.Point, a.Story))) continue;
            var old = wasJoints.GetValueOrDefault((a.Point, a.Story));
            if ((old?.Diaphragm ?? "") != (a.Diaphragm ?? "") && names.Joints.TryGetValue((a.Point, a.Story), out var dj))
            {
                if (old?.Diaphragm is not { Length: > 0 } && a.Diaphragm is { Length: > 0 } d) Late($"joint {a.Point} at {a.Story}: diaphragm {d}", e => e.SetJointDiaphragm(dj, d)); // after a diaphragm this save defines (0.4.113 bug 16), as an area's
                else { var disc = a.Diaphragm ?? ""; Late($"joint {a.Point} at {a.Story}: diaphragm {(disc.Length > 0 ? disc : "none")}", e => e.ChangeJointDiaphragm(dj, disc)); }
            }
            // A joint the file has not got: made by an object this save adds, or on its own (add_joints, USERJOINT): it is
            // found or added once the objects are in, then given the Engine's restraint.
            if (!names.Joints.ContainsKey((a.Point, a.Story)) && old is null && now.Point(a.Point) is { } np && StoryIndex(a.Story) is var ji && ji >= 0)
            {
                var (jx, jy, jz, jdz) = (np.X, np.Y, now.Elevation(ji), np.Below);
                var nset = (a.Restraint ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
                bool npinned = nset.SetEquals(["UX", "UY", "UZ"]), nfixed = nset.SetEquals(["UX", "UY", "UZ", "RX", "RY", "RZ"]);
                if (nset.Count > 0 && EdbEdits.RestraintCode(nset) is null) { No($"joint {a.Point} at {a.Story}: restraint {a.Restraint}"); continue; }
                if (a.Diaphragm is { Length: > 0 }) { No($"joint {a.Point} at {a.Story}: diaphragm {a.Diaphragm}"); continue; }
                var (pname, pst) = (a.Point, a.Story);
                var nuser = a.Extra.Any(x => x.Contains("USERJOINT"));
                Do($"joint {a.Point} at {a.Story}{(nset.Count > 0 ? $": {(npinned ? "pinned" : nfixed ? "fixed" : a.Restraint)}" : "")}", e =>
                {
                    var u = e.JointAt(jx, jy, jz, jdz);
                    if (u is null)
                    {
                        e.NewPointName = was.Point(pname) is null && !newJoints.Keys.Any(k => k.Item1 == pname) ? pname : null;
                        u = newJoints[(pname, pst)] = e.AddJoint(jx, jy, jz, dz: jdz);
                        e.NewPointName = null;
                    }
                    if (nset.Count == 0) e.RemoveRestraint(u);
                    else e.SetRestraint(u, nset);
                    if (nuser) e.SetSafe20UserJoint(u);
                });
                continue;
            }
            // A point spring on a joint the file has (SAFE 20.1: safe20-edits4/04, Ehab 2026-12-06; ETABS 23.2: edits2/28,
            // every-button rerun 2026-12-06, joint 546 at Base with CPM-PS).
            var (psWas, psNow) = (old is null ? null : Text(old.Extra, "SPRINGPROP"), Text(a.Extra, "SPRINGPROP"));
            if (psWas != psNow && names.Joints.TryGetValue((a.Point, a.Story), out var springJoint))
                Late($"joint {a.Point} at {a.Story}: point spring {psNow ?? "none"}", e => { if (e.IsSafe20) e.SetPointSpring(springJoint, psNow); else e.SetJointSpring(springJoint, psNow); });
            else if (psWas != psNow) No($"joint {a.Point} at {a.Story}: point spring {psNow ?? "none"}");
            if ((old?.Restraint ?? "") == (a.Restraint ?? "")) continue;
            if (!names.Joints.TryGetValue((a.Point, a.Story), out var unique)) { No($"joint {a.Point} at {a.Story} (not found in the file)"); continue; }
            var set = (a.Restraint ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var pinned = set.SetEquals(["UX", "UY", "UZ"]);
            var fixd = set.SetEquals(["UX", "UY", "UZ", "RX", "RY", "RZ"]);
            if (set.Count == 0) { Do($"joint {a.Point} at {a.Story}: free", e => e.RemoveRestraint(unique)); continue; }
            if (EdbEdits.RestraintCode(set) is null) { No($"joint {a.Point} at {a.Story}: restraint {a.Restraint}"); continue; }
            Do($"joint {a.Point} at {a.Story}: {(pinned ? "pinned" : fixd ? "fixed" : a.Restraint)}", e => e.SetRestraint(unique, set));
        }

        // New shell uniform load sets go in before a slab is given one (EdbSave.LoadSets).
        LoadSetPlan(was, now, Do, No);
        // Uniform gravity loads on frames and areas, one new load where the object had none in that pattern.
        foreach (var (kind, wasLoads, nowLoads) in new (string, IEnumerable<ObjectLoad>, IEnumerable<ObjectLoad>)[]
                 { ("frame", was.LineLoads, now.LineLoads), ("area", was.AreaLoads, now.AreaLoads) })
        {
            var a = wasLoads.Select(Key).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
            var b = nowLoads.Select(Key).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
            var nowCount = new Dictionary<string, int>(b);
            // A deleted object's loads go with it (ETABS keeps them in the object's own record).
            var gone = (kind == "frame" ? was.LineAssigns.Where(x => now.LineOn(x.Label, x.Story) is null).Select(x => $"{x.Label}|{x.Story}|")
                : was.AreaAssigns.Where(x => now.AreaOn(x.Label, x.Story) is null).Select(x => $"{x.Label}|{x.Story}|")).ToList();
            // Loads taken off or changed (a changed load is the old one off and the new one on): their records come out
            // of the object's list first, so a replacement in the same pattern goes on a list with none (EdbEdits.LoadRemoves).
            foreach (var l in wasLoads.GroupBy(Key).Select(g => g.First()).ToList())
            {
                var key = Key(l);
                var extra = a[key] - b.GetValueOrDefault(key);
                if (E2kText.Value(l.Tokens, "TYPE") == OpenWind) continue; // AssignRowSteps
                if (extra <= 0 || gone.Any(g => key.StartsWith(g, StringComparison.Ordinal)) || goneLoadPatterns.Any(g => key.Contains(g, StringComparison.Ordinal))) continue;
                if (!(kind == "frame" ? names.Frames : names.Areas).TryGetValue((l.Object, l.Story), out var holder)) continue;
                if (LoadOff(kind, l, holder) is not { } off) continue;
                for (var i = 0; i < extra; i++) Do($"{kind} {l.Object} at {l.Story}: load off ({string.Join(" ", l.Tokens)})", off);
                b[key] = a[key];
            }
            foreach (var l in nowLoads)
            {
                var key = Key(l);
                if (a.GetValueOrDefault(key) >= nowCount[key]) continue;
                a[key] = a.GetValueOrDefault(key) + 1;
                var label = $"{kind} {l.Object} at {l.Story}";
                var (obj, ost) = (l.Object, l.Story);
                var known = (kind == "frame" ? names.Frames : names.Areas).ContainsKey((obj, ost)) || planned.Contains((kind, obj, ost));
                // A load on an object made in this same save is put on it by the name the writer gave it.
                var lookup = kind == "frame" ? names.Frames : names.Areas;
                var made = kind == "frame" ? newFrames : newAreas;
                var unique = known ? obj : null;
                string U() => lookup.GetValueOrDefault((obj, ost)) ?? made.GetValueOrDefault((obj, ost)) ?? throw new NotSupportedException($"{label}: the {kind} was not made in this save");
                var type = E2kText.Value(l.Tokens, "TYPE");
                var dir = E2kText.Value(l.Tokens, "DIR");
                var pattern = l.Pattern;
                // A strain load is SAP2000's own (ETABS 23.2 has none: request 21, 2026-12-06), kept while the model was
                // made for SAP2000: no ETABS input, so no change to the .EDB (as SAP2000's own object tables, PR 613).
                if (type is "STRAIN" or OpenWind) continue; // the wind parameters: AssignRowSteps
                if (unique is null) { No($"{label}: load {string.Join(" ", l.Tokens)}"); continue; }
                // A slab's shell uniform load set, in place of the one it had (edits3 131: the set's place in the list).
                if (kind == "area" && type == "UNIFLOADSET" && LoadSets.SetOf(l) is { } setName && l.Tokens.Count == 3)
                {
                    Do($"{label}: load set {setName}", e => e.SetAreaLoadSet(U(), setName));
                    continue;
                }
                if (kind == "area" && type == "UNIFF" && dir != "GRAV" && DirectionCode(dir) is { } side && Number(l.Tokens, "FVAL") is { } pressure && l.Tokens.Count == 8)
                    Do($"{label}: {N(pressure)} in direction {dir} in {pattern}", e => e.AddAreaUniformLoad(U(), pattern, side, pressure));
                else if (kind == "area" && type == "NONUNIF" && Slope(l) is { } slope)
                    Do($"{label}: non-uniform load {dir} in {pattern}", e => e.AddAreaNonUniformLoad(U(), pattern, slope.V[0], slope.V[1], slope.V[2], slope.V[3], slope.Dir, slope.Restriction));
                else if (kind == "area" && type == "WINDPRESS" && now.Target != "safe" && Number(l.Tokens, "CP") is { } cp)
                    Do($"{label}: wind pressure coefficient {N(cp)} in {pattern}", e => e.AddAreaWindPressure(U(), pattern, cp, E2kText.Value(l.Tokens, "WINDWARD") != "NO"));
                else if (type == "UNIFF" && dir == "GRAV" && Number(l.Tokens, "FVAL") is { } v && l.Tokens.Count == 8)
                {
                    if (kind == "frame") Do($"{label}: {N(v)} in {pattern}", e => e.AddFrameDistributedLoad(U(), pattern, v));
                    else Do($"{label}: {N(v)} in {pattern}", e => e.AddAreaGravityLoad(U(), pattern, -v)); // the writer takes the load down as positive and keeps it with its sign, as the file has it
                }
                else if (type == "TEMP" && now.Target == "safe" && SafeTemperature(l) is { } safeTemp)
                    Do(safeTemp.Top == safeTemp.Bottom ? $"{label}: temperature {N(safeTemp.Top)} in {pattern}" : $"{label}: temperature {N(safeTemp.Top)} at the top, {N(safeTemp.Bottom)} at the bottom in {pattern}",
                        e => { if (kind == "area") e.AddSafeAreaTemperature(U(), pattern, safeTemp.Top, safeTemp.Bottom); else e.AddSafeFrameTemperature(U(), pattern, safeTemp.Top, safeTemp.Bottom); });
                else if (type == "TEMP" && Number(l.Tokens, "T") is { } t && l.Tokens.Count == 6)
                {
                    if (kind == "frame") Do($"{label}: temperature {N(t)} in {pattern}", e => e.AddFrameTemperatureLoad(U(), pattern, t));
                    else Do($"{label}: temperature {N(t)} in {pattern}", e => e.AddAreaTemperatureLoad(U(), pattern, t));
                }
                else if (kind == "frame" && type is "UNIFF" or "UNIFM" or "TRAPF" or "TRAPM" && DirectionCode(dir) is { } code)
                {
                    // Any other distributed force or moment in a local direction or gravity, over all or part of the frame.
                    var (moment, uniform) = (type[^1] == 'M', type.StartsWith("UNIF", StringComparison.Ordinal));
                    var (vk, sk, ek) = moment ? ("MVAL", "MSTART", "MEND") : ("FVAL", "FSTART", "FEND");
                    var (s0, s1) = uniform ? (Number(l.Tokens, vk), Number(l.Tokens, vk)) : (Number(l.Tokens, sk), Number(l.Tokens, ek));
                    var (r0, r1) = uniform ? (0.0, 1.0) : (Number(l.Tokens, "RDSTART") ?? double.NaN, Number(l.Tokens, "RDEND") ?? double.NaN);
                    if (s0 is not { } a0 || s1 is not { } a1 || double.IsNaN(r0) || double.IsNaN(r1)) No($"{label}: load {string.Join(" ", l.Tokens)}");
                    else Do($"{label}: {type} {dir} in {pattern}", e => e.AddFrameDistributedLoad(U(), pattern, moment, code, r0, r1, a0, a1, uniform));
                }
                else if (kind == "frame" && type is "POINTF" or "POINTM" && DirectionCode(dir) is { } pd && Number(l.Tokens, type == "POINTM" ? "MVAL" : "FVAL") is { } f && Number(l.Tokens, "RDIST") is { } rd && l.Tokens.Count == 10)
                {
                    var pm = type == "POINTM";
                    Do($"{label}: point {(pm ? "moment" : "load")} {N(f)} at {N(rd)} in {pattern}", e => e.AddFramePointLoad(U(), pattern, rd, f, pm, pd));
                }
                else No($"{label}: load {string.Join(" ", l.Tokens)}");
            }
            foreach (var (key, n) in a)
            {
                if (b.GetValueOrDefault(key) >= n || gone.Any(g => key.StartsWith(g, StringComparison.Ordinal)) || goneLoadPatterns.Any(g => key.Contains(g, StringComparison.Ordinal))) continue;
                // A slab's load set taken off (None) or replaced: a replacement is written above; one taken off sets none.
                var parts = key.Split('|');
                if (kind == "area" && parts.Length == 3 && E2kText.Tokenize(parts[2]) is { Count: 3 } kt && E2kText.Unquote(kt[1]) == "UNIFLOADSET" && names.Areas.TryGetValue((parts[0], parts[1]), out var setArea))
                {
                    if (!nowLoads.Any(x => x.Object == parts[0] && x.Story == parts[1] && LoadSets.SetOf(x) is not null))
                        Do($"area {parts[0]} at {parts[1]}: no load set", e => e.SetAreaLoadSet(setArea, ""));
                    continue;
                }
                No($"deleting or changing a {kind} load ({key})");
            }
        }
        // A load's direction as the file numbers it: local 1 to 3, global X and Y, gravity, then the projected three (AS1a).
        static long? DirectionCode(string? dir) => dir switch { "1" => 1, "2" => 2, "3" => 3, "X" => 4, "Y" => 5, "GRAV" => 6, "XPROJ" => 7, "YPROJ" => 8, "GRAVPROJ" => 9, _ => null };
        static (double[] V, long Dir, long Restriction)? Slope(ObjectLoad l) => DirectionCode(E2kText.Value(l.Tokens, "DIR")) is { } code && new[] { "A", "B", "C", "D" }.Select(k => Number(l.Tokens, k)).ToList() is var v && v.TrueForAll(x => x is not null)
            && (E2kText.Value(l.Tokens, "RESTRICTION") switch { "All" or null => 0, "Zero Negative" => 1, "Zero Positive" or "Restriction2" => 2, _ => -1 }) is var r and >= 0 ? ([.. v.Select(x => x!.Value)], code, r) : null;
        static string Key(ObjectLoad l) => l.Object + "|" + l.Story + "|" + string.Join(" ", l.Tokens);
        // The step that takes one of the file's loads off its object, read back from the tokens the reader gave it; null
        // for a kind the writer does not take off (it stays refused by name below).
        static Action<EdbEdits>? LoadOff(string kind, ObjectLoad l, string holder)
        {
            var (type, dir, pattern) = (E2kText.Value(l.Tokens, "TYPE"), E2kText.Value(l.Tokens, "DIR"), l.Pattern);
            if (type == "TEMP" && Number(l.Tokens, "T") is { } t && (l.Tokens.Count == 6 || SafeTemperature(l) is not null))
                return kind == "frame" ? e => e.RemoveFrameTemperatureLoad(holder, pattern, t, SafeTemperature(l)) : e => e.RemoveAreaTemperatureLoad(holder, pattern, t, SafeTemperature(l));
            if (kind == "area" && type == "WINDPRESS" && Number(l.Tokens, "CP") is { } cp) return e => e.RemoveAreaWindPressure(holder, pattern, cp, E2kText.Value(l.Tokens, "WINDWARD") != "NO");
            if (kind == "area" && type == "NONUNIF" && Slope(l) is { } slope) return e => e.RemoveAreaNonUniformLoad(holder, pattern, slope.V, slope.Dir, slope.Restriction);
            if (DirectionCode(dir) is not { } c) return null;
            if (kind == "area") return type == "UNIFF" && Number(l.Tokens, "FVAL") is { } fv && l.Tokens.Count == 8 ? e => e.RemoveAreaUniformLoad(holder, pattern, c, fv) : null;
            if (type is "UNIFF" or "UNIFM" or "TRAPF" or "TRAPM")
            {
                var (moment, uniform) = (type[^1] == 'M', type.StartsWith("UNIF", StringComparison.Ordinal));
                var (vk, sk, ek) = moment ? ("MVAL", "MSTART", "MEND") : ("FVAL", "FSTART", "FEND");
                var (s0, s1) = uniform ? (Number(l.Tokens, vk), Number(l.Tokens, vk)) : (Number(l.Tokens, sk), Number(l.Tokens, ek));
                var (r0, r1) = uniform ? (0.0, 1.0) : (Number(l.Tokens, "RDSTART") ?? double.NaN, Number(l.Tokens, "RDEND") ?? double.NaN);
                if (s0 is not { } a0 || s1 is not { } a1 || double.IsNaN(r0) || double.IsNaN(r1)) return null;
                return e => e.RemoveFrameDistributedLoad(holder, pattern, moment, c, r0, r1, a0, a1, uniform);
            }
            if (type is "POINTF" or "POINTM" && Number(l.Tokens, type == "POINTM" ? "MVAL" : "FVAL") is { } f && Number(l.Tokens, "RDIST") is { } rd)
                return e => e.RemoveFramePointLoad(holder, pattern, rd, f, type == "POINTM", c);
            return null;
        }

        // Joint forces, one new load where the joint had none in that pattern.
        var removedJointLoads = new HashSet<string>(StringComparer.Ordinal);
        // A joint the file never had a point for (one no object is at, joints 214 and 216 of AS1a) is not one the Engine deleted.
        // A load can be on ETABS's own point at a diaphragm's centre, which the model has no point for; one of the model's own name goes first.
        string? Loaded(string point, string story) => Joint(point, story) ?? (now.Point(point) is null && was.Point(point) is null ? names.Centres.GetValueOrDefault((point, story)) : null);
        bool JointGone(string point) => now.Point(point) is null && was.Point(point) is not null;
        {
            var a = was.PointLoads.Select(Key).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
            // A joint force taken off or changed: its record out of the joint's list first (EdbEdits.LoadRemoves).
            {
                var left = new Dictionary<string, int>(a);
                foreach (var l in now.PointLoads) if (left.GetValueOrDefault(Key(l)) > 0) left[Key(l)]--;
                foreach (var l in was.PointLoads.GroupBy(Key).Select(g => g.First()).ToList())
                {
                    var key = Key(l);
                    if (left.GetValueOrDefault(key) <= 0 || autos.ContainsKey(l.Pattern) || goneLoadPatterns.Any(g => key.Contains(g, StringComparison.Ordinal))) continue;
                    if (E2kText.Value(l.Tokens, "TYPE") == "TEMP" && Number(l.Tokens, "T") is { } degrees && Loaded(l.Object, l.Story) is { } warm && now.Stories.Any(st => st.Name == l.Story) && !JointGone(l.Object))
                    {
                        for (var i = 0; i < left[key]; i++) Do($"joint {l.Object} at {l.Story}: temperature off in {l.Pattern}", e => e.RemoveJointTemperature(warm, l.Pattern, degrees));
                        a[key] -= left[key];
                        removedJointLoads.Add(key);
                        continue;
                    }
                    var shift = E2kText.Value(l.Tokens, "TYPE") == "GROUNDDISP";
                    if (!shift && E2kText.Value(l.Tokens, "TYPE") != "FORCE" || Loaded(l.Object, l.Story) is not { } holder || now.Stories.All(st => st.Name != l.Story) || JointGone(l.Object)) continue;
                    var (fv, pattern) = ((shift ? new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" } : ["FX", "FY", "FZ", "MX", "MY", "MZ"]).Select(k => Number(l.Tokens, k) ?? 0).ToArray(), l.Pattern);
                    for (var i = 0; i < left[key]; i++)
                        if (shift) Do($"joint {l.Object} at {l.Story}: ground displacement off in {pattern}", e => e.RemoveJointGroundDisplacement(holder, pattern, fv));
                        else Do($"joint {l.Object} at {l.Story}: force off in {pattern}", e => e.RemoveJointForce(holder, pattern, fv));
                    a[key] -= left[key];
                    removedJointLoads.Add(key);
                }
            }
            foreach (var l in now.PointLoads)
            {
                if (autos.ContainsKey(l.Pattern)) continue;
                var key = Key(l);
                if (a.GetValueOrDefault(key) > 0) { a[key]--; continue; }
                var label = $"joint {l.Object} at {l.Story}";
                var unique = Loaded(l.Object, l.Story);
                if ((unique is not null || now.Point(l.Object) is not null) && E2kText.Value(l.Tokens, "TYPE") == "TEMP" && Number(l.Tokens, "T") is { } given)
                {
                    Do($"{label}: temperature {N(given)} in {l.Pattern}", e => e.AddJointTemperature(unique ?? DrawnJoint(e, now, l.Object, l.Story, "temperature"), l.Pattern, given));
                    continue;
                }
                // On a joint this save draws, by where it is (the every single change's start on the run copy, 2026-12-23).
                if ((unique is not null || now.Point(l.Object) is not null) && E2kText.Value(l.Tokens, "TYPE") == "GROUNDDISP")
                {
                    var u = new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Select(k => Number(l.Tokens, k) ?? 0).ToArray();
                    var shifted = l.Pattern;
                    Do($"{label}: ground displacement in {shifted}", e => e.AddJointGroundDisplacement(unique ?? DrawnJoint(e, now, l.Object, l.Story, "ground displacement"), shifted, u[0], u[1], u[2], u[3], u[4], u[5]));
                    continue;
                }
                // A force on a joint this save adds (a point drawn on its own with its support, then loaded): the joint is
                // found once the steps before have made it. Proven on SAFE 20.1's own file (Ehab 2026-12-06, its
                // saves 01-08 written as one); in ETABS's it is the force of any joint, put on the one the save has drawn (2026-12-23).
                if (unique is null && E2kText.Value(l.Tokens, "TYPE") == "FORCE" && now.Point(l.Object) is not null)
                {
                    var (fv, fpattern, fpoint, fstory) = (new[] { "FX", "FY", "FZ", "MX", "MY", "MZ" }.Select(k => Number(l.Tokens, k) ?? 0).ToArray(), l.Pattern, l.Object, l.Story);
                    Do($"{label}: force in {fpattern}", e =>
                    {
                        e.AddJointForce(Joint(fpoint, fstory) ?? DrawnJoint(e, now, fpoint, fstory, "force"), fpattern, fv[0], fv[1], fv[2], fv[3], fv[4], fv[5]);
                    });
                    continue;
                }
                if (unique is null || E2kText.Value(l.Tokens, "TYPE") != "FORCE") { No($"{label}: load {string.Join(" ", l.Tokens)}"); continue; }
                var v = new[] { "FX", "FY", "FZ", "MX", "MY", "MZ" }.Select(k => Number(l.Tokens, k) ?? 0).ToArray();
                var pattern = l.Pattern;
                Do($"{label}: force in {pattern}", e => e.AddJointForce(unique, pattern, v[0], v[1], v[2], v[3], v[4], v[5]));
            }
            // A joint load on a story deleted goes with the story's joints (S04). One on a joint that goes, with the joint (SAFE 23.1, 2027-01-02).
            var goneStories = was.Stories.Where(w => now.Stories.All(st => st.Name != w.Name)).Select(w => w.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var (key, n) in a) if (n > 0 && !removedJointLoads.Contains(key) && !JointGone(key.Split('|')[0]) && !goneStories.Contains(key.Split('|')[1]) && !goneLoadPatterns.Any(g => key.Contains(g, StringComparison.Ordinal))) No($"deleting or changing a joint load ({key})");
        }

        // New rebar sizes (Define > Reinforcing Bar Sizes): a name, an area and a diameter.
        var wasBars = Lines(was).Keys.Where(l => l.StartsWith("REBARDEFINITION ", StringComparison.Ordinal)).ToHashSet();
        // SAFE keeps a bar's area in single precision (0.200000002980232 in2 for #4), whose last digits a change of units
        // does not give back: the same size to a millionth is the same size (a new SAFE model in kN, m, 2026-12-23).
        // One that stands in the place of another has its new name: nothing that names it by its place moves (the form test, 2027-01-02).
        var (oldBars, newBars) = (DefineTables.RebarSizes(was).ConvertAll(b => b.Name), DefineTables.RebarSizes(now).ConvertAll(b => b.Name));
        var renamedBars = oldBars.Count != newBars.Count ? [] : Enumerable.Range(0, oldBars.Count).Where(i => !newBars.Contains(oldBars[i]) && !oldBars.Contains(newBars[i])).ToDictionary(i => newBars[i], i => oldBars[i]);
        foreach (var (to, from) in renamedBars) Do($"rebar size {from}: named {to}", e => e.RenameRebarSize(from, to));
        foreach (var line in Lines(now).Keys.Where(l => l.StartsWith("REBARDEFINITION ", StringComparison.Ordinal) && !wasBars.Contains(l) && !wasBars.Any(w => SameBar(l, w))))
        {
            var t = E2kText.Tokenize(line);
            var barName = t.Count > 1 ? t[1].Trim('"') : "";
            if (Number(t, "AREA") is not { } area || Number(t, "DIA") is not { } dia) { No($"rebar size {barName}"); continue; }
            if (renamedBars.TryGetValue(barName, out var before) && wasBars.FirstOrDefault(w => E2kText.Tokenize(w) is { Count: > 1 } wt && wt[1].Trim('"') == before) is { } had
                && SameBar(line, had.Replace(E2kText.Quote(before), E2kText.Quote(barName)))) continue; // the name alone
            if (renamedBars.ContainsKey(barName) || wasBars.Any(w => E2kText.Tokenize(w) is { Count: > 1 } wt && wt[1] == t[1])) { Do($"rebar size {barName}: area {N(area)}, diameter {N(dia)}{NotProvenMark}", e => e.SetRebarSize(barName, area, dia)); continue; }
            Do($"add rebar size {barName}", e => e.AddRebarSize(barName, area, dia));
        }
        var nowBars = NamesOf(Lines(now).Keys, "REBARDEFINITION");
        foreach (var line in wasBars.Where(l => !Lines(now).ContainsKey(l) && !Lines(now).Keys.Any(n => n.StartsWith("REBARDEFINITION ", StringComparison.Ordinal) && SameBar(n, l))))
            if (E2kText.Tokenize(line) is { Count: > 1 } bt && !nowBars.Contains(E2kText.Unquote(bt[1])) && E2kText.Unquote(bt[1]) is var gone)
            {
                if (renamedBars.ContainsValue(gone)) continue;
                LastDelete(now, "rebar size", gone, ["REBARDEFINITION"], e => e.DeleteRebarSize(gone), Do, No);
            }
            else if (E2kText.Tokenize(line).Count < 2) No($"deleting or changing rebar size ({line})"); // a changed one is written above

        // P-Delta (Define > P-Delta Options): none, non-iterative from the mass, or iterative from patterns with a tolerance.
        var (pdWas, pdNow) = (AnalysisDefs.PDelta(was), AnalysisDefs.PDelta(now));
        if (pdWas.Method != pdNow.Method || pdNow.Method == "iterative" && (pdWas.Tolerance != pdNow.Tolerance || !pdWas.Loads.SequenceEqual(pdNow.Loads)))
        {
            var method = pdNow.Method switch { "iterative" => 2, "non-iterative" => 1, _ => 0 };
            var (pdLoads, tol) = (pdNow.Loads, pdNow.Tolerance);
            Do($"P-Delta {pdNow.Method}", e => e.SetPDelta(method, pdLoads, tol));
        }

        // The mass sources (Define > Mass Source): each one's switches, load patterns and moved centroid, which is the
        // default, new ones and deleted ones, as ETABS 23.2 saved tonight's E1-E5 (2026-12-14; EdbEdits.MassSources). One
        // renamed (the only one, same place) keeps its record (0.4.113 run bug 9, Ehab 2026-12-07).
        {
            var (msWas, msNow) = (MassSource.All(was), MassSource.All(now));
            if (msWas.Count == 0) msWas = [MassSource.Of(was)];
            if (msNow.Count == 0) msNow = [MassSource.Of(now)];
            static bool SameSource(MassSource a, MassSource b) => a.Name == b.Name && a.Elements == b.Elements && a.AddedMass == b.AddedMass && a.Loads.SequenceEqual(b.Loads)
                && a.Lateral == b.Lateral && a.Vertical == b.Vertical && a.Lump == b.Lump && a.Move == b.Move && (!a.Move || a.MoveX == b.MoveX && a.MoveY == b.MoveY) && a.IsDefault == b.IsDefault;
            if (msWas.Count == 1 && msNow.Count == 1 && msWas[0].Name != msNow[0].Name)
            {
                var (ms, from) = (msNow[0], msWas[0].Name);
                Do($"mass source {ms.Name} (was {from})", e => e.SetMassSource(ms.Elements, ms.AddedMass, ms.Loads, ms.Lateral, ms.Vertical, ms.Lump, ms.Name));
                msWas = [msWas[0] with { Name = ms.Name }];
            }
            foreach (var gone in msWas.Where(w => !msNow.Exists(n => n.Name == w.Name)).ToList())
                Do($"mass source {gone.Name} deleted", e => e.RemoveMassSource(gone.Name));
            foreach (var ms in msNow)
            {
                var before = msWas.Find(w => w.Name == ms.Name);
                if (before is not null && SameSource(before, ms)) continue;
                if (before is null) Do($"add mass source {ms.Name}", e => e.AddMassSource(ms.Name));
                Do($"mass source {ms.Name}: elements {ms.Elements}, added mass {ms.AddedMass}, {ms.Loads.Count} pattern(s){(ms.Move ? $", centroid moved {N(ms.MoveX)} {N(ms.MoveY)}" : "")}{(ms.IsDefault ? ", default" : "")}",
                    e => e.SetMassSourceNamed(ms.Name, ms.Elements, ms.AddedMass, ms.Loads, ms.Lateral, ms.Vertical, ms.Lump, ms.Move, ms.MoveX, ms.MoveY, ms.IsDefault));
            }
        }

        // New tendon sections (Define > Section Properties > Tendon Sections): a copy of a tendon section the file has, with
        // the Engine's material and strand area (156 of series 3: TEN1).
        var (wasText, nowText) = (Lines(was), Lines(now));
        var wasTendons = wasText.Keys.Where(l => l.StartsWith("TENDONSECTION ", StringComparison.Ordinal)).ToHashSet();
        var tendonLike = wasTendons.Select(l => E2kText.Tokenize(l)).Where(t => t.Count > 1).Select(t => t[1].Trim('"')).FirstOrDefault();
        foreach (var line in nowText.Keys.Where(l => l.StartsWith("TENDONSECTION ", StringComparison.Ordinal) && !wasTendons.Contains(l)))
        {
            var t = E2kText.Tokenize(line);
            var tendon = t.Count > 1 ? t[1].Trim('"') : "";
            var changedTendon = wasTendons.Any(w => E2kText.Tokenize(w) is { Count: > 1 } wt && wt[1] == t[1]);
            if (tendonLike is null || Number(t, "STRANDAREA") is not { } strand
                || E2kText.Value(t, "MATERIAL") is not { } material || !(t.Count == 6 || t.Count == 8 && t[6] == "NOTES"))
            { No($"tendon section {tendon}"); continue; }
            var mat = material.Trim('"');
            if (changedTendon) { Do($"tendon section {tendon}: strand area {N(strand)}, material {mat}{NotProvenMark}", e => e.SetTendonProperty(tendon, strand, mat, t.Count == 8 ? t[7].Trim('"') : null)); continue; }
            Do($"add tendon section {tendon}", e => e.AddTendonProperty(tendon, tendonLike, strand, mat, t.Count == 8 ? t[7].Trim('"') : null));
        }
        var nowTendons = NamesOf(nowText.Keys, "TENDONSECTION");
        foreach (var line in wasTendons.Where(l => !nowText.ContainsKey(l)))
            if (E2kText.Tokenize(line) is { Count: > 1 } tt && !nowTendons.Contains(E2kText.Unquote(tt[1])) && E2kText.Unquote(tt[1]) is var gone)
                LastDelete(now, "tendon section", gone, ["TENDONSECTION"], e => e.DeleteTendonSection(gone), Do, No);
            else if (E2kText.Tokenize(line).Count < 2) No($"deleting or changing tendon section ({line})"); // a changed one is written above

        // New linear links (Define > Section Properties > Link/Support Properties), uncoupled directions with stiffness and
        // damping, as ETABS 23.2 saved H01 of batch H; any other new, changed or deleted link is named.
        {
            Dictionary<string, List<string>> ByLink(Dictionary<string, int> text)
            {
                var d = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (var (l, n) in text)
                    if (l.StartsWith("LINKPROP ", StringComparison.Ordinal) && E2kText.Tokenize(l) is { Count: > 1 } t)
                        for (var i = 0; i < n; i++) (d.TryGetValue(t[1], out var x) ? x : d[t[1]] = []).Add(l);
                foreach (var x in d.Values) x.Sort(StringComparer.Ordinal);
                return d;
            }
            var (wasLinks, nowLinks) = (ByLink(wasText), ByLink(nowText));
            var rowLinks = RowLinks(was, now);
            var acceptLinks = AcceptLinks(was, now);
            var linearLike = PropertyDefs.Links(was).FirstOrDefault(x => x.Type == "LINEAR")?.Name;
            // How a link of a model is added, by its lines or its form's rows: what is said of it, the step (under a name of the
            // caller's), and whether the rows say every value. A null step says why not in its place.
            (string What, Action<EdbEdits, string>? Add, bool FromRows) LinkStep(StructuralModel m, string link, List<string> lines, bool rows)
            {
                var def = PropertyDefs.Links(m).Find(x => x.Name == link);
                var dofs = def?.Dofs.Select(kv => (Dof: Array.IndexOf(LinkDofNames, kv.Key), kv.Value.Stiff, kv.Value.Damp)).ToList();
                // A link of any type the Engine holds with its effective values only (no nonlinear words) is ETABS's record of
                // that type with its nonlinear flags off (H02, H03, H06).
                var type = Array.IndexOf(PropertyDefs.LinkTypes, def?.Type) + 1;
                var kind = def?.Type.ToLowerInvariant();
                // A linear link the Engine holds as its Linear row (coupled terms, fixed directions, shear distance,
                // force acceptance criteria) is written from it, as ETABS saved CPM-LLIN (batch I, I01).
                // A SAFE file with no linear link of its own takes the program's Link1 (Model-A 062530, SAFE 22.7, 2026-12-23).
                if (rows && def?.Type == "LINEAR" && (linearLike is not null || now.Target == "safe") && LinearLinkFromRows(m, link, out _) is { } linear)
                    return ($"linear link {link} from its rows", (e, n) => e.AddLinearLinkFromRows(n, linearLike, linear), true);
                // A nonlinear link the Engine holds as its form's rows is written from them (batch I, I01).
                if (rows && def is not null && linearLike is not null && lines.All(l => LinkWords.IsMatch(l)) && LinkFromRows(m, link, out _) is { } spec)
                    return ($"{kind} link {link}", (e, n) => e.AddNonlinearLink(n, linearLike, spec.Type, spec.Common, spec.Dirs), true);
                // A link SAP2000's forms made (kept while the model was made for SAP2000, set_model_program) is the same
                // link in ETABS's own form, field for field (SapLinkRows): written from those rows, read back as them.
                if (def is not null && linearLike is not null && lines.All(l => LinkWords.IsMatch(l)) && SapLinkRows(m, link, out var sapWhy) is { } sapRows)
                {
                    if (sapWhy is null && SapLinkFromRows(m, link, out sapWhy) is { } sap)
                        return sap.Linear is { } lin ? ($"linear link {link} from SAP2000's form", (e, n) => e.AddLinearLinkFromRows(n, linearLike, lin), true)
                            : ($"{sapRows.Table[EtabsLinkTables.Prefix.Length..].ToLowerInvariant()} link {link} from SAP2000's form", (e, n) => e.AddNonlinearLink(n, linearLike, sap.Nonlinear!.Value.Type, sap.Nonlinear.Value.Common, sap.Nonlinear.Value.Dirs), true);
                    return ($"link property {link} ({def.Type}: {sapWhy})", null, false);
                }
                if (def is null || type == 0 || linearLike is null || dofs!.Any(d => d.Dof < 0) || lines.Any(l => !LinkWords.IsMatch(l) && !FixedWords(l)))
                    return ($"link property {link} ({def?.Type ?? "?"})", null, false);
                return ($"{kind} link {link}", (e, n) => e.AddLinearLink(n, linearLike!, dofs!, type), false);
            }
            bool Friction(string link) => PropertyDefs.Links(now).Find(x => x.Name == link)?.Type == "FRICTION ISOLATOR";
            static bool FixedWords(string line) => E2kText.Tokenize(line) is { Count: 6 } t && t[2] == "DOF" && t[4] == "FIXED";
            foreach (var (key, lines) in nowLinks)
            {
                var link = key.Trim('"');
                var rows = rowLinks.Contains(link);
                if (wasLinks.TryGetValue(key, out var old))
                {
                    // Its force acceptance criteria, given after the link was saved (EdbSave.LinkAccept.cs).
                    if (old.SequenceEqual(lines) && acceptLinks.TryGetValue(link, out var accept)) { Do($"force acceptance criteria of link {link}", e => e.SetLinearLinkAcceptance(link, accept)); continue; }
                    if (old.SequenceEqual(lines) && !rows) continue;
                    var made = LinkStep(now, link, lines, rows);
                    if (made.Add is null) { No("changing " + made.What); continue; }
                    // One value of a link the file has: what its lines do not say stays as the file has it (EdbEdits.LinkChanges.cs).
                    var sameType = PropertyDefs.Links(was).Find(x => x.Name == link)?.Type == PropertyDefs.Links(now).Find(x => x.Name == link)?.Type;
                    var before = !made.FromRows && sameType ? LinkStep(was, link, old, false) : default;
                    if (!made.FromRows && sameType && before.Add is null) { No("changing " + before.What); continue; }
                    var held = lines.Where(FixedWords).Select(l => Array.IndexOf(LinkDofNames, E2kText.Unquote(E2kText.Tokenize(l)[3]))).ToHashSet();
                    if (held.Count > 0 && lines.Where(FixedWords).Except(old).Any()) { No($"changing link property {link} (a direction made fixed by its line)"); continue; }
                    if (!made.FromRows && !sameType && Friction(link)) { var add = made.Add; made.Add = (e, n) => { add(e, n); e.SetFrictionAxial(n); }; }
                    Do($"link property {link}: {made.What[..made.What.IndexOf(" link", StringComparison.Ordinal)]}, changed", e => e.ChangeLinkProperty(link, before.Add, made.Add, made.FromRows, held));
                    continue;
                }
                var step = LinkStep(now, link, lines, rows);
                if (step.Add is null || lines.Any(FixedWords) && !step.FromRows) No(step.Add is null ? step.What : $"link property {link} (a fixed direction)");
                else Do("add " + step.What, e => { step.Add(e, link); if (!step.FromRows && Friction(link)) e.SetFrictionAxial(link); });
            }
            foreach (var key in wasLinks.Keys.Where(k => !nowLinks.ContainsKey(k)))
            {
                var gone = key.Trim('"');
                LastDelete(now, "link property", gone, ["LINKPROP"], e => e.DeleteLinkProperty(gone), Do, No);
            }
        }

        // Panel zone properties, by name (forms-054, 2027-01-02).
        {
            var (wasZones, nowZones) = (PanelZoneDefs.Of(was), PanelZoneDefs.Of(now));
            static string Words(Dictionary<string, string> d) => string.Join(" ", d.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + " " + kv.Value));
            foreach (var (name, words) in nowZones)
            {
                var old = wasZones.Find(z => z.Name == name).Words;
                if (old is not null && Words(old) == Words(words)) continue;
                if (PanelZoneDefs.Row(name, words) is { } row) Do($"{(old is null ? "add" : "change")} panel zone property {name}", e => e.SetPanelZone(name, row, PanelZoneDefs.NonlinearRows(name, words)));
                else No($"panel zone property {name}");
            }
            foreach (var (name, _) in wasZones.Where(z => !nowZones.Exists(n => n.Name == z.Name))) Do($"delete panel zone property {name}", e => e.DeletePanelZone(name));
        }

        // Walking vibrations, table sets and the auto construction case, by name, as ETABS 23.2 saved H17-H19 (batch H).
        {
            List<List<string>> Ordered(StructuralModel m, params string[] keys) =>
                E2kWriter.Write(m).Split('\n').Select(l => E2kText.Tokenize(l.Trim())).Where(t => t.Count > 1 && keys.Contains(t[0])).ToList();
            static Dictionary<string, string> Pairs(List<string> t, int from)
            {
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (var i = from; i + 1 < t.Count; i += 2) d[t[i]] = t[i + 1].Trim('"');
                if ((t.Count - from) % 2 == 1) d["?"] = t[^1];
                return d;
            }
            static string Joined(List<string> t) => string.Join(" ", t);
            Dictionary<string, List<List<string>>> ByName(List<List<string>> lines) => lines.GroupBy(t => t[1].Trim('"')).ToDictionary(g => g.Key, g => g.ToList());

            var (wasWalk, nowWalk) = (ByName(Ordered(was, "WALKINGVIBRATION", "WALKINGVIBRATIONPOINT")), ByName(Ordered(now, "WALKINGVIBRATION", "WALKINGVIBRATIONPOINT")));
            foreach (var (name, lines) in nowWalk)
            {
                if (wasWalk.TryGetValue(name, out var old)) { if (old.Select(Joined).SequenceEqual(lines.Select(Joined))) continue; }
                var main = lines.Where(t => t[0] == "WALKINGVIBRATION").ToList();
                var points = lines.Where(t => t[0] == "WALKINGVIBRATIONPOINT" && t.Count == 4).Select(t => (X: E2kText.TryNumber(t[2], out var x) ? x : double.NaN, Y: E2kText.TryNumber(t[3], out var y) ? y : double.NaN)).ToList();
                var w = main.Count == 1 ? Pairs(main[0], 2) : null;
                double Num(string k) => w is not null && w.TryGetValue(k, out var v) && E2kText.TryNumber(v, out var x) ? x : double.NaN;
                string[] known = ["STORY", "USERMODALCASE", "RITZMODESPERSTEP", "MODALDAMPING", "PERSONWEIGHT", "PEAKLOADFACTOR", "WALKINGFREQUENCY", "FORWARDSPEED", "DURATIONOFIMPACT", "PEAKACCELTHRESHHOLDOPTION", "PEAKACCELTHRESHHOLD"];
                if (w is null || w.Keys.Any(k => !known.Contains(k)) || !w.ContainsKey("STORY") || w.ContainsKey("RITZMODESPERSTEP") && !(Num("RITZMODESPERSTEP") is >= 1 and <= 1000 and var modes && modes == Math.Floor(modes))
                    || points.Count != lines.Count - 1 || points.Any(p => double.IsNaN(p.X + p.Y)) || new[] { "MODALDAMPING", "PERSONWEIGHT", "PEAKLOADFACTOR", "WALKINGFREQUENCY", "FORWARDSPEED", "DURATIONOFIMPACT" }.Any(k => double.IsNaN(Num(k))))
                { No($"walking vibration {name}"); continue; }
                var option = w.GetValueOrDefault("PEAKACCELTHRESHHOLDOPTION") ?? "Office";
                var (story, modal, threshold) = (w["STORY"], w.GetValueOrDefault("USERMODALCASE"), option == "User" ? Num("PEAKACCELTHRESHHOLD") : 0);
                var ritz = w.ContainsKey("RITZMODESPERSTEP") ? (int)Num("RITZMODESPERSTEP") : 2;
                var (damping, weight, factor, frequency, speed, duration) = (Num("MODALDAMPING"), Num("PERSONWEIGHT"), Num("PEAKLOADFACTOR"), Num("WALKINGFREQUENCY"), Num("FORWARDSPEED"), Num("DURATIONOFIMPACT"));
                void Add(EdbEdits e) => e.AddWalkingVibration(name, story, modal, damping, weight, factor, frequency, speed, duration, option, threshold, points, ritz);
                Do($"{(old is null ? "add" : "change")} walking vibration {name}", old is null ? Add : e => e.ChangeNamed(EdbEdits.NamedKind.WalkingVibration, name, Add));
            }
            foreach (var name in wasWalk.Keys.Where(k => !nowWalk.ContainsKey(k))) Do($"delete walking vibration {name}", e => e.DeleteNamed(EdbEdits.NamedKind.WalkingVibration, name));

            var (wasSets, nowSets) = (ByName(Ordered(was, "DBTABLESET", "DBTABLESETTABLEKEY", "DBTABLESETLOADPATTERN", "DBTABLESETLOADCASE", "DBTABLESETCOMBO")),
                ByName(Ordered(now, "DBTABLESET", "DBTABLESETTABLEKEY", "DBTABLESETLOADPATTERN", "DBTABLESETLOADCASE", "DBTABLESETCOMBO")));
            // What this save deletes goes out of the sets with it (EdbEdits.LeaveTableSets).
            bool Deleted(List<string> t) => t.Count == 3 && t[2].Trim('"') is var shown && t[0] switch
            {
                "DBTABLESETCOMBO" => was.Combos.Exists(c => c.Name == shown) && !now.Combos.Exists(c => c.Name == shown),
                "DBTABLESETLOADCASE" => was.LoadCases.Exists(c => c.Name == shown) && !now.LoadCases.Exists(c => c.Name == shown),
                "DBTABLESETLOADPATTERN" => was.LoadPatterns.Exists(p => p.Name == shown) && !now.LoadPatterns.Exists(p => p.Name == shown),
                _ => false,
            };
            foreach (var (name, lines) in nowSets)
            {
                if (wasSets.TryGetValue(name, out var old)) { if (old.Where(t => !Deleted(t)).Select(Joined).OrderBy(x => x).SequenceEqual(lines.Select(Joined).OrderBy(x => x))) continue; }
                var main = lines.Where(t => t[0] == "DBTABLESET").ToList();
                var o = main.Count == 1 ? Pairs(main[0], 2) : null;
                List<string> Of(string k) => lines.Where(t => t[0] == k && t.Count == 3).Select(t => t[2].Trim('"')).ToList();
                bool Yes(string k) => o?.GetValueOrDefault(k) is "Yes";
                int Int(string k, int or) => o is not null && o.TryGetValue(k, out var v) && int.TryParse(v, out var n) ? n : or;
                double Dbl(string k) => o is not null && o.TryGetValue(k, out var v) && E2kText.TryNumber(v, out var x) ? x : 0;
                if (o is null || o.ContainsKey("?") || lines.Any(t => t[0] != "DBTABLESET" && t.Count != 3))
                { No($"table set {name}"); continue; }
                var options = new EdbEdits.TableSetOptions(Yes("ISUSERBASEREAC"), Dbl("USERBASEREACX"), Dbl("USERBASEREACY"), Dbl("USERBASEREACZ"), Yes("ISALLMODES"), Int("STARTMODE", 1), Int("ENDMODE", 12),
                    Yes("ISALLBUCKLINGMODES"), Int("STARTBUCKLINGMODE", 1), Int("ENDBUCKLINGMODE", 6), o.GetValueOrDefault("MULTISTEP", "Envelopes"), o.GetValueOrDefault("NLSTATIC", "Envelopes"), Yes("UNFORMATTED"), Yes("EXPOSEALL"),
                    o.GetValueOrDefault("MODALHIST", "Envelopes"), o.GetValueOrDefault("DIRECTHIST", "Envelopes"), o.GetValueOrDefault("LOADCOMBO", "Envelopes"));
                var (setTables, setCases, setCombos, setPatterns) = (Of("DBTABLESETTABLEKEY"), Of("DBTABLESETLOADCASE"), Of("DBTABLESETCOMBO"), Of("DBTABLESETLOADPATTERN"));
                void Add(EdbEdits e) => e.AddTableSet(name, setTables, setCases, setCombos, setPatterns, options);
                Do($"{(old is null ? "add" : "change")} table set {name}", old is null ? Add : e => e.ChangeNamed(EdbEdits.NamedKind.TableSet, name, Add));
            }
            foreach (var name in wasSets.Keys.Where(k => !nowSets.ContainsKey(k))) Do($"delete table set {name}", e => e.DeleteNamed(EdbEdits.NamedKind.TableSet, name));

            var (wasSeq, nowSeq) = (Ordered(was, "AUTOCONSTRUCTIONCASE"), Ordered(now, "AUTOCONSTRUCTIONCASE"));
            if (!wasSeq.Select(Joined).SequenceEqual(nowSeq.Select(Joined)))
            {
                var head = nowSeq.Where(t => t[1] == "NAME").ToList();
                var a = head.Count == 1 ? Pairs(head[0], 1) : null;
                var loads = nowSeq.Where(t => t[1] == "LOADPAT" && t.Count == 4).Select(t => (Pattern: t[2].Trim('"'), Factor: E2kText.TryNumber(t[3], out var x) ? x : double.NaN)).ToList();
                if (a is null || a.Keys.Any(k => k is not ("NAME" or "NLGEOMTYPE" or "NUMBERSTORIES" or "EXCLUDEDGROUP" or "USEINDESIGNCOMBOS")) || a.GetValueOrDefault("NLGEOMTYPE", "None") is not ("None" or "PDelta")
                    || a.GetValueOrDefault("EXCLUDEDGROUP", "None") is not ("None" or "All") || !int.TryParse(a.GetValueOrDefault("NUMBERSTORIES"), out var count)
                    || loads.Count != nowSeq.Count - 1 || loads.Any(l => double.IsNaN(l.Factor)))
                    No(nowSeq.Count == 0 ? "removing the auto construction case" : "the auto construction case");
                else
                {
                    var (autoName, pDelta, all, design) = (a["NAME"], a.GetValueOrDefault("NLGEOMTYPE") == "PDelta", a.GetValueOrDefault("EXCLUDEDGROUP") == "All", a.GetValueOrDefault("USEINDESIGNCOMBOS") == "Yes");
                    Do($"auto construction case {autoName}", e => e.SetAutoConstruction(autoName, pDelta, count, all, design, loads));
                }
            }
        }

        // The steel design code; its items, like every other design's, are written word by word (PreferencePlan).
        if (ProgramForms.E2kPreferences(now, "steel").GetValueOrDefault("CODE") is { Length: > 0 } steelCode && steelCode != ProgramForms.E2kPreferences(was, "steel").GetValueOrDefault("CODE"))
            Do($"steel design code {steelCode}", e => e.SetSteelCode(steelCode));
        // Definitions the text file keeps as lines of their own (every-button test 2026-12-05): new pier and spandrel
        // labels, diaphragms, area and point springs, groups of joints and frames, design strips and frame hinges, each
        // written as ETABS saved the same kind (series 2 and 3, edits4, strips) and read back.
        var lineDiffs = Differences(was, now);
        var lineKeys = Lines(was);
        var engineOnly = lineDiffs.Where(d => d.StartsWith("only in the Engine: ", StringComparison.Ordinal)).Select(d => (Text: d, Words: E2kText.Tokenize(d["only in the Engine: ".Length..]))).ToList();
        var takenLines = new HashSet<string>(StringComparer.Ordinal);
        // Project Information and the log are written above (SetProjectInformation, SetLog); the read-back checks them.
        {
            var logLines = ProjectInformation.LogLines(was).Concat(ProjectInformation.LogLines(now)).Select(l => Normal(l.Trim())).Where(l => l.Length > 0).ToHashSet(StringComparer.Ordinal);
            foreach (var d in lineDiffs)
                if (d.Split(": ", 2)[1] is var line && (line.StartsWith("PROJECTINFO ", StringComparison.Ordinal) || line.StartsWith("TITLE1 ", StringComparison.Ordinal) || line.StartsWith("TITLE2 ", StringComparison.Ordinal) || logLines.Contains(line))) takenLines.Add(d);
        }
        bool FileHas(string word, string name) => lineKeys.Keys.Any(l => l == word + " " + name || l.StartsWith(word + " " + name + " ", StringComparison.Ordinal));
        static string Uq(string t) => E2kText.Unquote(t);
        // Pier and spandrel labels taken away (EdbSave.Labels.cs).
        LabelDeletePlan(was, now, lineDiffs, takenLines, afterLabels, No);
        // Active degrees of freedom and the merge tolerance (EdbSave.Options2.cs).
        OptionPlan(was, now, lineDiffs, takenLines, Do);
        if (!names.Safe20 && !names.Safe227)
        {
            DesignCodePlan(was, now, lineDiffs, takenLines, Do); // DesignCodes.cs
            PreferencePlan(was, now, lineDiffs, takenLines, Do, No); // DesignPreferences.cs
        }
        RunOptionPlan(was, now, lineDiffs, takenLines, Do, No);
        if (!names.Safe20) DiaphragmTypePlan(was, now, lineDiffs, takenLines, Do);
        if (names.Safe20 || names.Safe227) { Safe20SlabPreferencePlan(was, now, lineDiffs, takenLines, Do, No); Safe20CrackingPlan(was, now, Do, No); }
        if (names.Safe20) Safe20ColourPlan(was, now, Do);
        SpringDeletePlan(now, lineDiffs, takenLines, Delete); // point, line and area springs taken away (EdbSave.SpringDeletes.cs)
        LlrfPlan(was, now, lineDiffs, takenLines, Do, No);
        ConnectionPlan(was, now, Do);
        // A SAFE file has its slabs' design overwrites and no frame's (its beams' are SafeKept's): until 2026-12-30 a slab's were
        // dropped at the save and nobody said so.
        OverwritePlan(was, now, (l, st) => names.Frames.GetValueOrDefault((l, st)) ?? newFrames.GetValueOrDefault((l, st)), (l, st) => names.Areas.GetValueOrDefault((l, st)) ?? newAreas.GetValueOrDefault((l, st)), Do, No, frames: !names.Safe20 && !names.Safe227); // DesignOverwrites.cs
        CurvePlan(was, now, (l, st) => names.Frames.GetValueOrDefault((l, st)) ?? newFrames.GetValueOrDefault((l, st)), Do);
        ReshapePlan(was, now, names, Do);
        CurveWrites(was, now, (l, st) => names.Frames.GetValueOrDefault((l, st)) ?? newFrames.GetValueOrDefault((l, st)), Do, had: true);
        AreaCurvePlan(was, now, (l, st) => names.Areas.GetValueOrDefault((l, st)) ?? newAreas.GetValueOrDefault((l, st)), Do);
        MeshPlan(was, now, (l, st) => names.Areas.GetValueOrDefault((l, st)) ?? newAreas.GetValueOrDefault((l, st)), Do);
        NamedSetPlan(was, now, lineDiffs, takenLines, Do); // EdbSave.NamedSets.cs
        foreach (var (text, w) in engineOnly)
        {
            if (w.Count < 2 || takenLines.Contains(text)) continue;
            var name = Uq(w[1]);
            switch (w[0])
            {
                case "PIERNAME" when w.Count == 2 && !FileHas("PIERNAME", w[1]):
                    Do($"add pier label {name}", e => e.AddPierLabel(name)); takenLines.Add(text); break;
                case "SPANDRELNAME" when w.Count == 2 && !FileHas("SPANDRELNAME", w[1]):
                    Do($"add spandrel label {name}", e => e.AddSpandrelLabel(name)); takenLines.Add(text); break;
                case "DIAPHRAGM" when w.Count == 4 && w[2] == "TYPE" && (w[3] is "RIGID" or "SEMIRIGID") && !FileHas("DIAPHRAGM", w[1]):
                {
                    var semi = w[3] == "SEMIRIGID";
                    Do($"add diaphragm {name}{(semi ? " (semi-rigid)" : "")}", e => e.AddDiaphragm(name, semi)); takenLines.Add(text); break;
                }
                case "AREASPRING" when (w.Count == 10 && Uq(E2kText.Value(w, "STIFFNESSOPTION") ?? "") == "USERDEFINED" || w.Count is 4 or 6 or 8 && E2kText.Value(w, "STIFFNESSOPTION") is null) && !FileHas("AREASPRING", w[1])
                    && (Number(w, "U1") ?? 0) is var u1 && (Number(w, "U2") ?? 0) is var u2 && (Number(w, "U3") ?? 0) is var u3:
                    Do($"add area spring {name}", e => e.AddAreaSpring(name, u1, u2, u3)); takenLines.Add(text); break;
                // A line spring with stiffnesses only (no link, no nonlinear options): SAFE 20.1's own CPM-LS1 (Ehab's
                // one-change save line-spring.FDB, 2026-12-14); EdbEdits.AddLineSpring refuses what that save does not show.
                // The Engine's form says STIFFNESSOPTION "USERDEFINED" too (every-option rerun 2026-12-16): the same spring.
                case "LINESPRING" when LineSpringWords(w) is { Count: >= 4 and <= 10 } ls && ls.Count % 2 == 0 && Enumerable.Range(0, (ls.Count - 2) / 2).All(k => ls[2 + 2 * k] is "U1" or "U2" or "U3" or "R1") && !FileHas("LINESPRING", w[1]):
                {
                    var (lu1, lu2, lu3, lr1) = (Number(w, "U1") ?? 0, Number(w, "U2") ?? 0, Number(w, "U3") ?? 0, Number(w, "R1") ?? 0);
                    Do($"add line spring {name}", e => e.AddLineSpring(name, lu1, lu2, lu3, lr1)); takenLines.Add(text); break;
                }
                // One the file has with other stiffnesses: the same four fields (EdbEdits.LineSprings.cs).
                case "LINESPRING" when FileHas("LINESPRING", w[1]) && LineSpringWords(w) is { Count: >= 4 and <= 10 } ls && ls.Count % 2 == 0 && Enumerable.Range(0, (ls.Count - 2) / 2).All(k => ls[2 + 2 * k] is "U1" or "U2" or "U3" or "R1"):
                {
                    var stiffness = new[] { "U1", "U2", "U3", "R1" }.Select(k => Number(w, k) ?? 0).ToList();
                    Do($"line spring {name}: stiffness", e => e.SetLineSpringStiffness(name, stiffness)); takenLines.Add(text);
                    takenLines.UnionWith(lineDiffs.Where(d => d.StartsWith("only in the file: LINESPRING " + w[1] + " ", StringComparison.Ordinal)));
                    break;
                }
                // An area or point spring the file has, given other stiffnesses (EdbEdits.SpringChanges.cs, 2026-12-23).
                case "AREASPRING" when FileHas("AREASPRING", w[1]) && w.Skip(2).Where((_, k) => k % 2 == 0).All(k => k is "U1" or "U2" or "U3" or "STIFFNESSOPTION") && Uq(E2kText.Value(w, "STIFFNESSOPTION") ?? "USERDEFINED") == "USERDEFINED":
                {
                    var stiffness = new[] { "U1", "U2", "U3" }.Select(k => Number(w, k) ?? 0).ToList();
                    Do($"area spring {name}: stiffness", e => e.SetAreaSpringStiffness(name, stiffness)); takenLines.Add(text);
                    takenLines.UnionWith(lineDiffs.Where(d => d.StartsWith("only in the file: AREASPRING " + w[1] + " ", StringComparison.Ordinal)));
                    break;
                }
                case "POINTSPRING" when Uq(E2kText.Value(w, "NONLINEARSPECOPTION") ?? "") == "QUICK" && FileHas("POINTSPRING", w[1])
                    && w.Skip(2).Where((_, k) => k % 2 == 0).All(k => k is "NONLINEARSPECOPTION" or "UX" or "UY" or "UZ" or "RX" or "RY" or "RZ")
                    && lineDiffs.Any(d => d.StartsWith("only in the file: POINTSPRING " + w[1] + " NONLINEARSPECOPTION \"QUICK\"", StringComparison.Ordinal)):
                {
                    var stiffness = new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Select(k => Number(w, k) ?? 0).ToList();
                    Do($"point spring {name}: stiffness", e => e.SetPointSpringStiffness(name, stiffness)); takenLines.Add(text);
                    takenLines.UnionWith(lineDiffs.Where(d => d.StartsWith("only in the file: POINTSPRING " + w[1] + " NONLINEARSPECOPTION", StringComparison.Ordinal)));
                    break;
                }
                // Made of a soil profile and a footing: the spring here, what it is made of in EdbSoil's step.
                case "POINTSPRING" when Uq(E2kText.Value(w, "STIFFNESSOPTION") ?? "") == SoilText.SoilWord:
                {
                    if (!FileHas("POINTSPRING", w[1])) Do($"add point spring {name}", e => e.AddPointSpring(name, "first", [0, 0, 0, 0, 0, 0]));
                    takenLines.Add(text);
                    takenLines.UnionWith(lineDiffs.Where(d => d.StartsWith("only in the file: POINTSPRING " + w[1] + " ", StringComparison.Ordinal)));
                    break;
                }
                // One made of a soil profile in the file, given its own stiffness.
                case "POINTSPRING" when Uq(E2kText.Value(w, "NONLINEARSPECOPTION") ?? "") == "QUICK" && lineDiffs.Any(d => d.StartsWith("only in the file: POINTSPRING " + w[1] + " STIFFNESSOPTION \"" + SoilText.SoilWord, StringComparison.Ordinal)):
                {
                    var stiffness = new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Select(k => Number(w, k) ?? 0).ToList();
                    Do($"point spring {name}: stiffness", e => e.SetPointSpringStiffness(name, stiffness)); takenLines.Add(text);
                    takenLines.UnionWith(lineDiffs.Where(d => d.StartsWith("only in the file: POINTSPRING " + w[1] + " ", StringComparison.Ordinal)));
                    break;
                }
                case "POINTSPRING" when Uq(E2kText.Value(w, "NONLINEARSPECOPTION") ?? "") == "QUICK" && !FileHas("POINTSPRING", w[1]):
                {
                    var stiffness = new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Select(k => Number(w, k) ?? 0).ToList();
                    Do($"add point spring {name}", e => e.AddPointSpring(name, "first", stiffness)); takenLines.Add(text); break;
                }
            }
        }
        // A group renamed in SAFE 20.1's own file: one group only in the file and one only in the Engine with the very same member lines is renamed
        // in place, its GUID, colour and members kept, as SAFE 20.1's own Group Definitions form did it (Ehab's
        // group-rename-form.FDB, 2026-12-15), not taken off and made again as the table import did (group-rename.FDB).
        {
            var engineGroups = Lines(now).Keys.Where(l => l.StartsWith("GROUP ", StringComparison.Ordinal)).Select(E2kText.Tokenize).Where(t => t.Count >= 2).Select(t => t[1]).ToHashSet();
            var fileOnly = lineDiffs.Where(d => d.StartsWith("only in the file: GROUP ", StringComparison.Ordinal)).Select(d => (Text: d, Words: E2kText.Tokenize(d["only in the file: ".Length..]))).ToList();
            var goneGroups = fileOnly.Where(x => x.Words.Count == 2 && !engineGroups.Contains(x.Words[1])).ToList();
            var newGroups = engineOnly.Where(x => x.Words.Count == 2 && x.Words[0] == "GROUP" && !FileHas("GROUP", x.Words[1])).ToList();
            HashSet<string> Members(IEnumerable<(string Text, List<string> Words)> lines, string g) =>
                lines.Where(x => x.Words.Count > 2 && x.Words[0] == "GROUP" && x.Words[1] == g).Select(x => string.Join(" ", x.Words.Skip(2))).ToHashSet();
            if ((names.Safe20 || names.Safe227) && goneGroups.Count == 1 && newGroups.Count == 1)
            {
                var (old, made) = (goneGroups[0].Words[1], newGroups[0].Words[1]);
                var (had, has) = (Members(fileOnly, old), Members(engineOnly, made));
                if (had.SetEquals(has))
                {
                    var (from, to) = (Uq(old), Uq(made));
                    Do($"rename group {from} to {to}", e => e.RenameGroup(from, to));
                    takenLines.Add(goneGroups[0].Text); takenLines.Add(newGroups[0].Text);
                    takenLines.UnionWith(fileOnly.Where(x => x.Words.Count > 2 && x.Words[1] == old).Select(x => x.Text));
                    takenLines.UnionWith(engineOnly.Where(x => x.Words.Count > 2 && x.Words[0] == "GROUP" && x.Words[1] == made).Select(x => x.Text));
                    engineOnly.RemoveAll(x => x.Words.Count >= 2 && x.Words[0] == "GROUP" && x.Words[1] == made);
                    lineDiffs.RemoveAll(d => d.StartsWith("only in the file: GROUP ", StringComparison.Ordinal) && E2kText.Tokenize(d["only in the file: ".Length..]) is { Count: >= 2 } t && t[1] == old);
                }
            }
        }
        // General pier sections (Design > Shear Wall Design > Define General Pier Sections, Ahmed 2026-12-30).
        var (piersWas, piersNow) = (DesignChoices.Read(was, "pier_sections"), DesignChoices.Read(now, "pier_sections"));
        foreach (var (pier, material) in piersNow)
            if (material.Split('\n')[0] is var of && !piersWas.TryGetValue(pier, out var had)) Do($"add pier section {pier} of {of}", e => e.AddPierSection(pier, of));
            else if (had.Split('\n')[0] != of) Do($"pier section {pier}: base material {of}", e => e.SetPierSectionMaterial(pier, of));
        // Their drawn shapes (2026-12-31), once each section is there.
        foreach (var pier in piersNow.Keys.Where(p => SectionDesigner.Lines(now, p) is var drawn && !SectionDesigner.Lines(was, p).SelectMany(l => l.Append("")).SequenceEqual(drawn.SelectMany(l => l.Append("")))))
        {
            Do($"pier section {pier}: its drawn shape", e => e.SetPierShapes(pier, SectionDesigner.Lines(now, pier)));
            takenLines.UnionWith(lineDiffs.Where(d => E2kText.Tokenize(d.Split(": ", 2)[1]) is { Count: > 1 } t && t[0] == "SDSECTION" && E2kText.Unquote(t[1]) == pier));
        }
        takenLines.UnionWith(lineDiffs.Where(d => E2kText.Tokenize(d.Split(": ", 2)[1]) is { Count: > 1 } t && t[0] == "SDSECTION" && E2kText.Unquote(t[1]) is var gone && piersWas.ContainsKey(gone) && !piersNow.ContainsKey(gone)));
        foreach (var pier in piersWas.Keys.Where(p => !piersNow.ContainsKey(p))) Delete(1, $"delete pier section {pier}", e => e.DeletePierSection(pier));
        takenLines.UnionWith(lineDiffs.Where(d => d.Contains(": PIERSECTION ", StringComparison.Ordinal)));
        // A group the file has, made a steel, concrete or composite design group or no longer one.
        AllGroupPlan(was, now, Do);
        foreach (var change in GroupUseChanges(was, now))
        {
            Do($"group {change.Name}: {UsesSaid(change.Steel, change.Concrete, change.Composite)}", e => e.SetGroupUses(change.Name, change.Steel, change.Concrete, change.Composite));
            takenLines.UnionWith(lineDiffs.Where(d => E2kText.Tokenize(d.Split(": ", 2)[1]) is { Count: 3 } t && t[0] == "GROUP" && Uq(t[1]) == change.Name && t[2] is "STEELDESIGN" or "CONCRETEDESIGN" or "COMPOSITEDESIGN"));
        }
        // A new group: its members by the file's own names (joints and frames; areas in a group are not proven yet).
        foreach (var g in engineOnly.Where(x => x.Words.Count == 2 && x.Words[0] == "GROUP" && !FileHas("GROUP", x.Words[1])).ToList())
        {
            var gname = Uq(g.Words[1]);
            var all = engineOnly.Where(x => x.Words.Count > 2 && x.Words[0] == "GROUP" && x.Words[1] == g.Words[1]).ToList();
            var gj = new List<string>(); var gf = new List<string>(); var ga = new List<string>(); var ok = true;
            var (steel, concrete, composite) = (false, false, false);
            // Members this save adds are found by the names their steps gave them, once those steps have run (SAFE 20.1's
            // own file only, Ehab 2026-12-06: its point and slab drawn and grouped, written as one save).
            var lateJoints = new List<(string, string)>(); var lateFrames = new List<(string, string)>(); var lateAreas = new List<(string, string)>();
            foreach (var (_, m) in all)
            {
                var key = (m.Count > 3 ? Uq(m[3]) : "", m.Count > 4 ? Uq(m[4]) : "");
                if (m.Count == 3 && m[2] == "STEELDESIGN") steel = true;
                else if (m.Count == 3 && m[2] == "CONCRETEDESIGN") concrete = true;
                else if (m.Count == 3 && m[2] == "COMPOSITEDESIGN") composite = true;
                else if (m.Count == 5 && m[2] == "LINE" && names.Frames.TryGetValue(key, out var fn)) gf.Add(fn);
                else if (m.Count == 5 && m[2] == "POINT" && names.Joints.TryGetValue(key, out var jn)) gj.Add(jn);
                else if (m.Count == 5 && m[2] == "AREA" && names.Areas.TryGetValue(key, out var an)) ga.Add(an);
                else if (m.Count == 5 && m[2] == "POINT" && was.Point(key.Item1) is null && now.Point(key.Item1) is not null) lateJoints.Add(key);
                else if (m.Count == 5 && m[2] == "LINE" && now.LineOn(key.Item1, key.Item2) is not null) lateFrames.Add(key);
                else if (m.Count == 5 && m[2] == "AREA" && now.AreaOn(key.Item1, key.Item2) is not null) lateAreas.Add(key);
                else ok = false;
            }
            if (!ok) continue;
            var late = lateJoints.Count + lateFrames.Count + lateAreas.Count;
            Do($"add group {gname} ({gj.Count + lateJoints.Count} joints, {gf.Count + lateFrames.Count} frames, {ga.Count + lateAreas.Count} areas)", e =>
            {
                // Members made by this save are put in by the names their steps gave them, as members made by this save are
                // put into a group the file has (AddToGroup below, every-button test 2026-12-06): the group's lists hold the
                // objects' places, which those steps have made by now (0.4.115 every-option test: add_wall_stack's group).
                string Made<T>(Dictionary<(string, string), T> made, (string, string) key) => made.TryGetValue(key, out var v) && v?.ToString() is { } n ? n
                    : throw new NotSupportedException($"group {gname}: {key.Item1} at {key.Item2} was not made in this save");
                e.AddGroup(gname, [.. gj, .. lateJoints.Select(k => Made(newJoints, k))], [.. gf, .. lateFrames.Select(k => Made(newFrames, k))],
                    [.. ga, .. lateAreas.Select(k => Made(newAreas, k))], steel, concrete, composite);
            });
            takenLines.Add(g.Text);
            foreach (var m in all) takenLines.Add(m.Text);
        }
        var leftStories = was.Stories.Select(st => st.Name).Where(n => now.Stories.All(st => st.Name != n)).ToList();
        var wasGroupPoints = leftStories.Count == 0 ? [] : Lines(was).Keys.Where(l => l.StartsWith("GROUP ", StringComparison.Ordinal)).Select(E2kText.Tokenize)
            .Where(t => t.Count == 5 && t[2] == "POINT").Select(t => (Uq(t[1]), Uq(t[3]), Uq(t[4]))).ToHashSet();
        // Members the Engine put into a group the file has (define_group / assign_group_data on objects the file has,
        // every-button test 2026-12-06: GROUP "Drop" AREA "F57").
        foreach (var byGroup in engineOnly.Where(x => x.Words.Count == 5 && x.Words[0] == "GROUP" && x.Words[2] is "POINT" or "LINE" or "AREA" && FileHas("GROUP", x.Words[1])).GroupBy(x => x.Words[1]).ToList())
        {
            var gname = Uq(byGroup.Key);
            var gj = new List<string>(); var gf = new List<string>(); var ga = new List<string>(); var taken = new List<string>();
            // Members this same save makes (a floor redrawn by replace floors, then relabelled; a frame or wall drawn
            // new): put in by the name the writer gives them, once they are in (every-button test 2026-12-06, Ahmed:
            // GROUP "Drop" AREA "F57" after replace floors).
            var fallen = new List<(string, string)>();
            // A joint too: a column deleted, saved and brought back by Undo has its joints made again, and they were in the
            // group with it (delete_objects then undone on SAFE 20.1's RC-PN, 2026-12-23: GROUP "PunchingCheck" POINT "1").
            var lateF = new List<(string, string)>(); var lateA = new List<(string, string)>(); var lateJ = new List<(string, string)>();
            foreach (var (text, m) in byGroup)
            {
                var key = (Uq(m[3]), Uq(m[4]));
                if (m[2] == "LINE" && planned.Contains(("frame", key.Item1, key.Item2))) lateF.Add(key);
                else if (m[2] == "AREA" && planned.Contains(("area", key.Item1, key.Item2))) lateA.Add(key);
                else if (m[2] == "LINE" && names.Frames.TryGetValue(key, out var fn)) gf.Add(fn);
                // The joint here can go for the one that comes down from a deleted story (the run copy's Tunnel ROOF) or stay itself (S05's
                // 908), so the group takes whichever is here once the story is deleted (2026-12-23).
                else if (m[2] == "POINT" && leftStories.Any(st => wasGroupPoints.Contains((gname, key.Item1, st)))) { fallen.Add(key); taken.Add(text); continue; }
                else if (m[2] == "POINT" && names.Joints.TryGetValue(key, out var jn)) gj.Add(jn);
                else if (m[2] == "AREA" && names.Areas.TryGetValue(key, out var an)) ga.Add(an);
                else if (m[2] == "POINT" && was.Point(key.Item1) is null && now.Point(key.Item1) is not null && now.StoryIndex(key.Item2) >= 0) lateJ.Add(key);
                else continue;
                taken.Add(text);
            }
            if (taken.Count == 0) continue;
            if (fallen.Count > 0)
                storyDeletes.Add(($"group {gname}: {fallen.Count} joint(s) under the deleted story", e => e.AddToGroup(gname, [.. fallen.Select(k => now.Point(k.Item1) is { } p
                    ? e.JointAt(p.X, p.Y, now.Elevation(now.StoryIndex(k.Item2)), p.Below) : null).OfType<string>()], [], [])));
            if (gj.Count + gf.Count + ga.Count > 0) Do($"group {gname}: {gj.Count + gf.Count + ga.Count} member(s) added", e => e.AddToGroup(gname, gj, gf, ga));
            if (lateF.Count + lateA.Count + lateJ.Count > 0)
                Late($"group {gname}: {lateF.Count + lateA.Count + lateJ.Count} new member(s) added", e => e.AddToGroup(gname,
                    lateJ.Select(k => newJoints.GetValueOrDefault(k) ?? (now.Point(k.Item1) is { } p ? e.JointAt(p.X, p.Y, now.Elevation(now.StoryIndex(k.Item2)), p.Below) : null) ?? throw new NotSupportedException($"joint {k.Item1} at {k.Item2} in group {gname}: the joint was not made")).ToList(),
                    lateF.Select(k => newFrames.GetValueOrDefault(k) ?? throw new NotSupportedException($"frame {k.Item1} at {k.Item2} in group {gname}: the frame was not made")).ToList(),
                    lateA.Select(k => newAreas.GetValueOrDefault(k) ?? throw new NotSupportedException($"area {k.Item1} at {k.Item2} in group {gname}: the area was not made")).ToList()));
            takenLines.UnionWith(taken);
        }
        // Members taken out of a group the file has, the objects themselves kept (assign_group_data remove or replace,
        // 0.4.113 run bug 13): the group's member lists lose them, as AddToGroup puts them in (Ehab 2026-12-07).
        var nowGroups = Lines(now).Keys.Where(l => l.StartsWith("GROUP ", StringComparison.Ordinal)).Select(E2kText.Tokenize).Where(t => t.Count >= 2).Select(t => t[1]).ToHashSet();
        foreach (var byGroup in lineDiffs.Where(d => d.StartsWith("only in the file: GROUP ", StringComparison.Ordinal)).Select(d => (Text: d, Words: E2kText.Tokenize(d["only in the file: ".Length..])))
                     .Where(x => x.Words.Count == 5 && x.Words[2] is "POINT" or "LINE" or "AREA" && nowGroups.Contains(x.Words[1])).GroupBy(x => x.Words[1]).ToList())
        {
            var gname = Uq(byGroup.Key);
            var gj = new List<string>(); var gf = new List<string>(); var ga = new List<string>(); var taken = new List<string>();
            foreach (var (text, m) in byGroup)
            {
                var key = (Uq(m[3]), Uq(m[4]));
                if (m[2] == "LINE" && now.LineOn(key.Item1, key.Item2) is not null && names.Frames.TryGetValue(key, out var fn)) gf.Add(fn);
                else if (m[2] == "AREA" && now.AreaOn(key.Item1, key.Item2) is not null && names.Areas.TryGetValue(key, out var an)) ga.Add(an);
                // One on a deleted story goes with the story, or comes down with its place in the group (DeleteStory); a joint gone with the
                // story's objects was not there to take out (two stories of the run copy deleted in one save, 2026-12-23).
                else if (m[2] == "POINT" && (leftStories.Contains(key.Item2) || goneJoints.Contains(key))) continue;
                else if (m[2] == "POINT" && now.Point(key.Item1) is not null && names.Joints.TryGetValue(key, out var jn)) gj.Add(jn);
                else continue;
                taken.Add(text);
            }
            if (taken.Count == 0) continue;
            Do($"group {gname}: {taken.Count} member(s) taken out", e => e.RemoveFromGroup(gname, gj, gf, ga));
            takenLines.UnionWith(taken);
        }
        // A group the file has and the Engine no longer has: deleted, its objects kept (SAFE 20.1's own group-delete.FDB,
        // Ehab 2026-12-14; EdbEdits.DeleteGroup refuses what that save does not show). Its member lines go with it.
        foreach (var gone in lineDiffs.Where(d => d.StartsWith("only in the file: GROUP ", StringComparison.Ordinal)).Select(d => (Text: d, Words: E2kText.Tokenize(d["only in the file: ".Length..])))
                     .Where(x => x.Words.Count == 2 && !nowGroups.Contains(x.Words[1])).ToList())
        {
            var gname = Uq(gone.Words[1]);
            Delete(0, $"delete group {gname}", e => e.DeleteGroup(gname)); // first, so a group renamed (taken off, then made again with its members) frees the last place
            takenLines.Add(gone.Text);
            takenLines.UnionWith(lineDiffs.Where(d => d.StartsWith("only in the file: GROUP ", StringComparison.Ordinal) && E2kText.Tokenize(d["only in the file: ".Length..]) is { Count: > 2 } t && t[1] == gone.Words[1]));
        }
        // A diaphragm taken off the list, with nothing on it (EdbEdits.DiaphragmDelete.cs).
        foreach (var d in was.Diaphragms.Where(d => now.Diaphragms.All(x => x.Name != d.Name)).ToList())
        {
            if (lineDiffs.FirstOrDefault(x => x.StartsWith("only in the file: DIAPHRAGM ", StringComparison.Ordinal) && Uq(E2kText.Tokenize(x["only in the file: ".Length..])[1]) == d.Name) is not { } line) continue;
            Delete(0, $"delete diaphragm {d.Name}", e => e.DeleteDiaphragm(d.Name));
            takenLines.Add(line);
        }
        // The points and widths of a design strip in its STRIP lines, in order: the first names its segments and its start,
        // each further one the end of a segment and, where another follows, that one's start (two points or more, Ahmed 2026-12-23).
        (string Story, List<string> Points, List<EdbEdits.StripWidths> Widths)? StripLines(IEnumerable<List<string>> lines)
        {
            var rows = lines.ToList();
            if (rows.FindIndex(t => t.Contains("NUMSEGS")) is not (>= 0 and var at) || Number(rows[at], "NUMSEGS") is not { } n || n < 1 || rows.Count != n + 1) return null;
            rows = [rows[at], .. rows.Where((_, k) => k != at)];
            var points = rows.Select(t => E2kText.Value(t, "POINT")).ToList();
            if (points.Any(p => p is null) || E2kText.Value(rows[0], "STORY") is not { } st) return null;
            var widths = new List<EdbEdits.StripWidths>();
            for (var k = 1; k < rows.Count; k++)
            {
                if (Number(rows[k - 1], "WALEFT") is not { } l || Number(rows[k - 1], "WARIGHT") is not { } r || Number(rows[k], "WBLEFT") is not { } el || Number(rows[k], "WBRIGHT") is not { } er) return null;
                widths.Add(new(l, r, el, er));
            }
            return (Uq(st), points.Select(p => Uq(p!)).ToList(), widths);
        }
        List<List<string>> StripLinesOf(StructuralModel m, string quoted) => Lines(m).Keys.Select(E2kText.Tokenize).Where(t => t.Count > 2 && t[0] == "STRIP" && t[1] == quoted).ToList();
        // ETABS's own saves show a bent strip and four widths of their own (STB1, STW3, 2026-12-23), so neither is marked not proven; SAFE's writer names both itself. // ETABS itself
        string StripMark(List<EdbEdits.StripWidths> widths) => now.Target == ProgramOptions.Safe ? "" : (widths.Count > 1, widths.Exists(w => !w.OneEachSide)) switch
        {
            (true, _) => $" (through {widths.Count + 1} points)", (_, true) => " (widths left and right differ)", _ => "",
        };
        // A new design strip, with the design values ETABS gives one.
        foreach (var byStrip in engineOnly.Where(x => x.Words.Count > 2 && x.Words[0] == "STRIP").GroupBy(x => x.Words[1]).ToList())
        {
            var sname = Uq(byStrip.Key);
            if (StripLines(StripLinesOf(now, byStrip.Key)) is not var (story, points, widths)) continue;
            // A strip of the file moved to other points or another story: taken off and drawn again under its name, with its
            // overwrites and its own GUID (single changes, 2026-12-23). The same points are the widths below.
            var moved = FileHas("STRIP", byStrip.Key);
            if (moved && (StripLines(StripLinesOf(was, byStrip.Key)) is not var (oldStory, oldPoints, _) || oldStory == story && oldPoints.SequenceEqual(points))) continue;
            var overwrites = Lines(now).Keys.Select(E2kText.Tokenize).FirstOrDefault(t => t.Count > 2 && t[0] == "SLABSTRIPDESIGNOVERWRITES" && t[1] == byStrip.Key);
            // A strip on joints this save adds (the every-button test draws it on new points, 2026-12-06): found once the
            // joints are in, by the name the save gave them or by where they are.
            string? JointOf(EdbEdits e, string point)
            {
                if (names.Joints.TryGetValue((point, story), out var u) || newJoints.TryGetValue((point, story), out u)) return u;
                if (now.Point(point) is not { } p || StoryIndex(story) is not (var k and >= 0)) return null;
                if (e.JointAt(p.X, p.Y, now.Elevation(k), p.Below) is { } there) return there;
                e.NewPointName = was.Point(point) is null ? point : null;
                var made = newJoints[(point, story)] = e.AddJoint(p.X, p.Y, now.Elevation(k), dz: p.Below);
                e.NewPointName = null;
                // A strip's own joint is not a joint drawn alone (F14 of ETABS 23.2, 2026-12-31), unless the model says it is.
                if (!now.PointAssigns.Exists(x => x.Point == point && x.Story == story && x.Extra.Exists(w => w.Contains("USERJOINT")))) e.SetSpecialJoint(made, false);
                // On the base level a new joint gets a support, which a strip's own has only when the model says so (a strip of a SAFE 20.3 floor there, 2027-01-02).
                if (k == 0 && now.Target == ProgramOptions.Safe && !now.PointAssigns.Exists(x => x.Point == point && x.Story == story && x.Restraint is { Length: > 0 })) e.RemoveRestraint(made);
                return made;
            }
            if (points.Exists(p => !names.Joints.ContainsKey((p, story)) && now.Point(p) is null)) continue;
            List<string> Joints(EdbEdits e) => points.Select(p => JointOf(e, p) ?? throw new InvalidDataException($"The model has no joint {p} at {story}.")).ToList();
            if (!moved) Do($"add strip {sname} on {story}{StripMark(widths)}", e => e.AddStrip(sname, Joints(e), widths));
            else if (overwrites is null || StripDesign(overwrites) is not { } design || !StripCovers(overwrites, out var covers) || E2kText.Value(overwrites, "LAYER") is not ("A" or "B" or "OTHER")
                || Number(overwrites, "RLLF") is not { } reduction || E2kText.Value(overwrites, "REBARMAT") is not { } bars) continue;
            else
            {
                Do($"strip {sname}: other points{StripMark(widths)}{NotProvenMark}", e =>
                {
                    var guid = e.StripGuid(sname);
                    e.RemoveStrip(sname);
                    e.AddStrip(sname, Joints(e), widths);
                    e.SetStripOverwrites(sname, E2kText.Value(overwrites, "LAYER") == "B", reduction, bars, design.Type, design.Design, design.IgnorePT, covers, E2kText.Value(overwrites, "LAYER") == "OTHER");
                    e.SetStripGuid(sname, guid);
                });
                foreach (var d in lineDiffs.Where(d => E2kText.Tokenize(d[(d.IndexOf(": ", StringComparison.Ordinal) + 2)..]) is ["STRIP", var n, ..] && n == byStrip.Key)) takenLines.Add(d);
            }
            foreach (var x in byStrip) takenLines.Add(x.Text);
        }
        // A strip of the file through the same points with other widths (Ahmed 2026-12-23).
        foreach (var byStrip in engineOnly.Where(x => x.Words.Count > 2 && x.Words[0] == "STRIP" && FileHas("STRIP", x.Words[1])).GroupBy(x => x.Words[1]).ToList())
        {
            if (StripLines(StripLinesOf(now, byStrip.Key)) is not var (story, points, widths) || StripLines(StripLinesOf(was, byStrip.Key)) is not var (story0, points0, _) || story != story0 || !points.SequenceEqual(points0)) continue;
            var sname = Uq(byStrip.Key);
            Do($"strip {sname}: widths{StripMark(widths)}", e => e.SetStripWidths(sname, widths));
            foreach (var d in lineDiffs.Where(d => (d.StartsWith("only in the file: ", StringComparison.Ordinal) ? "only in the file: ".Length : d.IndexOf(": ", StringComparison.Ordinal) + 2) is var at && E2kText.Tokenize(d[at..]) is ["STRIP", var n, ..] && n == byStrip.Key)) takenLines.Add(d);
        }
        // A strip the Engine took off (define_strip delete, 0.4.115 every-option test): its two lines and its overwrites.
        foreach (var head in lineDiffs.Where(d => d.StartsWith("only in the file: ", StringComparison.Ordinal)).Select(d => (Text: d, Words: E2kText.Tokenize(d["only in the file: ".Length..])))
                     .Where(x => x.Words.Count > 2 && x.Words[0] == "STRIP" && x.Words.Contains("NUMSEGS") && !Lines(now).Keys.Any(l => l.StartsWith("STRIP " + x.Words[1] + " ", StringComparison.Ordinal))).ToList())
        {
            var sname = Uq(head.Words[1]);
            Delete(-1, $"strip {sname} taken off", e => e.RemoveStrip(sname)); // first, so the joints it stood on can go too (a new SAFE model, 2026-12-23)
            foreach (var d in lineDiffs.Where(d => d.StartsWith("only in the file: ", StringComparison.Ordinal) && E2kText.Tokenize(d["only in the file: ".Length..]) is [ "STRIP" or "SLABSTRIPDESIGNOVERWRITES", var n, .. ] && n == head.Words[1])) takenLines.Add(d);
        }
        // A strip's design overwrites (Concrete Slab Design Overwrites - Strip Based): its layer, live load reduction
        // factor and rebar material, the values the saves show (edits3 199: RLLF 1 -> 0.8 in field 37; the run copy's FY
        // 550 and 00-base's A615Gr60 in field 14; the 23.2 save of Model-C's 114 layer B strips: field 2 = 2). Design type
        // Column, design Yes and PT not ignored were the only values any save held (more since: StripDesign, StripCovers), so
        // another one stays unwritten and the read back names it (0.4.115 every-option test: define_strip layer=B,
        // rebar_material, llrf).
        foreach (var ow in engineOnly.Where(x => x.Words.Count > 2 && x.Words[0] == "SLABSTRIPDESIGNOVERWRITES").ToList())
        {
            var w = ow.Words;
            if (StripDesign(w) is not { } sd || !StripCovers(w, out var covers) || E2kText.Value(w, "LAYER") is not ("A" or "B" or "OTHER")
                || Number(w, "RLLF") is not { } rllf || E2kText.Value(w, "REBARMAT") is not { } mat) continue;
            var (sname, layerB, other, material) = (Uq(w[1]), E2kText.Value(w, "LAYER") == "B", E2kText.Value(w, "LAYER") == "OTHER", mat);
            Do($"strip {sname}: design overwrites (layer {(other ? "Other" : layerB ? "B" : "A")}, {sd.Type}, design {(sd.Design ? "Yes" : "No")}{(sd.IgnorePT ? ", Ignore PT" : "")}, LLRF {N(rllf)}, rebar {material}{(covers is var (ct, cb) ? $", covers {N(ct)} and {N(cb)}" : "")})", e => e.SetStripOverwrites(sname, layerB, rllf, material, sd.Type, sd.Design, sd.IgnorePT, covers, other));
            takenLines.Add(ow.Text);
            foreach (var old in lineDiffs.Where(d => d.StartsWith("only in the file: ", StringComparison.Ordinal) && E2kText.Tokenize(d["only in the file: ".Length..]) is [ "SLABSTRIPDESIGNOVERWRITES", var n, .. ] && n == w[1])) takenLines.Add(old);
        }
        // A frame's auto hinge (ASCE 41-17, concrete): as edits4 410 and 410b proved, several on one frame as N04 did.
        foreach (var grp in engineOnly.Where(x => x.Words.Count > 3 && x.Words[0] == "HINGEASSIGN").GroupBy(x => (Uq(x.Words[1]), Uq(x.Words[2]))).ToList())
        {
            var hingeLines = grp.Where(x => E2kText.Value(x.Words, "AUTOHINGETYPE") is not null).ToList();
            // A frame this same save adds (replicate_objects of a beam with a hinge, 00-base 2026-12-23) takes its hinge once it is made.
            var fname = names.Frames.GetValueOrDefault(grp.Key);
            if (hingeLines.Count == 0 || (fname is null && !now.LineAssigns.Exists(a => (a.Label, a.Story) == grp.Key))
                || hingeLines.Any(a => Number(a.Words, "RDISTANCE") is null || E2kText.Value(a.Words, "DOF") is null)) continue;
            foreach (var a in hingeLines)
            {
                var rd = Number(a.Words, "RDISTANCE")!.Value;
                var dofName = Uq(E2kText.Value(a.Words, "DOF")!);
                Do($"add hinge on frame {grp.Key.Item1} at {grp.Key.Item2}, {dofName} at {N(rd)}", e => e.AddFrameHinge(fname ?? newFrames.GetValueOrDefault(grp.Key) ?? throw new NotSupportedException($"frame {grp.Key.Item1} at {grp.Key.Item2} was not made in this save"), rd, dofName));
            }
            foreach (var x in grp) takenLines.Add(x.Text);
        }

        CutPlan(was, now, Do, (what, step) => Delete(-1, what, step), No);
        TendonPlan(was, now, Joint, Do, No, names.Safe20 || names.Safe227);
        FloorVibrationPlan(was, now, Joint, Do, No);
        PerformanceCheckPlan(was, now, (what, step) => Delete(-1, what, step), Do);
        HingeDefinitionPlan(was, now, Do);
        ParametricHingePlan(was, now, Do);
        ForceControlledPlan(was, now, Do);
        InteractingHingePlan(was, now, Do);
        FiberHingePlan(was, now, Do);
        UserHingePlan(was, now, Do);
        DesignPrefPlan(was, now, Do);
        AcceptancePlan(was, now, Late); // after the labels: a spandrel just given to a wall has its section only then (2027-01-02)
        TargetPlan(was, now, Do);
        ColumnBarPlan(was, now, names, Do); // a concrete column's bar sizes by name (EdbSave.ColumnBars.cs)

        // Everything else the two models hold, compared as text: any other difference is named.
        var covered = new HashSet<string>(StringComparer.Ordinal) { "FUNCTION", "PANELZONE", "SECTIONCUT", "FLOORVIBRATIONEXCITATIONSET", "PERFORMANCECHECKNEW", "PERFORMANCECHECKNEWDEMANDSET", "PERFORMANCECHECKNEWDEMANDSETLOAD", "STEELPREFERENCE", "WALKINGVIBRATION", "WALKINGVIBRATIONPOINT", "DBTABLESET", "DBTABLESETTABLEKEY", "DBTABLESETLOADPATTERN", "DBTABLESETLOADCASE", "DBTABLESETCOMBO", "AUTOCONSTRUCTIONCASE", "REBARDEFINITION", "TENDONSECTION", "TENDON", "TENDONHL", "TENDONSP", "TENDONVP", "TENDONASSIGN", "TENDONLOAD", "LINKPROP", "LOADPATTERN", "COMBO", "LINEASSIGN", "AREAASSIGN", "POINTASSIGN", "LINELOAD", "SHELLUNIFORMLOAD", "SHELLUNIFORMLOADSET", "AREALOAD", "POINTLOAD",
            "MATERIAL", "FRAMESECTION", "BUILTUPISECTION", "CASTELLATEDSECTION", "CELLULARSECTION", "CUSTOMSTEELJOIST", "JOISTSECTION", "BRBSECTION", "CONCRETESECTION", "SHELLPROP", "STORY", "LOADCASE", "LINE", "AREA", "POINT", "GRID", "GENGRID", "GRIDSYSTEM", "PDELTA", "MASSSOURCE", "MASSSOURCELOAD" };
        // Developed elevations, dimension lines, reference geometry and link objects: written or named by their plan (Ehab 2026-12-07).
        // A link's ends: joints the file has, or ones this save adds, as a strip's (tonight's E2, 2026-12-14).
        RefGeometryPlan(was, now, Do, No, (e, point, story) =>
        {
            if (names.Joints.TryGetValue((point, story), out var u) || newJoints.TryGetValue((point, story), out u)) return u;
            if (now.Point(point) is not { } p || StoryIndex(story) is not (var k and >= 0)) return null;
            if (e.JointAt(p.X, p.Y, now.Elevation(k), p.Below) is { } there) return there;
            e.NewPointName = was.Point(point) is null ? point : null;
            var made = newJoints[(point, story)] = e.AddJoint(p.X, p.Y, now.Elevation(k), dz: p.Below);
            e.NewPointName = null;
            return made;
        });
        covered.UnionWith(RefGeometryWords);
        PunchingPlan(was, now, (point, story) => names.Joints.GetValueOrDefault((point, story)) ?? newJoints.GetValueOrDefault((point, story)), Do, (what, step) => Delete(-1, what, step), No);
        covered.UnionWith(GeometryWords); // named object by object by GeometryRefusals
        // An auto seismic or wind load whose top or bottom story is deleted follows it to the nearest story kept (S04):
        // DeleteStory writes that, and the read-back checks it.
        var storiesGone = was.Stories.Where(w => now.Stories.All(st => st.Name != w.Name)).Select(w => w.Name).ToList();
        var diffs = Differences(was, now);
        var followed = new HashSet<string>();
        if (storiesGone.Count > 0)
        {
            var storyNames = was.Stories.Select(w => w.Name).ToList();
            string? Near(string gone, int step)
            {
                for (var i = storyNames.IndexOf(gone) + step; i >= 0 && i < storyNames.Count; i += step) if (!storiesGone!.Contains(storyNames[i])) return storyNames[i];
                return null;
            }
            string Follow(string line) => System.Text.RegularExpressions.Regex.Replace(line, "(TOPSTORY|BOTTOMSTORY)(\\s+)\"([^\"]*)\"", x =>
                storiesGone.Contains(x.Groups[3].Value) && Near(x.Groups[3].Value, x.Groups[1].Value == "TOPSTORY" ? -1 : 1) is { } to ? $"{x.Groups[1].Value}{x.Groups[2].Value}\"{to}\"" : x.Value);
            foreach (var d in diffs.Where(d => d.StartsWith("only in the file: SEISMIC ", StringComparison.Ordinal) || d.StartsWith("only in the file: WIND ", StringComparison.Ordinal)))
            {
                var moved = "only in the Engine: " + Follow(d["only in the file: ".Length..]);
                if (moved != "only in the Engine: " + d["only in the file: ".Length..] && diffs.Contains(moved)) { followed.Add(d); followed.Add(moved); }
            }
            // A group's place on a deleted story: the story delete takes it with the object, or brings the joint (and its
            // place) down to the story under it (S05); the read-back checks what it left.
            foreach (var d in diffs.Where(d => d.StartsWith("only in the file: GROUP ", StringComparison.Ordinal)))
            {
                var t = E2kText.Tokenize(d["only in the file: ".Length..]);
                if (t.Count != 5) continue;
                // A base joint that goes with the lowest story's columns (ST3D) leaves its groups too: 566, 858 and 3351 of the run copy.
                if (!storiesGone.Contains(E2kText.Unquote(t[4]))) { if (t[2] == "POINT" && goneJoints.Contains((E2kText.Unquote(t[3]), E2kText.Unquote(t[4])))) followed.Add(d); continue; }
                followed.Add(d);
                if (t[2] == "POINT" && Near(E2kText.Unquote(t[4]), -1) is { } under)
                    followed.Add("only in the Engine: " + Normal($"GROUP {t[1]} POINT {t[3]} {E2kText.Quote(under)}"));
            }
        }
        // A group's place for an object this save deletes: the delete takes the object out of its groups, as ETABS does,
        // and the read-back checks what is left (replace_floors on F57 of group Drop, every-button rerun 2026-12-06).
        foreach (var d in diffs.Where(d => d.StartsWith("only in the file: GROUP ", StringComparison.Ordinal)))
            if (E2kText.Tokenize(d["only in the file: ".Length..]) is { Count: 5 } gt && gt[2] is "LINE" or "AREA"
                && (gt[2] == "LINE" ? was.LineAssigns.Exists(a => a.Label == E2kText.Unquote(gt[3]) && a.Story == E2kText.Unquote(gt[4])) && !now.LineAssigns.Exists(a => a.Label == E2kText.Unquote(gt[3]) && a.Story == E2kText.Unquote(gt[4]))
                    : was.AreaAssigns.Exists(a => a.Label == E2kText.Unquote(gt[3]) && a.Story == E2kText.Unquote(gt[4])) && !now.AreaAssigns.Exists(a => a.Label == E2kText.Unquote(gt[3]) && a.Story == E2kText.Unquote(gt[4]))))
                followed.Add(d);
        // The hinges of a frame this save deletes are in its own record and go with it (replicate_objects delete_original).
        foreach (var d in diffs.Where(d => d.StartsWith("only in the file: HINGEASSIGN ", StringComparison.Ordinal)))
            if (E2kText.Tokenize(d["only in the file: ".Length..]) is { Count: > 2 } ht && (E2kText.Unquote(ht[1]), E2kText.Unquote(ht[2])) is var hinged
                && was.LineAssigns.Exists(a => (a.Label, a.Story) == hinged) && !now.LineAssigns.Exists(a => (a.Label, a.Story) == hinged))
                followed.Add(d);
        // So is the drawing of a Section Designer section this save deletes (2026-12-30).
        foreach (var d in diffs.Where(d => d.StartsWith("only in the file: SDSECTION ", StringComparison.Ordinal)))
            if (E2kText.Tokenize(d["only in the file: ".Length..]) is { Count: > 1 } dt && E2kText.Unquote(dt[1]) is var drawnName
                && was.FrameSections.Exists(x => x.Name == drawnName) && !now.FrameSections.Exists(x => x.Name == drawnName)) followed.Add(d);
        // The members of an auto select list this save deletes are in its own record too (A-LatCol of 00-base, 2026-12-23).
        foreach (var d in diffs.Where(d => d.StartsWith("only in the file: AUTOSECTION ", StringComparison.Ordinal)))
            if (E2kText.Tokenize(d["only in the file: ".Length..]) is { Count: > 1 } lt && E2kText.Unquote(lt[1]) is var listed
                && was.FrameSections.Exists(x => x.Name == listed) && !now.FrameSections.Exists(x => x.Name == listed)) followed.Add(d);
        foreach (var d in diffs)
        {
            var word = d.Split(": ", 2)[1].Split(' ')[0];
            if (covered.Contains(word) || followed.Contains(d) || takenLines.Contains(d)) continue;
            // The segments of a new nonprismatic section the plan writes (AddNonprismaticSection); the read-back checks them.
            if (word == "NONPRISMATICSECTION" && d.StartsWith("only in the Engine: ", StringComparison.Ordinal)
                && E2kText.Tokenize(d["only in the Engine: ".Length..]) is { Count: > 1 } np && nonprismaticWritten.Contains(E2kText.Unquote(np[1]))) continue;
            // A copy's SDSECTION lines are written with it (CopyToSdSection) and proven by the read-back.
            if (word == "SDSECTION" && d.StartsWith("only in the Engine: ", StringComparison.Ordinal) && E2kText.Tokenize(d["only in the Engine: ".Length..]) is { Count: > 1 } sdt && sdWritten.Contains(sdt[1])) continue;
            // A list's changed sizes are written by AutoSelectPlan from the form's rows; the read-back checks them.
            if (word == "AUTOSECTION" && E2kText.Tokenize(d.Split(": ", 2)[1]) is { Count: > 1 } sized && now.FrameSections.Exists(x => x.Name == E2kText.Unquote(sized[1]) && AutoSizes(x).Count > 0)) continue;
            if (IsPunchingWord(word)) continue; // written or named point by point by PunchingPlan (EdbSave.Punching.cs)
            if (word is "SEISMIC" or "WIND" or "WINDEXPOSURE" && E2kText.Tokenize(d.Split(": ", 2)[1]) is { Count: > 1 } at && autos.ContainsKey(E2kText.Unquote(at[1]))) continue;
            refused.Add(d.Replace("only in the Engine: ", "the Engine's line ").Replace("only in the file: ", "the file's line ") + " is not written into the .EDB yet");
            if (refused.Count > 20) break;
        }
        // The slabs' picked stories and the concrete shell design requests, once the stories, groups and combinations they name are there.
        if (DesignChoices.Held(now, "slab", DesignChoices.StoriesItem) is var levels && levels != DesignChoices.Held(was, "slab", DesignChoices.StoriesItem))
        { plan.Add(($"slab design: {(levels.Length > 0 ? "the stories " + levels : "every story")}", e => e.SetSlabDesignStories(levels.Split(';', StringSplitOptions.RemoveEmptyEntries)))); edits.Add(plan[^1].Item1); }
        if (DesignChoices.Held(now, "shell", DesignChoices.RequestsItem) is var asked && asked != DesignChoices.Held(was, "shell", DesignChoices.RequestsItem))
        { plan.Add(($"concrete shell design requests: {(asked.Length > 0 ? asked : "none")}", e => e.SetShellRequests(DesignChoices.Requests(asked)))); edits.Add(plan[^1].Item1); }
        FreedLabelSteps(was, now, plan, edits);
        // One the file still uses goes last: the objects given another section, or deleted, in this same save name the old one
        // until their own steps have run ("deleting frame section C, which frame 14 uses", every-button sweep 2026-12-30).
        plan.InsertRange(0, deletes.Where(d => d.Order < InUse).OrderBy(d => d.Order).Select(d => (d.What, d.Step)));
        foreach (var d in afterLabels) { plan.Add(d); edits.Add(d.What); }
        foreach (var d in storyDeletes) { plan.Add(d); edits.Add(d.What); }
        if (storyDeletes.Count > 0) UnderDeletedStories(was, now, plan, edits);
        plan.AddRange(deletes.Where(d => d.Order >= InUse).OrderBy(d => d.Order).Select(d => (d.What, d.Step)));
        return plan;
    }

    /// <summary>A model read again from text with the assignment table rows <paramref name="from"/> holds (the text file
    /// has no place for them), object by object in the same order.</summary>
    static StructuralModel WithTables(StructuralModel copy, StructuralModel from)
    {
        if (copy.LineAssigns.Count == from.LineAssigns.Count) for (var i = 0; i < copy.LineAssigns.Count; i++) copy.LineAssigns[i].Tables = from.LineAssigns[i].Tables;
        if (copy.AreaAssigns.Count == from.AreaAssigns.Count) for (var i = 0; i < copy.AreaAssigns.Count; i++) copy.AreaAssigns[i].Tables = from.AreaAssigns[i].Tables;
        if (copy.PointAssigns.Count == from.PointAssigns.Count) for (var i = 0; i < copy.PointAssigns.Count; i++) copy.PointAssigns[i].Tables = from.PointAssigns[i].Tables;
        // Which program the model is for, which the text does not say: a SAFE floor put back after Auto Relabel had its
        // temperature gradient refused as ETABS's own (F32 of Ahmed's Model-A 061520, 2026-12-23).
        copy.Target = from.Target;
        copy.GeneratedHinges = from.GeneratedHinges;
        // SAFE's display colours and cracking options are rows too, and name no story or label: without them a save that renamed
        // a story wrote SAFE's default colours over the file's own (2026-12-23).
        foreach (var table in (string[])[ DisplayColourTable, SafeTables.Prefix + DisplayColourTable, CrackingTable, .. RunTables(from) ])
            if (from.DefinitionTables?.GetValueOrDefault(table) is { } rows) (copy.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = rows;
        // The same for the design preferences ETABS's text has no word for (DesignPreferences.cs, 2026-12-24).
        if (from.Kept?.GetValueOrDefault(EdbModel.PreferencesKept) is { } preferences) (copy.Kept ??= new(StringComparer.OrdinalIgnoreCase))[EdbModel.PreferencesKept] = preferences;
        return copy;
    }

    /// <summary>Frames and areas the Engine relabelled: the file's label by the Engine's, for each object that has the same
    /// kind, ends or corners and stories in both but another label. Only one-to-one matches count.</summary>
    static string Stories(IEnumerable<string> s) => string.Join("|", s.Order(StringComparer.Ordinal));
    static string LineKey(StructuralModel m, LineObject l) => $"{l.Kind}|{l.PointI}|{l.PointJ}|{l.StoriesBelowI}|{Stories(m.LineAssigns.Where(a => a.Label == l.Label).Select(a => a.Story))}";
    static string AreaKey(StructuralModel m, AreaObject a) => $"{a.Kind}|{string.Join(",", a.PointNames)}|{string.Join(",", a.StoriesBelow)}|{Stories(m.AreaAssigns.Where(x => x.Label == a.Label).Select(x => x.Story))}";

    /// <summary>Level beams the Engine reversed (ModelOps.Reverse): one alone on its label keeps the label with its ends
    /// swapped; one whose label other stories use comes back under a new label, as the Engine gives it. Each with its
    /// label in the file, its label in the Engine, its story and its ends in the file.</summary>
    static List<(string From, string To, string Story, string PointI, string PointJ)> Reverses(ProgramFile file, StructuralModel was, StructuralModel now, EdbModel.ObjectNames names, List<string> refused)
    {
        var found = new List<(string, string, string, string, string)>();
        var etabs = file.Program.StartsWith("ETABS", StringComparison.Ordinal); // ETABS itself
        static bool Level(LineObject? l) => l is { Kind: LineKind.Beam, StoriesBelowI: 0 } && l.PointI != l.PointJ;
        foreach (var l in now.Lines.Where(Level))
        {
            var stories = now.LineAssigns.Where(a => a.Label == l.Label).Select(a => a.Story).ToList();
            // A label the file has for beams running the same way takes the ones reversed onto it on other stories (B26 of REV1, 2027-01-01).
            if (was.Line(l.Label) is { } w && !(etabs && Level(w) && w.PointI == l.PointI && w.PointJ == l.PointJ))
            {
                if (!Level(w) || w.PointI != l.PointJ || w.PointJ != l.PointI) continue;
                var wasStories = was.LineAssigns.Where(a => a.Label == l.Label).Select(a => a.Story).ToList();
                if (stories.Count != 1 || wasStories.Count != 1 || stories[0] != wasStories[0] || !names.Frames.ContainsKey((l.Label, stories[0])))
                {
                    refused.Add($"reversing beam {l.Label} on {stories.Count} stories in one go is not written into the .EDB by the Engine yet");
                    continue;
                }
                found.Add((l.Label, l.Label, stories[0], w.PointI, w.PointJ));
                continue;
            }
            if (stories.Count != 1 && !etabs) continue;
            foreach (var story in stories.Where(st => was.LineOn(l.Label, st) is null))
            {
            var from = was.LineAssigns.Where(b => b.Story == story && now.LineOn(b.Label, story) is null
                    && was.Line(b.Label) is { } o && Level(o) && o.PointI == l.PointJ && o.PointJ == l.PointI && names.Frames.ContainsKey((b.Label, story)))
                .Select(b => b.Label).ToList();
            if (from.Count != 1) continue;
            found.Add((from[0], l.Label, story, l.PointJ, l.PointI));
            }
        }
        return found;
    }

    static (Dictionary<string, string> Lines, Dictionary<string, string> Areas) LabelRenames(StructuralModel was, StructuralModel now)
    {
        Dictionary<string, string> Match<T>(List<T> a, List<T> b, Func<T, string> keyA, Func<T, string> keyB, Func<T, string> label)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            var bs = b.GroupBy(keyB).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => label(g.First()));
            foreach (var g in a.GroupBy(keyA).Where(g => g.Count() == 1))
                if (bs.TryGetValue(g.Key, out var to) && to != label(g.First())) map[label(g.First())] = to;
            return map;
        }
        var lines = Match(was.Lines, now.Lines, l => LineKey(was, l), l => LineKey(now, l), l => l.Label);
        var areas = Match(was.Areas, now.Areas, x => AreaKey(was, x), x => AreaKey(now, x), x => x.Label);
        // An object relabelled that also lost or gained a story in the same save (Auto Relabel All, then a column deleted on
        // one story: every-command test on 00-base 2026-12-06, C13 on three stories became C2 on two and was planned as a
        // second column at plan point 2): among the objects matched by neither label nor full place, one alone on its
        // plan place (kind, ends or corners, story offsets) on both sides, on a story both have, is the same object.
        Dictionary<string, string> ByPlace<T>(List<T> a, List<T> b, Func<T, string> place, Func<T, string> label, Func<StructuralModel, string, HashSet<string>> stories, Dictionary<string, string> found)
        {
            var aLabels = a.Select(label).ToHashSet(StringComparer.Ordinal);
            var bLabels = b.Select(label).ToHashSet(StringComparer.Ordinal);
            // Left on the file's side: a label the Engine no longer has, or one that moved to another object; on the
            // Engine's side: a label the file had not, or one it had for another object, not already taken by a match.
            var freeA = a.Where(x => !found.ContainsKey(label(x)) && (!bLabels.Contains(label(x)) || place(x) != place(b.First(y => label(y) == label(x))))).ToList();
            var freeB = b.Where(y => !found.ContainsValue(label(y)) && (!aLabels.Contains(label(y)) || place(y) != place(a.First(x => label(x) == label(y))))).ToList();
            var bs = freeB.GroupBy(place).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First());
            var all = b.GroupBy(place).ToDictionary(g => g.Key, g => g.Count());
            foreach (var g in freeA.GroupBy(place).Where(g => g.Count() == 1))
            {
                var x = g.First();
                if (all.GetValueOrDefault(g.Key) != 1 || a.Count(o => place(o) == g.Key) != 1 || !bs.TryGetValue(g.Key, out var y) || label(y) == label(x)) continue;
                if (!stories(was, label(x)).Overlaps(stories(now, label(y)))) continue;
                found[label(x)] = label(y);
            }
            return found;
        }
        static string LinePlace(LineObject l) => $"{l.Kind}|{l.PointI}|{l.PointJ}|{l.StoriesBelowI}";
        static string AreaPlace(AreaObject x) => $"{x.Kind}|{string.Join(",", x.PointNames)}|{string.Join(",", x.StoriesBelow)}";
        ByPlace(was.Lines, now.Lines, LinePlace, l => l.Label, (m, label) => m.LineAssigns.Where(x => x.Label == label).Select(x => x.Story).ToHashSet(StringComparer.Ordinal), lines);
        ByPlace(was.Areas, now.Areas, AreaPlace, x => x.Label, (m, label) => m.AreaAssigns.Where(x => x.Label == label).Select(x => x.Story).ToHashSet(StringComparer.Ordinal), areas);
        return (lines, areas);
    }

    /// <summary>The stories the Engine renamed in place: as many stories, each name at its place, the new name not one
    /// the file has.</summary>
    static List<(string From, string To)> StoryRenames(StructuralModel was, StructuralModel now)
    {
        // With several towers each one's stories by themselves: one can have a story more while another's is renamed.
        if (Towers.Several(was) && Towers.Several(now))
            return was.Towers!.Select(t => t.Name).Where(t => now.Towers!.Exists(n => n.Name == t)).SelectMany(t => Renames(was, now, Towers.StoriesOf(was, t), Towers.StoriesOf(now, t))).ToList();
        return Renames(was, now, was.Stories, now.Stories);
    }

    static List<(string From, string To)> Renames(StructuralModel was, StructuralModel now, List<Story> levels, List<Story> then)
    {
        var list = new List<(string, string)>();
        if (then.Count != levels.Count) return list;
        for (var k = 0; k < then.Count; k++)
        {
            var (from, to) = (levels[k].Name, then[k].Name);
            if (from == to) continue;
            if (was.Stories.Any(w => w.Name == to) || now.Stories.Any(n => n.Name == from)) return [];
            list.Add((from, to));
        }
        return list;
    }

    /// <summary>Each grid line the Engine added, moved, re-bubbled or deleted, as the writer's edit; a line with words
    /// the writer does not set (a general or cylindrical line) is named.</summary>
    /// <summary>The kinds of new case the writer makes beyond linear static (Ahmed 2026-12-05, define_load_case in the
    /// every-button test), each as ETABS 23.2 saved it (request 10, C01-C05): nonlinear static from zero with P-Delta or
    /// none, buckling, response spectrum and linear modal history on the model's first modal case. What ETABS's save
    /// did not show (other combinations, arrival times, a modal history on another modal case) is named; FS02-FS06 (2026-12-16) added a second modal case, any modal case and angles for a spectrum, and large displacements.</summary>
    static readonly string[] CaseKinds = ["Nonlinear Static", "Buckling", "Response Spectrum", "Linear Modal History", "Hyperstatic", "Linear Direct History", "Nonlinear Modal History (FNA)", "Nonlinear Direct History"];

    static void CasePlan(StructuralModel was, StructuralModel now, LoadCase c, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var d = AnalysisDefs.ReadCase(c);
        var name = c.Name;
        var what = $"{d.Type} case {name}";
        if (d.Type == "Modal - Eigen" ) // its start is a step of its own (CaseChangePlan)
        {
            var (max, min) = (d.MaxModes, d.MinModes);
            var preset = c.Lines.Any(l => E2kText.Value(l, "INITCOND") is "PRESET");
            Do($"add modal eigen case {name} ({max} to {min} modes)", e =>
            {
                e.AddModalEigenCase(name, max, min, preset);
                // Its own frequency shift, cut-off and tolerance (2027-01-01): a new case had the program's own whatever the Engine said, and the save was refused.
                if (AnalysisDefs.ReadCase(c) is { } own && own is not { EigenShift: 0, EigenCutoff: 0, EigenTolerance: 1e-9 })
                    e.SetCaseModes(name, new Dictionary<string, double> { ["EIGENSHIFTFREQ"] = own.EigenShift, ["EIGENCUTOFF"] = own.EigenCutoff, ["EIGENTOL"] = own.EigenTolerance });
            });
            return;
        }
        if (!CaseKinds.Contains(d.Type)) { No(what); return; }
        if (d.Type == "Hyperstatic")
        {
            // Define > Load Cases > Hyperstatic (request 12, H01): a base case the file has, scale 1, on springs.
            var (baseCase, sf, support) = Hyperstatic(c);
            if (baseCase is null || sf != 1 && now.Target != "safe" || support is not (null or "Springs") && !(support == "Restraints" && now.Target == "safe") || was.LoadCases.All(x => x.Name != baseCase) && now.LoadPatterns.All(p => p.Name != baseCase)
                && now.LoadCases.FindIndex(x => x.Name == baseCase) is var at && (at < 0 || at > now.LoadCases.FindIndex(x => x.Name == name))) // a base made in the same save is written before it (2026-12-30)
            { No($"{what} (base {baseCase ?? "none"}, scale {sf}, {support})"); return; }
            Do($"add hyperstatic case {name} of {baseCase}", e => e.AddHyperstaticCase(name, baseCase, sf, support == "Restraints"));
            return;
        }
        // A nonlinear static case may start from another nonlinear static case (G5a-nl-chain, EdbEdits.CaseStart.cs).
        var start = d.InitialCase;
        // Any other kind's start is a step of its own, as a linear case's is (CaseChangePlan).
        if (start is not null && d.Type == "Nonlinear Static" && ( start == name || now.LoadCases.FirstOrDefault(x => x.Name == start) is not { } from || AnalysisDefs.CaseType(from) != "Nonlinear Static"))
        { No($"{what} starting from {start}"); return; }
        var patterns = d.Loads.Where(l => l.Kind == "pattern").Select(l => (l.Name, l.Factor)).ToList();
        var accels = d.Loads.Where(l => l.Kind == "accel").Select(l => (Direction: l.Name, Function: l.Function ?? "", Scale: l.Factor)).ToList();
        var firstModal = was.LoadCases.FirstOrDefault(x => AnalysisDefs.CaseType(x).StartsWith("Modal", StringComparison.Ordinal))?.Name;
        switch (d.Type)
        {
            case "Nonlinear Static":
                if (accels.Count > 0 || d.Geometric is not ("None" or "P-Delta" or "P-Delta and Large Displacements")) { No($"{what} ({d.Geometric}, {accels.Count} accelerations)"); return; }
                var pDelta = d.Geometric == "P-Delta";
                // P-Delta plus large displacements (FS06, EdbEdits.CaseKinds.cs), from zero or from another case.
                if (d.Geometric != "None" && !pDelta) { var geo = d.Geometric; Do($"add nonlinear static case {name} with {geo}{(start is null ? "" : " starting from " + start)}", e => e.AddNonlinearStaticCase(name, patterns, geo, start)); return; }
                if (start is not null) { Do($"add nonlinear static case {name}{(pDelta ? " with P-Delta" : "")} starting from {start}", e => e.AddNonlinearStaticCase(name, patterns, pDelta, start)); return; }
                // Convert Combos to Nonlinear Cases (request 12, N01): the combination the file has now takes this case alone.
                if (pDelta && now.Combos.FirstOrDefault(x => x.Lines.Where(l => l.Count > 0 && l[0] is "LOADCASE" or "LOADCOMBO").Select(l => string.Join(" ", l.Select(Norm))).SequenceEqual(["LOADCASE " + E2kText.Quote(name) + " SF 1"])) is { } converted)
                {
                    var combo = converted.Name;
                    if (was.Combos.Find(x => x.Name == combo) is { } before && before.Lines.All(l => !l.Contains(E2kText.Quote(name))))
                    {
                        Do($"convert combination {combo} to the nonlinear static case {name}", e => e.ConvertComboToNonlinear(combo, name, patterns));
                        return;
                    }
                    // The combination is new too (the combination plan left it here): first as the linear add of the
                    // patterns' own cases it was, then converted, as ETABS's form does it.
                    if (was.Combos.All(x => x.Name != combo) && patterns.All(p => was.LoadCases.Any(x => x.Name == p.Name)))
                    {
                        var first = patterns.Select(p => (p.Name, false, p.Factor)).ToList();
                        Do($"add combination {combo} and convert it to the nonlinear static case {name}", e => { e.AddCombination(combo, first, false); e.ConvertComboToNonlinear(combo, name, patterns); });
                        return;
                    }
                }
                Do($"add nonlinear static case {name}{(pDelta ? " with P-Delta" : "")}", e => e.AddNonlinearStaticCase(name, patterns, pDelta));
                return;
            case "Buckling":
                if (accels.Count > 0 || patterns.Count == 0) { No(what); return; }
                var modes = d.MaxModes;
                Do($"add buckling case {name} ({modes} modes)", e => e.AddBucklingCase(name, patterns, modes));
                return;
        }
        // A spectrum or time history: a plain one as ETABS's first saves show it, any other with all its values (EdbEdits.CaseRecords.cs).
        if (d.Loads.Count == 0 || d.Loads.Any(l => l.Function is null or "") || d.Type == "Response Spectrum" && patterns.Count > 0) { No($"{what} (a load without a function)"); return; }
        if (EdbEdits.HistoryTypes.ContainsKey(d.Type) && !d.Type.Contains("Direct", StringComparison.Ordinal) || d.Type == "Response Spectrum")
            if (now.LoadCases.FirstOrDefault(x => x.Name == d.ModalCase) is not { } on || !AnalysisDefs.CaseType(on).StartsWith("Modal", StringComparison.Ordinal))
            { No($"{what} on modal case {d.ModalCase}, which the model does not have as a modal case"); return; }
        d = d with { Damping = RowDamping(now, name) ?? d.Damping };
        if (d.Type == "Response Spectrum" && d is { ModalCombo: "CQC", DirCombo: "SRSS" })
        {
            // On any modal case of the model, each acceleration at its angle (FS03, FS04: EdbEdits.CaseKinds.cs).
            var (modal, ecc, damping) = (d.ModalCase, d.Eccentricity, d.Damping);
            var angled = d.Loads.Select(l => (l.Name, l.Function ?? "", l.Factor, l.Angle)).ToList();
            if (modal == firstModal && angled.All(l => l.Angle == 0)) Do($"add response spectrum case {name}", e => e.AddSpectrumCase(name, accels, ecc, damping));
            else Do($"add response spectrum case {name} on {modal}", e => e.AddSpectrumCase(name, angled, ecc, damping, modal));
            return;
        }
        var (steps, size) = (d.Steps, d.StepSize);
        if (d.Type == "Linear Modal History" && d.ModalCase == firstModal && patterns.Count == 0 && d.Damping == 0.05 && d.Loads.All(l => l.Angle == 0 && l.Arrival == 0))
        { Do($"add linear modal history case {name} ({steps} x {N(size)})", e => e.AddModalHistoryCase(name, accels, steps, size)); return; }
        Do($"add {d.Type} case {name}: {CaseSaid(d)}", e => e.AddDynamicCase(name, d));
    }

    /// <summary>A case's meaning as <see cref="AnalysisDefs.ReadCase"/> gives it, as text to compare: the file says a case in
    /// ETABS's own words (C06-all), the Engine in its own.</summary>
    static string Meaning(LoadCase c, double? damping = null)
    {
        if (AnalysisDefs.CaseType(c) == "Hyperstatic") { var (b, sf, support) = Hyperstatic(c); return $"Hyperstatic of {b} x {E2kText.Number(sf)} on {support ?? "Springs"}"; }
        var d = AnalysisDefs.ReadCase(c);
        if (d.Type == "Modal - Ritz") return $"Modal - Ritz from {d.InitialCase ?? "zero"}: {string.Join(", ", RitzLoads(d).Select(l => l.Name))}; {d.MaxModes} to {d.MinModes} modes";
        if (d.Type == StagedCases.Type)
        {
            // A step limit the lines do not give is the program's own.
            string Limit(string key, int own) => c.Lines.Select(l => E2kText.Value(l, key)).FirstOrDefault(v => v is not null) is { } v ? Norm(v) : E2kText.Number(own);
            return $"{d.Type} from {d.InitialCase ?? "zero"}: " + string.Join("; ", c.Lines.Where(l => l.Count > 0 && l[0] is "STAGE" or "RESULTSSAVEDSTAGED").Select(l => string.Join(" ", l.Select(t => t.Equals("\"All\"", StringComparison.OrdinalIgnoreCase) ? "\"All\"" : Norm(t))))) // SAFE 22.7 names the group ALL
                + $"; {Limit("MAXTOTALSTEPS", 200)}, {Limit("MAXNULLSTEPS", 50)}, {Limit("MAXEVENTSPERSTEP", 24)}";
        }
        if (damping is { } dd) d = d with { Damping = dd };
        var loads = string.Join(", ", d.Loads.Select(l => $"{l.Kind} {l.Name} {l.Function} {E2kText.Number(l.Factor)} {E2kText.Number(l.Angle)} {E2kText.Number(l.Arrival)}"));
        var more = d.Type switch
        {
            "Nonlinear Static" => d.Geometric,
            "Buckling" => d.MaxModes.ToString(CultureInfo.InvariantCulture),
            "Response Spectrum" => $"{d.ModalCase} {d.ModalCombo} {d.DirCombo} {E2kText.Number(d.Damping)} {E2kText.Number(d.Eccentricity)}",
            "Linear Direct History" or "Nonlinear Direct History" => $"{d.Steps} {E2kText.Number(d.StepSize)} {E2kText.Number(d.Damping)} {(d.Type[0] == 'N' ? d.Geometric : "")}",
            "Linear Modal History" or "Nonlinear Modal History (FNA)" => $"{d.ModalCase} {d.Steps} {E2kText.Number(d.StepSize)} {E2kText.Number(d.Damping)}",
            _ => "",
        };
        return $"{d.Type} from {d.InitialCase ?? "zero"}: {loads}; {more}";
    }

    /// <summary>The constant modal damping a case's form row gives it (Load Case Data > Modal Damping, the field test's
    /// CPM-RSE: "Load Case Definitions - Damping - Modal", DampType "Constant Damping", ConstDamp), or null.</summary>
    static double? RowDamping(StructuralModel m, string name) =>
        m.DefinitionTables?.FirstOrDefault(t => t.Key.Equals(DampingRows, StringComparison.OrdinalIgnoreCase)).Value?.FirstOrDefault(r => r.GetValueOrDefault("Name") == name) is { } row
            && row.GetValueOrDefault("DampType") is null or "Constant Damping" or "Constant" && E2kText.TryNumber(row.GetValueOrDefault("ConstDamp"), out var v) ? v : null;

    const string DampingRows = "Load Case Definitions - Damping - Modal";

    /// <summary>A new case's own form row the case's lines already say (Load Case Data: Linear Static's preset P-Delta
    /// stiffness and loads, Response Spectrum's loads and options) or that the writer writes with the case (Modal
    /// Damping's constant damping): no change of its own (Ahmed 2026-12-05, the field test's CPM-LS and CPM-RSE).</summary>
    static bool CaseRow(string table, Dictionary<string, string> r, StructuralModel before, StructuralModel target)
    {
        if (r.GetValueOrDefault("Name") is not { } name || target.LoadCases.Find(c => c.Name == name) is not { } lc) return false;
        var isNew = before.LoadCases.All(c => c.Name != name);
        var d = AnalysisDefs.ReadCase(lc);
        bool Num(string key, double want) => !r.TryGetValue(key, out var v) || E2kText.TryNumber(v, out var x) && Math.Abs(x - want) <= 1e-9 * Math.Max(1, Math.Abs(want));
        bool Txt(string key, string want) => !r.TryGetValue(key, out var v) || v.Equals(want, StringComparison.OrdinalIgnoreCase);
        switch (table.ToUpperInvariant())
        {
            case "LOAD CASE DEFINITIONS - LINEAR STATIC":
                return d.Type == "Linear Static" && d.InitialCase is null && Txt("StiffType", "Preset P-Delta") && Txt("LoadType", "Load Pattern")
                    && d.Loads.Any(l => l.Kind == "pattern" && Txt("LoadName", l.Name) && Num("LoadSF", l.Factor));
            // The modes' numbers are on the case's own line, written with it; the rest of the form's row has only what the line means.
            case "MODAL CASE DEFINITIONS - EIGEN":
                return d.Type == "Modal - Eigen" && Txt("Group", "None") && (Txt("StiffType", "P-Delta") || Txt("StiffType", "Preset P-Delta")) && Txt("LoadType", "") // without Advanced its load's name, ratio and correction say nothing
                    && new[] { ("MaxModes", "MAXMODES"), ("MinModes", "MINMODES"), ("FreqShift", "EIGENSHIFTFREQ"), ("CutoffFreq", "EIGENCUTOFF"), ("ConvTol", "EIGENTOL") }
                        .All(x => lc.Lines.Select(l => Number(l, x.Item2)).FirstOrDefault(v => v is not null) is not { } v || Num(x.Item1, v));
            case "LOAD CASE DEFINITIONS - RESPONSE SPECTRUM":
                return d.Type == "Response Spectrum" && Txt("ModalCase", d.ModalCase) && Txt("ModalCombo", d.ModalCombo) && Txt("DirCombo", d.DirCombo) && Num("EccenRatio", d.Eccentricity)
                    && d.Loads.Any(l => l.Kind == "accel" && Txt("LoadName", l.Name) && Txt("Function", l.Function ?? "") && Num("TransAccSF", l.Factor) && Num("Angle", l.Angle));
            case "LOAD CASE DEFINITIONS - DAMPING - MODAL":
                // A new case is written with it; a case the file has holds it already once saved (OfflineEtabs takes the saved cases).
                // Written with a new case, or onto a case the file has (CasePlan, SetCaseModalDamping).
                // A static, modal or buckling case has no modal damping: the form's own 0.05 on it says nothing (every form's OK, 2026-12-30).
                return RowDamping(target, name) is not null && (d.Type == "Response Spectrum" || d.Type.Contains("Static", StringComparison.Ordinal) || d.Type.StartsWith("Modal", StringComparison.Ordinal) || d.Type is "Buckling" or "Hyperstatic");
            default: return false;
        }
    }

    /// <summary>The case or pattern a load case table's row or a notional row is for (Name, or LoadPattern for the notional table).</summary>
    static string RowItem(string table, Dictionary<string, string> r) =>
        (table.Equals(NotionalTable, StringComparison.OrdinalIgnoreCase) ? r.GetValueOrDefault("LoadPattern") : r.GetValueOrDefault("Name")) ?? "";

    /// <summary>In a load case table or the notional table, the names of rows whose case or pattern the model does not have.</summary>
    static List<string> OrphanRows(string table, List<Dictionary<string, string>> rows, StructuralModel target)
    {
        var notional = table.Equals(NotionalTable, StringComparison.OrdinalIgnoreCase);
        if (!notional && !table.StartsWith("Load Case Definitions - ", StringComparison.OrdinalIgnoreCase)) return [];
        return rows.Select(r => RowItem(table, r)).Where(n => n.Length > 0
            && (notional ? target.LoadPatterns.All(p => p.Name != n) : target.LoadCases.All(c => c.Name != n))).Distinct().ToList();
    }

    static string Norm(string word) => !word.StartsWith('"') && double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? E2kText.Number(v) : word;

    static (string? Base, double Scale, string? Support) Hyperstatic(LoadCase c)
    {
        string? V(string key) => c.Lines.Select(l => E2kText.Value(l, key)).FirstOrDefault(v => v is not null);
        return (V("HYPERSTATICCASE") is { } b ? E2kText.Unquote(b) : null, E2kText.TryNumber(V("HYPERSTATICSF"), out var sf) ? sf : 1, V("HYPERSTATICSUPPORT") is { } s ? E2kText.Unquote(s) : null);
    }

    /// <summary>A combination's notes: the Engine's (LoadCombo.Notes), or the NOTES word ETABS 23.2's .e2k puts on its TYPE
    /// line (K05).</summary>
    static string? NotesOf(LoadCombo c) =>
        c.Notes is { Length: > 0 } n ? n : c.Lines.Select(l => E2kText.Value(l, "NOTES")).FirstOrDefault(v => v is { Length: > 0 }) is { } w ? E2kText.Unquote(w) : null;

    /// <summary>The load patterns in the Engine's order when the file's own come in another; null when they do not.</summary>
    static List<string>? PatternOrder(StructuralModel was, StructuralModel now)
    {
        var order = now.LoadPatterns.Select(p => p.Name).Where(n => !n.StartsWith('~')).ToList();
        var there = was.LoadPatterns.Select(p => p.Name).Where(order.Contains).ToList();
        return order.SequenceEqual(there.Concat(order.Where(n => !there.Contains(n)))) ? null : order;
    }

    static void GridPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<string> No, HashSet<string> systemsDone)
    {
        static (string System, string Label, string Dir) Key(GridLine g) => (g.System ?? "", g.Label, g.Direction.ToUpperInvariant());
        static (bool? End, bool? Visible, bool Known) Bubble(GridLine g)
        {
            bool? end = null, visible = null;
            for (var i = 0; i < g.Extra.Count; i++)
            {
                var value = i + 1 < g.Extra.Count ? E2kText.Unquote(g.Extra[i + 1]) : "";
                switch (g.Extra[i])
                {
                    case "VISIBLE": visible = value.Equals("Yes", StringComparison.OrdinalIgnoreCase); i++; break;
                    case "BUBBLELOC": end = value.Equals("End", StringComparison.OrdinalIgnoreCase); i++; break;
                    default: return (null, null, false);
                }
            }
            return (end, visible, true);
        }
        var before = new Dictionary<(string, string, string), GridLine>();
        foreach (var g in was.Grids.Where(g => !systemsDone.Contains(g.System ?? ""))) before.TryAdd(Key(g), g);
        var after = new HashSet<(string, string, string)>();
        foreach (var g in now.Grids.Where(g => !systemsDone.Contains(g.System ?? "")))
        {
            var key = Key(g);
            var (system, label, dir) = key;
            var name = $"grid line {label} ({dir}{(system.Length > 0 ? " of " + system : "")})";
            if (!after.Add(key)) { No($"a second {name}"); continue; }
            var (end, visible, known) = Bubble(g);
            if (!known || dir is not ("X" or "Y" or "R" or "T")) { No(name); continue; }
            var sys = system.Length > 0 ? system : null;
            var at = g.Coordinate;
            if (!before.TryGetValue(key, out var old))
            {
                Do($"add {name} at {N(at)}", e => e.AddGridLine(sys, dir, label, at, end, visible));
                continue;
            }
            if (old.Coordinate != at) Do($"move {name} to {N(at)}", e => e.SetGridOrdinate(sys, dir, label, at));
            var (oldEnd, oldVisible, _) = Bubble(old);
            if (oldEnd != end || oldVisible != visible) Do($"{name}: bubble {(end == true ? "end" : "start")}, {(visible == false ? "hidden" : "shown")}", e => e.SetGridBubble(sys, dir, label, end, visible));
        }
        foreach (var (key, g) in before)
            if (!after.Contains(key))
            {
                var (system, label, dir) = key;
                var sys = system.Length > 0 ? system : null;
                Do($"delete grid line {label} ({dir}{(system.Length > 0 ? " of " + system : "")})", e => e.DeleteGridLine(sys, dir, label));
            }
    }

    /// <summary>The definition the file has that is the Engine's new one but for the given values (a size, a thickness, a
    /// strength), so the copy the writer makes of it differs only by those; the last such, or null.</summary>
    static T? Like<T>(IEnumerable<T> candidates, T wanted, string[] apart) where T : Definition
    {
        string Words(Definition d) => string.Join(" | ", d.Lines.Select(l =>
        {
            var o = new List<string>();
            for (var i = 0; i < l.Count; i++) { if (apart.Contains(l[i]) && i + 1 < l.Count) { i++; continue; } o.Add(l[i]); }
            return string.Join(" ", o);
        }));
        var want = Words(wanted);
        return candidates.LastOrDefault(c => Words(c) == want);
    }

    /// <summary>
    /// The changes to the program's own table rows the Engine keeps beside its text model (StructuralModel.DefinitionTables)
    /// that the .EDB would lose, each by its table and names. A row the text model says in full is no loss: the same
    /// table row comes out of the Engine's text model (EtabsTableRows, ETABS 23.2's own table forms), so the text lines
    /// are what is written and read back (a user-defined function's points, a shell load set, a tendon section). Every
    /// other changed row is named, table by table, in place of one refusal for all (every-button test, 2026-12-05).
    /// </summary>
    /// <summary>A wall auto select list in the text model: SHELLPROP ... AUTOSELECTLIST "Yes" (L13).</summary>
    static bool IsWallAutoSelect(ShellSection s) => s.Get("AUTOSELECTLIST") == "Yes";

    /// <summary>The Engine's strain load on a frame or shell, which ETABS has no place for (SAP2000's own; ETABS 23.2 has
    /// no strain load in its API, tables or menus, request 21 on Ahmed's PC 2026-12-06): no difference in the read-back.</summary>
    static bool StrainLoadLine(string difference)
    {
        const string engine = "only in the Engine: ";
        if (!difference.StartsWith(engine, StringComparison.Ordinal)) return false;
        var t = E2kText.Tokenize(difference[engine.Length..]);
        return t.Count > 0 && t[0] is "LINELOAD" or "AREALOAD" or "SHELLLOAD" && E2kText.Value(t, "TYPE") == "STRAIN";
    }

    public static List<string> TableRowRefusals(StructuralModel before, StructuralModel target, bool safe20 = false)
    {
        var said = new List<string>();
        var (a, b) = (before.DefinitionTables ?? [], target.DefinitionTables ?? []);
        Dictionary<string, List<Dictionary<string, string>>>? fromText = null;
        HashSet<string>? rowLinks = null, rowHinges = null;
        (HashSet<string> Written, Dictionary<string, string> Why)? autoRows = null;
        foreach (var table in a.Keys.Union(b.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(t => t, StringComparer.Ordinal))
        {
            // Another program's own table (SAP2000's or SAFE's, kept while the model was made for it, set_model_program) is
            // not ETABS input: an ETABS model takes none (Ahmed 2026-12-05), so it is no change to the .EDB.
            if (!ProgramOptions.HasDefinitionTable(ProgramOptions.Etabs, table)) continue;
            // SAFE's line and area springs: what its .FDB has no known place for stays beside the file and is said (SafeKept).
            if (target.Target == ProgramOptions.Safe && SafeKept.Own(table)) continue;
            // ETABS keeps a spring's options, colour and notes in its record (EdbSafeValues), and a link or soil profile's spring elsewhere.
            // ETABS itself.
            if (target.Target == ProgramOptions.Etabs && SafeKept.Own(table))
            {
                var springs = SafeKept.SpringRows(target).Where(r => r.Table == table && !EdbSafeValues.SpringRowWritten(r.Row)).ToList();
                var held = SafeKept.SpringRows(before).Where(r => r.Table == table).Select(r => r.Row).ToList();
                foreach (var r in springs.Where(r => Unmatched([r.Row], held).Count > 0))
                    said.Add($"the {table} form's {string.Join(", ", r.Row.Where(kv => kv.Value.Length > 0 && !EdbSafeValues.SpringRowWritten(new Dictionary<string, string> { [kv.Key] = kv.Value })).Select(kv => $"{kv.Key} {kv.Value}"))} of spring {r.Name} is not written into the .EDB by the Engine yet");
                continue;
            }
            // The Engine's own Detailing drawing settings play no part in the analysis (Ahmed 2026-12-05 "ignore detailing
            // sheet setup, it doesn't matter in the analysis"): they stay with the Engine and are no change to the .EDB.
            if (table is DefineTables.SoilProfiles or DefineTables.ColumnFootings || WallAcceptance.Is(table)) continue; // EdbSoil and WallAcceptance write them and read them back
            if (EtabsDetailingTables.IsEngineOnly(table) || PanelObjects.Tables.ContainsKey(table)) continue; // the gauges: EdbSave.Gauges.cs
            var (was, now) = (a.GetValueOrDefault(table) ?? [], b.GetValueOrDefault(table) ?? []);
            var gone = Unmatched(was, now);
            var added = Unmatched(now, was);
            if (gone.Count == 0 && added.Count == 0) continue;
            // Steel preferences and pier overwrites are written from their rows (DesignPrefPlan) and read back field by field.
            if (DesignPrefTable(table) && (b.ContainsKey(table) || WallTable(table))) continue;
            if (safe20 && table.StartsWith(SlabPreferenceTable, StringComparison.OrdinalIgnoreCase) && now is [var all])
            {
                var written = Safe20FactorChanges(before, target).Select(c => SlabPreferenceTable + c.Code + c.Key).ToHashSet();
                var beside = SafeKept.NoPlace(target, table); // kept beside the .FDB and said (SafeKept)
                // What the file holds already stands in both rows (Safe20CodeRows).
                var items = all.Where(kv => !written.Contains(table + kv.Key) && !beside.Contains(kv.Key) && !(was is [var old] && old.TryGetValue(kv.Key, out var held) && SameValue(held, kv.Value))).ToDictionary(kv => kv.Key, kv => kv.Value);
                if (items.Count == 0) continue;
                said.Add($"the {table} item{(items.Count > 1 ? "s" : "")} {string.Join(", ", items.Select(kv => kv.Key + " " + kv.Value))}, which no save of SAFE 20.1 shows, {(items.Count > 1 ? "are" : "is")} not written into the .FDB by the Engine yet");
                continue;
            }
            if (safe20 && table.Equals(CrackingTable, StringComparison.OrdinalIgnoreCase)) continue; // Safe20CrackingPlan says each row
            if (table is SapfireTable or RecoveryTable || !safe20 && table is CrackingTable or HingeModelTable or GraphicsTable) continue; // RunOptionPlan writes or names each item
            if (table == ToleranceTable) { gone = Unmatched(NoInclination(was), NoInclination(now)); added = Unmatched(NoInclination(now), NoInclination(was)); if (gone.Count + added.Count == 0) continue; }
            fromText ??= CsiProMax.CsiTables.EtabsTableRows.Of(target);
            var said1 = fromText.FirstOrDefault(kv => kv.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];
            var shown = added.Where(r => !said1.Any(t => Holds(t, r)))
                // A row taken away is no loss when the text model no longer says it either (the definition went with it).
                .Concat(gone.Where(r => said1.Any(t => Holds(t, r)))).ToList();
            // A code or generated function written as ETABS's own from these rows (CodeFunctions) is in the text model as ETABS words it.
            if (EtabsFunctionRecords.Of(table) is { } coded)
            {
                var functions = FunctionsOf(target);
                shown = shown.Where(r => !(functions.TryGetValue(r.GetValueOrDefault("Name") ?? "", out var f)
                    && ((f.Words.GetValueOrDefault("SPECTYPE") ?? f.Words.GetValueOrDefault("HISTTYPE")) is var type && type == coded.Word
                        // Kept as the points of its curve, which the save says (FunctionPlan).
                        || type == "USER" && f.Points.Count > 0 && EtabsFunctionRecords.Completed(coded, EtabsFunctions.Parameters(target, coded.Table, r["Name"])) is null))).ToList();
            }
            shown = shown.Where(r => !CaseRow(table, r, before, target)).ToList();
            // A user function's rows are written with its FUNCTION lines (FunctionPlan; EdbSave.Fsd.cs).
            shown = shown.Where(r => !UserFunctionRowSaid(table, r, target)).ToList();
            // A wall auto select list sent Cyan is kept Gray8Dark (L13, 2026-12-05); another colour is not captured.
            if (table.Equals("Wall Property Definitions - Auto Select List", StringComparison.OrdinalIgnoreCase))
                shown = shown.Where(r => !(r.GetValueOrDefault("Color") == "Cyan" && said1.Any(t => Holds(t, new Dictionary<string, string>(r) { ["Color"] = "Gray8Dark" })))).ToList();
            // The mass sources' move ratios are in their MASSSOURCE lines now, written with the rest (tonight's E1).
            if (table.Equals(CsiProMax.Lateral.MassSource.Table, StringComparison.OrdinalIgnoreCase)) continue;
            if (table.Equals(StructureExtras.CutTable, StringComparison.OrdinalIgnoreCase)) shown = shown.Where(r => !CutRowSaid(target, r) && !CutNamedByPlan(before, target, r)).ToList();
            // Story splice and colour, a multistory spandrel: named one by one with why (EdbSave.Stories.cs, EdbSave.Labels.cs).
            if ((StoryRowRefusals(table, was, now) ?? SpandrelRowRefusals(table, before, target, was, now)) is { } named) { said.AddRange(named); continue; }
            if (table.Equals(NotionalTable, StringComparison.OrdinalIgnoreCase)) shown = shown.Where(r => !NotionalRowSaid(target, r)).ToList();
            if (FiberHingeTables.ContainsKey(table)) { var fiberHinges = RowFiberHinges(before, target); shown = shown.Where(r => !fiberHinges.Contains(r.GetValueOrDefault("Name") ?? "")).ToList(); }
            if (EdbEdits.HingeDofTables.ContainsKey(table))
            {
                rowHinges ??= RowHinges(before, target);
                shown = shown.Where(r => !rowHinges.Contains(r.GetValueOrDefault("Name") ?? "")).ToList();
            }
            if (EdbEdits.ParametricHingeTables.ContainsKey(table))
            {
                var parametric = RowParametricHinges(before, target);
                shown = shown.Where(r => !parametric.Contains(r.GetValueOrDefault("Name") ?? "")).ToList();
            }
            if (EdbEdits.ForceControlledTables.ContainsKey(table))
            {
                var fc = RowForceControlled(before, target);
                shown = shown.Where(r => !fc.Contains(r.GetValueOrDefault("Name") ?? "")).ToList();
            }
            if (EdbEdits.InteractingHingeTables.ContainsKey(table))
            {
                var interacting = RowInteractingHinges(before, target);
                shown = shown.Where(r => !interacting.Contains(r.GetValueOrDefault("Name") ?? "")).ToList();
            }
            // A layered slab or wall whose rows its lines say in full (written from the lines, LayeredPlan).
            if (LayeredTables.Any(t => t.Main.Equals(table, StringComparison.OrdinalIgnoreCase) || t.Layers.Equals(table, StringComparison.OrdinalIgnoreCase)))
            {
                var layered = RowLayered(target);
                shown = shown.Where(r => !layered.Contains(r.GetValueOrDefault("Name") ?? "")).ToList();
            }
            // A link written from its rows (AddNonlinearLink, AddLinearLinkFromRows with its force acceptance criteria) is
            // proven row by row on the written file.
            if (EtabsLinkTables.IsTypeTable(table) || table.Equals(EtabsLinkTables.AcceptForce, StringComparison.OrdinalIgnoreCase))
            {
                rowLinks ??= RowLinks(before, target);
                // Acceptance criteria only with a linear link (I01 showed them on CPM-LLIN alone).
                var force = table.Equals(EtabsLinkTables.AcceptForce, StringComparison.OrdinalIgnoreCase);
                shown = shown.Where(r => r.GetValueOrDefault("Name") is not { } n || !rowLinks.Contains(n) || force && LinearLinkFromRows(target, n, out _) is null).ToList();
                if (force) { var accepted = AcceptLinks(before, target); shown = shown.Where(r => !accepted.ContainsKey(r.GetValueOrDefault("Name") ?? "")).ToList(); }
            }
            // A code load set by the forms' rows is written as ETABS's own automatic load record (AutoRowPlan).
            var autoWhy = "";
            if (IsAutoRowTable(table))
            {
                autoRows ??= AutoRowsWritten(target);
                shown = shown.Where(r => !autoRows.Value.Written.Contains(r.GetValueOrDefault("Name") ?? "")).ToList();
                autoWhy = string.Join("; ", shown.Select(r => autoRows.Value.Why.GetValueOrDefault(r.GetValueOrDefault("Name") ?? "")).Where(w => w is { Length: > 0 }).Distinct());
            }
            // Design optimization targets written from their rows (EdbSave.Targets.cs, J03 and J04) or named with why.
            if (TargetRefusal(table, before, target) is { } targetWhy) { if (targetWhy.Length > 0) said.Add(targetWhy); continue; }
            // A load case's or notional pattern's row whose case or pattern the model does not have: such rows are written with
            // their case or pattern (CaseRow, NotionalRowSaid), so the missing item is said, not a missing writer. The
            // every-button test 2026-12-06 refused CPM-LS, CPM-RSE and CPM-NOTX's rows after an earlier refusal (CPM-ANGLE)
            // put the file's model back and took the unsaved cases and pattern with it (Ahmed 2026-12-06).
            if (OrphanRows(table, shown, target) is { Count: > 0 } orphans)
            {
                var kind = table.Equals(NotionalTable, StringComparison.OrdinalIgnoreCase) ? "load pattern" : "load case";
                said.Add($"a change to the {table} rows ({string.Join(", ", orphans)}) is not written into the .EDB: the model has no {kind} of that name, so the rows are for nothing (was it made by a change that was not saved?)");
                shown = shown.Where(r => !orphans.Contains(RowItem(table, r))).ToList();
            }
            // The program's own group All is written from its row (AllGroupPlan).
            if (table.Equals(StructureExtras.GroupTable, StringComparison.OrdinalIgnoreCase)) shown = shown.Where(r => r.GetValueOrDefault("Name") != "All").ToList();
            if (shown.Count == 0) continue;
            var names = shown.Select(r => (table.Equals(NotionalTable, StringComparison.OrdinalIgnoreCase) ? r.GetValueOrDefault("LoadPattern") : null) ?? r.GetValueOrDefault("Name") ?? r.Values.FirstOrDefault() ?? "").Where(n => n.Length > 0).Distinct().Take(4).ToList();
            // A hinge whose rows the program would not take either is refused with what is wrong in them, not as a writer still to come.
            foreach (var hinge in names)
                if (HingeWhy(target, table, hinge) is { Length: > 0 } hingeWhy) said.Add($"hinge {hinge} is not written into the .EDB: {hingeWhy}");
            names.RemoveAll(n => HingeWhy(target, table, n) is { Length: > 0 });
            if (names.Count == 0 && shown.All(r => HingeWhy(target, table, r.GetValueOrDefault("Name") ?? "") is { Length: > 0 })) continue;
            var whose = names.Count > 0 ? " (" + string.Join(", ", names) + (autoWhy.Length > 0 ? ": " + autoWhy : "") + ")" : "";
            said.Add(table.StartsWith("Engine - ", StringComparison.Ordinal)
                ? $"a change to the Engine's own {table[9..]} rows{whose}, which the program's file has no place for, is not written into the .EDB by the Engine yet"
                : $"a change to the {table} rows{whose} is not written into the .EDB by the Engine yet");
        }
        // Design > Live Load Reduction Factors and Steel Connection Design preferences are the Engine's forms kept with the
        // model (EtabsDesignTools). No save of ETABS's own shows each choice of them in its record (one save of the code
        // default only, defs H16), so a change is said by name, never dropped silently (0.4.113 run, bugs 7 and 8, Ehab
        // 2026-12-07).
        foreach (var (key, what) in new[] { ("model|LIVE LOAD REDUCTION", "Design > Live Load Reduction Factors"), ("model|STEEL CONNECTION PREFERENCES", "Design > Steel Connection Design preferences") })
        {
            var (k0, k1) = (before.Kept?.GetValueOrDefault(key) ?? [], target.Kept?.GetValueOrDefault(key) ?? []);
            static string Rows(List<Dictionary<string, string>> rows) => string.Join("\n", rows.Select(r => string.Join("|", r.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value))));
            if (Rows(k0) == Rows(k1)) continue;
            // The live load reduction's method and values are written from their RLLF lines (EdbSave.Llrf, tonight's E1-E5);
            // only its Application to Columns choice with the method None is in no save (2026-12-22).
            if (key == LlrfKept)
            {
                if (!k1.Any(r => r.GetValueOrDefault("Row") == "Form"))
                    said.Add($"a change to {what} is not written into the .EDB by the Engine: its rows hold no form row to write");
                else if (k1.Any(r => r.GetValueOrDefault("Row") == "Form" && r.GetValueOrDefault("Columns") is { Length: > 0 } c && c != "Axial Load Only"
                    && r.GetValueOrDefault("Method") is not ("Code" or "User" or "Curves" or "Stories")))
                    said.Add($"{what}' Application to Columns \"All Forces/Components\" with no reduction method is not written into the .EDB by the Engine yet: the program's own saves show it with a method (F1, X05)");
                continue;
            }
            // Every row with a known place is written (EdbSave.Connection.cs); the others are named.
            if (key == ConnectionKept)
            {
                if (ConnectionUnwritten(before, target) is { Count: > 0 } left)
                    said.Add($"{what}: {string.Join("; ", left)} not written into the .EDB by the Engine: no save of ETABS's own shows where the file keeps {(left.Count == 1 ? "it" : "them")}");
                continue;
            }
            said.Add($"a change to {what} is not written into the .EDB by the Engine yet: no save of ETABS's own shows that form's record for it");
        }
        return said;

        static List<Dictionary<string, string>> Unmatched(List<Dictionary<string, string>> from, List<Dictionary<string, string>> other)
        {
            var left = other.Select(Row).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            var list = new List<Dictionary<string, string>>();
            foreach (var r in from)
            {
                var key = Row(r);
                if (left.GetValueOrDefault(key) > 0) left[key]--;
                else list.Add(r);
            }
            return list;
        }
        static string Row(Dictionary<string, string> r) => string.Join("\u0001", r.Where(kv => kv.Value.Length > 0).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));
        // The text model's row says every value the Engine's row gives (numbers by value).
        static bool Holds(Dictionary<string, string> text, Dictionary<string, string> row) =>
            row.All(kv => kv.Value.Length == 0 || kv.Key.Equals("GUID", StringComparison.OrdinalIgnoreCase)
                || text.TryGetValue(kv.Key, out var v) && (v == kv.Value || E2kText.TryNumber(v, out var x) && E2kText.TryNumber(kv.Value, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y))));
    }

    /// <summary>The forms' table rows of every definition and assignment, by name, as one text to compare.</summary>
    /// <summary>A new concrete trapezoid the Engine keeps as its table's row (define_frame_shape: t3, t2, t2b) goes to the
    /// file as ETABS's own line says it (K04: SHAPE "Concrete Trapezoid" D B BB), which the trapezoid writer takes.</summary>
    /// <summary>
    /// The frame section a new section designer section is a Copy to SD Section of (FrameTableShapes.ToSd), or null: its
    /// SDSECTION lines are the header and the one shape line that section makes (FrameTableShapes.SdShapeLine), of its
    /// material. The Engine keeps no name of the source; any section of that material, shape and size gives the same
    /// record (ETABS's copy is the source's record, V03 and V03b), one of the same colour first.
    /// </summary>
    static string? SdCopySource(StructuralModel m, FrameSection f)
    {
        if (f.Shape != "SD Section") return null;
        if (SdColumnSource(m, f) is { } column) return column;
        if (SectionDesigner.Lines(m, f.Name) is not [var header, var shape]) return null;
        if (SameWords(header, FrameTableShapes.SdConcreteHeader)) return SdConcreteSource(m, f, shape);
        if (!SameWords(header, FrameTableShapes.SdHeader)) return null;
        var color = PropertyDefs.FrameExtras(f).GetValueOrDefault("Color");
        return m.FrameSections.Where(c => c.Shape != "SD Section" && c.Material == f.Material && FrameTableShapes.SdShapeLine(c) is { } line && SameWords(line, shape))
            .OrderBy(c => PropertyDefs.FrameExtras(c).GetValueOrDefault("Color") == color ? 0 : 1).FirstOrDefault()?.Name;

        static bool SameWords(List<string> a, List<string> b) => a.Count == b.Count && a.Zip(b).All(p => p.First == p.Second
            || E2kText.TryNumber(p.First, out var x) && E2kText.TryNumber(p.Second, out var y) && x == y);
    }

    /// <summary>A new brace standing straight up from the level below (both ends on one plan spot) is a column in ETABS:
    /// R32 on Ahmed's run copy (2026-12-05) drew D900 vertically and ETABS kept it as column C114 (the lowest free column
    /// label), design orientation column. The Engine's model takes the same change before the plan, so the column path
    /// writes it. Only where nothing else names the brace (loads, carried lines), so a rename loses nothing.</summary>
    static void VerticalBracesAsColumns(StructuralModel before, StructuralModel target)
    {
        foreach (var line in target.Lines.Where(l => l.Kind == LineKind.Brace && l.StoriesBelowI is 0 or 1 && before.Lines.All(b => b.Label != l.Label)).ToList())
        {
            if (target.Point(line.PointI) is not { } pi || target.Point(line.PointJ) is not { } pj || pi.X != pj.X || pi.Y != pj.Y) continue;
            // One story up from the level below (both ends on the level), or inside one story from a point below the level
            // up to one nearer it (a truss template's vertical; R32 itself): kept with its own two plan points there.
            var oneStory = line.StoriesBelowI == 1 && pi.Below == 0 && pj.Below == 0;
            var inStory = line.StoriesBelowI == 0 && pi.Below > pj.Below;
            if (!oneStory && !inStory) continue;
            if (target.LineAssigns.Count(a => a.Label == line.Label) != 1 || target.LineLoads.Any(l => l.Object == line.Label)) continue;
            var quoted = "\"" + line.Label + "\"";
            if (target.Passthrough.Any(r => r.Lines.Any(l => l.Contains(quoted, StringComparison.Ordinal)))) continue;
            var used = target.Lines.Select(l => l.Label).ToHashSet(StringComparer.Ordinal);
            var n = 1;
            while (used.Contains("C" + n)) n++;
            var label = "C" + n;
            foreach (var a in target.LineAssigns.Where(a => a.Label == line.Label)) a.Label = label;
            line.Label = label;
            line.Kind = LineKind.Column;
            if (oneStory) line.PointJ = line.PointI;
        }
    }

    /// <summary>A group holds an object once: ETABS keeps one place per member however often it is put in. The Engine
    /// could list the same member twice (every-button test 2026-12-06: GROUP "Drop" AREA "F57" twice on the run copy,
    /// refused as "not written"); the second line goes.</summary>
    static void OnceInGroups(StructuralModel target)
    {
        foreach (var raw in target.Passthrough.Where(r => r.Heading.Equals("GROUPS", StringComparison.OrdinalIgnoreCase)))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            raw.Lines.RemoveAll(l => Regex.Replace(l.Trim(), @"\s+", " ") is var n && n.StartsWith("GROUP ", StringComparison.Ordinal) && E2kText.Tokenize(n).Count == 5 && !seen.Add(n));
        }
    }

    /// <summary>A pipe's wall is T in ETABS's own line (T02 of the big test: SHAPE "Steel Pipe" D 0.3 T 0.01) and TW in the
    /// Engine's define_frame_shape: the line takes ETABS's word, so the file read back is the Engine's section (every-button
    /// test 2026-12-06, CPM-PIPE refused on the run copy).</summary>
    static void PipeWalls(StructuralModel target)
    {
        foreach (var f in target.FrameSections.Where(f => f.Shape == "Steel Pipe"))
            foreach (var l in f.Lines.Where(l => l.Contains("SHAPE") && !l.Contains("T")))
                for (var i = 0; i + 1 < l.Count; i += 2) if (l[i] == "TW") l[i] = "T";
    }

    /// <summary>A new concrete circle the Engine gave no bars takes the file's own concrete column's, eight in a circle, as
    /// SAFE 20.1's form gives a new one (Ehab's sec-circle.FDB, 2026-12-22), so the file read back is the Engine's section.</summary>
    static void Safe20CircleBars(StructuralModel before, StructuralModel target)
    {
        foreach (var f in target.FrameSections.Where(f => f.Shape == "Concrete Circle" && before.FrameSections.All(b => b.Name != f.Name)).ToList())
        {
            if (DefineTables.Rebar(target, f.Name) is not null || target.Materials.Find(x => x.Name == f.Material) is not { IsConcrete: true }) continue;
            var columns = before.FrameSections.Where(w => w.Shape == "Concrete Rectangular" && DefineTables.Rebar(before, w.Name)?.GetValueOrDefault("TYPE") == "Column").ToList();
            if ((columns.LastOrDefault(w => w.Material == f.Material) ?? columns.LastOrDefault()) is not { } column) continue;
            var words = DefineTables.Rebar(before, column.Name)!.Where(kv => !kv.Key.StartsWith("NUMCONFINEBARS", StringComparison.Ordinal)).ToDictionary(kv => kv.Key, kv => kv.Value);
            words["PATTERN"] = "C-8";
            DefineTables.SetRebar(target, f.Name, words);
        }
    }

    static void TrapezoidLines(StructuralModel before, StructuralModel target)
    {
        const string shape = "Concrete Trapezoid";
        foreach (var f in target.FrameSections.Where(f => f.Shape == shape && before.FrameSections.All(b => b.Name != f.Name || b.Shape != shape)))
        {
            if (f.Tables?.GetValueOrDefault(shape) is not [var row] || f.Lines.Any(l => l.Contains("BB"))) continue;
            double? V(string k) => row.TryGetValue(k, out var t) && E2kText.TryNumber(t, out var v) && v > 0 ? v : null;
            if (V("t3") is not { } d || V("t2") is not { } b || V("t2b") is not { } bb || f.Material.Length == 0) continue;
            var mods = f.Lines.Where(l => l.Count > 0 && PropertyDefs.FrameModifiers.Contains(l[0])).ToList();
            f.Lines = [["MATERIAL", E2kText.Quote(f.Material), "SHAPE", E2kText.Quote(shape), "D", E2kText.Number(d), "B", E2kText.Number(b), "BB", E2kText.Number(bb)], .. mods];
            f.Tables!.Remove(shape);
            if (f.Tables.Count == 0) f.Tables = null;
        }
    }

    /// <summary>
    /// The forms' table rows kept on each definition and object (material, frame section, shell property, joint, frame,
    /// area), by kind|table|name. A frame's slab line releases are written and read back (SetSlabLineRelease).
    /// SAP2000's own object tables (SapObjectTables, kept while the model was made for SAP2000) are not ETABS input
    /// (Ahmed 2026-12-05, "exactly the ETABS input as is"), so they are no change to the .EDB.
    /// </summary>
    static SortedDictionary<string, string> ObjectTables(StructuralModel m)
    {
        var d = new SortedDictionary<string, string>(StringComparer.Ordinal);
        void Add(string kind, string name, Dictionary<string, List<Dictionary<string, string>>>? tables)
        {
            if (tables is null) return;
            foreach (var (table, rows) in tables)
                if (table != SlabDefs.LineReleaseTable && !SapObjectTables.Has(table) && !SapObjectTables.IsNative(table) && !ProgramOptions.SapOwnAssignTables.Contains(table, StringComparer.OrdinalIgnoreCase))
                    d[kind + "|" + table + "|" + name] = System.Text.Json.JsonSerializer.Serialize(rows);
        }
        // Notes and a frame section's colour are written from the rows and read back (EdbSave.DefinitionNotes.cs).
        foreach (var x in m.Materials) Add("material", x.Name, WithoutMaterialValues(x, WithoutNotes("material", x.Tables)));
        foreach (var x in m.FrameSections) Add("frame section", x.Name, WithoutAutoSelect(x, WithoutSafeType(m, x, WithoutSafeShapes(m, x, WithoutComposites(m, x, WithoutNotes("frame section", x.Tables))))));
        foreach (var x in m.ShellSections) Add("shell property", x.Name, WithoutNotes("shell property", x.Tables, x.IsDeck));
        // An object's rows as the .EDB can hold them (AssignRowsView): the ones written from the records (added mass,
        // partial fixity, insertion, a beam's LLRF) are compared there (AssignRowSteps, OverwritesReadBack).
        foreach (var a in m.PointAssigns) Add("joint", a.Point + "@" + a.Story, AssignRowsView(a.Tables));
        foreach (var a in m.LineAssigns) Add("frame", a.Label + "@" + a.Story, AssignRowsView(a.Tables));
        foreach (var a in m.AreaAssigns) Add("area", a.Label + "@" + a.Story, AssignRowsView(a.Tables));
        return d;
    }

    /// <summary>A SAFE concrete section's Section Type (its form's Column or Beam) is no loss when its rebar, which the .FDB
    /// has, says the same: every OK in Frame Section Property Data was refused at the save (2026-12-23).</summary>
    static Dictionary<string, List<Dictionary<string, string>>>? WithoutSafeType(StructuralModel m, FrameSection s, Dictionary<string, List<Dictionary<string, string>>>? tables)
    {
        if (m.Target != ProgramOptions.Safe || tables?.GetValueOrDefault(s.Shape) is not [var row] || row.GetValueOrDefault("DesignType") is not { } type || type != (DefineTables.Rebar(m, s.Name)?.GetValueOrDefault("TYPE") ?? "Column")) return tables;
        var copy = new Dictionary<string, List<Dictionary<string, string>>>(tables, StringComparer.OrdinalIgnoreCase);
        if (row.Count == 1) copy.Remove(s.Shape); else copy[s.Shape] = [row.Where(kv => kv.Key != "DesignType").ToDictionary(kv => kv.Key, kv => kv.Value)];
        return copy.Count > 0 ? copy : null;
    }

    /// <summary>
    /// The changed forms' table rows of definitions and objects that the .EDB would lose, named table by table (every-button
    /// test 2026-12-06: one refusal for all said nothing). A row the text model says in full (the same table's row comes
    /// out of the Engine's text model, EtabsTableRows: an insertion point, output stations, a local axis) is no loss.
    /// </summary>
    public static List<string> ObjectTableRefusals(StructuralModel before, StructuralModel target)
    {
        var (a, b) = (ObjectTables(before), ObjectTables(target));
        Dictionary<string, List<Dictionary<string, string>>>? fromText = null;
        var lost = new SortedDictionary<(string Kind, string Table), List<string>>();
        foreach (var key in a.Keys.Union(b.Keys))
        {
            if (a.GetValueOrDefault(key) == b.GetValueOrDefault(key)) continue;
            var parts = key.Split('|');
            var (kind, table, name) = (parts[0], parts[1], string.Join("|", parts.Skip(2)));
            // A column's bar names taken off (a section made again, a beam now, an area typed): its rebar line says its bars.
            if (kind == "frame section" && table == DefineTables.ColumnReinforcing && !b.ContainsKey(key)) continue;
            var rows = b.TryGetValue(key, out var json) ? System.Text.Json.JsonSerializer.Deserialize<List<Dictionary<string, string>>>(json) ?? [] : [];
            fromText ??= CsiProMax.CsiTables.EtabsTableRows.Of(target);
            // A definition keeps its table by the short name the forms give it ("Concrete Column Reinforcing" of "Frame
            // Section Property Definitions - Concrete Column Reinforcing", DefineTables.ColumnReinforcing): the same table.
            var said = fromText.FirstOrDefault(kv => kv.Key.Equals(table, StringComparison.OrdinalIgnoreCase) || kv.Key.EndsWith(" - " + table, StringComparison.OrdinalIgnoreCase)).Value ?? [];
            // Rows taken away: no loss when the text no longer says them either; rows set: no loss when the text says each.
            var held = rows.Count > 0
                ? rows.All(r => said.Any(t => TextHolds(t, r)))
                : (a.TryGetValue(key, out var was) ? System.Text.Json.JsonSerializer.Deserialize<List<Dictionary<string, string>>>(was) ?? [] : []).All(r => !said.Any(t => TextHolds(t, r)));
            if (held || kind == "frame section" && table == DefineTables.ColumnReinforcing && ColumnBarsSaid(target, name, rows)) continue;
            // A drawn rectangle's form row (its Design Type, Concrete Column) says no more than its SDSECTION lines, which are written.
            if (table == "SD Section" && kind == "frame section" && target.FrameSections.Find(f => f.Name == name) is { } drawn && (SdOneRectangle(target, drawn) is not null || SdDrawnShapes(target, drawn, out _) is not null)
                && rows.All(r => r.All(kv => kv.Key is "Name" or "Material" || kv is { Key: "DesignType", Value: "Concrete Column" }))) continue;
            if (!lost.TryGetValue((kind, table), out var names)) lost[(kind, table)] = names = [];
            names.Add(name);
        }
        return lost.Select(kv => $"a change to the {kv.Key.Table} rows of {kv.Key.Kind} {string.Join(", ", kv.Value.Take(3))}{(kv.Value.Count > 3 ? $" and {kv.Value.Count - 3} more" : "")} is not written into the .EDB by the Engine yet").ToList();
    }

    // The text model's row says every value the Engine's row gives (numbers by value).
    static bool TextHolds(Dictionary<string, string> text, Dictionary<string, string> row) =>
        row.All(kv => kv.Value.Length == 0 || kv.Key.Equals("GUID", StringComparison.OrdinalIgnoreCase)
            || text.TryGetValue(kv.Key, out var v) && (v == kv.Value || E2kText.TryNumber(v, out var x) && E2kText.TryNumber(kv.Value, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y))));

    static readonly string[] FrameModifierKeys = ["AMOD", "A2MOD", "A3MOD", "JMOD", "I2MOD", "I3MOD", "MMOD", "WMOD"];

    // An area's modifiers as the program keeps them (f11, f22, f12, m11, m22, m12, v13, v23, mass, weight).
    static readonly string[] AreaModifierKeys = ["F11MOD", "F22MOD", "F12MOD", "M11MOD", "M22MOD", "M12MOD", "V13MOD", "V23MOD", "MMOD", "WMOD"];

    static List<double> AreaModifiers(List<List<string>> extra) => AreaModifierKeys.Select(k => Number(extra, k) ?? 1).ToList();

    static List<double> FrameModifiers(List<List<string>> extra) => FrameModifierKeys.Select(k => Number(extra, k) ?? 1).ToList();

    /// <summary>A new beam's end offsets of the user's (a copy of a beam that has them: Replicate, 0.4.115 every-option
    /// test), set as on a beam the file has (SetEndOffsets, 133 of series 3); null when it keeps the automatic ones.</summary>
    static (double I, double J, double Rigid)? UserOffsets(LineAssign a) =>
        Number(a.Extra, "LENGTHOFFI") is null && Number(a.Extra, "LENGTHOFFJ") is null && Number(a.Extra, "RIGIDZONE") is null ? null
            : (Number(a.Extra, "LENGTHOFFI") ?? 0, Number(a.Extra, "LENGTHOFFJ") ?? 0, Number(a.Extra, "RIGIDZONE") ?? 0);

    /// <summary>A frame's end offsets as its words give them: lengths of the user's, or in ETABS a rigid zone factor alone with the
    /// automatic lengths (AS1c's B29: RIGIDZONE 0.6).</summary>
    static void EndOffsets(EdbEdits e, string frame, LineAssign a, double i, double j, double rigid)
    {
        if (Number(a.Extra, "LENGTHOFFI") is null && Number(a.Extra, "LENGTHOFFJ") is null && e.KeepsAutomaticRigidZone(frame))
        {
            e.AutomaticEndOffsets(frame);
            e.SetAutomaticRigidZone(frame, rigid);
        }
        else e.SetEndOffsets(frame, i, j, rigid);
    }

    /// <summary>A new frame's output station spacing as the Engine's assignment gives it (MAXSTASPC, in the model's length
    /// unit, which is the file's), when the frame copied had another spacing.</summary>
    static void NewFrameSpacing(EdbEdits e, string frame, double? spacing)
    {
        if (spacing is not { } s || e.MaxStationSpacingOf(frame) is not { } now) return;
        if (Math.Abs(now - s) > 1e-6 * Math.Max(1, Math.Abs(s))) e.SetNewFrameStationSpacing(frame, s);
    }

    static double? Number(List<List<string>> extra, string key) => E2kText.Value(extra.SelectMany(l => l).ToList(), key) is { } v && E2kText.TryNumber(v, out var d) ? d : null;
    static double? Number(List<string> tokens, string key) => E2kText.Value(tokens, key) is { } v && E2kText.TryNumber(v, out var d) ? d : null;
    static string? Text(List<List<string>> extra, string key) => extra.Select(l => E2kText.Value(l, key)).FirstOrDefault(v => v is not null);

    /// <summary>An assignment's words with the given keys and their values left out.</summary>
    /// <summary>Whether two objects' other assignments are the same, whatever their order or lines: the file read back
    /// says a floor's CARDINALPOINT inline, where the Engine's object keeps it on a line of its own (every-option recount
    /// 2026-12-21 on 00-base: after add_dxf_model 3d, every later save was refused for area F4 at Base).</summary>
    static bool SameRest(List<List<string>> was, List<List<string>> now, string key, string[] more)
    {
        var (a, b) = (Rest(was, key, more), Rest(now, key, more));
        if (a == b) return true;
        static List<string>? Pairs(string rest)
        {
            var w = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (w.Length % 2 != 0) return null;
            var pairs = new List<string>();
            for (var i = 0; i < w.Length; i += 2)
            {
                if (w[i].StartsWith('"') || !w[i + 1].StartsWith('"') && !double.TryParse(w[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out _)) return null;
                pairs.Add(w[i] + " " + w[i + 1]);
            }
            pairs.Sort(StringComparer.Ordinal);
            return pairs;
        }
        return Pairs(a) is { } pa && Pairs(b) is { } pb && pa.SequenceEqual(pb);
    }

    static string Rest(List<List<string>> extra, string key, string[] more)
    {
        var words = extra.SelectMany(l => l).ToList();
        var o = new List<string>();
        for (var i = 0; i < words.Count; i++)
        {
            if ((words[i] == key || more.Contains(words[i])) && i + 1 < words.Count) { i++; continue; }
            o.Add(words[i]);
        }
        return string.Join(" ", o);
    }

    static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}
