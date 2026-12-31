# Editing workflow

The ribbon, command bar and viewport share a [drawing command engine](architecture.md#drawing-commands). You can start a tool in the ribbon, click a reference point, then type the next point in the command bar. Completed geometry edits share one undo history per drawing.

Start with the [sample drawing](#welcome) or [create a drawing](#creating-a-drawing). For several drawings with shared defaults, use a [project](#project-drawings). You can also [import SVG](#importing-svg) or [export a drawing at 1:1 scale](#exporting-svg).

## Editing guides

For paper layouts, print preview and PDF export, see [Sheet output](output.md).

<!-- The named anchors keep links to sections of the original guide working. -->

| Task | Topics |
| --- | --- |
| [Draw geometry](drawing.md) | [Lines, circles and rectangles](drawing.md#lines-circles-and-rectangles) · <a name="arcs-and-polylines"></a>[Arcs and polylines](drawing.md#arcs-and-polylines) · <a name="polygon"></a>[Polygon](drawing.md#polygon) · <a name="ellipse"></a>[Ellipse](drawing.md#ellipse) · <a name="elliptical-arc"></a>[Elliptical arc](drawing.md#elliptical-arc) · <a name="bézier"></a>[Bézier](drawing.md#bézier) · <a name="spline"></a>[Spline](drawing.md#spline) |
| [Place points precisely](precision.md) | <a name="cursor-and-live-measurements"></a>[Cursor and live measurements](precision.md#cursor-and-live-measurements) · <a name="type-a-radius-or-distance"></a>[Distance](precision.md#type-a-radius-or-distance) · <a name="type-a-rectangles-width-and-height"></a>[Width and height](precision.md#type-a-rectangles-width-and-height) · <a name="type-an-angle"></a>[Angle](precision.md#type-an-angle) · <a name="grid-options-and-snapping-aids"></a>[Grid](precision.md#grid-options-and-snapping-aids) · <a name="orthographic-tracking"></a>[Ortho](precision.md#orthographic-tracking) · <a name="polar-tracking"></a>[Polar](precision.md#polar-tracking) · <a name="object-snaps"></a>[Object snaps](precision.md#object-snaps) · <a name="perpendicular-and-tangent"></a>[Perpendicular and tangent](precision.md#perpendicular-and-tangent) · <a name="extension-and-parallel"></a>[Extension and parallel](precision.md#extension-and-parallel) |
| [Choose and inspect objects](selection.md) | <a name="layers"></a>[Layers](selection.md#layers) · <a name="deleting-a-layer"></a>[Delete a layer](selection.md#deleting-a-layer) · <a name="selection"></a>[Selection](selection.md#selection) · <a name="quick-selection"></a>[Quick selection](selection.md#quick-selection) · <a name="interactive-grips"></a>[Grips](selection.md#interactive-grips) · <a name="entity-properties"></a>[Properties](selection.md#entity-properties) |
| [Transform objects](modify.md) | <a name="modify-tools"></a>[Modify tools](modify.md#modify-tools) · <a name="move-and-copy"></a>[Move and Copy](modify.md#move-and-copy) · <a name="rotate-around-point"></a>[Rotate](modify.md#rotate-around-point) · <a name="scale-around-point"></a>[Scale](modify.md#scale-around-point) · <a name="mirror"></a>[Mirror](modify.md#mirror) · <a name="stretch"></a>[Stretch](modify.md#stretch) · <a name="array"></a>[Array](modify.md#array) |
| [Edit paths and corners](paths.md) | <a name="edit-compatibility"></a>[Compatibility](paths.md#edit-compatibility) · <a name="split"></a>[Split](paths.md#split) · <a name="trim"></a>[Trim](paths.md#trim) · <a name="extend"></a>[Extend](paths.md#extend) · <a name="offset"></a>[Offset](paths.md#offset) · <a name="fillet"></a>[Fillet](paths.md#fillet) · <a name="chamfer"></a>[Chamfer](paths.md#chamfer) · <a name="join-and-explode"></a>[Join and Explode](paths.md#join-and-explode) |
| [Annotate](annotations.md) | [Center marks](annotations.md#center-marks-and-centerlines) · [Leaders](annotations.md#leaders-and-hole-callouts) · [Styles](annotations.md#dimension-style-and-lettering) · <a name="linear-dimensions"></a>[Linear dimensions](annotations.md#linear-dimensions) · <a name="radius-and-diameter-dimensions"></a>[Radius and diameter](annotations.md#radius-and-diameter-dimensions) · <a name="angular-dimensions"></a>[Angles](annotations.md#angular-dimensions) · <a name="text"></a>[Text](annotations.md#text) |
| [Draft a part](mechanical.md) | [Views](mechanical.md#views-and-detail-scales) · [Projections](mechanical.md#orthographic-views) · [Hatches and sections](mechanical.md#hatching-and-plate-sections) · [Holes](mechanical.md#holes) · [Spur gears](mechanical.md#external-spur-gears) · [Sheets](mechanical.md#sheet-templates) |
| [Enter commands](commands.md) | <a name="command-and-coordinate-entry"></a>[Coordinates](commands.md#command-and-coordinate-entry) · <a name="complete-single-line-commands"></a>[Complete commands](commands.md#complete-single-line-commands) · <a name="draw"></a>[Draw](commands.md#draw) · <a name="select-and-edit"></a>[Select and edit](commands.md#select-and-edit) · <a name="layers-and-drawing-aids"></a>[Layers and drawing aids](commands.md#layers-and-drawing-aids) |
| [Run scripts](scripts.md) | <a name="drawing-scripts"></a>[Drawing scripts](scripts.md#drawing-scripts) · <a name="execution-and-errors"></a>[Execution and errors](scripts.md#execution-and-errors) · <a name="one-undo-step"></a>[One undo step](scripts.md#one-undo-step) · <a name="line-by-line-mode"></a>[Line-by-line mode](scripts.md#line-by-line-mode) |
| [Construct and calculate](scripts.md) | <a name="variables-and-expressions"></a>[Variables and expressions](scripts.md#variables-and-expressions) · <a name="math-reference"></a>[Math reference](scripts.md#math-reference) · <a name="where-variables-live"></a>[Variable scope](scripts.md#where-variables-live) · <a name="named-geometry-and-construction-functions"></a>[Named geometry](scripts.md#named-geometry-and-construction-functions) · <a name="construction-reference"></a>[Construction reference](scripts.md#construction-reference) |
| [Check a drawing](scripts.md) | <a name="inspection-and-validation"></a>[Inspection and validation](scripts.md#inspection-and-validation) · <a name="object-references-and-measurements"></a>[Measurements](scripts.md#object-references-and-measurements) · <a name="checks-that-stop-a-script"></a>[Checks](scripts.md#checks-that-stop-a-script) · <a name="finding-geometry"></a>[Finding geometry](scripts.md#finding-geometry) |

## Welcome

Start a standalone drawing, import an SVG, or create a project to keep drawings and layouts together. **Open sample drawing** gives you a fresh mounting plate with separate layers for the outline, centerlines and dimensions. Press **Ctrl+S** to save your own copy.

**Recent files** lists projects and standalone drawings together, newest first. Choose **Projects** or **Drawings** to narrow the list. Press **Ctrl+F** to search names and paths, **Enter** to open the first result or **Esc** to clear the search. The **×** beside an entry removes it from the list and leaves the file on disk.

## Ribbon

Use **Drafting** to create and arrange [drawing views](mechanical.md#views-and-detail-scales), project geometry, generate sections and details or open the [Sheet Designer](mechanical.md#sheet-templates). **View** contains workspace navigation and display controls.

Hover over a command or use Tab to focus it for help. Drawing tooltips include your assigned keyboard shortcuts. If a tooltip is open, **Esc** dismisses it and leaves your drawing command in progress.

Click the **up arrow** at the right end of the ribbon to leave just the topic tabs visible. Click a topic to open its tools over the workspace. Switching topics keeps the drawing in place.

Choose a tool, click the same topic again, click outside the pop-up, or press **Esc** to close it. Clicking outside won't place a drawing point. Click the **down arrow** to keep the ribbon open. DatumForge remembers this preference across sessions.

### Grid appearance

Open the arrow beside **View → Grid** or the grid spacing control on the status bar. Adjust opacity from 0 to 100% and toggle **Show subdivisions**. When the main grid is at least 50 screen pixels apart, each interval can show five divisions. Snapping still uses the main spacing. Project layouts remember these settings and the line-weight mode.

### Line weights

**View → Weights** controls each layout. **Fixed on screen** keeps the layer preview thickness and dash spacing as you zoom. **Scale with zoom** magnifies the strokes with the model. **Hairlines** uses a single screen pixel for every line. All three keep the layer's physical thickness for SVG export.

## Typography

Open **Settings → Typography** to choose a bundled or installed font for each row. Open a font list and type the start of a name to find it. The sample updates as you edit. The reset arrow restores both values in that row. **Save** applies the changes without a restart. **Cancel** or **Esc** discards them.

| Setting | Default | Scope |
|---|---|---|
| Interface | Inter, 13 | Body size from 11 to 16 device-independent pixels. Headings and captions scale with it. |
| Commands and scripts | JetBrains Mono, 13 | Command entry, history and script editor, from 10 to 24 device-independent pixels. |
| New drawings | osifont, 3.5 mm | The family applies to text, dimensions and leaders. Label height sets the initial size of dimensions and leaders. The Text tool has its own height. |

The drawing sample is enlarged for readability. Each new drawing keeps its own lettering family and label height. To change the label height in an existing drawing, use **Annotate → Style**.

The font lists show families DatumForge can load. If a saved family is unavailable, its name stays visible in that row and the preview identifies the fallback. The interface falls back to Inter, commands to JetBrains Mono and drawings to osifont. If the preferred fallback is also unavailable, DatumForge uses Inter. Restoring the missing font and restarting the app brings the saved choice back.

## Creating a drawing

Choose **New drawing** on the Welcome screen or File ribbon, or click **+** beside **Drawings**. Without an active project, **Untitled 1** opens immediately. Additional standalone drawings are numbered in sequence.

With a project active, choose **Project drawing** and enter a unique name, or choose **Standalone drawing** to work independently. Click **Create drawing** or press **Enter**. The default **Blank drawing** starts with an empty **Layer 0** and a **Model** layout. Blank project drawings use the project's default units. Blank standalone drawings start in millimeters.

## Drawing templates

Choose **New from template** on Welcome or the File ribbon. Pick a built-in technical drawing in millimeters or inches, or use **Browse** to add a [`.dftemplate` file](file-formats.md#dftemplate). Review its description, layers and geometry in the preview. With a project active, **Continue** lets you name a project drawing or start a standalone one. Template units and grid settings apply to the new drawing without changing the project's defaults.

To make your own template, set up a drawing and select the layout whose grid, snaps and tracking you want to reuse. Choose **File → Save as template**, enter a file name and optionally a description, then choose **Save template**. Check **Replace the existing template** only when updating an existing file. This captures the current drawing, including unsaved edits, hidden geometry, named views, layers, lettering and dimension style. Remove any private content first. Paper sheets and history stay with the source. Saving a template leaves the original drawing and its save status alone.

Each copy starts unsaved with empty undo history. Use **Ctrl+S** to save the drawing or project. Moving or changing the template later has no effect on existing copies.

In the library, **Set default** changes what **New drawing** and **+** create. Choose **Blank drawing** and **Set default** to reset it. Creating a new project still uses its own defaults for the first drawing. **Remove** forgets a library entry and leaves the file on disk. If your default file is missing, choose another template or browse to its new location.

## Saving and closing standalone drawings

An asterisk beside a standalone drawing's name marks unsaved edits. Hover over the name or marker to read the full name and save status. Press **Ctrl+S** to save. On the first save, enter a file name, choose a folder with **Browse** or type its path, then click **Save**. DatumForge adds the `.dfdraw` extension if needed and lists the file in **Recent files**. Subsequent saves update that file directly.

Click **×** on the tab to close it. Unmodified tabs close immediately. For modified drawings, choose **Save**, **Discard**, or **Cancel**. Cancelling **Save As** keeps the drawing open. After an unexpected exit, DatumForge automatically reopens available [recovery copies](user-data.md#temporary-drawings) as unsaved tabs.

## Project drawings

Choose **New project** on Welcome. Enter the project name, first drawing name and parent folder. Check the proposed path and set the units, grid spacing, grid visibility and grid snapping under **Project defaults**. **Create project** makes a [new project folder](../README.md#project-folder). Each blank project drawing starts with these defaults. Changing one layout leaves the defaults intact.

Use the drawing tabs above the viewport to switch drawings. Switching clears the current selection and any unfinished point entry. Each drawing keeps its own layers, geometry and undo history. The layout tabs below the viewport belong to the selected drawing. Their **+** adds another view of that drawing. When you switch between open projects, DatumForge remembers the last drawing and layout you used in each.

**Save** from a project drawing writes the whole project, including newly created drawings. Reopening the project restores the drawing tabs in project order. **File → Open drawing** switches to an already open file or opens a separate drawing without adding it to the project.

Open the `.dfproj` manifest to work with a project and its layouts. If you open a project-owned `.dfdraw` on its own, DatumForge shows a warning. Saving it separately bypasses [project history](file-formats.md#project-history).

## Importing a standalone drawing

Select the destination project, choose **File → Import drawing**, and pick a standalone `.dfdraw` file. If the drawing is already open, the copy includes its current edits. Save an untitled drawing first so you can select its file.

The copy opens in a new drawing tab with its original units, layers, and geometry, a fresh **Model** layout, and an empty undo history. If the name is already in use in that project or its open tabs, DatumForge adds a number such as **Detail (2)**.

Press **Ctrl+S** on the imported tab to write the copy to the project's `drawings` folder. Importing and saving the project leave the source file unchanged. Each copy can be edited independently.

## Importing SVG

Choose **File → Import SVG** and open a local `.svg` file. DatumForge adds the artwork to the active drawing on new layers and selects it. Use **Move** to position the selection. **Undo** removes the entire import, including its layers, in one step.

With no drawing open, import creates an unsaved standalone drawing. To keep artwork separate while another drawing is open, create a new drawing first. Saving uses the usual DatumForge format and leaves the source SVG unchanged.

- Lines, circles, ellipses, circular and elliptical arcs, rectangles, polylines, polygons and text become editable objects. Paths with both lines and arcs split into connected objects.
- SVG fills become outlines. DatumForge splines retain their editable fit points when the SVG cubic paths still match. SVG cubic and quadratic commands (`C`, `S`, `Q`, `T`) become editable Bézier curves. Consecutive curves share anchors. Rounded rectangles use polylines. Stroke styles map to the available layer styles. Different styles can create separate layers.
- Physical page sizes and the SVG viewBox set the scale. Pixel lengths use 96 pixels per inch. Import converts lengths to the active drawing’s units.
- New DatumForge exports retain the model origin, units, editable dimension references and single-line text alignment. Older dimension graphics import as separate lines, curves and text.

Check the status message for approximations or skipped content. Import handles inline styles, nested group transforms and local references to shapes and groups. It skips embedded stylesheets, images, symbols and external references. It does not execute scripts or apply clipping, masks or filters.

DatumForge SVGs retain editable [hatches](mechanical.md#hatching-and-plate-sections) when their pattern and boundary metadata survive. Missing source shapes leave a detached hatch. Other viewers display the clipped strokes or solid fill. Solid hatches appear behind linework in the viewport and the exported SVG.

## Exporting SVG

Choose **File → Export SVG**, select a local `.svg` file and confirm the filename. This exports the entire active drawing, including unsaved edits. You can export a temporary drawing before its first save. Export leaves the drawing’s file, revision and undo history unchanged.

Bézier curves and splines export as cubic paths. The SVG includes geometry on visible, printable layers, including locked layers. It places solid hatches behind other entities and preserves their relative order, layer colors, opacity, dash patterns and line weights. The page has a transparent background, so light layer colors may need a dark background in your viewer. Zoom, pan, selection, the grid and unfinished previews do not affect the output.

The page uses millimeters at 1:1 scale with a small margin around the geometry. Circles, ellipses and arcs remain curves. Dimensions export as grouped lines, arrows, arcs and text using the drawing's label height.

Text stays editable. SVG files request the drawing's family by name without embedding the font. Install the same typeface on the viewing computer to match DatumForge's lettering. The default osifont file is in `Fonts/osifont-lgpl3fe.ttf` beside the application. Importing a DatumForge SVG as a separate drawing restores its lettering family. Importing into an existing drawing uses the destination's font.

## View navigation

Use **View → Navigation** or click the **zoom percentage** at the bottom right. The percentage menu also offers 25%, 50%, 100%, 200% and 400% presets that keep the same center. With the canvas focused, use these controls.

| Action | Control | Result |
|---|---|---|
| Pan | Drag the middle mouse button | Move around without leaving the active tool |
| Zoom | Roll the mouse wheel | Keep the point under the pointer stationary |
| Zoom all | Double-click the middle mouse button | Fit visible objects, including locked layers, with a small margin |
| Zoom to selection | **F** | Fit only the visible selected objects and keep them selected |
| Zoom window | **Z**, then drag a box | Fit the chosen area in either drag direction. **Esc** or right-click cancels the box |
| Previous / next view | **Alt+Left** / **Alt+Right** | Step through recent pan and zoom positions |
| Origin | **Home** | Center on (0,0) at the current zoom |
| Full screen | **F11** | Hide the ribbon, tabs and side panels. Press **F11** again or click **Exit full screen** to restore them |

During a pan, four mint arrows surround a white center dot. **Zoom window** uses a white crosshair with a magnifying glass. Aim with the center dot to start the box. While you drag, the crosshair turns mint and a plus appears in the lens. Releasing the button or cancelling the box restores the current tool's cursor. Wheel zoom keeps the active cursor.

Navigation preserves pending points and typed measurements. For example, start a line, press **Z**, drag around a distant detail, then snap the line's endpoint to it. Panning and zooming leave the drawing and its undo history unchanged.

Each layout keeps up to 64 steps of view history while open. A pan counts as one step, as does a burst of wheel movements. Navigating somewhere new after **Previous** replaces the forward history. The last project view is remembered per layout in local settings. View history stays in memory.

The viewport clips long strokes, curves and previews to the visible area. Measurements, snapping and saved coordinates use the full drawing.

## Undo and redo

Each drawing has its own undo history for geometry, annotation, view and layer edits. A change to a source and its linked dimensions takes one step. Use **Ctrl+Z** to undo and **Ctrl+Y** or **Ctrl+Shift+Z** to redo while the viewport has focus. A new edit clears that drawing's redo stack.

Undo and Redo use the open drawing’s in-memory history. With [project history](file-formats.md#project-history) enabled, a project save also keeps previous revisions of existing project files. Standalone saves do not create these snapshots.
