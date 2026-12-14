using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// File > Project Information and File > Comments and Log, as ETABS 23.2 saved them in E8 of pc-captures/tonight
/// (2026-12-14: E8-1 Client Name, Project Name, Engineer and Model Description; E8-2 one line added to the log).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The Project Information fields whose place in the file a save of ETABS's own has shown: section 1's
    /// ProjectInformation record, by field (E8-1: 1 Client Name, 2 Project Name, 6 Engineer, 10 Model Description;
    /// series 3, 116: Title1 Company Name; Title2 is the text file's MODELNAME). The other fields are refused by name.</summary>
    public static readonly IReadOnlyDictionary<string, string> ProjectInfoPlaces = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["ClientName"] = "1", ["ProjectName"] = "2", ["CompanyName"] = "Title1", ["Engineer"] = "6", ["ModelName"] = "Title2", ["ModelDesc"] = "10",
    };

    /// <summary>Puts the Project Information fields given (by field key). An empty Company Name is "~NothingString~", as
    /// ETABS keeps it in a model that never had one; the other fields are "" then (E8-0).</summary>
    public void SetProjectInformation(IReadOnlyDictionary<string, string> values)
    {
        foreach (var (key, value) in values)
        {
            if (!ProjectInfoPlaces.TryGetValue(key, out var place)) throw Refused($"the Project Information field {key}");
            SetText(At(1, "/2/ProjectInformation@6/" + place), value.Length == 0 && place == "Title1" ? "~NothingString~" : value);
        }
        Changed();
    }

    /// <summary>Puts the model's comments and log (section 11's text). ETABS keeps it as one text that starts with a line
    /// break, each line ended by CR LF but the last, and adds its own "File saved as" line on each of its saves (E8-2).</summary>
    public void SetLog(IReadOnlyList<string> lines)
    {
        var s11 = Model.Section(11);
        if (s11.Items is not [{ Kind: Kind.Text } log, ..]) throw NoTemplate("the comments and log");
        SetText(log, "\r\n" + string.Join("\r\n", lines));
        Changed();
    }
}
