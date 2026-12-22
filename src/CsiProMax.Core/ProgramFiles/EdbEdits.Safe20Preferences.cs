
namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAFE 20.1's Design > Concrete Slab/Beam Design > View/Revise Preferences, from Ehab's slab-pref, slab-pref-cover and
/// slab-pref-code saves of RC-PN (issue 784, 2026-12-22). OK in that form also set items of the concrete frame preferences
/// nobody typed (seismic category B to D, Design for BCCR, the spiral factor 0.75 to 0.65 and others): the form's own
/// side effect, which the Engine does not repeat, so only what the engineer sets changes.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The codes SAFE 20.1's saves show; the same words in the slab and the frame preferences.</summary>
    static readonly string[] Safe20DesignCodes = ["ACI 318-19", "ACI 318-14"];

    /// <summary>The frame preferences' factor for shear and torsion, which the form's one Phi Shear sets too (slab-pref).</summary>
    const int Safe20FramePhiShear = 27;

    (Value Slab, Value Frame) Safe20DesignPreferences()
    {
        var s = Model.Section(8);
        if (!IsSafe20 || s.Field("ConcreteSlab") is not { Class: "ConcreteSlabPreferences", Format: 12, Items.Count: > 107 } slab || s.Field("Concrete") is not { Class: "ConcretePreferences", Format: 12, Items.Count: > Safe20FramePhiShear } frame)
            throw NoTemplate("SAFE 20.1's slab and frame design preferences");
        return (slab, frame);
    }

    /// <summary>Sets one slab design preference by its .e2k word (EdbModel.Safe20SlabPreferenceFields).</summary>
    public void SetSafe20SlabPreference(string word, double value)
    {
        var (slab, frame) = Safe20DesignPreferences();
        if (EdbModel.Safe20SlabPreferenceFields.FirstOrDefault(f => f.Word == word) is not { Word: not null } field) throw Refused($"the slab design preference {word}; SAFE 20.1's saves show Phi Shear and the top clear cover");
        if (!double.IsFinite(value) || value < 0 || word == "PHISHEARACI" && value is (<= 0 or > 1)) throw Refused($"the slab design preference {word} {N(value)}");
        SetDouble(slab.Items![field.Field], value);
        if (word == "PHISHEARACI") SetDouble(frame.Items![Safe20FramePhiShear], value);
        Changed();
    }

    /// <summary>Sets the design code of the slabs and beams: one choice in SAFE's form, kept in both records.</summary>
    public void SetSafe20DesignCode(string code)
    {
        var (slab, frame) = Safe20DesignPreferences();
        if (!Safe20DesignCodes.Contains(code) || !Safe20DesignCodes.Contains(slab.Field("Code")!.Text)) throw Refused($"the design code {slab.Field("Code")!.Text} to {code}; SAFE 20.1's saves show {string.Join(" and ", Safe20DesignCodes)}");
        SetText(slab.Field("Code")!, code);
        SetText(frame.Field("Code")!, code);
        Changed();
    }
}
