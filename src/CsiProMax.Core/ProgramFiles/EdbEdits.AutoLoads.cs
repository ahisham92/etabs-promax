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
            if (field.Number != records.Count) throw Refused($"taking the automatic load off {pattern} while later patterns have theirs");
            records.RemoveAt(records.Count - 1);
            field.Number = 0;
            Changed();
            return;
        }
        throw Refused($"{pattern}, which has no automatic lateral load");
    }
}
