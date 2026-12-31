# Architecture

DatumForge uses a small layered architecture so UI evolution does not define the file format.

## Dependency direction

```text
DatumForge.App ───────────────┐
       │                      │
       ▼                      ▼
DatumForge.Infrastructure → DatumForge.Core

DatumForge.Tests → App + Core + Infrastructure
```

`Core` contains drawing entities, layers, layouts, project settings, geometry hit testing, transform math, the per-drawing edit journal, and the policy used when a drawing is opened outside its project. It has no UI or storage dependencies.

`Infrastructure` serializes versioned JSON documents, resolves drawing references inside the project root and replaces files through temporary writes. [ProjectStore](../src/DatumForge.Infrastructure/Persistence/ProjectStore.History.cs) manages [saved versions and checkpoints](file-formats.md#project-history) for projects and standalone drawings. [DrawingRecoveryStore](../src/DatumForge.Infrastructure/Persistence/DrawingRecoveryStore.cs) keeps unsaved changes in leased files under the user data directory.

User typography preferences seed new drawings. Each drawing carries its own `letteringFont` family name and dimension style. Missing family names default to osifont. Earlier readers can open these drawings but may discard the family name on save.

`SvgDrawingExporter` in Infrastructure writes [SVG](editing.md#exporting-svg) from model coordinates. The desktop measures text and annotations in the drawing's font before the background write. Other callers can use `Create(drawing)` without a UI and get the model’s estimated text widths. The exporter uses Core’s geometry validation, dimension measurements and line patterns.

`SvgDrawingImporter` reads [local SVG files](editing.md#importing-svg) into a separate drawing with XML resource resolution disabled. It applies the [SVG viewport transform](https://www.w3.org/TR/SVG2/coords.html#ComputingAViewportsTransform) and converts [endpoint arcs](https://www.w3.org/TR/SVG2/implnote.html#ArcConversionEndpointToCenter) into native arcs or sampled polylines. The desktop checks that the target is still active before `ImportGeometry` assigns fresh IDs and adds layers and entities in a single journal entry.

`App` uses MVVM for workspace state. The partial classes below group related code while keeping the same control and view model for Avalonia bindings.

## Local MCP integration

The desktop owns the [MCP session](mcp.md). `LocalMcpHost` runs the [C# SDK](https://www.nuget.org/packages/ModelContextProtocol.Core) over a duplex pipe. A second invocation with `--mcp-stdio` relays bytes between that pipe and the client's [standard streams](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports). This entry point exits before Avalonia startup. The pipe name derives from the user and application directory, so each client must launch the same installation.

Only the desktop can grant access. `McpWorkspace` registers the permitted tools for one session, serializes calls and rechecks the grant lifetime and drawing identity on the UI thread. Stopping access cancels the listener and pending requests. Read commands use an isolated command session over the current document so pending interactive input stays intact. Edits use the desktop's script transactions, journal and save workflow. The viewport capture renders the active `DrawingViewport` into a PNG.

## Paper output

`App/Output/SheetScene` consumes the in-memory primitives produced by `SvgDrawingExporter` for each viewport. It applies the model unit conversion, viewport rotation, clipping and paper scale. Skia pictures preserve consecutive layer runs in paint order. Pen widths use physical millimetres independently of viewport magnification. Sheet frames use the Sheet Designer title block generator on a separate temporary drawing. Only the preview draws the margin and viewport guides.

The PDF writer replays those pictures on Skia PDF canvases. With optional layers enabled, PDFsharp imports the generated runs as vector forms, one optional content group per layer ID, and retains their drawing order. The writer only reads its own in-memory PDF. It replaces the output file after all pages succeed.

Windows direct printing replays the pictures in bounded raster bands up to 600 dpi, using the driver’s paper size, orientation and hardware margin offset. CUPS receives PDF data through standard input with scaling disabled. A change of media starts a separate CUPS job. The output dialog supplies the selected installed queue and copy count.

The sheet editor snapshots the active project or standalone drawing. Each drawing starts with a fitted sheet when there are no saved layouts. Changes are staged until applied. Export and printing can use staged sheets independently of saving the drawing. Presets store the printer, copy count, color mode, output percentage and PDF layer preference in user settings.

## Drawing commands

`DatumForge.Core.Commands.DrawingCommandEngine` owns the current tool, selection, pending points, arc order and edit journal. Each workspace uses one session for the ribbon, shortcuts, command bar and active viewport. A standalone viewport creates its own session. Call the engine from one thread at a time.

| Core entry point | Purpose |
| --- | --- |
| `Execute(DrawingCommand)` | Invoke a named action directly, including tool changes, history and drawing aids. |
| `Execute(string?, MeasurementContext)` | Submit a complete line, command name, alias, coordinate, measurement or text entry. The context is optional. |
| `ExecuteScript(string, int, ScriptExecutionMode)` | Run complete commands with a fresh variable scope and optional starting line and execution mode. |
| `SubmitPoint(CadPoint)` | Submit an exact world point after any host-side snapping. |
| `SetSelection`, `ApplyTransform`, `MoveSelectionToLayer`, `DeleteLayer` | Supply entity IDs and execute edits with the same journal as interactive input. |
| `Cancel()` | Discard pending input. Ordinary construction tools stay active. Cancelling gear or hole placement returns to Select. |
| `SetDrawing(drawing)` | Clear the selection, pending input and layout, return to Select and retain per-drawing history. Assign the new layout separately. |

For example, a caller with a reference to `DatumForge.Core` can construct and undo a circle without starting Avalonia.

```csharp
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
var engine = new DrawingCommandEngine(drawing);
var result = engine.Execute("CIRCLE 0,0 R65");
if (result.CreatedEntity is { } circle)
{
    Console.WriteLine(circle.Radius);
    engine.Execute("undo");
}
```

Each `Execute` call returns a `CommandResult` and raises `Executed` once. `Success` indicates accepted input. A successful result with `Completed == false` needs more input. `Effect` distinguishes tool activation, drawing edits, selection, layer and layout changes. The engine records completed geometry in the journal before publishing the result. Consumers can inspect `CreatedEntity` or `Transform` without applying the edit again.

[Complete commands](commands.md#complete-single-line-commands) use `CommandArguments` for quoting and tokenization. Drawing and transform commands use a separate set of pending points with the same document and journal. Each form checks its argument count before the final point can commit an edit. A rejected line leaves the interactive tool, selection, pending points and redo history intact. Explicit layer, selection and drawing-aid commands use the active session directly.

A text insertion consumes the next string literally, even if it matches an alias. An empty entry finishes a polyline. A bare length needs an aim direction except for a circle radius. `MeasurementContext` carries a raw world pointer and optional snapped aim. Explicit coordinates bypass both. Preview and commit use the same measurement and three-point arc calculations.

### Expressions and named geometry

`CommandExpressions` parses numbers, point pairs, function calls and names. Arithmetic uses finite doubles and invariant decimal notation. Numbers, point values and entity references share a case-insensitive namespace. The engine resets the command-bar scope on a drawing change. Each script starts with a private scope in either execution mode.

Three-point arcs use local coordinates normalized by a power of two before testing the determinant. Orientation comes from its sign. SVG import reconstructs a shallow circular arc's midpoint from its chord and quarter-sweep tangent to avoid subtracting two large, nearly equal distances. Polygon hatches compare area with bounding-box area, so changing units does not change the degeneracy test.

The tokenizer keeps parentheses together across spaces. Point and measurement fields convert to round-trip invariant literals before entering the ordinary coordinate and measurement code. Text, layer names, colors and command names remain literal. Expression errors become ordinary command failures with script line diagnostics. Successful scripts expose the last `CALC` or `VARS` result in `ScriptResult.LastOutput`.

Assignments store values after successful evaluation. A named drawing command validates its name before editing, then records the created entity's ID on success. A lookup reads the current entity from the drawing so a transform or journal replay can replace instances safely. Point assignments capture coordinates at evaluation time. Neither names nor helper geometry enter the drawing format. Object snapping and expressions share `ConstructionLine`, `CircularIntersections` and the tangent calculation in `DirectionalSnaps`.

After a line-by-line error, the engine retains the scope, failed line number and exact preceding text. Resuming at that line with the same prefix preserves point values and entity IDs without replaying edits. A fresh start at a later line can rebuild earlier value assignments only. A drawing change clears the saved scope.

### Inspection and validation

`InspectionCommands` handles read-only requests against the current drawing or the private drawing of an atomic script. A reference such as `#001` resolves by current drawing position. A name resolves by entity ID. `EntityInspection` checks the stored geometry before measuring it, including legacy rectangles represented by opposite corners. `GeometrySearch` uses `DrawingSpatialIndex` for nearby candidates, then compares paths, arc sweeps and endpoint contacts in drawing order.

Each inspection produces a status message and a copyable `CommandResult.Report`. Scripts collect these reports by line in `ScriptResult.Report`. The last output-producing command supplies `LastOutput`. Failed checks and invalid entities go through the same error and rollback path as geometry commands. The desktop report displays results from the time of each query, including results from staged edits that were subsequently rolled back.

### Scripts

`DrawingCommandEngine.ExecuteScript(source, startLine: 1)` runs synchronously from a one-based line number. `ScriptResult.CommandsCompleted` counts successful commands even if the transaction was rolled back. Check `Success` and `RolledBack` before using that count. The optional `ScriptError` contains the original line, its one-based number, its zero-based UTF-16 offset and the diagnostic. Skipping lines keeps the original numbering.

The default `ScriptExecutionMode.Atomic` stages commands in an isolated engine with its own journal, copies of the drawing entities and layers, the current selection and the layout's command-controlled aids. A failed line discards the staged state. A successful run with persistent changes adds one `ScriptEdit` to the drawing's journal. The entry retains the geometry edits, added layers, current layer IDs and changed aid settings. Undo reverses the geometry edits before removing layers. Redo restores the layers first and replays the edits in order, preserving entity IDs. Neither operation parses the text again.

An atomic run publishes one `Executed` result for the entire submission. `CommandEffect.Script` tells the host to refresh the affected workspace once after commit, undo or redo. Selection-only runs can publish `CommandEffect.Selection` without creating history. Empty or comment-only runs produce no event. History commands are rejected inside a transaction.

Use `ExecuteScript(source, mode: ScriptExecutionMode.LineByLine)` for the incremental behavior. Each attempted command publishes a result, including the first failure. The editor can resume at the failed line on the original drawing if the preceding text is unchanged. `CommandScriptFile` reads UTF-8 and writes through a temporary file. Only the host opens or saves files, and loading text never executes commands.

## Finding editing code

| Area | Files in `src/DatumForge.App` |
| --- | --- |
| Pointer and keyboard events, navigation, snapping | `Controls/DrawingViewport.cs`, `Controls/DrawingViewport.Navigation.cs` |
| Forwarding point input and updating interactive previews | `DrawingViewport.Construction.cs` |
| Click, window and crossing selection | `DrawingViewport.Selection.cs` |
| Cursor priorities, native cursor lifetime, crosshairs, snap symbols and mouse indicators | `DrawingViewport.Cursors.cs` |
| Measurement editing, command anchors and floating readouts | `DrawingViewport.Distance.cs`, `DrawingViewport.Fields.cs`, `DrawingViewport.Feedback.cs` |
| Preview and entity rendering | `DrawingViewport.Rendering.cs`, `DrawingViewport.Clipping.cs`, `ViewportClip.cs` |
| Project tabs, recent files, project saves and standalone recovery | `ViewModels/MainViewModel.cs`, `MainViewModel.Standalone.cs`, `WorkspaceTabs.cs` |
| Tool commands, selection and edit history | `MainViewModel.Editing.cs` |
| Drawing aids and viewport layout | `MainViewModel.DrawingAids.cs`, `MainViewModel.ViewportModules.cs`, `LayerItemViewModel.cs` |

The view model observes the engine's results to update command availability, dirty flags, counts and viewport revisions. File dialogs, persistence, keyboard focus and rendering stay in the host. The command bar can also submit exact inputs with the Viewer module closed.

### Mechanical drafting

Start with the [ribbon and dialogs](mechanical.md) to reproduce an operation. [DraftCatalog](../src/DatumForge.App/Views/DraftCatalog.cs) defines the tool choices for the [shared drafting form](../src/DatumForge.App/Views/DraftForm.axaml.cs). [DrawingCommandEngine.Draft](../src/DatumForge.Core/Commands/DrawingCommandEngine.Draft.cs) dispatches `DRAFT` commands from the desktop and scripts.

| Operation | Desktop entry point | Core implementation |
| --- | --- | --- |
| Arrange views and generate details | [View Manager](../src/DatumForge.App/Views/ViewManagerDialog.axaml.cs) and [drawing dialogs](../src/DatumForge.App/Views/DraftDialogs.cs) | [View edits](../src/DatumForge.Core/Commands/DrawingCommandEngine.Views.cs), [membership and captions](../src/DatumForge.Core/Models/DrawingView.cs) |
| Project edges and cut sections | [Projection and section dialogs](../src/DatumForge.App/Views/DraftDialogs.cs) | [Orthographic edges](../src/DatumForge.Core/Commands/DrawingCommandEngine.Draft.cs), [pictorial views](../src/DatumForge.Core/Commands/DrawingCommandEngine.Projection.cs), [sections](../src/DatumForge.Core/Commands/DrawingCommandEngine.Sections.cs), [markers](../src/DatumForge.Core/Commands/DrawingCommandEngine.Markers.cs) |
| Place holes and gears | [Holes](../src/DatumForge.App/Views/HoleFeaturesDialog.axaml.cs) and [Gear Generator](../src/DatumForge.App/Views/GearGeneratorDialog.cs) | [Hole placement](../src/DatumForge.Core/Commands/DrawingCommandEngine.HolePlacement.cs), [gear placement](../src/DatumForge.Core/Commands/DrawingCommandEngine.GearPlacement.cs) |
| Follow edits to source geometry | [Edit annotations](../src/DatumForge.App/Views/DraftDialogs.cs) and [Hatch](../src/DatumForge.App/Views/HatchDialog.axaml.cs) | [Dimension, leader and projection links](../src/DatumForge.Core/Editing/DraftLinks.cs), [hatch boundaries](../src/DatumForge.Core/Editing/HatchLinks.cs) |
| Create a sheet or extend a title block | [Sheet Designer](../src/DatumForge.App/Views/SheetDesignerDialog.cs) | [Sheet and row commands](../src/DatumForge.Core/Commands/DrawingCommandEngine.Sheet.cs) |

Native cursors and on-canvas markers share `ResolveCursorMode`. Zoom Window takes priority, followed by pan, point placement (including grip edits), then object selection. Selection uses the same precision crosshair for Select and for commands waiting for objects.

Zoom Window uses the precision crosshair for both corners and switches to its drag variant on pointer capture. Pan uses four arrows around a white dot centered on the hotspot pixel. Each viewport caches native navigation and selection cursors at its current display scale and releases them on a scale change or detachment.

`ResolveSelectionCursor` uses the hover result from the viewport hit test, the active command, and the current modifier keys. A press keeps its cursor until the drag reaches the window threshold. Window and crossing symbols follow the drag direction.

Grip hit testing pairs the handle with its edit action using the entity kind and handle index. This works even for handles away from the entity stroke, such as a circle center. The native hover cursor and the on-canvas placement cursor share the badge renderer. Placement keeps the action from the pressed handle while the destination changes.

During point placement the viewport hides the native pointer and draws a crosshair at the resolved target. A white dot marks the mouse when it moves away from the target or the snap supplying a typed direction. At greater distances a ring and dotted guide help locate the mouse. A typed target can remain visible when the pointer leaves the viewport, while the native cursor returns to the default.

The viewport parses the active tool's badge once on each tool change. Modify commands and Erase use it on the native idle and hover cursors during target selection. The cache key includes the tool for these two states. Toggles and drag boxes use their shared selection cursors. During placement, Modify reuses the same geometry beside the resolved target. Drawing, Modify and grip badges share positioning and readout clearance in screen coordinates. The snap symbol and color remain independent of the tool.

In point mode, a rejected target replaces the badge with a red prohibition symbol. The viewport combines measurement errors and `ConstructionPointProblem` with the existing grip, path and transform previews. A missing preview alone is ambiguous. For example, the first cut on a closed path is valid before there are pieces to draw. Split preview and submission share `PlanSplit` to distinguish that case from an invalid cut. Transform validation reuses the copies prepared for rendering once the reference is set.

Rendering uses screen coordinates for clipping. Preview and finished geometry share the same stroke helpers. The viewport creates pens from the current layers once per frame so edits to a layer appear on the next redraw.

## Spatial queries

For drawings with at least 128 entities, each viewport shares one `DrawingSpatialIndex` across rendering, snapping, pointer hit tests and selection windows. Smaller drawings use direct scans. The index lives in memory and uses a packed R-tree of world-coordinate bounds. Pan and zoom change the query rectangle. Rendering expands bounds for strokes and labels, while arc centers have separate entries for center snaps when they lie outside the sweep bounds.

Queries return candidates in drawing order. The original geometry checks still decide which strokes, snaps and selections qualify. A polyline has one entry for the whole entity, so a long polyline that overlaps the query still needs segment checks.

The edit journal tracks geometry changes separately from the saved revision. Small additions and copies are searched alongside the tree until the next rebuild. Other edits, undo and redo trigger a lazy rebuild. Code that modifies geometry directly must advance the viewport's `RevisionToken` or call `Invalidate()` on a standalone index. Layer visibility is checked against the current drawing.

## Important boundaries

- A project owns layout configuration—including viewport module order, presence, and sizes—and relative drawing references.
- A drawing owns geometry and layers and records its associated project ID.
- Opening a drawing alone never silently claims or rewrites project context.
- File-format changes require compatibility tests and documentation.
- History snapshots are recovery aids, not source control and not a substitute for backups.
- User settings never become part of a portable project; malformed settings are preserved separately before defaults are restored.
