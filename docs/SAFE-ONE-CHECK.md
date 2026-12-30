# One check in SAFE

For a colleague with SAFE 20, 21, 22 or 23. It proves what CSI ProMax shows after a Run of a SAFE model, analysis and design, in one visit
(Ahmed 2026-12-30: "so that we check once"). The script has been tried only against a stand-in for SAFE's API, never in SAFE itself.

## What to do

1. Open **Windows PowerShell** (the 5.1 that comes with Windows, not PowerShell 7). Administrator rights are not needed.
2. Paste this line and press Enter:

   ```
   irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/scripts/check-safe-results.ps1 | iex
   ```

   It takes the newest SAFE on the PC. For another version, enter for example `$safeVersion = "SAFE 21"` on a line before it.
3. If SAFE asks for a licence, answer it yourself. Leave the SAFE window it opens alone until the script says "done".
4. Send back `Downloads\CSI ProMax SAFE check.zip`. If a line in the window says FAILED or STOPPED, send the zip all the same: it holds the log.

It starts a SAFE of its own, which takes one licence while it runs, and closes it at the end. A SAFE that is already open is not touched. It works
on new models and copies only, so no project model is opened or sent. One PC is enough for that version; a second PC with another version proves that one too.

## What it does

| Folder | Model | What it shows |
| --- | --- | --- |
| `thick`, `thin`, `soil` | The three small models made for us in SAFE 20.1, downloaded | The plain results in SAFE 21 to 23 |
| `ends` | Ten portals, each beam with another end: fixed, released in moment, twist, shear or axial force, on moment springs, with a rigid zone of 0.5 and 1. A load case each for a line load, point loads, a point moment, a trapezoid, a side load and temperature | End releases, partial fixity, rigid end zones, point loads |
| `line-springs` | A mat on two beams with line springs | Line springs |
| `slab-kinds` | Flat, drop, stiff, ribbed and waffle slabs on columns | Which kinds are worked out right, which stay with SAFE |
| `RC-PN` | SAFE's own flat slab example (ACI 318), analysed and designed | Slab, strip and punching design |
| `PT-SL` | SAFE's own post-tensioned slab example, analysed and designed | Prestress, and its design |
| `design-settings` | One small model for each of 17 slab design codes, written by CSI ProMax with every setting changed | That SAFE opens our files, reads each setting where we wrote it, and where it keeps the two it has no known place for (Chinese 2010, MinNegRRatio and MinPosRRatio) |
| `large` | A 200 x 200 m slab on 676 columns | Only how long SAFE takes to give each result |

For each: the model, the solver's result files, `numeric results.txt` (SAFE's own answers with every digit), every table of SAFE as CSV with the
names of its columns, and for the two examples `design results.txt`, the tables after design and the designed model.

## By hand, in SAFE 20.1 only (about 20 minutes, after the script)

The script cannot see menus. For these, on a copy of any small model of ours (`RC-PN` from the script's folder is enough):

1. A picture of each with the menu open: File; Edit > Add/Edit Tendons; Assign > Tendon, Tendon Loads and Frame (are Column Section and Beam Section two
   items?); Design > Concrete Slab Design and each menu inside it; and of a result table's Modify/Show Options in Choose Tables.
2. A new model: is "Increase Flexural Rebar For Enhanced Concrete Shear Capacity?" Yes in its slab design preferences?
3. One save, `by hand.FDB`, with: a design strip with User Specified covers; a slab with finite element based overwrites (its own covers, a live load
   reduction factor, PT ignored); a tendon section with a note, another colour and a changed name; a hyperstatic case on Statically Determinant Restraints
   and one with user points; a concrete L, a concrete tee and a steel channel section; a Modal Ritz case.

4. A second save, `by hand 2.FDB`, with: two grid systems; a reference point; a uniform load set; a dimension line; two load cases put in another order;
   and three frames whose End Length Offsets have Self Weight at Auto, Full Length and Clear Length, one each. Then File > Export > its .f2k text file,
   as `by hand 2.f2k`, before anything else is changed.

Send the pictures and the saves with the zip.

## How it is checked here

- Results: `CPM_SAFE_SOLVED=<the unzipped folder> CPM_TESTS="SAFE's own analysed model"` with the tests sets every load case of every call and the load
  tables against SAFE's, and names what differs and by which elements.
- Design: the design tables the Engine shows for the designed models against the CSV files beside them (`tables after design`) and `design results.txt`.
- Design settings: each `<code> read by SAFE.txt` against `<code>.txt`, which has what CSI ProMax wrote; `Chinese 2010 ratios set.FDB` beside
  `Chinese 2010 saved by SAFE.FDB` for the place of the two ratios. The files are made again by the test "the files of the one SAFE check".
- `by hand 2.FDB`: the Engine opens it and reads the same values as `by hand 2.f2k`.
- What agrees is then taken off [NOT-PROVEN.md](NOT-PROVEN.md) for that version of SAFE.
