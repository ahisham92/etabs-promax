# SAP2000 26.3 material saves, batch 2 (SAP2000 writer thread, 2026-12-04)

Start each save from the same 00-base.sdb used for sap-materials, opened fresh. Save each one as nNNN.sdb, plus the
.$2k SAP2000 writes, into this folder. Log every API return code to log.txt. Where a Get call is listed, also log the
values it returns.

## A. A material given the engineer's own values (one call after SetMaterial)
- n001: SetMaterial(U_S, Steel); SetMPIsotropic(U_S, 200000000, 0.3, 0.000012)
- n002: SetMaterial(U_S, Steel); SetWeightAndMass(U_S, 1, 78.5)
- n003: SetMaterial(U_S, Steel); SetWeightAndMass(U_S, 2, 8)
- n004: SetMaterial(U_S, Steel); GetOSteel_1 (log it); SetOSteel_1 with Fy 355000, Fu 510000, EFy 390500, EFu 561000 and everything else as Get returned
- n005: SetMaterial(U_C, Concrete); GetOConcrete_1 (log it); SetOConcrete_1 with Fc 30000 and everything else as Get returned
- n006: SetMaterial(U_C, Concrete); SetMPIsotropic(U_C, 33000000, 0.2, 0.00001)
- n007: SetMaterial(U_R, Rebar); SetMPUniaxial(U_R, 200000000, 0.0000117)
- n008: SetMaterial(U_R, Rebar); GetORebar_1 (log it); SetORebar_1 with Fy 500000, Fu 550000, EFy 550000, EFu 605000 and the rest as Get returned
- n009: SetMaterial(U_T, Tendon); GetOTendon_1 (log it); SetOTendon_1 with Fy 1674000, Fu 1860000 and the rest as Get returned

## B. The same calls on the model's own library material
- n010: SetMPIsotropic(4000Psi, 30000000, 0.2, 0.0000099)
- n011: GetOConcrete_1(4000Psi) (log it); SetOConcrete_1(4000Psi) with Fc 30000 and the rest as Get returned
- n012: GetOSteel_1(A992Fy50) (log it); SetOSteel_1(A992Fy50) with Fy 380000 and the rest as Get returned
- n013: SetWeightAndMass(4000Psi, 1, 25)

## C. Aluminum and cold formed from the library, to copy SAP2000's stress-strain curve
Use PropMaterial.AddMaterial, one save each, with the exact region, standard and grade strings from library-xml.
- n020 to n023: four more United States aluminum grades (any four not already in sap-materials).
- n024 to n027: four more cold formed grades (two United States, two Europe).

## D. Library files in m and kN
Use one steel, one concrete and one rebar from each of New Zealand, Russia and Vietnam, where the library has them.
Number them n030 upward. Log the names SAP2000 gives back.

If time is short, do A first, then D, then B, then C.
