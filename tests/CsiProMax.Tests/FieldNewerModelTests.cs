using System.Text;
using CsiProMax.Assistant;

/// <summary>
/// The field test's real models: a model saved by a newer version than the program on the PC is named as not in that
/// version, not failed (ETABS 20.0.0 could not open WSP-0070, saved by ETABS 21.2: main 8db3a65 field test, Ehab 2026-12-14).
/// </summary>
static class FieldNewerModelTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("field test: a real model saved by a newer version than the program is not opened, and is named as that version's", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), $"cpm-newer-{Guid.NewGuid():N}.EDB");
            var head = new byte[64];
            void Put(int at, string text) => Encoding.ASCII.GetBytes(text).CopyTo(head, at);
            Put(0, "ETABS"); Put(16, "21.20"); Put(32, "21.2.0");
            File.WriteAllBytes(path, head);
            try
            {
                Check(RealModelField.SavedBy(path) == "21.2.0", "the header's version: " + RealModelField.SavedBy(path));
                Check(RealModelField.NewerThanProgram("21.2.0", "20.0.0") == "21.2.0", "21.2 is newer than 20.0");
                Check(RealModelField.NewerThanProgram("23.2.0", "23.2.1") is null && RealModelField.NewerThanProgram("20.0.0", "23.2.0") is null, "the same or an older version opens");
                Check(RealModelField.NewerThanProgram(null, "20.0.0") is null && RealModelField.NewerThanProgram("21.2.0", "") is null, "an unknown version is not newer");
                Check(RealModelField.SavedBy(path + ".none") is null, "a file not there gives none");
            }
            finally { File.Delete(path); }
        });
    }
}
