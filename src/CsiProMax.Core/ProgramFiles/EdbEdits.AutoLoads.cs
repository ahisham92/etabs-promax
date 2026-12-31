using CsiProMax.E2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>
    /// Gives a seismic or wind pattern the automatic lateral load of one line of the reader's own words (SEISMIC / WIND
    /// "pattern" "code" ...), as Define > Load Patterns > Modify Lateral Load does in ETABS (every-button test on Ahmed's
    /// run copy, 2026-12-05: set_lateral_load). A pattern with none gets ETABS 23.2's record with every default (402, 404
    /// of series 4) and the line's values; a pattern with one keeps its record, the other codes' values in it as they
    /// were, and takes the line's. Only the definition is written: ETABS works out the loads when it analyses (Ahmed
    /// 2026-12-04). <see cref="EdbModel.FillAuto"/> says which words it fills, from the reader's map.
    /// </summary>
    public void SetAutoLateral(string pattern, IReadOnlyList<string> line, double? windAngle = null)
    {
        var wind = line.Count > 0 && line[0] == "WIND";
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        var target = patterns.FirstOrDefault(p => p.Field("Name")?.Text == pattern) ?? throw new InvalidDataException($"The model has no load pattern {pattern}.");
        if (target.Field("Type")?.Number != (wind ? WindPatternType : SeismicPatternType))
            throw Refused($"an automatic {(wind ? "wind" : "seismic")} load on {pattern}, which is not a {(wind ? "wind" : "seismic")} pattern");
        var field = target.Field(wind ? "AutoWind" : "AutoSeismic")!;
        var lists = Model.Section(LoadsSection).Items!;
        var listAt = wind ? AutoWindList : AutoSeismicList;
        if (lists.Count <= listAt || lists[listAt].Kind is not (Kind.List or Kind.ListNoFlag)) throw new InvalidDataException($"Section {LoadsSection} has no list of automatic loads where the program keeps it.");
        var records = lists[listAt].Items ??= [];
        var at = (int)field.Number;
        if (at > records.Count) throw NoTemplate($"the automatic load of {pattern}");
        var record = at > 0 ? records[at - 1].Clone() : NewAutoRecord(wind, records);
        var stories = Stories();
        EdbModel.FillAuto(record, line, name =>
        {
            var i = stories.FindIndex(st => st.Field("Name")?.Text == name);
            return i >= 0 ? i + 1 : throw new InvalidDataException($"The model has no story {name}.");
        });
        if (wind)
        {
            var r = record.Items!;
            SetDouble(r[WTopElevation], stories[(int)r[WTopStory].Number - 1].Field("Elevation")!.Double);
            SetDouble(r[WBottomElevation], stories[(int)r[WBottomStory].Number - 1].Field("Elevation")!.Double);
            // One exposure set at the Engine's angle (its first number); ETABS works the widths out on its run.
            if (windAngle is { } angle)
            {
                // A record left with no exposure set (it held User Loads before, whose wind takes none: L05) gets the one
                // empty set at the angle a first wind load has (404), and ETABS works the widths out on its run.
                if (r[WExposure].Items is not { Count: > 1 } || r[WExposure].Items![1].Items is not { Count: > 0 })
                {
                    var exposure = Blank("WindExposure", 1);
                    exposure.Field("NSets")!.Number = 1;
                    var list = exposure.Items![1];
                    list.Items = [Blank("WindExposureSet", 1)]; list.Rows = 1; list.Columns = 1;
                    r[WExposure] = Named(exposure, r[WExposure].Name);
                }
                var sets = r[WExposure].Items is { Count: > 1 } ex ? ex[1].Items : null;
                if (sets is not { Count: 1 } || sets[0].Items is not { Count: > 0 } set || set[0].Kind != Kind.Double)
                    throw Refused($"the wind of {pattern} at one angle, where its record has {sets?.Count ?? 0} exposure sets");
                SetDouble(set[0], angle);
            }
        }
        record.Field("LoadPattern")!.Number = PatternIndex(pattern);
        if (at > 0) records[at - 1] = record;
        else { records.Add(record); field.Number = records.Count; }
        Changed();
    }

    /// <summary>
    /// Gives a seismic or wind pattern ETABS's own User Loads (seismic code 10, wind 11), from the reader's lines for them:
    /// the head line, then USERLOAD rows of load set 1, each with its story, diaphragm and FX FY MZ (seismic ECC at the
    /// diaphragm's mass center, wind XLOC YLOC), as ETABS 23.2 saved them (L05, run copy, 2026-12-05).
    /// </summary>
    public void SetUserLoads(string pattern, IReadOnlyList<IReadOnlyList<string>> lines)
    {
        var wind = lines[0][0] == "WIND";
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        var target = patterns.FirstOrDefault(p => p.Field("Name")?.Text == pattern) ?? throw new InvalidDataException($"The model has no load pattern {pattern}.");
        if (target.Field("Type")?.Number != (wind ? WindPatternType : SeismicPatternType))
            throw Refused($"user loads on {pattern}, which is not a {(wind ? "wind" : "seismic")} pattern");
        var field = target.Field(wind ? "AutoWind" : "AutoSeismic")!;
        var records = Model.Section(LoadsSection).Items![wind ? AutoWindList : AutoSeismicList].Items ??= [];
        var at = (int)field.Number;
        var record = at > 0 ? records[at - 1].Clone() : NewAutoRecord(wind, records);
        var r = record.Items!;
        r[1].Number = wind ? 11 : 10;
        var stories = Stories();
        var diaphragms = Model.Section(1).All("Diaphragm").Select(d => d.Field("Name")!.Text).ToList();
        var rows = lines.Skip(1).Select(t =>
        {
            // KEY "pattern" USERLOAD SET n "story" "diaphragm" pairs...
            if (t.Count < 7 || E2kText.Unquote(t[2]) != "USERLOAD" || E2kText.Unquote(t[4]) != "1") throw Refused($"a user load row {string.Join(" ", t)}; only load set 1 was saved");
            var story = stories.FindIndex(st => st.Field("Name")?.Text == E2kText.Unquote(t[5]));
            var diaphragm = diaphragms.IndexOf(E2kText.Unquote(t[6]));
            if (story < 0 || diaphragm < 0) throw new InvalidDataException($"The model has no story {t[5]} or diaphragm {t[6]}.");
            double V(string key) => E2kText.Value(t.Skip(7).ToList(), key) is { } v && E2kText.TryNumber(v, out var d) ? d : 0;
            return (Story: story + 1, Diaphragm: diaphragm + 1, Fx: V("FX"), Fy: V("FY"), Mz: V("MZ"), X: V("XLOC"), Y: V("YLOC"), Ecc: V("ECC"), AtPoint: E2kText.Value(t.Skip(7).ToList(), "XLOC") is not null);
        }).ToList();
        // Seismic loads stand at the mass centre with an eccentricity (ECC) or at a point of their own (Load at CM? No: XLOC, YLOC),
        // one or the other for the whole set (U24b, 2026-12-31).
        var atPoint = !wind && rows.Exists(x => x.AtPoint);
        if (atPoint && !rows.TrueForAll(x => x.AtPoint)) throw Refused($"user loads on {pattern} with some rows at the mass centre and some at a point; ETABS keeps one of the two per load set");
        if (!wind && rows.Select(x => x.Ecc).Distinct().Count() > 1) throw Refused($"user loads on {pattern} with rows of different eccentricities; ETABS keeps one per load set");
        var reversible = wind && E2kText.Value(lines[0], "REVERSIBLE") == "Yes";

        var inner = Model.Layouts.Of("UserLateralLoadSet<UserLateralLoadSet", 1, Model.Version) ?? throw NoTemplate("the layout of a user load set");
        var set = new Value { Kind = Kind.Record, Class = "UserLateralLoadSet", Format = 1, Items = BlankFields(inner) };
        var f = set.Items!;
        static Value Ints(IEnumerable<long> v) { var items = v.Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList(); return new Value { Kind = Kind.List, Items = items, Rows = 1, Columns = items.Count }; }
        static Value Doubles(IEnumerable<double> v) { var items = v.Select(DoubleValue).ToList(); return new Value { Kind = Kind.List, Items = items, Rows = 1, Columns = items.Count }; }
        // The eccentricity and the place of the set the pattern has already, for what the lines do not say (a set at a point has
        // no ECC, one with no row neither).
        var had = r.Find(v => v.Class == "UserLateralLoadSet")?.Items?[1].Items is [{ Items: { Count: > 10 } own }, ..] ? own : null;
        f[0].Number = rows.Count;
        // A set with no row, left when the diaphragm of its only row is deleted, has no lists (U25b, 2026-12-31).
        if (rows.Count > 0)
        {
            f[1] = Named(Ints(rows.Select(_ => 1L)), f[1].Name);
            f[2] = Named(Ints(rows.Select(x => (long)x.Story)), f[2].Name);
            f[3] = Named(Ints(rows.Select(x => (long)x.Diaphragm)), f[3].Name);
            f[4] = Named(Doubles(rows.Select(x => x.Fx)), f[4].Name);
            f[5] = Named(Doubles(rows.Select(x => x.Fy)), f[5].Name);
            f[6] = Named(Doubles(rows.Select(x => x.Mz)), f[6].Name);
            f[7] = Named(Doubles(rows.Select(x => x.X)), f[7].Name);
            f[8] = Named(Doubles(rows.Select(x => x.Y)), f[8].Name);
        }
        SetDouble(f[9], wind ? 0.05 : rows.Count == 0 || atPoint ? had?[9].Double ?? 0.05 : rows[0].Ecc);
        f[10].Number = atPoint ? 0 : !wind && rows.Count == 0 ? had?[10].Number ?? 1 : 1; // Load at CM? No is 0
        var outerAt = r.FindIndex(v => v.Class == "UserLateralLoadSet");
        if (outerAt < 0) throw NoTemplate("the user load sets of an automatic load record");
        var outer = new Value { Kind = Kind.Record, Class = "UserLateralLoadSet", Format = 1, Items = BlankFields(Model.Layouts.Of("UserLateralLoadSet", 1, Model.Version)!) };
        outer.Items![0].Number = 1;
        outer.Items[1].Items = [set]; outer.Items[1].Rows = 1; outer.Items[1].Columns = 1;
        // Seismic: 1 in every save, also with Load at CM? No (U24b); wind: Reversible.
        outer.Items[2].Number = wind ? (reversible ? 1 : 0) : 1;
        r[outerAt] = Named(outer, r[outerAt].Name);
        if (wind && r[WExposure].Items is { Count: > 1 } ex) { ex[0].Number = 0; ex[1].Items = null; }
        record.Field("LoadPattern")!.Number = PatternIndex(pattern);
        if (at > 0) records[at - 1] = record;
        else { records.Add(record); field.Number = records.Count; }
        Changed();
    }

    /// <summary>Takes a pattern's automatic lateral load off (set_lateral_load with code None). Only the last record of
    /// its list is taken away, as a definition at the end of a list is removed (PR 526); one before others is refused,
    /// since the later patterns' places in the list would change.</summary>
    public void RemoveAutoLateral(string pattern)
    {
        var target = List(LoadsSection, LoadPatternList, "load patterns").FirstOrDefault(p => p.Field("Name")?.Text == pattern) ?? throw new InvalidDataException($"The model has no load pattern {pattern}.");
        foreach (var (name, listAt) in new[] { ("AutoSeismic", AutoSeismicList), ("AutoWind", AutoWindList) })
        {
            var field = target.Field(name)!;
            if (field.Number == 0) continue;
            var records = Model.Section(LoadsSection).Items![listAt].Items ?? [];
            var place = field.Number;
            if (place < 1 || place > records.Count) throw Refused($"taking the automatic load off {pattern}, whose record is not in the list");
            // Each pattern names its record by its place in the list, from 1: a record before the end goes, and every
            // later pattern's place moves down one (the read-back proves each pattern still reads its own record).
            records.RemoveAt((int)place - 1);
            foreach (var other in List(LoadsSection, LoadPatternList, "load patterns"))
                if (other.Field(name) is { } f && f.Number > place) f.Number--;
            field.Number = 0;
            Changed();
            return;
        }
        throw Refused($"{pattern}, which has no automatic lateral load");
    }
}
