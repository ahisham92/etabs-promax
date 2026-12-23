# EtabsY.Reader: where it comes from

This folder is the ETABS results reader from Structa (github.com/cubicrootofi/structa, folder
`etabs-run-files-reader/Reader`, commit 47cbb8031105d6ee5b362fa372435fca7fd3c891), written by Structa's author.
It is used in CSI ProMax with the author's written permission, given to Ahmed (the owner) on 2026-12-06.
Structa has no licence file; that permission is what lets CSI ProMax use it.

The frame and thin shell formulas in `src/CsiProMax.Core/ProgramFiles/SolvedFrames.cs` and `SolvedShells.cs` follow
Structa's solver (`engine/src/analysis.rs` and `shell.rs`), as its author worked them out; Ahmed asked for the solver's
part to be used as well (2026-12-06). The C# there is CSI ProMax's own.

The `.cs` files and `EtabsY.Reader.csproj` are copied unchanged, so a newer version from Structa can replace them as
they are. Changes for CSI ProMax go outside this folder, in the code that calls the reader.

What it reads, straight from the files ETABS writes next to the model (no ETABS, no licence, no API):
- joint displacements, reactions, velocities, accelerations, and base reactions, for every case and step;
- modes: periods, participation factors and mass ratios;
- frame end forces (I and J ends), only for the cases ETABS saves them for (nonlinear cases).

What it does not read: frame forces of linear cases (ETABS does not save them), forces along a frame's stations,
shell forces, design results, piers, spandrels and drift tables. Those still come from ETABS's own tables.
