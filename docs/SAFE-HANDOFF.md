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
- **SAFE 20.1 .FDB is read and written (Ehab, 2026-12-06).** All 14 SAFE 20.1 files from Ehab's PC (the field test's scratch model and the safe-PT-SL and safe-RC-PN samples as SAFE 20.1 saved them), and 24 one-change saves SAFE 20.1 made on his PC, read 11 of 11 sections byte for byte. SAFE 20.1 writes file format 19.16; its own lines are in `layouts-safe.txt`. The Engine opens these files itself (the header names SAFE 20.1 second: `ProgramModelOpen.SafeVersion`). `EdbSave.Safe20Writes` lists the steps written into them: load patterns, linear static cases, linear add combinations, point and area springs, joint restraints and joint forces. Each was opened by SAFE 20.1 itself through its API, read back, and the file with all of them was analysed (return 0). SAFE 20.1 closed at once on ETABS 23.2's combination and spring records, so those are now written in SAFE 20.1's own formats (Combo@8, PointSpringProperty@4, AreaSpringProperty@6), matching SAFE 20.1's own saves record for record. The scripts that drove SAFE 20.1 are in Ehab's `F:\TCC\CSI ProMax SAFE\scripts`; each starts a SAFE 20.1 window of its own, never the engineer's, and puts the [PlugIn] list back.
- **SAFE 20.1 object edits are written (Ehab, 2026-12-06).** The 20 one-change saves in Ehab's `F:\TCC\CSI ProMax SAFE\safe20-edits` (RC flat slab) taught them. Each step is written by the Engine into the save before it, and the result matches SAFE 20.1's own save record for record. Rounding in the last digit, the per-save counters, the detailing JSON and the display caches of section 1 are the only differences. The steps on `Safe20Writes` now also cover:
  - new beams, with new joints or between existing points, and new floors with their corner joints;
  - deleted beams and floors, including a floor in a group;
  - groups, including members added in the same save;
  - gravity line loads on frames (SAFE keeps them as direction 10), area loads, and area property and frame section changes;
  - new concrete (Takeda, simple curve, one curve, as SAFE makes it), rectangular concrete sections (FrameSection@14, SAFE's series formula for J, principal angle 90 when I33 is larger), and slab properties;
  - a force on a joint drawn in the same save.

  All 19 steps write with no refusal, both one by one and all at once from the first save. The Engine's files were opened by SAFE 20.1 itself through its API: the objects, concretes, rectangles, patterns, combinations and groups read back. The files with every step (all-15, all-19, chain-19) were analysed, each returning 0 (`safe20-run4.log`, `safe20-run5.log`). The test `SAFE 20.1 .FDB: each of SAFE 20.1's one-change saves ...` repeats the writing when `CPM_SAFE20_EDITS` names that folder.
- **SAFE 20.1: columns, walls, openings, more loads and analysed models (Ehab, 2026-12-06).** SAFE 20.1 made 16 more one-change saves on the same RC flat slab, in Ehab's `F:\TCC\CSI ProMax SAFE\safe20-edits3`. They were driven by `scripts\safe20-edits3.ps1` in a SAFE 20.1 window of its own. The Engine now writes these too, record for record:
  - a column drawn below the slab, with its plan point, column bay and two joints, the base pinned;
  - a wall property (format 8: thickness at 39) and a wall drawn below, in wall bay list 5;
  - a slab opening, in null-area bay list 7;
  - a drop property and a drop panel;
  - gravity, local-2 and point loads on a beam;
  - a wall deleted with its pinned base corners;
  - a change to an analysed model. The results are cleared as SAFE 20.1 clears them on unlock (`AnalysisResults.Safe20Clear`): cases are marked not run, the combinations' run marks go back to 0, and the mesh stays. The run's second `~LLRF` pattern and its `~LLRF` case stay too, as in all 59 of SAFE 20.1's later saves that began from its analysed RC-PN file (2026-12-23); in this pair, unlocked after a run, SAFE dropped them, and nothing known in the file tells the two apart.
  SAFE 20.1 opened all 16 of the Engine's files through its API (`safe20-run6.log`). The files with every step, the wall deleted, and the analysed model edited were analysed, and each returned 0.
- **SAFE 20.1: springs, modifiers, releases and more (Ehab, 2026-12-06).** safe20-edits4 (14 one-change saves by `scripts\safe20-edits4.ps1`) taught the Engine these edits:
  - an area spring (soil support) assigned to a slab: Shell@28 field 32, read as AREAASSIGN SPRINGPROP;
  - a point spring assigned to a joint: Joint field 13, eight bytes, read as POINTASSIGN SPRINGPROP;
  - slab and beam modifiers (the beam's at 128);
  - a beam end release (SAFE's six label slots at 56, read too);
  - a temperature load on a slab;
  - a deleted combination, and a slab property's new thickness.

  SAFE 20.1 opened every file (`safe20-run7.log`) and read the slab's spring back.
- **SAFE 20.1: moved points, patterns in use, footings and mats (Ehab, 2026-12-06).** These come from safe20-edits5 (`scripts\safe20-edits5.ps1`):
  - **A beam end moved in plan.** SAFE renames the point to the next number and the beam to the next label, and may give the old name to the next point drawn. The Engine reads the file as after the move, then moves the point in place (`Safe20MovePoint`) and relabels the beam, as SAFE does.
  - **A load pattern still in use is deleted** with its frame, area and joint loads (`RemovePatternLoads`), and its case.
  - **Footing and mat slab properties** (slab types 6 and 5) and a footing.
  - **A new frame's modifiers** are written.
  - **New objects' corners are found by place on SAFE 20.1, never by name.**
  - **A new concrete's mass is SAFE's:** g to 7 significant digits, the mass cut to 10.
- **SAFE 20.1: design strips (Ehab, 2026-12-06).** These come from safe20-edits6 (`scripts\safe20-edits6.ps1`):
  - A SAFE strip record is read with its joints' story; SAFE's record has no story field.
  - A new one-segment strip copies the existing strip that runs most nearly the same way, then takes its own name, joints, coordinates, widths and stations. Each station keeps SAFE's own cut design record (`S_StripStationCutDesign@5`); the ETABS one (@6) made SAFE 20.1 close.
  - SAFE 20.1 opened the file, listed the new strip, analysed it and ran the slab design, all returning 0 (`safe20-run10.log`). The station design values differ from SAFE's save until SAFE runs its design, because SAFE fills them then.
- **SAFE 20.1: a column's top moved in plan (Ehab's friend, 2026-12-06).** From safe20-edits4/12, rerun with `SetSelected(name, true, 0)`. SAFE puts the top joint on a new plan point, takes the column's bay out of the column bays and makes the frame a brace (D1) from the old point to the new one. The Engine reads the file as after the move and writes it the same way (`Safe20MoveColumnTop`), local axes to the last digit. SAFE 20.1's check of the Engine's file is in `safe20-run11.log`.
- **Not done on SAFE 20.1, by design:**
  - **Colours of new definitions.** SAFE gives them in no order that its saves repeat: CPM-B1 and CPM-R1, both the 79th frame section, got different colours. A colour does not change the model.
  - **Braces and ramps.** SAFE 20 has neither; its frames are beams and columns.
- **Reading fixes for SAFE 20.1** (`layouts-safe.txt`):
  - A frame's hinge record ends at its overwrite; the frame keeps point loads (137), line loads (138) and then a byte.
  - An analysed area keeps its mesh points and elements where `b*26` stood. Nine empty `Y(b)` keep every later field in place.
  - All 54 SAFE 20.1 files read 11 of 11 sections byte for byte.
- **Still open on SAFE 20.1:**
  - Colours of new definitions: SAFE cycles them from a start that changes between sessions, so no save can repeat them.
  - Strips of more than one segment are written by SAFE only.
  - SAFE 23's object edits need SAFE 23's own one-change saves. Ehab's PC has SAFE 20 only.

## Files
- Colleague zips: Ahmed's Downloads, `Field test SAFE 2026-12-05 1228_4621.zip` (SAFE 20.1) and `Field test SAFE 2026-12-05 2013.zip` (SAFE 22.7/23.1).
- SAFE 23.01 project files: the project's `pc-captures/safe-samples/fdb-v23.01`. These are client files: never put them in the repo.
- Code: `src/CsiProMax.Core/ProgramFiles/EdbEdits*.cs`, `EdbSave.cs` (`SafeWrites`), `src/CsiProMax.Core/Seeds/layouts-safe.txt`, `src/CsiProMax.Assistant/Safe/F2kRebuild.cs`, `SafeStory.cs`, `Field/ScratchProgram.cs` and `Field/ModellingCaptures.cs`.
