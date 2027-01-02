using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbModel
{
    internal sealed partial class Writer
    {
        /// <summary>SAFE's file, or ETABS 23.2's, whose section record is SAFE 22.7's.</summary>
        bool TeeFile(Value f) => SafeFile || f.Format is >= 14 and <= 19 && program.Trim().StartsWith("ETABS", StringComparison.OrdinalIgnoreCase); // ETABS itself

        /// <summary>A concrete tee of SAFE's or ETABS's own file (EdbEdits.SafeShapes.cs).</summary>
        bool SafeTee(Value f) => TeeFile(f) && f.Field("Shape")!.Number == EdbEdits.ConcreteTeeShape && MaterialType(I(f, 6)) == 2;

        /// <summary>A concrete L of SAFE's own file (Ehab's safe20-sections-l-tee).</summary>
        bool SafeEll(Value f) => TeeFile(f) && f.Field("Shape")!.Number == EdbEdits.ConcreteLShape && MaterialType(I(f, 6)) == 2;

        // The material number in a filled tube and around an encased shape. ETABS 20.0 to 21.0 (formats 14 and 15) have them as the last eight
        // bytes of a block read as ten numbers and five bytes (CSI's EC 4 example of 20.4, 2027-01-02).
        static byte[] Block(Value f) => [.. f.Items![82].Bytes, .. f.Items.Skip(83).Take(5).Select(b => (byte)b.Number)];
        static long Filled(Value f) => f.Format <= 15 ? BitConverter.ToInt32(Block(f), 5) : I(f, 86);
        static long Encased(Value f) => f.Format <= 15 ? BitConverter.ToInt32(Block(f), 9) : I(f, 87);

        // The web's thickness at its tip, one place later in ETABS 20.0 to 22.0's own record.
        double Tip(Value f) => D(f, !SafeFile && f.Format <= 17 ? 17 : 16);

        /// <summary>What ETABS's own .e2k says after a tee's or L's sizes (TL3 and TL4 of TEEL, 2026-12-23).</summary>
        List<string> EtabsFlangeWords(Value f)
        {
            var (two, three) = EdbEdits.MirrorsOf(f);
            return ["TWB", N(Tip(f)), "IGNOREFLANGEAREA", Q(EdbEdits.FlangeIgnored(f) ? "Yes" : "No"), .. two ? ["MIRROR2", Q("Yes")] : Array.Empty<string>(), .. three ? ["MIRROR3", Q("Yes")] : Array.Empty<string>()];
        }

        /// <summary>The shape and sizes of a SAFE file's Concrete Tee or General section, or null for any other.</summary>
        List<string>? SafeShapeWords(Value f) =>
            SafeTee(f) || SafeEll(f) ? ["SHAPE", Q(SafeTee(f) ? "Concrete Tee" : "Concrete L"), "D", N(D(f, 12)), "B", N(D(f, 13)), "TF", N(D(f, 14)), "TW", N(D(f, 15)), .. SafeFile ? [] : EtabsFlangeWords(f)]
            : TeeFile(f) && f.Field("Shape")!.Number == EdbEdits.GeneralShape ? ["SHAPE", Q("General")] : null;

        /// <summary>A concrete section's automatic rigid zone, in the row its form keeps it in (EdbSave.RigidZone.cs).</summary>
        internal void PutRigidZones(StructuralModel m)
        {
            foreach (var f in Records(s2, 2))
            {
                if (EdbEdits.RigidZoneTick(f) is not { Number: not 0 } || m.FrameSections.Find(x => x.Name == f.Field("Name")!.Text) is not { } section) continue;
                if (!PropertyDefs.FrameExtraFields(section.Shape).Contains("RigidZone")) continue;
                var rows = (section.Tables ??= new(StringComparer.OrdinalIgnoreCase)).TryGetValue(section.Shape, out var had) && had.Count > 0 ? had : section.Tables[section.Shape] = [[]];
                rows[0]["RigidZone"] = "Yes";
            }
        }

        /// <summary>What the text of these sections has no words for, in the rows the Engine's forms keep it in: a General section's values, a tee's web at its tip and Ignore Flange.</summary>
        /// <summary>The file's user hinge properties as ETABS's text has them, and the frames with hinges the text leaves out; null with neither.</summary>
        internal FileHinges? HingesOfFile(Units units)
        {
            if (SafeFile) return null;
            var properties = (s6.Items?.ElementAtOrDefault(11)?.Items ?? []).Where(h => h.Class == "HingeProperty" && h.Field("Name")?.Text is { Length: > 0 } && !EdbEdits.GeneratedHinge(h))
                .Select(h => (h.Field("Name")!.Text!, h.Format == 3 ? EdbHingeText.Lines(n => Material(n) is { Length: > 0 } m ? m : null, h) : null)).ToList();
            var left = frames.Where(f => f.Items is { Count: > EdbEdits.FHinge } i && i[EdbEdits.FHinge].Field("Hinges")?.Items is { Count: > 0 } && EdbEdits.AutoHinges(i[EdbEdits.FHinge]) is null)
                .Select(f => $"frame {LineName(f)} at {Story(f.Field("Story")!.Number)}")
                .Concat(shells4.Where(EdbEdits.HasWallHinges).Select(s => $"wall {AreaName(s)} at {Story(s.Field("Story")!.Number)}")).ToList();
            return properties.Count + left.Count == 0 ? null : new(properties, left, units.Force, units.Length);
        }

        /// <summary>The P-M3 fiber hinges with fibers of their own: those ETABS made for walls, each with its wall, and the user's, with
        /// the wall that uses it or none. Null with neither.</summary>
        internal List<GeneratedHinge>? GeneratedHinges(StructuralModel m)
        {
            if (SafeFile) return null;
            var made = new List<GeneratedHinge>();
            var place = 0;
            foreach (var h in s6.Items?.ElementAtOrDefault(11)?.Items ?? [])
            {
                place++;
                if (!EdbEdits.OwnFibers(h) || h.Field("Name")?.Text is not { Length: > 0 } name) continue;
                List<GeneratedFiber> fibers = [.. h.Field("FiberHinge")!.Field("Fibers")!.Items!.Select(f => new GeneratedFiber(f.Field("Area")!.Double, f.Field("Coord2")!.Double,
                    Material(f.Field("Material")!.Number), Records(s2, 0).ElementAtOrDefault((int)f.Field("Material")!.Number - 1)?.Field("Color")?.Number ?? 0))];
                if (!EdbEdits.GeneratedHinge(h))
                {
                    var used = shells4.FirstOrDefault(s => EdbEdits.UsesHinge(s, place));
                    made.Add(new(name, used is null ? "" : AreaName(used), used?.Field("Name")?.Text ?? "", used is null ? "" : Story(used.Field("Story")!.Number), "", 0, 0, fibers) { User = true, LengthText = EdbHingeText.LengthOf(h) });
                    continue;
                }
                // The wall by its place among the areas; a frame's generated hinge has its frame's. The Length the file keeps
                // with the fibers is the hinge's own, up the wall (3000 for walls of 1000 to 8000, WH2.EDB), so the wall's comes from its joints.
                if (shells4.ElementAtOrDefault((int)h.Items![19].Number - 1) is not { } wall || !EdbEdits.HasWallHinges(wall)) continue;
                // Its name begins with its wall's label (W1H1): another wall's fibers are never shown for this one.
                if (!name.StartsWith(AreaName(wall) + "H", StringComparison.Ordinal)) continue;
                var (area, story) = (AreaName(wall), Story(wall.Field("Story")!.Number));
                if (m.AreaAssigns.Find(a => a.Label == area && a.Story == story)?.Section is not { } section || m.ShellSections.Find(s => s.Name == section)?.Thickness is not { } thickness || CsiProMax.Model.GeneratedHinges.Length(m, area) is not { } length) continue;
                made.Add(new(name, area, wall.Field("Name")?.Text ?? "", story, section, length, thickness, fibers));
            }
            return made.Count > 0 ? made : null;
        }

        /// <summary>What ETABS's text says of the file's definitions and the Engine's model does not: for an exported .e2k only (FileWordsText, 2026-12-31).</summary>
        internal void PutDefinitionWords(StructuralModel m)
        {
            if (SafeFile) return;
            var words = new List<(string Kind, string Name, string Word, string Value)>();
            void Notes(string kind, Value v, Value? notes) { if (Text(notes) is { Length: > 0 } n) words.Add((kind, v.Field("Name")!.Text!, "NOTES", Q(n))); }
            foreach (var v in Records(s2, 0)) Notes("MATERIAL", v, v.Field("Notes"));
            foreach (var v in Records(s2, 8)) Notes("SHELLPROP", v, v.Field("Notes"));
            // The springs' notes (Z20 of NPZ), and a frame's self weight option (Z17), as ETABS 23.2's text has them.
            foreach (var (list, kind) in new[] { ("PointSprings", "POINTSPRING"), ("LineSprings", "LINESPRING"), ("AreaSprings", "AREASPRING") })
                foreach (var v in s2.Field(list)?.Items ?? []) if (v.Items is not null) Notes(kind, v, v.Field("Notes"));
            foreach (var f in s4 is null ? [] : Records(s4, 1))
                if (EdbEdits.SelfWeightOf(f) is var weight and > 0) words.Add(("LINEASSIGN", LineName(f) + "\n" + Story(f.Field("Story")!.Number), "SELFWEIGHTOPTION", Q(AssignTables.SelfWeightOptions[weight])));
            // An Italian steel frame's kw, which ETABS's own overwrite table has no column for and its text has (R04 of NPZ4, 2026-12-31): turned when it was given.
            if (ProgramForms.Code(m, "steel").StartsWith("Italian", StringComparison.Ordinal) && OverwritesOf(SteelOverwrites).First(x => x.Key == ItalianKw) is var kw)
                foreach (var f in s4 is null ? [] : Records(s4, 1))
                    if (EdbEdits.SteelDesignOf(f) is { } steel && kw.Of(steel) is { Double: < 0 } given) words.Add((SteelDataLine, LineName(f) + "\n" + Story(f.Field("Story")!.Number), ItalianKw, N(-given.Double)));
            // A linear direct integration history names a modal case in ETABS's text (E-LDH of AS1a and GP9a, 2026-12-31).
            foreach (var c in Records(s6, 3).Where(c => c.Field("Type")!.Number == 11 && I(c, 9) > 0)) words.Add(("LOADCASE", c.Field("Name")!.Text!, "MODALCASE", Q(Name(cases, I(c, 9)))));
            var bars = new List<(string Name, string Line)>();
            foreach (var f in Records(s2, 2))
            {
                // Field 4 is the notes and field 20 the fillet in ETABS 23.2's own save (CPM-W of D0396-s), which this format is.
                if (f.Format < 18) continue;
                Notes("FRAMESECTION", f, f.Items![4]);
                if (f.Field("Shape")!.Number == 1 && Text(f.Field("FileSection")) is null && D(f, 20) > 0) words.Add(("FRAMESECTION", f.Field("Name")!.Text!, "R", N(D(f, 20))));
                if (f.Field("Shape")!.Number is 62 or 29 or 30 or 41 or 42 or 43 or EdbEdits.ConcreteTeeShape or EdbEdits.ConcreteLShape && f.Field("Concrete") is { Items: not null } c) bars.Add((f.Field("Name")!.Text!, "  " + string.Join("  ", BarWords(f, c))));
            }
            m.WordsOfDefinitions = words.Count > 0 ? words : null;
            m.BarsForText = bars.Count > 0 ? bars : null;
        }

        /// <summary>ETABS's composite column shapes, concrete box, pipe and cross and steel plate by their numbers (EdbEdits.CompositeShapes.cs); null for another. // ETABS itself</summary>
        string? CompositeName(Value f) => SafeFile ? null : f.Field("Shape")!.Number switch
        {
            EdbEdits.FilledTubeShape => "Filled Steel Tube", EdbEdits.FilledPipeShape => "Filled Steel Pipe",
            EdbEdits.EncasedRectangleShape => "Concrete Encasement Rectangle", EdbEdits.EncasedCircleShape => "Concrete Encasement Circle",
            EdbEdits.ConcreteBoxShape when MaterialType(I(f, 6)) == 2 => "Concrete Box", EdbEdits.ConcretePipeShape when MaterialType(I(f, 6)) == 2 => "Concrete Pipe", EdbEdits.ConcreteCrossShape when MaterialType(I(f, 6)) == 2 => "Concrete Cross",
            EdbEdits.SteelPlateShape when MaterialType(I(f, 6)) != 2 => "Steel Plate", _ => null,
        };

        Dictionary<string, string> CompositeRow(Value f)
        {
            var row = new Dictionary<string, string> { ["t3"] = N(D(f, 12)) };
            var shape = f.Field("Shape")!.Number;
            if (shape is EdbEdits.ConcreteBoxShape or EdbEdits.ConcreteCrossShape or EdbEdits.SteelPlateShape) row["t2"] = N(D(f, 13));
            if (shape is EdbEdits.ConcreteBoxShape or EdbEdits.ConcreteCrossShape) row["tf"] = N(D(f, 14));
            if (shape is EdbEdits.ConcreteBoxShape or EdbEdits.ConcreteCrossShape or EdbEdits.ConcretePipeShape) row["tw"] = N(D(f, 15));
            if (shape >= EdbEdits.ConcreteBoxShape) return row;
            if (shape is EdbEdits.FilledTubeShape or EdbEdits.EncasedRectangleShape) row["t2"] = N(D(f, 13));
            if (shape is EdbEdits.FilledTubeShape) row["tf"] = N(D(f, 14));
            if (shape is EdbEdits.FilledTubeShape or EdbEdits.FilledPipeShape) { row["tw"] = N(D(f, 15)); row["FillMat"] = Material(Filled(f)); }
            else
            {
                row["EmbedISect"] = Name(frameSections, (f.Field("Polygons")?.Items ?? []).Select(x => x.Items is { Count: > 8 } ? I(x, 8) : 0).FirstOrDefault(x => x > 0));
                row["EncaseMat"] = Material(Encased(f));
            }
            if (shape is EdbEdits.FilledTubeShape && D(f, 20) != 0) row["CornerRad"] = N(D(f, 20));
            return row;
        }

        /// <summary>ETABS's other shapes, by the numbers its own have in NPZ9 (2026-12-31); null for another. Until then they read as "Shape23" with a depth and a width, which ETABS's import does not know. // ETABS itself</summary>
        string? MadeName(Value f) => SafeFile ? null : f.Field("Shape")!.Number switch
        {
            EdbEdits.JoistShape => "Standard Joist Section", EdbEdits.CoverPlatedShape => "BU I Cover Plate", EdbEdits.CastellatedShape => "Steel Castellated", EdbEdits.CellularShape => "Steel Cellular", EdbEdits.CustomJoistShape => "Custom Steel Joist",
            EdbEdits.ColdFormedCShape => "Cold Formed C", EdbEdits.ColdFormedZShape => "Cold Formed Z", EdbEdits.ColdFormedHatShape => "Cold Formed Hat",
            EdbEdits.PrecastIShape when f.Field("JoistSpans")?.Items is { Count: 10 } => "Precast I", EdbEdits.RestrainedBraceShape => "Buckling Restrained Brace", EdbEdits.CompositeWallShape => "Composite Shear Wall", _ => null,
        };

        static readonly string[] PrecastSizes = ["B1", "B2", "B3", "B4", "D1", "D2", "D3", "D4", "D5", "D6"];

        /// <summary>What ETABS's .e2k says of one on its own line.</summary>
        IEnumerable<string> MadeWords(Value f) => f.Field("Shape")!.Number switch
        {
            EdbEdits.JoistShape => ["JOISTSHAPE", Q("USER")],
            EdbEdits.ColdFormedCShape or EdbEdits.ColdFormedHatShape => ["D", N(D(f, 12)), "B", N(D(f, 13)), "T", N(D(f, 15)), "RAD", N(D(f, 21)), "LIP", N(D(f, 22))],
            EdbEdits.ColdFormedZShape => ["D", N(D(f, 12)), "B", N(D(f, 13)), "T", N(D(f, 15)), "RAD", N(D(f, 21)), "LIP", N(D(f, 22)), "ANG", N(D(f, 23))],
            EdbEdits.PrecastIShape => PrecastSizes.SelectMany((k, i) => new[] { k, N(f.Field("JoistSpans")!.Items![i].Double) }),
            EdbEdits.RestrainedBraceShape => ["D", N(D(f, 12)), "B", N(D(f, 13))],
            _ => [],
        };

        /// <summary>The values of its form.</summary>
        Dictionary<string, string> MadeRow(Value f)
        {
            var row = new Dictionary<string, string>();
            string Of(Value? place) => Name(frameSections, place?.Number ?? 0);
            switch (f.Field("Shape")!.Number)
            {
                case EdbEdits.CoverPlatedShape:
                    var parts = f.Field("BuiltUpItems")?.Items ?? [];
                    row["ISection"] = Of(parts.FirstOrDefault(p => p.Field("Kind")!.Number == 1)?.Field("Section"));
                    foreach (var (kind, at) in new[] { (2, "TP"), (3, "BP") })
                    {
                        var plate = parts.FirstOrDefault(p => p.Field("Kind")!.Number == kind);
                        row[at == "TP" ? "IsTopPlate" : "IsBotPlate"] = plate is null ? "No" : "Yes";
                        if (plate is null) continue;
                        (row[at + "Material"], row[at + "Width"], row[at + "Thickness"]) = (Material(plate.Field("Material")!.Number), N(plate.Field("Width")!.Double), N(plate.Field("Thickness")!.Double));
                    }
                    break;
                case EdbEdits.CastellatedShape or EdbEdits.CellularShape:
                    (row["TopRootISection"], row["BottomRootISection"], row["HoleSpacing"]) = (Of(f.Field("Roots")!.Items![0]), Of(f.Field("Roots")!.Items![1]), N(D(f, 25)));
                    if (f.Field("Shape")!.Number == EdbEdits.CellularShape) row["HoleDiameter"] = N(D(f, 24)); else (row["HoleWidth"], row["HoleHeight"]) = (N(D(f, 26)), N(D(f, 24)));
                    break;
                case EdbEdits.CustomJoistShape:
                    (row["TopChord"], row["BottomChord"], row["WebMembers"], row["Depth"]) = (Of(f.Field("Roots")!.Items![0]), Of(f.Field("Roots")!.Items![1]), Of(f.Items![85]), N(D(f, 12)));
                    if (f.Field("JoistSpans")?.Items is [{ } panel, { } truss, ..]) (row["PanelWidth"], row["TrussType"]) = (N(panel.Double), truss.Double == 2 ? "Pratt" : "Warren");
                    break;
                case EdbEdits.JoistShape:
                    (row["DesignType"], row["Depth"], row["AnalysisI33"]) = (f.Items is { Count: > 95 } of && of[95].Number == 2 ? "Envelope" : "Standard", N(D(f, 12)), N(D(f, 36)));
                    if (f.Field("JoistSpans")?.Items is [{ } weight, ..]) row["UnitWeight"] = N(weight.Double);
                    if (row["DesignType"] == "Envelope" && f.Field("JoistSpans")?.Items is { Count: 5 } spans) foreach (var (key, i) in new[] { ("MinSpanLen", 1), ("MaxSpanLen", 2), ("MomentCap", 3), ("ShearCap", 4) }) row[key] = N(spans[i].Double);
                    break;
                case EdbEdits.CompositeWallShape:
                    if (f.Field("CompositeWall")?.Items is { Count: > 10 } wall)
                    {
                        (row["Usage"], row["ConcMat"], row["SteelMat"]) = (wall[5].Number == 1 ? "Beam" : "Wall", Material(wall[6].Number), Material(wall[7].Number));
                        foreach (var (key, i) in new[] { ("Lw", 8), ("tsc", 2), ("tpw", 0), ("tpf", 1), ("dtie", 3), ("TieSpacing", 4), ("EAMod", 9), ("EIMod", 10) }) row[key] = N(wall[i].Double);
                    }
                    break;
                case EdbEdits.PrecastIShape:
                    for (var i = 0; i < PrecastSizes.Length; i++) row[PrecastSizes[i]] = N(f.Field("JoistSpans")!.Items![i].Double);
                    break;
                case EdbEdits.RestrainedBraceShape:
                    (row["t3"], row["t2"]) = (N(D(f, 12)), N(D(f, 13)));
                    EdbEdits.ReadBrace(f, row, N);
                    break;
                default:
                    (row["t3"], row["t2"], row["tw"], row["Radius"], row["LipDepth"]) = (N(D(f, 12)), N(D(f, 13)), N(D(f, 15)), N(D(f, 21)), N(D(f, 22)));
                    if (f.Field("Shape")!.Number == EdbEdits.ColdFormedZShape) row["AngleOfLip"] = N(D(f, 23));
                    if (EdbEdits.MirrorsOf(f).Two) row["MirrorAbt2"] = "Yes";
                    break;
            }
            return row;
        }

        internal void PutSafeShapes(StructuralModel m)
        {
            var asMade = new List<FrameSection>();
            foreach (var f in Records(s2, 2))
                if (MadeName(f) is { } made && m.FrameSections.Find(x => x.Name == f.Field("Name")!.Text) is { } section && section.Shape == made)
                {
                    (section.Tables ??= new(StringComparer.OrdinalIgnoreCase))[made] = [MadeRow(f)];
                    asMade.Add(section);
                }
            FrameStandIns.ReadAsMade(m, asMade);
            foreach (var f in Records(s2, 2))
                if (CompositeName(f) is { } composite && m.FrameSections.Find(x => x.Name == f.Field("Name")!.Text) is { } column && column.Shape == composite)
                    (column.Tables ??= new(StringComparer.OrdinalIgnoreCase))[composite] = [CompositeRow(f)];
            foreach (var f in Records(s2, 2))
            {
                if (SafeShapeWords(f) is null || m.FrameSections.Find(x => x.Name == f.Field("Name")!.Text) is not { } section) continue;
                Dictionary<string, string> row = SafeTee(f) || SafeEll(f) ? new[] { ("MirrorAbt2", EdbEdits.MirrorsOf(f).Two ? "Yes" : ""), ("MirrorAbt3", EdbEdits.MirrorsOf(f).Three ? "Yes" : ""), ("twb", Tip(f) == D(f, 15) ? "" : N(Tip(f))), ("IgnoreFlangeArea", EdbEdits.FlangeIgnored(f) ? "Yes" : "") }.Where(x => x.Item2.Length > 0).ToDictionary(x => x.Item1, x => x.Item2)
                    : EdbEdits.GeneralFields.ToDictionary(x => x.Field, x => N(D(f, EdbEdits.SectionAt(f, x.At))));
                if (row.Count > 0) (section.Tables ??= new(StringComparer.OrdinalIgnoreCase))[section.Shape] = [row];
            }
        }
    }
}
