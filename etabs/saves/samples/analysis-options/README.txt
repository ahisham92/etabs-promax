Analysis-options captures, ETABS 23.2.0, 2026-12-04 ~15:49-15:52 PC time (Cairo), Ahmed's PC, through the API (CSI ProMax run_etabs_code). No analysis run.
ao-N.EDB = ETABS's save; ao-N.$et = the .e2k text ETABS writes on every save; ao-N.e2k = same text copied under the .e2k name. Units in the .e2k: mm.

ao-0: copy of samples/edits/00-base.EDB opened and saved, no change.
ao-1 (from ao-0):
  - slab "2" (F2) added, SLAB200, z=6 over (6,0)-(12,6), so there are two floors
  - Analyze.SetActiveDOF UX UY UZ RZ (RX, RY off)              -> ACTIVEDOF "UX UY UZ RZ"
  - hinges: "Analysis Model for Nonlinear Hinges" ModelOpt=SeparateLink (the default, = MODELHINGESINLINKS "Yes"; unchanged from ao-0)
  - P-Delta table: Dead 1.3, Live 0.7, RelConTol 0.00037, AutoMethod "Iterative Based on Loads" -> PDELTA METHOD "ITERATIVE" TOL 0.00037 + LOAD lines
  - Floors mesh: MeshOpt Rectangular, Localized Yes, MergeJoints Yes, MaxMeshSize 0.37; walls MaxMeshSize 0.43
  - Floor Auto Mesh Options: floor 1: MeshOption "Auto Cookie Cut", AtBeams Yes, AtWalls Yes, AtGrids No, Submesh Yes, SubmeshSize 0.37, Restraints Yes
                             floor 2: Default, Restraints No
ao-2 (from a fresh copy of ao-0, single floor):
  - all 6 DOF
  - hinges ModelOpt=WithinElements (-> MODELHINGESINLINKS "No"), added so the field has a second value
  - P-Delta AutoMethod "Non-iterative Based on Mass" -> PDELTA METHOD "NONITERATIVE"
  - Floors mesh: General, Localized No, MergeJoints No, 0.61; walls 0.29
  - groups ST1 (story-1 columns and beams, z<=3) and ST2 (story-2 columns, beams, slab 1), both "for staged construction"
  - load case SC, Nonlinear Static Staged Construction: Stage 1 5 days add group ST1; Stage 2 10 days add group ST2 + load objects group All, pattern Dead x1;
    output at the end of each stage (SetResultsSaved 1 -> RESULTSSAVEDSTAGED "EachStageEnd"); event stepping on (already the default) -> SOLUTIONSCHEME "Iterative Events".
Exact table value names ETABS accepted: hinges SeparateLink / WithinElements ("WithinElement" was stored as WithinElements);
P-Delta "Iterative Based on Loads", "Non-iterative Based on Mass", "None"; floor mesh "General"/"Rectangular"; floor object mesh "Default"/"Auto Cookie Cut".
