# What was changed in this copy

A shareable copy of `Field test SAP2000 2026-12-21 1010.zip` (SAP2000 24.0.0 Ultimate, main dd88eaa after #1042), made
2026-12-21. The original zip is unchanged on Ehab's PC (SHA-256
923407311d6480d9a5ee56884665f689d92a9809ecd14739cd274dd1281938b5).

Replaced in every text file: the CSI licence number, the Windows user name and the OneDrive/organisation folder names
(`<licence number removed>`, `<user>`, `<OneDrive folder>`, `<organisation>`), the user's own model folder
(`<user folder>`) and a person's name in one model file name (`[name removed]`). Nothing else: every failed step's
message, return code and SAP2000 read-back value is as the test wrote it.

Left out: `files/Failure pictures/` (program screenshots), the user's three own models (FLAT SLAB, Elevated Tank, Flat
Slab [name removed]; their failure lines stay in the report), the four CSI verification models' binaries (.sdb, $2k, s2k,
e2k, xml, cpms; they ship with SAP2000 24), every review pack (`*.cpmx`) and Viewer page (`* viewer.html`).

Kept for each CSI example: `model table differences after the carry step.txt`, `model table differences.txt`,
`result differences.txt`, the instability checks, `tables listed after the program's run.txt`, each run's
`results so far.txt` / `results check.txt` / `progress.txt`, and every `.LOG` / `.OUT` the runs left. Only AA 2015 Ex008's
carried run left a `.LOG`/`.OUT` (`AA 2015 AFD Ex008 (CSI ProMax run).LOG/.OUT`); the carried runs of the other three
left none in the test folder. The report has only a summary of what was put back
("... after putting back N row(s) of N table(s)"); the test saved no file with the full "put back what the text file
does not carry" answers or the Engine run window's lines.

Replaced copy, 2026-12-23: this PC's CSI ProMax code is now `<PC code removed>` in the .md and inside the zip. Nothing else was changed.
