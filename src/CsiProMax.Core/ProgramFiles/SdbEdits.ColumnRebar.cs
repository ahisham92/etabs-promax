namespace CsiProMax.ProgramFiles;

public sealed partial class SdbEdits
{
    /// <summary>A column's bars in a circle or along its sides, and its spiral or ties. SAP2000 offers a rectangular column both
    /// arrangements and a round one the circle; a spiral goes with the circle only (its PropFrame.SetRebarColumn: Pattern 1
    /// rectangular, 2 circular; ConfineType 1 ties, 2 spiral, for Pattern 2). The record's ReinfConfig keeps 1 and 2 as that Pattern
    /// (P21, x018), so LateralReinf 2 is taken as the spiral: no save shows one, nor a rectangle with a circle of bars.</summary>
    void RebarArrangement(string section, Value concrete, bool circular, bool spiral)
    {
        var round = List("FrameSections").First(s => s.Field("Name")?.Text == section).Field("Shape")!.Number == 9;
        if (round && !circular) throw Refused($"column rebar of {section}: SAP2000 gives a round column a circle of bars, not bars along its sides");
        Value pattern = concrete.Field("ReinfConfig")!, lateral = concrete.Field("LateralReinf")!;
        long to = circular ? 2 : 1, ties = spiral ? 2 : 1;
        if (pattern.Number == to && lateral.Number == ties) return;
        if (circular && !round) NotProven($"column rebar of {section}: a circle of bars in a rectangular column");
        if (spiral) NotProven($"column rebar of {section}: a spiral");
        pattern.Number = to; lateral.Number = ties;
    }
}
