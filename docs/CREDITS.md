# Whose work is in CSI ProMax

- **Structa, now Cobalt** (github.com/cubicrootofi, by Joey), used with its author's permission, given to Ahmed on
  2026-12-06 and again on 2026-12-31 for a public repository:
  - the frame and thin shell formulas in `src/CsiProMax.Core/ProgramFiles/SolvedFrames.cs` and `SolvedShells.cs` follow
    its solver (`engine/src/analysis.rs` and `shell.rs`), as its author worked them out; the C# is CSI ProMax's own;
  - where a modal case's mass ratios are in the "Case" result file (`RunResults.cs`) was first seen by its author;
  - the AVI file of File > Create Video (`etfAvi` in `viewer.html`) follows its `AnimationVideoWriter.cs`;
  - reading the other load cases after a Run while the user works (`laterAhead` in `viewer.html`) is its `ResultPreload.cs`.

Its results reader (`EtabsY.Reader`) was in CSI ProMax from 2026-12-06 to 2026-12-31. CSI ProMax's own `RunResults`
took its place (Ahmed 2026-12-31), learnt from the result files alone.
