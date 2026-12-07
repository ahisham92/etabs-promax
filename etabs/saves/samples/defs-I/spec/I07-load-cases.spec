T	Functions - Response Spectrum - User Defined	Name	CPM-RSF
R	DampRatio=0.05	Period=0	Value=0.5
R	Period=0.5	Value=1
R	Period=1	Value=0.6
R	Period=4	Value=0.15
T	Load Case Definitions - Linear Static	Name	CPM-LS
R	StiffType=Preset P-Delta	LoadType=Load Pattern	LoadName=Dead	LoadSF=1.4
T	Load Case Definitions - Response Spectrum	Name	CPM-RSE
R	LoadName=U1	Function=CPM-RSF	TransAccSF=9.80665	Angle=0	ModalCase=Modal	ModalCombo=CQC	DirCombo=SRSS	EccenRatio=0.05
T	Load Case Definitions - Damping - Modal	Name	CPM-RSE
R	DampType=Constant Damping	ConstDamp=0.04
T	Load Case Definitions - Nonlinear Static	Name	CPM-NLS
R	LoadType=Load Pattern	LoadName=Dead	LoadSF=1
T	Load Case Definitions - Buckling	Name	CPM-BUCK
R	LoadType=Load Pattern	LoadName=Dead	LoadSF=1	NumModes=6
T	Load Case Definitions - Hyperstatic	Name	CPM-HYP
R	BaseCase=Dead
