# 0.4.114 test reports: real models, modelling only (2026-12-08)

Release 0.4.114 (tag v0.4.114), installed on Ehab's PC (ETABS 20.0.0 Ultimate C, SAP2000 24.0.0 Ultimate,
SAFE Post Tensioning 20.1.0). The test was asked to cover every input button, every read and every write on real
models, for ETABS, SAP2000 and SAFE, creating models but not testing results. Nothing was fixed. Client model files
and their names are left out.

- [etabs/REPORT.md](etabs/REPORT.md): ETABS, 10 gaps (E1-E10)
- [sap2000/REPORT.md](sap2000/REPORT.md): SAP2000, 7 gaps (S1-S7)
- [safe/REPORT.md](safe/REPORT.md): SAFE, 9 gaps (F1-F9)
- [engine/sections-by-version.md](engine/sections-by-version.md): where the Engine's file reader stops, per program version
- [engine/coverage.md](engine/coverage.md): every Engine command and option, and the case that tries it
- [RERUN-2026-12-13.md](RERUN-2026-12-13.md): the rerun with the PC signed in: the "stopped answering" was an import error box

## The main finding

**The Engine cannot change any of the 443 real models on the PC.** It opens a model file for change only when it
reads every section whole and writes it back byte for byte. No real file passed:

| Program | Real models | Versions on the PC | Read whole | Read as a model |
| --- | --- | --- | --- | --- |
| ETABS (.EDB) | 114 | 2016, 18.1, 19.1, 20.0, 20.3, 21.1, 21.2, 22.4 | 0 | 0 |
| SAP2000 (.SDB) | 61 | 10.1 to 15.2, 25.0 | 0 | 0 |
| SAFE (.FDB) | 268 (plus 1 open in SAFE 20.1) | 2016, 20.1, 20.3, 21.0, 21.1, 21.2, 22.1, 22.4 | 0 | n/a |

The Engine's layouts are built from ETABS 23.2, SAP2000 26.3 and SAFE 20.1/23 files. There is no such ETABS or
SAP2000 real model on this PC. The SAFE 20.1 real model does not pass either: 4 of 11 sections. The nearest are
SAFE 20.3 and 22.4, 2 to 4 sections short. The same gaps repeat across versions: section 10 is never read whole,
section 8 stops on a record starting with 21 from 21.0 on, and FrameSection, Function and HingeProperty formats
change at 21.x and 22.4 ([engine/sections-by-version.md](engine/sections-by-version.md)).

So every Engine command run on a real model ends FAILED, for one reason (the model is not read):

| Program | Every-command / every-option test on real models (copies) | Outcome |
| --- | --- | --- |
| ETABS | Every command on a 21.2 model and on a 22.4 model | 127 FAILED, 1 WRITTEN (the .e2k read-back) each, then the test hung |
| SAP2000 | Every command and option on the 25.0 model | The test crashed before its first case |
| SAFE | Every option on a 22.4 and a 21.2 model | 158 of 158 FAILED; stopped by hand (about 14 hours to finish) |

## The programs themselves, through their API

The field test was run for each program, modelling only, one at a time (it refuses to run two at once on one PC),
with real models listed for it. The PC's Windows session was disconnected (nobody signed in at the screen).

| | ETABS 20 | SAP2000 24 | SAFE 20.1 |
| --- | --- | --- | --- |
| This PC and the install | 22 passed | 21 passed | 22 passed |
| Modeler: every tool, read back, written and reopened as .e2k/.s2k/.f2k | 1,607 passed | 1,607 passed | 1,607 passed |
| The open model, reading only | none open | none open | 26 passed (a real model) |
| Scratch window: start, open/build, save, link | 5 passed | **start never answered** | 6 passed |
| Every input tool in the program, read back | **not run: ETABS stopped answering** at the step that puts data through its tables and API | **not run: SAP2000 never answered start** | **not run: SAFE stopped answering** on the table import that builds the model |
| Real models opened in the program | not reached | 3 real + 4 examples: a copy made, then SAP2000 never answered start | none taken (needs an .f2k beside the .FDB); SAFE's 2 examples: read and written by the Engine, 111 and 147 table differences on the round trip |

Creating a model from scratch works in the Modeler (1,607 of 1,607 in each run) and opens and saves in ETABS 20.
**Not one input tool of any of the three programs could be run inside the program in this run.** Each program
stopped answering at one call, and the field test gives up the whole window when that happens.

## What is needed before the next run

1. Rerun SAP2000 and SAFE (and ETABS) with someone signed in at the PC, so that a dialog can show and be answered.
   Note what each program shows at the step that hung.
2. Real models in the versions the Engine reads (ETABS 23.2, SAP2000 26.3), or layouts for the versions in use
   (ETABS 19.1/21.2, SAFE 20.3/21.x), before any real-model write can be tested.

## How it was run

- In the programs: `dotnet CsiProMax.dll --program <p> --fieldtest --full --modelling --only <p> --no-window`, one
  program after another, with `%LOCALAPPDATA%\CsiProMax\real-models.txt` listing 3 real ETABS and 3 real SAP2000
  models.
- Engine reading: `cpm file-info`, `cpm file-check` and `cpm file-model` (built from tag v0.4.114) on every
  .EDB/.SDB/.FDB under the PC's project folders (443 files).
- Engine writing: `CsiProMax.Tests` from tag v0.4.114 with `CPM_ENGINE_COMMANDS` + `CPM_COMMANDS_MODEL` (ETABS),
  `CPM_SAP_BUTTONS` + `CPM_SAP_OPTIONS` + `CPM_SAP_COMMANDS` (SAP2000), `CPM_SAFE_OPTIONS` + `CPM_SAFE_COMMANDS`
  (SAFE), each on copies of real models.
- The whole test suite from tag v0.4.114 (Linux, no CSI program): 904 of 905 passed. The one failure ("SAFE plug-in
  still 0.4.5 under a 0.4.40 window ... hands its work to the newest downloaded copy") was a network reset in the
  sandbox. Coverage: every Engine command and option has a case (ETABS 1,193, SAP2000 1,117, SAFE 948).
