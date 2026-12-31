# Roadmap

DatumForge is a pre-release 2D CAD application. For a first drawing, try the [mounting plate](../README.md#try-the-mounting-plate) or browse the [editing guide](editing.md).

## Implemented

<a name="foundation--current"></a>

### Workspace and files

- Work in a standalone drawing or keep [multiple drawings and layouts](editing.md#project-drawings) in one project. Each drawing has its own layers and undo history.
- Arrange viewport panels, switch layouts and [navigate the drawing](editing.md#view-navigation) with zoom, pan and view history. [User settings](user-data.md) retain shortcuts, typography, recent files and per-layout project views.
- Save versioned [project and drawing files](file-formats.md). [Import SVG](editing.md#importing-svg) as editable geometry or [export SVG](editing.md#exporting-svg) at 1:1 scale. Keep the native files to preserve links between dimensions and their sources.

<a name="editing-core"></a>

### Drawing and editing

- [Draw geometry](drawing.md) from lines and circular arcs to rotated ellipses, splines and Bézier curves. Combine [object snaps, grid and tracking](precision.md) with typed lengths, angles and [coordinates](commands.md#command-and-coordinate-entry).
- [Spatial indexing](architecture.md#spatial-queries) reduces the number of objects checked during rendering, snapping and selection. [Precision tests](../CONTRIBUTING.md#development-workflow) cover unit conversions, rounding, repeated transforms and file round trips.
- [Select, filter and reshape objects](selection.md) with grips and live property previews. [Transform or repeat a selection](modify.md), or [edit paths and corners](paths.md) with Trim, Extend, Offset, Fillet and related tools.
- [Add dimensions, leaders and text](annotations.md). Choose a dimension style, precision and label height. [Linked dimensions and callouts](mechanical.md#dimensions-and-leader-placement) follow edits to their sources.

### Mechanical drafting

- Place [holes](mechanical.md#holes) with clearance fits, tap presets and optional annotations. Generate [spur gears](mechanical.md#external-spur-gears), add [machining symbols](mechanical.md#mechanical-symbols) and hatch closed boundaries.
- Arrange [scaled views and details](mechanical.md#views-and-detail-scales), project [orthographic edges](mechanical.md#orthographic-views) and create [plate or axial sections](mechanical.md#hatching-and-plate-sections). Linked edges track source edits. Generated section and detail geometry stays independent of later edits to the parent.

### Commands and automation

- The ribbon, [command bar](commands.md) and [drawing scripts](scripts.md) share a [command engine](architecture.md#drawing-commands). Scripts support expressions, named geometry, inspection and validation. Run edits as one undo step with rollback on error or work line by line.
- Optional [local MCP access](mcp.md) lets a client inspect open drawings. The desktop grants editing and saving separately.

<a name="documentation-and-interchange"></a>

## Partially implemented

| Area | Available today | Remaining work |
| --- | --- | --- |
| Recovery and history | [Recovery copies](user-data.md#temporary-drawings) reopen modified untitled drawings after an unexpected exit. [Project history](file-formats.md#project-history) can retain earlier saved revisions. | Recover unsaved edits to existing files and browse saved revisions in the app. |
| Sheet output | [Sheet Designer](mechanical.md#sheet-templates) draws frames and title blocks at model size. SVG export includes visible, printable layers. | Print layouts with viewports, direct printing and PDF export. |
| Accessibility | Remappable shortcuts, keyboard navigation and [accessible control labels](ui-design.md#accessibility-and-responsive-layout) support common workflows. | Extend accessibility coverage across the interface. |
| Distribution | [CI](../.github/workflows/ci.yml) builds and tests on Windows and Ubuntu and packages an unsigned, self-contained [Windows x64 build](../README.md#windows-builds). | Code signing and installers. |

<a name="extensibility-and-production-readiness"></a>

## Planned

The list describes scope without setting release dates or priorities.

- **External references** — Link external drawings and repair relative paths when files move.
- **DXF interchange** — Exchange drawings with CAD tools that use DXF.
- **Extensions** — Provide a plugin API and a way to discover the commands plugins register.
- **Performance benchmarks** — Measure large-drawing performance alongside the existing [viewport regression tests](drawing-qa.md).
- **Localization** — Make the interface available in additional languages.
