using CsiProMax.ProgramFiles;
/// <summary>A new steel angle and a new concrete trapezoid are refused by name in the .EDB save (Ahmed 2026-12-14 22:48
/// UTC: every gap accepted earlier as "not exact" must be identical): the angle's shear areas (up to 1.5% off) and shear
/// centre (0.3-2.6%), the trapezoid's plastic neutral axis (0.013 mm) and As3 with a wider bottom (0.27%) are not ETABS's own.
/// The saves' comparisons are in EdbSaveSteelLoadsTests and EdbTrapezoidTests (need ETABS's saves).</summary>
static class EdbExactRefusalTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb save: a new steel angle and a new trapezoid are refused by name, never written with approximate values", () =>
        {
            Check(EdbEdits.AngleRefusal == "ETABS's shear areas for an angle are not known exactly", EdbEdits.AngleRefusal);
            Check(EdbEdits.TrapezoidRefusal == "ETABS's plastic neutral axis/shear area for a trapezoid are not known exactly", EdbEdits.TrapezoidRefusal);
            var source = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/ProgramFiles/EdbSave.cs"));
            Check(source.Contains("refused.Add($\"frame section {f.Name}: {EdbEdits.AngleRefusal}", StringComparison.Ordinal) && !source.Contains("e.AddSteelAngle(", StringComparison.Ordinal),
                "the save plan does not refuse a new steel angle by name");
            Check(source.Contains("refused.Add($\"frame section {f.Name}: {EdbEdits.TrapezoidRefusal}", StringComparison.Ordinal) && !source.Contains("e.AddTrapezoidSection(", StringComparison.Ordinal),
                "the save plan does not refuse a new trapezoid by name");
        });
    }
}
