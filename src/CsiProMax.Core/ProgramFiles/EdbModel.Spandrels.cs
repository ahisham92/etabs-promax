using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A multistory spandrel label read from an .edb (Define > Spandrel Labels, Multi-Story Spandrel): ETABS 23.2 saved
/// CPM-SP2 made multistory in E1 of 2026-12-14 as field 3 of its WallSpandrel@3 record, -1 (True) where every other label
/// of the program's saves (S1 of 00-base, SP1, R33, 165) has 0. The Engine keeps the switch as a Spandrel Label
/// Definitions row (StructureTools), so the file's labels get theirs on reading, as a label made multistory has it.
/// </summary>
public static partial class EdbModel
{
    internal sealed partial class Writer
    {
        /// <summary>A MultiStory row for each spandrel label the file has multistory.</summary>
        void PutSpandrelRows(StructuralModel model)
        {
            foreach (var name in EdbEdits.MultistorySpandrels(s8))
                StructureExtras.Set(model, StructureExtras.SpandrelTable, name, new Dictionary<string, string> { ["MultiStory"] = "Yes" });
            PutWallOverwriteRows(model); // WallOverwrites.cs
        }
    }
}
