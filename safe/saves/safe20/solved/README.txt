Three small new models, made and analysed in SAFE 20.1.0 on 2026-12-24 for #784. No client data.

thick   slab S1 200 mm Shell-Thick, corners (0,0) (8,0) (8.5,6.5) (0,6) at z = 3 m; two 300x500 beams
        (0,3)-(4,3) and (4,3)-(8,3); 400x400 columns at (4,3) and (8,3); 200 mm wall at x = 0, y 0 to 6; fixed bases.
thin    the same with Shell-Thin.
soil    the slab and two beams on an area spring (2000, 2000, 20000 kN/m per m2), no columns and no wall.

Concrete E 2.6e7 kN/m2, nu 0.2, 1e-5 per C, 25 kN/m3. Live: 3 kN/m2 on the slab, 25 kN down at (2,1.5),
10 kN/m on beam 2. Temp: 20 C on the slab and both beams. Modal: 12 modes.
Slab mesh as SAFE made it: 64 elements, about 0.9 m on average (the mesh size reads 1.25 m, SAFE's default).
Results and tables are in kN, m, C. The LOG is in N, mm, as SAFE writes it.

Checked by hand: slab area 51.5 m2. Live 51.5 x 3 + 25 + 40 = 219.5 kN, and the reactions add up to 219.5.
Dead in soil 257.5 + 30 = 287.5 kN, the same as the reactions. Dead in thick and thin is 399.25 kN against
401.5 kN by full lengths; 2.25 kN is what 0.6 m of beam weighs, which would be the beam length inside the columns.

Changed after the save: the PC name and the folder in the .FDB, .LOG and .Y_ are blanked, same length. In the .FDB
that is inside its compressed part, which was packed again. The cleaned thick.FDB and soil.FDB were opened and run
again in SAFE 20.1: same Dead and Live reaction totals and largest settlement. Nothing else is changed.
