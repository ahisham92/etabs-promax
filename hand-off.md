# CSI ProMax hand-off

Updated with every release (Ahmed, 2026-11-27): what each release did, newest first, and the tasks still open.
Times are Cairo. Every PC takes a release through the live updater (hourly check since 0.4.69); nothing to paste.

## Still to do

0. **On hold (Ahmed, 2026-11-28 01:09):** form capturing and all other jobs stop after 0.4.75 until Ahmed says to continue.
1. **ETABS first (Ahmed's order).** Every remaining ETABS 23.2 form and menu identical field by field, each with a field round trip that reads the values back in ETABS. Pending forms are listed by the field test in `field/forms-check.md` on the test PC.
2. **Field test to 0 FAIL.** Rerun only the failed checks on each new release until 0, then one full run. Fixes for the 0.4.73 failures are in 0.4.75 (PR 330, 331, 336, 342); field runs are on hold until Ahmed restarts them.
3. **Lossless real-model round trip.** ETABS .e2k / SAP2000 .s2k / SAFE .f2k in and out with nothing lost on the real example models; `model table differences.txt` and `result differences.txt` must come back empty.
4. **Results pack timing.** Read, convert and load every result in 3 minutes for small models and 6 minutes for large ones, with no table left out and the PC never locked.
5. **SAP2000 and SAFE (paused, ETABS first).** SAP2000: remaining Define/Analyze/Display forms. SAFE: forms and the tester's SAFE 22.7/23.1 reruns (the reference data gathering stays in every release until the data is received).
6. **After the forms and 0 FAIL.** Close the program after a run (on hold, `KeepProgramOpenAfterRun` is true for now); central model with local copies for several users; side-by-side form pictures for every program.
7. **After a good release (Ahmed, 2026-11-28 21:28).** A good release is a good Engine run of his real model with the results back smoothly. After it: the .EDB reader, so a newer .EDB opens in older ETABS (findings: project files edb-older-versions/findings.md).

Standing rules: never change or remove anything another user added unless Ahmed says so; only the build thread bumps versions and publishes; every publish ships whatever is merged, including forms.

## Releases

### 0.5.3 (2027-01-02, the gaps of 0.5.2 closed, on Ahmed's ask): PR 1404, 1407 to 1420

This release corrects faults of earlier versions, closes most of the gaps 0.5.2 named, and shows results as ETABS, SAP2000 and SAFE show them. **Please read the first part: some of these faults changed a model, a result or a picture you may have used.**

**1. Faults of earlier versions, corrected here. Check these**

*They could change a model or a value*
- **SAP2000: a frame reversed in the Engine** (up to 0.5.2) got other loads along axes 1 and 3, and another axis angle, than SAP2000's own Reverse Connectivity gives. *Do:* compare the loads and angle of members you reversed with your earlier model, or reverse them again from that model in this version. A column with its I end on top was also shown with its loads and releases at the wrong end.
- **ETABS section cuts by a group through a meshed wall** (0.5.2 only). After a Run the cut's forces were wrong, as mesh joints along the wall's edge were left out, and the steps of stepped cases were missing. They were marked "not proven yet" and replaced when ETABS's own table came; after a Run that was stopped they stayed. Design was not touched. *Do again:* run the model again.
- **ETABS and SAFE: stresses of ribbed and waffle slabs after a Run** (up to 0.5.2). S11 at the top and bottom was that of a plain slab (in one ribbed slab 0.38 times the right value at the top and 1.62 times at the bottom). Forces were right. *Do again:* run the model again.
- **A modal case defined again in the Engine** lost its frequency shift, cut-off and tolerance, in all three programs (up to 0.5.2, the first version is not traced). In SAFE a hyperstatic case's three points were not kept either. *Do:* open these cases and set the values again.
- **ETABS: the za and zs overwrites of Eurocode 3 steel design** were converted as lengths, so a value typed in other units than the file's was changed (up to 0.5.2). They are plain numbers in ETABS. *Do:* check them in models where you typed them.
- **SAP2000: reactions of joints on area springs** (0.5.2) were about 0.2% off after a Run, in a P-delta case that follows a case without P-delta. *Do again:* run the model again.
- **SAP2000: the shear areas of tubes with round corners** were up to 49% off in the Engine and in files it saved (up to 0.5.2). In a Run from the Engine SAP2000 worked them out again, so its results were right. *Do:* if you ran such a file directly in SAP2000, save it again with this version and run it again.
- **SAP2000: layered shells** (up to 0.5.2). The view showed the mean of all layers and points as if it were one stress or strain. You now choose one layer at one place, as in SAP2000.
- **SAP2000: the virtual work diagram** (0.5.0 to 0.5.2) gave beams with a load on them too much (0.61 where SAP2000 shows 0.05), so the colours and the relative percentages could be wrong too. In N, mm the frames' numbers were not SAP2000's either.

*Results that were removed, or not shown*
- **Opening another file in the Engine removed the finished Run's results** (.cpmx and its Viewer page) of the model before it (0.4.57 to 0.5.2, all three programs). Now and then those of the file being opened went too. The program's own analysis files stayed: run the model again to get the results back.
- **A Run deleted the analysed copy and the program's result files of the model run before it** in the same Engine window, also of a model in another folder (0.4.57 to 0.5.2). Your own model file was never among them. Work you saved inside a "(CSI ProMax run)" file itself could be lost at a later Run. Such a file is now kept beside it as "... (kept date time)", and the Run Report says so.
- **Two open files with the same title shared one run folder,** so one's Run wrote over the other's results (0.4.82 to 0.5.2). *Do again:* run a model again if another one with the same title was run after it.
- **The result menus stayed grey** after a Run with very many results, or after opening such a model again (0.4.88 to 0.5.2).
- **Steps of a pushover or a time history** were not offered after a Run of a small model (up to 0.5.2), and in a large model the step you picked showed nothing (0.5.1 and 0.5.2). No wrong number.
- **SAP2000: Concrete Column Design Information** listed only the governing combination of each station (up to 0.5.2). It now lists every combination. A model that would take over 60 s keeps the governing rows, and the Run says so. A Run on a PC gave all six combinations with SAP2000's values.

*Runs and files that were refused*
- **SAP2000: a model on springs was stopped as loose** ("touches nothing that is supported") and the report spoke of a licence message (0.4.65 to 0.5.2). This touched models held only by area, frame or solid springs, links, cables, solids or constraints.
- **Files that did not open in the Engine:** a .sdb saved with a concrete frame or shell design; a .sdb in which a frame hinge holds results, as after a pushover (0.4.116 at the latest to 0.5.2); an .EDB saved after the design of composite columns (0.5.0 to 0.5.2 with a second check, 0.4.107 to 0.4.130 with any). A model file double-clicked with no Engine open came up as an empty window.
- **ETABS: a Run could leave shear walls or steel joists without a design,** and the steel connection design could wait 3 minutes and give nothing (up to 0.5.2). The menu is now found at once and tried again, and the Run Report says NOT DESIGNED in its headline if it still fails.
- **ETABS: an unchanged file could be run through its text file** (up to 0.5.2). The likely cause is corrected; it was not proven on a PC.
- **Small ones:** OK in Define Groups and 17 other ETABS forms made the change but left the form open. Group colours of ETABS and SAFE files showed red. The Run Report called ETABS's ordinary line RELATIVE ERROR an error. Model Alive stayed on in another model. F7 in SAP2000 opened two windows.

**2. New**
- **Results look as in each program.** Contours, diagrams, deformed shapes, reactions, design ratios and numbers, titles, scales, colours and arrows were laid beside ETABS 23.2's and SAP2000 26.3's own pictures. Also in: SAP2000's Interaction Surface and Hinge Results windows, Plot Functions of both programs, ETABS's Information forms and the design window of a right click. SAFE's follow ETABS's and have no picture to compare with yet.
- **ETABS results sooner.** On a large building the results stand 41 s after the analysis, while ETABS still saves its model, and every value is the same as ETABS's. Shear wall design is taken in 2.7 s where it was 5.5 s.
- **More results worked out here instead of waiting for the program,** equal to the program's own on test models. ETABS: materials with different stiffness each way, membranes, frames that change along their length, design forces with the Last Step choice. SAP2000: warmth and strain by joint pattern, layered shells, springs of leaning areas, target forces, energy by group, and joint velocities and accelerations of large time histories (521,220 values compared, none different).
- **ETABS Ultimate:** a Run brought back a fast nonlinear time history (FNA) and models with layered walls and slabs, with no table missing. The values are ETABS's own.
- **ETABS stays behind your own window** while it analyses and designs, and SAP2000 and SAFE do while they start.
- **ETABS:** a response spectrum in a drawn section cut, confined concrete curves of heavily tied columns, time dependent curves of lightweight concrete, Merge Shells over several stories and sections, the CSI Calculator's seven function lists, and design overwrites that come back from the .e2k.
- **SAP2000:** surface pressures on areas, extrusion paths with skew together with twist or scale and with several bends, solids between turned areas, pushover targets past the end of the curve, a time history matched to a spectrum, and Report Writer filters.
- **The Tools menu** keeps CSI ProMax when a recent model stands on a drive that is not connected.
- **SAFE:** slab design by finite elements is drawn, load case data and modal cases come back whole, and rib locations and SAFE 22.7's floor cracking go into the .FDB. None of it was checked in SAFE.

**3. Section values still slightly off**

Left open with Ahmed's agreement, to be fixed later. They show in the Engine's forms, and in a file saved by the Engine and then run directly in the program. **In a Run from the Engine, ETABS and SAP2000 work these values out themselves, so its results are not touched**.
- **SAP2000, an angle with a fillet, plastic moduli:** 59 of 6,480 values are off (513 before), up to 20% on a few with a thick upright leg or a large fillet.
- **SAP2000, an I with two flange sizes and a fillet, shear area along 2:** up to 1.1% off on 73 of 451.
- **SAP2000, a fillet that ends on one of SAP2000's own 100 slices, shear area along 2:** up to 1.7% off on an I and 3% on a tee. On a channel or an angle it can be up to half off, where SAP2000's own value jumps: 96 of the 373 hardest channels are still off (189 before). Away from such a slice, a channel's shear areas are up to 3.2% off and an angle's up to 6.6%.
- **SAP2000, a tube with round corners, shear areas:** 729 of 926 values equal, the rest up to about 0.5% off, three of them 1.1 to 2.7%.
- **ETABS, a concrete L drawn in Section Designer, torsion constant:** 220 sizes were drawn for this version and are ETABS's own. Another size can be up to a fifth off. With a wrong value in the file, ETABS 23.2's own Run Analysis put its value back; this was seen with ETABS's command, not with the Engine's Run button.
- **ETABS, a trapezoid that is almost a rectangle and stands upright, torsion constant:** up to 0.43% off, 2.4% on one size. A steel shape with a web almost as wide as its flange: shear area up to 0.7% off.

0.5.2's notes said that SAP2000 does not work out drawn sections again in a Run. That was wrong: it does, so the torsion of drawn sections there never changed a Run's results.

**4. Not proven yet**

*For lack of a higher licence*
- SAP2000: wave loads step by step, direct integration time histories, hinge states past yield with the energy of yielding links, and nonlinear layers of layered shells. Their results are read from SAP2000.
- ETABS: flat slab templates with tendons, Auto Widen of design strips, tendon layouts from a .dxf, slab panels and support lines in an exported .e2k, and both force acceptance forms. Concrete shell design components, slab rebar on finite elements and crack widths are not in.

*For lack of SAFE*
- **Nothing of this version was opened or run in SAFE.** Results of SAFE 21 to 23, strip forces, punching and slab design are taken to follow SAFE 20.1 or ETABS. What the Engine saves into an .FDB is written by ETABS's rules. Keep a copy of the file, and check in SAFE before you use the results.

*For lack of the version*
- ETABS 24, SAP2000 27, SAFE 23.3 and SAFE 24: nothing has run in them. A Run in another version through the text file has run in no program yet.

*Other*
- ETABS minimised by hand while it analyses can give no values for its combinations. The Engine then shows its own, marked "not proven".
- After a very large Run the Engine can keep a lot of memory (23 GB was seen on a building with 762,926 equations). Results are not affected. Closing the Engine should free it; the cause is not found yet.
- SAP2000: shells with an almost flat corner (39 of 120,365 in a large model) are read from SAP2000, as their last digits would differ. A large model lists its first modes, and a later one when you pick it. No value is wrong or missing.
- SAP2000: a frame whose section changes by 0.1% to 1% along its length, with a load along it, is still read from SAP2000, so its values are right and come later in the Run.

The full list, with what would prove each, is [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md).

### 0.5.2 (2027-01-01, the list after 0.5.1 closed, on Ahmed's ask): PR 1346, 1361 to 1365, 1367 to 1403 and 1405

This release corrects faults of earlier versions, adds more results and forms, and gives the Engine the look of Cobalt, by Joey. **Please read the first list and check your models.**

**1. Faults of earlier versions, corrected here. Check these**
- **ETABS: old wind forces on a load pattern you added** (0.4.107 to 0.5.1; the first version is taken from the release notes, not tried). It can happen in a model that was analysed with an automatic wind load of several sets and then given new load patterns in the Engine. The run's own wind forces stayed in the file, and an added pattern could carry them without a message: in a test model with 8 added patterns, two empty ones gave base reactions of 29 kN and 85 kN instead of zero. The wind load itself was right. *Check in ETABS:* the table Joint Loads Assignments - Force has rows in a pattern you added and gave no joint loads. *Do again:* delete those rows in ETABS, or make any change in this version and save, then run again. Opening and saving without a change does not clear them.
- **ETABS: a column or brace turned with Reverse Frame Connectivity** (0.4.0 to 0.5.1) was placed one story too high in the Engine; on the top story, the model's members could not be placed at all. A plain save to .EDB or an export to .e2k kept it as ETABS wrote it. An export to SAP2000 (.s2k) or SAFE (.f2k) wrote it one story too high, as read in the code. *Do again:* open the original model in this version and export it again. If you deleted a story or changed towers in the Engine in such a model, look at those members in ETABS.
- **Combinations that add two or more nonlinear static cases keeping several steps** (ETABS and SAP2000, 0.4.97 to 0.5.1). After a Run of a large model the largest value could be too high and the smallest too low, in joint, frame and shell results, in tables of sums (base reactions, story and pier forces) and in that Run's review pack. They are read from the program now. *Do again:* run the model again with this version, or read such combinations in the program.
- **SAP2000: response spectra of a model with damper links** (0.5.1 only). Values could be too high (87.7 kN at the base for SAP2000's 61.8 kN). A finished Run checks each spectrum against SAP2000 and drops ours when it differs, so a wrong one could stay only where it said "not proven". They are equal to SAP2000's now. *Do again:* run again if you used such a value.
- **SAP2000: time histories** (0.5.1 and earlier). A linear combination of two time histories was too wide. The reactions and base reactions of a history with a load pattern were too small by what the load puts straight on the support. *Do again:* run the model again with this version.
- **SAP2000 models saved by 0.4.108 to 0.4.130 after a frame section was deleted** (Delete or Clean Up), when the model had frame design overwrites. SAP2000 could analyse them with wrong sections. 0.5.0's notes named this fault from 0.4.113 on; read again in the code, it starts at 0.4.108. 0.5.0 and 0.5.1 no longer write such a file, but they do not find one either. *How to see it:* SAP2000 shows "Error cleaning Frame Section Arrays - Error No.9" when the analysis starts, and frames then have another section or None. *Do:* open the model in this version. It says so at once, and a Save or a Run puts it right. Then run it again, as the earlier results of that file can't be trusted. If the model was saved in SAP2000 after that message, its sections are lost in that file: go back to an earlier copy, or assign them again.
- **SAP2000: linear cases and modes that start from a nonlinear case without P-delta** (0.5.0 and 0.5.1, as read in the code). Frame forces and shell joint forces were wrong: the Engine added a P-delta effect that SAP2000 does not. Whether the Run's own check against SAP2000 caught it was not checked. *Do again:* run the model again with this version, or read these cases in SAP2000.
- **SAP2000: joints with local axes of their own, slanted supports too** (0.4.120 to 0.5.1, as read in the code). Their displacements, reactions and element joint forces could be listed along the building's axes, not the joint's own. In envelopes and response spectra the numbers themselves then differ too. Most finished Runs were right, as a Run compares with SAP2000's own numbers first. It could show mainly in the first results, marked "not proven yet" (0.4.128 to 0.5.1), or where the compared load case had next to nothing at those joints. Member forces (P, V2, M3) and shell forces are not touched. *Do again:* run again with this version, or read these joints in SAP2000.
- **SAP2000: the table Concrete Shell Design 1 - Summary Data** (0.5.0 and 0.5.1) kept only its first two combinations when the designed shells have no rebar in any row of those two. The others were left out without a message. *Do again:* run again with this version, or read the design in SAP2000. A Run now names a table that comes back short.
- **SAP2000: soil stiffness of a foundation property** (0.5.1 and earlier), in a model whose force unit is not kN, was read in the wrong force unit: 9.8 times too small in Tonf. *Check* those foundation properties, correct them and run again.
- **SAP2000: a temperature gradient on a frame or area** (0.5.1 and earlier) was lost in the .s2k and the .sdb. *Do again:* put the gradients on again with this version and run again.
- **SAP2000: hinges on a frame drawn after one with automatic hinges** (earlier versions, the first is not traced). The new frame took a copy of those hinges in the saved .sdb. *Check in SAP2000* the hinge assignments of frames you added in such a model, and take off those you did not give.
- **SAP2000: links of an analysed .sdb** (0.5.1 and earlier). The Engine showed only the first link in 0.5.0 and 0.5.1, and none before. By the code a save kept the others in the file. *Open the model again* in this version to see them all.
- **Time dependent concrete** (earlier versions, the first is not traced). The code numbers from 4 up in the .EDB, and the words with a dash in the .e2k, were wrong. A lightweight concrete of an .EDB became a normal one in an exported .e2k. *Do again:* set the time dependent code again where you changed it in the Engine, and export the .e2k again.
- **Integrated Wall Reactions of an ETABS Run** (0.5.1 only). Where a panel meets the side of a wall at the base, the table shown first counted the panel's share too (193.8 kN for 178.4 kN). It said "not proven yet" and was replaced at the end of the Run. *Do again:* if you used it from a Run that was stopped early, run again or read it in ETABS.
- **SAP2000:** a new area copied from one with No Design said No Design in the .sdb; SAP2000 26.3 corrects it by itself on opening. The concrete shell design button asked for a slab's design.
- **SAP2000 review packs (.cpmx) did not open in the Viewer page** (0.4.127 to 0.5.1). The fault was in the page, the pack itself is whole: open it again with this version.
- **Results missing in the Viewer page** (0.4.127 to 0.5.1). A very long result table in a large .cpmx showed only its last part, and the Display menu did not open. The pack itself is whole: open it again with this version.
- **ETABS's Support/Spring Reactions** drew no arrow, number or box on the model (0.4.127 to 0.5.1). Show Contours and Extrude in ETABS's Member Force form did nothing when ticked, and Strip Forces stopped the view where ETABS's table gives no level (both in released versions, the first is not known).
- **A member turned by its local axis angle** was drawn unturned when extruded, rendered or exported (earlier versions, the first is not traced). Only the picture was wrong.
- **Story Max Over Avg Drifts and Displacements:** an average as small as 0.0000005 was shown as 0.
- **Export to XML File** wrote a file that our own import could not read back. *Do again:* export it again. **Recalculate Coefficients** in the damping form did nothing. **Import New Properties** stopped with an error on a shape the Engine does not take.

**2. Files and menus that failed, and now work**
- **ETABS: an analysed model with a seismic or wind load of one direction** refused every save into its .EDB. It saves now, as ETABS's own unlocked file.
- **SAP2000: a reversed area with its own axis angle or material, and a new modal history or hyperstatic case,** were refused at the save. No wrong file was written.
- **Messages at a save.** A save that could only write the text file says so first, and no longer begins with "Saved". An opened .EDB, .sdb or .FDB shows its name, not "Unsaved model".
- **CSI ProMax missing from the Tools menu after a forced close.** ETABS 23.2 stops reading its plug-in list at a recent model that is no longer on the disk. The repair takes such a model out of the recent list, and in SAP2000 26 it gives our entry its file. It also runs while another window stays open. It was seen to work in ETABS 23.2 and SAP2000 26.3. Other plug-ins are not touched. If it is missing, close the program and open it again.

**3. New**
- **The Engine looks like Cobalt, by Joey (cubicrootofi), used with the author's approval:** colours, styles, text, shapes, fields and layouts, on Ahmed's ask. The window has it in the three programs, and so have the forms: most take the layout of his form of the same title, and the rest his sizes and spacing. What a form holds and what OK saves stay as they were.
- **SAP2000's own twelve toolbars** in its names, groups and order, and ETABS's own view colours and Darkness.
- **Results of large models in seconds.** The forces beams, columns and braces are designed for no longer wait for ETABS's three slow tables. Story forces where columns and walls pass a level, piers, spandrels, wall reactions and section cuts come from ETABS's own files: on a whole large building, 205,500 pier values and 145,500 wall reactions are all equal to ETABS's, and 11,998 of 12,000 story forces; the other two are off by 0.005 kN m or less. Drifts and displacements of every case and combination are equal too (207,322 values), and the diaphragm forces of its load cases.
- **SAP2000 results:** every step of its load cases of several steps, tendons, members with hinges, time histories, section cuts, solids and plane areas, links, joint velocities and accelerations, modal tables, soil pressures, and the largest, smallest and last rows of nonlinear cases, equal to SAP2000 26.3 on test models.
- **Results show sooner after the program ends.** Story, pier and wall tables of a large building are made in about half the time, and design results no longer wait behind them. Design tables are read faster too. The whole gain was not timed on a PC.
- **Edits that were refused and are saved now.** ETABS: 59 of 67, and a few more that are not proven yet (see part 5), such as frames and areas without a section or between levels, openings, links, divide with loads, join, reverse, reshape, and moves by part of a story. SAP2000: all 68. SAFE: all 65, written as ETABS writes them and assumed to hold for SAFE; none was opened in SAFE.
- **SAP2000:** Extrude along a path with twist, skew and scale, Add Solids between Areas with its two shape options, pushover targets with their own options, and the two forms of its .dxf import, as SAP2000 26.3 makes them.
- **Material Stress-Strain Plot** as ETABS draws it, with Mander's confined curve of round and tied columns. Columns with heavier ties are not in yet; the form says so.
- **ETABS: areas with section None** can be drawn, changed to None and back, loaded, moved and saved into the .EDB.
- **ETABS's forms as its own:** Time Dependent Properties for Concrete, damping, orthotropic materials, Auto Select, and Merge Shells with its preview. Every time dependent code is saved into the .EDB and the .e2k.
- **Faster edits on a large tower.** On a PC the middle times are 0.33 s for an edit and 0.21 s for an undo; a delete is still about 0.6 s.

**4. Assumed for SAFE, not checked against SAFE**

No run has shown these four kinds of SAFE results yet. They are made from what the files and the sister programs show, and are to be checked later:
- joints, frames and slabs of SAFE 21, 22 and 23;
- strip forces, punching, slab and beam design;
- ribbed, waffle and layered slabs, and prestress;
- uplift, cracking and long term cases.

In SAFE 21 to 23 each load case is still held against SAFE's own numbers in the Run. Check these results in SAFE before you use them.

**5. Not proven yet, and still refused**
- **Files of this version:** ETABS 23.2 opened our files with section None, and opened and ran analysed models saved by the Engine. SAP2000 26.3 opened new models. SAFE opened none. Keep a copy, and open the file in the program before you go on.
- The new look was checked in a browser, not on a PC beside the programs.
- SAP2000's direct integration time histories, SAP2000's wave loads and hinge states, ETABS's FNA cases and slab template tendons: all need a higher licence. Their results are read from the program.
- ETABS's layered walls and slabs: ETABS analyses them with an Ultimate licence only. Their forces and stresses are read from ETABS, nothing of ours is used for them.
- Diaphragm Forces of a slab or wall that slopes between 19.9 and 20.1 degrees are left to ETABS. Left to SAP2000, correct but later in the Run: energy tables, hinge states, and some layered and nonprismatic members. Left to ETABS: response spectra with damping links, and members whose stiffness is offset from their joints.
- Concrete's time dependent curves are drawn only for CEB-FIP 90 and ACI 209R-92, where they equal ETABS's. The form says so for the others.
- **Still refused or left out,** each with a message and nothing written: in ETABS an upright wall of five corners, which ETABS refuses too, a response spectrum in a drawn section cut, and the Last Step choice in design forces.
- **Don't minimise ETABS yourself while it analyses.** It can come to the front, and in about half of our tries it then gave no values for its combinations. The Engine shows its own for them, marked "not proven". Load cases are not touched.
- **Section values still slightly off,** published with Ahmed's agreement. Check them if a design depends on them.
  - **Also in a Run from the Engine:** sections drawn in SAP2000's Section Designer are not worked out again there, so their torsion constant stays ours: a turned double angle is 0.8 to 2.2% low, a turned plate up to 1.1% off, other drawn shapes up to 0.25%. The Run Report names a turned double angle. Drawn sections of several materials were not compared.
  - **Only in the Engine's forms, and in a file saved by the Engine and then run directly in SAP2000** (in a Run from the Engine, SAP2000 works these out again first): an angle with a fillet, plastic modulus about axis 2, 1.7% low to 4.5% high on 76 of 411 samples; an I with two flange sizes and a fillet, shear area along 2 up to 1.1% off on 73 of 451; with a fillet or round corners, shear areas up to 3.7% off on a tube, 3.2% on a channel and 6.6% on an angle; a cold formed Z with sloped lips, warping constant up to 1%. Where a corner or fillet ends on one of SAP2000's 100 slices, SAP2000's own value jumps, and the shear area can be up to about half off on a tube, channel or angle, 3% on a tee and 1.7% on an I.
  - **ETABS's Section Designer:** a concrete L of another size than those seen can have a torsion constant up to a fifth off. Turned steel shapes now follow ETABS's own mesh, within 0.013% in eight of the nine seen; an I turned 10 degrees is 0.3% low. Whether ETABS works drawn sections out again in a Run was not checked.
- **Small known differences:** a spline beam divided in the Engine is cut at its true middle, ETABS cuts it 131 mm beside it. Flat slab templates and quick tendons with every option, and a few rare saved values, were not seen in the program.
- **Edits that are new in this version:** ETABS 23.2 opened and ran 44 of our files beside its own, all the same. Divide, reverse, reshape and moves by part of a story were only compared with ETABS's saved files. SAFE opened none. SAP2000 26.3 opened, saved and ran the files with all 68 edits, and opened and saved 30 of 38 more corrected ones with every row the same. Not every value of the 68 was compared.
- **ETABS 24 and SAP2000 27:** nothing of this version has run in them.

The full list, with what would prove each, is [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md). The limits of 0.5.0 and 0.5.1 are in their own notes below.

### 0.5.1 (2027-01-01, values in other units corrected, and what was finished since 0.5.0, on Ahmed's ask): PR 1335, 1345, 1347, 1348, 1351 to 1355, 1357 to 1359 (joined in PR 1352 and 1356)

This release corrects values that earlier versions showed or saved in the wrong units, and adds what was finished since 0.5.0. **Please read the first list and check your models.**

**1. Faults of earlier versions, corrected here. Check these**
- **Values in other units than the model's own** (ETABS, SAP2000 and SAFE models, 0.4.68 to 0.5.0). When the Engine showed a model in other units, these stayed as they were: link stiffness and damping, point, line and area springs, partial fixity, added masses, panel zones, hinge scale factors, SAP2000's cable, link and solid loads, and the acceleration factors of response spectrum and time history cases. Some code coefficients (Fa of a SAP2000 seismic load, e1 of a wind load) were converted when they should not be. A value typed, read or exported that way is wrong by the units' factor, 1000 between mm and m. A model only opened and saved is right. *Check* these values in the program, in every model where you typed them or exported them while other units were shown. Correct the wrong ones and run again.
- **Results in the wrong units from ETABS** (the first version with it is not known). Twice, after a model was opened through CSI ProMax, saved and analysed, ETABS gave forces, displacements and lengths 1000 times off. The cause is not known: a used ETABS window was suspected, and a later check on a PC did not show it (corrected with 0.5.2). Its tables were right. A normal Run opens its own window and has not been seen with it. *Check* results read that way against ETABS's own tables. Results an older version saved that way are refused only where their frame stations show it.
- **ETABS: forces of a modal case** (0.4.0 to 0.5.0). The Engine mixed the member forces and joint reactions of all modes, in the force diagrams, the diagram of a beam or column, its information window, the reactions drawing, and the virtual work and energy diagrams of a modal case. Mode shapes, displacements and Show Tables were right, and so was SAP2000. *Look at these again* if you used them.
- **ETABS: a tendon span of type Linear** (0.4.113 to 0.5.0; before 0.5.0 only for a tendon that came from a text file) was saved into the .EDB under a number ETABS does not use for it. *Do again:* open the file here, set the span to Linear again and save.
- **ETABS: tendons in a model in mm.** The minimum radius, and the losses of the methods not used, were written in m. A tendon changed in the Engine also lost its GUID. *Check* them in ETABS.
- **ETABS: forces of a design strip in an envelope combination** were added up from the strip's own forces; ETABS makes them from the floor's. *Check* such envelopes against ETABS's table.
- **SAP2000: a channel, tee or angle resized in the Engine** kept its old warping constant, centre of gravity and shear centre in the .sdb (0.5.0 and earlier). *Do again:* set the size again in this version, or look at the section in SAP2000.
- **SAP2000: double angles and double channels** were read as General sections, and went so into an .s2k. The .sdb itself was not changed. *Do again:* export the .s2k again.

**2. Known limits of 0.5.0, corrected here**
- Section cuts of an ETABS model that was already run are there again.
- A new ETABS column, wall or brace at the base gets ETABS's own support, and a new wall's local axis 1 runs as ETABS gives it.
- A model with a new tendon of two or more spans saves into the .EDB (0.5.0 refused it).
- The Start Page shows every template's picture, also in the dark theme.
- An .e2k no longer says that a special moment beam's type was left out when it is in the file.

**3. New**
- **New ETABS and SAP2000 models save as .EDB and .SDB.** Up to 0.5.0 they were refused. A model saved with nothing drawn takes its first column, beam and slab in a later save.
- **Results after a Run come from the program's own result files** for spectra, time histories, pushovers, and every step of wind and seismic loads of several steps; also piers, spandrels, stories, section cuts, strips, and SAP2000's solids and plane areas. They were compared with ETABS 23.2 and SAP2000 26.3 on solved test models, with no true difference.
- **Diaphragm Forces with ramps** are worked out as ETABS does, equal in 3,551 rows of two models.
- **Tendons and slab layouts.** All eleven span types of ETABS, the vertical profile form with its tendon layer and minimum radius, and strips, support lines, panels and quick tendons laid out as ETABS 23.2 does.
- **Display forms** as the programs' pictures: the diagram of a beam or column, Plot Functions, tendon loads, gauges, named displays, crosshairs and Measure, and SAP2000's pushover, spectrum and hinge windows, and ETABS's energy, hinge and link hysteresis windows.
- **Converted wall hinges** of ETABS can be changed, copied, renamed and deleted.
- **Help > Documentation** is laid out as in ETABS and SAP2000, with their own Help on F1.
- **ETABS's own buttons** in the toolbars that start off, and the extruded shapes of SAP2000 as it draws them.

**4. Not proven yet**
- **No file saved by this version has been opened in ETABS, SAP2000 or SAFE yet.** That includes new models, and files with changed wall hinges. Our own reader read them back, and many were compared with the programs' own saves. Keep a copy, and open the file in the program before you go on.
- The correction for ETABS answering in the wrong units was tried on a stand-in for ETABS, not in ETABS.
- SAP2000's Response Spectrum Curves, Plot Functions and Hinge Results are laid out from its pictures; their numbers were checked only on ETABS's results.
- SAFE's tendons along strips, support lines and beams; opening a manual in Help > Documentation.
- Spandrels and section cuts step by step, SAP2000's and SAFE's steps of a load of several, and a Run on a PC that shows the steps.
- How long the fast results take on a large model.
- **SAFE:** no SAFE has opened or run a file of this version, and SAFE's design results are not proven.
- **ETABS 24:** nothing of it has run in ETABS 24 itself.

The full list, with what would prove each, is [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md). The other limits of 0.5.0 are in its own notes below.

### 0.5.0 (2027-01-01, everything on the two lists for ETABS and SAP2000, on Ahmed's ask for one publish): PR 1273 to 1344

The two lists of work for ETABS 23.2 and SAP2000 26.3 are done: files, forms, runs and results, and the new tools below. The programs opened and saved several hundred files the Engine wrote, and large models were run and compared with the programs' own results. **Many faults of earlier versions are corrected, and some of them gave a wrong model or wrong values: please read the first two lists.**

**1. Faults that could give a wrong model or wrong results. Check your models of earlier versions**
- **NOT YET CORRECTED, also in this version: values shown or typed in the Engine in other units than the model's own** (0.4.68 to 0.5.0, in ETABS, SAP2000 and SAFE models). These were not converted: scale factors of response spectrum and time history cases (4000 mm/s² shows as 4000 m/s²), link stiffness and damping, point, line and area springs, partial fixity, added masses, panel zones, hinge scale factors, SAP2000's cable, link and solid loads, and displacement and load values of some other tables. Some code coefficients (Fa of a SAP2000 seismic load, E1 of a wind load) were converted when they should not be. There is no message. A value typed, read or exported that way can be wrong, 1000 times off between mm and m. A model only opened and saved kept its values. *Check* such values in the program itself. Until the next release, show the model's own units in the Engine before you type, read or export them.
- **Divide Frames in the Engine, and the assistant's divide_frames on an Engine model** (ETABS, SAP2000 and SAFE, 0.4.57 to 0.4.130). A frame that lies below its story or level was **bent**: its ends stayed and its new joints went up to the level. This is every SAP2000 frame between two levels, and an ETABS beam or brace whose ends are set below their story. A frame at its level is right, and so are frames divided in ETABS or SAP2000 itself. *Check:* look at an elevation of the divided frames in the program; a wrong one shows as a peak up to the level above. *Do again:* take the copy from before the division and divide again with this version, or delete the pieces, draw the frame again and give it its loads and assignments. Then run again: forces, weights and design of such a model are wrong.
- **Floors divided, merged or reshaped with Edit > Edit Shells** (versions not traced). A floor below its level came back at the level; a brace or wall over several stories could be divided at slightly wrong places, and a link's end moved in plan went to the level. *Check* them in an elevation in the same way.
- **SAP2000: a frame section deleted in the Engine** (0.4.113 to 0.4.130; Delete Unused Sections since 0.4.129). In a model with design settings on its frames, those settings then pointed at the wrong sections. SAP2000 said "Error cleaning Frame Section Arrays - Error No.9" and **analysed the frames wrong**. *Do again:* delete the sections with this version from the original file, then run it.
- **SAP2000: steel displacement targets** (0.4.129 and 0.4.130). A Run of a model with such a target damaged the model open in SAP2000 ("System memory preserve error for OptimizationD!"). *Do again:* do not use a file saved from that window; go back to the one before.
- **Base reactions with joint springs** (ETABS and SAP2000, 0.4.128 to 0.4.130). The Base Reactions shown first after a Run left out the springs' part until the program's own table replaced them (2,576 kN where ETABS gives 2,640 kN in a test model). **Joint reactions** of linear cases read from the result files (0.4.112, perhaps earlier, to 0.4.130) could leave out springs too; the Run's own check catches this unless the case it checks puts no load on the springs. *Do again:* take these reactions from the program, or run again with this version.
- **ETABS: a story added or deleted in the Engine** (0.4.110 to 0.4.130). ETABS could refuse the file ("May not be a valid ETABS .EDB file"), or open it with its log cut up. *Do again:* make the change again from the original file.
- **ETABS: layered slabs and walls** (every earlier version that writes layers). The material and the type of a layer stood the other way round in the .EDB. *Do again:* set the layers again, and look at them in ETABS.
- **ETABS: the .e2k exported from an .EDB.** Every nonlinear static case of the full load became a displacement control of 0 (0.4.120 to 0.4.130; the case's form showed it too). It also left out, without a word, added mass, partial fixity, joint offsets and mirrors, tension and compression limits, material overwrites, floor cracking, edge releases, lone joints, hinge properties, concrete shell overwrites and picked design groups (0.4.105 to 0.4.130). A design with a country lost other values in ETABS's import. *Do again:* export it again.
- **Forms that said kN and m in a model of other units** (the three programs, 0.4.60, perhaps earlier, to 0.4.130). A form opened right after a change, or right after OK in Design Preferences, could show the wrong unit words and take the numbers as the model's own unit: Move with 1 under "m" moved the members 1 in. A model in kN and m is not affected. *Check* values and moves typed into a form that said kN or m, and set them again.
- **SAP2000: spectrum and time history cases** (0.4.129 and 0.4.130). A spectrum's combinations and damping, and a history's type and damping, were left out when a .sdb was opened. *Check* these cases in anything you exported, changed or ran from the Engine.
- **SAP2000: frame releases and plane sections** (versions not traced). A frame's named partial release, and a plane section's incompatible modes set to No, stood as Yes in SAP2000. *Check* them in SAP2000 and set them again.
- **SAP2000: local axes of a sloped area** that were already turned and were turned again got the wrong angle. A straight pipe placed with a turn about Z was turned the wrong way. *Check* both in SAP2000 and set them again.
- **SAP2000: values in forms.** A change of units turned a length the wrong way (4 ft became 13.12 m), and an area's or a joint's form could show the frame of the same number. *Check* values typed there.
- **SAP2000: hinges.** A curvature hinge's generated hinge was ten times off, a moment curvature hinge with its own values left out its hinge length, a circular surface was read as a double one, and a fastener's eccentricity was converted with the wrong unit. *Check* them in SAP2000.
- **SAP2000: section values.** Sections with fillets in mm or inch models had areas and inertias up to 0.4% off; the torsion constant of a turned tube in Section Designer was 3 to 25% off, and of a drawn polygon, sector or segment up to 1.7%. **ETABS:** the shear area of a concrete trapezoid whose bottom is a hair wider than its top was up to 5% off. *Check* such sections against the program's own values.
- **SNiP KR 20-02 spectrum** made in the Engine: its vertical spectrum had the wrong height, corner and fall. *Do again:* make the function again.

**2. Design settings to look at again**
- **ETABS, at a wrong place or not taken:** the EN 1993-1-1 analysis method and the Eurocode 2-2004 wall minimum eccentricity (since 0.4.121); the Italian NTC section class (since 0.4.120); IS 800 buckling curves, which were swapped; a shear wall's ductility class under CSA A23.3-19 and -24 and ACI 318-19 and -25; the wall ductility type of ACI 530-11 masonry; Rolled and Consider Reinforcement of Eurocode 4 and IS 11384 composite columns, which were the wrong way round; On Protected Zone, Non-planar design and Neglect Concrete Tension Stiffness of composite walls. *Do again:* look at them in this version, set them again where they are not as meant, and design again.
- **ETABS: design combinations picked in the Engine** (0.4.129 and 0.4.130) were not picked in ETABS. *Do again:* pick them again, then design again.
- **ETABS: design overwrites dropped** when a frame's design section was changed or reset, and those of composite columns. *Check* them.
- **SAP2000: design overwrites left out of the .sdb.** Those set on a frame the file already had (0.4.121 to 0.4.130), and new steel ones for every code but AISC 360-10 when the model had none (every earlier version that writes them). *Do again:* set them again, look at them in SAP2000, and design again.
- **SAP2000: aluminum AA 2015 and AA 2020:** K1, B1 and B2 stood at another item's place, so a K1 typed in the Engine reached SAP2000 as B1. **Concrete shells by ACI 350-20:** the shear check and the durability choice stood in each other's place. **Automatic combinations** of aluminum and cold formed design stood under wrong numbers. *Check* them in SAP2000 and set them again.

**3. Files that did not open, save or run, and now do**
- **ETABS files** with slab panels, support lines, joist overwrites, designed encased columns, soil profiles, column footings, working planes, cover plated, castellated or cellular sections, a moment frame connection type, a spectrum by zip code or an Italian island, some composite beam overwrites, pier acceptance criteria by V2 or axial force, a wind pressure coefficient on a wall, or steel beams over their design limits. Files with springs given to two or more joints directly could not be saved after an edit (0.4.128 to 0.4.130). Analysed files with walking vibrations, or with a new floor, wall or column, could be refused at the save.
- **ETABS models with designed strips** needed over 13 GB of memory to open (0.4.107 to 0.4.130); about 1 GB now.
- **SAP2000 files** with steel lateral bracing, frame springs, solid loads, a shell's strain, rotate or wind load, soil profiles, named sets of load cases or pushover, or a history matched to a spectrum; and most new or changed time history, buckling, nonlinear and steady state cases (0.4.129 and 0.4.130). File > Export wrote names SAP2000's Import could not read.
- **ETABS: a Run's first results** were not shown on the model until the whole Run was done.
- **After a Run,** force diagrams, a member's forces on right click and an area's meshed contour found no object, in SAP2000 also the deformed shape and reactions (0.4.57 to 0.4.130). The values were right. Open the run's .cpmx in the Viewer, or open the model again with this version; no new Run is needed.
- **Runs:** C1C2C3Option stopped the Run (0.4.127 to 0.4.130); a large model's Diaphragm Forces lacked combinations or joints; a SAP2000 model with AASHTO LRFD 2007 or 2020 steel got no design results.
- **Smaller ones:** Enter or Esc in a form also pressed OK or Cancel in the form under it; a slab rebar drawn by clicks went above the slab's top; Convert Current Mesh to User Mesh never ran; importing a drawing was refused in SAP2000 and SAFE models; ETABS's contours ran in the wrong direction of colours, and Contour Averaging changed nothing.
- **CSI ProMax missing from the Tools menu.** ETABS 23 and SAP2000 26 keep a second plug-in list, which could mark CSI ProMax as hidden. The repair looks at both lists now, about 3 seconds after a program closes. If it is ever missing, close the program and open it again.

**4. New**
- **Results.** Compared with ETABS 23.2 value by value: 873,958 design values of a large model's concrete shells and 79,040 of walls, punching, strips, encased columns, masonry and composite walls, none different; steel connections and base plates come back too. In SAP2000 26.3, 27 design tables with 227,715 values, none different. The load case on screen comes first after a Run, and the others load while you work.
- **Result windows.** Step buttons, forces of a drawn section cut, Strip Forces, Plot Functions, Quick Hysteresis, pushover curves with the target point, joint spectra, hinges, energy, ratios on the model, and Create Video.
- **Edits that were refused and are saved now.** ETABS: beams between two levels moved, copied, divided or reshaped; the first floor, wall or member of an empty file; a tower given up into a later one; Convert Auto To User Prop. SAFE: the two named under "Not proven yet". SAP2000: groups with solids, links, cables and tendons, which SAP2000 26.3 opened and read.
- **Modelling.** Trim and Extend, tendon profile editor, tendon and strip layout along lines, convert beams to slab areas, an architectural plan behind the views, .dwg beside .dxf, and selecting and assigning tendons, strips, panels, support lines and gauges.
- **Site Design Criteria** takes ASCE 7-16 or 7-22 values from the USGS by address or map. The address you search goes to OpenStreetMap and the coordinates to the USGS, only when you press the button; nothing of the model is sent.
- **Large models.** An edit or an undo on a tower of 51,240 frames sends only what changed to the screen, and the Undo and Redo lists take several steps at once.
- **Crash safety.** If the Engine freezes or closes, unsaved changes are kept and offered at the next start, with a report.
- **Look.** Icons on every command, a dark theme, details on hover, a ray traced view and keyboard shortcuts of your own. Many icons, and parts of the undo lists, video, results loading, ray tracing and Trim and Extend, are from Cobalt by Joey (cubicrootofi), used with the author's approval.
- **Files.** 131 files ETABS saved one edit after another read the same after our save. Composite columns, box, pipe, cross, plate, castellated, cellular, precast, cover plated and cold formed sections are ETABS's own shapes in the .EDB. Access files of the Engine open in ETABS and SAP2000.
- **ETABS 24.** Its .EDB opens in the Engine, read only; a changed model is saved as .e2k.
- Design codes and countries that the programs do not list are no longer offered, as they took another one without a word.
- A file of a version we have no sample of is read by the two versions beside it, only when every part fits. It is read only.

**5. Not proven yet**

A save that uses one of these says "Not proven" where the program has not shown it. Keep a copy, and look at it in the program before you go on.
- Strands of tendons over columns, and Quick Tendon Layout with several crossing strips or the Distributed layout.
- How long the fast results take on a large model.
- **SAFE:** the first column of a file with none, and a wall on a base with no support, are saved now but have not been opened in SAFE. No SAFE has opened or run a file of this version, and SAFE's design results are not proven.
- **ETABS 24:** nothing of it has run in ETABS 24 itself. No ETABS 22.6 file has been seen.
- The crash safety was tried with made crashes, and the ray traced view in tests; neither has been seen on an engineer's PC.
- Taking away a hidden mark in the Tools menu was tried on copies of the real settings files, not in the programs.

**6. Known limits**
- **Start Page:** ETABS and SAFE show empty boxes instead of the template pictures. *The correction comes in the next release.*
- **Section cuts of an ETABS model that was already run** are missing in the Engine, without a message. Read those in ETABS for now. *The correction comes in the next release.*
- **ETABS: a new column, wall or brace at the base** needs its support assigned by hand; ETABS gives one by itself. *The correction comes in the next release.*
- **ETABS: a new wall's local axis 1** runs opposite to the one ETABS gives it. Mind this for loads and results by local axis. *The correction comes in the next release.*
- **ETABS: a new floor has no diaphragm** unless you assign one, as in ETABS. Before 0.5.0 it got one by itself.
- **ETABS towers:** changing a tower's story levels is refused, by name, while an object given to another tower stands on its joints. A tower's colour and notes are only in the .EDB, not in the .e2k.
- **SAP2000: a channel, tee or angle resized in the Engine** keeps its old warping constant, centre of gravity and shear centre in the .sdb, in this version and earlier ones. Resize those in SAP2000 for now, and look at the ones you resized before. *The correction comes in the next release.*
- **SAP2000: double angles and double channels** of a .sdb show as General sections in the Engine, in this version and earlier ones. *The correction comes in the next release.*
- **SAP2000:** pushover targets come only from SAP2000's own tables. A matched time history's plots are empty in SAP2000 until it is matched there again.

The full list, with what would prove each, is [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md).

### 0.4.130 (2026-12-30, the floor load an .e2k of an ETABS 20 model could lose, on Ahmed's ask): PR 1269, 1271

The floor load that an .e2k of an ETABS 20 model could lose is corrected, on Ahmed's ask.

**Fault of earlier versions, fixed here: please check**
- **ETABS 20.1 and 20.2 files, uniform load sets on floors.** The Engine did not show a uniform load set assigned to a floor, and **an .e2k saved from the Engine was missing that load, with no message.** A Run that went through the .e2k would miss it too (not tested).
  - **Versions:** ETABS 20.2 files, seen in 0.4.128 and 0.4.129; the wrong line dates from 0.4.105. ETABS 20.1 files, 0.4.129 only.
  - **Who is at risk:** only who used an .e2k from the Engine, or a Run through it, of such a model. The .EDB is not damaged and keeps the load, also after other changes were saved.
  - **How to repair:** save the .e2k again with this version, or assign the load set to those floors again in ETABS. Then analyse and design again.
  - **What was tried:** CSI's composite example, saved by ETABS 20.1, now has its floor's load set in the .e2k; before, it did not. For ETABS 20.2 we have no file in which ETABS itself assigned a load set, so one was put into a real 20.2 file. Not tried: a floor with openings or several sets, opening the .e2k in ETABS, and a Run.

**New**
- Help > Run the results check for SAFE also tries a model with every name changed, and one with everything unused deleted.

**Not proven yet:** no ETABS has opened the corrected .e2k, so check the floor's load set after you import it. SAFE has not run the check. The rest is as in 0.4.129 below. The list is [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md).

### 0.4.129 (2026-12-30, every ETABS and SAP2000 version from 20 up opens, on Ahmed's ask): PR 1253, 1255 to 1257, 1260, 1262 to 1267

ETABS and SAP2000 files of every version from 20 up open in the Engine, changes can be saved into SAFE 20.3 files, and models can be compared, cleaned up and renamed.

**Fault of 0.4.108 to 0.4.128, fixed here: SAP2000 models in units other than kN, m, C or Tonf, m, C. Please check.**
- **What went wrong.** A .sdb whose own units are Kip, in; Kip, ft; lb; kgf; N; or anything in mm or cm opened with its own numbers but labelled kN, m, C, and nothing said so. Steel of 29,000 ksi read as 29,000 kN/m². A value typed in the Engine was saved as typed, so 210,000,000 "kN/m²" went into the file as 210,000,000 kip/in².
- **Who is at risk.** Only a model that was changed, exported or run from the Engine. Opening it did no harm, and values that were not changed stayed right. ETABS and SAFE files are not affected.
- **How to spot it.** Open the .sdb in SAP2000, or in the Engine from this version on, and look at its units. If they are kN, m, C or Tonf, m, C, the model is fine.
- **How to repair it.** Check every value typed in the Engine and type it again in the file's units, or go back to the file from before the change. Export any .s2k again: one saved from such a model had no units in it, or wrongly converted numbers for the whole model. Run again any model that was changed; a Run that used the .s2k text, or design settings sent at a Run, could be wrong too (read from the code, not tried in SAP2000).

**Other faults of earlier versions, fixed here**
- A drawn section's corners, radii, bar spacings and covers were not converted when the model was shown in other units. Check drawn sections in models where you changed the units.
- SAP2000: a floor diaphragm whose joints no longer stand at one level lost its name or was cut when the model was read back.
- ETABS: 20 section shapes were not saved into the .EDB. Change, Reset, Copy, Paste and Make Null in the design menus did not do all they said.
- SAFE: OK on a material nobody changed rounded its values and stopped the save, a hyperstatic case made on the form stopped the save, a slab overwrite changed in a model read from a .f2k was not written back, and Automatic Tabular Output wrote no files.
- Frames or floors given another section, with the old one deleted before the save, were refused in ETABS and SAFE files.

**New**
- **Versions.** ETABS 20.0 to 23.2 and SAP2000 20.0 to 26.3 files open, each read whole. A version we have no file of (ETABS 20.3, 21.1, 22.1, 22.3, 23.1; SAP2000 22.0, 24.1, 25.3, 26.1, 26.2) is read by the nearest known one, only when every part fits, and the Engine says it is not proven. The versions the Engine wrote before are still written; the others are only read, and a changed model is saved as its .e2k or .s2k.
- **Three tools** under Engine Commands > Model (Ctrl+Alt+E), also in the chat, for all three programs. Compare Model Files says what was added, deleted, changed or renamed between two files. Delete Unused Sections and Materials shows the list first, and each one can be unticked. Rename Many shows old and new names first. The last two are taken back with one Undo.
- **SAFE 20.3.** Changes are saved into the .FDB, SAFE's own design combinations are listed, and modal cases that came from ETABS are named.
- **Run in another version** than the model's, by its text file. The Run names what the text could not hold.
- **ETABS design.** The combinations, groups and procedure of each design, and Concrete Shell Design's preferences, are saved in the .EDB. Lateral bracing, sections with studs and a few others have no known place there, so they are kept in the model's Comments and Log and put in at a Run. The stories for slab design must still be picked in ETABS.
- **SAP2000.** The Design and Analyze menus have the items they lacked, with Modify Undeformed Geometry, and more time dependence, tendon relaxation and soil values go into the .sdb.
- **SAFE's forms** were laid beside pictures of SAFE 20.1 and have the options the Engine lacked.
- **Help > Run the results check for SAFE** makes one zip that would prove SAFE's results and design. Nothing to paste.

**Not proven yet:** none of the programs has opened or run a file of this version.
- What this version writes for the first time into ETABS, SAP2000 and SAFE files, saving into SAFE 20.3 above all. Keep a copy, and open the saved file in the program before you go on with it.
- A Run in another version than the model's, and many names renamed or deleted in one save.
- Every SAFE design result, and the results after a Run named in 0.4.128 below. Compare with the program's own tables before you use one.
- The results check for SAFE has never run in a real SAFE.

**Known fault, fixed in 0.4.130:** in ETABS 20.1 and 20.2 files, a uniform load set assigned to a floor is not shown on the floor in the Engine.
- **What it does.** The .EDB is not damaged and keeps the load set, also after other changes are saved. An .e2k saved from the Engine lacks it, with no message; a Run that goes through the .e2k probably does too (not tested). Giving a floor of a 20.2 file a load set in the Engine is refused.
- **Versions.** ETABS 20.2 files: seen in 0.4.128 and 0.4.129; the wrong line dates from 0.4.105. ETABS 20.1 files: 0.4.129 only.
- **What to do.** Use the .EDB, not an .e2k from the Engine, or assign the load set to the floors again in ETABS.

**Known limits:** SAFE 21.1 and 21.2 .FDB files are still refused; there is no sample to work from.
SAP2000's functions are not in Rename Many; their own form renames them one at a time. Composite beam and slab design preferences of ETABS 20 to 23.1 files are named as not shown.

The list, with what would prove each, is [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md).

### 0.4.128 (2026-12-30, SAFE 20.3 files open, on Ahmed's ask): PR 1245 to 1252, and Ehab's PR 1254

SAFE 20.3 files open in the Engine. Ehab wrote the reading of SAFE 20.3's records from more than 20 real models, and what else those files needed was added to it. Everything else merged since 0.4.127 is in too.

**Faults of earlier versions, fixed here: please check**
- **Options changed without being touched (ETABS and SAFE, files saved with 0.4.120 to 0.4.127).** Advanced SAPFire Options and Design and Response Recovery Options opened with default values, not the model's, and OK wrote those into the .EDB or .FDB: the solver back to Advanced, the threads and the file size back to 0. In SAFE, Cracking Analysis Options did the same: the least tension and compression ratios went back to 0.0018 and 0. If you pressed OK in one of these forms, look at those options in the program and analyse again if they changed. In ETABS, OK in Cracking Analysis Options or the nonlinear hinge model made the whole save be refused. Tolerances, Active Degrees of Freedom and the mesh options also opened without the model's values, but OK sent nothing. SAP2000 is not affected.
- **Frame hinges (ETABS, 0.4.74 to 0.4.127).** Assign > Frame > Hinges with "Add to Existing" kept only the new hinge and dropped the ones already there. "Replace Existing" was right. Check the hinges of frames where you used "Add to Existing".
- **SAP2000 concrete joints, column/beam capacity ratio (0.4.5 to 0.4.127): a joint could look fine when it was not.** The ratio was judged like demand over capacity, so a column weaker than its beams (a value below 1) read as passing and a strong one as failing. It is now shown by itself and not judged. Check these ratios again in SAP2000's own table. That the ratio is column over beam is read from SAP2000's field name.
- **SAP2000 concrete frames, torsion (.sdb files saved with 0.4.120 to 0.4.127).** Torsion set on a frame in a model that already had concrete overwrites, none of them with torsion, was lost without a message. The design then followed the code's own setting, so a member could be designed without its torsion steel. Set it again, save, and design again.
- SAP2000, Eurocode aluminum, cold formed and concrete shell (0.4.121 to 0.4.127): capacities such as NRdcom and VRdc were shown as design ratios, so good members looked as if they failed. No failure was hidden by it.
- SAP2000 (0.4.121 to 0.4.127): a column's steel area was not shown when the model had beams.

**New**
- **SAFE 20.3 .FDB files open whole**, with thanks to Ehab. A 20.3 file is read and never changed: a changed model is saved as its text file (.f2k). A file of another SAFE version that CSI ProMax has no sample of opens by the nearest known one, only when every part of it reads, and the Engine says so.
- Forms: ETABS's Slab Information as ETABS 23.2 shows it, and the other right-click forms on the same layout. SAP2000's Assign menu opened old general load forms; it now opens SAP2000's own. The other forms were laid beside pictures of ETABS 23.2 and SAP2000 26.3.
- Forms that were refused or missing now work: End Length Offsets with its self weight option, wall hinges, working planes, and in SAFE uniform load sets, grid systems, reference points, dimension lines and table sets.
- SAP2000: named sets, soil materials, more time dependence and tendon relaxation, reference line curves, a vehicle's dynamic allowance, fireproofing and shell reinforcing layers. SAP2000's own file has no known place for most of them, so they are kept beside the .sdb and put in at the Engine's Run; opening the .sdb in SAP2000 by hand does not show them.
- Results after a Run: end releases, rigid end zones and point loads are worked out, first results of a large model show while the program is still saving, and SAFE 21 to 23's modes and SAFE's load tables are included. Each is set against the program's own values first and says "not proven yet" until then.
- SAP2000 design: aluminum and cold formed ratios, joints, plates, crack widths and concrete shells are shown.

**Not proven yet:** none of the programs has opened or run a file of this version.
- What this version writes into ETABS, SAP2000 and SAFE files for the first time. Open such a file in the program and look at it before you analyse.
- The new kinds of results after a Run, and every SAFE design result: no designed SAFE model has been seen. Compare with SAFE's own tables before you use one.

**Known limits**
- SAFE 21.1 and 21.2 .FDB files are still refused; there is no sample to work from.
- Changes can't be saved into a SAFE 20.3 .FDB yet.
- In the 20.3 model tried, SAFE's own design combinations (DConS) and five modal cases are not listed yet. They are in the file; the Engine does not show them.

The list, with what would prove each, is [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md).

### 0.4.127 (2026-12-24, the results and design release, on Ahmed's ask): PR 1236, 1237, 1238, 1240 (together in PR 1242)

The results and design release Ahmed asked for, after the modelling one (0.4.126).

**Faults of earlier versions, fixed here**
- **ETABS design ratios:** a Chinese column's axial compression ratio and IS 11384's Pcr ratio were counted as demand over capacity. They are still shown, as what they are.
- ETABS punching: one check without a number hid the ratios of the others. It now shows ETABS's own words at its point, and the others show.
- Large ETABS models: a call was given up after 3 minutes, so Modal Direction Factors and what was read after it could be missing. It is now read last, for up to 7 minutes. Shell results came for the first 8 modes only; every mode is now offered by name.

**Results after a Run**
- Combinations of Joint Drifts and Joint Design Reactions are given. The Run sets one combination of each kind against the program's own and does not give a kind that differs. A drift with a load case of several steps in it is not made, and is named.
- SAFE 20.1: joint, frame and shell results worked out from SAFE's own result files equal SAFE's on three models Ehab analysed (Dead, Live, Temp and the first mode).
- "Not proven" stays in the view's title for as long as such a result is shown.

**Design**
- ETABS: design results of composite walls, and diagonal reinforcing of masonry and concrete spandrels, are shown. ETABS 23.2 has no table of steel connection design.
- ETABS: a Chinese pier's three end values are saved in the .EDB. Ten values that ETABS itself drops when it saves are kept in the .EDB's File > Comments and Log; ETABS shows them there but does not design with them, and the Engine puts them in at its Run.
- SAP2000 and SAFE: 26 of the 51 design settings that only went in at the Run are now saved in the file. The other 25 still go in at the Run only.
- SAFE: slab, strip and punching results are asked for even when SAFE lists their tables as empty.

**Not proven yet:** none of the programs has run or opened a file of this version.
- **Every SAFE design result:** no designed SAFE model has been seen. Compare with SAFE's own tables before you use one.
- Results of SAFE 21, 22 and 23 after a Run; every load case is checked against SAFE there. For SAFE 20.1, end releases, line springs, drop and ribbed slabs, prestress and large models were not in the three models.
- ETABS: composite wall, masonry and concrete spandrel design results, a Chinese pier's end values, and combinations and joint tables on a large model.
- SAP2000 and SAFE: the 26 settings. After a Run the Engine compares SAP2000's with what SAP2000 reads and says what differs.

The list, with what would prove each, is [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md).

### 0.4.126 (2026-12-24, the modelling release, on Ahmed's ask): PR 1235, 1239, 1241

The modelling release Ahmed asked for: the last two open modelling items of SAFE. Results and design work follows in a release of its own.

**Fault of earlier versions, fixed here**
- **Concrete tee, L and General sections in ETABS 23.2 and SAFE 22.7 files, 0.4.121 to 0.4.125:**
  - Saving a new or changed one failed with "Index was outside the bounds of the array", and nothing was saved.
  - **A mirrored tee or L already in the file was read as not mirrored, with no message.** An .e2k or .f2k exported from such a model has the section the wrong way round. Export it again with this version, or put the Mirror tick back, then analyse and design again. The model's own file was not changed by reading it.
  - SAFE 20.1 files are not affected.
- **SAFE 20.1 files that SAFE has analysed, 0.4.125 and earlier:** some did not open in the Engine ("format ... is not known yet"), because SAFE had kept concrete frame overwrites in them with no envelopes after them. They open now, and nothing was lost or changed in such a file. Found on three models Ehab analysed in SAFE 20.1; all three open.

**New**
- ETABS and SAFE: Assign > Frame > Frame Floor Meshing Option (Program Determined, Include in Mesh, Exclude from Mesh) is saved in the program's own file (ETABS 23.2, SAFE 20.1 and 22.7) and read back, and it goes into the .e2k and .f2k. 0.4.124 and 0.4.125 kept it in a file beside the .FDB and said so; that file is still read, and the next save moves the option into the .FDB.
- SAFE 22.7: a concrete tee or L is saved as a real tee or L with its Mirror ticks, and General sections are saved.

**Not proven yet:** none of the programs has opened a file of this version.
- The floor meshing option: all of it in SAFE; in ETABS, a frame left out of the mesh or put back to Program Determined.
- Tee, L and General sections in SAFE 22.7. They are written as ETABS 23.2 saves them.

After saving one of these, open the file in the program and look at the frame or section before you analyse. What else is not proven or still refused is as in 0.4.125 and 0.4.124 below, except for the frame left out of the floor mesh, which is written now. Slab rib locations are still kept beside the file and named at the save. The list is [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md).

### 0.4.125 (2026-12-24, design values keep their units; ETABS design overwrites in the .e2k and at the Run, on Ahmed's ask to leave nothing open): PR 1231, 1233
**None of the three programs has tried this version's changes yet:** there was no PC.

**Faults of earlier versions, fixed here**
- **Design values typed in units other than the file's own could be saved with the wrong number.** When the Engine showed a model in other units and one of the items below was typed, the file got the typed number as it was. Seen on an ETABS file in lb and in, shown in kN and m: a stud capacity of 80 kN was saved as 80 lb, and a cover plate of 0.254 m as 0.254 in.
  - **Versions:** ETABS .EDB files saved by 0.4.120 to 0.4.124 (tried in 0.4.124). SAP2000 .sdb files of 0.4.121 to 0.4.124 and SAFE slab preferences of 0.4.120 to 0.4.124 (read from the code, not tried).
  - **Not affected:** values nobody typed while other units were shown, and models always edited in their own units.
  - **What to do:** if one of these items was typed while other units were shown, open the model in its program, compare the item with what you meant, type it again and design again. The update does not repair a saved file. The form also showed these items without converting them, so a number read there in other units may be wrong too.
  - **ETABS items:** composite beam overwrites: cover plate width and thickness, stud capacity. Composite beam preferences: stud spacings, minimum beam depth, web thickness and span, camber limits and interval. Slab preferences: PTCGSTop, PTCGSBotExt, PTCGSBotInt. Steel overwrites: za, zs. Concrete shell covers.
  - **SAP2000 items:** steel overwrites: the capacities and allowable stresses typed by hand, NetAbs, ExtPres, Za, Zs, and Ry in SP 16. Aluminum: Fs2, Fs3, NRk, MyRk, MzRk, TRd, TauwEd. Cold formed: the bending, buckling and shear capacities, hole sizes and spacing, FastEcc, fyb. Concrete: LongBarSpacing, the four rebar areas, the SP 63 crack widths. Concrete shell covers.
  - **SAFE items:** slab preferences PTCGSTop, PTCGSBotExt, PTCGSBotInt.
- **SAP2000 and SAFE, only in 0.4.124:** the design values the file has no place for were put in at the Engine's Run in the units the Engine showed, not the ones the program worked in (read from the code, not tried). If you ran a model with such values, compare them in the program.
- **ETABS: a .e2k exported from a model opened from an .EDB was without the design overwrites, and nothing said so.** This covers frames (concrete, steel, composite), piers, spandrels and slabs. File > Save As with a .e2k name left them out too, and wrote code loads as joint forces. If you made an ETABS model from such a file, export it again with this version, or set the overwrites again, then design again.

**New**
- ETABS: File > Export > .e2k and File > Save As .e2k write the design overwrites in ETABS's own words. All 3,291 words checked against 99 of ETABS's own saves are the same. An overwrite whose word is not known is left out and named with its object. **Not proven:** ETABS has not imported such a file. After the import, compare the overwrites with the Engine's.
- ETABS: design values the .EDB has no known place for, such as Phi Steel and Phi Concrete of CSA A23.3-19 slabs and a composite beam's own slab widths, are put into ETABS through its own tables at the Engine's Run. The Run Report names one ETABS does not take. **Not proven:** no such Run has been made. Read the Run Report before you use the design.

**Taken from their meaning, not proven:** the units of the stud capacity (a force) and of za and zs (lengths) in ETABS, and of FastEcc (a length) in SAP2000, as the programs' own lists name none. A composite beam's vibration driving force is in pounds in every ETABS file we have, so it is never converted.

What else is not proven or still refused is as in 0.4.124 below, but for its .e2k limit, which is gone. The list is [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md).

### 0.4.124 (2026-12-24, closing release of the day: design settings, results and options of the three programs, on Ahmed's ask to finalize everything today, without a PC): PR 1225, 1226, 1227, 1228, 1229
No CSI program has opened the files of this version's changes: there was no PC. What that leaves open is listed below. **Fault in this version:** design values typed in units other than the file's own can be saved with the wrong number; see 0.4.125.

**Faults of earlier versions, fixed here**
- **SAFE (.FDB), in the code of 0.4.120 to 0.4.123: slab design preferences could go back to their defaults by themselves.** On the second save of a model in the Engine, an item that was not at its default was put back to it (seen: Ignore Beneficial Pu went from No to Yes). The same happened on the save after a change of slab code. If you saved a SAFE model more than once in these versions, check Slab Design Preferences in SAFE, set them again and design again.
- **SAP2000, only in 0.4.123:** in a file with no drawn section, giving a steel section a fillet or another shape was refused. Nothing was written wrong.

**New**
- ETABS: first design overwrites of piers and spandrels are written, also with columns and with leaning or sloped walls. 80 overwrites and 17 preferences that were only named are now written; the few the .EDB has no place for are kept in `<name>.EDB.design.json`. The only pier, spandrel or diaphragm of a model can be deleted.
- SAP2000: 1,524 of 1,570 design preferences and 2,583 of 2,682 overwrites have a place in the .SDB. Most of the rest are kept in `<file>.sdb.not-proven.json` and put into SAP2000 at the Engine's Run. Z grid lines can be added, moved, renamed and deleted.
- SAFE: more slab design items; the lists show only the codes the model's SAFE version has.
- Results: Joint Drifts and Joint Design Reactions of a large ETABS Run come from its joint results when ETABS hits the time limit. A Run checks them against ETABS first. Their combinations are not made.
- Results and designs a Run has not checked say "not proven" beside them.

Keep the `.json` files beside the model when you move it. A model opened in the program without the Engine's Run is without what they hold.

**Not proven in the real programs.** Written from the nearest save of the program. The whole list, with the save that would settle each item, is [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md), and the save message names them. Keep a copy of the model before such a save, and look at the item in the program before you design with it. The ones that matter most:
- ETABS and SAFE: slab panels and support lines. The program may refuse to open the file; the same file without them is saved beside it.
- ETABS: the 97 design settings above, most of them for the Chinese codes; the first overwrites of a pier or spandrel just given in the Engine; the last pier, spandrel or diaphragm deleted.
- ETABS design results: punching, slab strips, masonry and composite walls, encased columns, connections, and any design of a model over 1,000 frames and areas. On a small model 25 design tables were the same as ETABS's.
- ETABS, large models: combinations, the two joint tables above and the modes' member forces.
- SAP2000: a first steel design overwrite, and a frame added to a model that has overwrites. Open the file and check the overwrites before you design.
- SAP2000: Chinese 2010 and AASHTO Concrete 07 concrete, AASHTO LRFD 2007 and 2020 steel open under another code. The Engine's Run sets them again, not tried yet. Opening the file yourself, set the code by hand.
- SAP2000: design settings put at the place of a sister edition; what a drawn section is designed as.
- SAFE 22.7: nobody has opened a file of ours, so nearly every change is named. SAFE 20.1 read 30 of 33 kinds of change.
- SAFE: no designed or analysed model was there to compare. A Run on a larger model checks results against SAFE's own first, or reads them from SAFE.

**Still refused, by name** (the main ones)
- SAP2000: 24 older design code editions that SAP2000 26.3 does not take itself; three settings of a history in the frequency domain; a cable or tendon in Consider Collapse; .mdb report files.
- SAFE: a slab design code newer than the model's SAFE; in Load Case Data, the mass source, design load type, load application, results saved and nonlinear parameters other than the defaults.
- ETABS: a multilinear plastic link with a hysteresis type other than Kinematic or Takeda.

**Known limits**
- ETABS: an exported .e2k does not carry the frames' design overwrites. Set them again in a model made from one, such as for an older ETABS. Corrected in 0.4.125.
- ETABS and SAFE: slab rib locations and a frame left out of the floor mesh do not reach the program's own file.

### 0.4.123 (2026-12-24, SAP2000 overwrite records of added frames and drawn sections, on Ahmed's standing ask to publish when needed): PR 1221, 1222
**Faults of earlier versions, fixed here**
- **SAP2000: a frame added in the Engine to a model that already has design overwrites** (the known limit of 0.4.122, in the code since at least 0.4.119). A steel frame, or a concrete frame whose section no other frame with overwrites has, got no overwrite record, and SAP2000 is expected to drop that design's overwrites on opening such a file. Every save now gives each frame of that design its record. **Not proven yet:** SAP2000 has not opened such a file. After adding frames to such a model, open it in SAP2000 and check the overwrites before you design. If SAP2000 has already dropped them, set them again.
- **SAP2000: sections drawn in the Engine's Section Designer** were left out of the .SDB with no word. If you drew one in an earlier version, check in SAP2000 that it is there, and draw it again if it is not.

**New**
- SAP2000: Section Designer sections are added, changed, deleted and opened in the .SDB. All 25 sample sections drawn again give SAP2000's own record, the torsion constant within 0.5% (2.5% for a polygon, a sector and a turned I). One that cannot be written is refused by name. Response spectrum cases can be changed and renamed.

**Not proven yet:** see [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md). New there: what a drawn section is designed as, shapes of different materials together, and turned shapes other than a rectangle or an I. The first steel design overwrite of a model (0.4.122) is still not proven either.

### 0.4.122 (2026-12-24, correction of 0.4.121's SAP2000 design overwrites, on Ahmed's standing ask to publish when needed): PR 1212, 1213, 1215, 1216, 1217, 1218, 1219, 1220
**Fault of 0.4.121, fixed here**
- **SAP2000: the first concrete or steel design overwrite of a model.** 0.4.121 wrote a record for the changed frame only. SAP2000 then said on opening that an indexing error in the design overwrites was detected and corrected, and dropped the concrete overwrites. The Engine now writes a record for every frame of that design, as SAP2000 does.
- Concrete: SAP2000 26.3 opened all 30 corrected files without the message, and 28 kept their overwrites. The two others, AASHTO Concrete 07 and Chinese 2010, open under another code: check the code and the overwrites in SAP2000 if you use one of them.
- Steel: **not proven yet**. It has the same correction, but SAP2000 has not opened such a file, and the save message does not say so. After the first steel overwrite, open the file in SAP2000 and check the overwrites before you design.
- A file already saved with the fault is not repaired by the update. Set its overwrites again, check them in SAP2000 and design again.

**New**
- SAP2000: the design settings are written where SAP2000's own saves of 72 codes have them (4,741 values read the same, none different): 1,441 of 1,570 preferences and 2,507 of 2,682 overwrites; the rest are refused by name. The 24 older code editions SAP2000 26.3 did not take are refused by name now. Automatic frame hinges are proven in SAP2000.
- ETABS: files with piers and no pier design overwrites open for changes, and a steel the connection design uses can be renamed. Deleting a group, a diaphragm or a pier in use is proven against ETABS's own saves.
- Runs: a design started from the menu (walls, joists) has a 90 second limit, so it cannot hold up a Run; punching results reach the Engine; a file is no longer opened in a minimised program window, where ETABS 23.2 gave an error. On a large model the slow joint tables are read last, 3 minutes each at most, and the modes are checked on a spread of elements. These Run changes have still to be tried on a large model.

**Not proven yet:** see [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md), and the steel overwrites above.

**Known limit, not new in this version (the correction comes in 0.4.123)**
- SAP2000: a steel frame added in the Engine to a model that already has steel design overwrites gets no overwrite record, and neither does a concrete frame whose section no other frame with overwrites has. SAP2000 is then expected to drop that design's overwrites on opening, as above. It is in the code since at least 0.4.119 and has not been seen in SAP2000 yet. Until 0.4.123, add such frames in SAP2000 itself, or check the overwrites there after opening the file.

### 0.4.121 (2026-12-24, design settings and design results of the three programs, on Ahmed's ask 2026-12-24 04:28 Cairo): PR 1200, 1203, 1204, 1207, 1208, 1209, 1210, 1211
**New**
- ETABS: every design runs with the Engine's Run and its results show as ETABS has them. Design preferences of every code, and the concrete overwrites of the other countries' codes, are saved into the .EDB. Files with several composite beams, a joist from ETABS's own library or designed walls open in the Engine now (the known gap of 0.4.120).
- SAP2000: steel, concrete, aluminum and cold formed design run and come back, and a design that did not run is named with the reason. A Run with every design ticked was compared with SAP2000 26.3 on a small model: 54,090 values, none different. All 96 design codes can be picked and saved, with most of their preferences and overwrites. A file saved after a design opens, and so does one with a Section Designer section open.
- SAP2000: Change Labels and every automatic frame hinge are written into the .SDB (the known gaps of 0.4.120). A load case's own design type, Eurocode 8 values under a country and lane spacing are kept.
- SAFE: the slab design preferences that were refused are written into the .FDB.
- Results: thick slabs and walls are worked out right after a Run, compared with SAP2000 26.3 and ETABS 23.2, not yet with SAFE. On a large model the tables the program may not come back from are read last, after every check.

**Fault in earlier versions, fixed here**
- **Design ratios.** Any design field with "ratio" in its name could be shown as a member's demand/capacity ratio, such as SAP2000's `DCLimit` (0.95) and `LRatioMajor` or ETABS's `AspectRatio`. Design it again in this version, or read the ratio in the program, before relying on one shown by an earlier version.

**Fault in this version (found 2026-12-24, the fix comes in 0.4.122)**
- **SAP2000: the first concrete or steel design overwrite of a model.** When the .SDB has no overwrite of that design yet and the Engine writes the first one, SAP2000 says on opening that an indexing error in the design overwrites was detected and corrected. It then drops the concrete overwrites; whether steel ones are lost too is being checked. SAP2000 keeps a record for every frame of the design, and the Engine wrote only the changed one. Design preferences stay, a model that already has concrete overwrites is not affected, and 0.4.120 refuses to write a first one.
- Until 0.4.122: set the first overwrite in SAP2000 itself and save, then go on in the Engine. If SAP2000 has already shown the message, set the overwrites again in SAP2000, check them and design again.

**Not proven yet**
- [docs/NOT-PROVEN.md](docs/NOT-PROVEN.md) lists each item with the save that would confirm it; the save message names them too. New there: many design preferences and overwrites of codes no save of the program shows, above all SAP2000's (AISC 360-16, ACI 318-19, AISI-16 and EN 1999 are checked against its own saves) and SAFE's slab design. Check the design settings in the program before you rely on a design made with them.
- SAFE's design results have not been compared with SAFE.
- The save still calls automatic SAP2000 hinges not proven.

**Known gaps**
- SAP2000: 252 design preferences and 973 overwrites are refused by name, because no save shows where they go. SAP2000's own API cannot start concrete shell design; its results are taken when the program has them.

### 0.4.120 (2026-12-24, modelling options and forms of the three programs, on Ahmed's ask 2026-12-23 20:19 Cairo): PR 1094, 1096, 1097, 1098, 1099, 1100, 1101, 1102, 1103, 1104, 1105, 1106, 1107, 1108, 1109, 1110, 1111, 1112, 1113, 1114, 1115, 1116, 1117, 1118, 1119, 1120, 1121, 1122, 1123, 1124, 1125, 1126, 1127, 1128, 1129, 1130, 1131, 1132, 1133, 1134, 1135, 1136, 1137, 1138, 1139, 1140, 1141, 1142, 1144, 1145, 1147, 1148, 1149, 1150, 1151, 1152, 1153, 1154, 1155, 1156, 1157, 1158, 1159, 1160, 1161, 1162, 1163, 1164, 1165, 1166, 1167, 1168, 1169, 1170, 1171, 1172, 1173, 1174, 1175, 1176, 1177, 1178, 1179, 1180, 1181, 1182, 1183, 1184, 1185, 1186, 1187, 1188, 1189, 1190, 1191, 1192, 1193, 1194, 1195, 1196, 1197, 1198, 1199, 1201, 1202, 1205
**New: modelling options and forms in all three programs**
- ETABS (.EDB): changes to what a model already has are written: assignments, loads, load cases, combinations, hinges, links, section cuts, renames and deletes. A story can be deleted with its structure or with the structure kept. Also Section Designer shapes, Concrete Tee and L, layered slabs and walls, response spectrum functions kept as their own code, .dxf import, slab panels and support lines.
- SAP2000 (.SDB): cold formed sections, joists, column and beam rebar, frame hinges, tendon loads, constraints, staged, steady state and PSD cases, wind codes, link types, area springs and edge releases, renames; .dxf and SASSI export, saved model settings and the report writer.
- SAFE (.FDB, 20.1 and 22.7): changes to properties, strips, springs, cases, combinations and assignments, Tee, L and General sections, staged and Ritz cases, slab design codes, layers, new models. SAFE's results show right after a Run (not proven yet).
- The Engine's window, forms and colours look like each program's own. A large Run is shorter, and its report names results that were not read or not checked.

**Not proven yet**
- [docs/NOT-PROVEN.md](https://github.com/ahisham92/etabs-promax/blob/v0.4.120/docs/NOT-PROVEN.md) lists every item written without a save of the program to compare, with the save that would confirm each one. The Engine's save message names them too. Keep a copy of the model before the first save with one of them. The two most at risk, because the program may refuse to open the file:
  1. Slab panels and support lines in the .EDB and .FDB. Each such save keeps `<name> (no slab panels)` beside it: open that one if the program refuses the other. It is settled by one model with one slab panel and one support line, saved in ETABS Ultimate or SAFE 20.1.
  2. Layers on a slab or wall in SAFE 20.1. Each such save keeps `<name> (no layers).FDB` beside it. It is settled by a wall changed to layers in SAFE 20.1 and saved.
- Nobody has opened a file of ours in SAFE 22.7 yet.
- SAP2000 24 losing its results on a second run: the fix is in, and its check on a PC with SAP2000 24 is still to come.

**Faults in earlier versions, fixed here: check your models.** The update corrects the app. Models are put right only where it says so.
- **Wrong response spectra, 0.4.35 to 0.4.119.** Curves made by the assistant (0.4.35 on) or by the Engine's form on an ETABS model (0.4.74 on) were wrong for some codes, several of them too low, which is unsafe: Italian NTC 2008 and 2018, NBCC 2005 and 2010, KBC, IS 1893:2016 soil III past 4 s, Eurocode 8 for Singapore and Norway, and others. ASCE 7-10, ASCE 7-05 and IBC 2006 to 2015 on site class B were 10 to 20% low in 0.4.35 to 0.4.61. Functions made in the program's own form and seismic patterns the program calculates are not affected. Updating does not correct a function already in a model: make it again in the program's own form, pick it in the load cases and run again. The full list of codes, soils, periods and sizes, how to spot such a function, and two codes ETABS itself changes when a file is opened again (Peru E.030 with an irregular structure, NBCC 2015) are in [docs/WRONG-SPECTRA-0.4.35-TO-0.4.119.md](docs/WRONG-SPECTRA-0.4.35-TO-0.4.119.md).
- **Steel I, angle and pipe sections added in the Engine, 0.4.113 to 0.4.119.** ETABS can close at Define > Section Properties > Frame Sections. The next save from the Engine repairs the file.
- **End releases lost on drawn frames, ETABS 0.4.116 to 0.4.119, SAP2000 0.4.118 and 0.4.119.** In ETABS, quick braces were saved with fixed ends though the box said Pinned. In both programs, releases, angle and offsets picked in the Properties of Object box did not reach frames drawn in an elevation or 3-D view, such as a straight frame between two levels. Not repaired by the update: set the releases, angle and offsets again and run again.
- **Load combinations added in the Engine to a SAFE 22.7 file, 0.4.113 to 0.4.119.** They were written in ETABS 23.2's format. What SAFE 22.7 does with them was not seen; SAFE 20.1 closed on the same record. Go back to the .FDB from before that save and add the combinations again.
- **Diaphragm Forces of load cases, ETABS models of 5,000 objects or more, 0.4.69 to 0.4.119.** The values of plain load cases stood two columns to the left of their headings, and from 0.4.97 the table had no combinations. Do not use that table from those versions; run the model again in this one.
- **Slab rebar drawn in the Engine in a SAFE 20.1 file of two or more stories, 0.4.118 and 0.4.119 (not confirmed by a SAFE save).** It may stand on the wrong story, counted from the bottom instead of the top. Check its story in SAFE and draw it again if it is wrong.
- **SAP2000 generated hinges after a frame is deleted, seen in 0.4.119; earlier versions were not checked.** Deleting a frame from the .SDB in the Engine moved the hinges of later frames to the wrong frame. Compare the hinges with a copy from before the delete, assign them again where they differ and run again.

**Known gaps**
- SAP2000: automatic frame hinges are refused by name (user defined hinges are written), and relabelling is not written into the .SDB yet.
- An .EDB saved by ETABS with several composite beams, a joist from ETABS's own library or designed walls does not open in the Engine ("This file cannot be changed without the program yet"). This is an old gap, not new in this version; the fix comes in the next release.
- Design settings and design results follow in the next release.

### 0.4.119 (2026-12-22, ETABS and SAP2000 finalized, everything on main, on Ahmed's ask 2026-12-22 13:46 Cairo): PR 1068, 1070, 1071, 1072, 1073, 1074, 1075, 1076, 1077, 1078, 1079, 1080, 1081, 1082, 1083, 1084, 1085, 1086, 1087, 1088, 1089, 1090, 1091, 1092, 1093
- ETABS .EDB: steel I (with fillet), angle, pipe and trapezoid sections are written with ETABS 23.2's own values (PR 1080, 1083, 1088); composite wall options and objects drawn on just-merged joints (PR 1068, 1070, 1073); the remaining forms from the 2026-12-22 pictures (PR 1082, 1093).
- SAP2000 .SDB: every auto seismic code, histories, buckling, spectra, combinations, vehicles and lanes, section cuts, hinges, links and nonlinear settings (PR 1071, 1072, 1075 to 1079, 1086, 1090); forms from the 2026-12-22 pictures (PR 1082, 1091, 1093); Ehab's SAP2000 24 findings (PR 1087, 1092).
- SAFE 20.1 .FDB: tendons, strips, slab rebar, slab types and sections from Ehab's saves (PR 1081, 1084, 1085, 1089).
- Several windows also from an outside chat: calls run on the chosen model (PR 1074).
- Known gaps, refused by name: ETABS section sizes ETABS was not seen to make (metre models, fillet radii) and general grid lines; SAP2000 seismic codes KDS 41 17 00-2019, TSC-2018 and Italian NTC until their values are given, pile foundation types, and form options no SAP2000 save shows. The SAP2000 24 fixes wait for Ehab's rerun.

### 0.4.118 (2026-12-22, everything on main, on Ahmed's ask 2026-12-22 08:49 Cairo to publish once the several-windows check was done): PR 962, 965, 966, 967, 968, 969, 970, 971, 972, 973, 974, 975, 976, 977, 978, 980, 981, 982, 983, 984, 985, 986, 987, 988, 989, 990, 991, 992, 993, 994, 996, 997, 998, 999, 1000, 1002, 1004, 1005, 1006, 1007, 1008, 1009, 1010, 1011, 1012, 1013, 1014, 1015, 1016, 1017, 1018, 1019, 1020, 1021, 1022, 1023, 1024, 1025, 1027, 1028, 1029, 1030, 1031, 1032, 1033, 1034, 1035, 1036, 1037, 1038, 1039, 1040, 1041, 1042, 1043, 1044, 1045, 1046, 1047, 1048, 1049, 1050, 1051, 1052, 1053, 1054, 1055, 1056, 1057, 1058, 1059, 1060, 1061, 1062, 1063, 1064, 1065, 1066, 1067
- Several CSI ProMax windows: each stays with the program window it was opened from, with its own model and chat, and none restarts by itself (PR 976, 1067).
- ETABS .EDB: more of what ETABS 23.2 saved is written (punching overwrites, composite walls, design section cuts, spline and circular edges, floors of section None), and three causes of every later save being refused are fixed (PR 962 to 975, 1037, 1062 to 1065).
- SAP2000 .SDB: solids, cables, lanes and moving cases, fillet I sections, section cuts by a quadrilateral (PR 977 to 986, 997, 1004, 1005, 1032 to 1036, 1066); forms and menus as SAP2000 26.3 has them (PR 988 to 1002, 1014, 1038).
- SAFE .FDB: many more changes written for SAFE 20.1 and 22.7 (PR 1000, 1006 to 1054); forms and menus as SAFE 20.1 has them (PR 1048 to 1061); tools SAFE has not are hidden.
- Known gaps: ETABS trapezoid sections are still refused by name (PR 993); SAP2000 fillet I sections are written with a named shear-area gap (PR 997).

### 0.4.117 (2026-12-17, SAP2000 round finalized, everything on main, on Ahmed's ask 2026-12-16 15:34 Cairo to publish after the SAP2000 round): PR 922, 923, 924, 925, 926, 927, 928, 929, 930, 931, 932, 933, 934, 935, 936, 937, 938, 939, 940, 941, 942, 943, 944, 945, 946, 947, 948, 949, 950, 951, 952, 953, 954, 955, 956, 957, 958, 959, 960, 961, 963
- SAP2000: option rows pass 110 of 110 on P01 and 112 of 112 on Model-B (recount on main e1c89488 plus PR 963); SAP2000 24 fixes PR 925, 927, 928, 929; Model-B grid rows PR 963.

### 0.4.116 (2026-12-16, everything on main, on Ahmed's approval 2026-12-16 01:34 Cairo "then do one publish" and Publish now 12:10 Cairo): PR 756, 757, 758, 759, 760, 761, 762, 763, 764, 765, 766, 767, 768, 769, 770, 771, 772, 773, 774, 775, 776, 777, 778, 779, 780, 781, 782, 783, 786, 787, 788, 789, 790, 791, 792, 794, 795, 796, 797, 798, 799, 800, 801, 803, 804, 805, 806, 807, 808, 809, 810, 811, 812, 813, 814, 815, 816, 817, 818, 819, 820, 821, 822, 823, 824, 825, 826, 827, 828, 829, 830, 831, 832, 833, 834, 836, 837, 838, 839, 840, 841, 842, 843, 844, 845, 846, 847, 848, 849, 850, 851, 852, 853, 854, 855, 856, 857, 858, 859, 860, 861, 862, 863, 864, 865, 866, 868, 869, 870, 871, 872, 873, 874, 875, 876, 877, 878, 879, 880, 881, 882, 883, 884, 885, 886, 887, 888, 889, 890, 891, 892, 893, 894, 895, 896, 897, 898, 899, 900, 901, 902, 903, 904, 905, 906, 907, 908, 909, 910, 911, 912, 913, 914, 915, 916, 917, 918, 919, 920
- SAFE 20.1: middle-group rename test (PR 917); hyperstatic Springs = 0 (PR 918).
- ETABS 20.0 .EDB: FrameMomentBeam@5 record, so Ehab's U1a model reads whole (PR 919).
- Field test: the headless browser keeps to its time limit (Ehab's Modeler-step hang, PR 920).

### 0.4.115 (2026-12-13, everything on main, on Ahmed's ask 18:13 Cairo to merge and publish everything open by him or Ehab): PR 747, 748, 749, 750, 751, 752, 753, 754
- Plug-in pipe: a window that reconnects after a hand-over is no longer reset (a flaky CI test, PR 748).
- SAFE 20.1 .FDB: a real SAFE 20.1 model now reads 7 of 11 sections (was 4): notes texts, concrete overwrites, design preferences (PR 750).
- Field test: answers ETABS's and SAP2000's "maximum number of import errors" box in its own scratch windows, which made them look frozen on 8 December (PR 751); fails by name on a model the Engine can't read, ends starts that never answer, and still runs the real models after a stuck scratch window (PR 749); puts the program's own save in New model files so a new Engine model saves as .EDB/.SDB (PR 753).
- Results: the solver files reader from Ahmed's PR 441 (joint results and modes from .Y files, with its proof against the program) is in Core, tested, but not wired into the run, which keeps the .Y reader of PR 617/621 (PR 752).
- Test reports: 0.4.114 on real models (PR 747) and its rerun with the PC signed in (PR 754).

### 0.4.114 (2026-12-07, everything on main, on Ehab's ask 20:39 Cairo to publish what we have; published on Ahmed's approval 21:38 Cairo): PR 467, 723, 724, 725, 728, 729, 730, 731, 732, 733, 734, 735, 736, 737, 738, 739, 740, 741, 742, 743, 744
- Read-back: last-digit differences from display units are no longer differences; model tables keep every digit (PR 724).
- SAP2000 button test: file commands and commands SAP2000 lacks are not buttons (PR 725).
- ETABS .EDB: 0.4.113 every-option fixes, bugs 1/38, 4, 7, 8, 9, 13, 16, 18 (PR 728); developed elevations (PR 732, 738); dimension lines (PR 738); section cut delete, pier rename/delete, master and similar stories (PR 731); story rename follows into groups, overwrites and auto loads (PR 736); story colour, reverse_frames keeps groups, reshaped areas named not dropped (PR 740); active degrees of freedom and merge tolerance (PR 743). Links, reference geometry, curves and user mesh are refused by name.
- SAP2000 .SDB: parabola, sloping and many-segment tendons (PR 729); 0.4.113 report bugs 2-14 (PR 733, 735, 741); ASCE 7-16 seismic and ASCE 7-16/7-10 wind as SAP2000's own auto load records, other codes refused by name (PR 734, 739); foundations, extrusion path and developed elevation (PR 467).
- SAFE 20.1 .FDB: field-test fixes (PR 730); every-command test, more SAFE 20.1 steps written, ETABS/SAP2000-only commands hidden on a SAFE model (PR 744).
- Engine: a new model saves as .EDB/.SDB from a generic program save placed in %LOCALAPPDATA%\CsiProMax\New model files (PR 737; .FDB still refused).
- Tests: coverage list of every Engine command and option per program (PR 742); 0.4.113 test reports (PR 723).

### 0.4.113 (2026-12-06, everything on main, on Ahmed's ask 22:56 Cairo to publish everything we have for now): PR 613, 624, 626, 627, 628, 629, 630, 631, 632, 633, 634, 635, 636, 637, 639, 640, 641, 642, 643, 644, 645, 646, 647, 648, 649, 650, 651, 652, 653, 655, 656, 657, 658, 659, 661, 662, 663, 664, 665, 666, 667, 668, 669, 670, 671, 673, 674, 675, 676, 677, 678, 679, 680, 681, 682, 683, 684, 686, 687, 688, 689, 690, 691, 692, 693, 694, 696, 697, 698, 700, 701, 702, 703, 704, 705, 706, 707, 708, 709, 710, 712, 713, 714, 715, 716, 717, 718, 720, 721
- EDB save: object table rows named one by one; SAP2000-only rows, constraints and moving loads refused on ETABS models (PR 613).
- Write wall openings into the .EDB as ETABS does (PR 624).
- Write new objects under labels a relabel freed (PR 626).
- EDB save: material Damping Parameters row written; unproven form rows named (every-button test) (PR 627).
- EdbSave: link acceptance criteria given after the link was saved are written (PR 628).
- New frames take no releases from the frame they copy (PR 629).
- SAFE 20.1 .FDB read whole and written, proven in SAFE 20.1 itself (PR 630).
- EdbSave: frame, area and joint form rows into the .EDB (added mass, partial fixity, insertion, stations, LLRF) (PR 631).
- Deleted objects leave their groups; relabel onto a deleted label is written (PR 632).
- Openings keep A labels on relabel; opening after divide finds its wall (PR 633).
- Relabel stand-in label only for objects the save deletes (PR 634).
- EdbSave: area local axes, material overwrite and auto edge constraint into the .EDB (ETABS saves A09-A11) (PR 635).
- SAP2000 .SDB: every Engine command saved (rigid zone factor kept, definitions first, more writes) (PR 636).
- Write a pipe made by define_frame_shape into the .EDB (PR 637).
- EdbSave: material, frame section and deck notes and a frame section's colour into the .EDB (PR 639).
- EDB writer: wall pieces from Divide Walls for Openings (R37) (PR 640).
- EDB save: SAP2000 damper written as ETABS's damper; strain loads are SAP2000's only (PR 641).
- EdbSave: delete a frame whose end joint is restrained, as ETABS does (R39) (PR 642).
- SAP2000 .SDB: Quake/Wind patterns, global Z area loads, Z grid lines, grid and material deletes (PC captures) (PR 643).
- EdbSave: steel I fillet radius (accepted J/shear-area gap); notes of every shell property (PR 644).
- SAP2000 .SDB: shell thickness, cardinal point changes and diaphragm joints written as SAP2000 saves them (C08-C15) (PR 645).
- Write nonprismatic sections and Copy to SD Section into the .EDB (PR 646).
- EdbSave: floors of any number of corners, redrawn where deleted (R38) (PR 647).
- SAP2000 .SDB: deleting a diaphragm written as SAP2000 saves it (C16, C17) (PR 648).
- Write the Engine's tendons into the .EDB as ETABS 23.2 keeps them (PR 649).
- SAP2000 .SDB: every pattern type, ASCE 7-16 auto seismic, area loads in every direction, material deletes renumbered (PR 650).
- Write a new steel angle into the .EDB (PR 651).
- SAFE 20.1 .FDB: springs, modifiers, releases, temperature loads, deletes (PR 652).
- Groups: new objects join a group the file has; a bare group line is kept (GROUP Drop F57) (PR 653).
- Engine .EDB save: case and notional form rows proved written; a row with no case or pattern refused by name (PR 655).
- Write targets into a model that has targets already (PR 656).
- SAP2000 .SDB: a group's areas, area section delete, and a deleted section's kept rows (PR 657).
- EDB: joint point spring read and written; slab modifiers of 1 not a difference (PR 658).
- SAP2000 .SDB: load pattern and group deletes written; no story groups SAP2000 never makes (PR 659).
- SAP2000 .SDB: a new Dead load pattern's design limit state entries (PR 661).
- SAP2000 .SDB: delete a frame or area section that is not the last (PR 662).
- SAP2000 .SDB: lateral joint loads land on the file's joints (Model-B rounding) (PR 663).
- ETABS .EDB: strip with no column under an end is written (CPM-STRIP) (PR 664).
- SAFE 20.1 .FDB: moved points, patterns in use, footings and mats, concrete mass (PR 665).
- ETABS .EDB: steel angles with unequal legs and thicknesses (V04-V06) (PR 666).
- Write every tendon kind ETABS saved (bonded, J end, percent, no jacking, spans, segments) into the .EDB (PR 667).
- SAP2000 .SDB: wall corner joint, eFc, grid fields, renamed pattern limit states (PR 668).
- EDB: read a joint's point spring from the low four bytes of its slot (PR 669).
- Every-command test: nothing written while the Engine model changed is a SILENT DROP (PR 670).
- SAP2000 every-command test: silent drops counted as failures (PR 671).
- SAFE 20.1 .FDB: design strips (PR 673).
- define_grids keeps the model's own line order (silent drop in the ETABS run) (PR 674).
- SAP2000 .SDB: column rebar and end offsets written; wall openings and ETABS tables refused on SAP2000 (PR 675).
- SAP2000 button test: second options, real change checked, CPM_LIST total (PR 676).
- SAP2000 .SDB: piers, spandrels and connection preferences say SAP2000 has none; reference lines and lanes refused by name (PR 677).
- Every-command and every-option test on any model: WRITTEN or FAILED only (PR 678).
- Hide tools a model's program does not have (chat list, field steps) (PR 679).
- Engine: Excel import of openings, .e2k reopen check (PR 680).
- SAP2000 .SDB: new solids, tendons, cables and cable sections refused by name; defined tendon section draws a tendon (PR 681).
- ETABS .EDB: joint floor meshing option written (PR 682).
- ETABS .EDB: write Reverse Frame Connectivity (X01/X02) (PR 683).
- Engine .EDB writer: brace over several stories, sloping area as ETABS keeps it (PR 684).
- SAP2000 .SDB: write lanes, cable sections and drawn cables (kinds J and M) (PR 686).
- Engine: Excel read-back keeps loads and load sets; flat slab step edges; small .EDB reopen test (PR 687).
- SAP2000: frame_section_to_sd answers that SAP2000 has no SD convert (kind H) (PR 688).
- Engine: Excel read-back keeps combinations and numbers to the last digit (PR 689).
- Excel and .e2k read-back fixes, flat slab edges, load set steps (test on any model, part 2) (PR 690).
- ETABS .EDB: reverse a hinged beam, hinges kept in place (PR 691).
- ETABS .EDB: seismic and wind patterns on a model with only Dead and Live (PR 692).
- SAP2000: moved joints keep their names; merged corners leave a triangle (kinds F, G) (PR 693).
- ETABS .EDB: new concrete sections on a model with no computed beam section (PR 694).
- ETABS .EDB: new columns on a model with no lone column joint (PR 696).
- SAP2000 .SDB: define_stories, align_joints and merge_joints written (kinds F, G) (PR 697).
- ETABS .EDB: new beams on a model in millimetres (PR 698).
- SAP2000 .SDB: Convert Combos to Nonlinear Cases written (kind D) (PR 700).
- ETABS .EDB: the first frame line load in a model with none (PR 701).
- Engine: template and table beams take station spacing in the model's unit (PR 702).
- ETABS .EDB: first shell uniform load set and its assignment (small sample) (PR 703).
- SAP2000 .SDB: Convert Combos to Nonlinear Cases written (kind D) (PR 704).
- Every-command test: a refused save no longer fails the next checks (00-base 12 -> 2) (PR 705).
- ETABS .EDB: new base joints of beams and braces take the Engine's restraint (PR 706).
- SAP2000 .SDB: general reference lines written and deleted as SAP2000 26.3 saves them (kind C) (PR 707).
- SAP2000 .SDB: a straight tendon drawn between two joints written as SAP2000 26.3 saves it (kind B) (PR 708).
- ETABS .EDB: Set Load Cases to Run is written and read (PR 709).
- Excel read-back keeps a mm model's small numbers (00-base) (PR 710).
- SAP2000 .SDB: solids written as SAP2000 26.3 saves them (kind A) (PR 712).
- ETABS .EDB: a beam's end moved onto another point (reshape, align) (PR 713).
- SAP2000 .SDB: reference lines through 3+ points and with Z (R03, R04) (PR 714).
- ETABS .EDB: link line/area spring length and area written in any units (PR 715).
- ETABS .EDB: cardinal point by assign_frame_data reads back as the Engine's line (PR 716).
- ETABS .EDB: a plan point named only as a rebar size is still lone (PR 717).
- ETABS .EDB: wall pieces upright, relabelled column that lost a story keeps its label (PR 718).
- SAP2000 button test: no flat solid, solids between areas in different planes (PR 720).
- SAFE 20.1 .FDB: a column's top moved in plan (PR 721).
- SAFE 20.1 .FDB work by Ehab Abdelmoneam (emmoneam): PR 630, 652, 665, 673, included as merged, unchanged.
- Known gap: SAP2000 parabola and sloping tendons are refused by name.
- Known gap: ETABS refuses to open some small sample models.
- SAFE 20.1 .FDB is opened and saved directly (PR 665, 673); SAFE 23 .FDB is not yet.

### 0.4.112 (2026-12-05, the bottom-wide trapezoid fix, layered slab and wall properties, SAFE floors, with everything merged since 0.4.111; on Ahmed's approval 2026-12-05 23:15 Cairo): PR 540, 571, 573, 574, 575, 576, 581, 582, 583, 584, 586, 587, 588, 589, 590, 591, 592, 593, 595, 596, 597
- Engine save: functions (user, code and shape forms) and nonlinear static, buckling, response spectrum and modal history cases into the .EDB (PR 540).
- EDB: user hinge definitions (P, V, T, M) written from the form's rows (PR 571).
- Engine .EDB save: a middle story deleted, as ETABS saved it (S05) (PR 573).
- ETABS .EDB: M2/M3 frame releases (R30, R31) and spandrels/piers on new frames (PR 574).
- EDB writer: hinge pivot, concrete, BRB, degrading hysteresis (K01) (PR 575).
- ETABS .EDB: exponential damper links (I11) (PR 576).
- EDB strips: wall and opening corners along a strip, stations from the model's mesh (PR 581).
- EDB writer: interacting, parametric, fiber and force-controlled hinges (K02) (PR 582).
- Engine .EDB save: write the auto seismic/wind forms' table rows as ETABS's own records (PR 583).
- ETABS .EDB: concrete trapezoid sections (J within 2e-4, accepted) (PR 584).
- EDB writer: lateral displacement and time period targets (J03, J04) (PR 586).
- ETABS models take only ETABS's own tables (SAP2000/SAFE-only rows refused) (PR 587).
- EDB writer: steel design preferences and pier design overwrites from the form's rows (PR 588).
- ETABS .EDB trapezoid: J within 8e-5 of ETABS (PR 589).
- EDB writer: notional load patterns, X and Y, and a changed ratio (J02) (PR 590).
- SAFE scratch: grid datum at the floors' level, tables one at a time, import verdict first (PR 591).
- EDB: read and write layered slab and wall properties (defs-L L10-L12) (PR 592).
- EDB writer: tendon section notes (L05) (PR 593).
- EDB writer: steel preferences fields 60/62 as ETABS saves them (PR 595).
- ETABS models take no joint patterns, frequency-dependent links or tendon Model as Elements (PR 596).
- EDB writer: write bottom-wide trapezoids (PR 597).

### 0.4.111 (2026-12-05, SAP2000 proven 123 of 123 with the modal run, and SAP2000 24 fixes, with everything merged since 0.4.110; on Ahmed's approval 2026-12-05 20:05 Cairo): PR 559, 560, 561, 563, 564, 565, 566, 567, 568, 569, 570
- EDB: one-story and turned braces, stacked new columns, lone joints, groups and pier labels written (PR 559).
- EDB save: functions from batch I (user, generated time histories, UBC 97, ASCE 7-16, Eurocode 8) (PR 560).
- Engine ETABS input: only ETABS's own lateral codes; user loads per diaphragm (PR 561).
- Field test on older programs: SAP2000 24 round-trip crash fixed, ETABS 20 gaps named (PR 563).
- Engine .EDB save: spandrel labels on frames, beams on a new column's joints (PR 564).
- SAFE 20.1 floors by their points, the file's units kept, modal max/min; SAP2000 24 .s2k open time (PR 565).
- Engine offers every ETABS seismic (31) and wind (28) code, written as ETABS's own record (PR 566).
- EDB: batch I files open; nonlinear links written from the form's rows (PR 567).
- ETABS 20: functions kept as user points named, time history through its table, Sine with no period, per-story wind rows (PR 568).
- EDB: section cut by group All written as ETABS saved I08 (PR 569).
- Quotes in names as ETABS and SAP2000 write them; case run state and DALM combos are no loss (SAP2000 24) (PR 570).

### 0.4.110 (2026-12-05, SAFE 23.3 field test no longer hangs at start, with everything merged since 0.4.109; on Ahmed's approval 2026-12-05 18:33 Cairo): PR 525, 526, 527, 528, 529, 530, 531, 532, 533, 534, 535, 536, 537, 538, 539, 541, 542, 543, 544, 545, 546, 547, 548, 549, 550, 551, 552, 553, 554, 555, 556, 557, 558
- Engine commands into the .EDB: every-command test on the run copy, and the first gaps it found (PR 525).
- EDB writer: definition deletes written into the .EDB (PR 526).
- SAP2000 .SDB: link properties and mass source changes written straight in (PR 527).
- SAP2000 .SDB: more Engine buttons saved directly (definitions, modifiers, offsets) (PR 528).
- Engine .EDB save: grid lines (add_grids, define_grids), no refusal (PR 529).
- EDB writer: every definition delete before the end of its list, as ETABS 23.2 saves it (PR 530).
- SAP2000 writer: frames and areas at free joints, braces, walls (no refusals) (PR 531).
- EDB save: braces, replace floors on new corners, replicated base columns written straight into the .EDB (PR 532).
- Engine .EDB save: story rename and story on top (define_stories, add_stories), no refusal (PR 533).
- EDB writer: the last refused definition deletes, as ETABS 23.2 saves them (PR 534).
- SAP2000 .SDB: new sections and modal cases save on the real pile model (PR 535).
- SAP2000 .SDB: diaphragm constraints, section cuts, insertion points 1-11, cases to run saved directly (PR 536).
- EDB writer: deletes with load sets, auto wind, staged and nonlinear chains after them (PR 537).
- EDB writer: a floor on new corners as ETABS saves it (R24) (PR 538).
- EDB save: auto seismic/wind as ETABS's own records, P-Delta, mass source, temperature (PR 539).
- EDB save: forms' table rows named by table, not one refusal; new tendon sections (PR 541).
- SAP2000 writer: new sections get SAP2000's defaults; delete a combination others use (PR 542).
- Engine .EDB save: story inserted under crossing columns (S02), top story deleted (S04) (PR 543).
- SAP2000 .SDB: new objects, static cases and reverse saved directly (PR 544).
- EDB: null lines and slab line releases written and read (R26, R27) (PR 545).
- SAP2000 .SDB: reversed areas and new concrete in Tonf models saved directly (PR 546).
- EDB: read files with walking vibration, auto construction, table sets and RLLF set (PR 547).
- Engine .EDB save: groups, springs, pier/spandrel names, diaphragms, strips, hinges, named modifiers and releases (PR 548).
- SAP2000 writer: reversed area keeps its loads and the Engine's corner order (PR 549).
- EDB: relabel_objects and one-action slab line releases written (R28, R29) (PR 550).
- EDB save: deck, friction isolator, walking vibrations, table sets, auto construction (PR 551).
- SAP2000 .SDB: grid lines written as SAP2000's Grids form writes them (PR 552).
- SAP2000 .SDB: delete a combination other combinations use (PR 553).
- EDB save: each seismic code as ETABS's own record, User Loads (PR 554).
- SAP2000 writer: add a tendon section (Q12) (PR 555).
- Engine save: no same-key crash on two-direction links; taken-back steps keep the save time (PR 556).
- Field test: never hang at Step 0 on Windows' process list (SAFE 23.3 colleague) (PR 557).
- SAP2000 .SDB: new tendon section saved straight into the .SDB (PR 558).

### 0.4.109 (2026-12-05, SAP2000 moving a joint on a warped area, and load patterns; closes the gap left in 0.4.108): PR 522, 523
- SAP2000 writer: warped areas and load patterns with generated wind steps (no refusals) (PR 522).
- SAP2000 .SDB: button-by-button save test on real models, fewer false refusals (PR 523).

### 0.4.108 (2026-12-05, one complete release for Ahmed (asked for by 13:55 Cairo): every Engine change into the .EDB, the Engine on SAP2000 .SDB and SAFE .FDB directly, writer edits on his real models): PR 510, 515, 516, 517, 518, 519, 520
- SAP2000 writer: edits proven on the real pile model (big test) (PR 510).
- Engine opens SAFE's .FDB directly; writer ready to switch on (PR 515).
- Every Engine change into the .EDB: file writer for 13 kinds, ETABS tables for the rest on Run (PR 516).
- Engine works on the SAP2000 .SDB directly: open, save and same-version run (PR 517).
- EDB writer: new concrete, sections, slab/wall properties, a wall, and story heights with sloping frames, on Ahmed's run copy (PR 518).
- EDB reader: 3-corner floor's empty edge release (R13) (PR 519).
- SAP2000 writer: move a joint that flat areas sit on (PR 520).
- Known gap: SAP2000: moving a joint on a warped area is refused.

### 0.4.107 (2026-12-05, ETABS release: the Engine works on the .EDB directly, no .cpme; on Ahmed's ask 2026-12-05 11:10 Cairo): PR 511, 513
- SAP2000 .sdb: Ahmed's model Model-B, 66 of 73 tables as SAP2000 exports them (PR 511).
- Engine works on the .EDB directly: open, save and same-version run (PR 513).

### 0.4.106 (2026-12-05, interim release for a colleague's test, with Help > Run modelling field test for all programs; on Ahmed's urgent ask 2026-12-05 09:31 Cairo): PR 505, 506, 507, 508, 509
- EDB writer: staged construction case, Other material, first automatic wind load (PR 505).
- EDB writer: design strips with their stations and cuts (add-strip) (PR 506).
- ETABS tables from Ahmed's run copy: 13 tables the samples never had (PR 507).
- SAFE modelling test: save each kind of change the real ETABS model showed (PR 508).
- SAP2000 .sdb: Ahmed's real model Model-B reads byte for byte (tendons, steel overwrites) (PR 509).

### 0.4.105 (2026-12-04, what is on main for the modelling field test, with Help > Run modelling field test for SAFE; on Ahmed's ask to publish what we have now and publish again once step 1 is finished): PR 426, 427, 429, 430, 431, 432, 433, 434, 435, 436, 437, 439, 440, 442, 443, 444, 445, 446, 447, 448, 449, 450, 451, 452, 453, 454, 455, 456, 457, 458, 459, 460, 461, 462, 463, 464, 465, 466, 468, 469, 470, 471, 472, 473, 474, 475, 476, 477, 478, 479, 480, 481, 482, 483, 484, 485, 486, 487, 488, 489, 490, 491, 492, 493, 494, 495, 496, 497, 498, 499, 501, 502, 503
- Engine tools on the open ETABS/SAP2000/SAFE model: the change goes into its own tables, no second window (PR 426).
- Engine: SAP2000's New Model templates build their models (PR 427).
- SAP2000 Draw in the Engine: cables, tendons, links, solids (PR 429).
- Read and write .EDB/.SDB/.FDB without the program: the file wrapper (PR 430).
- ETABS objects in the Engine: links, curves, reference geometry, dimension lines, developed elevations, user mesh, Draw menu (PR 431).
- Read .EDB records by learnt layouts: 9 of 11 sections written back byte for byte (PR 432).
- More Engine edits reach SAP2000 and SAFE; ETABS table rows for the live save (PR 433).
- ETABS table rows: sections, modifiers, piers, diaphragms, temperature loads (PR 434).
- SAP2000 2D/3D frames, Wall, Slab and Shells templates as SAP2000 26.3 makes them (PR 435).
- Engine Run asks which program version to run in, and never loses part of the model silently (PR 436).
- Field test: keep each program version's own model file for CSI ProMax's file reader (PR 437).
- ETABS table rows: load combinations, linear static cases, mass source (PR 439).
- Live ETABS change: all of it goes in, or none of it (PR 440).
- Program files: records never filled, optional wall sections, per-story blocks, clearing results as on unlock (PR 442).
- Program files: read an .edb's objects as the program's own lines (PR 443).
- Program files: write joints, frames, areas, sections and loads into an .edb as the program saves them (PR 444).
- Program files: read a SAP2000 .sdb's model as SAP2000's own .s2k tables (PR 445).
- SAP2000 Staircases and Storage Structures templates as SAP2000 26.3 makes them (PR 446).
- SAP2000 and SAFE carry grid name and bubble size, a base joint in a group, and a combination made nonlinear (PR 447).
- Engine run reads shell results ten load cases a call (PR 448).
- ETABS design tables read as ETABS 23.2's own rows (preferences, combos, overwrites, strips, labels) (PR 449).
- Program files: write a SAP2000 .sdb's edits as SAP2000 26.3 saves them (PR 450).
- Program files: .edb writer measured against ETABS's own saves, and the edits of series 2 (PR 451).
- align_joints trim/extend: refuse a boundary that is not a beam (CI seed 391899) (PR 452).
- SAP2000 templates: Underground Concrete as SAP2000 26.3 makes it (PR 453).
- ETABS table rows: 43 more of ETABS's own model tables, 64 of 127 complete from the .edb (PR 454).
- Read a staged construction case's stages from the .edb (PR 455).
- SAP2000 Draw and Edit > Extrude: the remaining commands, as SAP2000 26.3 has them (PR 456).
- SAP2000 writer: new frame in a model with concrete overwrites gets SAP2000's 1 (PR 457).
- ETABS table rows: cookie-cut floor mesh, hinges in links, staged durations (PR 458).
- Record layouts: area modifiers, joint springs, frame loads, wall design flag (ETABS 23.2 edits2 27 to 38) (PR 459).
- SAP2000 .sdb: 59 of 64 tables read as SAP2000 26.3 exports them; auto loads, springs, masses, cuts read (PR 460).
- Run in another version than the model's: the .e2k goes in, with a notice (PR 461).
- Read the analysis options from the .edb (active DOF, hinges, P-delta, auto mesh) (PR 462).
- SAP2000 writer: proven table fields, groups, coordinate systems, area loads (PR 463).
- Record layouts: ETABS 23.2 saves of older files, staged stages (PR 464).
- Analysis options from an .edb first made in an older ETABS (PR 465).
- SAP2000 templates: Underground Concrete trucks, haunch, Y opening; Straight pipe (PR 466).
- SAP2000 writer: joint loads, masses, springs, modifiers, section cuts; functions after PR 460 (PR 468).
- Staged construction options read from the .edb; automatic load cases start from NONE (PR 469).
- Record layouts: edit series 3 and the run record's split (PR 470).
- SAP2000 .sdb: frame point load distance and value read at their bytes (PR 471).
- Program files: .edb writer edits from ETABS 23.2's edit series 3 (101-160) (PR 472).
- SAP2000 .sdb: automatic design combinations, wave settings, plot function type; pile model 63 of 64 (PR 473).
- SAP2000 writer: case loads, library and default materials (PR 474).
- SAFE 23 .FDB files read and written back byte for byte (PR 475).
- Model text from the .EDB: non-uniform load restriction, 23.x end offsets, user concrete curve, dimension lines (PR 476).
- SAP2000 templates: Underground Concrete holes (SAP2000's layout, Engine's counts) (PR 477).
- SAFE .f2k: a column's far end set free stays free (PR 478).
- SAP2000 writer: materials with the engineer's own values, every library material; envelope type after PR 473 (PR 479).
- ETABS settings tables from the .edb; creep ratio, N1 x N2 mesh and staged initial case rows (PR 480).
- Model text from the .EDB: floor auto mesh, Add Restraints, eigen case values (PR 481).
- Model text from the .EDB: a floor first made in ETABS 19.1 is Add Restraints Yes (PR 482).
- SAP2000 Underground Concrete: truck Load N, trucks with holes, haunch with the Y opening (PR 483).
- SAP2000 writer: a material's unit weight by table edit (x014) (PR 484).
- ETABS tables: auto seismic and wind definitions (PR 485).
- Model text from the .EDB: automatic seismic and wind load definitions (PR 486).
- EDB writer: clearing results drops what the analysis generates, as the program's unlock does (PR 487).
- EDB writer: an automatic seismic or wind load copied from another pattern, with its code (PR 488).
- ETABS tables from the .edb: openings' diaphragms and joints' own places (PR 489).
- ETABS tables: user stress-strain curves as typed (PR 490).
- Steel with a user stress-strain curve writes its points, as ETABS does (PR 491).
- EDB writer: RS functions of a code, the first seismic loads, story height moves wind loads (PR 492).
- EDB writer: an empty section designer section (add-sd-section) (PR 493).
- EDB model: 19 more automatic seismic codes, learnt from capture b13 (PR 494).
- Modelling field test: SAFE one-change .FDB saves, writer copy, sample files, installed versions (PR 495).
- ETABS tables from the .edb: display and output colours (PR 496).
- Record layouts: a section designer polygon ends with a text (edits4 412-414) (PR 497).
- EDB writer: a section designer section copied from one ETABS computed (PR 498).
- EDB writer: frame hinges and axial P hinge definitions, as ETABS 23.2 saves them (PR 499).
- Auto seismic and wind from an .edb: periods and defaults (PR 501).
- EDB writer: a copied section designer section gets its own place in the shapes list (PR 502).
- Help > Run modelling field test for SAFE (and each installed program): one click (PR 503).

### 0.4.104 (2026-12-04, the chat in the programs uses the ready tools before code; Settings, Runs can run the analysis and design after the chat changes the model; on Ahmed's standing rule to merge and publish): PR 422, 425
- The chat in ETABS, SAP2000 and SAFE uses the ready tools before writing code, and Settings, Runs has "Run the analysis and the design after the chat changes the model", off by default as Ahmed chose (PR 422).
- More Engine edits reach SAP2000 and SAFE and are read back: SAFE stiffness and property modifiers, frame releases, local axes, point and trapezoid beam loads, mass source, bar sizes, section cuts, null lines, openings, punching overwrites and slab rebar; section cuts also reach SAP2000 (PR 425).

### 0.4.103 (2026-12-04, a field test of modelling only; on Ahmed's standing rule to merge and publish): PR 421
- The field test can check modelling only: --modelling on the command line, or scope modelling in run_field_test, as Ahmed asked on 2026-12-04 (PR 421).

### 0.4.102 (2026-12-03, no false floating error on SAFE-style models; cpm instabilities reads .s2k and .f2k; on Ahmed's standing rule to merge and publish): PR 418
- The instability check joins a large slab to the supports and drop panels inside it, so SAFE-style models no longer show a false floating error, and cpm instabilities reads .s2k and .f2k files (PR 418).

### 0.4.101 (2026-12-03, every Engine edit reaches the programs through their model files; on Ahmed's standing rule to merge and publish): PR 417
- Every Engine edit reaches ETABS, SAP2000 and SAFE through their model files (loose joints, SAFE supports and load signs, run flags), with a test that fails on any new loss (PR 417).

### 0.4.100 (2026-12-02, Engine run: disk space check, strip, soil and section cut results for load cases; on Ahmed's standing rule to merge and publish): PR 415
- The Engine run says how much disk the results need against what is free, and stops writing at 1 GB left, naming what was not kept; Strip Forces, Soil Pressures and Section Cut Forces are read for load cases, with their combinations built in the Engine (ETABS, SAP2000, SAFE); SAP2000 base reaction centroids are no longer summed in built combinations (PR 415).

### 0.4.99 (2026-12-02, define_function in ETABS, SAP2000 and SAFE themselves; on Ahmed's standing rule to merge and publish): PR 413
- define_function works in the programs themselves through each one's Func.FuncRS and Func.FuncTH calls, not only in the Engine (Ahmed asked Claude Desktop on SAP2000 to edit a Eurocode 8 function and was told there was no function tool; PR 413).

### 0.4.98 (2026-12-02, Engine run closes the program by default; Claude desktop app changed only while closed; on Ahmed's standing rule to merge and publish): PR 409, 410
- Engine run closes the program by default, so its licence is freed; design tables listed empty but holding rows go into the pack (PR 410).
- claude-desktop.ps1 stops and says to quit the Claude desktop app first while it is open (from emmoneam's PR 404; PR 409).

### 0.4.97 (2026-12-02, Engine run: results returned whole, on Ahmed's go-ahead: "merge and publish"): PR 407
- Every load case read whole and retried, shown as it arrives and checked against the program; combinations built in the Engine from the load cases with the program's own combination definitions and checked against the program on every run; story, base, diaphragm, pier and spandrel forces read for the load cases; results check.txt (PR 407).

### 0.4.96 (2026-12-02, Claude Desktop link: setup fixes, on Ahmed's go-ahead; everything else stays on hold): PR 405
- claude-desktop.ps1: the app's copy is retried, then copied, when antivirus holds the new DLLs; the Store app is found as Packages\AnthropicPBC.Claude_*; each Claude-Data package's claude_desktop_config.json is written too (PR 405).

### 0.4.95 (2026-12-01, Engine run: result tables read for at most 6 minutes in all; Claude Desktop link; on Ahmed's go-ahead; everything else stays on hold): PR 401, 402
- A large model's result tables read by name get at most 6 minutes in all; joint and member results for every load case (numeric) are never cut; tables left out are named in the notes (Ahmed chose "Ship it as is (6 minutes)", PR 401).
- Claude Desktop MCP server for ETABS, SAFE and SAP2000 (dotnet CsiProMax.dll --mcp); run claude-desktop.ps1 once after the install line; not yet tested on Windows (emmoneam, PR 402).

### 0.4.94 (2026-12-01, no PowerShell window flashing once an hour, on Ahmed's ask; everything else stays on hold): PR 399
- The Tools-menu keeper's sign-in task and Startup shortcut start through keep-plugins.vbs (wscript), so no console window flashes; the running watcher repairs an old task in place. A PC picks this up the next time CSI ProMax opens there, or when the install line runs again (PR 399).

### 0.4.93 (2026-11-30, Engine run: no table stalls the results read, helper window fixes, earlier results kept; on Ahmed's go-ahead; everything else stays on hold): PR 395, 396, 397
- A table read one load case at a time stops after 3 minutes and keeps the cases it read; the pack notes name what was cut short (PR 395).
- Helper window at full speed; helper-thread start race fixed (PR 396).
- The next run keeps the joint and member results an earlier run already read and reads only what is missing (PR 397).

### 0.4.92 (2026-11-29, Engine run: numeric results calls fixed, on Ahmed's go-ahead; everything else stays on hold): PR 393
- Numeric results calls made on the program's own object, so a large model's results come back fast (PR 393).

### 0.4.91 (2026-11-29, Engine run: joint, frame and shell results for every load case via numeric calls, on Ahmed's go-ahead; everything else stays on hold): PR 391
- Joint, frame and shell results for every load case via numeric calls, two windows, mesh kept for the same model (PR 391).

### 0.4.90 (2026-11-29, large models: joint and member results read as envelope combos, on Ahmed's ask; everything else stays on hold): PR 389

### 0.4.89 (2026-11-29, Engine results: multi-step cases as envelopes, every result read with the run; on Ahmed's go-ahead; everything else stays on hold): PR 386, 387
- Engine run (Ahmed's own run 2026-11-29, analysis 13.7 min, first results 3.4 min after it, then 20+ min on "Diaphragm Forces"): every result is read with the run again (`EngineRun.LaterOnLarge` off; Ahmed: "we need to export all the results not borrow license for each result"); the first tables are read once, not again for the full pack; the model shows locked while it runs and with its results; "NUMBER OF NON-ZERO STIFFNESS TERMS" no longer reported as a mechanism. Next: measure ETABS writing the tables to a file itself and parallel windows on his analysed copy, and why Diaphragm Forces takes 20+ min.

### 0.4.88 (2026-11-29, results read when shown so the Engine's ETABS closes and frees the licence; everything else stays on hold): PR 384
Licence freed soon after the analysis (Ahmed 2026-11-28 23:36: "we need to fix the pulling of results this is extremely important to allow us releasing the license"; his card answer: "Read them when I open them"). On a large model (one that would have needed helper windows), the run no longer reads the joint and member result tables (Pack.Later: "Joint ...", "Element ...", "Area ...", "Frame ...", "Link ..." results; never design, story, modal, base or mesh tables). It reads everything else, then closes the program, so its licence is free. The pack names those tables (manifest "deferred"). When the Viewer shows deformed shapes, reactions, member forces or shell contours for a load case, or opens such a table in Display > Tables, it asks POST run {"later":[tables],"cases":[case]}. EngineRun.Later opens the run's analysed copy (locked with its results, so no analysis runs), minimised, reads those tables for that case, and closes it again 3 minutes after the last read. No helper windows are opened then, so no 5.5 GB copies of the run's files. The field test's completeness check still reads everything (CheckLoss).

### 0.4.87 (2026-11-28, results back sooner on Ahmed's ask while he was away; everything else stays on hold): PR 382
The run's program and its solver now also run at above-normal priority (Ahmed 23:34, "if there is way to assign more to the run to make it faster do so"; never High, solver untouched).

Results back soon after the analysis (Ahmed 2026-11-28 23:14: "the results writing is taking so much time still").  The run window now names the table being read and how many are done (Pack.Reading → RunMonitor.Progress; Ahmed 23:30: "is it still reading the results?"). A large model, one that needs helper windows, now reads its story, modal, base-reaction and design tables first (Pack.Build quick: no "Joint ..." or "Element ..." table, no other tables). They are shown on the model at once (Status first_pack), and then every other table is read as before, from the same read session, so nothing is read twice or lost.
Each run writes "results read trace.txt" beside the model with each table's read time and rows, so the slow tables are measured on the engineer's PC. While a run works, the PC and its screen are held awake through the same power request a video player makes (Ahmed 23:37, "make sure the computer does not lock"; no setting or policy changed, released when the run ends).

0.4.85 proven on Ahmed's PC (2026-11-28 22:52 run of his real model): analysis began 2.3 min after Run. P-delta took 153 s, against 183 s in his own ETABS and 318 s on 0.4.83. The linear cases took 4.2 min, against 5.5 and 10.6.

### 0.4.86 (2026-11-28, run fix: results kept with the model, no false mechanism note; everything else stays on hold): PR 379, 380
Run window: no false "mechanism" or "fewer modes" on a clean run. ETABS's own stability check prints what it looks for ("NUMBER OF NEGATIVE STIFFNESS EIGENVALUES SHOULD BE ZERO FOR STABILITY") and then "= 0, OK.", and the modal case prints "NUMBER OF RITZ MODES FOUND = 30". RunLog.Kind took those for trouble on Ahmed's real model (2026-11-28 22:18). Now those lines are ordinary, and fewer modes is said only when the count found is below the count sought (RunLog.ModesShort).

Results kept with the model, as in ETABS (Ahmed 2026-11-28 22:46: "if it is run the cpme is locked and therefore when I open I see the results and if I unlocked the model then the results are removed"). His 0.4.83 run finished its analysis at 22:18 and saved it at 22:20. Then 0.4.84 came out at 22:25, and 0.4.83 did not yet wait for a run before switching versions, so the Engine restarted while it read the results and they never showed. Since 0.4.84 an update waits for the run. Now:
- The run's pack (.cpmx beside the model file) keeps the stamp of the model that ran (manifest "model_stamp", ModelFile.Stamp). The model opened again exactly as it ran shows its results and is locked (EngineRun.Saved, POST run {"saved":true}).
- A save keeps the results. An edit or Unlock Model removes them, as before.
- A kept run copy that ETABS analysed to the end for the same model (".cpm-analysed" stamp), and still locked, is read again with no new analysis. Unlock Model forgets it, so the next run analyses afresh.
- A run of an unsaved model says to save it, to keep the results with its file.

### 0.4.85 (2026-11-28, urgent run fix: Engine's ETABS and solver no longer slowed by Windows efficiency mode; everything else stays on hold): PR 377
Engine run at full speed (Ahmed 2026-11-28 22:10, "the run is taking so much time"). His real model on 0.4.83 reused its mesh, but every analysis stage in the Engine's minimised ETABS took about twice as long as in his own ETABS in front: P-delta 318 s against 183 s (stiffness solve 156 s against 77 s, forming 7.6 s against 3.7 s), the 104 linear cases 10.6 minutes against 5.5. Same solver, the same 14 threads, the PC about 85% idle and an Intel CPU. Windows 11 puts a background process into efficiency mode (EcoQoS: slower cores, lower clocks). Now the Engine tells the program it started, and every process below it (the solver starts as a process of its own), through SetProcessInformation(ProcessPowerThrottling), not to be throttled, and raises a below-normal priority to normal. Field/FullSpeed.cs, with a line in the run window naming the processes told. Still to prove: a timed run on Ahmed's PC against his 13.6-minute analysis.

### 0.4.84 (2026-11-28, on Ahmed's ask; everything else stays on hold): PR 375
The Engine's Update bar always shows at the top (ETABS, SAP2000 and SAFE Engine): with no newer version known it is a quieter "CSI ProMax 0.4.x: check for updates" line, one click looks now; with one out it is the blue "Update to x now" bar (Ahmed: "keep in the engine the update button clearly"). An Engine run now counts as busy, so an update waits for the run to end instead of switching the window during it.

### 0.4.83 (2026-11-28, urgent run fix: edits go into the meshed run copy, ETABS re-meshes only what changed; everything else stays on hold): PR 373 (plus docs-only PR 372)
Edits go into the meshed copy (Ahmed 2026-11-28 21:04, "Build it, with a check"). The edit test on his PC proved ETABS re-meshes only what changed: one LVL 02 slab deleted took 2.8 minutes to re-mesh, against 12.5 minutes for a whole import. Now an edited model runs like this. If an earlier run left its meshed copy (its .cpm-mesh stamp is there), or the model was opened from an .EDB that is still as it was, that file is kept aside as "<copy> mesh base". ETABS imports the edited .e2k as before (fast, no meshing yet) and the slab tables and cases not to run go in. Every editable table is read and the model's own .e2k export is kept. The mesh base is then opened in the same ETABS and unlocked, and only the tables that differ are written into it in one apply. The check: every editable table is read again and must equal the edited model's, and ETABS's .e2k export of it must match line for line (except the "$ File" line). Only then is it saved as the run copy. Any refusal or difference opens the imported model again, so the run goes on as a full import with the reason in the run lines, and nothing is lost. SAP2000's "Load Pattern Definitions" is never written back; a change there falls back to the full import. Code: Tools/MeshedDelta.cs, EngineRun.KeepAsBase/EditedSource. Open: prove it on Ahmed's PC (edit, run, time it).

### 0.4.82 (2026-11-28, urgent run fix: first run of an unchanged .EDB starts from its own mesh; everything else stays on hold): PR 370
Engine run from the engineer's own .EDB. A model opened from an .EDB (ProgramModelOpen) now records three things: where it came from, the file's write time, and the model's stamp (StructuralModel.OpenedFrom; ModelFile.Stamp is a SHA-256 of the model's JSON as read back). While the model is unchanged and the .EDB is as it was, the first Engine run starts from a copy of that .EDB instead of importing the .e2k. The copy holds the mesh ETABS saved, which saves the 12.5 minutes of meshing on Ahmed's model. Any edit changes the stamp, and the model then goes in from its .e2k as before, so no edit is ever lost. If the kept or copied file will not open (for example an .EDB from a newer ETABS), the run falls back to the .e2k. Open: the edit test (does ETABS re-mesh only the changed parts?) has to pass before edits could go into the meshed copy. .sdb/.fdb copies come once SAP2000 and SAFE open their own files the same way.

### 0.4.81 (2026-11-28, urgent run fix: meshed run copy reopened, stuck solver freed; everything else stays on hold): PR 367, 368
Engine run on Ahmed's real model (17:11, 0.4.80): ETABS took 11.7 minutes to build the analysis model, then stopped with "FILE OPERATION ERROR # 232 ... DELETE ... (CSI ProMax run).Y07". A file left from the 13:43 run was still held open, and the Engine's clean-up had dropped it without a word. Now the run's clean-up asks Windows (Restart Manager) which process holds a run copy's file and ends it (only for files named "(CSI ProMax run)"), then says so in the run's lines. Cancel Run ends ETABS together with its child processes (its solver). Open: why building the analysis model takes 11.7 minutes against about 3 in Ahmed's own ETABS. The e2k route is the suspect.

Why "Creating Analysis Model" takes 12 minutes (proven on Ahmed's PC in plain ETABS, 17:29 to 17:49): after importing the Engine's .e2k by hand and pressing Run, ETABS took 12.5 minutes to build the analysis model, the same as in the Engine. Running that same .EDB again went to "Analyzing" in about 10 seconds. ETABS saves the mesh in the .EDB ("Saving Mesh information"), but a .e2k has none, so every import builds the mesh from scratch. Ahmed's own .EDB already held its mesh. Fix (PR after 367): the Engine writes a stamp ("<copy>.cpm-mesh": a hash of the .e2k without its saved-at line, plus the Modeler model) once ETABS has saved the copy with its mesh. The next run of the same model reopens that copy, unlocking it if it was analysed, instead of importing again. That covers a re-run after a failure or a cancel. Open: a run after an edit still imports, so ETABS builds the whole mesh again. Next is to find out whether ETABS rebuilds only the changed parts when an edit is applied to the meshed copy.

### 0.4.80 (2026-11-28, Engine's ETABS copy runs minimised, part of the urgent run fix; everything else stays on hold): PR 365
The Engine run's program window is minimised on the taskbar, no longer hidden through the API. On 0.4.79 ETABS had still not started the analysis of Ahmed's real model 8 minutes after opening it; his own visible ETABS takes about 3 minutes. His own run's LOG builds the same model as the Engine's copy (129,925 against 129,831 joints, 763,754 against 762,914 equations), so the copy is doing the same work, only more slowly. Open: a timed run of a small model, then of his model, both against ETABS's own time.

### 0.4.79 (2026-11-28, Engine run speed fix on Ahmed's direct ask; everything else stays on hold): PR 362, 364
Engine run time on Ahmed's real model (0.4.77: 22 minutes inside ETABS before its analysis began, 13:43:51 to 14:05:58, against about 3 minutes in his own ETABS; the whole run went past 40 minutes against his 17). The run window no longer searches ETABS's whole window tree every second for its status bar: the bar is found once and its parts are read every 5 seconds, and the program's windows are looked at every 3 seconds (its log still every second). Each of those looks is answered on ETABS's own thread, the one building the analysis model. Also seen: Ahmed ran the same model in his own ETABS at the same time, so two 14-thread analyses shared the PC. Open: a timed Engine run on the PC with nothing else running.

### 0.4.78 (2026-11-28, SAFE 20.1 tester fixes on Ahmed's direct ask; everything else stays on hold): PR 360
SAFE 20.1 tester field test on 0.4.76 (2026-11-28 12:00, SAFE alone: 1652 passed, 8 failed, 4 not tested), on Ahmed's ask. The .f2k writes a section SAFE has no shape for (Concrete Trapezoid, Nonprismatic, SD Section) with its real size, never 0 by 0 (CPM-TRAP stopped the build). The API build of a .f2k notes a refused or sizeless section and goes on; a refusal names SAFE, not SAP2000; a frame refused by its ends goes in by two points, else the message names the stories, heights and units. The blank SAFE model's story takes the file's height as well as its level (SAFE 20.1 kept height 1, so columns from Z = 0 were refused), and the model is worked in and saved in the file's units (the engineer's lb, in model came back as kip, in). The pack takes the program's own summaries (Frame/Area/Joint Assignments - Summary, section summaries, material lists, SAFE's slab design span data) in all three programs. SAFE's own tendon elongation tables are not compared as model tables. Open: SAFE 20.1 still took only part of the Modeler's .f2k through its tables (18 of 35 objects) and why is not known; the fixes above make the API build that follows it work. Unproven until the tester's next SAFE 20.1 run.

### 0.4.77 (2026-11-28, Engine run fix for real models; everything else stays on hold): PR 358
Engine runs name the program's copy after the engineer's file ("FIXED 05-CHECK COLUMNS-00 1 (CSI ProMax run).EDB", ScratchProgram.RunMark; the run's window checks take it as their own, as cpm-field-test ones), clearing the copy an earlier run left. The run window reads only a multi-line text box of the program's run window as its log (ETABS's hidden form held "C:\Safe\MyModel.fdb", which showed as the log). Open: on Ahmed's real model ETABS sat 7+ minutes busy before writing any analysis file (building the analysis model), on 0.4.75 and 0.4.76.

### 0.4.76 (2026-11-28, on Ahmed's direct ask; everything else stays on hold): PR 355
Engine run window shows what is happening (Ahmed, 2026-11-28; ETABS, SAP2000 and SAFE): the message box shows the program's own run window as it shows it (ETABS's "Analyzing" window title and log box, read off the screen every second, hidden or not), else its .LOG, and before either the Engine's own steps and the windows the program has open; Engine steps starts open and stays as left; Show program window brings the program up through Windows (the API does not answer during an analysis, and the 30 s wait used to give the run's program up) and it stays shown for the rest of the run; File Name is the engineer's own file, with the working copy (cpm-field-test-…) on a line of its own. Open: on Ahmed's 0.4.75 run ETABS wrote no .LOG in 4 minutes; the next run's window will show what ETABS was doing.

### 0.4.75 (2026-11-28, published on Ahmed's order; everything else on hold after it)
ETABS forms: Display > Show Tables (325); Section Designer with every shape and the Interaction Surface (327, 337, 338); BRB and Section Designer sections written back to .e2k exactly as ETABS wrote them (326); Link/Support Properties, all 15 link types, directional and hysteresis forms, with EtabsLinkRoundTrip (328, 334, 340); Analyze and Draw menus, Analyzing window, Analysis Messages, Lock Model (332); Load Combinations, Auto Construction Sequence, Walking and Floor Vibrations, Named Sets, with EtabsDefineRoundTrip (333); Detailing drawing format and sheet setup (343); Options, Select and View menus (344); Steel Connection Design, Live Load Reduction, displacement and period targets, with EtabsDesignRoundTrip (346); File menu item for item with working exports (347). Detailing menu with Bar Selection and Curtailment Rule forms (345); Edit menu forms (348); Design menu, View/Revise Preferences and Tools menu (349); Edit > Add to Model from Template forms (354). Instability check names objects by label and story (350). Real-model carry and table-put fixes (351); field test failure pictures and comparison fixes (352). Field test: pack timing and lost-table count fixed (330); scratch copy held as "(Untitled)" reopened (331); reference data items time-limited (336); the test ends its own blank-model ETABS (342).
Held open, not in 0.4.75: PR 341 (3-D grid lattice, New Model extents), 339 (colour forms, panel drag), 329 (Modeler view windows float and dock).

### 0.4.74 (23:20, 2026-11-27)
ETABS: Materials and all 37 Frame Section shapes (277); Define forms: rebar sizes, groups, section cuts, mass source, P-Delta, generalized displacements, shell load sets (312); Define > Functions (315); Load Patterns with 30 seismic and 27 wind codes, Load Cases (316); Assign and Display menus with every Assign form (317); Nonlinear Hinges with EtabsHingeRoundTrip (319); Display result forms (320); Springs, Soil Profiles, Footings, Panel Zone, BRB (321). SAP2000: Assign tail, Area/Cable/Tendon/Solid/Link forms, Auto Hinges, every Assign > Loads form (299-301, 304, 306, 308, 310, 311, 314). Instability checker solves only active DOF (309). SAFE built through tables when it holds "(Untitled)" (313). Double-clicking a model file opens it in the open Engine (303). Engine runs write .cpme/.cpms/.cpmf (302). ~LLRF lines left out (307).

### 0.4.73 (21:35)
Per-program model files .cpme/.cpms/.cpmf and the Engine asks which program at start (291); ETABS carry step: what the .e2k can't hold goes back in through ETABS's tables (289); SAP2000 Assign Joint and Frame forms (292, 297); real-model round trip in one read session (293); SAFE form tables (294); SAP2000 merge keeps joint names (295); `--fieldtest-stop` and run file named after the model (298); progress.txt in the real-model step (290).

### 0.4.72 (20:55)
Scratch ETABS .e2k open fix, the 5 FAILs of the 0.4.70 full test (287); SAP2000 Define, links, hinges (272), functions (286), Assign tables (280); ETABS to SAFE writes SAFE's own defaults (285).

### 0.4.71 (20:37)
SAFE round-trip reference data gathering (284); SAP2000 .s2k lossless (271); SAFE .f2k lossless (273); large-model pack helpers (274); ETABS .e2k lossless (275); real-model difference files (276); instability checker on real models (278); .f2k carries every definition (279); SAP2000 Load Patterns (281); `--version` (282).

### 0.4.70 (19:46)
.e2k ETABS accepts (263); Display Options and New Model (264); large tables read in pieces (265); run results complete, 6-minute large-model limit (266); real models round trip (267); SAFE .f2k import through tables (268).

### 0.4.69 (18:10)
Pack zipped after the hidden copy closes (257); hourly update check with no window open (258); cleanup: PdfPig removed, package 34.7 to 28.0 MB (259); SAFE .f2k through tables, out of memory never loses the report (262).

### 0.4.68 (17:06)
Everything through PR 256: Engine forms (240, 243), file pickers and units (249, 251), SAFE fixes (252), test-build switch (253), pushover curve (254), large-model frame stresses per load case (255).
