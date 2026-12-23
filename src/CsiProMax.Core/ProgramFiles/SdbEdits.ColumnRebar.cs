namespace CsiProMax.ProgramFiles;

public sealed partial class SdbEdits
{
    /// <summary>A column's bars in a circle or along its sides, and its spiral or ties, as PropFrame.SetRebarColumn saved them in
    /// SAP2000 26.3 (DC and DC2, 2026-12-23): ReinfConfig 1 along the sides, 2 in a circle; LateralReinf 1 ties, 2 a spiral, which
    /// goes with a circle only (DC-R4 asked for one along the sides and got ties). A rectangle and a trapezoid take both
    /// arrangements, a round column the circle alone (DC-C2 along the sides was refused), and what the other arrangement had stays
    /// in the record. A tee is a beam: SAP2000 refused a column's rebar on DC-T1.</summary>
    void RebarArrangement(string section, Value concrete, bool circular, bool spiral)
    {
        var shape = List("FrameSections").First(s => s.Field("Name")?.Text == section).Field("Shape")!.Number;
        if (shape == 9 && !circular) throw Refused($"column rebar of {section}: SAP2000 itself gives a round column a circle of bars only, not bars along its sides (R-n3-n2); give C-n");
        if (shape is not (8 or 9 or 28)) throw Refused($"column rebar of {section}: SAP2000 itself gives it to a rectangle, a circle and a trapezoid only; give this section a beam's rebar");
        concrete.Field("ReinfConfig")!.Number = circular ? 2 : 1;
        concrete.Field("LateralReinf")!.Number = spiral ? 2 : 1;
    }
}
