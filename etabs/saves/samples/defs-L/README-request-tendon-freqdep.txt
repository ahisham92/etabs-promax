Capture request (tendon-freqdep), 2026-12-05, for the .EDB writer (EdbSave). ETABS 23.2, units kN_m_C.
Start each item from a fresh copy of samples/edits/00-base.EDB. After each: File.Save, ExportFile .e2k,
and a README with the steps, return codes and the read-back (API Get... values at full precision, and any
database table rows ETABS lists for the item). One option changed per item.

Why: ETABS 23.2 has no database table for frequency-dependent link properties (defs-I README), so no save
exists to learn the record from. Tendon sections are already written (TENDONSECTION, I08 CPM-TEN, edits3 156
TEN1), but only "model as loads"; the other modeling option was never saved.

L01-fdlink-basic: Define > Section Properties > Frequency Dependent Link/Support Properties > Add New,
  name CPM-FD1, U1 only, two frequency points (0 Hz: K 1000, C 10; 10 Hz: K 2000, C 20). Read back with
  PropLink.GetFrequencyDependent (or the form's values).
L02-fdlink-dofs: as L01 but U1, U2, R3 each with its own two points, colour Cyan.
L03-fdlink-coupled: as L01 with a translation-rotation coupled term (TransRotK 5, TransRotC 0.5) if the form allows.
L04-tendon-elements: Define > Section Properties > Tendon Sections > Add New, CPM-TEN2, A416Gr270,
  strand area 0.0001, "Model as Elements" (the other option from TEN1). Read back PropTendon.GetProp.
L05-tendon-color: as L04 but "Model as Loads" and colour Cyan, Notes "cpm".
