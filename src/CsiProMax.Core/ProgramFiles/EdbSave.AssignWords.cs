using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Assignments an object has already, given other values, by ETABS's own table rows (assign_frame_data, assign_shell_data and
/// assign_joint_data "tables") or by the .e2k's words. The every-option test only gave an object its first one, so the Engine
/// refused most changes of one it had (Ahmed 2026-12-23, "Release once modelling options forms are completed"; the list of single
/// changes on 00-base). A row whose table the .e2k has words for becomes those words, so one step writes both and the file reads
/// back the same: the mesh of a frame, a floor and a wall, a column's splice, the rebar ratio for creep, an area's insertion
/// point, a joint in the floor mesh. Words that say the program's own default (CARDINALPT 10, ANG 0, RIGIDZONE 0) are what the
/// file says by saying nothing.
/// </summary>
public static partial class EdbSave
{
    const string FrameMeshTable = "Frame Assignments - Frame Auto Mesh Options", FrameSpliceTable = "Frame Assignments - Column Splice Overwrites",
        FrameCreepTable = "Frame Assignments - Rebar Ratio For Creep Analysis", AreaInsertionTable = EdbModel.AreaInsertionTable,
        WallMeshTable = "Area Assignments - Wall Auto Mesh Options", FloorMeshTable = EdbModel.FloorMeshTable,
        WallCreepTable = "Area Assignments - Wall Rebar Ratio for Creep Analysis", JointMeshTable = "Joint Assignments - Floor Meshing Option";

    static readonly string[] FrameMeshWords = ["AUTOMESH", "MESHATINTERSECTIONS", "MESHMINSEGMENTS", "MINMESHSEGMENTS"];
    static readonly string[] AreaMeshWords = ["OBJMESHTYPE", "MESHVERT", "MESHHORIZ", "MESHFLOORN1", "MESHFLOORN2", "MESHAT", "MAXMESHSIZE"];

    /// <summary>The words of an object's lines that <paramref name="keys"/> name, each with its value, replaced by <paramref name="now"/>.</summary>
    static void PutWords(List<List<string>> extra, IReadOnlyCollection<string> keys, params string[] now)
    {
        // Words said already stay where they are, so an object nobody changed keeps its lines as they were read.
        if (extra.SelectMany(l => Enumerable.Range(0, Math.Max(0, l.Count - 1)).Where(i => keys.Contains(l[i])).SelectMany(i => new[] { l[i], l[i + 1] })).SequenceEqual(now)) return;
        foreach (var line in extra)
            for (var i = 0; i + 1 < line.Count; i++)
                if (keys.Contains(line[i])) { line.RemoveRange(i, 2); i--; }
        extra.RemoveAll(l => l.Count == 0);
        if (now.Length > 0) extra.Add([.. now]);
    }

    static bool SaysYes(string? v) => (v ?? "").Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The model's assignments as a save compares them: the forms' rows as the .e2k's words, and no row that says only what an
    /// object with none has (Auto Edge Constraint Yes, no stiffness transform). An assignment set to the value the file has
    /// already is then the same model, with nothing to save; it was refused as a change with no place (RC-PN, 2026-12-24).
    /// </summary>
    public static void PlainAssigns(StructuralModel m)
    {
        AssignRowsToText(m);
        foreach (var a in m.LineAssigns.Cast<Assign>().Concat(m.AreaAssigns))
        {
            foreach (var t in EdbModel.RecordTables) if (a.Tables?.ContainsKey(t) == true && EdbModel.MeaningOf(a, t).Count == 0) a.Tables.Remove(t);
            if (a.Tables is { Count: 0 }) a.Tables = null;
        }
    }

    /// <summary>The rows the .e2k has words for, as those words, and the default words left out (see the class).</summary>
    static void AssignRowsToText(StructuralModel m)
    {
        foreach (var a in m.LineAssigns)
        {
            if (Number(a.Extra, "CARDINALPT") == 10) PutWords(a.Extra, ["CARDINALPT"]);
            if (Number(a.Extra, "RIGIDZONE") == 0) PutWords(a.Extra, ["RIGIDZONE"]);
            if (Number(a.Extra, "ANG") == 0) PutWords(a.Extra, ["ANG"]);
            // Releases given by the row: the ends it says Yes to, and an end it gives a spring and says nothing of, which is
            // released into that spring (ETABS's form ticks the release before it takes a stiffness).
            if (a.Tables?.FirstOrDefault(t => t.Key.Equals(AssignTables.PartialFixity, StringComparison.OrdinalIgnoreCase)).Value is [var fixity])
            {
                string[] ends = ["PI", "PJ", "V2I", "V2J", "V3I", "V3J", "TI", "TJ", "M2I", "M2J", "M3I", "M3J"];
                var said = ends.Where(k => fixity.GetValueOrDefault(k) is { Length: > 0 }).ToList();
                var free = ((Text(a.Extra, "RELEASE") ?? "") is var held && held.Equals("PINNED", StringComparison.OrdinalIgnoreCase) ? "M2I M2J M3I M3J" : held).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var k in said) if (SaysYes(fixity[k])) free.Add(k); else free.Remove(k);
                foreach (var k in ends.Except(said)) if (Value(fixity, k + "Spring", out var spring) && spring != 0) free.Add(k);
                var wanted = string.Join(" ", ends.Where(free.Contains));
                if (free.IsSubsetOf(ends) && ReleaseMasks(wanted) is { } masks && (ReleaseMasks(Text(a.Extra, "RELEASE") ?? "") is not { } had || !had.SequenceEqual(masks))) PutWords(a.Extra, ["RELEASE"], free.Count == 0 ? [] : ["RELEASE", E2kText.Quote(wanted)]);
            }
            // The insertion point's row: the point and the stiffness transform are the .e2k's words, the mirrors and offsets stay rows. Offsets
            // that are not 0 say their own system, so the word for a local system of zeros goes.
            if (a.Tables?.FirstOrDefault(t => t.Key.Equals(AssignTables.Insertion, StringComparison.OrdinalIgnoreCase)).Value is [var insertion])
            {
                if (insertion.GetValueOrDefault("NoTransform") is { Length: > 0 } no) PutWords(a.Extra, ["TRANSFORMSTIFF"], SaysYes(no) ? [] : ["TRANSFORMSTIFF", "\"Yes\""]);
                if (EdbEdits.OffsetNames.Any(k => Value(insertion, k, out var o) && o != 0)) PutWords(a.Extra, ["OFFSETSYS"]);
            }
            Take(a, FrameSpliceTable, row =>
            {
                var option = row.GetValueOrDefault("SpliceOpt") ?? "";
                if (option.StartsWith("User", StringComparison.OrdinalIgnoreCase) && Value(row, "SpliceHt", out var height)) PutWords(a.Extra, ["COLSPLICEOVERWRITE", "COLSPLICEHEIGHT"], "COLSPLICEOVERWRITE", "\"At Height\"", "COLSPLICEHEIGHT", E2kText.Number(height));
                else if (option.StartsWith("No", StringComparison.OrdinalIgnoreCase)) PutWords(a.Extra, ["COLSPLICEOVERWRITE", "COLSPLICEHEIGHT"], "COLSPLICEOVERWRITE", "\"None\"");
                else if (option.StartsWith("From", StringComparison.OrdinalIgnoreCase)) PutWords(a.Extra, ["COLSPLICEOVERWRITE", "COLSPLICEHEIGHT"]);
                else return false;
                return true;
            });
            // A model an earlier version saved has the floor meshing option as a row.
            if (a.Tables?.ContainsKey(AssignTables.FrameInMesh) == true) AssignTables.SetFloorMesh(a, AssignTables.InFloorMesh(a));
            Take(a, FrameCreepTable, row => Creep(a, row, "RebarOpt"));
            Take(a, AssignTables.Nonprismatic, row =>
            {
                if (!Value(row, "ClearLength", out var clear) || !Value(row, "RelDist", out var start)) return false;
                PutWords(a.Extra, AssignTables.NonprismaticWords, "NPCLEARLENGTH", E2kText.Number(clear), "NPSTARTRD", E2kText.Number(start));
                return true;
            });
            Take(a, FrameMeshTable, row =>
            {
                if (!SaysYes(row.GetValueOrDefault("AutoMesh"))) { PutWords(a.Extra, FrameMeshWords); return true; }
                var words = new List<string> { "AUTOMESH", "\"YES\"", "MESHATINTERSECTIONS", "\"YES\"" };
                if (SaysYes(row.GetValueOrDefault("MinNumber")))
                {
                    if (!Value(row, "NumSegments", out var pieces) || pieces < 1 || pieces != Math.Floor(pieces)) return false;
                    words.AddRange(["MESHMINSEGMENTS", "\"YES\"", "MINMESHSEGMENTS", E2kText.Number(pieces)]);
                }
                PutWords(a.Extra, FrameMeshWords, [.. words]);
                // What the words do not say stays as the row, compared by its meaning (EdbModel.MeaningOf).
                return EdbModel.MeaningOf(EdbModel.FrameMeshTable, row).Count == 0;
            });
        }
        foreach (var a in m.AreaAssigns)
        {
            var kind = m.Areas.Find(x => x.Label == a.Label)?.Kind;
            if (Number(a.Extra, "ANG") == 0) PutWords(a.Extra, ["ANG"]);
            if (a.Tables?.FirstOrDefault(t => t.Key.Equals(AreaInsertionTable, StringComparison.OrdinalIgnoreCase)) is { Key: { } at, Value: { } corners })
            {
                var point = corners.Select(r => (r.GetValueOrDefault("CardinalPt") ?? "").ToUpperInvariant()).FirstOrDefault(p => p.Length > 0);
                var transform = corners.Select(r => r.GetValueOrDefault("Transform")).FirstOrDefault(t => t is { Length: > 0 });
                if (point is null or "TOP" or "MIDDLE" or "BOTTOM")
                {
                    if (point is not null || transform is not null)
                        PutWords(a.Extra, ["CARDINALPOINT", "TRANSFORMSTIFFNESSFOROFFSETS"], "CARDINALPOINT", E2kText.Quote(point ?? Text(a.Extra, "CARDINALPOINT") ?? "MIDDLE"),
                            "TRANSFORMSTIFFNESSFOROFFSETS", E2kText.Quote(SaysYes(transform ?? Text(a.Extra, "TRANSFORMSTIFFNESSFOROFFSETS")) ? "Yes" : "No"));
                    // What is left are the joint offsets, a row a corner.
                    if (!corners.Any(r => EdbModel.OffsetKeys.Any(k => Value(r, k, out var o) && o != 0))) { a.Tables.Remove(at); if (a.Tables.Count == 0) a.Tables = null; }
                }
            }
            if (kind == AreaKind.Wall)
            {
                Take(a, WallCreepTable, row => Creep(a, row, "RebarOption"));
                Take(a, WallMeshTable, row =>
                {
                    var option = row.GetValueOrDefault("MeshOption") ?? "";
                    if (option.StartsWith("Default", StringComparison.OrdinalIgnoreCase)) PutWords(a.Extra, AreaMeshWords, "OBJMESHTYPE", "\"DEFAULT\"");
                    else if (option.StartsWith("Auto", StringComparison.OrdinalIgnoreCase)) PutWords(a.Extra, AreaMeshWords, "OBJMESHTYPE", "\"AUTOMESH\"");
                    else if (Value(row, "Nv", out var nv) && Value(row, "Nh", out var nh) && nv >= 1 && nh >= 1) PutWords(a.Extra, AreaMeshWords, "OBJMESHTYPE", "\"AUTOMESH\"", "MESHVERT", E2kText.Number(nv), "MESHHORIZ", E2kText.Number(nh));
                    else return false;
                    return true;
                });
            }
            else if (kind == AreaKind.Floor) Take(a, FloorMeshTable, row => FloorMeshRow(a, row));
        }
        foreach (var a in m.PointAssigns)
            Take(a, JointMeshTable, row =>
            {
                PutWords(a.Extra, ["INCLUDEINANALYSISMESH"], SaysYes(row.GetValueOrDefault("IncludeInMesh")) ? ["INCLUDEINANALYSISMESH", "\"Yes\""] : []);
                return true;
            });

        // A joint's temperature by the word ETABS writes, which the Engine wrote as TEMP until AS1a showed it (2026-12-23). // ETABS itself
        foreach (var l in m.PointLoads)
            for (var i = 4; i < l.Tokens.Count; i++)
                if (l.Tokens[i] == "TEMP" && E2kText.Value(l.Tokens, "TYPE") == "TEMP") l.Tokens[i] = "T";

        // A load along global Z is kept as gravity with its sign turned: ETABS saved 6.5 along Z as -6.5 GRAV (AS1a's B22 and F12). // ETABS itself
        foreach (var t in m.LineLoads.Select(l => l.Tokens).Concat(m.AreaLoads.Select(l => l.Tokens)))
            if (t.IndexOf("DIR") is >= 0 and var dir && dir + 1 < t.Count && E2kText.Unquote(t[dir + 1]) == "Z")
            {
                t[dir + 1] = "\"GRAV\"";
                for (var i = 0; i + 1 < t.Count; i++)
                    if (t[i] is "FVAL" or "MVAL" or "FSTART" or "FEND" or "MSTART" or "MEND" && E2kText.TryNumber(t[i + 1], out var v)) t[i + 1] = E2kText.Number(-v);
            }

        static bool Creep(Assign a, Dictionary<string, string> row, string key)
        {
            var extra = a is LineAssign l ? l.Extra : ((AreaAssign)a).Extra;
            if (!(row.GetValueOrDefault(key) ?? "").StartsWith("User", StringComparison.OrdinalIgnoreCase)) { PutWords(extra, ["REBARRATIOUSER"]); return true; }
            if (!Value(row, "UserRatio", out var ratio)) return false;
            PutWords(extra, ["REBARRATIOUSER"], "REBARRATIOUSER", E2kText.Number(ratio));
            return true;
        }
        // The words of a floor's mesh, as the reader gives them (EdbObjects, tables-b b1 and ao-1).
        static bool FloorMeshRow(AreaAssign a, Dictionary<string, string> row)
        {
            var option = row.GetValueOrDefault("MeshOption") ?? "";
            // The form's Add Restraints on Edge tick: with the row turned into words it was lost without a word (2026-12-24).
            if (row.GetValueOrDefault("Restraints") is { Length: > 0 } edge) PutWords(a.Extra, ["ADDRESTRAINT"], "ADDRESTRAINT", SaysYes(edge) ? "\"Yes\"" : "\"No\"");
            // No word of the .e2k is known for this one: the row stays (EdbModel.IsRigidMesh).
            if (option.StartsWith("Rigid", StringComparison.OrdinalIgnoreCase)) { PutWords(a.Extra, AreaMeshWords); return false; }
            if (option.StartsWith("Default", StringComparison.OrdinalIgnoreCase)) PutWords(a.Extra, AreaMeshWords, "OBJMESHTYPE", "\"DEFAULT\"");
            else if (option.StartsWith("No", StringComparison.OrdinalIgnoreCase)) PutWords(a.Extra, AreaMeshWords, "OBJMESHTYPE", "\"NOAUTOMESH\"");
            else if (option.StartsWith("Auto", StringComparison.OrdinalIgnoreCase))
            {
                var words = new List<string> { "OBJMESHTYPE", "\"AUTOMESH\"" };
                foreach (var (tick, at) in new[] { ("AtBeams", "BEAMS"), ("AtWalls", "WALLS"), ("AtGrids", "GRIDS") })
                    if (SaysYes(row.GetValueOrDefault(tick))) words.AddRange(["MESHAT", E2kText.Quote(at)]);
                if (SaysYes(row.GetValueOrDefault("Submesh")))
                {
                    if (!Value(row, "SubmeshSize", out var size) || size <= 0) return false;
                    words.AddRange(["MAXMESHSIZE", E2kText.Number(size)]);
                }
                PutWords(a.Extra, AreaMeshWords, [.. words]);
            }
            else if (Value(row, "N1", out var n1) && Value(row, "N2", out var n2) && n1 >= 1 && n2 >= 1) PutWords(a.Extra, AreaMeshWords, "OBJMESHTYPE", "\"MESHN1XN2\"", "MESHFLOORN1", E2kText.Number(n1), "MESHFLOORN2", E2kText.Number(n2));
            else return false;
            return true;
        }
        // One object's row of a table, taken off it once its words say it.
        static void Take(Assign a, string table, Func<Dictionary<string, string>, bool> toWords)
        {
            if (a.Tables?.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)) is not { Key: { } key, Value: [var row] } || !toWords(row)) return;
            a.Tables.Remove(key);
            if (a.Tables.Count == 0) a.Tables = null;
        }
    }

    static readonly string[] FrameWordsWritten = [.. FrameMeshWords, "COLSPLICEOVERWRITE", "COLSPLICEHEIGHT", "REBARRATIOUSER", "TRANSFORMSTIFF", "OFFSETSYS", .. AssignTables.NonprismaticWords, AssignTables.FloorMeshWord, DesignChoices.ProcedureWord];

    /// <summary>A frame's mesh, splice and creep ratio, where its words differ from the file's.</summary>
    static void FrameWordSteps(string label, string unique, List<List<string>> was, List<List<string>> now, Action<string, Action<EdbEdits>> Do)
    {
        if (Words(was, FrameMeshWords) != Words(now, FrameMeshWords))
        {
            var on = SaysYes(Text(now, "AUTOMESH"));
            var least = SaysYes(Text(now, "MESHMINSEGMENTS")) ? (int?)Number(now, "MINMESHSEGMENTS") : null;
            Do($"{label}: auto mesh {(on ? least is { } n ? $"into at least {n}" : "Yes" : "No")}", e => e.SetFrameAutoMesh(unique, on, least));
        }
        if (Text(was, AssignTables.FloorMeshWord) != Text(now, AssignTables.FloorMeshWord))
        {
            bool? include = Text(now, AssignTables.FloorMeshWord) is { } word ? SaysYes(word) : null;
            Do($"{label}: floor mesh {(include is null ? "as the program decides" : include == true ? "included" : "left out")}", e => e.SetFrameInFloorMesh(unique, include));
        }
        if (Text(was, DesignChoices.ProcedureWord) != Text(now, DesignChoices.ProcedureWord))
        {
            var procedure = Text(now, DesignChoices.ProcedureWord);
            Do($"{label}: design procedure {procedure ?? "as the program decides"}", e => e.SetDesignProcedure(unique, procedure));
        }
        // With a first cardinal point the flag is written beside it (SetCardinalPoint).
        if (SaysYes(Text(was, "TRANSFORMSTIFF")) != SaysYes(Text(now, "TRANSFORMSTIFF")) && !(Number(was, "CARDINALPT") is null && Number(now, "CARDINALPT") is not null))
        {
            var on = SaysYes(Text(now, "TRANSFORMSTIFF"));
            Do($"{label}: stiffness {(on ? "" : "not ")}transformed for its offsets", e => e.SetStiffnessTransform(unique, on));
        }
        if (Words(was, ["COLSPLICEOVERWRITE", "COLSPLICEHEIGHT"]) != Words(now, ["COLSPLICEOVERWRITE", "COLSPLICEHEIGHT"]))
        {
            var (option, height) = (Text(now, "COLSPLICEOVERWRITE"), Number(now, "COLSPLICEHEIGHT") ?? 0);
            Do($"{label}: column splice {(option is null ? "from the story data" : option == "None" ? "None" : $"at {N(height)}")}", e =>
            {
                if (option == "At Height") e.SetColumnSplice(unique, height); else e.SetColumnSpliceOption(unique, option is null ? 1 : 2);
            });
        }
        if (Words(was, AssignTables.NonprismaticWords) != Words(now, AssignTables.NonprismaticWords))
        {
            var (clear, start) = (Number(now, "NPCLEARLENGTH"), Number(now, "NPSTARTRD") ?? 0);
            Do($"{label}: nonprismatic parameters {(clear is null ? "the default" : $"{N(clear.Value)} long, from {N(start)}")}", e => e.SetNonprismaticParameters(unique, clear, start));
        }
        if (Number(was, "REBARRATIOUSER") != Number(now, "REBARRATIOUSER"))
        {
            var ratio = Number(now, "REBARRATIOUSER");
            Do($"{label}: rebar ratio for creep {(ratio is { } r ? N(r) : "from its section")}", e => { if (ratio is { } given) e.SetColumnCreepRebarRatio(unique, given); else e.NoCreepRebarRatio(unique, true); });
        }
    }

    static readonly string[] AreaWordsWritten = [.. AreaMeshWords, "CARDINALPOINT", "TRANSFORMSTIFFNESSFOROFFSETS", "REBARRATIOUSER", "SPANDREL", "ADDRESTRAINT"];

    /// <summary>An area's mesh, insertion point, creep ratio and spandrel label, where its words differ from the file's.</summary>
    static void AreaWordSteps(string label, string unique, bool wall, List<List<string>> was, List<List<string>> now, Action<string, Action<EdbEdits>> Do, Action<string, Action<EdbEdits>> Late, Action<string> No, bool rigidMesh = false)
    {
        // An area of ours that does not say is as the file has it.
        if (Text(now, "ADDRESTRAINT") is { } edge && SaysYes(edge) != SaysYes(Text(was, "ADDRESTRAINT")))
            Do($"{label}: restraints added on its edges {(SaysYes(edge) ? "Yes" : "No")}", e => { if (wall) e.SetWallEdgeRestraints(unique, SaysYes(edge)); else e.SetFloorEdgeRestraints(unique, SaysYes(edge)); });
        if (!rigidMesh && Words(was, AreaMeshWords) != Words(now, AreaMeshWords))
        {
            var type = Text(now, "OBJMESHTYPE");
            var (v, h, n1, n2) = (Number(now, "MESHVERT"), Number(now, "MESHHORIZ"), Number(now, "MESHFLOORN1"), Number(now, "MESHFLOORN2"));
            if (wall) Do($"{label}: wall mesh {(v is null ? type ?? "DEFAULT" : $"{N(v.Value)} x {N(h ?? 1)}")}", e => e.ChangeWallMesh(unique, type, (int?)v, (int?)h));
            else if (type is null or "DEFAULT" or "NOAUTOMESH" or "MESHN1XN2" && Text(now, "MESHAT") is null)
                Do($"{label}: floor mesh {(n1 is null ? type ?? "DEFAULT" : $"{N(n1.Value)} x {N(n2 ?? 1)}")}", e => { if (n1 is { } a) e.SetFloorMeshPieces(unique, (int)a, (int)(n2 ?? 1)); else e.ChangeFloorMeshType(unique, type ?? "DEFAULT"); });
            else if (type == "AUTOMESH" && Words(now, ["MESHAT"]) is var at)
                Do($"{label}: floor mesh cut {Words(now, ["MESHAT", "MAXMESHSIZE"])}", e => e.SetFloorMeshCut(unique, at.Contains("BEAMS"), at.Contains("WALLS"), at.Contains("GRIDS"), Number(now, "MAXMESHSIZE")));
            else No($"{label}: floor mesh {Words(now, AreaMeshWords)}");
        }
        static (string Point, bool Transform) Insertion(List<List<string>> x) => ((Text(x, "CARDINALPOINT") ?? "MIDDLE").ToUpperInvariant(), SaysYes(Text(x, "TRANSFORMSTIFFNESSFOROFFSETS")));
        if (Insertion(was) != Insertion(now))
        {
            var (point, transform) = Insertion(now);
            if (Array.IndexOf(["BOTTOM", "MIDDLE", "TOP"], point) is >= 0 and var place) Do($"{label}: insertion point {point}{(transform ? ", stiffness transformed" : "")}", e => e.SetAreaInsertion(unique, place - 1, transform));
            else No($"{label}: insertion point {point}");
        }
        if (Number(was, "REBARRATIOUSER") != Number(now, "REBARRATIOUSER"))
        {
            var ratio = Number(now, "REBARRATIOUSER");
            Do($"{label}: rebar ratio for creep {(ratio is { } r ? N(r) : "the default")}", e => { if (ratio is { } given) e.SetWallCreepRebarRatio(unique, given); else e.NoCreepRebarRatio(unique, false); });
        }
        if (Text(was, "SPANDREL") != Text(now, "SPANDREL"))
        {
            var spandrel = Text(now, "SPANDREL") ?? "";
            Late($"{label}: spandrel {(spandrel.Length > 0 ? spandrel : "none")}", e => e.SetAreaSpandrel(unique, spandrel));
        }
    }

    /// <summary>The named words of an object's lines with their values, in the order of the names, to compare.</summary>
    static string Words(List<List<string>> extra, IReadOnlyList<string> keys) =>
        string.Join(" ", keys.SelectMany(k => extra.SelectMany(l => l.Select((w, i) => (w, i)).Where(x => x.w == k && x.i + 1 < l.Count).Select(x => k + " " + (E2kText.TryNumber(l[x.i + 1], out var d) ? N(d) : E2kText.Unquote(l[x.i + 1]).ToUpperInvariant())))));
}
