Request 13, ETABS 23.2, kN_m_C, base R00-resave-unchanged.EDB
OpenFile fresh copy of R00 = 0; SetPresentUnits(6) = 0
K01 RespCombo.Add(CPM-ULS,0) = 0; SetCaseList Dead 1.2 = 0; Live 1.6 = 0
  Load Combination Definitions (get 0): Name,Type,IsAuto,LoadName,SF,GUID,Notes
  CPM-ULS,Linear Add,No,Dead,1.2,566ab03d-31c2-4e4a-b74d-f6f74c49e168,
  CPM-ULS,,,Live,1.6,,
K01 File.Save = 0
K02 (on K01) RespCombo.Add(CPM-SLS,0) = 0; SetCaseList Dead 1 = 0; Live 1 = 0
  Load Combination Definitions (get 0): Name,Type,IsAuto,LoadName,SF,GUID,Notes
  CPM-SLS,Linear Add,No,Dead,1,97ede28c-8c8d-4056-8c91-05ea11363c22,
  CPM-SLS,,,Live,1,,
K02 File.Save = 0
K03 (on K02) RespCombo.Add(CPM-ENV,1) = 0; SetCaseList CPM-ULS 1 (LoadCombo) = 0; CPM-SLS 1 (LoadCombo) = 0
  Load Combination Definitions (get 0): Name,Type,IsAuto,LoadName,SF,GUID,Notes
  CPM-ENV,Envelope,No,CPM-ULS,1,fdfca947-d211-4a77-9efd-9c9d0415f58a,
  CPM-ENV,,,CPM-SLS,1,,
K03 File.Save = 0
K04: OpenFile copy of K02 = 0; SetPresentUnits(6) = 0
K04 RespCombo.Add(CPM-LAC,0) = 0; SetCaseList CPM-ULS 0.5 (LoadCombo) = 0; Live 1 (LoadCase) = 0
  Load Combination Definitions (get 0): Name,Type,IsAuto,LoadName,SF,GUID,Notes
  CPM-LAC,Linear Add,No,CPM-ULS,0.5,afa16c33-c488-49b6-a9c1-6426cc58b357,
  CPM-LAC,,,Live,1,,
K04 File.Save = 0
K05: OpenFile fresh copy of R00 = 0; SetPresentUnits(6) = 0
K05 RespCombo.Add(CPM-CMBN,0) = 0; SetCaseList Dead 1.2 = 0
K05 table edit: Get 0 (3220 rows, header Name,Type,IsAuto,LoadName,Mode,SF,GUID,Notes), rows set 1
K05 Set 0 Apply 0 fatal 0 errors 0 warnings 0 info 0
  log: ********** DATABASE IMPORT DEFINITION DATA ********** /  / ETABS Version 23.2.0 Interactive Database Import / Import Type and Options:  Interactive Database Editing /      Elements Deleted from DB:  Delete object from model /      Other Items Deleted from DB:  Delete item from model /      Elements with Same Name in Model and DB:  Replace object in model /      Other Items with Same Name in Model and DB:  Replace item in model /      Elements (Except Links) in the Same Location:  Allow duplicates in the same location /      Link Elements in the Same Location:  Allow duplicates in the same location /      Items With Same Name in a DB Table:  Overwrite previous item /      Import Control for Errors:  Abort import after 20 errors /      Import Control for Warnings:  Abort import after 200 warnings /  / Import started at  /  / Import completed at 7:00:59 PM / Number of errors:  0 / Number of warnings:  0 / Number of informational messages:  0 /  /  / ********** DATABASE IMPORT SUMMARY LOG ********** /  / Load Combination Definitions Table:  3220 of 3220 records successfully read /  /  /  /  / ********** DATABASE IMPORT DETAILED LOG ********** /  / Load Combination Definitions Table:  3220 of 3220 records successfully read / 
  Load Combination Definitions (get 0): Name,Type,IsAuto,LoadName,SF,GUID,Notes
  CPM-CMBN,Linear Add,No,Dead,1.2,df45b6c9-1720-4678-800e-269538f6eeda,CPM combination notes
K05 combos after apply: 498
K05 File.Save = 0
K06: OpenFile fresh copy of R00 = 0; SetPresentUnits(6) = 0
K06 combos before: 497
K06 RespCombo.Add(DConS99,0) = 0; SetCaseList Dead 1.4 = 0
  before: IsAuto=No
K06 table edit: Get 0 (3220 rows), rows set 1
K06 Set 0 Apply 0 fatal 0 errors 0 warnings 0 info 0
  log: SUMMARY LOG ********** /  / Load Combination Definitions Table:  3220 of 3220 records successfully read /  /  /  /  / ********** DATABASE IMPORT DETAILED LOG ********** /  / Load Combination Definitions Table:  3220 of 3220 records successfully read / 
  Load Combination Definitions (get 0): Name,Type,IsAuto,LoadName,SF,GUID,Notes
  DConS99,Linear Add,Yes,Dead,1.4,f7fe1a01-fdec-45ad-8421-44a3b5397b79,
K06 combos after apply: 498
K06 File.Save = 0
