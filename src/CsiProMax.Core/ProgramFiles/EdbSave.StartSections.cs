using System.Globalization;
using System.Text.RegularExpressions;
using CsiProMax.E2k;
using CsiProMax.Lateral;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

// An ETABS file with no concrete rectangle (a steel building, a verification model of one beam) takes a new concrete section all the same
// (Ahmed 2027-01-02: no refused saves). ETABS's own first column and beam sections, ConcCol and ConcBm of its new model, come in for the save
// under names of their own, every new section is copied from them as from any other, and they are taken out again at its end.
public static partial class EdbSave
{
    const string StartColumn = "~CPM ConcCol", StartBeam = "~CPM ConcBm";

    static bool IsStartSection(string name) => name is StartColumn or StartBeam;

    /// <summary>Puts the two sections among those the file is taken to have, where a new section needs one to copy.</summary>
    static void StartSections(ProgramFile file, StructuralModel before, StructuralModel target)
    {
        if (!file.Program.StartsWith("ETABS", StringComparison.Ordinal)) return; // ETABS itself
        static bool Concrete(FrameSection f) => f.Shape.StartsWith("Concrete ", StringComparison.OrdinalIgnoreCase) || f.Shape is "SD Section" && f.Lines.Count > 0;
        if (before.FrameSections.Exists(w => w.Shape.Equals("Concrete Rectangular", StringComparison.OrdinalIgnoreCase))) return;
        if (!target.FrameSections.Exists(f => Concrete(f) && !before.FrameSections.Exists(w => w.Name == f.Name && w.Shape == f.Shape))) return;
        if ((before.Materials.Find(m => m.IsConcrete) ?? target.Materials.Find(m => m.IsConcrete)) is not { } concrete || Bars(before) is not { } bars) return;
        var inch = 0.0254 / (ModelUnits.LengthM(before.Units.Length) ?? 1);
        var us = before.Units.Length is "IN" or "FT";
        // What ETABS gives the two in a new model of U.S. and of metric units.
        string L(double inches, double metres) => E2kText.Number(us ? inches * inch : metres / 0.0254 * inch);
        string A(double inches, double metres) => E2kText.Number(us ? inches * inch * inch : metres / 0.0254 / 0.0254 * inch * inch);
        void Add(string name, double depth, double width, IReadOnlyList<string> words)
        {
            var section = new FrameSection { Name = name };
            section.Lines.Add(["MATERIAL", E2kText.Quote(concrete.Name), "SHAPE", E2kText.Quote("Concrete Rectangular"), "D", E2kText.Number(depth), "B", E2kText.Number(width)]);
            before.FrameSections.Insert(0, section);
            if (before.Passthrough.Find(x => x.Heading == "CONCRETE SECTIONS") is not { } own) before.Passthrough.Add(own = new() { Heading = "CONCRETE SECTIONS" });
            own.Lines.Add(E2kText.Line(["CONCRETESECTION", E2kText.Quote(name)], ["LONGBARMATERIAL", E2kText.Quote(bars), "CONFINEBARMATERIAL", E2kText.Quote(bars), .. words]));
        }
        Add(StartBeam, 24 * inch, 18 * inch, ["TYPE", "\"Beam\"", "COVERTOP", L(2.5, 0.06), "COVERBOTTOM", L(2.5, 0.06), "ATI", "0", "ABI", "0", "ATJ", "0", "ABJ", "0"]);
        Add(StartColumn, 18 * inch, 18 * inch, ["TYPE", "\"Column\"", "PATTERN", "\"R-3-3\"", "TRANSREINF", "\"TIES\"", "DESIGNCHECK", "\"DESIGN\"", "COVER", L(1.5, 0.04), "LONGBARAREA", A(1, 0.0003142),
            "CONFINEBARAREA", A(0.2, 7.85e-5), "CONFINEBARSPACING", L(6, 0.15), "NUMCONFINEBARS3", "3", "NUMCONFINEBARS2", "3"]);
    }

    static string? Bars(StructuralModel m) => m.Materials.Find(x => x.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase))?.Name;

    /// <summary>Writes the two into the file, before any section is copied from them.</summary>
    static void StartSectionsPlan(StructuralModel was, Action<string, Action<EdbEdits>> step)
    {
        foreach (var s in was.FrameSections.Where(w => IsStartSection(w.Name)).ToList())
        {
            var (name, words) = (s.Name, DefineTables.Rebar(was, s.Name)!);
            step($"start section {name}", e => e.AddStartSection(name, s.Material, s.Number("D")!.Value, s.Number("B")!.Value, name == StartBeam ? "ConcBm" : "ConcCol", words));
        }
    }
}
