# SAFE on release 0.4.114: real models, modelling only (2026-12-08)

PC: Ehab's, SAFE Post Tensioning 20.1.0. No results were tested. Client file names are left out.

## 1. SAFE itself, through its API (the field test, `--program safe --fieldtest --full --modelling --only safe`)

A real model was open in SAFE 20.1 for the whole run: an older office model, saved by this SAFE 20.1.

| Part | Passed | Failed | Not tested |
| --- | --- | --- | --- |
| This PC and the install | 22 | 0 | 0 |
| The open real model (reading only): info, stories, frames, areas, points, restraints, sections, materials, patterns, cases, combinations, tables, slab properties, the SAFE overview and check-report tools | 26 | 0 | 0 |
| The Modeler: every Modeler tool, each change read back, written as .e2k/.s2k/.f2k and reopened | 1,607 | 0 | 0 |
| SAFE on a scratch model: every tool, each change read back | 6 | 2 | 0 |
| SAFE's own example models (2) through SAFE and the Engine | 14 | 4 | 0 |
| The Run form's version picker | 0 | 0 | 1 (only one SAFE on the PC) |
| **Total (run ended 2026-12-08 06:00)** | **1,675** | **6** | **2** |

What failed:

1. **SAFE 20.1 stops answering when the Modeler's .f2k tables are imported into a blank model (Critical).** The
   scratch window started, a blank model was made and saved, and the link read it (6 passed). Then "build the
   Modeler's model from cpm-field-test.f2k in it through the API" failed: `EtabsException: SAFE has still not come
   back from the last call (import the file's tables). A message may be waiting in SAFE's window ... SAFE's windows
   then: 'SAFE Post Tensioning 20.1.0 - cpm-field-test-...'`. The scratch window was then closed without saving.
   Because the editing tools run on that built model, **no SAFE input tool was run in SAFE this time**.

SAFE did start and answer in the disconnected Windows session, unlike SAP2000. So the import hang is not only the
session. The earlier 0.4.114 run tonight ended with 20 passed and 6 failed in SAFE. That run stopped in the
same place, at start-up or import.

2. **The Engine's Run in SAFE stopped at the same import (Critical).** "CSI ProMax Engine in SAFE: Run Analysis brings
   the results back ..." failed with the same EtabsException on `cpm-engine-run.f2k`.
3. **SAFE's own example models lose design preference rows on the round trip (Major).** The real-model step found no
   real client model it could take (it needs an .f2k beside an .FDB), so it used SAFE's two example models. Both opened
   in SAFE, passed find_instabilities, were read by CSI ProMax and written by the Engine (7 steps passed each). The
   table check then failed:
   - `safe-RC-PN.f2k`: 111 differences after putting back 1 row of 1 table, for example "Concrete Frame Design
     Preferences - ACI 318-08: row Step-by-Step - All|Yes|No|Yes|B is gone | ... row Step-by-Step - All|Yes|Yes|Yes|D
     was added".
   - `safe-PT-SL.f2k`: 147 differences after putting back 2 rows of 2 tables, the same design preference rows first.
4. Both example models also failed the results comparison (60,959 and 99 differences). Results were out of scope for
   this test, so these are listed only for completeness. The 99 differences on `safe-PT-SL` are model rows (steel W
   sections in "Frame Section Property Definitions - Summary" gone), not result values.

No reference data was gathered from SAFE in this run ("nothing was gathered").

## 2. The Engine writing straight into real .FDB files (no SAFE running)

### Reading: 268 real .FDB files from the PC, plus the open SAFE 20.1 model, 0 can be changed

| Version | Models | Sections read whole (min-max of 11) |
| --- | --- | --- |
| SAFE 2016 (16.02) | 34 | 0 of 1: the first record, at byte 51, is not read |
| SAFE 20.1.0 (the open model, saved by this PC's SAFE 20.1) | 1 | 4 |
| 20.3.0 | 156 | 7-9 |
| 21.0.0 | 1 | 6 |
| 21.1.0 | 38 | 5-6 |
| 21.2.0 | 31 | 3-6 |
| 22.1.0 | 2 | 6 |
| 22.4.0 | 6 | 7-8 |
| **All** | **269** | **none whole** |

Where each version stops: [../engine/sections-by-version.md](../engine/sections-by-version.md). SAFE 20.3 and 22.4
are the closest, 2 to 4 sections short. Section 10 is not read in any version.

### Every Engine option on real models: all FAILED

The SAFE every-option test (`CPM_SAFE_OPTIONS` and `CPM_SAFE_COMMANDS`) was run on two real project models, a 22.4
model and a 21.2 model (copies):

- 158 option cases ran in 70 minutes. **All 158 FAILED** with "not read by CSI ProMax itself". The 10 checks that
  passed were the SAFE 20.1 fixture tests in the same run, not real-model cases.
- The run was stopped by hand: 948 options on two models, failing the same way, would take about 14 hours.
- The every-command test, which runs after the option cases, was not reached.

## 3. What is missing, for fixing (SAFE)

| # | Gap | Severity | Evidence |
| --- | --- | --- | --- |
| F1 | The Engine cannot change any real SAFE model on this PC: 0 of 269 .FDB files, including one saved by the SAFE 20.1 the Engine supports | Critical | section 2 |
| F2 | Real SAFE 20.1 files are not read whole (4 of 11 sections), although the 20.1 files of the earlier tests are | Critical | section 2 |
| F3 | Record layouts missing or wrong: section 10 (every version), section 8 (records starting with 21, from 21.0), section 4 at 20.3 (record starting with 19), FrameSection 15/18, Function 12, HingeProperty 9, StressStrainCurve 6, PunchResult 2, `G_2463542F_...` 1, a text length in section 10 at 22.1 | Critical | engine/sections-by-version.md |
| F4 | No layouts for SAFE 2016 files (34 models) | Major | section 2 |
| F5 | SAFE 20.1 does not come back from the table import that builds the Modeler's model in a blank model, so no SAFE tool is tested in SAFE | Critical | section 1 |
| F8 | SAFE's design preference rows (Concrete Frame Design Preferences - ACI 318-08, Step-by-Step) change on the .f2k round trip; steel W sections are lost from the PT example | Major | section 1 |
| F9 | The real-model step takes a client .FDB only when an .f2k sits beside it, so none of the 268 real SAFE models was taken | Major | section 1 |
| F6 | The every-option test spends about 25 seconds a case on a model it cannot read: it should refuse the model once and list every case as FAILED | Minor (test) | section 2 |
| F7 | From the earlier 0.4.114 runs: the SAFE 23.2 writer is not switched on (0 of a real 23.2 model's cases written); the SAFE 20.1 test file 74 written, 60 refused, 20 failed; the SAFE every-command run stops because the test model has no beams; a new SAFE model from scratch cannot be saved as .FDB yet | Major | earlier run |
