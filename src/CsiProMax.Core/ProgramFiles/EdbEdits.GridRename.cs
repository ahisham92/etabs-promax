namespace CsiProMax.ProgramFiles;

/// <summary>
/// A grid system renamed (Define > Grid System Data > Modify, define_grids system_name). ETABS 23.2's FS19 of
/// 2026-12-16 (VD02-spandrel with its system G1 renamed CPM-G1) changed only the GridSystem@2 record's Name field
/// (section 1 field 35): no grid line, story or object names its system by name.
/// </summary>
public sealed partial class EdbEdits
{
    public void RenameGridSystem(string from, string to)
    {
        if (string.IsNullOrEmpty(to)) throw Refused("a grid system with no name");
        if (GridSystems().Any(g => g.Field("Name")!.Text == to)) throw Refused($"a second grid system named {to}");
        SetText(GridSystem(from).Field("Name")!, to);
        Changed();
    }
}
