using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax;

/// <summary>A form left open in the program stops CSI ProMax from opening another model behind it (PC session, 2026-12-23).</summary>
static class OpenFormsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("open forms: the form in front is named, and a program with none, or with a window that floats beside it, is free", () =>
        {
            OpenForms.Shown On(string t) => new(t, true);
            OpenForms.Shown Off(string t) => new(t, false);
            Check(OpenForms.Pick([On("Frame Property Shape Data"), Off("Frame Properties"), Off("ETABS Plus 23.2.0 - m5")], "ETABS") == "Frame Property Shape Data", "the front form");
            Check(OpenForms.Pick([On("SAP2000"), Off("SAP2000 v26.3.0 Ultimate 64-bit - P01")], "SAP2000") == "SAP2000", "a message box");
            Check(OpenForms.Pick([On("Section Cut Forces"), On("ETABS Plus 23.2.0 - m5")], "ETABS") is null, "a window beside it");
            Check(OpenForms.Pick([Off("ETABS Plus 23.2.0 - m5")], "ETABS") is null, "busy, with no form");
        });
        yield return ("open forms: opening or starting a model is told from other calls, in a path and in code", () =>
        {
            foreach (var yes in new[] { "File.OpenFile", "File.NewBlank", "InitializeNewModel", "sap.File.OpenFile(@\"C:\\a.EDB\");", "x = sap . File . NewGridOnly(1)" }) Check(OpenForms.OpensModel(yes), yes);
            foreach (var no in new[] { "File.Save", "sap.File.Save(p)", "FrameObj.GetNameList", "System.IO.File.ReadAllText(p)" }) Check(!OpenForms.OpensModel(no), no);
        });
        yield return ("open forms: with a form open, no model is opened and the message says which form to close", () =>
        {
            foreach (var program in new[] { CsiProgram.Etabs, CsiProgram.Sap2000 })
            {
                var link = new MemoryEtabs { Program = program, Form = "Frame Properties" };
                try { CsiTools.OpenFile(link, "open the model", "other.EDB"); throw new Exception("opened behind the form"); }
                catch (EtabsException ex) { Check(ex.Message.Contains("'Frame Properties'") && ex.Message.Contains($"Close the form in {program.Name}"), ex.Message); }
            }
        });
    }
}
