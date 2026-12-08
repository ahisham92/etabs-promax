# Engine file reader on real models: where each version stops (0.4.114)

`cpm file-check` on the smallest real model of each program version found on the PC (release 0.4.114, tag
v0.4.114). Each section is read by the record layouts CSI ProMax ships and written back; "read and written back
the same" means the Engine knows that section whole. The Engine opens a file for change only when every section
passes (`ProgramModel.Open`), so none of these models can be changed by the Engine.

Client file names are left out. Byte offsets are the model data's, as `cpm file-check` prints them.

## ETABS

### ETABS 2016 (16.2.1), 10 models
No record layouts come with CSI ProMax for ETABS 2016 files yet.

### ETABS 18.1.1, 7 models (header 18.05)
- section 1 (2,803,188 bytes): not read: ProjectInformation format 3 is not known yet (at byte 20,679).
- 0 of 1 sections.

### ETABS 19.1.0, 37 models (header 19.04)
- section 1: not read: a list at byte 25,787 says it holds 1852785421 items; its layout is not right.
- sections 2-7: read and written back the same.
- section 8: not read: a record at byte 1,199,577 starts with 7, not 0 or 1.
- section 9: not read: a list at byte 1,231,974 starts with 111, not 0 or 1.
- section 10: not read: read to byte 508 of its 576,697; its layout is not complete.
- section 11: read and written back the same.
- 7 of 11 sections (smallest model). Range over the 37 models: 4 to 7.

### ETABS 20.0.0, 4 models (header 19.14)
- section 1: not read: ProjectInformation format 5 is not known yet (at byte 20,671).
- section 2: same.
- section 3: not read: a value at byte 6,287,760 runs past the end of its section.
- section 4: not read: `G_` format 1835102790 is not known yet (at byte 6,327,846).
- section 5: same.
- section 6: not read: a record at byte 6,393,673 starts with 98, not 0 or 1.
- section 7: same.
- section 8: not read: a list at byte 6,441,668 says it holds 1 x 1702122254 items.
- section 9: not read: a record at byte 6,500,920 starts with 100, not 0 or 1.
- section 10: not read: read to byte 107,622 of its 374,733.
- section 11: same.
- 4 of 11 sections. Range: 3 to 5.
- Note: the ETABS 20.0 scratch model the field test saved in ETABS 20 on the same PC IS read and written back the
  same. Real ETABS 20 models carry records the scratch model does not have.

### ETABS 20.3.0, 13 models (header 20.01)
- section 1: not read: a list at byte 31,864 starts with 101, not 0 or 1.
- sections 2-7: same.
- section 8: not read: SteelOverwrite format 8 is not known yet (at byte 240,245).
- section 9: not read: a record at byte 272,916 starts with 100, not 0 or 1.
- section 10: not read: read to byte 657 of its 57,770.
- section 11: same.
- 7 of 11 sections. Range: 4 to 7.

### ETABS 21.1.0, 12 models (header 21.03)
- section 1: not read: a list at byte 25,955 says it holds 1380731919 items.
- section 2: not read: FrameSection format 15 is not known yet (at byte 276,679).
- section 3: not read: a value at byte 660,000 runs past the end of its section.
- section 4: not read: `G_62d90d52_de5c_423a_a7b1_ed30a2599826` format 1 is not known yet (at byte 1,157,486).
- section 5: same.
- section 6: not read: Function format 12 is not known yet (at byte 2,118,483).
- section 7: same.
- section 8: not read: a record at byte 2,124,735 starts with 21, not 0 or 1.
- section 9: not read: a record at byte 2,187,539 starts with 100, not 0 or 1.
- section 10: not read: read to byte 606 of its 58,920.
- section 11: same.
- 3 of 11 sections. Range: 3 to 4.

### ETABS 21.2.0, 29 models (header 21.20)
- section 1: same.
- section 2: not read: FrameSection format 15 is not known yet (at byte 218,669).
- section 3: not read: a value at byte 460,727 runs past the end of its section.
- section 4: not read: HingeProperty format 9 is not known yet (at byte 512,758).
- section 5: same.
- section 6: not read: a record at byte 687,427 starts with 76, not 0 or 1.
- section 7: same.
- section 8: not read: a record at byte 747,080 starts with 21, not 0 or 1.
- section 9: not read: a record at byte 776,630 starts with 100, not 0 or 1.
- section 10: not read: read to byte 845 of its 283,091.
- section 11: same.
- 4 of 11 sections. Range: 3 to 6.

### ETABS 22.4.0, 2 models (header 22.40)
- section 1: not read: a list at byte 26,266 says it holds 1852785421 items.
- section 2: not read: FrameSection format 18 is not known yet (at byte 484,157).
- section 3: same.
- section 4: not read: `G_62d90d52_de5c_423a_a7b1_ed30a2599826` format 1 is not known yet (at byte 7,236,346).
- section 5: same.
- section 6: not read: a record at byte 16,292,153 starts with 76, not 0 or 1.
- section 7: same.
- section 8: not read: a record at byte 16,403,359 starts with 21, not 0 or 1.
- section 9: same.
- section 10: not read: read to byte 849 of its 542,336.
- section 11: same.
- 5 of 11 sections (both models).

## SAP2000

### SAP2000 10 to 15 (10.1.1 to 15.2.0), 60 models
Every one: "The file's section table is not one this reader knows (0 sections)" or a section count in the
billions. The reader has no layout for SAP2000 files before the versions it was built from.

### SAP2000 25.0.0, 1 model
- section 1 (34,956,865 bytes): not read: a record with an empty class name, format 0, is not known yet
  (at byte 5,019,421).
- 0 of 1 sections. 229 SAP2000 record layouts known.

## SAFE

### SAFE 2016 (16.02), 34 models
- section 1: not read: a record at byte 51 starts with 5, not 0 or 1 (the very first record).
- 0 of 1 sections.

### SAFE 20.1.0, 1 model (saved by this PC's SAFE 20.1, header 19.16)
- 4 of 11 sections. Even a real model saved by the SAFE version the Engine supports is not read whole.

### SAFE 20.3.0, 156 models (header 20.01)
- sections 1-3: same.
- section 4: not read: a record at byte 462,474 starts with 19, not 0 or 1.
- sections 5-7: same.
- section 8: not read: a value at byte 1,632,102 runs past the end of its section.
- section 9: same.
- section 10: not read: read to byte 1,272 of its 236,646.
- section 11: same.
- 8 of 11 sections. Range: 7 to 9. The closest of all versions.

### SAFE 21.0.0, 1 model
- section 3: not read: a value at byte 964,395 runs past the end of its section.
- section 4: not read: `G_2463542F_1FE4_4951_8C01_C19FC9D5E2B5` format 1 is not known yet.
- section 6: not read: Function format 12 is not known yet.
- section 8: not read: a record starts with 21, not 0 or 1.
- section 10: not read: read to byte 1,272 of its 238,772.
- 6 of 11 sections.

### SAFE 21.1.0, 38 models (header 21.03)
- section 2: not read: FrameSection format 15 is not known yet.
- section 3: not read: a value runs past the end of its section.
- section 4: not read: a list at byte 413,048 starts with 3, not 0 or 1.
- section 6: not read: Function format 12 is not known yet.
- section 8: not read: a record starts with 21, not 0 or 1.
- section 10: not read: read to byte 605 of its 234,704.
- 5 of 11 sections. Range: 5 to 6.

### SAFE 21.2.0, 31 models (header 21.20)
- section 2: not read: FrameSection format 15 is not known yet.
- section 3: not read: a value runs past the end of its section.
- section 4: not read: HingeProperty format 9 is not known yet.
- section 6: not read: read to byte 34,040 of its 34,766.
- section 8: not read: a record starts with 21, not 0 or 1.
- section 10: not read: read to byte 716 of its 245,549.
- 5 of 11 sections. Range: 3 to 6.

### SAFE 22.1.0, 2 models
- section 2: not read: StressStrainCurve format 6 is not known yet.
- section 3: not read: a value runs past the end of its section.
- section 4: not read: PunchResult format 2 is not known yet.
- section 8: not read: a record starts with 21, not 0 or 1.
- section 10: not read: a text length at byte 20,979,196 is not one the programs write.
- 6 of 11 sections.

### SAFE 22.4.0, 6 models (header 22.40)
- section 2: not read: FrameSection format 18 is not known yet.
- section 8: not read: a record starts with 21, not 0 or 1.
- section 10: not read: a value runs past the end of its section.
- 8 of 11 sections. Range: 7 to 8.

## The same gaps across versions

| Gap | Where it stops |
| --- | --- |
| Section 10 | Never read whole in any ETABS or SAFE version (stops after 500 to 1,300 bytes) |
| Section 8, "a record starts with 21" | Every ETABS and SAFE file from 21.0 on |
| Section 9, "a record starts with 100" | ETABS 20.0, 20.3, 21.1, 21.2 |
| Section 1 list count | ETABS 19.1, 20.3, 21.1, 22.4 (a list whose count is read from the wrong place) |
| FrameSection format 15 / 18 | ETABS and SAFE 21.x (15), 22.4 (18) |
| Function format 12 | ETABS 21.1, SAFE 21.0 and 21.1 |
| HingeProperty format 9 | ETABS and SAFE 21.2 |
| ProjectInformation format 3 / 5 | ETABS 18.1 (3), ETABS 20.0 (5) |
| SteelOverwrite format 8 | ETABS 20.3 |
| `G_62d90d52_...` format 1 | ETABS 21.1, 22.4 |
| `G_2463542F_...` format 1 | SAFE 21.0 |
| StressStrainCurve format 6, PunchResult format 2 | SAFE 22.1 |
| No layouts at all | ETABS 2016, SAFE 2016, SAP2000 before 24 |
| SAP2000 25.0 | A record with an empty class name at byte 5,019,421 |
