# Code map

Which folder holds which part of CSI ProMax, sorted two ways: by the kind of task (what a change is for) and by the
kind of code (what the files are). Each part names the agent in `.claude/agents/` that looks after it. Nothing was
moved to make this map: the tests read many files by their path, so the folders stay as they are and this page is
the way in.

## By the kind of code

### Core: no CSI program, no Windows (`src/CsiProMax.Core/`)

| Folder | What it holds | Agent |
| --- | --- | --- |
| `Model/` | The model in memory (`StructuralModel`), its edits, templates, units, and each program's define, assign, load and form tables (`*Tables.cs`, `ProgramForms.cs`, `SectionDesigner.cs`) | `model-file-formats` (forms: `program-forms`) |
| `E2k/` | ETABS text file: tokenizer, reader, writer, sections | `model-file-formats` |
| `F2k/` | SAFE text file: reader, writer, SAFE's tables | `model-file-formats`, `safe-adapter` |
| `S2k/` | SAP2000 text file: reader, writer | `model-file-formats`, `sap2000-adapter` |
| `CsiTables/` | CSI table text, the tables carried and kept, the model embedded in a pack | `model-file-formats` |
| `Seeds/` | What each program writes by default (`etabs23.e2k`) and the form, overwrite and table lists read from the real programs | `program-forms` |
| `Lateral/` | Seismic and wind codes as the programs list them, the story forces, site coefficients per edition, mass source | `design-codes` |
| `Checks/` | Model checks, quantities, the stability (instability) checker | `results-review-pack` (code limits: `design-codes`) |

### The window and its link (`src/CsiProMax.Assistant/`)

| Folder or file | What it holds | Agent |
| --- | --- | --- |
| `Etabs/` | The link: `CsiProgram` (one row per program), `ICsiLink`, `ComEtabs` (the live API), `MemoryEtabs` (demo), `OfflineEtabs` (Modeler), `ApiPipe`, `EditableTables`, `ProgramCarry`, `ProgramModelOpen` | `csi-api-link` |
| `Etabs/*RoundTrip.cs` | Forms written in and read back in the program | `program-forms` |
| `Tools/Tool.cs`, `ToolCall.cs`, `ApiCall.cs`, `ApiWorkarounds.cs`, `CsiTools.cs`, `ProgramTools.cs` | The tool record, the call into the program, the whole-API tool, calls older versions lack | `csi-api-link` |
| `Tools/*Define*`, `Property*`, `Structure*`, `Edit*`, `Case*`, `FileMenu*`, `Detailing*`, `ModelText*`, `Table*` | Tools that build and change a model | `csi-api-link` (the forms they match: `program-forms`) |
| `Tools/LateralTools.cs`, `SapLateral.cs`, `Etabs/EtabsLateral.cs` | Lateral load patterns set in the program, by code | `design-codes` |
| `Tools/ResultTools.cs`, `DesignResults.cs`, `SlabTables.cs`, `StabilityTools.cs`, `Pack*.cs`, `Readable.cs`, `Verdict.cs` | Results, design ratios, checks, the review pack | `results-review-pack` |
| `Tools/RunTurns.cs` | One Run at a time per program over all Engine windows: the line a second Run waits in | `engine-run` |
| `Panel/Host/EngineWindows.cs`, `AutoSave.cs` | The Engine windows that are open, the model each has, and their recovery copies | `modeler-viewer` |
| `Tools/EngineRun.cs`, `RunMonitor.cs`, `SapFreshProcess.cs`, `Etabs/StatusBarText.cs` | The Engine's Analyze > Run | `engine-run` |
| `Tools/ModelerTools.cs`, `HandModel.cs`, `HandTools.cs`, `Drawing.cs` | The Modeler and modelling by hand | `modeler-viewer` |
| `Tools/CleanUpTools.cs` (Core `Model/ModelCompare.cs`, `UnusedDefinitions.cs`, `RenameMany.cs`, `NamePlaces.cs`) | Compare two model files, delete what nothing uses, rename many at once (Engine Commands, Ctrl+Alt+E) | `modeler-viewer` |
| `Tools/GeoProMaxTools.cs` | Soil pressures out, springs in (GeoProMax) | `safe-adapter` |
| `Packs/` | Packs made by themselves (`AutoPack`), the watcher (`--packs`, opt-in) | `results-review-pack` (watcher: `addon-stability`) |
| `Safe/` | SAFE's own tools, prompt, pack, .f2k probe and rebuild, field steps | `safe-adapter` |
| `Sap2000/` | SAP2000's own link, tools, prompt, pack, table values, field steps | `sap2000-adapter` |
| `Field/` | The field test: steps per program, scratch program, reference data and forms, fuzz | `field-test` |
| `Panel/Etabs/` | Guards around the program: `CrashGuard`, `FreezeCause`, `SwitchGate`, `RunningCall`, `UiCost`, job undo, auto-sync | `addon-stability` |
| `Panel/Chat/`, `Panel/Agent/`, `Panel/Bridge/`, `Panel/Tools/`, `Panel/Settings/`, `Panel/Phone/`, `Panel/Bugs/` | The chat: Claude Code, prompts, the MCP bridge (also the Claude desktop app's: `Bridge/DesktopMcp.cs`, `Bridge/DesktopConfig.cs`, `claude-desktop.ps1`), jobs and workers, the panel's own tools (documents, PDF, Excel, Word, DWG), settings, phone, bug reports | `assistant-panel` |
| `Panel/Host/`, `Panel/UI/` | The window, its menus and forms, theme (CDT SDK), dispatcher | `assistant-panel` (dispatcher: `csi-api-link`; views: `modeler-viewer`) |
| `Panel/Update/`, `Panel/Licensing/`, `Panel/UI/Update*.cs`, `License*.cs` | The updater and licence keys | `install-release-ci` |
| `MenuKeeper.cs`, `PlugInCheck.cs`, `ToolsMenu.cs` | Keeping CSI ProMax in the Tools menus | `addon-stability`, `install-release-ci` |
| `Program.cs` | Start: window, `--selftest`, `--demo`, `--modeler`, `--packs`, `--fieldtest` | `assistant-panel` |

### Everything else

| Path | What it holds | Agent |
| --- | --- | --- |
| `src/CsiProMax.Plugin/`, `Plugin.Safe/`, `Plugin.Sap/` | The Tools menu entries; `Launcher.cs` is shared | `csi-api-link` |
| `src/EtabsApiStub/`, `SafeApiStub/`, `SapApiStub/` | Build-time stand-ins for the programs' API DLLs, never shipped | `csi-api-link` |
| `src/CsiProMax.Viewer/viewer.html` | The Viewer page and the Engine's views (one HTML file) | `modeler-viewer` |
| `src/CsiProMax.Cli/` | `cpm`: make, convert, check, measure | `modeler-viewer` |
| `install.ps1`, `install-no-ai.ps1`, `uninstall.ps1`, `check.ps1`, `keep-plugins.ps1` | Install, check and the Tools menu keeper | `install-release-ci` (keeper's effect on the programs: `addon-stability`) |
| `.github/workflows/`, `scripts/`, `lib/cdt-sdk`, `cdt-sdk.ref` | CI, release, the CDT SDK | `install-release-ci` |
| `tests/CsiProMax.Tests/`, `tests/*.Tests.ps1`, `tests/fixtures/` | Tests that run with no CSI program | every agent adds its own; `change-reviewer` checks them |
| `docs/FIELD-TESTS.md` | The checks to run on a PC with the programs | `field-test` |
| `docs/ETABS-MCP-GAPS.md`, `docs/RESULTS-COVERAGE.md` | What the API cannot do, which results are read | `csi-api-link`, `results-review-pack` |
| `hand-off.md` | Releases and what is still to do (the owner's) | read by all, written by the owner |

## By the kind of task

| Task the project keeps getting | Where the change usually lands | Agent |
| --- | --- | --- |
| A tool call fails or answers wrong in one program or version | `Etabs/`, `Tools/CsiTools.cs`, `Tools/ApiWorkarounds.cs` | `csi-api-link` |
| A model loses something on the way in or out (.e2k, .f2k, .s2k) | `Core/E2k`, `F2k`, `S2k`, `CsiTables`, `Etabs/ProgramCarry.cs` | `model-file-formats` |
| A code value, an edition, a site table, a modifier | `Core/Lateral`, `Tools/LateralTools.cs`, `Tools/SapLateral.cs` | `design-codes` |
| A result is missing, wrong or slow; the pack or the Viewer's data | `Tools/ResultTools.cs`, `Pack*.cs`, `Packs/`, `Core/Checks` | `results-review-pack` |
| The Engine's run is slow, stuck or leaves files held | `Tools/EngineRun.cs`, `RunMonitor.cs`, `Field/ScratchProgram.cs` | `engine-run` |
| ETABS locks, freezes, crashes or loses its Tools menu | `Panel/Etabs`, `Packs/PackWatcher.cs`, `keep-plugins.ps1`, `MenuKeeper.cs` | `addon-stability` |
| A form or menu must match the program field by field | `Core/Model/ProgramForms.cs`, `Seeds/forms-*.txt`, `Etabs/*RoundTrip.cs`, `viewer.html` | `program-forms` |
| Something only SAFE or only SAP2000 does | `Safe/`, `Sap2000/` | `safe-adapter`, `sap2000-adapter` |
| The chat, its jobs, prompts or document tools | `Panel/` | `assistant-panel` |
| The Modeler, the views, the Viewer | `Tools/ModelerTools.cs`, `viewer.html`, `Etabs/OfflineEtabs.cs` | `modeler-viewer` |
| A field test failure, or a new field check | `Field/`, `Safe/SafeFieldSteps.cs`, `Sap2000/SapFieldSteps.cs` | `field-test` |
| Install, update, CI, release | scripts at the root, `Panel/Update`, `.github` | `install-release-ci` |
| Review a branch or PR | anywhere | `change-reviewer` |
