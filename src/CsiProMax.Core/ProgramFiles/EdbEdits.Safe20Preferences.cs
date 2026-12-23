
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
    static readonly string[] Safe20FramePhis = ["PHITENACI", "PHICOMPACI", "PHISHEARACI"];
    static readonly int[] Safe20FramePhiPlaces = [24, 25, Safe20FramePhiShear];

    (Value Slab, Value Frame) Safe20DesignPreferences()
    {
        var s = Model.Section(8);
        // SAFE 22.7's frame preferences (format 15) hold the three factors at the same places.
        if (!IsSafe20 && !IsSafe227 || s.Field("ConcreteSlab") is not { } slab || EdbModel.SlabPreferenceShift(slab) is null || s.Field("Concrete") is not { Class: "ConcretePreferences", Format: 12 or 15, Items.Count: > Safe20FramePhiShear } frame)
            throw NoTemplate("SAFE 20.1's slab and frame design preferences");
        return (slab, frame);
    }

    /// <summary>Sets one slab design preference by its .e2k word (EdbModel.Safe20SlabPreferenceFields).</summary>
    public void SetSafe20SlabPreference(string word, double value)
    {
        var (slab, frame) = Safe20DesignPreferences();
        if (EdbModel.Safe20SlabPreferenceFields.FirstOrDefault(f => f.Word == word) is not { Word: not null } field) throw Refused($"the slab design preference {word}; the places of the others in SAFE 20.1's record are not known");
        if (!double.IsFinite(value) || value < 0 || word.StartsWith("PHI", StringComparison.Ordinal) && value is (<= 0 or > 1)) throw Refused($"the slab design preference {word} {N(value)}");
        SetDouble(slab.Items![EdbModel.SlabPreferencePlace(slab, field.Field)], value);
        // The form's one factor sets the frame preferences' own too: Phi Shear 27 (slab-pref), and by the same order 24 and 25.
        if (Array.IndexOf(Safe20FramePhis, word) is var phi and >= 0) SetDouble(frame.Items![Safe20FramePhiPlaces[phi]], value);
        if (IsSafe227 || !EdbModel.Safe20ShownSlabPreferences.Contains(word)) NotProven($"slab design preference {field.Key}");
        Changed();
    }

    /// <summary>Sets the design code of the slabs and beams: one choice in SAFE's form, kept in both records.</summary>
    public void SetSafe20DesignCode(string code)
    {
        var (slab, frame) = Safe20DesignPreferences();
        if (!Safe20DesignCodes.Contains(code) || !Safe20DesignCodes.Contains(slab.Items![0].Text)) throw Refused($"the design code {slab.Items![0].Text} to {code}; SAFE 20.1's saves show {string.Join(" and ", Safe20DesignCodes)}");
        SetText(slab.Items![0], code);
        SetText(frame.Items![0], code);
        Changed();
    }
}
