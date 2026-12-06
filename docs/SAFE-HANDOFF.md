# SAFE: hand-off (2026-12-06)

Ahmed 2026-12-06: a colleague takes over the SAFE work. This note records where it stands.

## Done
- **The SAFE .FDB writer is on, for proven edits only.** `EdbEdits.SafeProven` is true, and `EdbSave.SafeWrites` lists the steps a SAFE file takes:
  - load patterns, combinations, concrete, frame sections, slab properties and linear static cases;
  - point and area springs, joint restraints and joint forces.

  Each step was written into the 12 SAFE 23.01 project files and into SAFE 22.7's and 23.1's own saves from the colleague's field test. Each output was read back with `cpm file-check`, and every section was written back byte for byte. It was also read back with `cpm file-model`, which shows the change and nothing else. Every other step on a SAFE file is refused by name (PR 619).
- **The proof can be re-run.** `cpm file-edit <in.FDB> <out.FDB> --safe "<edit>"`, then `cpm file-check` and `cpm file-model` on the output.
- **The field test keeps going when SAFE refuses floors** (PR 616). Each one-change save in `Field/ModellingCaptures.FileEdits` is isolated, and the state SAFE refused is saved into `program-files\SAFE-<ver>\edits\00 floors refused\`.
- **The blank SAFE model gets the grid's "Model Datum" at the floors' level.** The tables go in one at a time when the one import is refused, and the import's own verdict comes first in the report (PR 591).
- **Reading:** SAFE 22.7 and 23.1 .FDB files are read whole, 11 of 11 sections byte for byte.

## Open
- **Object edits on a SAFE .FDB are refused.** This covers new and deleted frames and areas, areas' sections, loads and modifiers, strips, groups and grids. `cpm file-edit --safe` names why: SAFE's objects take other names, and the shapes of SAFE's joint and group records are unknown.
- **The colleague's next run is the final proof.** It is Help > "Run modelling field test for all programs" on a release with PRs 591, 616 and 619. It should bring SAFE's own one-change saves (`program-files\SAFE-<ver>\edits\NN ...`) to teach the object edits.
- **SAFE refusing the floors is unproven.** In the field test's blank model, SAFE 22.7 and 23.1 refused every floor at Z = 3.2, which was every failure in the 2026-12-05 20:13 report. PR 565 (AddByPoint) and PR 591 (Model Datum) are the candidate fixes.
- **SAFE 20.1 .FDB is read in part** (7 of 11 sections). `ConcretePreferences` format 12 is not known yet, and neither are sections 1, 3 and 10. SAFE 20.1 takes the .f2k path for saves (older versions go through text).

## Files
- Colleague zips: Ahmed's Downloads, `Field test SAFE 2026-12-05 1228_4621.zip` (SAFE 20.1) and `Field test SAFE 2026-12-05 2013.zip` (SAFE 22.7/23.1).
- SAFE 23.01 project files: the project's `pc-captures/safe-samples/fdb-v23.01`. These are client files: never put them in the repo.
- Code: `src/CsiProMax.Core/ProgramFiles/EdbEdits*.cs`, `EdbSave.cs` (`SafeWrites`), `src/CsiProMax.Core/Seeds/layouts-safe.txt`, `src/CsiProMax.Assistant/Safe/F2kRebuild.cs`, `SafeStory.cs`, `Field/ScratchProgram.cs` and `Field/ModellingCaptures.cs`.
