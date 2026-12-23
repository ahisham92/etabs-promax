namespace CsiProMax.ProgramFiles;

/// <summary>
/// A response spectrum load's angle read from an .edb: ETABS 23.2 saved CPM-RSA at angle 30 (FS04 of 2026-12-16, RS.SetLoads
/// on VD02-spandrel) as a double from byte 3 of the load's field 13 to the end of field 17, where the layout splits the
/// record's real fields otherwise (fields 16 and 17 read 62 and 64, the double's top bytes 0x3E 0x40); 0 in every other load.
/// </summary>
public static partial class EdbModel
{
    internal static double SpectrumAngle(Value load) =>
        load.Items is { Count: > 17 } f ? BitConverter.ToDouble(Bytes(f[13], f[14], f[15], f[16], f[17]), 3) : 0;
}
