namespace CsiProMax.ProgramFiles;

public static partial class SdbSave
{
    /// <summary>A user hinge's place and length in the words of SAP2000's own export (NQ1, 2026-12-23): DistFromEnd is the distance from an end offset, and
    /// one of the two lengths where the hinge has its own. Earlier Engine files said AbsDistI, AbsDistJ, Relative and Absolute.</summary>
    static Dictionary<string, string> HingePlaceAsExported(Dictionary<string, string> row)
    {
        var r = new Dictionary<string, string>(row, StringComparer.OrdinalIgnoreCase);
        if (S(r, "DistType") is "AbsDistI" or "AbsDistJ") r["DistType"] = r["DistType"][^1] + "EndOffset";
        if (S(r, "HgeDistrTyp") == "") r["HgeDistrTyp"] = "User Defined"; // SAP2000's own export has no such field in this table
        if (S(r, "DistType") == "") r["DistType"] = "RelDist";
        if (S(r, "LenOWType") is "Relative" or "Absolute") r["LenOWType"] = r["LenOWType"][..3] + "Len";
        if (S(r, "LenOWType") == "") r["LenOWType"] = "None";
        if (S(r, "SaveFibResp") == "") r["SaveFibResp"] = "Yes";
        if (S(r, "DistFromEnd").Length == 0 && S(r, "AbsDist") is { Length: > 0 } d) r["DistFromEnd"] = d;
        r.Remove("AbsDist");
        if (r["DistType"] == "RelDist") r.Remove("DistFromEnd"); else { r.Remove("RelDist"); r.TryAdd("DistFromEnd", "0"); }
        if (r["LenOWType"] != "RelLen") r.Remove("LenOWRel");
        if (r["LenOWType"] != "AbsLen") r.Remove("LenOWAbs");
        return r;
    }
}
