# DatumForge

[![CI](https://github.com/TrentexTech/DatumForge/actions/workflows/ci.yml/badge.svg)](https://github.com/TrentexTech/DatumForge/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

DatumForge is an open-source, cross-platform desktop CAD application for 2D drawing and mechanical drafting. You can start a line on the ribbon, snap its first point to an existing corner, then type the endpoint in the command bar.

[Windows builds](#windows-builds) · [Run from source](#run-locally) · [Editing guide](docs/editing.md) · [Mechanical drafting](docs/mechanical.md) · [Command reference](docs/commands.md#complete-single-line-commands)

![DatumForge showing the sample mounting plate with a six-hole pattern, centerlines and dimensions. The Layers panel is on the left and drawing properties are on the right.](docs/mounting-plate.png)

**DatumForge is pre-release software.** Keep independent backups of important drawings. You can import and export SVG, [print sheets and export PDF](docs/output.md). DXF/DWG interchange is currently unsupported. See the [roadmap](docs/roadmap.md).

## Windows builds

1. Open a successful [CI run on `main`](https://github.com/TrentexTech/DatumForge/actions/workflows/ci.yml?query=branch%3Amain) and download `DatumForge-win-x64-<commit>-unsigned` under **Artifacts**.
2. Extract the entire ZIP. Keep the `Fonts` folder next to the executable. The package includes the .NET runtime and drawing font.
3. Check that the seven-character commit in `START-HERE.txt` and `DatumForge-<commit>-win-x64.exe` matches the run you chose. Launch the executable. These builds are unsigned, so Windows may show a SmartScreen warning.

## Run locally

DatumForge uses C#, .NET 10 and Avalonia 12. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). [global.json](global.json) requires 10.0.402 or a later stable 10.0 SDK. Run these commands from the repository root.

```sh
dotnet restore DatumForge.slnx
dotnet run --project src/DatumForge.App/DatumForge.App.csproj --no-restore
```

## Try the mounting plate

On **Welcome**, choose **Open sample drawing** to get an editable copy of the plate shown above. In **Layers**, click the eye beside **Dimensions** to hide the measurements. Click it again to bring them back.

- **Navigate** by rolling the mouse wheel to zoom or dragging the middle button to pan. Double-click the middle button to fit the drawing.
- **Inspect** a hole by clicking its rim. Press **F** to frame the selection. **Alt+Left** returns to the previous view.
- **Save** your copy with **Ctrl+S**. To share the drawing at 1:1 scale, choose **File → Export SVG**.

### Draw the six-hole pattern

Choose **File → New drawing**. If a project is active, choose **Standalone drawing**. In the blank millimeter drawing, press **Ctrl+L**, paste the whole block into the command bar and press **Enter**.

```text
CIRCLE 0,0 13
CIRCLE 0,0 16
CIRCLE 23,0 2.5
SELECT LAST
ARRAY CIRCULAR 6 0,0
```

Double-click the middle button to fit the result. The first two circles form the central rings. The third is a Ø5 mm hole, 23 mm from the origin. `SELECT LAST` picks just that hole. The [circular array](docs/modify.md#array) places six holes in total, 60° apart.

Click **Undo** once to remove the entire construction. Try changing `ARRAY CIRCULAR 6` to `ARRAY CIRCULAR 8` and running the block again.

For a longer example, open [regular-pentagon.dfscript](samples/regular-pentagon.dfscript) with **Script → Open** in a blank drawing. Choose **Run all** and fit the drawing to see the 15 steps of a ruler-and-compass construction.

## Drawing tools

| Task | Where to start |
| --- | --- |
| Draw precisely | Combine [object snaps](docs/precision.md#object-snaps), polar tracking and [coordinate entry](docs/commands.md#command-and-coordinate-entry) to [draw lines, shapes and curves](docs/drawing.md). |
| Edit geometry | Drag [grips](docs/selection.md#interactive-grips), change [properties](docs/selection.md#entity-properties), [transform objects](docs/modify.md) or [edit paths and corners](docs/paths.md). |
| Add mechanical features | Use **Insert** for [holes](docs/mechanical.md#holes) with clearance fits, tap sizes and optional callouts, or generate an [external spur gear](docs/mechanical.md#external-spur-gears). |
| Annotate a part | Place [dimensions, leaders and center marks](docs/annotations.md), [link measurements to geometry](docs/mechanical.md#dimensions-and-leader-placement) or add [hatches](docs/mechanical.md#hatching-and-plate-sections) and [mechanical symbols](docs/mechanical.md#mechanical-symbols). |
| Lay out a sheet | Use **Drafting** to arrange [scaled views and details](docs/mechanical.md#views-and-detail-scales), project edges, create sections and add a [frame and title block](docs/mechanical.md#sheet-templates). |
| Reuse a drawing setup | Choose **File → Save as template** to capture layers, styles, geometry and drafting settings. **New from template** opens the [drawing template library](docs/editing.md#drawing-templates). |

## Project folder

A **standalone drawing** is a single `.dfdraw` file. DatumForge keeps [recovery copies](docs/user-data.md#temporary-drawings) of modified drawings and projects. The first save lets you choose a name and folder.

A **project** keeps several drawings together. Choose **New project** on Welcome, name the project and first drawing, then pick a parent folder. Set the units and grid defaults for new drawings. DatumForge creates a new folder for the project.

```text
Pump/
├── Pump.dfproj
├── drawings/
│   ├── Housing.dfdraw
│   └── Cover.dfdraw
└── .datumforge/
    └── history/
```

Each drawing has its own layers, layouts and undo history. **Ctrl+S** from a project drawing saves the whole project. Use [File → Import drawing](docs/editing.md#importing-a-standalone-drawing) to copy a standalone drawing into the project.

Open [File → Version History](docs/file-formats.md#project-history) to compare saved revisions with current work, create a named checkpoint or open an independent copy. **Settings → Workspace** controls recovery timing and history limits.

**Keep the manifest and drawings together.** The `.dfproj` file references each drawing by relative path. Both [file formats](docs/file-formats.md) use versioned JSON. When sharing a folder, check whether you want to include previous revisions from `.datumforge/history`. [Preferences, shortcuts and recent files](docs/user-data.md) stay on your computer.

### SVG interchange

[Import SVG](docs/editing.md#importing-svg) to edit geometry on new layers. Fills become outlines and embedded images are skipped. [Export SVG](docs/editing.md#exporting-svg) writes visible, printable layers at 1:1 scale. SVG references the [drawing font](docs/editing.md#typography) by name, so install the same font on the viewing computer to match the lettering.

## Automation

- [Drawing scripts](docs/scripts.md#drawing-scripts) support [expressions](docs/scripts.md#variables-and-expressions), [named geometry](docs/scripts.md#named-geometry-and-construction-functions) and [validation checks](docs/scripts.md#inspection-and-validation). A block pasted into the command bar runs as one undo step and rolls back on error.
- [Model Context Protocol (MCP)](docs/mcp.md) clients can inspect open drawings when you enable local access. Close any private drawings first. Under **Settings → MCP**, choose **Start local access** for a read-only session. To allow edits or saves, grant each permission separately before starting.

## Development

After restoring the solution, run the same formatting, build and test checks used on Windows and Ubuntu in [CI](.github/workflows/ci.yml).

```sh
dotnet format DatumForge.slnx --verify-no-changes --no-restore
dotnet build DatumForge.slnx -c Release --no-restore
dotnet test DatumForge.slnx -c Release --no-build
```

See the [contributing guide](CONTRIBUTING.md), [architecture](docs/architecture.md), [UI design guide](docs/ui-design.md) and [drawing QA guide](docs/drawing-qa.md). Please report vulnerabilities privately as described in the [security policy](SECURITY.md).

## License

DatumForge is available under the [MIT License](LICENSE). Open **Settings → Licenses** to read the bundled library and font licenses offline, or browse the [license sources](licenses/README.md).
