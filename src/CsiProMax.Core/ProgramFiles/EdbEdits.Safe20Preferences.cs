using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAFE 20.1's Design > Concrete Slab/Beam Design > View/Revise Preferences, from Ehab's slab-pref, slab-pref-cover and
/// slab-pref-code saves of RC-PN (issue 784, 2026-12-22). OK in that form also set items of the concrete frame preferences
/// nobody typed (seismic category B to D, Design for BCCR, the spiral factor 0.75 to 0.65 and others): the form's own
/// side effect, which the Engine does not repeat, so only what the engineer sets changes.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The codes SAFE 20.1's saves show; the others are written by the record's own order (EdbModel.Safe20Codes).</summary>
    static readonly string[] Safe20ShownCodes = ["ACI 318-19", "ACI 318-14"];

    /// <summary>The frame preferences' three AS 3600 factors, one set for every edition: OK in SAFE's form wrote the slab's
    /// AS 3600-2018 factors there (slab-pref-code: 0.8, 0.6, 0.7 to 0.85, 0.65, 0.75).</summary>
    static readonly int[] Safe20FrameAsPhis = [30, 31, 32];

    /// <summary>The frame preferences' factor for shear and torsion, which the form's one Phi Shear sets too (slab-pref).</summary>
    const int Safe20FramePhiShear = 27;
    static readonly string[] Safe20FramePhis = ["PHITENACI", "PHICOMPACI", "PHISHEARACI"];
    static readonly int[] Safe20FramePhiPlaces = [24, 25, Safe20FramePhiShear];

    (Value Slab, Value Frame) Safe20DesignPreferences()
    {
        var s = Model.Section(8);
        // SAFE 22.7's frame preferences (format 15) hold the three factors at the same places.
        if (!IsSafe20 && !IsSafe227 || s.Field("ConcreteSlab") is not { } slab || EdbModel.SlabPreferenceShift(slab) is null || s.Field("Concrete") is not { Class: "ConcretePreferences", Format: 12 or 15, Items.Count: > 32 } frame)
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

    /// <summary>Sets one of the form's other items (EdbModel.Safe20SlabChoiceFields), at the places SAFE's record gives them.</summary>
    public void SetSafe20SlabChoice(string word, string value)
    {
        var slab = Safe20DesignPreferences().Slab;
        var rebars = Model.Section(PropertiesSection).Field("Rebars")?.Items ?? throw NoTemplate("the rebar size list");
        if (!EdbModel.Safe20SlabChoices(slab, rebars).Exists(c => c.Word == word)) throw NoTemplate($"the slab design preference {word}");
        Value At(int place) => slab.Items![EdbModel.SlabPreferencePlace(slab, place)];
        void Stress(int at, byte[] with)
        {
            var run = new RunFields(EdbModel.SlabStressItems(slab));
            run.Put(at, with);
        }
        double Fraction() => E2k.E2kText.TryNumber(value, out var v) && v is >= 0 and <= 1 ? v : throw Refused($"the slab design preference {word} {value}");
        switch (word)
        {
            case "BARSIZE": At(EdbModel.SlabBarAt).Number = rebars.FindIndex(b => b.Field("Name")?.Text == value) + 1 is > 0 and var bar ? bar : throw new InvalidDataException($"The file has no rebar size {value}."); break;
            case "INNERLAYER": At(EdbModel.SlabLayerAt).Number = value switch { "A" => 1, "B" => 2, _ => throw Refused($"the inner slab rebar layer {value}") }; break;
            case "SLABTYPE": At(EdbModel.SlabTypeAt).Number = value switch { "One Way" => 1, "Two Way" => 2, _ => throw Refused($"the slab type {value}") }; break;
            case "USERSTRESS": Stress(0, [value switch { "Yes" => 1, "No" => 0, _ => throw Refused($"the user's own stress limits {value}") }]); break;
            case "INITCONCRAT": Stress(EdbModel.SlabRatioByte, BitConverter.GetBytes(Fraction())); break;
            case "LLFRACTION": Stress(EdbModel.SlabFractionByte, BitConverter.GetBytes(Fraction())); break;
            default: throw Refused($"the slab design preference {word}");
        }
        NotProven($"slab design preference {EdbModel.Safe20SlabChoiceFields.First(f => f.Word == word).Key}");
        Changed();
    }

    /// <summary>Sets the design code of the slabs and beams: one choice in SAFE's form, kept in both records by its name.
    /// The code's factors are at the places the record keeps for them, with the code's own values.</summary>
    public void SetSafe20DesignCode(string code)
    {
        var (slab, frame) = Safe20DesignPreferences();
        if (EdbModel.Safe20CodeOf(code) is not { } to || to.Only227 && IsSafe20) { SetSafe20CodeName(slab, frame, code); return; }
        var editions = EdbModel.Safe20CodeOf(slab.Items![0].Text) is { } from && from.Aci && to.Aci;
        foreach (var (key, at, own) in editions ? [] : to.Factors)
        {
            // Picked now, a code starts with its own factors; every file seen keeps exactly these.
            if (slab.Items![EdbModel.SlabPreferencePlace(slab, at)] is not { Kind: Kind.Double } held) throw NoTemplate($"the slab design factor {key} of {to.Code}");
            SetDouble(held, own);
        }
        SetText(slab.Items![0], to.InFile);
        SetText(frame.Items![0], to.InFile);
        SetSafe20FrameAsPhis(slab, frame, to);
        if (!Safe20ShownCodes.Contains(to.Code)) NotProven($"slab design code {to.Code}");
        Changed();
    }

    /// <summary>The codes of the form's list these two versions have not got yet, by CSI's release notes (csiamerica.com, read
    /// 2026-12-23): CSA A23.3-19 came in SAFE 20.3, ACI 318-25 in 23.0, KDS 14 20 00:2022 in 23.2. The 2023 Eurocode came in
    /// ETABS 23.2, and SAFE's notes name none. // ETABS itself</summary>
    static readonly string[] AfterSafe22Codes = ["ACI 318-25", "Eurocode 2-2023", "KDS 14 20 00:2022"], AfterSafe20Codes = [.. AfterSafe22Codes, "CSA A233-19"];

    /// <summary>Sets a design code whose own factors' places are not known (EdbModel.Safe20Codes has the others): its name alone, in both records. SAFE 20.1's own save
    /// of a changed code (slab-pref-code) changed the two names and no factor, as each code's own values stand beside each
    /// other in the record, so another code of the form's list is its name too: said to be not proven (Ahmed 2026-12-23).</summary>
    void SetSafe20CodeName(Value slab, Value frame, string code)
    {
        if (!CsiProMax.Model.ProgramForms.Codes(CsiProMax.Model.ProgramOptions.Safe, "slab").Contains(code)) throw Refused($"the design code {code}, which SAFE's slab design has not got");
        if ((IsSafe20 ? AfterSafe20Codes : AfterSafe22Codes).Contains(code)) throw Refused($"the design code {code}, which is newer than SAFE {(IsSafe20 ? "20.1" : "22.7")}");
        NotProven($"the design code {slab.Items![0].Text} changed to {code}");
        SetText(slab.Items![0], code);
        SetText(frame.Items![0], code);
        Changed();
    }

    /// <summary>Sets one factor of the file's design code by its table's field (ACI's go by their .e2k words above).</summary>
    public void SetSafe20CodeFactor(string code, string key, double value)
    {
        var (slab, frame) = Safe20DesignPreferences();
        if (EdbModel.Safe20CodeOf(code) is not { Aci: false } of || of.InFile != slab.Items![0].Text || of.Factors.FirstOrDefault(f => f.Key == key) is not { Key: { Length: > 0 } } factor) throw Refused($"the slab design preference {key} of {code}");
        // SP 63's gamma b are factors on the strength, so one below 1 is right (0.9); so is China's importance factor of a minor building (GB 50010-2010 3.3.2).
        if (!double.IsFinite(value) || value <= 0 || key.StartsWith("Phi", StringComparison.Ordinal) && value > 1 || key.StartsWith("Gamma", StringComparison.Ordinal) && !of.Code.StartsWith("SP 63", StringComparison.Ordinal) && key != "Gamma0" && value < 1) throw Refused($"the slab design preference {key} {N(value)} of {code}");
        SetDouble(slab.Items![EdbModel.SlabPreferencePlace(slab, factor.Field)], value);
        SetSafe20FrameAsPhis(slab, frame, of);
        NotProven($"slab design preference {key} of {of.Code}");
        Changed();
    }

    /// <summary>Sets an item of the form that is no factor (EdbModel.Safe20Items), by its table's field and text.</summary>
    public void SetSafe20CodeItem(string code, string key, string value)
    {
        var (slab, frame) = Safe20DesignPreferences();
        var name = $"the slab design preference {key} {value} of {code}";
        if (EdbModel.Safe20CodeOf(code) is not { } of || of.InFile != slab.Items![0].Text || EdbModel.Safe20Items.FirstOrDefault(i => i.Key == key && i.Codes?.Contains(of.Code) != false) is not { } item) throw Refused(name);
        if (item.How == 'W')
        {
            var field = EdbModel.Safe20ItemField(slab, frame, item) ?? throw NoTemplate($"the slab design preference {key}");
            field.Number = Array.FindIndex(item.Words!, w => w.Equals(value, StringComparison.OrdinalIgnoreCase)) is >= 0 and var at ? at + item.First : throw Refused($"{name}; it is one of {string.Join(", ", item.Words!)}");
        }
        else
        {
            if (!E2k.E2kText.TryNumber(value, out var number) || number is < 0 or > 1000 || key == "PatLLF" && number > 1) throw Refused(name);
            if (item.How == 'S') new RunFields(EdbModel.SlabStressItems(slab)).Put(1 + 8 * item.At, BitConverter.GetBytes(number));
            else SetDouble(EdbModel.Safe20ItemField(slab, frame, item) ?? throw NoTemplate($"the slab design preference {key}"), number);
        }
        NotProven($"slab design preference {key}");
        Changed();
    }

    static void SetSafe20FrameAsPhis(Value slab, Value frame, EdbModel.Safe20Code code)
    {
        if (!code.Code.StartsWith("AS 3600", StringComparison.Ordinal)) return;
        for (var k = 0; k < 3; k++) SetDouble(frame.Items![Safe20FrameAsPhis[k]], slab.Items![code.Factors[k].Field].Double);
    }
}
