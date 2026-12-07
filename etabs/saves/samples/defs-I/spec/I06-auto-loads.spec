P	CPM-EQ22	5
P	CPM-EQUC	5
P	CPM-W16	6
P	CPM-NOTX	12
T	Load Pattern Definitions - Auto Seismic - ASCE 7-22	Name	CPM-EQ22
R	XDir=Yes	XDirPlusE=No	XDirMinusE=No	YDir=No	YDirPlusE=No	YDirMinusE=No	EccRatio=0.05	TopStory=Story2	BotStory=Base	PeriodType=Program Calculated	CtAndX=0.028; 0.8	MethodType=Method 2	Smax=1	Tmax=1	Sds=1.93	Sd1=1.45	TL=8	SiteClass=Default	S1=0.869	R=8	I=1	Omega=3	Cd=5.5
T	Load Pattern Definitions - Auto Seismic - User Coefficient	Name	CPM-EQUC
R	XDir=No	XDirPlusE=No	XDirMinusE=No	YDir=Yes	YDirPlusE=No	YDirMinusE=No	EccRatio=0.05	TopStory=Story2	BotStory=Base	C=0.06	K=1.2
T	Load Pattern Definitions - Auto Wind - ASCE 7-16	Name	CPM-W16
R	Exposure=Diaphragms	TopStory=Story2	BotStory=Base	Parapet=No	UserCp=No	ASCECase=Create All Sets	e1=0.15	e2=0.15	WindSpeed=85	ExpType=B	GrdElevFact=1	kzt=1	GustFact=0.85	Kd=0.85
T	Load Pattern Definitions - Auto Notional Loads	Name	CPM-NOTX
R	BasePattern=Dead	LoadRatio=0.002	LoadDir=Global X
