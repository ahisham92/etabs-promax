# What was changed in this copy

This is a shareable copy of `Field test SAP2000 2026-12-15 1129.zip`, made 2026-12-16. The original zip is unchanged on
Ehab's PC (SHA-256 350527a4989120c8162d83d135b9e6b6ef4ee4527cad1f9f62291551edfb4c95).

Replaced in every text file (report, logs, tables, .s2k/.$2k/.e2k/.f2k, csv, xml, json, html):
- the CSI licence number in SAP2000's Program Control → `<licence number removed>`
- the Windows user name and the OneDrive/organisation folder names → `<user>`, `<OneDrive folder>`, `<organisation>`
- the folder the user's own models came from → `<user folder>`
- a person's name in one model file name → `[name removed]`

Nothing else was changed: every failed step's message, return code and SAP2000 read-back value is as the test wrote it.

Left out:
- `files/Failure pictures/` (40 copies of one SAP2000 screenshot): real program pictures stay out of the public repo.
- `files/real models/FLAT SLAB`, `Elevated Tank`, `Flat Slab [name removed]`: the user's own models (the report keeps
  their failed-step messages: SAP2000 could not open the file the Modeler wrote, it answered 1).
- The four CSI verification models (AA 2015 AFD Ex008, AISC LRFD-93 SFD Ex002, Example 1-029a, TS 500-2000 CFD Ex001):
  only their text evidence is kept (table differences, instability check, results check, progress, SAP2000's .LOG/.OUT).
  The models themselves ship with SAP2000 24.
- Every review pack (`*.cpmx`) and Viewer page (`* viewer.html`): they held the Windows user name, and the run was --no-pack.

Replaced copy, 2026-12-23: this PC's CSI ProMax code is now `<PC code removed>` in the .md and inside the zip. Nothing else was changed.
