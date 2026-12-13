# SAP2000 on release 0.4.114: real models, modelling only (2026-12-08)

PC: Ehab's, SAP2000 24.0.0 Ultimate. No results were tested. Client file names are left out.

## 1. SAP2000 itself, through its API (the field test, `--program sap2000 --fieldtest --full --modelling --only sap2000`)

| Part | Passed | Failed |
| --- | --- | --- |
| This PC and the install | 21 | 0 |
| The Modeler: every Modeler tool, each change read back, written as .e2k/.s2k/.f2k and reopened | 1,607 | 0 |
| The open model (reading only) | 0 | 1 (no SAP2000 was open) |
| SAP2000 on a scratch model: every tool, each change read back | 1 (API file found) | 3 |
| Real models in SAP2000: 3 real models from the PC, then SAP2000's own examples | copy made, each | SAP2000 could not open any of them |

What failed:

1. **SAP2000 24 never answers "start" (Critical).** Each time the test starts a SAP2000 window (the scratch model,
   the Engine's Run, then every real model), SAP2000 opens to "(Untitled)" and the API call does not come back
   within 3 minutes: `EtabsException: SAP2000 did not come back from "start" within 3 minutes. A message may be
   waiting in SAP2000's window ... SAP2000's windows then: 'cSapBaseForm'`. The window list showed no dialog
   in these windows. So **none of SAP2000's input tools were run in SAP2000**, and no real model was opened,
   compared or changed through SAP2000.
2. **Windows left open (Major).** The test does not close a SAP2000 that never answered: 7 SAP2000 processes were
   left running, each "(Untitled)", when the run was stopped by hand after 36 minutes (every start had hung).
3. The open model could not be read: none was open. Not a product fault.

The PC's Windows session was disconnected (`quser`: state Disc) for the whole run. The earlier run tonight stopped
in the same way at start-up or import, so the likely cause is SAP2000 24 waiting on something it shows only on an
active desktop. This needs a rerun with someone signed in at the PC. If it still hangs then, it is a product bug.

## 2. The Engine writing straight into real .SDB files (no SAP2000 running)

### Reading: 61 real .SDB files from the PC, 0 can be changed

| Version | Models | Result of `cpm file-check` |
| --- | --- | --- |
| SAP2000 10.1.1 to 15.2.0 | 60 | "The file's section table is not one this reader knows" (0 sections, or a count in the billions) |
| SAP2000 25.0.0 | 1 | section 1 of 1 not read: a record with an empty class name, format 0, at byte 5,019,421 |
| **All** | **61** | **0 read whole; 0 read as a model (`cpm file-model`)** |

The Engine reads SAP2000 26.3 files (and the 24 files the field test makes). There was no real 24 or 26 model on
the PC.

### Every Engine command on a real model: the test crashed

The every-command and every-option tests (`CPM_SAP_BUTTONS`, `CPM_SAP_OPTIONS` and `CPM_SAP_COMMANDS`, run on a
copy of the 25.0 model) stopped at once:

```
Unhandled exception. System.Exception: not read by CSI ProMax itself
   at SdbButtonTests.Fresh(String model, String& work)   SdbButtonTests.cs:line 303
   at SdbButtonTests.Calls(String model)+MoveNext()      SdbButtonTests.cs:line 349
   at SdbButtonTests.All()+MoveNext()                    SdbButtonTests.cs:line 16
```

The test reads the model while it lists its cases, so a model it cannot read ends the whole run, with no row per
command. It should list each command as FAILED with the reason.

## 3. What is missing, for fixing (SAP2000)

| # | Gap | Severity | Evidence |
| --- | --- | --- | --- |
| S1 | The Engine cannot change any real SAP2000 model on this PC: 0 of 61 .SDB files | Critical | section 2 |
| S2 | No reader for SAP2000 files before 24: 60 models from 10.1 to 15.2 fail on the section table | Major | section 2 |
| S3 | SAP2000 25.0: a record with an empty class name (format 0) is not known, at byte 5,019,421 of section 1 | Major | section 2 |
| S4 | SAP2000 24 does not answer the API's start through CSI ProMax on this PC (session disconnected), so no SAP2000 button was tested in the program | Critical until rerun | section 1 |
| S5 | SAP2000 windows that never answered are left running (9 when the run was stopped) | Major | section 1 |
| S6 | The SAP2000 every-command test crashes on a model it cannot read, instead of failing each command by name | Major (test) | section 2 |
| S7 | From the earlier 0.4.114 run on the real pile model: 14 refused (seismic and wind codes with no save to learn from, hinges, damper/rubber/frequency-dependent links, Plate-Thick shells, shell assigns: mass, offsets, springs, auto mesh, edge constraints) | Major | earlier run |
