# ETABS on release 0.4.114: real models, modelling only (2026-12-08)

PC: Ehab's, ETABS 20.0.0 Ultimate C (API 1.19). No results were tested. Client file names are left out.

## 1. ETABS itself, through its API (the field test, `--program etabs --fieldtest --full --modelling --only etabs`)

| Part | Passed | Failed | Not tested |
| --- | --- | --- | --- |
| This PC and the install | 22 | 0 | 0 |
| The Modeler: every Modeler tool, each change read back, written as .e2k/.s2k/.f2k and reopened | 1,607 | 0 | 0 |
| The open model (reading only) | 0 | 1 | 1 |
| ETABS on a scratch model (a second ETABS window): every tool, each change read back | 5 | 1 | the rest of the part |
| Real models in ETABS (3 real models listed in real-models.txt) | 0 | 0 | all (not reached) |
| **Total** | **1,634** | **2** | **2 counted, plus every step after the hang** |

What failed:

1. **ETABS stopped answering in the scratch window (Critical).** After start, open of the Modeler's .e2k, save and
   the link check (5 passed), the step "put the Modeler's data that ETABS's file has no place for in through
   ETABS's tables and API" made one call that never came back. After 10 minutes the test gave the window up.
   No dialog was left on screen afterwards (the window list showed only ETABS's main window). Because the rest of
   the part runs in that window, **none of the ETABS input tools were run in ETABS this time**, and the real-model
   step, which runs after it, was never reached.
2. The open model could not be read: no ETABS was open when the test started. Not a product fault; listed for
   completeness.

The earlier 0.4.114 run tonight (same PC, ETABS 20, sample models) did get through this step: 275 checks passed and
15 failed in the ETABS window, then it stopped at the 90-minute limit during an analysis. The 15 failures were:
hinge and link form values that do not read back the same; trapezoid and nonprismatic sections; lateral
displacement targets; AS/NZS 1170.2 wind; the number of user points read back for functions; and the analysis
that did not finish.

Reference data gathered on the way (needed things, not results):

- 66 of 66 one-change saves of the scratch model in ETABS 20 (36.9 minutes), for the .EDB writer.
- The scratch model saved by ETABS 20.0 (header "ETABS" / "19.14" / "20.0.0", 10 sections) is **read and written
  back the same** by CSI ProMax's reader.
- **ETABS's own text export could not be made**: "ETABS's API file types cannot be listed here". So on ETABS 20
  no real model can be compared table by table through the program, even when the step is reached.
- **The program's defaults from a new blank model were not gathered**: `InvalidCastException: Unable to cast
  object of type 'System.Text.Json.Nodes.JsonObject' to type 'System.IConvertible'` (a bug in the field test).
- A slab rebar object and its property were not taken through ETABS's tables (EtabsException). This ETABS
  licence has no slab rebar objects; the slab line release was taken.

## 2. The Engine writing straight into real .EDB files (no ETABS running)

### Reading: 114 real .EDB files from the PC, 0 can be changed

| Version | Models | Sections read whole (min-max of 11) | Read as a model (`cpm file-model`) |
| --- | --- | --- | --- |
| ETABS 2016 (16.2.1) | 10 | none: no layouts for 2016 | 0 |
| 18.1.1 | 7 | 0 of 1 | 0 |
| 19.1.0 | 37 | 4-7 | 0 |
| 20.0.0 | 4 | 3-5 | 0 |
| 20.3.0 | 13 | 4-7 | 0 |
| 21.1.0 | 12 | 3-4 | 0 |
| 21.2.0 | 29 | 3-6 | 0 |
| 22.4.0 | 2 | 5 | 0 |
| **All** | **114** | **none whole** | **0 of 114** |

Where each version stops, section by section: [../engine/sections-by-version.md](../engine/sections-by-version.md).

### Every Engine command on real models: all FAILED

The every-command test (`CPM_ENGINE_COMMANDS`, `CPM_COMMANDS_MODEL` set to a real file, a copy) was run on two
real models: a 21.2 model and a 22.4 model.

- Each run made 128 checks before it stopped: **127 FAILED, 1 WRITTEN**. The one written is the .e2k read-back,
  which does not touch the .EDB. Every command failed for the same reason: the model was not read
  ("check: Exception: not read"). Every tool that builds a model then put a new model in place of the one from
  the .EDB ("not on the .EDB: the tool put another model in place of the one read from the .EDB").
- **The test hung (test bug).** After "tool write_export_file writes the page's geometry file", both runs sat idle
  for more than 45 minutes with no CPU use, and were stopped by hand. A model that cannot be read should end
  every remaining case as FAILED, not hang.
- The every-option test (`CPM_EVERY_OPTION`) was never reached. It runs in the same process after the
  every-command test.

## 3. What is missing, for fixing (ETABS)

| # | Gap | Severity | Evidence |
| --- | --- | --- | --- |
| E1 | The Engine cannot change any real ETABS model on this PC: 0 of 114 .EDB files open for change, in every version from 2016 to 22.4 | Critical | section 2 |
| E2 | Record layouts missing or wrong: section 10 (every version), section 8 (records starting with 21, from 21.0), section 9 (starting with 100), section 1 list count, FrameSection 15/18, Function 12, HingeProperty 9, ProjectInformation 3/5, SteelOverwrite 8, `G_62d90d52_...` 1 | Critical | engine/sections-by-version.md |
| E3 | No layouts at all for ETABS 2016 files | Major | 10 models |
| E4 | Real ETABS 20.0 models are not read whole (3-5 of 11 sections), although the scratch model ETABS 20 saved on the same PC is | Major | section 2 |
| E5 | The ETABS window stops answering at "put the Modeler's data that ETABS's file has no place for in through ETABS's tables and API" (ETABS 20), and everything after it in the field test is lost | Critical | section 1 |
| E6 | The real-model step runs only after the scratch window's part, so one hang there leaves real models untested | Major | section 1 |
| E7 | ETABS 20's text export cannot be made through the API, so the field test's real-model comparison cannot run on ETABS 20 | Major | reference data |
| E8 | The program-defaults step fails with InvalidCastException (JsonObject to IConvertible) | Minor | reference data |
| E9 | The every-command test hangs after write_export_file on a model it cannot read, and the every-option test never starts | Major (test) | section 2 |
| E10 | From the earlier run tonight: hinge and link form values that do not read back the same, trapezoid and nonprismatic sections, lateral displacement targets, AS/NZS 1170.2 wind, the count of function user points | Major | earlier 0.4.114 run |
