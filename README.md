# DatumForge

DatumForge is an open-source, cross-platform 2D CAD workspace built with C#, .NET 10, and Avalonia 12. It is an early foundation for a project-oriented drawing application—not yet an AutoCAD replacement.

![Build](https://github.com/TrentexTech/DatumForge/actions/workflows/ci.yml/badge.svg)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

## Current milestone

- [Welcome page](docs/editing.md#welcome) with an editable sample drawing and searchable recent files
- [Collapsible ribbon](docs/editing.md#ribbon) with file actions and drawing tools
- multiple named drawings per project, with separate drawing tabs, layouts, layers and undo histories
- a [Drafting ribbon](docs/mechanical.md) for drawing views, projections, sections, details and the Sheet Designer
- [drawing views](docs/mechanical.md#views-and-detail-scales) with editable members, independent position, rotation, scale and visibility
- interactive 2D viewport with a crosshair at the snap target, live coordinates and tool measurements, grid snapping, endpoint, midpoint, center, intersection, quadrant, perpendicular, tangent, extension, parallel and nearest object snaps, zoom-aware rendering, and line, polyline, [fit-point spline](docs/editing.md#spline), [Bézier curve](docs/editing.md#bézier), [regular polygon](docs/editing.md#polygon), circle, [ellipse](docs/editing.md#ellipse), [elliptical arc](docs/editing.md#elliptical-arc), three-point arc, rectangle, model-space text, and linear, radius, diameter and angular dimension entities
- direct radius and distance entry on the canvas, plus a command bar supporting absolute, relative Cartesian, and relative polar points
- optional [local MCP access](docs/mcp.md) for assistants working with the running desktop, with separate editing and saving permissions
- per-project layouts with an Excel-like bottom switcher and layout-specific display options
- a current layer per drawing, visibility and lock controls, undoable layer deletion and moves between layers, and a layer editor for names, colors, line types and line weights. The file model also stores opacity, printability and grouping
- portable `.dfproj` project manifests and `.dfdraw` drawing documents
- [SVG import](docs/editing.md#importing-svg) as editable geometry and [full-scale SVG export](docs/editing.md#exporting-svg), including text and dimensions
- automatic project and drawing snapshots under `.datumforge/history`
- per-user settings, window state, per-project viewport positions, and reopenable recent projects/drawings stored outside project files
- explicit warning when a project-associated drawing is opened without its owning project
- tests for serialization, history, version handling, association safety, hit testing, and edit journaling

The geometry editor now includes click, window, crossing, and additive selection; endpoint grips; live shape and transform guides; locked-layer-aware erase; two-point move/copy/rotate/scale/mirror workflows; coordinate entry; orthographic and polar tracking; object snaps; and per-drawing undo/redo for every current geometry edit. Constraints, references, DXF/DWG interoperability, printing, and production-grade CAD kernels remain future work.

Select an entity by clicking it with the Select tool. Hold Ctrl or Shift to toggle entities in the selection set. Drag with the middle mouse button to pan and use the mouse wheel to zoom around the pointer. Delete or Backspace erases the selection; Ctrl+Z undoes and Ctrl+Y or Ctrl+Shift+Z redoes while the viewport has focus.

Double-click the middle mouse button to fit the drawing. Press **F** to frame the selection or **Z** to zoom into a box. **Alt+Left** and **Alt+Right** step through views without undoing edits. Find [view navigation](docs/editing.md#view-navigation) on the **View** ribbon or click the zoom percentage in the status bar.

Drag a white [grip](docs/editing.md#interactive-grips) on selected geometry to reshape it. You can also click a line endpoint, type `100`, press **Tab**, type `30` and press **Enter** to set a length of 100 at 30° from the opposite endpoint. **Esc** cancels the preview.

Enter `CIRCLE 0,0 R65` in the command bar to draw a circle in one step. See [complete single-line commands](docs/editing.md#complete-single-line-commands) for examples covering geometry, selection, transforms, layers and drawing aids.

Select the circle to edit its [entity properties](docs/editing.md#entity-properties). Type `25 * 3` in **Radius** to preview the new circle, diameter, circumference and area. Press **Enter** to apply or **Esc** to cancel. The equivalent command is `SET RADIUS 25 * 3`.

Use [Annotate → Dimensions](docs/editing.md#linear-dimensions) to measure a distance, width or height. Pick two points, then place the dimension line or enter a signed offset. For [radius and diameter dimensions](docs/editing.md#radius-and-diameter-dimensions), pick a curve and place its label. For [angular dimensions](docs/editing.md#angular-dimensions), choose two lines or three points and place the arc. **Text** is also on the Annotate tab.

You can [choose a modify tool first](docs/editing.md#modify-tools). Try **Move**, click the objects you want to move, press **Enter**, then pick the base and destination points. **Split**, **Trim**, **Extend** and **Offset** advance as soon as you pick one eligible object. Selecting objects before choosing a tool still works.

Choose [Insert → Spline](docs/editing.md#spline) and pick at least three points. Press **Enter** to finish or **Ctrl+Enter** to close the curve. Try `SP 0,0 20,30 50,10 80,20`.

Choose [Insert → Bézier](docs/editing.md#bézier) to control the curve with two handles. Try `BZ 0,0 0,40 60,40 60,0`, then select the curve and drag a round handle.

Use [Modify → Stretch](docs/editing.md#stretch) to move several vertices together. Drag a box around the vertices, press **Enter**, then pick a base point and a target. Shared endpoints inside the box move together.

Use [Modify → Array](docs/editing.md#array) to repeat selected objects along a line, in a rectangular grid or around a center. Set the counts beside the command field and preview the copies on the canvas.

Choose [Insert → Holes](docs/mechanical.md#holes) to place a through hole, counterbore, countersink or tapped hole. For a clearance hole, choose a metric screw size and a close, normal or loose fit. You can also enter a diameter or pick existing circles to add details. Clear **Add center marks** or **Add size note** to omit either annotation. For a tapped hole, choose a metric size and a coarse or fine pitch to fill in the drill diameter.

Choose [Insert → Spur gear](docs/mechanical.md#external-spur-gears) to preview an external involute gear and an optional bore. Choose **Place in drawing** to snap or type the center and aim the first tooth, or **Create at X,Y** to use the dialog values. Try `DRAFT GEAR 24 2 20 10` for 24 teeth, module 2, a 20° pressure angle and a Ø10 bore.

Use [Modify → Split](docs/editing.md#split) to divide a selected object into two pieces. Pick one point on a line, arc, open Bézier curve or open polyline, or pick two points on a circle, ellipse, rectangle, closed Bézier curve or closed polyline. Ellipse pieces stay editable as elliptical arcs. Both pieces stay on the original layer.

Use [Modify → Trim](docs/editing.md#trim) to remove a portion of one selected object up to its nearest intersections. Hover over the part to remove, check the red preview, then click. The green portions stay on the original layer.

Use [Modify → Extend](docs/editing.md#extend) to lengthen a selected line, arc or open polyline. Hover near either end to preview the extension in green, then click to reach the next visible boundary.

Use [Modify → Offset](docs/editing.md#offset) to create a parallel or concentric copy. Select a path, type a distance and click the side where you want the copy.

Use [Modify → Fillet](docs/editing.md#fillet) to round a corner of a rectangle or polyline, or join two lines with a tangent arc. Type a radius and click the corner you want to round.

Use [Modify → Chamfer](docs/editing.md#chamfer) to bevel a rectangle, polyline or pair of lines. Type `5` for equal distances or `5x3` for different distances, then click the corner.

Use [Join and Explode](docs/editing.md#join-and-explode) on the Modify ribbon to combine connected lines, arcs and open polylines, split circles into semicircles, or break paths into lines. Mixed paths approximate arcs with straight segments.

Use [variables and expressions](docs/editing.md#variables-and-expressions) to reuse dimensions. Enter `LET radius = 65`, then `CALC 2 * radius * SIN(36)` to check a regular pentagon's side length. To resize the [15-step construction](samples/regular-pentagon.dfscript), change `radius` at the top and update the “65 mm” caption in step 01.

Use [named geometry and construction functions](docs/editing.md#named-geometry-and-construction-functions) to draw from points, lines and curves. Try `CIRCLE Rim = 0,0 65`, then `LINE CENTER(Rim) INTERSECTION(Rim,XAXIS,LEFT)` to draw the left radius.

Use [inspection and validation](docs/editing.md#inspection-and-validation) to check a drawing. Select an object and enter `INSPECT`, or run `FIND DUPLICATES` across the drawing. Click **Report** beside the command bar to read or copy the results.

Paste several commands into the command bar and press **Enter** to run them as one undo step. If a command fails, the drawing stays unchanged. To try a [drawing script](docs/editing.md#drawing-scripts), create a blank drawing, click **Script** beside the command bar, open [regular-pentagon.dfscript](samples/regular-pentagon.dfscript) and choose **Run all**. Use **Undo** and **Redo** to remove and restore all 15 panels together.

## Fonts

Open [Settings → Typography](docs/editing.md#typography) to preview and choose fonts for the interface, commands and scripts, and new drawings. The defaults are Inter, JetBrains Mono and osifont. Saving changes updates open controls and leaves existing drawings alone.

## Connect an MCP client

Open **Settings → MCP** and select **Start local access**. The default session allows reading. Enable editing or saving before starting if your task needs either. Copy the client configuration from the same page, then close Settings to use the client. See [local MCP access](docs/mcp.md) for the tool list, permissions and a worked example.

## Windows builds

Every successful `main` CI run publishes an unsigned, self-contained Windows x64 artifact. The artifact and executable names include the seven-character source commit, for example `DatumForge-win-x64-acc9c42-unsigned` and `DatumForge-acc9c42-win-x64.exe`.

Extract the entire ZIP and keep the `Fonts` folder next to the executable. It contains osifont for drawing lettering, its license and its source. No separate font or .NET installation is required.

## Run locally

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet restore DatumForge.slnx
dotnet run --project src/DatumForge.App/DatumForge.App.csproj
```

Run verification:

```powershell
dotnet build DatumForge.slnx --configuration Release --no-restore
dotnet test DatumForge.slnx --configuration Release --no-build
```

## Project folder

Choose **New project** on Welcome or the File tab. Enter a project name and the first drawing's name, then choose the parent folder. Check the project file path before selecting **Create project**. DatumForge creates a new subfolder with the project name and leaves existing files and folders untouched.

Under **Project defaults**, choose the units, grid spacing, grid visibility and grid snapping for the first drawing and future drawings. Spacing uses the selected units. Changes you make to an individual layout stay with that layout.

Use **File → New drawing** or the **+** beside **Drawings**. Without an active project, a new untitled drawing opens immediately. **Ctrl+S** asks for a name and folder on the first save. Modified untitled drawings have local [recovery copies](docs/user-data.md#temporary-drawings).

With a project active, **Project drawing** is selected by default. **Save** writes all project drawings and their layouts. Each drawing has its own file in the project folder. Choose **Standalone drawing** to start a separate untitled drawing instead.

To copy an existing standalone `.dfdraw` into the active project, choose **File → Import drawing**. The [imported drawing](docs/editing.md#importing-a-standalone-drawing) opens in its own tab. Press **Ctrl+S** to save it with the project.

```text
My Project/
├── My Project.dfproj
├── drawings/
│   ├── Drawing 1.dfdraw
│   └── Roof plan.dfdraw
└── .datumforge/
    └── history/
```

Both public file types are versioned, indented JSON. History is local project data and is intentionally kept beside the project rather than inside the Git repository for DatumForge itself. Application preferences and recent-file lists are stored separately in the operating system's per-user application-data folder. See [docs/file-formats.md](docs/file-formats.md) and [docs/user-data.md](docs/user-data.md).

## Architecture

- `DatumForge.Core` — file/domain models, geometry hit testing, edit journaling, and project-association policy
- `DatumForge.Infrastructure` — guarded paths, atomic JSON persistence, history snapshots
- `DatumForge.App` — Avalonia shell, view models, and the 2D viewport
- `DatumForge.Tests` — headless domain and persistence tests

See the [architecture](docs/architecture.md), [UI design guide](docs/ui-design.md), [roadmap](docs/roadmap.md) and [contributing guide](CONTRIBUTING.md).

## License

Open **Settings → Licenses** to search the application, libraries and bundled fonts by name or license. Select a resource to read or copy its terms offline. **View notices** opens additional third-party notices when supplied. The [license sources](licenses/README.md) identify the upstream files and package versions.

DatumForge is available under the [MIT License](LICENSE). AutoCAD is a trademark of Autodesk, Inc.; DatumForge is independent and is not affiliated with or endorsed by Autodesk.
