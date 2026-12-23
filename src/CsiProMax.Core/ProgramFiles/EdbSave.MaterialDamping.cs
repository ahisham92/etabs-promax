using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    const string DampingTable = "Damping Parameters";

    /// <summary>
    /// A material's Damping Parameters row (define_material_data, every-button test, Ahmed 2026-12-06) put on the
    /// material's own line as ETABS's .e2k words it: MATERIAL "4000Psi" MODALRATIO 0.05 (series 3, 149b: ETABS 23.2 saved
    /// SetDamping's modal ratio so, the rest kept 0). The row then goes from the forms' tables: the text model says it, and
    /// the save writes it into the material's damping record (EdbEdits.SetMaterialModalDamping). The viscous
    /// mass and stiffness coefficients stay in the row and are written from it (EdbSave.MaterialChanges.cs).
    /// </summary>
    static void MaterialDampingWords(StructuralModel m)
    {
        foreach (var x in m.Materials)
        {
            if (x.Tables?.GetValueOrDefault(DampingTable) is not [var row]) continue;
            if (row.Keys.Any(k => k is not ("ModalRatio" or "VisMass" or "VisStiff" or "Material" or "Name"))) continue;
            var ratio = 0.0;
            if (!row.ContainsKey("ModalRatio")) continue;
            if (row.GetValueOrDefault("ModalRatio") is { Length: > 0 } t && (!E2kText.TryNumber(t, out ratio) || ratio is < 0 or >= 1)) continue;
            x.Lines.RemoveAll(l => l.Count > 0 && l[0] == "MODALRATIO");
            // ETABS writes the word only for a ratio other than 0 (EdbModel reads the record the same way).
            if (ratio != 0) x.Lines.Add(["MODALRATIO", E2kText.Number(ratio)]);
            foreach (var said in new[] { "ModalRatio", "Material", "Name" }) row.Remove(said);
            if (row.Count == 0) x.Tables!.Remove(DampingTable);
            if (x.Tables!.Count == 0) x.Tables = null;
        }
    }

    /// <summary>The modal damping ratio a material's line gives (0 when it has none, as ETABS's .e2k leaves it out).</summary>
    static double ModalRatio(Material m) => m.Number("MODALRATIO") ?? 0;
}
