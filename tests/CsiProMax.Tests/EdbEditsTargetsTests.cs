using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Design > Set Lateral Displacement Targets and Set Time Period Targets written into an ETABS 23.2 model file without
/// the program (batch J, 2026-12-05). J04-disp-target saved DisplacementOptimization@2 as ~NothingString~, 0, case 1
/// (Dead), joint 19, 50 mm, 1 and J03-period-target TimeOptimization@2 as ~NothingString~, 3 (Modal), 1, 0.75, 1, at the
/// end of section 8's steel preferences; the writer's records for the same rows equalled those field for field. The
/// saves are on Ahmed's PC, not in the public repo, so this test checks the same fields on the test model.
/// </summary>
static class EdbEditsTargetsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static ProgramModel Open(byte[] bytes) => ProgramModel.Open(ProgramFile.Read(bytes));
    static string F(Value v) => v.Items is null ? (v.Kind == Kind.Text ? v.Text : v.Kind == Kind.Double ? v.Double.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : v.Number.ToString()) : v.Class + "@" + v.Format + "[" + string.Join(",", v.Items.Select(F)) + "]";

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("EDB targets (J03, J04): lateral displacement and time period targets written as ETABS 23.2 saved them", () =>
        {
            var rows = new StructuralModel { Units = new Units { Force = "KN", Length = "M" } };
            rows.DefinitionTables = new(StringComparer.OrdinalIgnoreCase)
            {
                [DefineTables.DisplacementTargets] = [new() { ["StaticCase"] = "Dead", ["UniqueName"] = "3", ["MaxDispl"] = "0.05", ["Active"] = "Yes" }],
                [DefineTables.PeriodTargets] = [new() { ["ModalCase"] = "Modal", ["ModeNum"] = "1", ["TargetPeriod"] = "0.75", ["Active"] = "Yes" }],
            };
            var t = EdbSave.TargetsFromRows(rows, out var why);
            Check(t is not null && t.Value.Displacements.Single().Millimetres == 50, "the rows parse, 0.05 m as 50 mm: " + why);
            var m = Open(EdbEditsTests.Model());
            new EdbEdits(m).SetDesignTargets(t!.Value.Displacements, t.Value.Periods);
            var back = Open(m.Write());
            var (d, p) = EdbEdits.TargetLists(back);
            Check(string.Join(";", d.Select(F)) == "DisplacementOptimization@2[~NothingString~,0,1,3,50,1]", "displacement target as J04 holds it: " + string.Join(";", d.Select(F)));
            Check(string.Join(";", p.Select(F)) == "TimeOptimization@2[~NothingString~,3,1,0.75,1]", "period target as J03 holds it: " + string.Join(";", p.Select(F)));
            void Refused(Action a, string word, string what) { try { a(); } catch (InvalidDataException e) when (e.Message.Contains(word)) { return; } throw new Exception(what + " was not refused"); }
            Refused(() => new EdbEdits(back).SetDesignTargets(t.Value.Displacements, []), "has targets already", "a second set of targets");
            Refused(() => new EdbEdits(back).DeleteJoint("7"), "optimization targets", "a joint deleted while targets name joints by place");
            Refused(() => new EdbEdits(back).DeleteLoadCase("Live"), "optimization targets", "a case deleted while targets name cases by place");
            rows.DefinitionTables[DefineTables.PeriodTargets][0]["Active"] = "No";
            Check(EdbSave.TargetsFromRows(rows, out why) is null && why!.Contains("Active No"), "a target switched off is named: " + why);
        });
    }
}
