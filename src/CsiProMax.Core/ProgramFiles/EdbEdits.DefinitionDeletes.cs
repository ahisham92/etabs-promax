using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Deleting a definition (material, frame section, slab or wall property, load pattern, load case, combination) in
/// the .EDB without the program (Ahmed 2026-12-05: every button of the Engine writes the .EDB, the big test on his
/// run copy refused deleting shell property CPM-S170). Objects and other definitions name a definition by its place in
/// its list, counted from 1, so taking one out of the end of its list changes no other record: the file is then the
/// file before the definition was added, byte for byte (the tests add one and delete it again). A definition in the
/// middle of its list renumbers every later one everywhere it is named: that is written where ETABS 23.2's own save
/// of such a delete has been read (every kind, PC 2026-12-05, samples/deletes D4, D7b, E1-E4, each under the conditions it showed), and
/// refused by name for the rest rather than written wrong.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Deletes a material no frame section or slab/wall property uses.</summary>
    public void DeleteMaterial(string name)
    {
        var list = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "material");
        // Where the reader finds a material named (EdbModel): a frame section's field 6 and its concrete bars' fields 1
        // and 2, a slab or wall property's field 3 and its deck's field 5, a tendon's material.
        foreach (var f in Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? [])
            if (f.Items is { Count: > 6 } fi && fi[6].Number == at
                || f.Field("Concrete")?.Items is { Count: > 2 } bars && (bars[1].Number == at || bars[2].Number == at))
                throw Refused($"deleting material {name}, which frame section {f.Field("Name")?.Text} uses");
            else if (InnerMaterials(f).Any(v => v.Number == at)) throw Refused($"deleting material {name}, which composite column section {f.Field("Name")?.Text} is filled or encased with");
        foreach (var s in Model.Section(PropertiesSection).Field("Shells")?.Items ?? [])
            if (s.Items is { Count: > 3 } si && si[3].Number == at || s.Field("Deck")?.Items is { Count: > 5 } deck && deck[5].Number == at)
                throw Refused($"deleting material {name}, which slab or wall property {s.Field("Name")?.Text} uses");
        foreach (var sd in Model.Section(PropertiesSection).Field("SDSections")?.Items ?? [])
            if (SdMaterialPlaces(sd).Any(v => v.Number == at)) throw Refused($"deleting material {name}, which a shape of section designer section {sd.Field("Name")?.Text} is of");
        foreach (var t in ItemsAt(PropertiesSection, 7))
            if (t.Field("Material")?.Number == at) throw Refused($"deleting material {name}, which tendon {t.Field("Name")?.Text} uses");
        // The layers of a layered slab or wall name theirs by place too (Z25 of NPZ, 2026-12-31: one deleted before it, ETABS wrote 5 for 6).
        var layers = (Model.Section(PropertiesSection).Field("Shells")?.Items ?? []).Where(s => s.Items is { Count: > 6 } si && si[6].Number == LayeredModel)
            .SelectMany(s => (s.Field("Layers")?.Items ?? []).Select(l => (Name: s.Field("Name")?.Text, Place: l.Field("Material")))).Where(l => l.Place is not null).ToList();
        if (layers.Find(l => l.Place!.Number == at) is { Place: not null } layer) throw Refused($"deleting material {name}, which a layer of slab or wall property {layer.Name} is of");
        if (ConnectionMaterials(Model).Any(p => p.Text == name)) throw Refused($"deleting material {name}, which the steel connection design uses");
        // A wall with hinges names its bars' materials by place, and so do the fibers ETABS made for it (WALLHINGE of 2026-12-31).
        if (WallsWithHinges(1).FirstOrDefault() is { } hinged) throw Refused($"deleting material {name} while wall {hinged} has hinges: no save shows what ETABS does with their fibers");
        var fibers = ItemsAt(LoadsSection, HingePropertyList).SelectMany(h => (h.Field("FiberHinge")?.Field("Fibers")?.Items ?? []).Select(f => (Name: h.Field("Name")?.Text, Place: f.Field("Material")!))).ToList();
        if (fibers.Find(f => f.Place.Number == at) is { Place: not null } fiber) throw Refused($"deleting material {name}, which a fiber of hinge property {fiber.Name} is of");
        // A composite wall names its concrete and its plates' steel by place too (fields 6 and 7 of its CompositeWallData): one
        // that comes later in the list comes down one with it (every option on the run copy, Ahmed 2026-12-23).
        var walls = (Model.Section(PropertiesSection).Field("Shells")?.Items ?? [])
            .Where(s => s.Items is { Count: > 6 } si && si[CompositeModelField].Number == CompositeModel && s.Field("CompositeWall") is { Class: "CompositeWallData", Items.Count: 11 }).ToList();
        if (walls.Find(s => s.Field("CompositeWall")!.Items![6].Number == at || s.Field("CompositeWall")!.Items![7].Number == at) is { } wall)
            throw Refused($"deleting material {name}, which composite wall {wall.Field("Name")?.Text} uses");
        var later = walls.SelectMany(s => new[] { s.Field("CompositeWall")!.Items![6], s.Field("CompositeWall")!.Items![7] }).Where(v => v.Number > at).ToList();
        later.AddRange(fibers.Select(f => f.Place).Where(v => v.Number > at));
        // Before the end of the list: E1 of 2026-12-05 (ETABS 23.2 deleting M1 of M1, M2) took the record out and changed
        // nothing else, with nothing naming M2. RN3 of 2026-12-23 deleted RN-MA before RN-MB, the material of a section a column
        // has: the section's material and that of its outline came down one, nothing else changed. RN9 the same day did it with
        // RN-MB the material of a slab in use: the slab's came down one (a wall is in the same list, its material at the same
        // place). The other places a material is named by come down the same way, not seen in a save.
        var seen = new List<Value>();
        seen.AddRange((Model.Section(PropertiesSection).Field("Shells")?.Items ?? []).SelectMany(s => s.Field("Layers")?.Items ?? []).Select(l => l.Field("Material")).OfType<Value>());
        foreach (var f in Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? [])
        {
            if (f.Items is not { Count: > 6 } fi) continue;
            seen.Add(fi[6]);
            later.AddRange(InnerMaterials(f).Where(v => v.Number > at));
            seen.AddRange((f.Field("Polygons")?.Items ?? []).Where(p => p.Items is { Count: > 0 }).Select(p => p.Items![0]));
            if (f.Field("Concrete")?.Items is { Count: > 2 } bars) later.AddRange(new[] { bars[1], bars[2] }.Where(v => v.Number > at));
        }
        foreach (var s in Model.Section(PropertiesSection).Field("Shells")?.Items ?? [])
        {
            if (s.Items is { Count: > 3 } si) seen.Add(si[3]);
            if (s.Field("Deck")?.Items is { Count: > 5 } deck && deck[5].Number > at) later.Add(deck[5]);
        }
        later.AddRange(ItemsAt(PropertiesSection, 7).Select(t => t.Field("Material")).OfType<Value>().Where(v => v.Number > at));
        // A section designer section's own material, and that of each of its shapes and their bars (00-base with a drawn column,
        // every option on the merged code, 2026-12-23: refused until then).
        later.AddRange((Model.Section(PropertiesSection).Field("SDSections")?.Items ?? []).SelectMany(SdMaterialPlaces).Where(v => v.Number > at));
        // The material given over the property's, on an area and on a frame (AS1a, 2026-12-23).
        var areasOver = ItemsAt(ObjectsSection, ShellList).Where(a => a.Items is { Count: > SMaterialOverwrite }).Select(a => (Name: a.Items![SName].Text, Place: a.Items[SMaterialOverwrite])).ToList();
        var framesOver = ItemsAt(ObjectsSection, FrameList).Where(f => FrameMaterialOf(f) >= at).ToList();
        if (areasOver.Find(a => a.Place.Number == at) is { Name: { } area }) throw Refused($"deleting material {name}, which area {area} is overwritten with");
        if (framesOver.Find(f => FrameMaterialOf(f) == at) is { } over) throw Refused($"deleting material {name}, which frame {over.Items![FName].Text} is overwritten with");
        later.AddRange(areasOver.Select(a => a.Place).Where(v => v.Number > at));
        // The materials of a wall's hinge reinforcement (Assign > Shell > Reinforcement for Wall Hinge, 2027-01-02).
        foreach (var a in ItemsAt(ObjectsSection, ShellList))
            foreach (var v in WallHingeMaterials(a))
                if (v.Number == at) throw Refused($"deleting material {name}, which the hinge reinforcement of wall {a.Items![SName].Text} is of"); else if (v.Number > at) later.Add(v);
        // The base material of a general pier section and the bars the wall and concrete shell preferences name (2026-12-30: a
        // material deleted before one of these left them on the next one of the list). The other wall records, of masonry and composite
        // walls, are left alone: ETABS itself leaves them on places of another list (OW03's is on the
        // material OTHER), and so it does the shells' in a model whose text file had none: that one is no reason to refuse.
        foreach (var section in Model.Section(PropertiesSection).Field("PierSections")?.Items ?? [])
            if (section.Items is { Count: > 3 } pi) if (pi[3].Number == at) throw Refused($"deleting material {name}, which pier section {section.Field("Name")?.Text} uses"); else if (pi[3].Number > at) later.Add(pi[3]);
        foreach (var (record, places) in new[] { ("WallPreferences", new[] { 2, 3 }), ("S_ConcreteShellPreferences", [1]) })
            foreach (var v in Model.Section(DesignSection).All(record).Where(r => r.Class == record).Take(1).SelectMany(r => places.Where(i => i < r.Items!.Count).Select(i => r.Items![i])))
                if (v.Number == at && record == "WallPreferences") throw Refused($"deleting material {name}, which the shear wall design preferences take for the bars"); else if (v.Number > at) later.Add(v);
        var wallsOver = OverwriteMaterials();
        if (wallsOver.Exists(v => v.Number == -at)) throw Refused($"deleting material {name}, which a pier's or spandrel's design overwrites name");
        // The rebar material a slab and a design strip are designed with, by place too: every slab and strip of RC-PN names one (Ahmed 2026-12-30).
        var slabBars = ItemsAt(ObjectsSection, ShellList).Select(a => (Name: a.Items![SName].Text, F: EdbModel.SlabOverwritesShift(a) is { } by ? a.Items[EdbModel.SlabCoverPair + by] : null)).Where(x => x.F is not null).ToList();
        static int BarMaterial(Value v) => (int)(BitConverter.DoubleToInt64Bits(v.Double) & 0xFFFFFFFF);
        if (slabBars.Find(x => BarMaterial(x.F!) == at) is { Name: { } slab }) throw Refused($"deleting material {name}, which slab {slab} is designed with");
        var stripBars = ItemsAt(ObjectsSection, StripList).Where(x => x.Items is { Count: > 14 } && x.Items[14].Kind != Kind.Double).ToList();
        if (stripBars.Find(x => x.Items![14].Number == at) is { } strip) throw Refused($"deleting material {name}, which design strip {strip.Field("Name")?.Text} is designed with");
        later.AddRange(stripBars.Select(x => x.Items![14]).Where(v => v.Number > at));
        RemoveLast(list, at, name, "material", () =>
        {
            foreach (var (_, v) in slabBars) if (BarMaterial(v!) > at) SetDouble(v!, BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(v!.Double) - 1));
            foreach (var f in framesOver) f.Items![FMaterialOverwrite].Bytes = [.. f.Items[FMaterialOverwrite].Bytes.Take(4), .. BitConverter.GetBytes(FrameMaterialOf(f) - 1)];
            foreach (var v in seen.Where(v => v.Number > at).Concat(later)) v.Number--;
            foreach (var v in wallsOver.Where(v => Math.Abs(v.Number) > at)) v.Number -= Math.Sign(v.Number);
            if (later.Count > 0) NotProvenInEtabs($"material {name} deleted before one that bars, a deck, a composite wall, a tendon, a drawn section or an area's overwrite use");
        });
    }

    /// <summary>The materials the steel connection design picks, each by its name: its concrete and its plates' steel (C 50MPa
    /// and A992Fy50 on Ahmed's run copy, 2026-12-23). The steel stands once for each connection type, ten times in all: only the
    /// first was followed, so renaming A992Fy50 was refused (2026-12-24). ETABS's own rename leaves the old name here (RN1).</summary>
    internal static IEnumerable<Value> ConnectionMaterials(ProgramModel model) => (model.SectionCount >= 10 ? model.Section(10).All("AutoDeskModel") : [])
        .SelectMany(r => r.Items ?? []).Where(v => v.Name is "Concrete" or "Material" && v.Text is { Length: > 0 });

    // The materials a section designer section names by place: its own (field 2), and each shape's and its bars'.
    static IEnumerable<Value> SdMaterialPlaces(Value sd) => [sd.Items![2], .. (sd.Field("Shapes")?.Items ?? [])
        .SelectMany(s => new[] { "Material", "RebarMaterial" }.SelectMany(k => s.Field(k)?.Items ?? [])).Where(m => m.Items is { Count: > 0 }).Select(m => m.Items![0])];

    // The place of a drawn section's drawing in the section designer list, 0 for any other section.
    static int DrawingPlace(Value section) => section.Items is { Count: > FsSdIndex } s && s[FsShape].Number == SdShape ? (int)s[FsSdIndex].Number : 0;

    // Takes a drawing out of the section designer list; the sections with a later one follow.
    void RemoveDrawing(int place)
    {
        var properties = Model.Section(PropertiesSection);
        properties.Field("SDSections")!.Items!.RemoveAt(place - 1);
        foreach (var f in properties.Field("FrameSections")!.Items!) if (DrawingPlace(f) > place) f.Items![FsSdIndex].Number--;
        // Pier sections name their drawings in the same list (CW2, 2026-12-31).
        foreach (var p in properties.Field("PierSections")?.Items ?? []) if (PierDrawing(p, properties.Field("SDSections")!.Items) is >= 1 and var at) NamePierDrawing(p, at);
    }

    /// <summary>Deletes a frame section no frame uses.</summary>
    public void DeleteFrameSection(string name)
    {
        var list = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "frame section");
        // Nonprismatic segments name sections by place (V02 of the big test, 2026-12-06): how ETABS moves them on a delete
        // is not captured yet.
        if (HasNonprismaticSegments) throw Refused($"deleting frame section {name} from a model with nonprismatic sections");
        // A section designer section with shapes has a place in the section designer list (field 57, V03). Its drawing goes with it and the later
        // places come down one, as every other list's do; no save shows one deleted, so it is said to be not proven (2026-12-30, refused until then).
        var drawing = DrawingPlace(list[at - 1]);
        if (drawing > (Model.Section(PropertiesSection).Field("SDSections")?.Items?.Count ?? 0)) throw Refused($"deleting section designer section {name}, whose drawing is not where its place says");
        foreach (var f in List(ObjectsSection, FrameList, "frames"))
            if (f.Items is { Count: > FSection } fi && (fi[FSection].Number == at || AutoListOf(f) == at)) throw Refused($"deleting frame section {name}, which frame {fi[FName].Text} uses");
        if (DesignSectionNumbers().Any(d => d.Number == -at)) throw Refused($"deleting frame section {name}, which is a frame's own design section (its design overwrites)");
        foreach (var f in list)
            if (f.Field("AutoSelectList")?.Items?.Any(m => m.Number == at) == true) throw Refused($"deleting frame section {name}, which auto select list {f.Field("Name")?.Text} takes");
            else if (EmbeddedPlaces(f).Any(v => v.Number == at) || EmbeddedNumber(f) == at) throw Refused($"deleting frame section {name}, which section {f.Field("Name")?.Text} is made of");
        // Before the end of the list: every frame on a later section moves down one (E2 of 2026-12-05, ETABS 23.2 deleting
        // S1 of S1, S2: beam 10 on S2 went from 131 to 130, nothing else changed). An auto select list taking a later
        // section would move too; that is not read yet.
        // F2 of 2026-12-05: auto select list AUTO1 holding S2 went from 131 to 130 too.
        RemoveLast(list, at, name, "frame section", () =>
        {
            if (drawing > 0)
            {
                RemoveDrawing(drawing);
                NotProvenInEtabs($"section designer section {name} deleted with its drawing");
            }
            foreach (var d in DesignSectionNumbers()) if (Math.Abs(d.Number) > at) d.Number -= Math.Sign(d.Number);
            foreach (var f in list)
            {
                foreach (var m in f.Field("AutoSelectList")?.Items ?? [])
                    if (m.Number > at) m.Number--;
                if (AutoSelectStart(f) is { } start && start.Number > at) start.Number--;
                foreach (var v in EmbeddedPlaces(f)) if (v.Number > at) v.Number--;
                if (EmbeddedNumber(f) is var inside && inside > at) SetEmbedded(f, inside - 1);
            }
            foreach (var f in List(ObjectsSection, FrameList, "frames"))
                if (f.Items is { Count: > FSection } fi)
                {
                    if (fi[FSection].Number > at) fi[FSection].Number--;
                    if (AutoListOf(f) is var l && l > at) SetDouble(fi[FAutoList], BitConverter.Int64BitsToDouble(l - 1));
                }
        });
    }

    /// <summary>Deletes a slab or wall property no area uses.</summary>
    public void DeleteShellProperty(string name)
    {
        var list = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "slab or wall property");
        foreach (var a in ItemsAt(ObjectsSection, ShellList))
            if (a.Items is { Count: > SProperty2 } ai && (ai[SProperty].Number == at || ai[SProperty2].Number == at))
                throw Refused($"deleting slab or wall property {name}, which area {ai[SName].Text} uses");
        var decksOver = OverwriteDecks().Select(x => x.Place).ToList();
        if (decksOver.Exists(v => v.Number == at)) throw Refused($"deleting slab or wall property {name}, which a composite beam's design overwrites name");
        // So does an area's concrete shell design section, minus when the user gave it (UL3, 2026-12-31).
        var shellsOver = ItemsAt(ObjectsSection, ShellList).Select(a => (Name: a.Items![SName].Text, Place: ShellDesignOf(a)?.Field("DesignSect"))).Where(x => x.Place is not null).ToList();
        if (shellsOver.Find(x => x.Place!.Number == -at) is { Name: { } designed }) throw Refused($"deleting slab or wall property {name}, which is area {designed}'s design section (its concrete shell design overwrites)");
        // Wall auto select lists name walls by place (L13); deleting a list, or a wall at or before one a list names, is not
        // captured yet.
        if (IsWallAutoSelect(list[(int)at - 1])) throw Refused($"deleting wall auto select list {name}");
        foreach (var s in list.Where(IsWallAutoSelect))
            if (s.Field("AutoSelectList")?.Items?.Any(m => m.Number >= at) == true)
                throw Refused($"deleting slab or wall property {name}, at or before a wall of auto select list {s.Field("Name")?.Text}");
        // Before the end of the list: every area on a later property moves down one, both property fields (D4 of
        // 2026-12-05, ETABS 23.2 deleting Plank1, 4 of 5: the area on SLAB200 went from 5 to 4 in fields 27 and 29, nothing
        // else in the file changed).
        RemoveLast(list, at, name, "slab or wall property", () =>
        {
            foreach (var v in decksOver.Where(v => v.Number > at)) v.Number--;
            foreach (var (_, v) in shellsOver) if (Math.Abs(v!.Number) > at) v.Number -= Math.Sign(v.Number);
            EdbSafeValues.SlabGone(Model, at); // SAFE's drop panels name their slab by its place too
            foreach (var a in ItemsAt(ObjectsSection, ShellList))
                if (a.Items is { Count: > SProperty2 } ai)
                    foreach (var k in new[] { SProperty, SProperty2 })
                        if (ai[k].Number > at) ai[k].Number--;
        });
    }

    /// <summary>Deletes a load pattern no load case loads (delete its own linear static case first, as ETABS does).</summary>
    public void DeleteLoadPattern(string name)
    {
        var list = List(LoadsSection, LoadPatternList, "load patterns");
        var at = DefinitionAt(list, d => d.Items?[0].Text, name, "load pattern");
        foreach (var c in List(LoadsSection, LoadCaseList, "load cases"))
            if (c.Items is { Count: > 18 } ci && ci[18].Items is { } loads && loads.Any(l => l.Field("LoadType")?.Number == 1 && l.Field("LoadName")?.Number == at))
                throw Refused($"deleting load pattern {name}, which load case {ci[0].Text} still loads");
        // Before the end of the list: each case's load of a later pattern and each joint force in one move down one (E3 of
        // 2026-12-05, ETABS 23.2 deleting P1 of P1, P2: case P2 and the force at joint 1 went from pattern 4 to 3). Frame
        // and area loads, load sets, mass and automatic lateral loads name patterns too and are not read so: a model
        // with any of them is refused.
        // F1 and F5 of 2026-12-05 (ETABS 23.2, P1 of P1, P2 deleted): the area's gravity load, the beam's distributed and
        // point loads in P2, the mass source's P2 and the automatic seismic load of EQX went from pattern 4 to 3 too. User lateral
        // loads are not read so and are refused.
        foreach (var load in PatternLoads())
            if (load.Field("LoadPattern")?.Number == at) throw Refused($"deleting load pattern {name}, which a frame or area load is in");
        // A notional pattern names its base pattern in field 12 (L08): the base is not deleted, a later one moves down.
        if (list.Any(p => Is(p, "LoadPattern", 4) && p.Field("Type")!.Number == NotionalPatternType && p.Items![12].Number == at))
            throw Refused($"deleting load pattern {name}, which a notional pattern is based on");
        if (Model.Section(1).All("S_MassSource").Any(m => m.Items is { Count: > 6 } mi && mi[6].Items?.Any(v => v.Number == at) == true))
            throw Refused($"deleting load pattern {name}, which the mass source takes");
        // G1, G2 of 2026-12-05: a shell uniform load set's P2 and WX's automatic wind load went from 4 to 3 as well. A
        // user lateral load (G3) is not in the layouts the Engine reads yet, so a file with one is not opened at all.
        foreach (var load in Model.Section(LoadsSection).All("ShellUniformLoadSetLoad"))
            if (load.Field("LoadPattern")?.Number == at) throw Refused($"deleting load pattern {name}, which a shell uniform load set takes");
        // A tendon's jacking names its transfer and final pattern by place too: a later one comes down with the rest (00-base
        // with tendons, every option on the merged code, 2026-12-23: refused by the read back until then; no ETABS save shows it).
        var jacking = (Model.Section(ObjectsSection).Items is { Count: > EdbModel.TendonList } s4 ? s4[EdbModel.TendonList].Items ?? [] : [])
            .Select(t => t.Field("Load")).Where(l => l is { Class: "S_TendonLoad" }).SelectMany(l => new[] { l!.Field("Transfer"), l.Field("Final") }).OfType<Value>().ToList();
        if (jacking.Any(v => v.Number == at)) throw Refused($"deleting load pattern {name}, which a tendon is stressed in");
        var other = list.Skip(at).Any(p => p.Field("NUserLateral")?.Number > 0);
        LeaveTableSets(5, at, "load pattern " + name);
        RemoveLast(list, at, name, "load pattern", other ? null : () =>
        {
            foreach (var c in List(LoadsSection, LoadCaseList, "load cases"))
                foreach (var l in c.Items is { Count: > 18 } ci && ci[18].Items is { } loads ? loads : new List<Value>())
                    if (l.Field("LoadType")?.Number == 1 && l.Field("LoadName") is { } n && n.Number > at) n.Number--;
            // The multi-step case of a Pattern Live - Auto pattern names it a second time, counted from 0 (LC0, 2026-12-23).
            foreach (var c in List(LoadsSection, LoadCaseList, "load cases").Where(c => c.Field("Type")?.Number == MultiStepStaticType))
                if (c.Items is { Count: > MultiStepPattern } ci && ci[MultiStepPattern].Number >= at) ci[MultiStepPattern].Number--;
            foreach (var j in ItemsAt(ObjectsSection, JointList))
                foreach (var f in j.Items is { Count: > JForces } ji && ji[JForces].Items is { } forces ? forces : new List<Value>())
                    if (f.Items is { Count: > 2 } fi && fi[2].Number > at) fi[2].Number--;
            foreach (var p in list.Where(p => Is(p, "LoadPattern", 4) && p.Field("Type")!.Number == NotionalPatternType && p.Items![12].Number > at)) p.Items![12].Number--;
            foreach (var j in ItemsAt(ObjectsSection, JointList))
                foreach (var f in j.Items is { Count: > JDisplacements } ji ? (ji[JDisplacements].Items ?? []).Concat(ji.Count > JTemperatures ? ji[JTemperatures].Items ?? [] : []) : [])
                    if (f.Items is { Count: > 2 } fi && fi[2].Number > at) fi[2].Number--;
            foreach (var load in PatternLoads().Concat(Model.Section(LoadsSection).All("AutoSeismicLoad")).Concat(Model.Section(LoadsSection).All("AutoWindLoad"))
                .Concat(Model.Section(LoadsSection).All("ShellUniformLoadSetLoad")))
                if (load.Field("LoadPattern") is { } n && n.Number > at) n.Number--;
            foreach (var m in Model.Section(1).All("S_MassSource"))
                foreach (var v in m.Items is { Count: > 6 } mi && mi[6].Items is { } patterns ? patterns : new List<Value>())
                    if (v.Number > at) v.Number--;
            foreach (var v in jacking.Where(v => v.Number > at)) v.Number--;
            if (jacking.Exists(v => v.Number >= at)) NotProvenInEtabs($"load pattern {name} deleted before one a tendon is stressed in");
        });
    }

    /// <summary>Deletes a load case no combination takes.</summary>
    public void DeleteLoadCase(string name)
    {
        var list = List(LoadsSection, LoadCaseList, "load cases");
        var at = DefinitionAt(list, d => d.Items?[0].Text, name, "load case");
        foreach (var combo in ItemsAt(LoadsSection, ComboList))
            if (combo.Items is { Count: > 6 } ci && ci[6].Items is { } loads && loads.Any(l => l.Field("Kind")?.Number == 0 && l.Field("Case")?.Number == at))
                throw Refused($"deleting load case {name}, which combination {ci[0].Text} takes");
        if (PerformanceCheckCases().Where(x => x.Case.Number == at).Select(x => x.Check).FirstOrDefault() is { } check)
            throw Refused($"deleting load case {name}, which performance check {check} takes");
        if (list[at - 1].Field("CaseIndex") is { } index && index.Number != at - 1) throw NoTemplate("a load case whose index is its place in the list");
        // A case names another as its initial conditions (field 8), its modal case (field 9) or the case a hyperstatic one is of (field 10).
        // One that started from this case starts from zero (ZNB of NPY2's R23 after ZNA was deleted, ETABS 23.2, 2026-12-31); a modal case in use stays.
        foreach (var c in list)
        {
            if (c == list[at - 1] || c.Items is not { Count: > 10 } ci) continue;
            var type = c.Field("Type")?.Number;
            if (ci[9].Number == at && type is NonlinearStaticType or ResponseSpectrumType or LinearModalHistoryType) throw Refused($"deleting load case {name}, which load case {ci[0].Text} takes as its modal case");
            if (ci[10].Number == at && type == HyperstaticType) throw Refused($"deleting load case {name}, which load case {ci[0].Text} is the hyperstatic case of");
        }
        foreach (var c in list)
        {
            if (c == list[at - 1] || c.Items is not { Count: > 10 } ci) continue;
            foreach (var place in new[] { ci[8], ci[9] }) if (place.Number == at) place.Number = 0;
        }
        // Before the end of the list: each later case's index and each combination's place for a later case move down
        // one (E3, E4 and F4 of 2026-12-05, ETABS 23.2 deleting P1's case and LC1, also with nonlinear case NL1 after it:
        // CP2, CL2 and CN's places went down one, NL1's index too, and NL1 itself named no case). A later modal or base case moves the same way.
        // G4, G5: a staged construction case after it changed only by its index; NL2 starting from NL1 after it went from
        // initial case 5 to 4. Every case after it was marked 10002 where it was 0 (not run), as ETABS marks a case changed.
        LeaveTableSets(3, at, "load case " + name);
        TargetsFollow(false, n => n == at ? 0 : n > at ? n - 1 : n, $"load case {name} deleted");
        RemoveLast(list, at, name, "load case", () =>
        {
            foreach (var c in list)
            {
                if (c.Items is { Count: > 10 } ci)
                {
                    foreach (var place in new[] { ci[8], ci[9] }) if (place.Number > at) place.Number--;
                    if (c.Field("Type")?.Number == HyperstaticType && ci[10].Number > at) ci[10].Number--;
                }
                if (c.Field("CaseIndex") is not { } i || i.Number < at) continue;
                i.Number--;
                if (c.Field("RunState") is { Number: 0 } state) state.Number = ChangedCase;
            }
            foreach (var combo in ItemsAt(LoadsSection, ComboList))
                foreach (var load in combo.Items is { Count: > 6 } ci && ci[6].Items is { } loads ? loads : new List<Value>())
                    if (load.Field("Kind")?.Number == 0 && load.Field("Case") is { } place && place.Number > at) place.Number--;
            foreach (var (_, place) in PerformanceCheckCases()) if (place.Number > at) place.Number--;
        });
    }

    /// <summary>Deletes a combination; when it was the only one the list is written as a model that never had one keeps it
    /// (no list at all, as <see cref="AddCombination"/> finds it).</summary>
    public void DeleteCombination(string name)
    {
        var items = Model.Section(LoadsSection).Items!;
        if (items.Count <= ComboList || items[ComboList].Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("the list of combinations");
        var list = items[ComboList].Items ?? throw new InvalidDataException($"The model has no combination {name}.");
        var at = DefinitionAt(list, d => d.Items?[0].Text, name, "combination");
        // A combination's loads name a combination by its place when their kind is 1 (EdbModel's LOADCOMBO).
        foreach (var combo in list)
            foreach (var load in combo.Items is { Count: > 6 } ci && ci[6].Items is { } loads ? loads : new List<Value>())
                if (load.Field("Kind")?.Number == 1 && load.Field("Case")?.Number == at)
                    throw Refused($"deleting combination {name}, which combination {combo.Items![0].Text} takes");
        // Before the end of the list: the combination goes, and a combination taking a later one moves its place down one
        // (D7b and F3 of 2026-12-05, ETABS 23.2 deleting C1: C3 = C2 x1 went from combination 2 to 1).
        LeaveTableSets(4, at, "combination " + name);
        LeaveShellRequests(at, "combination " + name, group: false);
        RemoveLast(list, at, name, "combination", () =>
        {
            foreach (var combo in list)
                foreach (var load in combo.Items is { Count: > 6 } ci && ci[6].Items is { } loads ? loads : new List<Value>())
                    if (load.Field("Kind")?.Number == 1 && load.Field("Case") is { } place && place.Number > at) place.Number--;
        });
        if (list.Count == 0 && items[ComboList].Kind == Kind.List) items[ComboList].Items = null;
    }

    const int NonlinearStaticType = 2, ChangedCase = 10002;

    /// <summary>Every frame and area load record (distributed, point, temperature; uniform, non-uniform, temperature).</summary>
    IEnumerable<Value> PatternLoads()
    {
        // SAFE 20.1's Frame@14 and Shell@28 keep their load lists at other places (LoadListsAt, ShellField).
        foreach (var f in ItemsAt(ObjectsSection, FrameList))
            if (f.Format == Safe20Frame && IsSafe20 && f.Items is { } sf)
            {
                foreach (var k in LoadListsAt(f)) foreach (var load in sf[k].Items ?? []) yield return load;
            }
            else if (f.Items is { Count: > FLoads2 } fi)
                foreach (var k in new[] { FPointLoads, FLoads, FLoads2 })
                    foreach (var load in fi[k].Items ?? []) yield return load;
        foreach (var a in ItemsAt(ObjectsSection, ShellList))
            if (a.Items is { } ai)
                foreach (var k in ShellLoadLists)
                    if (ai.Count > ShellField(a, k)) foreach (var load in ai[ShellField(a, k)].Items ?? []) yield return load;
    }

    /// <summary>Takes every frame, area and joint load in a pattern off its object, before the pattern itself is
    /// deleted, as SAFE 20.1 does when a pattern in use is deleted (safe20-edits5/02, Ehab 2026-12-06). Only SAFE 20.1's
    /// own file is proven.</summary>
    public void RemovePatternLoads(string pattern)
    {
        if (!IsSafe20 && !IsSafe227) throw Refused($"taking the loads of pattern {pattern} off their objects; it is proven on SAFE 20.1's own file");
        var at = List(LoadsSection, LoadPatternList, "load patterns").FindIndex(p => p.Items![0].Text == pattern) + 1;
        if (at == 0) throw new InvalidDataException($"The model has no load pattern {pattern}.");
        var lists = new List<Value>();
        foreach (var f in ItemsAt(ObjectsSection, FrameList)) if (f.Items is { } fi && f.Format == FrameFormat) lists.AddRange(LoadListsAt(f).Select(k => fi[k]));
        foreach (var a in ItemsAt(ObjectsSection, ShellList)) if (a.Items is { } ai) lists.AddRange(ShellLoadLists.Select(k => ai[ShellField(a, k)]));
        foreach (var j in ItemsAt(ObjectsSection, JointList)) if (j.Items is { Count: > JTemperatures } ji) lists.AddRange([ji[JForces], ji[JDisplacements], ji[JTemperatures]]);
        foreach (var list in lists)
        {
            if (list.Items is not { } items) continue;
            // A joint force keeps its pattern's place in its third field (JointForceLoad@1, AddJointForce).
            if (items.RemoveAll(l => (l.Class == "JointForceLoad" ? l.Items![2] : l.Field("LoadPattern"))?.Number == at) > 0 && items.Count == 0) list.Items = null;
        }
        Changed();
    }

    /// <summary>A list of a section, empty where the section keeps none.</summary>
    List<Value> ItemsAt(int section, int index) =>
        Model.Section(section).Items is { } items && index < items.Count && items[index].Items is { } list ? list : new List<Value>();

    /// <summary>The definition's place in its list, from 1.</summary>
    static int DefinitionAt(List<Value> list, Func<Value, string?> nameOf, string name, string kind)
    {
        var at = list.FindIndex(d => nameOf(d) == name) + 1;
        return at > 0 ? at : throw new InvalidDataException($"The model has no {kind} {name}.");
    }

    /// <summary>The table sets of the Show Tables form (section 10) name their load cases (list 3), combinations (4) and load
    /// patterns (5) by place: the one deleted goes out of them and a later one comes down one (Ehab's RC-PN, whose DB1 shows
    /// DCON2, 2026-12-23). No save shows what the program does with a set that showed it.</summary>
    internal void LeaveTableSets(int list, int at, string what)
    {
        foreach (var places in TableSetPlaces(list))
        {
            if (places.RemoveAll(v => v.Number == at) > 0) NotProvenInEtabs($"{what} deleted while a table set shows it");
            foreach (var v in places.Where(v => v.Number > at)) v.Number--;
        }
    }

    IEnumerable<List<Value>> TableSetPlaces(int list) => Model.SectionCount < 10 ? [] :
        Model.Section(10).All("S_DBTableNamedSet").Select(t => t.Items!.Count > list ? t.Items[list].Items : null).OfType<List<Value>>();

    /// <summary>Takes the definition out of its list. One before the end is taken only where <paramref name="renumber"/>
    /// moves every later place it is named by, as ETABS's own save of such a delete showed.</summary>
    void RemoveLast(List<Value> list, int at, string name, string kind, Action? renumber = null)
    {
        if (at != list.Count && renumber is not null)
        {
            list.RemoveAt(at - 1);
            renumber();
            Changed();
            return;
        }
        if (at != list.Count)
            throw Refused($"deleting {kind} {name}, number {at} of {list.Count}: a delete before the end of the list renumbers every later {kind} wherever it is named, and ETABS's own save of that is not read yet"); // ETABS itself
        list.RemoveAt(at - 1);
        Changed();
    }
}
