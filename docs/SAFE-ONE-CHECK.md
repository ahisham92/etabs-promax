# One check in SAFE

For a colleague with SAFE 20, 21, 22 or 23. It proves what CSI ProMax shows after a Run of a SAFE model, analysis and design, in one visit
(Ahmed 2026-12-30: "so that we check once"), and its forms, settings and files with it. The script has been tried only against a stand-in for SAFE's API, never in SAFE itself.

## What to do

About 15 minutes of your time: 10 at the start, 5 at the end. In between SAFE works alone, we expect for one to one and a half hours (an estimate:
the check has never run in SAFE).

1. Update CSI ProMax as always (the button in its window), and open it from SAFE's Tools menu. The check is in the releases after 0.4.128.
2. **Help > Run the results check for SAFE**, then Yes. A PowerShell window opens and the check starts by itself. It uses the SAFE that is open, else the
   one on the PC. Its files come with CSI ProMax. Nothing is pasted, and administrator rights are not needed.

   SAFE 22 and newer run on .NET 8, which needs PowerShell 7. Where the PC does not have it, the window asks once whether to download Microsoft's own
   zip of it (about 105 MB). Nothing is installed. SAFE 20 and 21 never ask this.
3. If SAFE asks for a licence, answer it yourself.
4. **Stay for the first 10 minutes.** The check puts four text files into SAFE. The window names each file
   and waits: in the SAFE window it opened, use File > Import > SAFE .F2K file with that file, close the import log, and press Enter in PowerShell.
   (SAFE 20 and 21 take none of them from a program; a newer SAFE may take some by itself.)
   Typing `skip` leaves that file out.
5. After the fourth file you can leave. Leave the PowerShell window and the SAFE window it opened alone until the script says "done".
6. Send back `Downloads\CSI ProMax SAFE check.zip`. If a line in the window says FAILED or STOPPED, send the zip all the same: it holds the log.

It starts a SAFE of its own, which takes one licence while it runs, and closes it at the end. A SAFE that is already open is not touched. It works
on new models and copies only, so no project model is opened or sent.

## Which SAFE

| Version | What runs |
| --- | --- |
| **20.3** | Everything but the few steps by hand below. **The best one to use if there is a choice** |
| 21, 22, 23 | The same. `single-changes` is then about that version's own file |
| 20.1 | Everything but `single-changes`, which needs SAFE 20.3 or newer and is left out by itself; and the steps by hand below |

One PC proves its own version. A second PC with another version proves that one too.

## What it does

| Folder | Model | What it shows | SAFE |
| --- | --- | --- | --- |
| `run-by-text` | `thick`, `thin` and `soil` as the .f2k CSI ProMax writes to run a model in another version; imported, saved, analysed | The text file brings in every floor, frame, pattern, case and combination, and gives the same results as the models themselves | any |
| `thick`, `thin`, `soil` | The three small models made for us in SAFE 20.1 | The plain results in SAFE 20.3 to 23 | any |
| `ends` | Ten portals, each beam with another end: fixed, released in moment, twist, shear or axial force, on moment springs, with a rigid zone of 0.5 and 1. A load case each for a line load, point loads, a point moment, a trapezoid, a side load and temperature | End releases, partial fixity, rigid end zones, point loads | any |
| `line-springs` | A mat on two beams with line springs | Line springs | any |
| `slab-kinds` | Flat, drop, stiff, ribbed and waffle slabs on columns | Which kinds are worked out right, which stay with SAFE | any |
| `RC-PN` | SAFE's own flat slab example (ACI 318), analysed and designed | Slab, strip and punching design | any |
| `PT-SL` | SAFE's own post-tensioned slab example, analysed and designed | Prestress, and its design | any |
| `large` | A 200 x 200 m slab on 676 columns | Only how long SAFE takes to give each result | any |
| `design-settings` | A small model for each of 17 slab design codes, with every setting changed by CSI ProMax; the two ratios of Chinese 2010 set by SAFE | The settings are read as they were written, and where the two ratios sit | any |
| `forms` | A model with the options of SAFE's forms as CSI ProMax writes them, as .FDB and .f2k; the preferences of a new model; the same options made by SAFE on a copy of `PT-SL` | Strip and slab design overwrites, tendons, hyperstatic and Ritz cases, concrete L and tee, channel | any |
| `renamed` | `thin` with every definition renamed by CSI ProMax in one save (the names end with -R), then everything unused deleted in one save | SAFE opens them, each object keeps its section, and `thin` gives its own results. The file is SAFE 20.1's: how CSI ProMax writes this into a SAFE 22.7 file stays not proven | any |
| `single-changes` | `thin` saved by this SAFE, then one change a file: a pattern, a combination, a thickness, an E, a beam, a floor, a section, a load, a support, a floor deleted; and it analysed, then unlocked | What CSI ProMax must write into a SAFE 20.3 file | **20.3 or newer** |
| `spectrum` | A response spectrum case, exported by SAFE as .f2k | How SAFE writes that case, if it lets one be made | any |

For the models analysed: the solver's result files, `numeric results.txt` (SAFE's own answers with every digit), every table of SAFE as CSV with the names of
its columns, and for the two examples `design results.txt`, the tables after design and the designed model.

## By hand, in SAFE 20.1 only (about 15 minutes, after the script)

The script cannot see menus. On a copy of any small model of ours (`RC-PN` from the script's folder is enough):

1. A picture of each with the menu open: File; Edit > Add/Edit Tendons; Assign > Tendon, Tendon Loads and Frame (are Column Section and Beam Section two
   items?); Design > Concrete Slab Design and each menu inside it; and of a result table's Modify/Show Options in Choose Tables.
2. One save, `by hand.FDB`, with a tendon section whose name was changed, and a hyperstatic case with user points.
3. A second save, `by hand 2.FDB`, with: two grid systems; a reference point; a uniform load set; a dimension line; two load cases put in another order;
   and three frames whose End Length Offsets have Self Weight at Auto, Full Length and Clear Length, one each. Then File > Export > its .f2k text file,
   as `by hand 2.f2k`, before anything else is changed.

Send the pictures and the saves with the zip.

## How it is checked here

- Results: `CPM_SAFE_SOLVED=<the unzipped folder> CPM_TESTS="SAFE's own analysed model"` with the tests sets every load case of every call and the load
  tables against SAFE's, and names what differs and by which elements.
- Design: the design tables the Engine shows for the designed models against the CSV files beside them (`tables after design`) and `design results.txt`.
- Design settings: each `<code> read by SAFE.txt` against `<code>.txt`, which has what CSI ProMax wrote; `Chinese 2010 ratios set.FDB` beside
  `Chinese 2010 saved by SAFE.FDB` for the place of the two ratios. The files are made again by the test "the files of the one SAFE check".
- Text files: the tables of each model in `run-by-text` against its `run <name>.txt`, whether DConS1 kept Is Auto Yes, and its `numeric results.txt` against that
  of `thick`, `thin` and `soil`.
- Renamed: the tables of each file in `renamed` hold only names with -R and, in the cleaned ones, nothing unused; the `numeric results.txt` is that of `thin`
  with -R on the load cases. Made with the test "clean up: renames and deletes" of pull request 1267, on `thin.FDB`.
- Forms: the tables of our .FDB and .f2k against what was written, and `made by SAFE.FDB` for where SAFE keeps each option. What the log says SAFE refused
  stays not proven.
- `by hand 2.FDB`: the Engine opens it and reads the same values as `by hand 2.f2k`.
- Single changes: the same change written by CSI ProMax into `203 base.FDB`, against SAFE's file of that name. If one differs, the corrected file has to be
  opened once more in SAFE 20.3; that is the one thing a second look may be needed for.
- What agrees is then taken off [NOT-PROVEN.md](NOT-PROVEN.md) for that version of SAFE.
