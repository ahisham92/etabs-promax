using CsiProMax.Assistant.Tools;

/// <summary>
/// ETABS 20.0.0 lists its AS/NZS 1170.2:2021 wind table but its import reads no record from it, while the 2011 table
/// beside it takes its row (ETABS 20 probe on Ehab's PC, 2026-12-14): that log is known as "read nothing".
/// </summary>
static class Etabs20WindCodeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    const string Nothing = "Import completed at 3:28:49 PM\nNumber of errors:  0\nNumber of warnings:  0\n\n********** DATABASE IMPORT SUMMARY LOG **********\n\n\n\n********** DATABASE IMPORT DETAILED LOG **********\n";
    const string Took = "Number of errors:  0\n********** DATABASE IMPORT SUMMARY LOG **********\n\nLoad Pattern Definitions - Auto Wind - AS and NZS 1170 2 2011 Table:  1 of 1 records successfully read\n";
    const string Refused = "Number of errors:  1\n*** Error Message 1 ***\nrecord skipped\n";

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 20: a code table whose import reads no record is known as such", () =>
        {
            Check(LateralTools.ReadNothing(Nothing, "Load Pattern Definitions - Auto Wind - AS and NZS 1170 2 2021"), "ETABS 20's 2021 log: read nothing");
            Check(!LateralTools.ReadNothing(Took, "Load Pattern Definitions - Auto Wind - AS and NZS 1170 2 2011"), "the 2011 table read its record");
            Check(!LateralTools.ReadNothing(Refused, "Load Pattern Definitions - Auto Wind - AS and NZS 1170 2 2021"), "an import with errors is a refusal, not nothing read");
            Check(LateralTools.ReadNothing(Took, "Load Pattern Definitions - Auto Wind - AS and NZS 1170 2 2021"), "another table's line does not count");
        });
        yield return ("ETABS 20: the field test leaves a code an older program does not read as not tested, with the reason", () =>
        {
            var src = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Field/CsiFieldSteps.cs"));
            Check(src.Contains("catch (EtabsException ex) when (ex.Message.Contains(OlderProgram.Marker, StringComparison.Ordinal)) { throw new FieldSkipException(ex.Message); }"), "the field step does not turn the older-version reason into not tested");
        });
    }
}
