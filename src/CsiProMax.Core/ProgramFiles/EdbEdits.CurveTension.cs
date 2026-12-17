namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>A spline's tension, as ETABS 23.2 Plus keeps it in its CurveData (FINALSAVES2 W17, 2026-12-17: B1 a Spline
    /// Curve through (3000, 500) at tension 0.5): the double's eight bytes in the two whole-number fields after the type,
    /// its low half first (0 and 1071644672 = 0x3FE00000 for 0.5; 0 and 0 for G06b's tension 0).</summary>
    public static double CurveTension(Value curve) =>
        BitConverter.Int64BitsToDouble((curve.Items![2].Number << 32) | (uint)curve.Items[1].Number);

    static void PutTension(Value curve, double tension)
    {
        var bits = BitConverter.DoubleToInt64Bits(tension == 0 ? 0 : tension);
        curve.Items![1].Number = unchecked((int)bits);
        curve.Items[2].Number = (int)(bits >> 32);
    }
}
