# CSI ProMax: notes for Claude Code

CSI ProMax is an AI assistant for ETABS, SAP2000 and SAFE (C#, .NET 8): one core, one adapter per program. The README
says what each part does; [docs/CODE-MAP.md](docs/CODE-MAP.md) says which folder holds which part and which agent
looks after it. Read both before a change that spans more than one folder.

## Agents

Each kind of task this project keeps getting has an agent of its own in `.claude/agents/`. Hand a task to the one
whose part it is; for a change that crosses parts, the first agent named does the work and asks the others to review.

| Task | Agent |
| --- | --- |
| The link to a running CSI program: API calls, the plug-in entries, threads, calls an older version lacks | `csi-api-link` |
| .e2k / .f2k / .s2k read and write, CSI table text, the Modeler's model, lossless round trips | `model-file-formats` |
| Seismic and wind codes, design-code values per edition, site coefficients, stiffness modifiers | `design-codes` |
| Analysis and design results, checks, the review pack, its timing | `results-review-pack` |
| Engine Analyze > Run: the program started on its own, run copies, mesh, run window | `engine-run` |
| ETABS locked, frozen or slow because of CSI ProMax; watchers, keepers, pop-ups, processes | `addon-stability` |
| A program's forms and menus copied field by field, and their round trips | `program-forms` |
| SAFE's own tools, prompt and .f2k build | `safe-adapter` |
| SAP2000's own tools, link, prompt and .s2k | `sap2000-adapter` |
| The chat window: Claude Code, the tool registry, MCP bridge, jobs, prompts, settings, documents in and out | `assistant-panel` |
| The Modeler, the Engine's views, the Viewer page, the `cpm` command line | `modeler-viewer` |
| The field test that runs on a PC with the programs | `field-test` |
| Install, uninstall, check and keeper scripts, the updater, releases, CI, licence keys | `install-release-ci` |
| Reviewing a change or a PR against the house rules and the tests | `change-reviewer` |

## House rules (every agent keeps these)

- **Licensing.** CSI ProMax never bypasses, emulates or works around CSI licensing. A licence box is never answered.
- **Results come from the program.** Analysis and design values are read from the program's own tables. The
  assistant never computes them; check limits are the engineer's, or defaults each answer names.
- **Codes.** The app is general: every code and edition keeps its own correct values, the same ones the CSI programs
  build in. Never copy a value from one edition to another. Mahmoud's library (ASCE 7-16, ACI 318M-19, ACI 318-25 and more) is in
  `C:\Users\maabdelwahab\Documents\Claude\Code-Database` on his PC; cite the clause for every value you add.
- **Only changes that help.** Suggest and make only changes that improve the connection with the CSI programs or
  the app's stability. Keep behaviour unchanged in a tidy-up.
- **Other people's work.** Never change or remove what another user added unless Ahmed (the owner) says so.
  Work on a branch and open a PR; never commit to `main`.
- **Versions.** Don't bump versions, tag, or add a release to `hand-off.md`; the owner's build thread does that.
  Check `hand-off.md` "Still to do" first: some work is on hold until Ahmed restarts it.
- **ETABS has no undo.** A tool that deletes, saves or runs is `Ask.Always`; a tool that changes the model is
  `Ask.Changes`; only a tool that only reads is `Ask.Never`.
- **Each program's own words.** Shared code never writes "ETABS" in a string: say `Csi.Name` or the link's
  `Program.Name`; a line that means ETABS itself ends with `// ETABS itself` (a test checks this).
- **Tables by the program's list.** Never `ReadTable("a name typed in")` in shared code; take the name from the
  program's table list (`ResultTools.Read`, `Tables()`).
- **Message boxes** in the panel (`Panel/`) are the CDT SDK's, never `System.Windows.MessageBox.Show` (a test checks this).
- **Ending a process** is done in one place, `Field/ScratchProgram.cs` behind `MayEnd`. Starting a program through
  its API (`ApplicationStart()`) always keeps its plug-in lists (`KeptPlugIns.Take` / `PutBack`).
- **Numbers** in model files are culture-invariant (`E2kText.Number`), so a German or Arabic Windows writes the same.
- **Installing on a PC is one PowerShell command** (Mahmoud, 2026-11-28, a fixed rule). Anything that has to be
  installed, updated, turned on or off on an engineer's PC is given as a PowerShell line to paste, as the README's
  `irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/install.ps1 | iex` is. Never steps to click
  through, a file to copy by hand, or an .exe. Say whether it needs Windows PowerShell 5.1 or PowerShell 7, and
  keep it working without administrator rights.
- **Style.** Plain English in comments, summaries and docs, as the owner writes them: what it does and why, with who
  asked and when ("Ahmed 2026-11-27") for a rule that came from a field report.

## Build and test

```
dotnet build CsiProMax.sln
dotnet run --project tests/CsiProMax.Tests      # custom runner: Test("name", () => ...), no xUnit
pwsh -File tests/install.Tests.ps1              # and check / keep-plugins / window .Tests.ps1
```

The cloud container cannot download the .NET SDK, so a PR is checked by GitHub Actions (`.github/workflows/ci.yml`:
core on Ubuntu, Windows, assistant publish). Many tests read the source by its path (`tests/CsiProMax.Tests/SourceText.cs`,
`File.ReadAllText(Path.Combine(root, "src/..."))`): **moving or renaming a source file breaks them**, so a file
move is its own PR with the tests updated in it, and only with the owner's agreement.
