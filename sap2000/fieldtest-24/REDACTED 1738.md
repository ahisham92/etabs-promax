# What was changed in this copy

A shareable copy of `Field test SAP2000 2026-12-22 1738.zip` (SAP2000 24.0.0 Ultimate, Release build of main 76fac018
after #1087, #1090 and #1092, installed CSI ProMax 0.4.118), made 2026-12-23. The original zip is unchanged on Ehab's PC
(SHA-256 bc435708c3d4b8fc087ab0018645a113fdcf4ca54616c6f90a29dfdd43729e04).

Replaced in every text file: the CSI licence number, this PC's CSI ProMax code, the Windows user name and the
OneDrive/organisation folder names (`<licence number removed>`, `<PC code removed>`, `<user>`, `<OneDrive folder>`,
`<organisation>`), the user's own model folder (`<user folder>`) and a person's name in one model file name
(`[name removed]`). Nothing else: every failed step's message, return code and SAP2000 read-back value is as the test
wrote it.

Left out: `files/Failure pictures/` (program screenshots), `logs/` (the updater's state file), the folders of the user's
three own models (FLAT SLAB, Elevated Tank, Flat Slab [name removed]; their lines stay in the report), the four CSI
verification models' binaries under `files/real models/` (.sdb, $2k, s2k, e2k, xml, cpms; they ship with SAP2000 24),
every review pack (`*.cpmx`) and Viewer page (`* viewer.html`).
