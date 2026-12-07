SAP2000 26.3 objects captures, part 1 (items 1 to 3), 2026-12-04, Ahmed's PC.
Source: PC folder Downloads\New folder (9)\cpm-sap-capture2\ (copied here; .ico files and SAP2000 pid note left out).
Base model: capture2 / 00_base (.$2k, 4 x 4 m bay, levels 3 and 4 m, joints 1-16, area ASEC1 shell thin 0.2).
Each step was saved, and "<step> diff.txt" lists every table that changed, BEFORE and AFTER.

1. Draw > Quick Draw Link
   - 01a: the Quick Draw Link properties box; 01b: its property list (LIN1 is the default link property).
   - 01c/01d (3D view): a click on a joint, then a click on an element.
   - 01_quick_draw_link: adds CONNECTIVITY - LINK Link=1 (JointI=1 JointJ=7) and Link=2 (7-5), both 2-joint links,
     LINK PROPERTY ASSIGNMENTS LinkProp=LIN1 LinkFDProp=None PropMod=1, and the joints used become SpecialJt=Yes.
   - 01e/01f (plan Z=0): a click on joint B1 adds a 1-joint link (Link=3 JointI=3 JointJ=3);
     a click on frame F2 adds a link along that frame (Link=4, joints 13-14). See 01b_quick_draw_link_plan diff.txt.

2. Foundations (Draw menu in plan Z0: 02a picture)
   - 02a_foundation_properties: Define > Foundation Properties. Adds an empty "FOUNDATION PROPERTY DEFINITIONS" table
     (header only, no rows) to the .$2k. Forms: 02b Define Foundation Assemblies, 02c Define Foundation Properties,
     02d Add New Foundation, 02e Isolated Footing property form, 02f list after adding, 02g Combined Footing form.
     02h: Draw menu after properties exist.
   - 02b_isolated_foundation (02i box, 02j property list, 02k drawn at B2): SAP2000 generates real objects:
     area section T1 (shell thin, thickness 1), 16 areas (3-18, all T1 except 4), compression-only area springs
     (AREA SPRING ASSIGNMENTS Type=Simple Stiffness=18000 Face=Bottom and side faces, Normal To Face, Inward),
     frame section FOUND_RECT-1 (0.5 x 0.5 rectangle, red), frames with auto mesh, releases, offsets along length,
     links, joints, plus FOUNDATION ASSEMBLIES 1 - DEFINITIONS and FOUNDATION ASSEMBLIES 3 - GENERATED OBJECTS
     tables (both header only in the .$2k). Generated objects go in group "None" (GROUPS 2 - ASSIGNMENTS).
   - 02c_strip_foundation (02l box, 02m property list, 02n intermediate points list, 02o two clicks A3-C3,
     02p after Enter): same kinds of generated tables again (areas, springs, frames with AutoMesh NumSegments=6,
     links, joints, group assignments). Diff is large (115 KB): see 02c_strip_foundation diff.txt.
   - Note: the foundation definition and assembly tables are written with no rows in the .$2k, so the
     foundation itself (its property and assembly) cannot be rebuilt from the text file alone; only the
     generated analysis objects are in it.

3. Developed Elevation
   - 03a: Developed Elevation Definition form. 03b: two clicks on grid 1 / clicks A1 then C1.
     03c: after Enter / after double-click. 03d: View > Set 2D View form after the definition.
   - 03x: the "Named Displays and Views" window as read from the screen (NDSP1 name box, Add New / Change Name /
     Delete Named Display buttons).
   - 03_developed_elevation and 03b_developed_elevation: SAP2000 did not write a .$2k for these saves and both
     diff files are empty, so the developed elevation definition did not appear in any table text captured.
     The .sdb files are here for the reader.
