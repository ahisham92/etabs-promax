using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public static partial class EdbModel
{
    sealed partial class Writer
    {
        /// <summary>The analysis options, kept in the run record (RunArray, in section 1). Learnt from ETABS 23.2's
        /// analysis-options capture (edb-older-versions/samples/analysis-options, ao-0 to ao-2, Ahmed 2026-12-04) against
        /// the text file ETABS saved with each: field 1 is the active degrees of freedom (UX UY UZ RX RY RZ, 1 = active);
        /// the fields after it are read as the bytes the file holds, since the layout's split of them is not the
        /// program's: byte 28 the floor mesh type (1 rectangular, 3 general), doubles at 48 and 56 the floor and wall
        /// largest mesh size, a double at 74 the P-delta tolerance, byte 82 the P-delta method (0 none, 1 non-iterative
        /// on mass, 2 iterative on loads) and byte 108 whether hinges are modelled in links. The P-delta load factors
        /// are the load patterns' own (LoadPattern PDeltaFactor). Values no capture has shown (a rectangular mesh that is
        /// not localized, another hinge damping option) are left out rather than guessed: their line then shows as missing.</summary>
        void AnalysisOptions()
        {
            if (s1.Items?.FirstOrDefault(v => v.Class == "RunArray") is not { } run) return;
            Heading("ANALYSIS OPTIONS");
            var dof = List(run, 1);
            string[] names = ["UX", "UY", "UZ", "RX", "RY", "RZ"];
            if (dof.Count == names.Length)
                Line("ACTIVEDOF", Q(string.Join(' ', names.Where((_, i) => dof[i].Number != 0))));
            // A model first made in an older version (Example01, ETABS 2016) holds two texts in this run where a model made
            // in 23.2 holds a 0 byte for each (reader thread, 2026-12-04): they are counted as that one byte, so the places
            // after them stay those of the program's own saves.
            var bytes = Bytes([.. run.Items!.Skip(2).Select(v => v.Kind == Kind.Text ? new Value { Kind = Kind.Byte, Number = 0 } : v)]);
            if (bytes.Length < 189) return;
            if (bytes[108] == 1) Line("MODELHINGESINLINKS", Q("Yes"), "HINGEDAMPINGOPTION", Q("KT"));
            else if (bytes[108] == 0) Line("MODELHINGESINLINKS", Q("No"));
            var tolerance = BitConverter.ToDouble(bytes, 74);
            switch (bytes[82])
            {
                case 0: Line("PDELTA", "METHOD", Q("NONE")); break;
                case 1: Line("PDELTA", "METHOD", Q("NONITERATIVE")); break;
                case 2:
                    Line("PDELTA", "METHOD", Q("ITERATIVE"), "TOL", N(tolerance));
                    foreach (var p in Records(s6, 0).Where(p => p.Field("PDeltaFactor")!.Double != 0))
                        Line("PDELTA", "LOAD", Q(p.Field("Name")!.Text), "FACTOR", N(p.Field("PDeltaFactor")!.Double));
                    break;
            }
            var (floor, wall) = (BitConverter.ToDouble(bytes, 48), BitConverter.ToDouble(bytes, 56));
            switch (bytes[28])
            {
                case 3: Line("AUTOMESHOPTIONS", "MESHTYPE", Q("GENERAL"), "FLOORMESHMAXSIZE", N(floor), "WALLMESHMAXSIZE", N(wall)); break;
                // Rectangular: whether floor meshing is localized and joints merged. Merging is byte 72 or byte 188 (A36-Part4
                // has both 0 with "No", ao-1 both 1 with "Yes"); localizing is "Yes" in every file seen, with bytes 24, 121
                // and 187 all 1. Written only while those agree, until a capture tells them apart.
                case 1 when bytes[72] == bytes[188] && bytes[72] <= 1 && bytes[24] == 1 && bytes[121] == 1 && bytes[187] == 1:
                    Line("AUTOMESHOPTIONS", "MESHTYPE", Q("RECTANGULAR"), "LOCALIZEDFLOORMESHING", Q("Yes"), "FLOORMESHMERGEJOINTS", Q(bytes[72] == 1 ? "Yes" : "No"),
                        "FLOORMESHMAXSIZE", N(floor), "WALLMESHMAXSIZE", N(wall));
                    break;
            }
        }
    }
}
