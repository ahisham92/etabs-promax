M	Steel Frame Design Preferences - AISC 360-16	
R	DCLimit=0.95
M	Shear Wall Pier Design Overwrites - ACI 318-19|Shear Wall Pier Design Overwrites - ACI 318-14	Story=Story2;Pier=P1
R	DoDesign=No
T	Design Optimization - Lateral Displacement Targets	StaticCase	Dead
R	UniqueName={topjoint}	MaxDispl=0.05	Active=Yes
T	Design Optimization - Time Period Targets	ModalCase	Modal
R	ModeNum=1	TargetPeriod=0.75	Active=Yes
