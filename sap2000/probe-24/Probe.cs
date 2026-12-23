// SAP2000 24.0.0: Ahmed's API probe of 2026-12-22 (#802, comment 7969000060). Plain API calls on copies of three
// CSI examples, SAP2000 hidden. No CSI ProMax code. (Ehab 2026-12-23)
using System; using System.IO; using System.Text; using System.Linq; using System.Collections.Generic; using System.Diagnostics; using SAP2000v1;
public static class Probe {
  static TextWriter o; static cSapModel m;
  static void W(string s) { o.WriteLine(s); o.Flush(); }
  static string Cut(string s, int n) { if (s == null) return "(null)"; s = s.Replace("\r", "").Trim(); return s.Length > n ? s.Substring(0, n) + " ... (" + s.Length + " chars)" : s; }
  static cOAPI Start(string dir) { cHelper h = new Helper(); var a = h.CreateObject(Path.Combine(dir, "SAP2000.exe")); var sw = Stopwatch.StartNew(); int r = a.ApplicationStart(eUnits.kN_m_C, false, ""); W("ApplicationStart ret " + r + " after " + (int)sw.Elapsed.TotalSeconds + " s"); m = a.SapModel; return a; }
  // L: GetAllTables and GetAvailableTables, and the two names Ahmed asked about. Returns a short signature.
  static string L(string label) {
    int n = 0; string[] k = null, nm = null; int[] imp = null; bool[] emp = null;
    int r = m.DatabaseTables.GetAllTables(ref n, ref k, ref nm, ref imp, ref emp);
    int ne = emp == null ? -1 : emp.Count(x => x);
    var sb = new StringBuilder("  L " + label + ": GetAllTables ret " + r + ", " + n + " tables, " + ne + " with IsEmpty=true");
    string sig = n + "|";
    foreach (var t in new[] { "Load Case Definitions", "Base Reactions" }) { int i = k == null ? -1 : Array.IndexOf(k, t); sb.Append("; '" + t + "' " + (i < 0 ? "NOT in the list" : "in the list, IsEmpty=" + emp[i])); sig += (i < 0 ? "x" : "y") + "|"; }
    W(sb.ToString());
    int n2 = 0; string[] k2 = null, nm2 = null; int[] imp2 = null;
    int r2 = m.DatabaseTables.GetAvailableTables(ref n2, ref k2, ref nm2, ref imp2);
    sb = new StringBuilder("      GetAvailableTables ret " + r2 + ", " + n2 + " tables");
    foreach (var t in new[] { "Load Case Definitions", "Base Reactions" }) { int i = k2 == null ? -1 : Array.IndexOf(k2, t); sb.Append("; '" + t + "' " + (i < 0 ? "NOT in the list" : "in the list")); sig += (i < 0 ? "x" : "y") + "|"; }
    W(sb.ToString());
    if (n > 0 && n <= 12) W("      all tables: " + string.Join(" | ", k));
    return sig + n2;
  }
  static int ver; static string[] ef; static int en; static string[] ed;
  static int GetEdit(string key) { ver = 0; ef = null; en = 0; ed = null; int r = m.DatabaseTables.GetTableForEditingArray(key, "", ref ver, ref ef, ref en, ref ed); W("  GetTableForEditingArray('" + key + "') ret " + r + ", version " + ver + ", " + (ef == null ? 0 : ef.Length) + " fields, " + en + " rows"); return r; }
  static void Rows(string[] f, int n, string[] d, int max) { if (f == null || d == null) return; W("      fields: " + string.Join(", ", f)); for (int i = 0; i < n && i < max; i++) W("      row " + (i + 1) + ": " + string.Join(", ", f.Select((x, j) => x + "=" + d[i * f.Length + j]))); }
  static int SetEdit(string key) { int r = m.DatabaseTables.SetTableForEditingArray(key, ref ver, ref ef, en, ref ed); W("  SetTableForEditingArray('" + key + "') ret " + r + " (" + en + " rows)"); return r; }
  static int Apply() { int fa = 0, er = 0, wa = 0, inf = 0; string log = ""; int r = m.DatabaseTables.ApplyEditedTables(true, ref fa, ref er, ref wa, ref inf, ref log); W("  ApplyEditedTables(true) ret " + r + ": fatal " + fa + ", errors " + er + ", warnings " + wa + ", info " + inf); W("      import log: " + Cut(log, 1800).Replace("\n", "\n        ")); return r; }
  static void Display(string key, int max) { string[] fk = null, f = null, d = null; int v = 0, n = 0; int r = m.DatabaseTables.GetTableForDisplayArray(key, ref fk, "All", ref v, ref f, ref n, ref d); W("  GetTableForDisplayArray('" + key + "', all fields, 'All') ret " + r + ", " + n + " rows"); Rows(f, n, d, max); }
  static string[] Cases() { int n = 0; string[] a = null; m.LoadCases.GetNameList(ref n, ref a); return a ?? new string[0]; }
  static void Run(string label) {
    int r = m.Analyze.RunAnalysis(); W("  RunAnalysis ret " + r + "; GetModelIsLocked " + m.GetModelIsLocked());
    int n = 0; string[] cn = null; int[] st = null; int r2 = m.Analyze.GetCaseStatus(ref n, ref cn, ref st);
    W("  GetCaseStatus ret " + r2 + ": " + (cn == null ? "" : string.Join(", ", cn.Select((x, i) => x + "=" + st[i]))) + "   (1 not run, 2 could not start, 3 not finished, 4 finished)");
    L(label);
  }
  static void BaseReact() {
    Display("Base Reactions", 3);
    W("  DeselectAllCasesAndCombosForOutput ret " + m.Results.Setup.DeselectAllCasesAndCombosForOutput());
    int n = 0; string[] st = null; m.LoadCases.GetNameList(ref n, ref st, eLoadCaseType.LinearStatic);
    foreach (var c in st ?? new string[0]) W("  SetCaseSelectedForOutput('" + c + "') ret " + m.Results.Setup.SetCaseSelectedForOutput(c, true));
    int nr = 0; string[] lc = null, stt = null; double[] sn = null, fx = null, fy = null, fz = null, mx = null, my = null, mz = null; double gx = 0, gy = 0, gz = 0;
    int r = m.Results.BaseReact(ref nr, ref lc, ref stt, ref sn, ref fx, ref fy, ref fz, ref mx, ref my, ref mz, ref gx, ref gy, ref gz);
    W("  Results.BaseReact ret " + r + ", " + nr + " results" + (nr > 0 ? "; first: " + lc[0] + " Fz=" + fz[0].ToString("G6", System.Globalization.CultureInfo.InvariantCulture) : ""));
  }
  public static void A(string dir, string file) {
    W(""); W("==== A. " + Path.GetFileName(file));
    W("A1 OpenFile ret " + m.File.OpenFile(file) + "; cases: " + string.Join(", ", Cases())); string l1 = L("A1 after open");
    W("A2"); GetEdit("Material Properties 01 - General"); SetEdit("Material Properties 01 - General"); string l2 = L("A2 after SetTableForEditingArray");
    W("A3"); Apply(); string l3 = L("A3 after ApplyEditedTables");
    bool changed = l2 != l1 || l3 != l1; W("A4 L changed at 2 or 3: " + (changed ? "YES" : "no"));
    if (changed) {
      W("  CancelTableEditing ret " + m.DatabaseTables.CancelTableEditing()); string l4 = L("A4 after CancelTableEditing");
      if (l4 != l1) { W("  File.Save ret " + m.File.Save(file)); L("A4 after File.Save"); var cs = Cases(); W("  SetLoadCasesSelectedForDisplay(" + cs.Length + " cases) ret " + m.DatabaseTables.SetLoadCasesSelectedForDisplay(ref cs)); L("A4 after SetLoadCasesSelectedForDisplay"); }
    }
    W("A5"); Run("A5 after RunAnalysis");
    W("A6"); BaseReact();
    if (!changed) {
      foreach (var t in new[] { "Frame Section Properties 01 - General", "Auto Combination Option Data 01 - General" }) {
        W("A7 " + t); W("  SetModelIsLocked(false) ret " + m.SetModelIsLocked(false)); string la = L("A7 before");
        GetEdit(t); SetEdit(t); string lb = L("A7 after SetTableForEditingArray"); Apply(); string lc = L("A7 after ApplyEditedTables");
        W("  L changed: " + ((lb != la || lc != la) ? "YES" : "no")); Run("A7 after RunAnalysis"); BaseReact();
      }
    }
    W("A8 File.Save ret " + m.File.Save(file));
    W("  (same SAP2000) InitializeNewModel ret " + m.InitializeNewModel(eUnits.kN_m_C) + "; OpenFile ret " + m.File.OpenFile(file)); L("A8 after reopen, before run"); Run("A8 after reopen and RunAnalysis"); BaseReact();
  }
  public static void A8b(string file) { W(""); W("==== A8 again in a newly started SAP2000: " + Path.GetFileName(file)); W("  OpenFile ret " + m.File.OpenFile(file)); L("after open"); Run("after RunAnalysis"); BaseReact(); }
  static void Wave(string label) { const string t = "Auto Wave 3 - Wave Characteristics - General"; W("  " + label); GetEdit(t); Rows(ef, en, ed, 3); }
  static void SetWave(string depth, string height) {
    const string t = "Auto Wave 3 - Wave Characteristics - General"; if (GetEdit(t) != 0 || ef == null) return;
    int a = Array.IndexOf(ef, "SWaterDepth"), b = Array.IndexOf(ef, "WaveHeight"); if (a < 0 || b < 0) { W("  fields SWaterDepth / WaveHeight not found"); return; }
    ed[a] = depth; ed[b] = height; W("  setting SWaterDepth=" + depth + ", WaveHeight=" + height); SetEdit(t); Apply(); Wave("read back");
  }
  public static void B(string file) {
    W(""); W("==== B. " + Path.GetFileName(file));
    W("B1 OpenFile ret " + m.File.OpenFile(file) + "; GetPresentUnits " + m.GetPresentUnits() + "; GetDatabaseUnits " + m.GetDatabaseUnits()); Wave("as opened");
    W("B2"); SetWave("1800", "720"); SetWave("45", "18");
    W("B3 File.Save ret " + m.File.Save(file) + "; InitializeNewModel ret " + m.InitializeNewModel(eUnits.kN_m_C) + "; OpenFile ret " + m.File.OpenFile(file) + "; GetPresentUnits " + m.GetPresentUnits()); Wave("after save, close, open");
    W("  RunAnalysis ret " + m.Analyze.RunAnalysis()); Wave("after RunAnalysis");
  }
  static void Combo(string label) { const string t = "Auto Combination Option Data 01 - General"; W("  " + label); Display(t, 6); GetEdit(t); Rows(ef, en, ed, 6); }
  public static void C(string file) {
    W(""); W("==== C. " + Path.GetFileName(file)); const string t = "Auto Combination Option Data 01 - General";
    W("C1 OpenFile ret " + m.File.OpenFile(file)); Combo("as opened");
    W("C2"); if (GetEdit(t) == 0) { SetEdit(t); Apply(); } Combo("after applying the same row(s)");
    W("C3 DesignAluminum.SetComboAutoGenerate(false) ret " + m.DesignAluminum.SetComboAutoGenerate(false)); Combo("after (false)");
    W("   DesignAluminum.SetComboAutoGenerate(true) ret " + m.DesignAluminum.SetComboAutoGenerate(true)); Combo("after (true)");
  }
  public static void Main2(string dir, string here, string fa, string fb, string fc) {
    o = new StreamWriter(Path.Combine(here, "out.txt"), false);
    try {
      var a = Start(dir); try { A(dir, fa); } catch (Exception e) { W("EXCEPTION " + e.GetType().Name + ": " + e.Message); } finally { W("ApplicationExit(false) ret " + a.ApplicationExit(false)); }
      System.Threading.Thread.Sleep(8000);
      a = Start(dir); try { A8b(fa); B(fb); C(fc); } catch (Exception e) { W("EXCEPTION " + e.GetType().Name + ": " + e.Message); } finally { W("ApplicationExit(false) ret " + a.ApplicationExit(false)); }
    } catch (Exception e) { W("EXCEPTION " + e.GetType().Name + ": " + e.Message); }
    finally { W("finished"); o.Close(); }
  }
}
