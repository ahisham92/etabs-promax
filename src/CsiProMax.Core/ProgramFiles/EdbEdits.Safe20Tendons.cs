using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A SAFE 20.1 tendon's strands, jacking stress and losses changed in place, as SAFE 20.1 saved them (Ehab's saves of RC-PN
/// with one drawn tendon, issue 784, 2026-12-21): tendon-2.FDB changed only the tendon's Strands (2 to 4) and its load's
/// stress (216000 to 200000 psi); tendon-loss.FDB changed only the load's loss type (Fixed 2 to Detailed 3), SAFE's own
/// Detailed values being already in the record. The load is ETABS's S_TendonLoad@1: jacking stress, loss type, then the
/// percent, fixed and detailed records, each kept as it is when another method is chosen.
/// </summary>
public sealed partial class EdbEdits
{
    const int Safe20TendonList = 6;

    public void SetSafe20TendonLoad(string name, string story, int strands, double stress, SlabDefs.TendonLoss loss)
    {
        if (!IsSafe20) throw Refused($"tendon {name} changed in place in a file other than SAFE 20.1's");
        var storyPlace = Stories().FindIndex(s => s.Field("Name")!.Text == story) + 1;
        var tendon = List(ObjectsSection, Safe20TendonList, "tendons").FirstOrDefault(t => t.Class == "S_TendonObject" && t.Field("Name")?.Text == name && t.Field("Story")?.Number == storyPlace)
            ?? throw Refused($"tendon {name} at {story}, which the file has not got");
        if (strands < 1) throw Refused($"tendon {name} with {strands} strands");
        var lossType = loss.Method switch { "Percent" => 1, "Fixed" => 2, "Detailed" => 3, _ => 0 };
        if (lossType == 0) throw Refused($"tendon {name} with {loss.Method} losses");
        if (tendon.Field("Load") is not { Class: "S_TendonLoad" } load || load.Field(loss.Method) is not { Class: not null } record)
            throw NoTemplate($"tendon {name}'s load record with its {loss.Method} losses");
        tendon.Field("Strands")!.Number = strands;
        SetDouble(load.Field("Stress")!, stress);
        load.Field("LossType")!.Number = lossType;
        if (lossType == 3)
            foreach (var (field, value) in new[] { ("Curvature", loss.Curvature), ("Wobble", loss.Wobble), ("AnchorSlip", loss.AnchorSlip), ("ElasticShort", loss.ElasticShortening),
                ("Creep", loss.Creep), ("Shrinkage", loss.Shrinkage), ("Relaxation", loss.Relaxation) })
                SetDouble(record.Field(field)!, value);
        else
        {
            SetDouble(record.Field("Stressing")!, loss.Stressing);
            SetDouble(record.Field("LongTerm")!, loss.LongTerm);
        }
        Changed();
    }
}
