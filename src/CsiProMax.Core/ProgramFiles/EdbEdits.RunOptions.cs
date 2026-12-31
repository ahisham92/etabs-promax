using CsiProMax.E2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The Set Analysis Options forms' items the run record holds, by the keys of the program's tables, at the places
/// EdbModel.OptionRows and the analysis options' writer read them from (ETABS 23.2's edits3, tables-a and tables-b saves); and
/// the two inclination tolerances of the dimension record. SAFE's files hold the same records with the same defaults, but no
/// SAFE save changed one, so SAFE's are said "not proven" (SAFE single changes, 2026-12-23).
/// </summary>
public sealed partial class EdbEdits
{
    public void SetRunOption(string key, string value)
    {
        var run = Model.Section(1).All("RunArray").ToList();
        if (run.Count != 1 || EdbModel.RunBytes(run[0]) is not { Length: >= 189 } now) throw NoTemplate("the run options record");
        var fields = new RunFields(run[0].Items!.Skip(2));
        int Whole(int least, int most) => E2kText.TryNumber(value, out var v) && v == Math.Floor(v) && v >= least && v <= most ? (int)v : throw Refused($"the analysis option {key} {value}");
        double Size() => E2kText.TryNumber(value, out var v) && v > 0 ? v : throw Refused($"the analysis option {key} {value}");
        double Ratio() => E2kText.TryNumber(value, out var v) && v is >= 0 and <= 1 ? v : throw Refused($"the analysis option {key} {value}");
        byte Yes() => value.ToUpperInvariant() switch { "YES" => 1, "NO" => 0, _ => throw Refused($"the analysis option {key} {value}") };
        int Choice(params (string Word, int Number)[] choices) => choices.FirstOrDefault(c => c.Word.Equals(value, StringComparison.OrdinalIgnoreCase)) is { Word: not null } c ? c.Number
            : throw Refused($"the analysis option {key} {value}; it is one of {string.Join(", ", choices.Select(x => x.Word))}");
        void Int(int at, int v) => fields.Put(at, BitConverter.GetBytes(v));
        void Number(int at, double v) => fields.Put(at, BitConverter.GetBytes(v));
        switch (key)
        {
            case "SolverOpt": Int(5, Choice(("Standard", 0), ("Advanced", 1), ("Multithreaded", 2))); break;
            case "AnalysisPro": Int(20, Choice(("Auto", 0), ("GUI Process", 1), ("Separate Process", 2))); break;
            case "NumParallel": Int(24, Whole(-64, 256)); break;
            case "NumAThreads": Int(166, Whole(-64, 256)); break;
            case "MaxFileSize": Int(170, Whole(0, int.MaxValue)); break;
            case "NumDThreads": Int(174, Whole(-64, 256)); break;
            case "NumRThreads": Int(178, Whole(-64, 256)); break;
            case "UseMMFiles": Int(now.Length - 10, Choice(("Program Determined", 0), ("Yes", 1), ("No", -1))); break;
            case "AllowDiff": fields.Put(now.Length - 6, [Yes()]); break;
            case "ReinfSource": fields.Put(121, [(byte)Choice(("User and Designed", 1), ("Quick", 2))]); break;
            case "TopBarSize" or "BotBarSize":
                var bar = EdbModel.BarNames(Model.Section(PropertiesSection)).IndexOf(value) + 1;
                if (bar == 0) throw Refused($"the cracking bar {value}, which is not a rebar size of the model");
                Int(key == "TopBarSize" ? 125 : 137, bar);
                break;
            case "TopSpacing": Number(129, Size()); break;
            case "BotSpacing": Number(141, Size()); break;
            // The places EdbModel.OptionRows reads them from: edits3/106 changed the first, tables-a the second.
            case "MinTenRat": Number(149, Ratio()); break;
            case "MinCompRat": Number(157, Ratio()); if (value != "0") NotProvenInEtabs("the least compression rebar for cracking"); break;
            // 0 within the elements, 1 as separate links with tangent stiffness damping (edits3/103, analysis-options ao-1).
            case "ModelOpt": fields.Put(108, [(byte)Choice(("WithinElements", 0), ("SeparateLink", 1))]); break;
            case "PropDampOpt": if (value != "TangentStiff") throw Refused($"hinge damping {value}; ETABS's saves showed TangentStiff"); break;
            case "MeshOpt": fields.Put(28, [(byte)Choice(("Rectangular", 1), ("General", 3))]); break;
            case "FloorMesh": Number(48, Size()); break;
            case "WallMesh": Number(56, Size()); break;
            case "MergeJoints": fields.Put(72, [Yes()]); fields.Put(188, [Yes()]); break;
            // 6 where it is on and 0 where it was taken off (F05, ETABS 23.2, 2026-12-31); byte 187 stays 1 in both.
            case "Localized": fields.Put(36, [(byte)(Yes() == 1 ? 6 : 0), 0, 0, 0]); break;
            default: throw Refused($"the analysis option {key}");
        }
        NotProven($"analysis option {key}");
        Changed();
    }

    /// <summary>The largest inclination of a column and of a beam or floor (Preferences - Tolerance): fields 2 and 3 of the
    /// dimension record, 1 and 20 in RC-PN as in SAFE 20.1's own export of it.</summary>
    public void SetInclinationTolerance(string key, double value)
    {
        var at = key switch { "MaxInclVertCol" => 2, "MaxInclHorzBmFlr" => 3, _ => throw Refused($"the tolerance {key}") };
        if (value is not (> 0 and <= 90)) throw Refused($"the tolerance {key} {N(value)}");
        if (Model.Section(1).Items?.FirstOrDefault(v => v.Class == "DimensionData") is not { Items.Count: > 3 } dims || dims.Items[at].Kind != Kind.Double) throw NoTemplate($"the dimension record's {key}");
        SetDouble(dims.Items[at], value);
        NotProven($"tolerance {key}");
        Changed();
    }
}
