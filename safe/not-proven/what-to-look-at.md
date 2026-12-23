# safe20-not-proven.FDB: one file to open in SAFE 20.1

It is Ehab's safe20-RC-PN-asis.FDB with 33 changes CSI ProMax wrote that no SAFE save has shown yet. Units lb, in. The new beams and
floors stand to the right of the slab, X 967 to 1332 in.

1. Open it. If SAFE gives a message, note its words. If it does not open, `safe20-not-proven-step-by-step.zip` has the file after
   each change: 01.FDB has only the first, 33.FDB all. The first number that does not open is the answer; send that number.
2. Save it at once under the name `safe20-not-proven-saved.FDB`, with nothing changed, and push it. That one file is the most useful part.
3. Then look at the rows below. Only say which ones differ.

| No. | Where | What SAFE should show |
|---|---|---|
| 1 | Brace from (967, -24, 0) to (1058, -24, 144) | Drawn, section ConcBm |
| 2 | Beam B1, (967, 22) to (1104, 22) | Additional Mass 0.02 |
| 3 | Beam B2, (967, 113) to (1104, 113) | M3 released at end J, partial fixity 1000 |
| 4 | Beam B3, (967, 204) to (1104, 204) | Insertion point: Z offset -2 at both ends, global |
| 5 | Beam B4, (967, 295) to (1104, 295) | End length offsets 4 and 4, rigid zone 0.5 |
| 6 | Beam B5, (967, 386) to (1104, 386) | Line spring NP-LineSpring |
| 7 | Beam B6 from (967, 478) | Its other end is on B5's right end (1104, 386) |
| 8 | Floor with corners (1195, -24), (1286, -24), (1241, 67) | A triangle |
| 9 | Floor from (1195, 113) | Its far corner is at (1332, 250) |
| 10 | Floor (1195, 295) to (1286, 386) | Local 3 axis points down. Say if SAFE 20.1 has no Reverse command for floors |
| 11 | (1195, 432) to (1286, 523) | An opening |
| 12 | Floor of row 10 | Two uniform loads in Dead: 1 and 0.5 lb/in2 |
| 13 | Floor of row 10 | Temperature load in Dead: gradient 0.5 |
| 14 | Line from (100, 100) to (200, 100) | Slab line release, moment on the left |
| 15 | Column at (0, 288), punching overwrite | Interior, Stud Rails, Orthogonal, Fy 60000, diameter 0.5, spacing 3 |
| 16 | Column at (0, 576) | Interior, Rebar Ties, Radial, the same values |
| 17 | Column at (0, 864) | Location Edge 3 |
| 18 | Column at (864, 864) | Location Corner 3 |
| 19 | Slab design preferences | Phi Tension 0.85, Phi Compression 0.6 |
| 20 | Design strip NP-Beside, Y 300 | Layer A, 60 in each side; the columns at Y 288 are within its width |
| 21 | Design strip NP-Middle, Y 420 | Middle Strip |
| 22 | Design strip NP-RebarStrip, Y 720 | Rebar material NP-Rebar |
| 23 | Frame section NP-Column | Longitudinal and corner bars NP-Bar |
| 24 | Column at (0, 0) | End length offsets 4 and 4, rigid zone 0.5 |
| 25 | Column at (0, 0) | Line spring NP-LineSpring |
| 26 | Beam B5 | Output stations: at least 7 |
| 27 | Slab design preferences | Clear Cover Bottom 1.25 |
| 28 | Frame section NP-Trapezoid (depth 30, top 20, bottom 14) | Torsion constant 31655.0. SAFE is expected to give about 1 to 4% more: please write its value |
| 29 | Tendon NP-T1, Y 144 | Section NP-Tendon, 4 strands, 5 in below the slab top at the ends and 1.5 at the low point, layer Other or None |
| 30 | Load case NP-Hyper | Hyperstatic of NP-Final, scale 1.1. Say if the form has no scale |
| 31 | Section cut NP-Cut | User location, turned 10 degrees about Z |
| 32 | Stories | NP-Story, 120 in, above Story1 |
| 33 | Column at (0, 0) on NP-Story | One column above the other |

Not in this file: sloping walls deleted and display colours (nothing to see), and a SAFE 22.7 file (another version).
